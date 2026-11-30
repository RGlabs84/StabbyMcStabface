namespace StabbyMcStabface.Patches
{
    /// <summary>
    /// Keeping the hands consistent after something leaves them. Done from Player.Update, not inside UnequipItem: the game
    /// often empties the right hand and then the left in one go (death, equipping a tool), and a weapon moved in between
    /// would be left equipped with no hand holding it.
    /// </summary>
    internal static class Hands
    {
        private static bool s_rulesChanged;

        internal static void MarkRulesChanged() => s_rulesChanged = true;

        internal static void Tick(Player player)
        {
            if (player.IsDead()) return;
            if (s_rulesChanged && !player.InAttack())
            {
                s_rulesChanged = false;
                Revalidate(player);
            }
            Promote(player);
        }

        /// <summary>An empty right hand takes the off-hand weapon or bomb.</summary>
        private static void Promote(Player player)
        {
            ItemDrop.ItemData left = Refs.Left(player);
            if (Refs.Right(player) != null || left == null || Refs.HiddenRight(player) != null || !Grip.IsStabbyOffHand(left)) return;
            Refs.Right(player) = left;
            Refs.Left(player) = null;
            left.m_customData.Remove(Grip.HandKey);
            Refs.SetupEquipment(player);
        }

        /// <summary>The server's rules changed: whatever may no longer sit in the left hand goes back to the inventory.</summary>
        private static void Revalidate(Player player)
        {
            ItemDrop.ItemData right = Refs.Right(player);
            ItemDrop.ItemData left = Refs.Left(player);
            // Any left item, including one that has just been added to the excluded list. The game's own pairs (a one-handed
            // weapon with a shield or torch) are all allowed by CanSitBeside, and a bow never has anything beside it.
            if (right != null && left != null && !Grip.CanSitBeside(right, left))
            {
                Plugin.Log.LogInfo($"[rules] {Grip.PrefabName(left)} may no longer be held beside {Grip.PrefabName(right)}: put away");
                player.UnequipItem(left, triggerEquipEffects: false);
            }
            // a grip the rules no longer allow is ignored (Grip.ChosenHands); redo the pose
            Refs.SetupEquipment(player);
        }
    }
}
