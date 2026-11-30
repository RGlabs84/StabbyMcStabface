using HarmonyLib;
using UnityEngine;

namespace StabbyMcStabface.Patches
{
    /// <summary>Crossbow reload: the length of the reload action. Skill still shortens it, as in vanilla.</summary>
    [HarmonyPatch(typeof(ItemDrop.ItemData), nameof(ItemDrop.ItemData.GetWeaponLoadingTime))]
    internal static class ItemData_GetWeaponLoadingTime_Patch
    {
        private static void Postfix(ItemDrop.ItemData __instance, ref float __result)
        {
            // crossbows only: the grappling hook and Dundr reload too, and keep their own time
            if (StabbyConfig.CrossbowReloadEnabled.Value && __instance.m_shared.m_attack.m_requiresReload
                && __instance.m_shared.m_skillType == Skills.SkillType.Crossbows)
                __result *= StabbyConfig.CrossbowReloadTime.Value;
        }
    }

    /// <summary>Bow draw: how far the bow is drawn after the time held. The draw animation reads the same number.</summary>
    [HarmonyPatch(typeof(Humanoid), nameof(Humanoid.GetAttackDrawPercentage))]
    internal static class Humanoid_GetAttackDrawPercentage_Patch
    {
        private static void Postfix(Humanoid __instance, float ___m_attackDrawTime, ref float __result)
        {
            if (__instance != Player.m_localPlayer || ___m_attackDrawTime <= 0f || !StabbyConfig.BowDrawActive) return;
            ItemDrop.ItemData weapon = __instance.GetCurrentWeapon();
            // bows only: the fishing rod also "draws", and its cast is not the bow setting's business
            if (weapon == null || !weapon.m_shared.m_attack.m_bowDraw || weapon.m_shared.m_skillType != Skills.SkillType.Bows) return;

            float min = weapon.m_shared.m_attack.m_drawDurationMin;
            float duration = Mathf.Lerp(min, min * 0.2f, __instance.GetSkillFactor(weapon.m_shared.m_skillType)) * StabbyConfig.BowDrawTime.Value;
            __result = duration > 0f ? Mathf.Clamp01(___m_attackDrawTime / duration) : 1f;
        }
    }
}
