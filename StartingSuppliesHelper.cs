using System;
using System.Collections.Generic;
using Toked.Inventory;

namespace CoreLibrary
{
    /// <summary>
    /// Allows mods to register starting supplies that are given to a player
    /// the moment they choose their class in the lobby.
    ///
    /// The host calls ResourceHelper.GiveStartingResources, which handles:
    ///   - Server-only execution
    ///   - Fusion NetworkDictionary write + Rpc_SnycToLocalData broadcast
    ///   - Verify-and-retry (up to 3 attempts)
    ///   - onVerified callback on success (used for in-game notification)
    ///
    /// Usage (in your mod's Plugin.Awake):
    ///
    ///   StartingSuppliesHelper.RegisterLobbySupplies(
    ///       modId:         PluginInfo.PLUGIN_GUID,
    ///       materials:     myMaterialList,
    ///       skillPoints:   5,
    ///       condition:     _ => MyMod.IsActive(),   // optional
    ///       onVerified:    pc => { /* custom notification */ });
    /// </summary>
    public static class StartingSuppliesHelper
    {
        // ── Registration record ──────────────────────────────────────────────────

        private sealed class SupplyRegistration
        {
            public string ModId;
            public IList<MaterialGrant> Materials;
            public int SkillPoints;
            public MaterialInventoryManager.InventoryType InventoryType;
            public Func<PlayerController, bool> Condition;   // null = always give
            public Action<PlayerController> OnVerified;      // null = no custom callback
        }

        private static readonly List<SupplyRegistration> _registrations = new List<SupplyRegistration>();

        // Per-mod, per-player dedup: modId → set of player IDXs that already received
        // supplies this session.  Cleared by ResetSession() on DataManager.Awake.
        private static readonly Dictionary<string, HashSet<int>> _givenTracker =
            new Dictionary<string, HashSet<int>>();

        // ── Public API ───────────────────────────────────────────────────────────

        /// <summary>
        /// Registers a set of supplies to give to every player that chooses a class
        /// in the lobby while this mod is loaded on the host.
        ///
        /// Call once from Plugin.Awake — registrations persist for the lifetime of the
        /// game session; ResetSession only clears the per-player given-tracker, not
        /// the registrations themselves.
        /// </summary>
        /// <param name="modId">Your mod's GUID — used for logging and dedup tracking.</param>
        /// <param name="materials">Materials to grant.</param>
        /// <param name="skillPoints">Skill points to grant (0 = none).</param>
        /// <param name="inventoryType">InGame (mission supplies) or Main.</param>
        /// <param name="condition">
        ///     Optional predicate evaluated at dispatch time.
        ///     Return false to skip this registration for a specific player or game state.
        /// </param>
        /// <param name="onVerified">
        ///     Optional callback invoked after ResourceHelper confirms the grant was
        ///     successfully written to the Fusion NetworkDictionary.
        ///     Use this for mod-specific in-game notifications beyond the default balloon.
        /// </param>
        public static void RegisterLobbySupplies(
            string modId,
            IList<MaterialGrant> materials,
            int skillPoints = 0,
            MaterialInventoryManager.InventoryType inventoryType = MaterialInventoryManager.InventoryType.InGame,
            Func<PlayerController, bool> condition = null,
            Action<PlayerController> onVerified = null)
        {
            if (string.IsNullOrWhiteSpace(modId))
                throw new ArgumentException("modId must not be empty.", nameof(modId));
            if (materials == null || materials.Count == 0)
                throw new ArgumentException("materials must not be null or empty.", nameof(materials));

            _registrations.Add(new SupplyRegistration
            {
                ModId        = modId,
                Materials    = materials,
                SkillPoints  = skillPoints,
                InventoryType = inventoryType,
                Condition    = condition,
                OnVerified   = onVerified,
            });

            Plugin.Logger?.LogInfo($"[StartingSupplies] '{modId}' registered {materials.Count} material grant(s), " +
                                   $"{skillPoints} skill point(s).");
        }

        // ── Internal dispatch ────────────────────────────────────────────────────

