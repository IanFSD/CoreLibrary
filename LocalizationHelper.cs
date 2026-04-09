using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;

namespace CoreLibrary
{
    /// <summary>
    /// Shared helper class to inject custom localization terms into I2.Loc system using reflection
    /// Can be used by any mod that needs to register localized text
    /// </summary>
    public static class LocalizationHelper
    {
        private static ManualLogSource Logger => Plugin.Logger;
        private static HashSet<string> _registeredTerms = new HashSet<string>();

        /// <summary>
        /// Registers custom terms in the I2.Loc localization system
        /// </summary>
        /// <param name="termKey">The localization key (e.g., "HealingItem/HealingItem997")</param>
        /// <param name="translation">The translated text for all languages</param>
        public static void RegisterTerm(string termKey, string translation)
        {
            if (_registeredTerms.Contains(termKey))
            {
                Logger.LogInfo($"[Localization] Term '{termKey}' already registered, skipping...");
                return;
            }

            try
            {
                Logger.LogInfo($"[Localization] Registering term: {termKey} = '{translation}'");

                var locManagerType = Type.GetType("I2.Loc.LocalizationManager, Assembly-CSharp-firstpass");
                if (locManagerType == null)
                {
                    Logger.LogWarning("[Localization] LocalizationManager type not found");
                    return;
                }

                var sourcesField = locManagerType.GetField("Sources", BindingFlags.Public | BindingFlags.Static);
                if (sourcesField == null)
                {
                    Logger.LogWarning("[Localization] Sources field not found");
                    return;
                }

                var sources = sourcesField.GetValue(null) as IList;
                if (sources == null || sources.Count == 0)
                {
                    Logger.LogWarning("[Localization] No language sources available yet");
                    return;
                }

                var mainSource = sources[0];
                Logger.LogInfo($"[Localization] Using source: {mainSource.GetType().Name}");

                var termData = AddOrUpdateTerm(mainSource, termKey, translation);
                if (termData != null)
                {
                    _registeredTerms.Add(termKey);
                    Logger.LogInfo($"[Localization] ✓ Registered term: {termKey}");
                }

                // Force localization refresh
                var localizeAllMethod = locManagerType.GetMethod("LocalizeAll", new[] { typeof(bool) });
                localizeAllMethod?.Invoke(null, new object[] { true });
            }
            catch (Exception ex)
            {
                Logger.LogError($"[Localization] Failed to register term '{termKey}': {ex.Message}");
            }
        }

        /// <summary>
        /// Convenience method for registering item localization (name and description)
        /// </summary>
        /// <param name="itemId">The item ID</param>
        /// <param name="itemName">The item name</param>
        /// <param name="itemDescription">The item description</param>
        public static void RegisterItemLocalization(string itemId, string itemName, string itemDescription)
        {
            string nameTerm = $"HealingItem/HealingItem{itemId}";
            string descTerm = $"HealingItem/DscHealingItem{itemId}";
            
            RegisterTerm(nameTerm, itemName);
            RegisterTerm(descTerm, itemDescription);
        }

