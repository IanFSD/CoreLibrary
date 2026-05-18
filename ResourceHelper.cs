using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Logging;
using Toked.Inventory;
using UnityEngine;

namespace CoreLibrary
{
    /// <summary>
    /// Describes one crafting-material grant: which item ID and how many units.
    /// Item IDs match BGDatabase_CraftMaterial.ItemInventoryKey values.
    /// Common IDs: 400=Scraps, 401=Fabrics, 402=Gunpowder, 404=Chemicals.
    /// </summary>
    public struct MaterialGrant
    {
        public int ItemId;
        public int Amount;
        public string Label; // human-readable name for logs

        public MaterialGrant(int itemId, int amount, string label)
        {
            ItemId = itemId;
            Amount = amount;
            Label = label;
        }
    }

    /// <summary>
    /// Server-side helper that grants crafting resources and skill points to a
    /// PlayerController and then verifies the networked state was applied.
    ///
    /// All players in the lobby are assumed to have NO mod installed.
    /// Verification is done entirely server-side by reading back the
    /// [Networked] NetworkDictionary after the Fusion replication window.
    ///
    /// Usage (from any server-side BepInEx mod):
    ///
    ///   var grants = new List&lt;MaterialGrant&gt;
    ///   {
    ///       new MaterialGrant(400, 300, "Scraps"),
    ///       new MaterialGrant(401,  50, "Fabrics"),
    ///   };
    ///   ResourceHelper.GiveStartingResources(
    ///       monoBehaviour: this,
    ///       pc:            playerController,
    ///       materials:     grants,
    ///       skillPoints:   10,
    ///       inventoryType: MaterialInventoryManager.InventoryType.InGame,
    ///       log:           Logger,
    ///       tag:           "[MyMod]");
    /// </summary>
    public static class ResourceHelper
    {
        // Tracks which player IDXs have already had resources given this session.
        // Keyed by player network IDX (stable per session).
        private static readonly HashSet<int> _resourcesGivenTo = new HashSet<int>();

        private const int MAX_RETRIES = 3;
        // Seconds to wait after AddMaterial calls before calling Rpc_SnycToLocalData.
        // Fusion replicates [Networked] state within the next FixedUpdateNetwork tick
        // (~16-33 ms at 30-60 Hz), so 0.5 s is a generous but safe buffer.
        private const float SYNC_DELAY_SECONDS = 0.5f;
        // Seconds to wait after the RPC is sent before reading back for verification.
        private const float VERIFY_DELAY_SECONDS = 0.5f;

        /// <summary>
        /// Clears the set of players who have received resources.
        /// Call this when starting a new session / returning to lobby so that
        /// players can receive supplies again on the next run.
        /// </summary>
        public static void ResetGivenTracker()
        {
            _resourcesGivenTo.Clear();
        }

        /// <summary>
        /// Returns true if this player (by network IDX) has already received resources.
        /// </summary>
        public static bool HasReceivedResources(PlayerController pc)
        {
            int idx = GetIdx(pc);
            return idx >= 0 && _resourcesGivenTo.Contains(idx);
        }

        /// <summary>
        /// Main entry point. Must be called server-side only.
        /// Grants materials + skill points and starts a verify-and-retry coroutine.
        /// </summary>
        /// <param name="monoBehaviour">A live MonoBehaviour to host the coroutine.</param>
        /// <param name="pc">Target player.</param>
        /// <param name="materials">List of material grants.</param>
        /// <param name="skillPoints">Bonus skill points to add (0 = skip).</param>
        /// <param name="inventoryType">Main or InGame inventory. Use InGame for in-mission resources.</param>
        /// <param name="log">Optional logger for diagnostic output.</param>
        /// <param name="tag">Prefix for log lines, e.g. "[MyMod]".</param>
        /// <param name="onNotify">Optional callback fired after verification passes.
        ///     Receives the PlayerController so callers can show a balloon/notification.</param>
        public static void GiveStartingResources(
            MonoBehaviour monoBehaviour,
            PlayerController pc,
            IList<MaterialGrant> materials,
            int skillPoints = 0,
            MaterialInventoryManager.InventoryType inventoryType = MaterialInventoryManager.InventoryType.InGame,
            ManualLogSource log = null,
            string tag = "[ResourceHelper]",
            Action<PlayerController> onNotify = null)
        {
            if (!NetworkHelper.IsServer())
            {
                log?.LogWarning($"{tag} GiveStartingResources called on non-server — skipping.");
                return;
            }

            if (pc == null)
            {
                log?.LogError($"{tag} GiveStartingResources: PlayerController is null.");
                return;
            }

            int idx = GetIdx(pc);
            if (idx < 0)
            {
                log?.LogError($"{tag} GiveStartingResources: could not resolve player IDX.");
                return;
            }

            if (_resourcesGivenTo.Contains(idx))
            {
                log?.LogInfo($"{tag} Player idx={idx} already received resources, skipping.");
                return;
            }

            ApplyResources(pc, materials, skillPoints, inventoryType, log, tag);
            _resourcesGivenTo.Add(idx);

            // Use the passed monoBehaviour as the coroutine host.
            // Callers should pass a DontDestroyOnLoad object (e.g. the BepInEx
            // plugin instance) so the coroutine survives scene transitions.
            monoBehaviour.StartCoroutine(
                SyncAndVerify(monoBehaviour, pc, idx, materials, skillPoints, inventoryType,
                              log, tag, onNotify, retryCount: 0));
        }

