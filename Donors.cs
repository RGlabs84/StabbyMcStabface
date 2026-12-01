using System.Collections.Generic;

namespace StabbyMcStabface
{
    /// <summary>
    /// The vanilla weapons whose moves Stabby borrows, and the building of a borrowed Attack. Only the motion is borrowed
    /// (animation, chain, timing, reach, arc, how it hits); the weapon keeps its own damage, multipliers, stamina, effects
    /// and on-hit extras. Donors are read from the prefabs, which other mods' per-attack swaps do not touch.
    /// </summary>
    internal static class Donors
    {
        private const string DualWeapons = "AxeBerzerkr";
        private const string DualKnives = "KnifeSkollAndHati";

        private struct Moves
        {
            internal string Primary;
            internal string Secondary;
        }

        private static readonly Dictionary<Family, Moves> OneHanded = new Dictionary<Family, Moves>
        {
            { Family.Greatsword, new Moves { Primary = "SwordIron", Secondary = "SwordIron" } },
            { Family.Battleaxe, new Moves { Primary = "AxeIron", Secondary = "AxeIron" } },
            { Family.Sledge, new Moves { Primary = "MaceIron", Secondary = "MaceIron" } },
            { Family.Atgeir, new Moves { Primary = "SpearBronze", Secondary = "SwordIron" } },
        };

        private static readonly Dictionary<Family, Moves> TwoHanded = new Dictionary<Family, Moves>
        {
            { Family.Sword, new Moves { Primary = "THSwordKrom", Secondary = "THSwordKrom" } },
            { Family.Axe, new Moves { Primary = "Battleaxe", Secondary = "Battleaxe" } },
            { Family.Mace, new Moves { Primary = "SledgeIron", Secondary = "SledgeIron" } },
            { Family.Spear, new Moves { Primary = "AtgeirIron", Secondary = "AtgeirIron" } },
        };

        internal static bool HasOneHandedDonor(Family family) => OneHanded.ContainsKey(family);

        internal static bool HasTwoHandedDonor(Family family) => TwoHanded.ContainsKey(family);

        /// <summary>The prefab whose primary attack a weapon of this family borrows in two hands.</summary>
        internal static string TwoHandedPrimary(Family family) => TwoHanded.TryGetValue(family, out Moves moves) ? moves.Primary : null;

        internal static ItemDrop.ItemData.SharedData Get(string prefabName)
        {
            if (ObjectDB.instance == null) return null;
            var prefab = ObjectDB.instance.GetItemPrefab(prefabName);
            var drop = prefab ? prefab.GetComponent<ItemDrop>() : null;
            return drop ? drop.m_itemData.m_shared : null;
        }

        /// <summary>The donors for a weapon held with <paramref name="hands"/> hands; false when it is held as vanilla holds it.</summary>
        internal static bool ForGrip(ItemDrop.ItemData weapon, int hands, out ItemDrop.ItemData.SharedData primary, out ItemDrop.ItemData.SharedData secondary)
        {
            primary = secondary = null;
            if (hands == Grip.NativeHands(weapon)) return false;
            var table = hands == 1 ? OneHanded : TwoHanded;
            if (!table.TryGetValue(Grip.FamilyOf(weapon), out Moves moves)) return false;
            primary = Get(moves.Primary);
            secondary = Get(moves.Secondary);
            return primary != null && secondary != null;
        }

        // The knife stance holds both blades across the body, which puts anything longer through the face: two knives only.
        internal static ItemDrop.ItemData.SharedData ForPair(ItemDrop.ItemData right, ItemDrop.ItemData left) =>
            Get(Grip.FamilyOf(right) == Family.Knife && Grip.FamilyOf(left) == Family.Knife ? DualKnives : DualWeapons);

        /// <summary>
        /// Whether the weapon still has the moves its prefab has. When another mod has put its own attack in for this swing,
        /// Stabby leaves that attack as it is.
        /// </summary>
        internal static bool IsUntouched(ItemDrop.ItemData weapon, bool secondary)
        {
            var original = Get(Grip.PrefabName(weapon));
            if (original == null) return false;
            var now = secondary ? weapon.m_shared.m_secondaryAttack : weapon.m_shared.m_attack;
            var then = secondary ? original.m_secondaryAttack : original.m_attack;
            return now.m_attackAnimation == then.m_attackAnimation;
        }