        private static object AddOrUpdateTerm(object source, string termKey, string translation)
        {
            try
            {
                var sourceType = source.GetType();

                // Check if term already exists
                var getTermDataMethod = sourceType.GetMethod("GetTermData", new[] { typeof(string) });
                var existingTerm = getTermDataMethod?.Invoke(source, new object[] { termKey });
                
                if (existingTerm != null)
                {
                    Logger.LogInfo($"[Localization] Term '{termKey}' already exists, updating...");
                    
                    var termType = existingTerm.GetType();
                    var languagesField = termType.GetField("Languages");
                    if (languagesField != null)
                    {
                        var languages = languagesField.GetValue(existingTerm) as string[];
                        if (languages != null && languages.Length > 0)
                        {
                            languages[0] = translation;
                            if (languages.Length > 1)
                            {
                                languages[1] = translation;
                            }
                            languagesField.SetValue(existingTerm, languages);
                        }
                    }
                    return existingTerm;
                }

                // Add new term
                Logger.LogInfo($"[Localization] Creating new term: {termKey}");
                
                // Get all AddTerm methods to find the right one
                var allAddTermMethods = sourceType.GetMethods()
                    .Where(m => m.Name == "AddTerm")
                    .ToArray();
                
                Logger.LogInfo($"[Localization] Found {allAddTermMethods.Length} AddTerm methods");
                foreach (var method in allAddTermMethods)
                {
                    var parameters = method.GetParameters();
                    var paramString = string.Join(", ", parameters.Select(p => $"{p.ParameterType.Name} {p.Name}"));
                    Logger.LogInfo($"[Localization]   AddTerm({paramString})");
                }
                
                object newTerm = null;
                
                // Try the single parameter version first (most common)
                var addTermMethod = sourceType.GetMethod("AddTerm", new[] { typeof(string) });
                if (addTermMethod != null)
                {
                    try
                    {
                        newTerm = addTermMethod.Invoke(source, new object[] { termKey });
                        Logger.LogInfo($"[Localization] Successfully called AddTerm(string)");
                    }
                    catch (Exception ex)
                    {
                        Logger.LogError($"[Localization] AddTerm(string) failed: {ex.Message}");
                    }
                }
                
                // Try 2-parameter version if single param failed
                if (newTerm == null)
                {
                    addTermMethod = sourceType.GetMethod("AddTerm", new[] { typeof(string), typeof(int) });
                    if (addTermMethod != null)
                    {
                        try
                        {
                            newTerm = addTermMethod.Invoke(source, new object[] { termKey, 0 });
                            Logger.LogInfo($"[Localization] Successfully called AddTerm(string, int)");
                        }
                        catch (Exception ex)
                        {
                            Logger.LogError($"[Localization] AddTerm(string, int) failed: {ex.Message}");
                        }
                    }
                }
                
                if (newTerm != null)
                {
                    var mLanguagesField = sourceType.GetField("mLanguages");
                    var mLanguages = mLanguagesField?.GetValue(source) as IList;
                    int languageCount = mLanguages?.Count ?? 0;
                    
                    var termType = newTerm.GetType();
                    var languagesField = termType.GetField("Languages");
                    if (languagesField != null)
                    {
                        var languages = languagesField.GetValue(newTerm) as string[];
                        if (languages != null)
                        {
                            for (int i = 0; i < languageCount && i < languages.Length; i++)
                            {
                                languages[i] = translation;
                            }
                            languagesField.SetValue(newTerm, languages);
                            Logger.LogInfo($"[Localization] Set translation for {languageCount} languages");
                        }
                    }

                    // Try to update the dictionary - check method signature first
                    try
                    {
                        var updateDictionaryMethod = sourceType.GetMethod("UpdateDictionary");
                        if (updateDictionaryMethod != null)
                        {
                            var parameters = updateDictionaryMethod.GetParameters();
                            Logger.LogInfo($"[Localization] UpdateDictionary has {parameters.Length} parameters");
                            
                            if (parameters.Length == 0)
                            {
                                updateDictionaryMethod.Invoke(source, null);
                                Logger.LogInfo($"[Localization] Called UpdateDictionary()");
                            }
                            else if (parameters.Length == 1 && parameters[0].ParameterType == typeof(bool))
                            {
                                updateDictionaryMethod.Invoke(source, new object[] { true });
                                Logger.LogInfo($"[Localization] Called UpdateDictionary(true)");
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        Logger.LogWarning($"[Localization] UpdateDictionary failed (non-critical): {ex.Message}");
                    }
                }

                return newTerm;
            }
            catch (Exception ex)
            {
                Logger.LogError($"[Localization] Failed to add/update term '{termKey}': {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// Harmony patch to hook into LocalizationManager initialization
        /// This patch exists to ensure the localization system is ready when needed,
        /// but doesn't log to avoid spam since it's called very frequently
        /// </summary>
        [HarmonyPatch]
        public static class LocalizationManagerInitPatch
        {
            static bool Prepare()
            {
                return Type.GetType("I2.Loc.LocalizationManager, Assembly-CSharp-firstpass") != null;
            }

            static MethodBase TargetMethod()
            {
                var type = Type.GetType("I2.Loc.LocalizationManager, Assembly-CSharp-firstpass");
                return type?.GetMethod("InitializeIfNeeded", BindingFlags.Public | BindingFlags.Static);
            }

            static void Postfix()
            {
                // Patch is active but doesn't need to log anything
                // This ensures the localization system is ready when RegisterTerm is called
            }
        }
    }
}
