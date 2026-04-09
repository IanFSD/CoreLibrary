using System;
using System.Collections.Generic;
using UnityEngine;
using Toked.Crafting;
using BepInEx.Logging;

namespace CoreLibrary
{
    /// <summary>
    /// Data structure for defining a custom item
    /// </summary>
    public class CustomItemDefinition
    {
        public string ItemId { get; set; }
        public string ItemName { get; set; }
        public string ItemDescription { get; set; }
        public int ItemType { get; set; } = 3; // Default: Health item
        public int ItemCategory { get; set; } = 0; // Default: Medical
        public bool IsUsable { get; set; } = true;
        public bool IsStackable { get; set; } = false;
        public int MaxStack { get; set; } = 10;
        public string SpriteSourceItemId { get; set; } // ID of existing item to copy sprite from
        public Action<object> OnItemUsed { get; set; } // Callback when item is used
    }

    /// <summary>
    /// Data structure for defining a custom recipe
    /// </summary>
    public class CustomRecipeDefinition
    {
        public string RecipeId { get; set; }
        public string ItemId { get; set; } // The item this recipe creates
        public int CraftStation { get; set; } = 1; // 1 = Workbench
        public int RecipeItemType { get; set; } = 1; // 1 = Medicine
        public int RecipeCategory { get; set; } = 0;
        public int CraftAmount { get; set; } = 1;
        public List<RecipeIngredient> Ingredients { get; set; } = new List<RecipeIngredient>();
    }

    /// <summary>
    /// Ingredient for a recipe
    /// </summary>
    public class RecipeIngredient
    {
        public string MaterialId { get; set; }
        public int Amount { get; set; }
    }

    /// <summary>
    /// Helper for creating and registering custom items
    /// </summary>
    public static class CustomItemHelper
    {
        private static ManualLogSource Logger => Plugin.Logger;
        private static Dictionary<string, CustomItemDefinition> _registeredItems = new Dictionary<string, CustomItemDefinition>();
        private static Dictionary<string, CustomRecipeDefinition> _registeredRecipes = new Dictionary<string, CustomRecipeDefinition>();
        private static bool _itemsInjected = false;

        /// <summary>
        /// Register a custom item definition
        /// </summary>
        public static void RegisterItem(CustomItemDefinition itemDef)
        {
            if (_registeredItems.ContainsKey(itemDef.ItemId))
            {
                Logger.LogWarning($"[CustomItems] Item {itemDef.ItemId} already registered, skipping");
                return;
            }

            _registeredItems[itemDef.ItemId] = itemDef;
            Logger.LogInfo($"[CustomItems] Registered item: {itemDef.ItemName} (ID: {itemDef.ItemId})");
        }

        /// <summary>
        /// Register a custom recipe definition
        /// </summary>
        public static void RegisterRecipe(CustomRecipeDefinition recipeDef)
        {
            if (_registeredRecipes.ContainsKey(recipeDef.RecipeId))
            {
                Logger.LogWarning($"[CustomItems] Recipe {recipeDef.RecipeId} already registered, skipping");
                return;
            }

            _registeredRecipes[recipeDef.RecipeId] = recipeDef;
            Logger.LogInfo($"[CustomItems] Registered recipe: {recipeDef.RecipeId}");
        }

        /// <summary>
        /// Get a registered item definition
        /// </summary>
        public static CustomItemDefinition GetItem(string itemId)
        {
            return _registeredItems.TryGetValue(itemId, out var item) ? item : null;
        }

        /// <summary>
        /// Get a registered recipe definition
        /// </summary>
        public static CustomRecipeDefinition GetRecipe(string recipeId)
        {
            return _registeredRecipes.TryGetValue(recipeId, out var recipe) ? recipe : null;
        }

        /// <summary>
        /// Inject all registered items and recipes into the game
        /// Called from DataManager.Awake patch
        /// </summary>
        public static void InjectAllItems(DataManager dataManager)
        {
            if (_itemsInjected)
            {
                return;
            }

            try
            {
                Logger.LogInfo($"[CustomItems] Injecting {_registeredItems.Count} items and {_registeredRecipes.Count} recipes...");

                foreach (var itemDef in _registeredItems.Values)
                {
                    InjectItem(dataManager, itemDef);
                }

                foreach (var recipeDef in _registeredRecipes.Values)
                {
                    InjectRecipe(dataManager, recipeDef);
                }

                _itemsInjected = true;
                Logger.LogInfo("[CustomItems] All items and recipes injected successfully!");
            }
            catch (Exception ex)
            {
                Logger.LogError($"[CustomItems] Failed to inject items: {ex.Message}");
                Logger.LogError($"[CustomItems] Stack trace: {ex.StackTrace}");
            }
        }

