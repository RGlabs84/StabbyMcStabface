using System;
using HarmonyLib;

namespace StabbyMcStabface
{
    /// <summary>The private game members Stabby reads, writes or calls, in one place (checked against 1.0.31).</summary>
    internal static class Refs
    {
        internal static readonly AccessTools.FieldRef<Humanoid, ItemDrop.ItemData> Right =
            AccessTools.FieldRefAccess<Humanoid, ItemDrop.ItemData>("m_rightItem");
        internal static readonly AccessTools.FieldRef<Humanoid, ItemDrop.ItemData> Left =
            AccessTools.FieldRefAccess<Humanoid, ItemDrop.ItemData>("m_leftItem");
        internal static readonly AccessTools.FieldRef<Humanoid, ItemDrop.ItemData> HiddenRight =
            AccessTools.FieldRefAccess<Humanoid, ItemDrop.ItemData>("m_hiddenRightItem");
        internal static readonly AccessTools.FieldRef<Humanoid, ItemDrop.ItemData> HiddenLeft =
            AccessTools.FieldRefAccess<Humanoid, ItemDrop.ItemData>("m_hiddenLeftItem");

        internal static readonly AccessTools.FieldRef<Attack, int> NextChainLevel =
            AccessTools.FieldRefAccess<Attack, int>("m_nextAttackChainLevel");

        internal static readonly Action<Humanoid> SetupEquipment =
            AccessTools.MethodDelegate<Action<Humanoid>>(AccessTools.Method(typeof(Humanoid), "SetupEquipment"));
        internal static readonly Action<Humanoid, ItemDrop.ItemData> TriggerEquipEffect =
            AccessTools.MethodDelegate<Action<Humanoid, ItemDrop.ItemData>>(AccessTools.Method(typeof(Humanoid), "TriggerEquipEffect"));
        internal static readonly Action<Humanoid, ItemDrop.ItemData.AnimationState> SetAnimationState =
            AccessTools.MethodDelegate<Action<Humanoid, ItemDrop.ItemData.AnimationState>>(AccessTools.Method(typeof(Humanoid), "SetAnimationState"));
        internal static readonly Func<Player, bool> TakeInput =
            AccessTools.MethodDelegate<Func<Player, bool>>(AccessTools.Method(typeof(Player), "TakeInput"));

        internal static readonly Action<Player, UnityEngine.GameObject, bool, bool> Interact =
            AccessTools.MethodDelegate<Action<Player, UnityEngine.GameObject, bool, bool>>(AccessTools.Method(typeof(Player), "Interact"));

        internal delegate void FindHoverDelegate(Player player, out UnityEngine.GameObject hover, out Character hoverCreature);
        internal static readonly FindHoverDelegate FindHoverObject =
            AccessTools.MethodDelegate<FindHoverDelegate>(AccessTools.Method(typeof(Player), "FindHoverObject"));
    }
}
