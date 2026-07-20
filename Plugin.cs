using BepInEx;
using BepInEx.Logging;
using HarmonyLib;

// CoreLibrary is infrastructure only — it does not change gameplay.
[assembly: CoreLibrary.AffectsGameplay(false)]

namespace CoreLibrary;

[BepInPlugin("rer.wmo.mods.corelibrary", "Core Library", "1.0.0")]
public class Plugin : BaseUnityPlugin
{
    public static new ManualLogSource Logger;

    /// <summary>
    /// Singleton instance. Alive for the entire game session (BepInEx plugin,
    /// implicitly DontDestroyOnLoad). Use as coroutine host for helpers.
    /// </summary>
    public static Plugin Instance { get; private set; }

    private void Awake()
    {
        Instance = this;
        Logger = base.Logger;
        Logger.LogInfo("=== CORE LIBRARY INITIALIZED ===");
        
        var harmony = new Harmony("rer.wmo.mods.corelibrary");
        harmony.PatchAll();
        Logger.LogInfo("Core Library patches applied successfully!");
    }
}
