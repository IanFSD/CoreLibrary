using HarmonyLib;

namespace CoreLibrary
{
    [HarmonyPatch(typeof(DataManager), "Awake")]
    public static class DataManagerAwakePatch
    {
        static void Postfix()
        {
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
}
