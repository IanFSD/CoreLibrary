using HarmonyLib;
using _Modules.Player.Data;

namespace CoreLibrary
{
    [HarmonyPatch(typeof(DataManager), "Awake")]
    public static class DataManagerAwakePatch
    {
        static void Postfix()
        {
            // Reset per-session supply tracker so players can receive supplies
            // again on each new run (fires on lobby load and mission-to-lobby return).
            StartingSuppliesHelper.ResetSession();
            GameEvents.FireDataManagerAwake();
        }
    }

    [HarmonyPatch(typeof(PlayerController), "Update")]
    public static class PlayerControllerUpdatePatch
    {
        static void Postfix(PlayerController __instance)
        {
            if (__instance != null && __instance.network.isLocalPlayer)
            {
                GameEvents.FirePlayerUpdate(__instance);
            }
        }
    }

    [HarmonyPatch(typeof(UIGameManager), "ShowInventoryUI")]
    public static class UIGameManagerShowInventoryPatch
    {
        static void Postfix()
        {
            GameEvents.FireInventoryShown();
        }
    }

    /// <summary>
    /// Fires after a player's chosen class has been committed to Fusion's
    /// [Networked] state and synced back to local variables on the server.
    ///
    /// SyncToLocalVariable is called from two places:
    ///   1. PlayerData.Init() — during mission load (LobbyManager.Instance is null here).
    ///   2. PlayerSkillDataNetwork.OnPerkChanged delayed callback — in lobby after class select.
    ///
    /// We guard with LobbyManager.Instance != null so we only fire in the lobby.
    /// The per-mod per-player dedup inside StartingSuppliesHelper prevents double-grants
    /// if SyncToLocalVariable fires more than once per player per lobby session.
    /// </summary>
    [HarmonyPatch(typeof(PlayerSkillDataNetwork), "SyncToLocalVariable")]
    public static class PlayerSkillDataNetworkSyncPatch
    {
        static void Postfix(PlayerSkillDataNetwork __instance)
        {
            // Only run on the server — supplies are server-authoritative.
            if (NetworkGameManager.Instance == null || !NetworkGameManager.Instance.isServer)
                return;

            // Only in lobby — not during mission load.
            if (LobbyManager.Instance == null)
                return;

            var pc = __instance.PlayerController;
            if (pc == null || string.IsNullOrWhiteSpace(pc.data?.CharacterJob))
                return;

            GameEvents.FirePlayerChoseClass(pc);
            StartingSuppliesHelper.DispatchSupplies(pc);
        }
    }
}