        // ── internals ───────────────────────────────────────────────────────────

        private static void ApplyResources(
            PlayerController pc,
            IList<MaterialGrant> materials,
            int skillPoints,
            MaterialInventoryManager.InventoryType inventoryType,
            ManualLogSource log,
            string tag)
        {
            string name = GetPlayerName(pc);

            // Skill points
            if (skillPoints > 0)
            {
                try
                {
                    pc.data.AddSkillPoint(skillPoints);
                    log?.LogInfo($"{tag} [{name}] AddSkillPoint({skillPoints}) OK");
                }
                catch (Exception ex)
                {
                    log?.LogError($"{tag} [{name}] AddSkillPoint FAILED: {ex.Message}");
                }
            }

            // Materials
            var matMgr = pc?.data?.MaterialInventoryManager;
            if (matMgr == null)
            {
                log?.LogError($"{tag} [{name}] MaterialInventoryManager is null — cannot give materials.");
                return;
            }

            foreach (var grant in materials)
            {
                try
                {
                    matMgr.AddMaterial(inventoryType, grant.ItemId, grant.Amount);
                    log?.LogInfo($"{tag} [{name}] AddMaterial {grant.Label} id={grant.ItemId} amount={grant.Amount} OK");
                }
                catch (Exception ex)
                {
                    log?.LogError($"{tag} [{name}] AddMaterial {grant.Label} FAILED: {ex.Message}");
                }
            }
        }

        private static IEnumerator SyncAndVerify(
            MonoBehaviour coroutineHost,
            PlayerController pc,
            int idx,
            IList<MaterialGrant> materials,
            int skillPoints,
            MaterialInventoryManager.InventoryType inventoryType,
            ManualLogSource log,
            string tag,
            Action<PlayerController> onNotify,
            int retryCount)
        {
            string name = GetPlayerName(pc);

            // Wait for Fusion to replicate the [Networked] NetworkDictionary
            // to all clients before we push the RPC.
            yield return new WaitForSeconds(SYNC_DELAY_SECONDS);

            // Send Rpc_SnycToLocalData (typo is in original game code) on the
            // correct NetworkBehaviour for this inventory type.
            // This RPC is RpcSources.All → RpcTargets.All, so calling it from
            // the server broadcasts to every client.  Each client then calls
            // SyncToLocalData() which copies the [Networked] dict into the
            // local (non-networked) MaterialInventory C# Dictionary.
            var netBehaviour = GetMaterialNetwork(pc, inventoryType, log, tag);
            if (netBehaviour != null)
            {
                try
                {
                    var rpcMethod = netBehaviour.GetType()
                        .GetMethod("Rpc_SnycToLocalData", BindingFlags.Public | BindingFlags.Instance);
                    if (rpcMethod != null)
                    {
                        rpcMethod.Invoke(netBehaviour, null);
                        log?.LogInfo($"{tag} [{name}] Rpc_SnycToLocalData sent (inventoryType={inventoryType})");
                    }
                    else
                    {
                        log?.LogWarning($"{tag} [{name}] Rpc_SnycToLocalData method not found on {netBehaviour.GetType().Name}");
                    }
                }
                catch (Exception ex)
                {
                    log?.LogError($"{tag} [{name}] Rpc_SnycToLocalData invoke error: {ex.Message}");
                }
            }

            // Wait for the RPC to complete its round-trip before we verify.
            yield return new WaitForSeconds(VERIFY_DELAY_SECONDS);

            // ── Verification ────────────────────────────────────────────────
            // We verify against the server-authoritative [Networked] NetworkDictionary,
            // not the local C# Dictionary.  This is the strongest guarantee we can
            // make without client-side mod code: if the NetworkDictionary holds the
            // correct values, Fusion will replicate them to every client.
            bool verified = VerifyResources(pc, materials, skillPoints, inventoryType, log, tag);

            if (verified)
            {
                log?.LogInfo($"{tag} [{name}] Verification PASSED (attempt {retryCount + 1})");
                onNotify?.Invoke(pc);
            }
            else if (retryCount < MAX_RETRIES - 1)
            {
                log?.LogWarning($"{tag} [{name}] Verification FAILED (attempt {retryCount + 1}/{MAX_RETRIES}) — retrying...");
                // Allow re-entry for this player.
                _resourcesGivenTo.Remove(idx);
                // Re-apply and start a new verify cycle.
                ApplyResources(pc, materials, skillPoints, inventoryType, log, tag);
                _resourcesGivenTo.Add(idx);
                coroutineHost.StartCoroutine(
                    SyncAndVerify(coroutineHost, pc, idx, materials, skillPoints, inventoryType,
                                  log, tag, onNotify, retryCount + 1));
            }
            else
            {
                log?.LogError(
                    $"{tag} [{name}] Verification FAILED after {MAX_RETRIES} attempts — giving up. " +
                    $"Player may not have received starting resources.");
            }
        }

