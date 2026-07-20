using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.U2D.Animation;
using _Modules.CharacterSkin;
using _Modules.CharacterSkin.Scripts;
using _Modules.GameSystem.BaseScripts;

namespace CoreLibrary
{
    /// <summary>
    /// Registers custom character skins and color palettes into the game's wardrobe
    /// system.  Call <see cref="RegisterSkin"/> / <see cref="RegisterColorPalette"/>
    /// in your <c>Plugin.Awake</c> (before <c>SkinManager.Awake</c> fires).  All
    /// pending entries are injected in one pass when SkinManager initialises.
    ///
    /// <para><b>Multiplayer note:</b> custom skins only render when <i>all</i>
    /// players in the room have the same mod installed.  Vanilla clients gracefully
    /// fall back to the default skin for unknown IDs (no crash, no invisible
    /// player).</para>
    /// </summary>
    public static class CustomSkinHelper
    {
        // ── Pending registrations ──────────────────────────────────────────

        private static readonly List<CustomSkinDefinition> _pendingSkins = new();
        private static readonly List<SkinColorPaletteDefinition> _pendingPalettes = new();

        // ── Public API ──────────────────────────────────────────────────────

        /// <summary>
        /// Register a custom skin to appear in the wardrobe.
        /// Call in <c>Plugin.Awake</c> before <c>SkinManager</c> initialises.
        /// </summary>
        public static void RegisterSkin(CustomSkinDefinition definition)
        {
            if (definition == null) throw new ArgumentNullException(nameof(definition));
            if (string.IsNullOrEmpty(definition.SkinId))
                throw new ArgumentException("SkinId is required.", nameof(definition));

            _pendingSkins.Add(definition);
            Plugin.Logger.LogInfo($"[CustomSkinHelper] Registered skin '{definition.SkinId}'.");
        }

        /// <summary>
        /// Register a custom colour palette to appear in the wardrobe colour panel.
        /// Call in <c>Plugin.Awake</c> before <c>SkinManager</c> initialises.
        /// </summary>
        public static void RegisterColorPalette(SkinColorPaletteDefinition definition)
        {
            if (definition == null) throw new ArgumentNullException(nameof(definition));
            if (string.IsNullOrEmpty(definition.ColorId))
                throw new ArgumentException("ColorId is required.", nameof(definition));

            _pendingPalettes.Add(definition);
            Plugin.Logger.LogInfo($"[CustomSkinHelper] Registered colour palette '{definition.ColorId}'.");
        }

        /// <summary>
        /// Creates a <see cref="SpriteLibraryAsset"/> from a label → sprite dictionary.
        /// Use the default <paramref name="category"/> (<c>"Default"</c>) unless you
        /// need multi-category separation.
        /// </summary>
        public static SpriteLibraryAsset CreateSpriteLibraryAsset(
            Dictionary<string, Sprite> labelToSprite, string category = "Default")
        {
            if (labelToSprite == null) throw new ArgumentNullException(nameof(labelToSprite));

            var asset = ScriptableObject.CreateInstance<SpriteLibraryAsset>();
            foreach (var kvp in labelToSprite)
            {
                if (kvp.Value != null)
                    asset.AddCategoryLabel(kvp.Value, category, kvp.Key);
            }
            return asset;
        }

        /// <summary>
        /// Creates a <see cref="SpriteLibraryAsset"/> from a sprite-sheet texture.
        /// Sprites are split left → right, top → bottom.  <paramref name="labels"/>
        /// must contain one entry per cell in the same order.
        /// </summary>
        public static SpriteLibraryAsset CreateSpriteLibraryAssetFromSheet(
            Texture2D sheet,
            int spriteWidth,
            int spriteHeight,
            string[] labels,
            string category = "Default")
        {
            if (sheet == null) throw new ArgumentNullException(nameof(sheet));
            if (labels == null || labels.Length == 0)
                throw new ArgumentException("Labels array must not be empty.", nameof(labels));

            var asset = ScriptableObject.CreateInstance<SpriteLibraryAsset>();
            int cols = sheet.width / spriteWidth;
            int ppu = 100;

            for (int i = 0; i < labels.Length; i++)
            {
                int col = i % cols;
                int row = i / cols;
                int x = col * spriteWidth;
                int y = sheet.height - (row + 1) * spriteHeight; // top-down

                var sprite = Sprite.Create(
                    sheet,
                    new Rect(x, y, spriteWidth, spriteHeight),
                    new Vector2(0.5f, 0.5f),
                    ppu);

                asset.AddCategoryLabel(sprite, category, labels[i]);
            }

            Plugin.Logger.LogInfo(
                $"[CustomSkinHelper] Created SpriteLibraryAsset from sheet " +
                $"({sheet.width}×{sheet.height}, {labels.Length} labels, " +
                $"{cols} cols).");
            return asset;
        }