        /// <summary>
        /// Called by the CoreLibrary Harmony patch (PlayerSkillDataNetworkSyncPatch)
        /// after a player confirms their class in the lobby.
        /// Server-only; guards are double-checked here.
        /// </summary>
        internal static void DispatchSupplies(PlayerController pc)
        {
            if (_registrations.Count == 0) return;

            int idx;
            string playerName;
            try
            {
                idx        = pc.network.GetIDX();
                playerName = pc.network.GetPlayerName();
            }
            catch (Exception ex)
            {
                Plugin.Logger?.LogError($"[StartingSupplies] DispatchSupplies: could not resolve player info — {ex.Message}");
                return;
            }

            foreach (var reg in _registrations)
            {
                // Condition guard
                try
                {
                    if (reg.Condition != null && !reg.Condition(pc))
                    {
                        Plugin.Logger?.LogDebug($"[StartingSupplies:{reg.ModId}] Condition false for {playerName} — skipping.");
                        continue;
                    }
                }
                catch (Exception ex)
                {
                    Plugin.Logger?.LogError($"[StartingSupplies:{reg.ModId}] Condition threw for {playerName}: {ex.Message}");
                    continue;
                }

                // Per-mod per-player dedup
                if (!_givenTracker.TryGetValue(reg.ModId, out var given))
                    _givenTracker[reg.ModId] = given = new HashSet<int>();

                if (given.Contains(idx))
                {
                    Plugin.Logger?.LogDebug($"[StartingSupplies:{reg.ModId}] Already dispatched to idx={idx} ({playerName}) this session — skipping.");
                    continue;
                }
                given.Add(idx);

                Plugin.Logger?.LogInfo($"[StartingSupplies:{reg.ModId}] Dispatching supplies to {playerName} (idx={idx})...");

                // Capture loop variable for the closure
                var registration = reg;
                ResourceHelper.GiveStartingResources(
                    monoBehaviour: Plugin.Instance,
                    pc:            pc,
                    materials:     registration.Materials,
                    skillPoints:   registration.SkillPoints,
                    inventoryType: registration.InventoryType,
                    log:           Plugin.Logger,
                    tag:           $"[StartingSupplies:{registration.ModId}]",
                    onNotify:      verifiedPc =>
                    {
                        // ── Verification success log ─────────────────────────
                        string name = "(unknown)";
                        try { name = verifiedPc.network.GetPlayerName(); } catch { }
                        int vidx = -1;
                        try { vidx = verifiedPc.network.GetIDX(); } catch { }

                        Plugin.Logger?.LogInfo(
                            $"[StartingSupplies:{registration.ModId}] VERIFIED: " +
                            $"{name} (idx={vidx}) received all supplies successfully.");

                        // ── Default in-game notification (chat balloon) ───────
                        // ChatType.MONOLOGUE (13) + item 9990 shows a localised
                        // speech bubble over the player's head on all clients.
                        // InfiniteDefense registers "Interaction/Monologue-9990"
                        // via LocalizationHelper — if that mod is present the text
                        // reads "Starting supplies received!".
                        try
                        {
                            verifiedPc.network?.ShowBaloonChat(
                                (ChatType)13, 9990, -1, -1, -1, 10);
                        }
                        catch (Exception ex)
                        {
                            Plugin.Logger?.LogWarning(
                                $"[StartingSupplies:{registration.ModId}] ShowBaloonChat failed: {ex.Message}");
                        }

                        // ── Mod-specific callback ────────────────────────────
                        try { registration.OnVerified?.Invoke(verifiedPc); }
                        catch (Exception ex)
                        {
                            Plugin.Logger?.LogError(
                                $"[StartingSupplies:{registration.ModId}] onVerified callback threw: {ex.Message}");
                        }
                    });
            }
        }

        /// <summary>
        /// Clears the per-player given-tracker so supplies can be granted again
        /// on the next run.  Called automatically by CoreLibrary on DataManager.Awake
        /// (which fires on lobby load and on return from a mission).
        /// </summary>
        public static void ResetSession()
        {
            _givenTracker.Clear();
            Plugin.Logger?.LogDebug("[StartingSupplies] Session tracker reset.");
        }
    }
}
