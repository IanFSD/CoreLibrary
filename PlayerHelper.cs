using UnityEngine;

namespace CoreLibrary
{
    public static class PlayerHelper
    {
        public static bool IsLocalPlayer(object player)
        {
            var pc = player as PlayerController;
            return pc?.network?.isLocalPlayer ?? false;
        }

        public static float GetHealth(object player)
        {
            var pc = player as PlayerController;
            return pc?.network?.GetHealth() ?? 0f;
        }

        public static void SetHealth(object player, float health)
        {
            var pc = player as PlayerController;
            pc?.network?.SetHealth(health);
        }

        public static float GetMaxHealth(object player)
        {
            var pc = player as PlayerController;
            return pc?.data?.GetMaxHealth() ?? 100f;
        }

        public static string GetPerkId(object player)
        {
            var pc = player as PlayerController;
            if (pc == null) return null;
            var skillData = pc.GetComponentInChildren<_Modules.Player.Data.PlayerSkillDataNetwork>();
            return skillData?.GetPerkId();
        }

        public static Vector3 GetPosition(object player)
        {
            var pc = player as PlayerController;
            return pc?.transform?.position ?? Vector3.zero;
        }
    }
}