        /// <summary>
        /// Inject a single item into the game's ItemLibrary
        /// </summary>
        private static void InjectItem(DataManager dataManager, CustomItemDefinition itemDef)
        {
            try
            {
                var itemType = Type.GetType("Toked.Crafting.ItemScriptableObject, Assembly-CSharp");
                if (itemType == null)
                {
                    Logger.LogError("[CustomItems] Could not find ItemScriptableObject type!");
                    return;
                }

                var item = ScriptableObject.CreateInstance(itemType);

                // Set item properties
                itemType.GetProperty("ID")?.SetValue(item, itemDef.ItemId);
                itemType.GetProperty("Name")?.SetValue(item, itemDef.ItemName);
                itemType.GetProperty("Description")?.SetValue(item, itemDef.ItemDescription);
                itemType.GetProperty("ItemType")?.SetValue(item, itemDef.ItemType);
                itemType.GetProperty("ItemCategory")?.SetValue(item, itemDef.ItemCategory);
                itemType.GetProperty("IsUsable")?.SetValue(item, itemDef.IsUsable);
                itemType.GetProperty("IsStackable")?.SetValue(item, itemDef.IsStackable);
                itemType.GetProperty("MaxStack")?.SetValue(item, itemDef.MaxStack);

                // Copy sprite from source item if specified
                if (!string.IsNullOrEmpty(itemDef.SpriteSourceItemId))
                {
                    var sprite = GetSpriteFromItem(dataManager, itemDef.SpriteSourceItemId);
                    if (sprite != null)
                    {
                        itemType.GetProperty("ItemSprite")?.SetValue(item, sprite);
                    }
                }

                // Set localization IDs
                itemType.GetProperty("ItemNameLocalizeId")?.SetValue(item, $"HealingItem/HealingItem{itemDef.ItemId}");
                itemType.GetProperty("ItemDescriptionLocalizeId")?.SetValue(item, $"HealingItem/DscHealingItem{itemDef.ItemId}");

                // Add to ItemLibrary
                var itemLibraryType = Type.GetType("Toked.Crafting.ItemLibraryScriptableObject, Assembly-CSharp");
                var getMethod = typeof(DataManager).GetMethod("Get");
                var getItemLibrary = getMethod.MakeGenericMethod(itemLibraryType);
                var itemLibrary = getItemLibrary.Invoke(dataManager, null);

                var itemDictField = itemLibraryType.GetField("_dataDictionary",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                var itemDict = itemDictField.GetValue(itemLibrary) as System.Collections.IDictionary;

                if (!itemDict.Contains(itemDef.ItemId))
                {
                    itemDict.Add(itemDef.ItemId, item);
                    Logger.LogInfo($"[CustomItems] Added item to ItemLibrary: {itemDef.ItemName} (ID: {itemDef.ItemId})");

                    // Register localization
                    LocalizationHelper.RegisterItemLocalization(
                        itemDef.ItemId,
                        itemDef.ItemName,
                        itemDef.ItemDescription
                    );
                }
            }
            catch (Exception ex)
            {
                Logger.LogError($"[CustomItems] Failed to inject item {itemDef.ItemId}: {ex.Message}");
            }
        }

        /// <summary>
        /// Inject a single recipe into the game's CraftingRecipesLibrary
        /// </summary>
        private static void InjectRecipe(DataManager dataManager, CustomRecipeDefinition recipeDef)
        {
            try
            {
                var recipeType = Type.GetType("Toked.Crafting.CraftRecipeScriptableObject, Assembly-CSharp");
                if (recipeType == null)
                {
                    Logger.LogError("[CustomItems] Could not find CraftRecipeScriptableObject type!");
                    return;
                }

                var recipe = ScriptableObject.CreateInstance(recipeType);

                // Set recipe properties
                recipeType.GetProperty("ID")?.SetValue(recipe, recipeDef.RecipeId);
                recipeType.GetProperty("CraftStation")?.SetValue(recipe, recipeDef.CraftStation);
                recipeType.GetProperty("RecipeItem")?.SetValue(recipe, recipeDef.RecipeItemType);
                recipeType.GetProperty("RecipeCategory")?.SetValue(recipe, recipeDef.RecipeCategory);
                recipeType.GetProperty("CraftAmount")?.SetValue(recipe, recipeDef.CraftAmount);
                recipeType.GetProperty("ItemCraftId")?.SetValue(recipe, int.Parse(recipeDef.ItemId));
                recipeType.GetProperty("UseCustomCraftingAction")?.SetValue(recipe, false);

                // Set localization IDs
                recipeType.GetProperty("ItemNameLocalizeId")?.SetValue(recipe, $"HealingItem/HealingItem{recipeDef.ItemId}");
                recipeType.GetProperty("ItemDescriptionLocalizeId")?.SetValue(recipe, $"HealingItem/DscHealingItem{recipeDef.ItemId}");

                // Set ingredients
                var ingredientsListType = typeof(List<>).MakeGenericType(typeof(CraftingIngredient));
                var ingredientsList = Activator.CreateInstance(ingredientsListType);
                var addMethod = ingredientsListType.GetMethod("Add");

                var craftMaterialLibraryType = Type.GetType("Toked.Crafting.CraftMaterialLibraryScriptableObject, Assembly-CSharp");
                var getMethod = typeof(DataManager).GetMethod("Get");
                var getMaterialMethod = getMethod.MakeGenericMethod(craftMaterialLibraryType);
                var materialLibrary = getMaterialMethod.Invoke(dataManager, null);
                var getMaterialDataMethod = craftMaterialLibraryType.GetMethod("GetData", new[] { typeof(string) });

                foreach (var ing in recipeDef.Ingredients)
                {
                    var material = getMaterialDataMethod?.Invoke(materialLibrary, new object[] { ing.MaterialId });
                    if (material != null)
                    {
                        var ingredient = new CraftingIngredient
                        {
                            CraftMaterialScriptableObject = material as CraftMaterialScriptableObject,
                            Amount = ing.Amount
                        };
                        addMethod?.Invoke(ingredientsList, new object[] { ingredient });
                    }
                }

                recipeType.GetProperty("CraftingIngredientsList")?.SetValue(recipe, ingredientsList);

                // Copy sprite from the item
                var itemDef = GetItem(recipeDef.ItemId);
                if (itemDef != null && !string.IsNullOrEmpty(itemDef.SpriteSourceItemId))
                {
                    var sprite = GetSpriteFromItem(dataManager, itemDef.SpriteSourceItemId);
                    if (sprite != null)
                    {
                        recipeType.GetProperty("RecipeSprite")?.SetValue(recipe, sprite);
                    }
                }

                // Add to CraftingRecipesLibrary
                var craftingLibraryType = Type.GetType("Toked.Crafting.CraftingRecipesLibraryScriptableObject, Assembly-CSharp");
                var getGenericMethod = getMethod.MakeGenericMethod(craftingLibraryType);
                var craftingLibrary = getGenericMethod.Invoke(dataManager, null);

                var recipeDictField = craftingLibraryType.GetField("_dataDictionary",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                var recipeDict = recipeDictField.GetValue(craftingLibrary) as System.Collections.IDictionary;

                if (!recipeDict.Contains(recipeDef.RecipeId))
                {
                    recipeDict.Add(recipeDef.RecipeId, recipe);
                    Logger.LogInfo($"[CustomItems] Added recipe to CraftingRecipesLibrary: {recipeDef.RecipeId}");
                }
            }
            catch (Exception ex)
            {
                Logger.LogError($"[CustomItems] Failed to inject recipe {recipeDef.RecipeId}: {ex.Message}");
            }
        }

        /// <summary>
        /// Get a sprite from an existing item in the game
        /// </summary>
        private static Sprite GetSpriteFromItem(DataManager dataManager, string sourceItemId)
        {
            try
            {
                var itemLibraryType = Type.GetType("Toked.Crafting.ItemLibraryScriptableObject, Assembly-CSharp");
                var getMethod = typeof(DataManager).GetMethod("Get");
                var getItemLibrary = getMethod.MakeGenericMethod(itemLibraryType);
                var itemLibrary = getItemLibrary.Invoke(dataManager, null);

                var getDataMethod = itemLibraryType.GetMethod("GetData", new[] { typeof(string) });
                var sourceItem = getDataMethod?.Invoke(itemLibrary, new object[] { sourceItemId });

                if (sourceItem != null)
                {
                    var spriteProp = sourceItem.GetType().GetProperty("ItemSprite");
                    return spriteProp?.GetValue(sourceItem) as Sprite;
                }
            }
            catch (Exception ex)
            {
                Logger.LogWarning($"[CustomItems] Could not get sprite from item {sourceItemId}: {ex.Message}");
            }

            return null;
        }
    }
}
