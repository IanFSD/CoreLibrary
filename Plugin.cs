using BepInEx;
using BepInEx.Logging;
using HarmonyLib;

namespace CoreLibrary;

[BepInPlugin("rer.wmo.mods.corelibrary", "Core Library", "1.0.0")]
public class Plugin : BaseUnityPlugin
{
    public static new ManualLogSource Logger;

    private void Awake()
    {
        Logger = base.Logger;
        Logger.LogInfo("=== CORE LIBRARY INITIALIZED ===");
        
        // Apply Harmony patches for localization
        var harmony = new Harmony("rer.wmo.mods.corelibrary");
        harmony.PatchAll();
        Logger.LogInfo("Core Library patches applied successfully!");
    }
}
