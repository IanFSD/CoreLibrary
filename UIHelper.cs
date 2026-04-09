using UnityEngine;

namespace CoreLibrary
{
    public static class UIHelper
    {
        public static Transform GetInventoryTransform()
        {
            return UIGameManager.Instance?.uiInventory?.transform;
        }

        public static bool IsInventoryOpen()
        {
            var inv = UIGameManager.Instance?.uiInventory;
            return inv != null && inv.gameObject.activeSelf;
        }
    }
}