        /// <summary>
        /// Clones an existing <see cref="SpriteLibraryAsset"/>, replacing every
        /// sprite via a callback.  The callback receives
        /// <c>(category, label, originalSprite)</c> and must return the replacement
        /// sprite (or <c>null</c> to skip that entry).
        ///
        /// <para>This is the <b>safest</b> way for mod authors to create a skin:
        /// clone the default skin's library and swap sprites — the label structure
        /// is guaranteed to match the animations.</para>
        /// </summary>
        public static SpriteLibraryAsset CloneSpriteLibraryAsset(
            SpriteLibraryAsset source,
            Func<string, string, Sprite, Sprite> spriteReplacer)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (spriteReplacer == null) throw new ArgumentNullException(nameof(spriteReplacer));

            var newAsset = ScriptableObject.CreateInstance<SpriteLibraryAsset>();

            foreach (string category in source.GetCategoryNames())
            {
                foreach (string label in source.GetCategoryLabelNames(category))
                {
                    Sprite original = source.GetSprite(category, label);
                    Sprite replacement = spriteReplacer(category, label, original);
                    if (replacement != null)
                        newAsset.AddCategoryLabel(replacement, category, label);
                }
            }

            int catCount = 0;
            foreach (string _ in newAsset.GetCategoryNames()) catCount++;
            Plugin.Logger.LogInfo(
                $"[CustomSkinHelper] Cloned SpriteLibraryAsset ({catCount} categories).");
            return newAsset;
        }

        /// <summary>
        /// Returns all labels in a <see cref="SpriteLibraryAsset"/>, grouped by
        /// category.  Useful for debugging and understanding what an existing skin
        /// asset contains.
        /// </summary>
        public static Dictionary<string, List<string>> GetLabels(SpriteLibraryAsset asset)
        {
            var result = new Dictionary<string, List<string>>();
            if (asset == null) return result;

            foreach (string category in asset.GetCategoryNames())
                result[category] = new List<string>(asset.GetCategoryLabelNames(category));

            return result;
        }

        /// <summary>
        /// Returns a flat list of every label across all categories.
        /// </summary>
        public static List<string> GetAllLabels(SpriteLibraryAsset asset)
        {
            var result = new List<string>();
            if (asset == null) return result;

            foreach (string category in asset.GetCategoryNames())
                foreach (string label in asset.GetCategoryLabelNames(category))
                    result.Add(label);

            return result;
        }

        /// <summary>
        /// Logs all labels in a <see cref="SpriteLibraryAsset"/> at INFO level.
        /// Call this on an existing skin's library to see exactly what labels
        /// you need to supply for a replacement skin.
        /// </summary>
        public static void LogLabels(SpriteLibraryAsset asset, string tag = "CustomSkinHelper")
        {
            if (asset == null) { Plugin.Logger.LogWarning($"[{tag}] asset is null."); return; }

            foreach (string category in asset.GetCategoryNames())
            {
                var labels = new List<string>(asset.GetCategoryLabelNames(category));
                Plugin.Logger.LogInfo(
                    $"[{tag}] Category '{category}': {labels.Count} labels — " +
                    string.Join(", ", labels));
            }
        }

        // ── Internal (called by SkinManager.Awake patch) ────────────────────

