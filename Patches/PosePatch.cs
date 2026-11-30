using HarmonyLib;

namespace StabbyMcStabface.Patches
{
    /// <summary>The idle, run and block pose follows how the weapons are held. The game syncs the pose to other players.</summary>
    [HarmonyPatch(typeof(Humanoid), "SetupAnimationState")]
    internal static class Humanoid_SetupAnimationState_Patch
    {
        private static void Postfix(Humanoid __instance)
        {
            if (__instance != Player.m_localPlayer) return;
            ItemDrop.ItemData right = Refs.Right(__instance);
            ItemDrop.ItemData left = Refs.Left(__instance);
            if (right == null || !Grip.IsMelee(right)) return;

            if (left != null && Grip.PairAllowed(right, left))
            {
                var pair = Donors.ForPair(right, left);
                if (pair != null) Refs.SetAnimationState(__instance, pair.m_animationState);
                return;
            }

            // a shield or torch keeps the game's own pose
            if (left != null && !Grip.IsThrowable(left)) return;
            if (Donors.ForGrip(right, Grip.EffectiveHands(right, left), out var primary, out _))
                Refs.SetAnimationState(__instance, primary.m_animationState);
            else if (left != null)
                Refs.SetAnimationState(__instance, right.m_shared.m_animationState);
        }
    }

    /// <summary>The game blocks with whatever is in the left hand. A second weapon or a bomb must not take over from the right.</summary>
    [HarmonyPatch(typeof(Humanoid), "GetCurrentBlocker")]
    internal static class Humanoid_GetCurrentBlocker_Patch
    {
        private static void Postfix(Humanoid __instance, ref ItemDrop.ItemData __result)
        {
            if (__instance != Player.m_localPlayer || __result == null) return;
            ItemDrop.ItemData right = Refs.Right(__instance);
            if (right != null && __result == Refs.Left(__instance) && Grip.IsStabbyOffHand(__result)) __result = right;
        }
    }
}
