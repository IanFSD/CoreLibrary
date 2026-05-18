using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Logging;

namespace CoreLibrary
{

    public static class LocalizationHelper
    {
        private static ManualLogSource Logger => Plugin.Logger;
        private static HashSet<string> _registeredTerms = new HashSet<string>();

        // Cached reflection targets — resolved once on first successful RegisterTerm call.
        private static object        _mainSource;
        private static MethodInfo    _getTermDataMethod;
        private static MethodInfo    _addTermMethod;
        private static MethodInfo    _updateDictionaryMethod;
        private static object[]      _updateDictionaryArgs;   // pre-built arg array
        private static FieldInfo     _mLanguagesField;        // source.mLanguages (language count)
        private static FieldInfo     _termLanguagesField;     // TermData.Languages (string[])
        private static MethodInfo    _localizeAllMethod;

        /// <summary>
        /// Resolves all reflection targets from the live LocalizationManager.
        /// Called once; subsequent calls are no-ops if already resolved.
        /// Returns false if the manager or source is not yet available.
        /// </summary>
        private static bool EnsureResolved()
        {
            if (_mainSource != null) return true;

            var locManagerType = Type.GetType("I2.Loc.LocalizationManager, Assembly-CSharp-firstpass");
            if (locManagerType == null) return false;

            var sourcesField = locManagerType.GetField("Sources", BindingFlags.Public | BindingFlags.Static);
            var sources = sourcesField?.GetValue(null) as IList;
            if (sources == null || sources.Count == 0) return false;

            var source     = sources[0];
            var sourceType = source.GetType();

            var addTerm = sourceType.GetMethod("AddTerm", new[] { typeof(string) });
            if (addTerm == null) return false;  // can't proceed without this

            // Resolve UpdateDictionary — prefer bool overload, fall back to no-arg
            MethodInfo updateDict = sourceType.GetMethod("UpdateDictionary", new[] { typeof(bool) });
            object[]   updateArgs;
            if (updateDict != null)
            {
                updateArgs = new object[] { true };
            }
            else
            {
                updateDict = sourceType.GetMethod("UpdateDictionary", Type.EmptyTypes);
                updateArgs = null;
            }

            // Probe TermData.Languages field via a temporary AddTerm call on a dummy key
            FieldInfo termLanguagesField = null;
            try
            {
                var probe = addTerm.Invoke(source, new object[] { "__CoreLibrary_probe__" });
                if (probe != null)
                {
                    termLanguagesField = probe.GetType().GetField("Languages");
                    // Remove the probe term — call RemoveTerm if available, otherwise ignore
                    sourceType.GetMethod("RemoveTerm", new[] { typeof(string) })
                              ?.Invoke(source, new object[] { "__CoreLibrary_probe__" });
                }
            }
            catch { /* non-critical — Languages field lookup has a fallback */ }

            // Commit all cached state atomically
            _mainSource            = source;
            _getTermDataMethod     = sourceType.GetMethod("GetTermData", new[] { typeof(string) });
            _addTermMethod         = addTerm;
            _updateDictionaryMethod = updateDict;
            _updateDictionaryArgs  = updateArgs;
            _mLanguagesField       = sourceType.GetField("mLanguages");
            _termLanguagesField    = termLanguagesField;
            _localizeAllMethod     = locManagerType.GetMethod("LocalizeAll", new[] { typeof(bool) });

            Logger.LogInfo("[Localization] Reflection targets resolved and cached.");
            return true;
        }

        public static void RegisterTerm(string termKey, string translation)
        {
            if (_registeredTerms.Contains(termKey)) return;

            try
            {
                if (!EnsureResolved())
                {
                    Logger.LogWarning($"[Localization] Skipping '{termKey}' — LocalizationManager not ready.");
                    return;
                }

                // If term already exists, just overwrite its translations
                var existingTerm = _getTermDataMethod?.Invoke(_mainSource, new object[] { termKey });
                if (existingTerm != null)
                {
                    SetAllLanguages(existingTerm, translation);
                    _registeredTerms.Add(termKey);
                    return;
                }

                // Add new term
                var newTerm = _addTermMethod.Invoke(_mainSource, new object[] { termKey });
                if (newTerm == null)
                {
                    Logger.LogError($"[Localization] AddTerm returned null for '{termKey}'.");
                    return;
                }

                SetAllLanguages(newTerm, translation);
                _updateDictionaryMethod?.Invoke(_mainSource, _updateDictionaryArgs);
                _localizeAllMethod?.Invoke(null, new object[] { true });

                _registeredTerms.Add(termKey);
                Logger.LogInfo($"[Localization] Registered '{termKey}'.");
            }
            catch (Exception ex)
            {
                Logger.LogError($"[Localization] Failed to register term '{termKey}': {ex.Message}");
            }
        }

        public static void RegisterItemLocalization(string itemId, string itemName, string itemDescription)
        {
            RegisterTerm($"HealingItem/HealingItem{itemId}",    itemName);
            RegisterTerm($"HealingItem/DscHealingItem{itemId}", itemDescription);
        }

        private static void SetAllLanguages(object termData, string translation)
        {
            // Resolve TermData.Languages field lazily if the probe failed earlier
            if (_termLanguagesField == null)
                _termLanguagesField = termData.GetType().GetField("Languages");

            var languages = _termLanguagesField?.GetValue(termData) as string[];
            if (languages == null) return;

            int count = languages.Length;

            // Use the live language count from the source if available
            var mLanguages = _mLanguagesField?.GetValue(_mainSource) as IList;
            if (mLanguages != null) count = Math.Min(mLanguages.Count, languages.Length);

            for (int i = 0; i < count; i++)
                languages[i] = translation;

            _termLanguagesField.SetValue(termData, languages);
        }
    }
}
