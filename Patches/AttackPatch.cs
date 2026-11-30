using HarmonyLib;

namespace StabbyMcStabface.Patches
{
    /// <summary>
    /// One swing of the local player. Humanoid.StartAttack picks the attack off the weapon and calls Attack.Start on a copy of
    /// it; Stabby lends the weapon a different attack for the length of that call, then adjusts the copy.
    /// </summary>
    internal static class Swing
    {
        internal enum Kind { None, Grip, Pair }

        internal static Kind Current;
        internal static bool Secondary;
        internal static Humanoid Owner;
        internal static ItemDrop.ItemData Right;
        internal static ItemDrop.ItemData Left;
        internal static Attack LeftOwnAttack;
        internal static bool LeftHits;

        internal static void Clear()
        {
            Current = Kind.None;
            Owner = null;
            Right = Left = null;
            LeftOwnAttack = null;
            LeftHits = false;
        }

        /// <summary>What to put back after StartAttack.</summary>
        internal struct Restore
        {
            internal ItemDrop.ItemData.SharedData Shared;
            internal Attack Primary;
            internal Attack SecondaryAttack;
            internal bool SwappedHands;
        }

        private static void Scale(Attack attack, float damage = 1f, float stamina = 1f, float stagger = 1f)
        {
            attack.m_damageMultiplier *= damage;
            attack.m_attackStamina *= stamina;
            attack.m_staggerMultiplier *= stagger;
        }

        /// <summary>The trade-offs for the weapon doing this hit.</summary>
        internal static void Balance(Attack attack, ItemDrop.ItemData hit)
        {
            if (Current == Kind.Grip)
            {
                if (Grip.NativeHands(hit) == 2) Scale(attack, StabbyConfig.TwoInOneDamage.Value, StabbyConfig.TwoInOneStamina.Value);
                else Scale(attack, StabbyConfig.OneInTwoDamage.Value, stagger: StabbyConfig.OneInTwoStagger.Value);
                return;
            }
            if (Grip.NativeHands(Right) == 2 && Grip.NativeHands(Left) == 2)
                Scale(attack, StabbyConfig.DualTwoHandedDamage.Value, StabbyConfig.DualTwoHandedStamina.Value);
            else if (Grip.NativeHands(hit) == 2)
                Scale(attack, StabbyConfig.TwoInOneDamage.Value, StabbyConfig.TwoInOneStamina.Value);
            else if (hit == Left)
                Scale(attack, StabbyConfig.OffHandDamage.Value);
        }
    }