        internal static void ApplyPendingSkins(SkinManager skinManager)
        {
            if (skinManager == null)
            {
                Plugin.Logger.LogWarning("[CustomSkinHelper] SkinManager is null — skipping.");
                return;
            }

            // Palettes first — skins may reference custom ones.
            if (_pendingPalettes.Count > 0)
                ApplyPendingColorPalettes(skinManager);

            if (_pendingSkins.Count > 0)
                ApplyPendingSkinDefinitions(skinManager);
        }

        /// <summary>
        /// Clears all pending registrations.  Call when returning to the lobby
        /// if you want to re-register (not normally needed since dictionaries
        /// are persistent).
        /// </summary>
        internal static void ResetPending()
        {
            _pendingSkins.Clear();
            _pendingPalettes.Clear();
        }

        // ── Private helpers ─────────────────────────────────────────────────

        private static void ApplyPendingColorPalettes(SkinManager skinManager)
        {
            var library = skinManager.heroColorPaletteLibraryScriptableObject;
            if (library == null)
            {
                Plugin.Logger.LogWarning(
                    "[CustomSkinHelper] heroColorPaletteLibraryScriptableObject is null — palettes skipped.");
                return;
            }

            IDictionary dict = GetDictionary(library);
            if (dict == null)
            {
                Plugin.Logger.LogWarning(
                    "[CustomSkinHelper] Could not get colour palette dictionary — palettes skipped.");
                return;
            }

            int applied = 0;
            foreach (var def in _pendingPalettes)
            {
                try
                {
                    if (dict.Contains(def.ColorId))
                    {
                        Plugin.Logger.LogWarning(
                            $"[CustomSkinHelper] Colour palette '{def.ColorId}' already exists — skipping.");
                        continue;
                    }

                    var so = ScriptableObject.CreateInstance<SkinColorPaletteScriptableObject>();
                    so.name = def.ColorId;
                    so.CharacterColorSkinId       = def.ColorId;
                    so.CharacterColorSkinIdAlias   = def.Alias ?? def.ColorId;
                    so.CharacterColorSkinName      = def.ColorName ?? def.ColorId;
                    so.CharacterColorSkinPreview   = def.PreviewColor;
                    so.CharacterColorSkinMaterial  = def.ColorMaterial;

                    dict[def.ColorId] = so;
                    applied++;
                    Plugin.Logger.LogInfo(
                        $"[CustomSkinHelper] Injected colour palette '{def.ColorId}'.");
                }
                catch (Exception ex)
                {
                    Plugin.Logger.LogError(
                        $"[CustomSkinHelper] Error injecting palette '{def.ColorId}': {ex}");
                }
            }

            Plugin.Logger.LogInfo(
                $"[CustomSkinHelper] Applied {applied}/{_pendingPalettes.Count} colour palette(s).");
        }

