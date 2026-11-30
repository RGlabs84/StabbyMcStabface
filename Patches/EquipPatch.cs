using HarmonyLib;
using UnityEngine;

namespace StabbyMcStabface.Patches
{
    /// <summary>
    /// Which hand an item goes into. Only the placements vanilla would not make itself are done here; everything else is
    /// left to the game (and to other mods).
    /// </summary>
    internal static class EquipRules
    {
        internal enum Place
        {
            Vanilla,
            /// <summary>Into the left hand, replacing what is there.</summary>
            Left,
            /// <summary>Into the right hand, keeping what is in the left.</summary>
            RightKeepLeft,
            /// <summary>The bomb in the right hand moves to the left, the weapon takes the right.</summary>
            ShiftBombLeft,
        }

        // The game re-equips things on its own twice: on load, and when stowed hand items come back out.
        internal static bool Loading;
        internal static bool ShowingHands;
        internal static ItemDrop.ItemData StowedLeft;

        internal static Place Decide(ItemDrop.ItemData item, ItemDrop.ItemData right, ItemDrop.ItemData left)
        {
            bool melee = Grip.IsMelee(item);
            bool bomb = Grip.IsThrowable(item);
            bool shield = Grip.IsShieldOrTorch(item);
            if (!melee && !bomb && !shield) return Place.Vanilla;

            if (Loading || ShowingHands) return Restore(item, right, left, melee, bomb, shield);

            if (shield)
            {
                if (right == null || !Grip.IsMelee(right) || !Grip.CanSitBeside(right, item)) return Place.Vanilla;
                // beside a two-handed weapon that is being held in one hand
                if (Grip.NativeHands(right) == 2 && (left != null || Grip.ChosenHands(right) == 1)) return Place.Left;
                // a torch takes the place of an off-hand weapon or bomb instead of putting both away
                if (item.m_shared.m_itemType == ItemDrop.ItemData.ItemType.Torch && left != null && Grip.IsStabbyOffHand(left)) return Place.Left;
                return Place.Vanilla;
            }

            if (bomb)
            {
                bool offHand = right != null && Grip.IsMelee(right) && !Grip.IsShieldOrTorch(left) && Grip.CanSitBeside(right, item);
                return offHand ? Place.Left : Place.Vanilla;
            }

            // melee weapon
            if (right == null)
            {
                if (left == null || !Grip.CanSitBeside(item, left)) return Place.Vanilla;
                if (Grip.IsStabbyOffHand(left)) return Place.RightKeepLeft;
                return Grip.NativeHands(item) == 2 && Grip.ChosenHands(item) == 1 ? Place.RightKeepLeft : Place.Vanilla;
            }

            if (Grip.IsThrowable(right))
                return left == null && Grip.CanSitBeside(item, right) ? Place.ShiftBombLeft : Place.Vanilla;

            if (Grip.IsShieldOrTorch(left))
            {
                // keep the shield or torch and change the right-hand weapon
                return Grip.NativeHands(item) == 2 && Grip.ChosenHands(item) == 1 && Grip.CanSitBeside(item, left)
                    ? Place.RightKeepLeft
                    : Place.Vanilla;
            }

            return Grip.PairAllowed(right, item) ? Place.Left : Place.Vanilla;
        }

        private static Place Restore(ItemDrop.ItemData item, ItemDrop.ItemData right, ItemDrop.ItemData left, bool melee, bool bomb, bool shield)
        {
            bool wasLeft = item == StowedLeft || (Loading && item.m_customData.TryGetValue(Grip.HandKey, out string hand) && hand == "left");
            if (wasLeft && left == null && Grip.CanSitBeside(right, item)) return Place.Left;
            if ((melee || bomb) && right == null && left != null && Grip.CanSitBeside(item, left)) return Place.RightKeepLeft;
            // a save from before Stabby (DualWielder, say) records no hand: keep both rather than drop one, whichever of a
            // weapon and a bomb happens to load first
            if (Loading && (melee || bomb) && right != null && left == null && Grip.CanSitBeside(right, item)) return Place.Left;
            if (Loading && melee && left == null && Grip.IsThrowable(right) && Grip.CanSitBeside(item, right)) return Place.ShiftBombLeft;
            // loaded after its two-handed partner
            if (shield && right != null && left == null && Grip.CanSitBeside(right, item)) return Place.Left;
            return Place.Vanilla;
        }