    // Low priority: a mod that lends the weapon its own attack for this swing goes first, and Stabby then leaves that alone.
    [HarmonyPatch(typeof(Humanoid), nameof(Humanoid.StartAttack))]
    internal static class Humanoid_StartAttack_Patch
    {
        [HarmonyPriority(Priority.Low)]
        private static bool Prefix(Humanoid __instance, ref bool secondaryAttack, ref bool __result, ref Swing.Restore __state, bool __runOriginal)
        {
            if (!__runOriginal) return false;
            if (__instance != Player.m_localPlayer) return true;
            ItemDrop.ItemData right = Refs.Right(__instance);
            ItemDrop.ItemData left = Refs.Left(__instance);

            // Eating stows only the right hand. An off-hand weapon or bomb must not become the weapon meanwhile.
            if (right == null && Refs.HiddenRight(__instance) != null && Grip.IsStabbyOffHand(left))
            {
                __result = false;
                return false;
            }
            if (right == null || !Grip.IsMelee(right)) return true;

            // A bomb in the off hand is thrown by the secondary button, as itself: for the length of this call it is the
            // weapon in the right hand, so the game builds its throw around it and uses up only it.
            if (secondaryAttack && Grip.IsThrowable(left))
            {
                Refs.Right(__instance) = left;
                Refs.Left(__instance) = right;
                secondaryAttack = false;
                __state.SwappedHands = true;
                return true;
            }

            if (!Donors.IsUntouched(right, secondaryAttack)) return true;

            ItemDrop.ItemData.SharedData donorPrimary, donorSecondary;
            Swing.Kind kind;
            if (left != null && Grip.PairAllowed(right, left))
            {
                donorPrimary = donorSecondary = Donors.ForPair(right, left);
                if (donorPrimary == null) return true;
                kind = Swing.Kind.Pair;
            }
            else
            {
                if (!Donors.ForGrip(right, Grip.EffectiveHands(right, left), out donorPrimary, out donorSecondary)) return true;
                kind = Swing.Kind.Grip;
            }

            ItemDrop.ItemData.SharedData shared = right.m_shared;
            __state.Shared = shared;
            __state.Primary = shared.m_attack;
            __state.SecondaryAttack = shared.m_secondaryAttack;

            Swing.Current = kind;
            Swing.Secondary = secondaryAttack;
            Swing.Owner = __instance;
            Swing.Right = right;
            Swing.Left = left;
            // read before the lending: two copies of one weapon can share their data
            Swing.LeftOwnAttack = left?.m_shared.m_attack;
            Swing.LeftHits = kind == Swing.Kind.Pair && Grip.IsMelee(left);

            if (secondaryAttack)
                shared.m_secondaryAttack = Donors.Borrow(donorSecondary.m_secondaryAttack, __state.SecondaryAttack, __state.Primary);
            else
                shared.m_attack = Donors.Borrow(donorPrimary.m_attack, __state.Primary, __state.Primary);
            return true;
        }

        // High: put the lent attack back before a mod that lent its own first puts back the original.
        [HarmonyPriority(Priority.High)]
        private static void Finalizer(Humanoid __instance, Swing.Restore __state)
        {
            if (__state.Shared != null)
            {
                __state.Shared.m_attack = __state.Primary;
                __state.Shared.m_secondaryAttack = __state.SecondaryAttack;
                Swing.Clear();
            }
            if (__state.SwappedHands)
            {
                ItemDrop.ItemData bomb = Refs.Right(__instance);
                Refs.Right(__instance) = Refs.Left(__instance);
                Refs.Left(__instance) = bomb;
            }
        }
    }

    [HarmonyPatch(typeof(Attack), nameof(Attack.Start))]
    internal static class Attack_Start_Patch
    {
        // __instance is the copy StartAttack just made, so changing it touches nothing else.
        private static void Prefix(Attack __instance, Humanoid character, ref ItemDrop.ItemData weapon, Attack previousAttack, float timeSinceLastAttack)
        {
            if (Swing.Current == Swing.Kind.None || character != Swing.Owner || weapon != Swing.Right) return;

            // Every second hit of a combo is the off hand's. Never for a move that throws or uses up its weapon.
            if (Swing.Current == Swing.Kind.Pair && !Swing.Secondary
                && !__instance.m_consumeItem && __instance.m_attackType != Attack.AttackType.Projectile
                && (ChainLevel(__instance, previousAttack, timeSinceLastAttack) & 1) == 1
                && Swing.LeftHits
                && (!Swing.Left.m_shared.m_useDurability || Swing.Left.m_durability > 0f))
            {
                weapon = Swing.Left;
                Donors.CopyWeaponExtras(Swing.LeftOwnAttack, __instance);
                Donors.CopyWeaponNumbers(Swing.LeftOwnAttack, __instance);
            }

            Swing.Balance(__instance, weapon);
        }

        // the combo step Attack.Start is about to take (its own rule, repeated here because it picks it after this prefix)
        private static int ChainLevel(Attack attack, Attack previous, float sinceLast)
        {
            if (attack.m_attackChainLevels <= 1) return 0;
            int level = previous != null && previous.m_attackAnimation == attack.m_attackAnimation ? Refs.NextChainLevel(previous) : 0;
            return level >= attack.m_attackChainLevels || sinceLast > 0.2f ? 0 : level;
        }
    }
}
