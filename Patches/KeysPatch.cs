using HarmonyLib;
using UnityEngine;

namespace StabbyMcStabface.Patches
{
    /// <summary>The two keys, and the once-a-frame upkeep of the hands. Local player only.</summary>
    [HarmonyPatch(typeof(Player), "Update")]
    internal static class Player_Update_Patch
    {
        private static void Postfix(Player __instance)
        {
            if (__instance != Player.m_localPlayer) return;
            Hands.Tick(__instance);

            if (__instance.IsDead() || !Refs.TakeInput(__instance)) return;
            if (__instance.InPlaceMode())
            {
                BuildUse.Tick(__instance);
                return;
            }
            if (__instance.InAttack() || __instance.InDodge()) return;
            if (Pressed(StabbyConfig.GripKey.Value)) Keys.ToggleGrip(__instance);
            else if (Pressed(StabbyConfig.SwapKey.Value)) Keys.SwapHands(__instance);
        }

        private static bool Pressed(KeyCode key) => key != KeyCode.None && ZInput.GetKeyDown(key);
    }

    internal static class Keys
    {
        /// <summary>One hand or two for the right-hand weapon. Going to two puts the off hand away.</summary>
        internal static void ToggleGrip(Player player)
        {
            ItemDrop.ItemData right = Refs.Right(player);
            if (right == null || !Grip.IsMelee(right)) return;
            ItemDrop.ItemData left = Refs.Left(player);

            int hands = Grip.EffectiveHands(right, left) == 1 ? 2 : 1;
            if (!Grip.CanHoldWith(right, hands))
            {
                player.Message(MessageHud.MessageType.Center, hands == 2 ? "That can't be held in two hands" : "That can't be held in one hand");
                return;
            }

            Grip.SetChosenHands(right, hands);
            if (hands == 2 && left != null) player.UnequipItem(left, triggerEquipEffects: false);
            Refs.SetupEquipment(player);
            Refs.TriggerEquipEffect(player, right);
            player.Message(MessageHud.MessageType.TopLeft, hands == 2 ? "Two-handed grip" : "One-handed grip");
        }

        /// <summary>The two dual-wielded weapons change places.</summary>
        internal static void SwapHands(Player player)
        {
            ItemDrop.ItemData right = Refs.Right(player);
            ItemDrop.ItemData left = Refs.Left(player);
            if (right == null || left == null || !Grip.PairAllowed(left, right)) return;

            Refs.Right(player) = left;
            Refs.Left(player) = right;
            right.m_customData[Grip.HandKey] = "left";
            left.m_customData.Remove(Grip.HandKey);
            Refs.SetupEquipment(player);
            Refs.TriggerEquipEffect(player, left);
        }
    }
}
