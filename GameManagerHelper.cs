namespace CoreLibrary
{
    public static class GameManagerHelper
    {
        public static int GetSeed()
        {
            return GameManagerPhoton.Instance != null ? GameManagerPhoton.Instance.Seed : 0;
        }

        public static void SetSeed(int seed)
        {
            if (GameManagerPhoton.Instance != null)
                GameManagerPhoton.Instance.Seed = seed;
        }

        public static SO_MissionMap GetCurrentMission()
        {
            return GameManagerPhoton.Instance != null ? GameManagerPhoton.Instance.CurrentMission : null;
        }

        public static void SetCurrentMission(SO_MissionMap mission)
        {
            if (GameManagerPhoton.Instance != null)
                GameManagerPhoton.Instance.CurrentMission = mission;
        }

        public static int GetCurrentMissionId()
        {
            return GameManagerPhoton.Instance?.CurrentMission?.MissionID ?? 0;
        }
    }
}
