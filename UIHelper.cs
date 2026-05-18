using UnityEngine;
using UnityEngine.UI;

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

        /// <summary>
        /// Replaces any existing LayoutGroup on the given RectTransform with a GridLayoutGroup.
        /// Safe to call multiple times — if a GridLayoutGroup already exists with the same settings it is reused.
        /// </summary>
        /// <param name="container">The RectTransform that owns the layout.</param>
        /// <param name="cellSize">Size of each grid cell in pixels.</param>
        /// <param name="spacing">Gap between cells (x = horizontal, y = vertical).</param>
        /// <param name="constraintCount">Number of columns (or rows) depending on <paramref name="constraint"/>.</param>
        /// <param name="constraint">Fixed column count by default.</param>
        /// <param name="childAlignment">Alignment of children inside the grid.</param>
        /// <param name="padding">Optional padding around the grid.</param>
        /// <returns>The configured GridLayoutGroup component.</returns>
        public static GridLayoutGroup ApplyGrid(
            RectTransform container,
            Vector2 cellSize,
            Vector2 spacing,
            int constraintCount = 3,
            GridLayoutGroup.Constraint constraint = GridLayoutGroup.Constraint.FixedColumnCount,
            TextAnchor childAlignment = TextAnchor.MiddleCenter,
            RectOffset padding = null)
        {
            // Remove any existing non-grid layout group so it doesn't fight the grid
            var existing = container.GetComponent<HorizontalLayoutGroup>();
            if (existing != null)
                UnityEngine.Object.Destroy(existing);

            var vExisting = container.GetComponent<VerticalLayoutGroup>();
            if (vExisting != null)
                UnityEngine.Object.Destroy(vExisting);

            var grid = container.GetComponent<GridLayoutGroup>();
            if (grid == null)
                grid = container.gameObject.AddComponent<GridLayoutGroup>();

            grid.cellSize       = cellSize;
            grid.spacing        = spacing;
            grid.constraint     = constraint;
            grid.constraintCount = constraintCount;
            grid.childAlignment = childAlignment;
            grid.padding        = padding ?? new RectOffset(10, 10, 10, 10);

            return grid;
        }
    }
}
