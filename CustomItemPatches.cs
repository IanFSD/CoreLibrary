using System;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using Toked.Crafting;

namespace CoreLibrary
{
    /// <summary>
    /// Patches for custom item integration
    /// </summary>
    public static class CustomItemPatches
    {
        private static BepInEx.Logging.ManualLogSource Logger => Plugin.Logger;

        /// <summary>
        /// Patch DataManager.Awake to inject custom items
        /// </summary>
        [HarmonyPatch(typeof(DataManager), "Awake")]
        public static class DataManagerAwakePatch
        {
            static void Postfix(DataManager __instance)
            {
                try
                {
                    Logger.LogInfo("[CustomItems] DataManager awakened, injecting custom items...");
                    CustomItemHelper.InjectAllItems(__instance);
                }
                catch (Exception ex)
                {
                    Logger.LogError($"[CustomItems] Failed in DataManager.Awake patch: {ex.Message}");
                }
            }
        }

        /// <summary>
        /// Patch InventoryManager.FunctionItemUse to handle custom item usage
        /// </summary>
        [HarmonyPatch(typeof(InventoryManager), "FunctionItemUse")]
        public static class InventoryManagerFunctionItemUsePatch
        {
            static bool Prefix(InventoryManager __instance, int idxInventory, bool isHealthCheck)
            {
                try
                {
                    var player = __instance.player;
                    var arrInventory = player.data.arrInventory;
                    if (idxInventory < 0 || idxInventory >= arrInventory.Count)
                        return true;

                    var invObj = arrInventory[idxInventory];
                    if (invObj == null || !invObj.IsUsable)
                        return true;

                    var itemId = invObj.ID.ToString();
                    var customItem = CustomItemHelper.GetItem(itemId);

                    if (customItem == null)
                        return true; // Not a custom item, run original

                    Logger.LogInfo($"[CustomItems] Using custom item: {customItem.ItemName}");

                    // Call the custom item's OnItemUsed callback
                    if (customItem.OnItemUsed != null)
                    {
                        customItem.OnItemUsed(invObj);
                    }

                    // Remove one from inventory
                    player.data.RemoveInventory(idxInventory);

                    // Play healing sound effect
                    try
                    {
                        var soundManagerType = Type.GetType("SoundManager, Assembly-CSharp");
                        if (soundManagerType != null)
                        {
                            var instanceProp = soundManagerType.GetProperty("Instance");
                            var soundManager = instanceProp?.GetValue(null);
                            if (soundManager != null)
                            {
                                var playSoundMethod = soundManagerType.GetMethod("PlaySoundHealing");
                                playSoundMethod?.Invoke(soundManager, null);
                            }
                        }
                    }
                    catch (Exception soundEx)
                    {
                        Logger.LogWarning($"[CustomItems] Could not play sound: {soundEx.Message}");
                    }

                    // Show green flash effect
                    try
                    {
                        var imgFlashGreen = GameObject.Find("Canvas/Image Flash Green");
                        if (imgFlashGreen != null)
                        {
                            var flashImage = imgFlashGreen.GetComponent<UnityEngine.UI.Image>();
                            if (flashImage != null)
                            {
                                flashImage.enabled = true;
                                flashImage.color = new Color(flashImage.color.r, flashImage.color.g, flashImage.color.b, 0.1f);
                                player.StartCoroutine(FadeOutFlashGreen(flashImage));
                            }
                        }
                    }
                    catch (Exception flashEx)
                    {
                        Logger.LogWarning($"[CustomItems] Could not show flash: {flashEx.Message}");
                    }

                    return false; // Skip original method
                }
                catch (Exception ex)
                {
                    Logger.LogError($"[CustomItems] Exception in FunctionItemUse: {ex.Message}");
                    return true;
                }
            }

