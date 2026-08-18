using System;
using HarmonyLib;
using DarkTonic.MasterAudio;
using _Modules.Player.Data;
using _Modules.CharacterSkin;
using _Modules.CharacterSkin.Scripts;

namespace CoreLibrary
{
    [HarmonyPatch(typeof(DataManager), "Awake")]
    public static class DataManagerAwakePatch
    {
        static void Postfix(DataManager __instance)
        {
            // Reset per-session supply tracker so players can receive supplies
            // again on each new run (fires on lobby load and mission-to-lobby return).
            StartingSuppliesHelper.ResetSession();

            // Apply any pending item sprite replacements now that the item library is loaded.
            SpriteSwapper.ApplyAll(__instance);

            GameEvents.FireDataManagerAwake();
        }
    }

    [HarmonyPatch(typeof(MasterAudio), "Awake")]
    public static class MasterAudioAwakePatch
    {
        static void Postfix()
        {
            // Apply any pending audio clip replacements now that MasterAudio Sound
            // Groups have been populated by its own Awake.
            AudioSwapper.ApplyAll();
        }
    }

    /// <summary>
    /// Injects pending custom skins and colour palettes into SkinManager's
    /// libraries.  Runs during SkinManager.Awake — before SkinControllerUI.Start()
    /// reads DataList, so the wardrobe UI discovers injected entries.
    /// </summary>
    [HarmonyPatch(typeof(SkinManager), "Awake")]
    public static class SkinManagerAwakePatch
    {
        static void Postfix(SkinManager __instance)
        {
            CustomSkinHelper.ApplyPendingSkins(__instance);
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

    // ── Skin fallback patches ────────────────────────────────────────────
    //
    // When a remote player's skin ID doesn't exist in this client's
    // SkinManager libraries (e.g. modded skin on a vanilla client, or
    // missing asset), the SkinManager lookup returns null.  Without these
    // patches the null propagates into PlayerSkinData's cached fields,
    // causing invisible body parts or NullRefs in GetMaterialSkin().
    //
    // Each postfix checks if the getter returned null and replaces it
    // with the default skin for the player index, guaranteeing every
    // player always has a valid skin applied.

    [HarmonyPatch(typeof(PlayerSkinData), nameof(PlayerSkinData.GetHeadSkin))]
    public static class PlayerSkinDataGetHeadSkinFallback
    {
        [HarmonyPostfix]
        static void Postfix(ref CharacterSkinData __result, PlayerSkinData __instance)
        {
            if (__result == null)
            {
                int idx = __instance.GetComponent<PlayerController>()?.network?.playerIdx ?? 0;
                __result = SkinManager.Instance.GetDefaultHeroSkinByIndex(idx);
            }
        }
    }

    [HarmonyPatch(typeof(PlayerSkinData), nameof(PlayerSkinData.GetBodySkin))]
    public static class PlayerSkinDataGetBodySkinFallback
    {
        [HarmonyPostfix]
        static void Postfix(ref CharacterSkinData __result, PlayerSkinData __instance)
        {
            if (__result == null)
            {
                int idx = __instance.GetComponent<PlayerController>()?.network?.playerIdx ?? 0;
                __result = SkinManager.Instance.GetDefaultHeroSkinByIndex(idx);
            }
        }
    }

    [HarmonyPatch(typeof(PlayerSkinData), nameof(PlayerSkinData.GetMaterialSkin), new Type[] { })]
    public static class PlayerSkinDataGetMaterialSkinFallback
    {
        [HarmonyPostfix]
        static void Postfix(ref SkinColorPaletteScriptableObject __result, PlayerSkinData __instance)
        {
            if (__result == null)
            {
                int idx = __instance.GetComponent<PlayerController>()?.network?.playerIdx ?? 0;
                __result = SkinManager.Instance.GetDefaultHeroSkinByIndex(idx)?.skinColorPaletteSo;
            }
        }
    }

    [HarmonyPatch(typeof(PlayerSkinData), nameof(PlayerSkinData.GetSkinColorSo))]
    public static class PlayerSkinDataGetSkinColorSoFallback
    {
        [HarmonyPostfix]
        static void Postfix(ref SkinColorScriptableObject __result)
        {
            if (__result == null)
            {
                __result = SkinManager.Instance.GetHeroSkinColorSOByIndex(0);
            }
        }
    }
}
