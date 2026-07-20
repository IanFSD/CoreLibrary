using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace CoreLibrary
{
    /// <summary>
    /// Replaces ItemScriptableObject.ItemSprite entries in the ItemLibraryScriptableObject
    /// dictionary at DataManager.Awake time. Register replacements before that event fires
    /// (e.g. in your own Plugin.Awake); they are all applied in one pass.
    ///
    /// Usage:
    ///   SpriteSwapper.Replace("213", myTexture2D);
    ///   SpriteSwapper.Replace("213", mySprite);
    ///   SpriteSwapper.CopyFrom(targetId: "213", sourceId: "201");
    /// </summary>
    public static class SpriteSwapper
    {
        // Key = item ID string (e.g. "213"). Value = factory called at apply time.
        private static readonly Dictionary<string, Func<DataManager, Sprite>> _pending =
            new Dictionary<string, Func<DataManager, Sprite>>(StringComparer.Ordinal);

        // Reflection cache
        private static FieldInfo  _dictField;
        private static MethodInfo _getItemLibraryMethod;
        private static PropertyInfo _spriteProp;

        // ── Public API ──────────────────────────────────────────────────────

        /// <summary>
        /// Replace the sprite for <paramref name="itemId"/> with a sprite built from
        /// <paramref name="texture"/>. Pivot is centred; pixels-per-unit = 100.
        /// </summary>
        public static void Replace(string itemId, Texture2D texture)
        {
            if (string.IsNullOrEmpty(itemId)) throw new ArgumentNullException(nameof(itemId));
            if (texture == null)              throw new ArgumentNullException(nameof(texture));

            _pending[itemId] = _ => Sprite.Create(
                texture,
                new Rect(0f, 0f, texture.width, texture.height),
                new Vector2(0.5f, 0.5f),
                pixelsPerUnit: 100f);

            Plugin.Logger.LogInfo($"[SpriteSwapper] Registered texture replacement for item '{itemId}'.");
        }

        /// <summary>
        /// Replace the sprite for <paramref name="itemId"/> with an already-constructed
        /// <see cref="Sprite"/> instance.
        /// </summary>
        public static void Replace(string itemId, Sprite sprite)
        {
            if (string.IsNullOrEmpty(itemId)) throw new ArgumentNullException(nameof(itemId));
            if (sprite == null)               throw new ArgumentNullException(nameof(sprite));

            _pending[itemId] = _ => sprite;
            Plugin.Logger.LogInfo($"[SpriteSwapper] Registered sprite replacement for item '{itemId}'.");
        }

        /// <summary>
        /// Copy the sprite from an existing item (<paramref name="sourceId"/>) onto
        /// <paramref name="targetId"/> at DataManager.Awake time. Zero cost — no file
        /// loading; reuses an already-loaded in-game Sprite reference.
        /// </summary>
        public static void CopyFrom(string targetId, string sourceId)
        {
            if (string.IsNullOrEmpty(targetId)) throw new ArgumentNullException(nameof(targetId));
            if (string.IsNullOrEmpty(sourceId)) throw new ArgumentNullException(nameof(sourceId));

            _pending[targetId] = dm => GetSpriteFromItem(dm, sourceId);
            Plugin.Logger.LogInfo($"[SpriteSwapper] Registered copy '{sourceId}' → '{targetId}'.");
        }

        // ── Called by GamePatches.DataManagerAwakePatch ─────────────────────

        internal static void ApplyAll(DataManager dataManager)
        {
            if (_pending.Count == 0) return;

            var dict = GetItemDictionary(dataManager);
            if (dict == null)
            {
                Plugin.Logger.LogError("[SpriteSwapper] Could not get item dictionary — replacements skipped.");
                return;
            }

            int applied = 0;
            foreach (var kvp in _pending)
            {
                string itemId = kvp.Key;
                try
                {
                    if (!dict.Contains(itemId))
                    {
                        Plugin.Logger.LogWarning($"[SpriteSwapper] Item '{itemId}' not found — skipping.");
                        continue;
                    }

                    var itemSo = dict[itemId];
                    if (itemSo == null) continue;

                    var sprite = kvp.Value(dataManager);
                    if (sprite == null)
                    {
                        Plugin.Logger.LogWarning($"[SpriteSwapper] Sprite factory returned null for '{itemId}' — skipping.");
                        continue;
                    }

                    SetSprite(itemSo, sprite);
                    applied++;
                    Plugin.Logger.LogInfo($"[SpriteSwapper] Applied replacement for item '{itemId}'.");
                }
                catch (Exception ex)
                {
                    Plugin.Logger.LogError($"[SpriteSwapper] Error applying '{itemId}': {ex.Message}");
                }
            }

            Plugin.Logger.LogInfo($"[SpriteSwapper] Applied {applied}/{_pending.Count} replacement(s).");
        }

        // ── Helpers ─────────────────────────────────────────────────────────

        private static System.Collections.IDictionary GetItemDictionary(DataManager dataManager)
        {
            try
            {
                // Mirrors CustomItemHelper.InjectItem — uses reflection to avoid
                // pulling in Sirenix.Serialization through the generic constraint chain.
                var itemLibraryType = Type.GetType("Toked.Crafting.ItemLibraryScriptableObject, Assembly-CSharp");
                if (itemLibraryType == null) return null;

                _getItemLibraryMethod ??= typeof(DataManager)
                    .GetMethod("Get")
                    ?.MakeGenericMethod(itemLibraryType);

                var itemLibrary = _getItemLibraryMethod?.Invoke(dataManager, null);
                if (itemLibrary == null) return null;

                _dictField ??= FindField(itemLibrary.GetType(), "_dataDictionary");
                return _dictField?.GetValue(itemLibrary) as System.Collections.IDictionary;
            }
            catch (Exception ex)
            {
                Plugin.Logger.LogError($"[SpriteSwapper] GetItemDictionary: {ex.Message}");
                return null;
            }
        }

        private static void SetSprite(object itemSo, Sprite sprite)
        {
            _spriteProp ??= itemSo.GetType()
                .GetProperty("ItemSprite", BindingFlags.Public | BindingFlags.Instance);
            _spriteProp?.SetValue(itemSo, sprite);
        }

        internal static Sprite GetSpriteFromItem(DataManager dataManager, string sourceItemId)
        {
            try
            {
                var dict = GetItemDictionary(dataManager);
                if (dict == null || !dict.Contains(sourceItemId)) return null;

                var src = dict[sourceItemId];
                if (src == null) return null;

                _spriteProp ??= src.GetType()
                    .GetProperty("ItemSprite", BindingFlags.Public | BindingFlags.Instance);
                return _spriteProp?.GetValue(src) as Sprite;
            }
            catch (Exception ex)
            {
                Plugin.Logger.LogWarning($"[SpriteSwapper] GetSpriteFromItem '{sourceItemId}': {ex.Message}");
                return null;
            }
        }

        private static FieldInfo FindField(Type type, string name)
        {
            const BindingFlags flags =
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            while (type != null && type != typeof(object))
            {
                var fi = type.GetField(name, flags);
                if (fi != null) return fi;
                type = type.BaseType;
            }
            return null;
        }
    }
}
