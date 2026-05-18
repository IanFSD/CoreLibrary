using System;

namespace CoreLibrary
{
    public static class GameEvents
    {
        public static event Action OnDataManagerAwake;
        public static event Action<object> OnPlayerUpdate;
        public static event Action OnInventoryShown;

        /// <summary>
        /// Fires on the SERVER after a player's class/perk has been committed to
        /// Fusion's networked state and synced to local variables.
        /// Cast the argument to PlayerController.
        /// Only fires while in the lobby (LobbyManager.Instance != null).
        /// </summary>
        public static event Action<object> OnPlayerChoseClass;

        internal static void FireDataManagerAwake() => OnDataManagerAwake?.Invoke();
        internal static void FirePlayerUpdate(object player) => OnPlayerUpdate?.Invoke(player);
        internal static void FireInventoryShown() => OnInventoryShown?.Invoke();
        internal static void FirePlayerChoseClass(object player) => OnPlayerChoseClass?.Invoke(player);
    }
}
