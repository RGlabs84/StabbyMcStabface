using System;

namespace StabbyMcStabface
{
    internal enum Family
    {
        /// <summary>Not a melee weapon Stabby handles.</summary>
        None,
        Sword,
        Axe,
        Mace,
        Spear,
        Knife,
        Pickaxe,
        Greatsword,
        Battleaxe,
        Sledge,
        Atgeir,
    }

    /// <summary>What an item is, how many hands it takes right now, and what may sit beside it.</summary>
    internal static class Grip
    {
        internal const string GripKey = "stabby.grip";   // "1" or "2" on a weapon that is held unlike vanilla
        internal const string HandKey = "stabby.hand";   // "left" while a dual-wield or off-hand item is in the left hand

        internal static string PrefabName(ItemDrop.ItemData item) =>
            item != null && item.m_dropPrefab ? item.m_dropPrefab.name : null;

        internal static bool IsExcluded(ItemDrop.ItemData item)
        {
            string name = PrefabName(item);
            return name == null || StabbyConfig.IsExcluded(name);
        }

        /// <summary>A bomb or similar: thrown and used up by its primary attack.</summary>
        internal static bool IsThrowable(ItemDrop.ItemData item) =>
            item != null
            && item.m_shared.m_itemType == ItemDrop.ItemData.ItemType.OneHandedWeapon
            && item.m_shared.m_attack.m_consumeItem
            && !IsExcluded(item);

        internal static Family FamilyOf(ItemDrop.ItemData item) =>
            item == null ? Family.None : FamilyOf(item.m_shared, PrefabName(item));

        /// <summary>
        /// The same, from shared data and a prefab name: an ItemDrop prefab's own m_itemData has no m_dropPrefab, so a
        /// prefab looked up by hash (what other players' looks go by) must pass its name.
        /// </summary>
        internal static Family FamilyOf(ItemDrop.ItemData.SharedData s, string prefabName)
        {
            if (s == null) return Family.None;
            bool two = s.m_itemType == ItemDrop.ItemData.ItemType.TwoHandedWeapon;
            if (!two && s.m_itemType != ItemDrop.ItemData.ItemType.OneHandedWeapon) return Family.None;
            var a = s.m_attack;
            // the butcher knife only hurts tamed animals; it stays as it is
            if (a.m_consumeItem || a.m_bowDraw || a.m_requiresReload || s.m_tamedOnly) return Family.None;
            if (a.m_attackType != Attack.AttackType.Horizontal && a.m_attackType != Attack.AttackType.Vertical && a.m_attackType != Attack.AttackType.Area)
                return Family.None;
            // A weapon that is already a pair (dual axes, paired knives) stays as it is.
            if (IsPaired(s)) return Family.None;
            if (prefabName == null || StabbyConfig.IsExcluded(prefabName)) return Family.None;

            switch (s.m_skillType)
            {
                case Skills.SkillType.Swords: return two ? Family.Greatsword : Family.Sword;
                case Skills.SkillType.Axes: return two ? Family.Battleaxe : Family.Axe;
                case Skills.SkillType.Clubs: return two ? Family.Sledge : Family.Mace;
                case Skills.SkillType.Polearms: return Family.Atgeir;
                case Skills.SkillType.Spears: return two ? Family.None : Family.Spear;
                case Skills.SkillType.Knives: return two ? Family.None : Family.Knife;
                case Skills.SkillType.Pickaxes: return Family.Pickaxe;
                default: return Family.None;
            }
        }

        private static bool IsPaired(ItemDrop.ItemData.SharedData s) =>
            s.m_animationState == ItemDrop.ItemData.AnimationState.DualAxes
            || s.m_attack.m_attackAnimation.StartsWith("dual", StringComparison.OrdinalIgnoreCase);

        internal static bool IsMelee(ItemDrop.ItemData item) => FamilyOf(item) != Family.None;

        internal static int NativeHands(ItemDrop.ItemData item) =>
            item.m_shared.m_itemType == ItemDrop.ItemData.ItemType.TwoHandedWeapon ? 2 : 1;

        internal static bool IsShieldOrTorch(ItemDrop.ItemData item) =>
            item != null && (item.m_shared.m_itemType == ItemDrop.ItemData.ItemType.Shield
                             || item.m_shared.m_itemType == ItemDrop.ItemData.ItemType.Torch);

        /// <summary>The grip the player chose for this weapon, if the server's rules allow it now; 0 = as the game has it.</summary>
        internal static int ChosenHands(ItemDrop.ItemData item)
        {
            if (item == null || !item.m_customData.TryGetValue(GripKey, out string value)) return 0;
            int hands = value == "1" ? 1 : value == "2" ? 2 : 0;
            return hands != 0 && hands != NativeHands(item) && CanHoldWith(item, hands) ? hands : 0;
        }

        /// <summary>Whether the rules let this weapon be held with that many hands.</summary>
        internal static bool CanHoldWith(ItemDrop.ItemData item, int hands)
        {
            Family family = FamilyOf(item);
            if (family == Family.None) return false;
            if (hands == NativeHands(item)) return true;
            if (hands == 1) return StabbyConfig.TwoHandedInOne.Value && Donors.HasOneHandedDonor(family);
            return StabbyConfig.OneHandedInTwo.Value && Donors.HasTwoHandedDonor(family);
        }

        internal static void SetChosenHands(ItemDrop.ItemData item, int hands)
        {
            if (hands == NativeHands(item)) item.m_customData.Remove(GripKey);
            else item.m_customData[GripKey] = hands.ToString();
        }

        /// <summary>Hands the right-hand weapon uses now: anything in the left hand leaves it only one.</summary>
        internal static int EffectiveHands(ItemDrop.ItemData right, ItemDrop.ItemData left)
        {
            if (left != null) return 1;
            int chosen = ChosenHands(right);
            return chosen != 0 ? chosen : NativeHands(right);
        }

        /// <summary>Whether two melee weapons may be dual wielded.</summary>
        internal static bool PairAllowed(ItemDrop.ItemData right, ItemDrop.ItemData left)
        {
            if (!StabbyConfig.DualWield.Value || right == left) return false;
            if (!IsMelee(right) || !IsMelee(left)) return false;
            if (NativeHands(right) == 2 || NativeHands(left) == 2) return StabbyConfig.DualTwoHanded.Value;
            return true;
        }

        /// <summary>Whether <paramref name="left"/> may sit in the left hand while <paramref name="right"/> is in the right.</summary>
        internal static bool CanSitBeside(ItemDrop.ItemData right, ItemDrop.ItemData left)
        {
            if (right == null || left == null) return true;
            if (IsMelee(left)) return PairAllowed(right, left);
            if (IsThrowable(left))
            {
                if (!StabbyConfig.DualWield.Value || !IsMelee(right)) return false;
            }
            else if (!IsShieldOrTorch(left)) return false;
            else if (right.m_shared.m_itemType == ItemDrop.ItemData.ItemType.OneHandedWeapon) return true;
            // a two-handed weapon beside a shield, torch or bomb is being held in one hand
            return NativeHands(right) == 1 || (IsMelee(right) && StabbyConfig.TwoHandedInOne.Value);
        }

        /// <summary>A melee weapon or a bomb: what Stabby may move between the hands on its own.</summary>
        internal static bool IsStabbyOffHand(ItemDrop.ItemData item) => IsMelee(item) || IsThrowable(item);
    }
}