        private static void ApplyPendingSkinDefinitions(SkinManager skinManager)
        {
            // Cache the unlock-list field once.
            FieldInfo unlockField = typeof(SkinScriptableObject)
                .GetField("_unlockRequirementList",
                    BindingFlags.Instance | BindingFlags.NonPublic);

            int applied = 0;
            foreach (var def in _pendingSkins)
            {
                try
                {
                    // ── CharacterSkinData ──────────────────────────────────
                    var skinData = new CharacterSkinData
                    {
                        CharacterSkinId             = def.SkinId,
                        CharacterSkinName           = def.SkinName ?? def.SkinId,
                        CharacterSkinNameLocalize   = def.LocalizationKey ?? "",
                        UseColorCharacterPortrait   = false,
                        CharacterPortraitSprite     = def.PortraitSprite,
                        CharacterMiniPortraitSprite = def.MiniPortraitSprite,
                        skinGender                  = def.Gender,
                        headLibraryAsset            = def.HeadLibraryAsset,
                        headAccLibraryAsset         = def.HeadAccLibraryAsset,
                        bodyLibraryAsset            = def.BodyLibraryAsset,
                        bodyAccLibraryAsset         = def.BodyAccLibraryAsset,
                        handLibraryAsset            = def.HandLibraryAsset,
                        hand2LibraryAsset           = def.Hand2LibraryAsset,
                        legLibraryAsset             = def.LegLibraryAsset,
                        leg2LibraryAsset            = def.Leg2LibraryAsset,
                        skinColorPaletteSo          = def.DefaultColorPalette,
                        skinColorPaletteSoList      = def.CompatibleColorPalettes
                                                      ?? new List<SkinColorPaletteScriptableObject>(),
                        headSkinColorPalette        = def.DefaultColorPalette,
                    };

                    // ── SkinScriptableObject ───────────────────────────────
                    var skinSO = ScriptableObject.CreateInstance<SkinScriptableObject>();
                    skinSO.name = def.SkinId;
                    skinSO.CharacterSkinData = skinData;

                    // Ensure _unlockRequirementList is not null so
                    // CheckRequirementUnlock() doesn't throw.
                    unlockField?.SetValue(skinSO,
                        new List<UnlockItemRequirementBaseSO>());

                    // ── Inject into libraries ──────────────────────────────
                    bool injectedHead = false;
                    bool injectedBody = false;

                    if (def.HeadLibraryAsset != null)
                        injectedHead = InjectIntoLibrary(
                            skinManager.heroSkinLibraryScriptableObject,
                            def.SkinId, skinSO);

                    if (def.BodyLibraryAsset != null)
                        injectedBody = InjectIntoLibrary(
                            skinManager.heroBodySkinLibraryScriptableObject,
                            def.SkinId, skinSO);

                    // Fallback: if neither specified, inject into head library
                    // so the skin at least appears in the head panel.
                    if (!injectedHead && !injectedBody)
                        injectedHead = InjectIntoLibrary(
                            skinManager.heroSkinLibraryScriptableObject,
                            def.SkinId, skinSO);

                    if (injectedHead || injectedBody)
                    {
                        applied++;
                        Plugin.Logger.LogInfo(
                            $"[CustomSkinHelper] Injected skin '{def.SkinId}' " +
                            $"(head={injectedHead}, body={injectedBody}).");
                    }
                }
                catch (Exception ex)
                {
                    Plugin.Logger.LogError(
                        $"[CustomSkinHelper] Error injecting skin '{def.SkinId}': {ex}");
                }
            }

            Plugin.Logger.LogInfo(
                $"[CustomSkinHelper] Applied {applied}/{_pendingSkins.Count} skin(s).");
        }

        private static bool InjectIntoLibrary(
            CharacterSkinLibraryScriptableObject library,
            string skinId,
            SkinScriptableObject skinSO)
        {
            if (library == null) return false;

            IDictionary dict = GetDictionary(library);
            if (dict == null) return false;

            if (dict.Contains(skinId))
            {
                Plugin.Logger.LogWarning(
                    $"[CustomSkinHelper] Skin '{skinId}' already exists in library — skipping.");
                return false;
            }

            dict[skinId] = skinSO;
            return true;
        }

