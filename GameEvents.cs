using System;

namespace CoreLibrary
{
    public static class GameEvents
    {
        public static event Action OnDataManagerAwake;
        public static event Action<object> OnPlayerUpdate;
        public static event Action OnInventoryShown;

        internal static void FireDataManagerAwake() => OnDataManagerAwake?.Invoke();
        internal static void FirePlayerUpdate(object player) => OnPlayerUpdate?.Invoke(player);
        internal static void FireInventoryShown() => OnInventoryShown?.Invoke();
    }
}