        private static bool Exists(Attack attack) => attack != null && !string.IsNullOrEmpty(attack.m_attackAnimation);

        // a spear's secondary is a throw: its cost and extras say nothing about a swing
        private static bool IsSwing(Attack attack) =>
            Exists(attack) && !attack.m_consumeItem && attack.m_attackType != Attack.AttackType.Projectile;

        /// <summary>
        /// The donor's move with the weapon's own numbers, costs and extras, so a balance percentage is a percentage of what
        /// this weapon does with that button. <paramref name="own"/> is the weapon's attack for the same button,
        /// <paramref name="primary"/> its first attack. Without a swing of its own there (a spear's throw, a sledge), the
        /// move's numbers stay. A donor without this button (the sledge) leaves the weapon's own.
        /// </summary>
        internal static Attack Borrow(Attack donor, Attack own, Attack primary)
        {
            if (!Exists(donor)) return own;
            Attack move = donor.Clone();
            bool hasOwn = IsSwing(own);
            CopyWeaponExtras(hasOwn ? own : primary, move);
            if (hasOwn) CopyWeaponNumbers(own, move);
            return move;
        }

        internal static void CopyWeaponNumbers(Attack from, Attack to)
        {
            to.m_damageMultiplier = from.m_damageMultiplier;
            to.m_forceMultiplier = from.m_forceMultiplier;
            to.m_staggerMultiplier = from.m_staggerMultiplier;
            to.m_attackStamina = from.m_attackStamina;
        }

        /// <summary>The things that belong to the weapon rather than to the move: effects, costs and on-hit extras.</summary>
        internal static void CopyWeaponExtras(Attack from, Attack to)
        {
            to.m_hitEffect = from.m_hitEffect;
            to.m_hitTerrainEffect = from.m_hitTerrainEffect;
            to.m_startEffect = from.m_startEffect;
            to.m_triggerEffect = from.m_triggerEffect;
            to.m_trailStartEffect = from.m_trailStartEffect;
            to.m_burstEffect = from.m_burstEffect;
            to.m_spawnOnHit = from.m_spawnOnHit;
            to.m_spawnOnHitChance = from.m_spawnOnHitChance;
            to.m_spawnOnTrigger = from.m_spawnOnTrigger;
            to.m_attackEitr = from.m_attackEitr;
            to.m_attackHealth = from.m_attackHealth;
            to.m_attackHealthPercentage = from.m_attackHealthPercentage;
            to.m_attackHealthLowBlockUse = from.m_attackHealthLowBlockUse;
            to.m_attackHealthReturnHit = from.m_attackHealthReturnHit;
            to.m_attackEitrAdd = from.m_attackEitrAdd;
            to.m_attackKillsSelf = from.m_attackKillsSelf;
            to.m_selfDamage = from.m_selfDamage;
            to.m_damageMultiplierPerMissingHP = from.m_damageMultiplierPerMissingHP;
            to.m_damageMultiplierByTotalHealthMissing = from.m_damageMultiplierByTotalHealthMissing;
            to.m_staminaReturnPerMissingHP = from.m_staminaReturnPerMissingHP;
            to.m_attackAdrenaline = from.m_attackAdrenaline;
            to.m_attackUseAdrenaline = from.m_attackUseAdrenaline;
            to.m_raiseSkillAmount = from.m_raiseSkillAmount;
            to.m_skillHitType = from.m_skillHitType;
            to.m_specialHitSkill = from.m_specialHitSkill;
            to.m_specialHitType = from.m_specialHitType;
            to.m_resetChainIfHit = from.m_resetChainIfHit;   // axes restart their combo on a tree
            to.m_isHomeItem = from.m_isHomeItem;
            to.m_hitFriendly = from.m_hitFriendly;
            to.m_snowShovel = from.m_snowShovel;
            to.m_snowShovelStrong = from.m_snowShovelStrong;
            to.m_snowShovelRadius = from.m_snowShovelRadius;
            to.m_snowShovelStrength = from.m_snowShovelStrength;
        }
    }
}