        /// <summary>The tests vanilla makes before it equips anything (Humanoid.EquipItem).</summary>
        internal static bool MayEquip(Player player, ItemDrop.ItemData item)
        {
            if (player.IsItemEquiped(item) || !player.GetInventory().ContainsItem(item)) return false;
            if (player.InAttack() || player.InDodge()) return false;
            if (!player.IsDead() && player.IsSwimming() && !player.IsOnGround()) return false;
            if (item.m_shared.m_useDurability && item.m_durability <= 0f) return false;
            if (item.m_shared.m_dlc.Length > 0 && !DLCMan.instance.IsDLCInstalled(item.m_shared.m_dlc))
            {
                player.Message(MessageHud.MessageType.Center, "$msg_dlcrequired");
                return false;
            }
            return true;
        }

        internal static void Apply(Player player, ItemDrop.ItemData item, Place place, bool effects)
        {
            ItemDrop.ItemData right = Refs.Right(player);
            ItemDrop.ItemData left = Refs.Left(player);
            bool toLeft = place == Place.Left;

            if (toLeft)
            {
                if (left != null) player.UnequipItem(left, effects);
                Refs.Left(player) = item;
            }
            else
            {
                if (right != null) player.UnequipItem(right, place == Place.ShiftBombLeft ? false : effects);
                if (place == Place.ShiftBombLeft)
                {
                    Refs.Left(player) = right;
                    right.m_equipped = true;
                    right.m_customData[Grip.HandKey] = "left";
                }
                Refs.Right(player) = item;
            }

            VisEquipment vis = player.GetVisEquipment();
            if (vis && vis.m_isPlayer && FejdStartup.instance == null)
            {
                Transform hand = toLeft ? vis.m_leftHand : vis.m_rightHand;
                item.m_shared.m_equipEffect.Create(hand.position, hand.rotation, null, 1f, -1, player.GetZDOID());
            }
            Refs.HiddenRight(player) = null;
            Refs.HiddenLeft(player) = null;
            item.m_equipped = true;
            Refs.SetupEquipment(player);
            if (effects) Refs.TriggerEquipEffect(player, item);
        }
    }

    [HarmonyPatch(typeof(Humanoid), nameof(Humanoid.EquipItem))]
    internal static class Humanoid_EquipItem_Patch
    {
        private static bool Prefix(Humanoid __instance, ItemDrop.ItemData item, bool triggerEquipEffects, ref bool __result, bool __runOriginal)
        {
            if (!__runOriginal) return false;   // another mod has taken this equip over
            if (item == null || __instance != Player.m_localPlayer) return true;
            var player = (Player)__instance;

            EquipRules.Place place = EquipRules.Decide(item, Refs.Right(player), Refs.Left(player));
            if (place == EquipRules.Place.Vanilla) return true;

            __result = EquipRules.MayEquip(player, item);
            if (__result) EquipRules.Apply(player, item, place, triggerEquipEffects);
            return false;
        }

        // Remember the hand: the save only records that an item is equipped, not where.
        private static void Postfix(Humanoid __instance, ItemDrop.ItemData item, bool __result)
        {
            if (!__result || item == null || __instance != Player.m_localPlayer) return;
            if (Refs.Left(__instance) == item) item.m_customData[Grip.HandKey] = "left";
            else item.m_customData.Remove(Grip.HandKey);
        }
    }

    [HarmonyPatch(typeof(Player), "EquipInventoryItems")]
    internal static class Player_EquipInventoryItems_Patch
    {
        private static void Prefix(Player __instance)
        {
            EquipRules.Loading = __instance == Player.m_localPlayer;
        }

        private static void Finalizer() => EquipRules.Loading = false;
    }

    [HarmonyPatch(typeof(Humanoid), "ShowHandItems")]
    internal static class Humanoid_ShowHandItems_Patch
    {
        private static void Prefix(Humanoid __instance)
        {
            if (__instance != Player.m_localPlayer) return;
            EquipRules.ShowingHands = true;
            EquipRules.StowedLeft = Refs.HiddenLeft(__instance);
        }

        private static void Finalizer()
        {
            EquipRules.ShowingHands = false;
            EquipRules.StowedLeft = null;
        }
    }
}