        private static bool VerifyResources(
            PlayerController pc,
            IList<MaterialGrant> materials,
            int skillPoints,
            MaterialInventoryManager.InventoryType inventoryType,
            ManualLogSource log,
            string tag)
        {
            string name = GetPlayerName(pc);
            bool allOk = true;

            // ── Skill-point check ────────────────────────────────────────────
            // pc.data.SkillData.SkillPoint reads the local (server-side) value
            // which was written directly by AddSkillPoint() via the [Networked]
            // property — no RPC needed, Fusion auto-replicates it.
            if (skillPoints > 0)
            {
                try
                {
                    int actual = pc.data?.SkillData?.SkillPoint ?? -1;
                    if (actual >= skillPoints)
                    {
                        log?.LogInfo($"{tag} [{name}] VERIFY skill points: {actual} >= {skillPoints} OK");
                    }
                    else
                    {
                        log?.LogWarning($"{tag} [{name}] VERIFY skill points: {actual} < {skillPoints} FAIL");
                        allOk = false;
                    }
                }
                catch (Exception ex)
                {
                    log?.LogError($"{tag} [{name}] VERIFY skill points error: {ex.Message}");
                    allOk = false;
                }
            }

            // ── Material checks via NetworkDictionary ────────────────────────
            // We read from the server-authoritative [Networked] NetworkDictionary
            // (via GetMaterialAmount) rather than the local MaterialInventoryDic.
            // This is the ground truth that Fusion replicates to all clients.
            var netBehaviour = GetMaterialNetwork(pc, inventoryType, log, tag);
            if (netBehaviour == null)
            {
                log?.LogError($"{tag} [{name}] VERIFY: could not get MaterialInventoryNetwork — treating as failure.");
                return false;
            }

            foreach (var grant in materials)
            {
                try
                {
                    int actual = netBehaviour.GetMaterialAmount(grant.ItemId);
                    if (actual >= grant.Amount)
                    {
                        log?.LogInfo($"{tag} [{name}] VERIFY {grant.Label}: {actual} >= {grant.Amount} OK");
                    }
                    else
                    {
                        log?.LogWarning($"{tag} [{name}] VERIFY {grant.Label}: {actual} < {grant.Amount} FAIL");
                        allOk = false;
                    }
                }
                catch (Exception ex)
                {
                    log?.LogError($"{tag} [{name}] VERIFY {grant.Label} error: {ex.Message}");
                    allOk = false;
                }
            }

            return allOk;
        }

        // ── Helpers ─────────────────────────────────────────────────────────────

        /// <summary>
        /// Returns the MaterialInventoryNetwork component for the requested inventory type.
        /// Uses reflection to access private fields on MaterialInventoryManager.
        /// </summary>
        private static MaterialInventoryNetwork GetMaterialNetwork(
            PlayerController pc,
            MaterialInventoryManager.InventoryType inventoryType,
            ManualLogSource log,
            string tag)
        {
            var matMgr = pc?.data?.MaterialInventoryManager;
            if (matMgr == null)
            {
                log?.LogError($"{tag} GetMaterialNetwork: MaterialInventoryManager is null.");
                return null;
            }

            // InGameMaterialNetwork is a public property — use it directly.
            if (inventoryType == MaterialInventoryManager.InventoryType.InGame)
                return matMgr.InGameMaterialNetwork;

            // Main inventory network is a private field — reflect it.
            try
            {
                var field = matMgr.GetType().GetField(
                    "_mainMaterialInventoryNetwork",
                    BindingFlags.NonPublic | BindingFlags.Instance);
                return field?.GetValue(matMgr) as MaterialInventoryNetwork;
            }
            catch (Exception ex)
            {
                log?.LogError($"{tag} GetMaterialNetwork (Main) reflection error: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// Returns the player's network IDX (stable per-session identifier).
        /// Returns -1 if unavailable.
        /// </summary>
        private static int GetIdx(PlayerController pc)
        {
            try { return pc?.network?.GetIDX() ?? -1; }
            catch { return -1; }
        }

        private static string GetPlayerName(PlayerController pc)
        {
            try { return pc?.network?.GetPlayerName() ?? pc?.GetInstanceID().ToString() ?? "?"; }
            catch { return "?"; }
        }
    }
}
