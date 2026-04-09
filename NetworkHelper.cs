namespace CoreLibrary
{
    public static class NetworkHelper
    {
        public static bool IsServer()
        {
            return NetworkGameManager.Instance != null && NetworkGameManager.Instance.isServer;
        }

        public static object GetPhotonNetworking()
        {
            return NetworkGameManager.Instance != null ? (object)NetworkGameManager.Instance.photonNetworking : null;
        }

        public static object GetOwnPlayer()
        {
            return NetworkGameManager.Instance != null ? (object)NetworkGameManager.Instance.ownPlayer : null;
        }
    }
}