            private static System.Collections.IEnumerator FadeOutFlashGreen(UnityEngine.UI.Image flashImage)
            {
                float duration = 0.6f;
                float elapsed = 0f;
                float startAlpha = 0.1f;

                yield return new WaitForSeconds(0.03f);

                while (elapsed < duration)
                {
                    elapsed += Time.deltaTime;
                    float alpha = Mathf.Lerp(startAlpha, 0f, elapsed / duration);
                    flashImage.color = new Color(flashImage.color.r, flashImage.color.g, flashImage.color.b, alpha);
                    yield return null;
                }

                flashImage.color = new Color(flashImage.color.r, flashImage.color.g, flashImage.color.b, 0f);
                flashImage.enabled = false;
            }
        }

        /// <summary>
        /// Patch CraftingManager.CraftItem to handle custom item crafting
        /// </summary>
        [HarmonyPatch(typeof(CraftingManager), "CraftItem")]
        public static class CraftingManagerCraftItemPatch
        {
            static bool Prefix(CraftingManager __instance, CraftRecipeScriptableObject craftRecipeSO)
            {
                try
                {
                    if (craftRecipeSO == null)
                        return true;

                    var idProp = craftRecipeSO.GetType().GetProperty("ID");
                    var recipeId = idProp?.GetValue(craftRecipeSO) as string;

                    var customRecipe = CustomItemHelper.GetRecipe(recipeId);
                    if (customRecipe == null)
                        return true; // Not a custom recipe, run original

                    Logger.LogInfo($"[CustomItems] Crafting custom recipe: {recipeId}");

                    // Remove materials
                    __instance.RemoveMaterial(craftRecipeSO.CraftingIngredientsList);

                    // Create the custom item
                    var playerData = __instance.PlayerData;
                    var customId = int.Parse(customRecipe.ItemId);

                    // Find empty inventory slot
                    int emptySlot = -1;
                    for (int i = 2; i < playerData.arrInventory.Count; i++)
                    {
                        if (playerData.arrInventory[i].Name == "Null")
                        {
                            emptySlot = i;
                            break;
                        }
                    }

                    if (emptySlot >= 0)
                    {
                        var customItem = CustomItemHelper.GetItem(customRecipe.ItemId);
                        var inventoryItem = new InventoryObject
                        {
                            ID = customId,
                            Name = customItem.ItemName,
                            IdxInventory = emptySlot,
                            ItemType = "HealingItem",
                            IsUsable = customItem.IsUsable,
                            IsCombinable = true,
                            IsOpenable = false,
                            IsEquippable = false,
                            Amount = customRecipe.CraftAmount,
                            MaxItemInSlot = customItem.MaxStack,
                            Ammo = 0,
                            Durability = 0
                        };

                        playerData.arrInventory[emptySlot] = inventoryItem;

                        if (__instance.PlayerController.network.isLocalPlayer)
                        {
                            playerData.InitImageInventoryLocal();

                            if (!UIGameManager.Instance.healingItemImage.enabled)
                            {
                                UIGameManager.Instance.SetHealingShortcutSprite(DataManager.Instance.GetItemSprite(customRecipe.ItemId));
                                playerData.idHealing = customId;
                                __instance.PlayerController.inventoryManager.txtAmountHealingItem.text = playerData.FindTotalInventory(customId).ToString();
                            }

                            __instance.PlayerController.network.ExecAddInventory(customId, emptySlot, customRecipe.CraftAmount);
                        }

                        Logger.LogInfo($"[CustomItems] Created {customItem.ItemName} at slot {emptySlot}");
                        return false;
                    }

                    // No space, spawn on ground
                    Logger.LogInfo("[CustomItems] No inventory space, spawning on ground");
                    __instance.PlayerController.network.SetSpawnItemAmount(customId, __instance.PlayerController.weaponPos.position, customRecipe.CraftAmount, isSpread: true);
                    return false;
                }
                catch (Exception ex)
                {
                    Logger.LogError($"[CustomItems] Exception in CraftItem: {ex.Message}");
                    return true;
                }
            }
        }
    }
}