        /// <summary>
        /// Walks the type hierarchy to find the private
        /// <c>_dataDictionary</c> field on
        /// <c>ScriptableObjectLibraryDictionaryBase&lt;string, T&gt;</c>.
        /// Returns it as a non-generic <see cref="IDictionary"/> so callers
        /// don't need to know <c>T</c>.
        /// </summary>
        private static IDictionary GetDictionary(object library)
        {
            Type type = library.GetType();
            const BindingFlags flags =
                BindingFlags.Instance | BindingFlags.NonPublic;

            while (type != null && type != typeof(object))
            {
                FieldInfo fi = type.GetField("_dataDictionary", flags);
                if (fi != null)
                    return fi.GetValue(library) as IDictionary;
                type = type.BaseType;
            }
            return null;
        }
    }

    // ════════════════════════════════════════════════════════════════════════
    //  Data classes — populate these and pass to Register* methods.
    // ════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Defines a custom character skin for the wardrobe.
    /// At minimum, supply a <see cref="SkinId"/> and one of
    /// <see cref="HeadLibraryAsset"/> / <see cref="BodyLibraryAsset"/>.
    /// </summary>
    public class CustomSkinDefinition
    {
        // ── Required ───────────────────────────────────────────────────────

        /// <summary>Unique string ID (e.g. <c>"DELTARUNE_KRIS"</c>).
        /// Must be unique across all registered skins.</summary>
        public string SkinId;

        /// <summary>Display name shown in the wardrobe (if not using localisation).</summary>
        public string SkinName;

        /// <summary>
        /// I2 Localisation term key for the display name.
        /// Register it with <c>LocalizationHelper.RegisterTerm(key, translation)</c>.
        /// If empty, <see cref="SkinName"/> is shown as-is.
        /// </summary>
        public string LocalizationKey;

        // ── Sprite libraries (one per body part channel) ────────────────────
        //
        // Create these with:
        //   CustomSkinHelper.CreateSpriteLibraryAsset(...)
        //   CustomSkinHelper.CreateSpriteLibraryAssetFromSheet(...)
        //   CustomSkinHelper.CloneSpriteLibraryAsset(...)
        //
        // The HEAD library is used for the head panel in the wardrobe.
        // The BODY library is used for the body panel.
        // A skin with BOTH will appear in both panels.

        /// <summary>Head sprite library — drives UpperBody/Head rendering.</summary>
        public SpriteLibraryAsset HeadLibraryAsset;

        /// <summary>Head accessory overlay (hat/glasses).  <c>null</c> = no accessory.</summary>
        public SpriteLibraryAsset HeadAccLibraryAsset;

        /// <summary>Body sprite library — drives UpperBody/Body rendering.</summary>
        public SpriteLibraryAsset BodyLibraryAsset;

        /// <summary>Body accessory overlay (vest/armor).  <c>null</c> = none.</summary>
        public SpriteLibraryAsset BodyAccLibraryAsset;

        /// <summary>Left-hand sprite library.</summary>
        public SpriteLibraryAsset HandLibraryAsset;

        /// <summary>Right-hand sprite library.</summary>
        public SpriteLibraryAsset Hand2LibraryAsset;

        /// <summary>Primary leg sprite library — drives LowerBody/Leg rendering.</summary>
        public SpriteLibraryAsset LegLibraryAsset;

        /// <summary>Secondary leg sprite library (used by PlayerCharacterRenderController).</summary>
        public SpriteLibraryAsset Leg2LibraryAsset;

        // ── Portraits (for the wardrobe UI) ────────────────────────────────

        /// <summary>Full-body portrait shown in the wardrobe preview.
        /// <c>null</c> = no portrait (the skin still works, just no image).</summary>
        public Sprite PortraitSprite;

        /// <summary>Small avatar icon shown in HUD/chat.
        /// <c>null</c> = falls back to default.</summary>
        public Sprite MiniPortraitSprite;

        // ── Metadata ───────────────────────────────────────────────────────

        /// <summary>Character gender (affects avatar library lookup).</summary>
        public CharacterSkinData.Gender Gender = CharacterSkinData.Gender.Male;

        /// <summary>
        /// Default colour palette applied when the skin is first selected.
        /// Use an existing <see cref="SkinColorPaletteScriptableObject"/> from
        /// <c>SkinManager.Instance.heroColorPaletteLibraryScriptableObject</c>.
        /// </summary>
        public SkinColorPaletteScriptableObject DefaultColorPalette;

        /// <summary>
        /// All colour palettes this skin supports (shown in the colour panel).
        /// If <c>null</c>, only <see cref="DefaultColorPalette"/> is available.
        /// </summary>
        public List<SkinColorPaletteScriptableObject> CompatibleColorPalettes;
    }

    /// <summary>
    /// Defines a custom colour palette (outfit colour) for the wardrobe.
    /// </summary>
    public class SkinColorPaletteDefinition
    {
        /// <summary>Unique string ID.</summary>
        public string ColorId;

        /// <summary>Alternate matching ID (alias).  <c>null</c> = same as <see cref="ColorId"/>.</summary>
        public string Alias;

        /// <summary>Display name.</summary>
        public string ColorName;

        /// <summary>Preview swatch shown in the wardrobe colour panel.</summary>
        public Color PreviewColor;

        /// <summary>
        /// Material applied to upper/lower body renderers.
        /// Must use a shader that supports the character-skin colour-replacement
        /// properties (e.g. <c>_ReplaceColor1</c>).
        /// </summary>
        public Material ColorMaterial;
    }
}
