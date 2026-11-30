using System;
using System.Collections.Generic;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using UnityEngine;

namespace StabbyMcStabface
{
    /// <summary>
    /// All settings. Everything that changes play is synced and owned by the server (StabbySync); the "Keys" section is
    /// each player's own. Multipliers: 1.0 = unchanged, 0.7 = 70%, 1.4 = 140%.
    /// </summary>
    internal static class StabbyConfig
    {
        private const string General = "00 General";
        private const string Dual = "01 Dual Wield";
        private const string Grips = "02 Grips";
        private const string Balance = "03 Balance";
        private const string Building = "04 Building";
        private const string Ranged = "05 Bows And Crossbows";
        private const string Keys = "06 Keys (local)";

        private const string BowsBeforeHoesGuid = "Azumatt.BowsBeforeHoes";

        internal static ConfigEntry<bool> LockConfiguration;

        internal static ConfigEntry<bool> DualWield;
        internal static ConfigEntry<bool> DualTwoHanded;
        internal static ConfigEntry<string> ExcludedItems;

        internal static ConfigEntry<bool> TwoHandedInOne;
        internal static ConfigEntry<bool> OneHandedInTwo;

        internal static ConfigEntry<float> TwoInOneDamage;
        internal static ConfigEntry<float> TwoInOneStamina;
        internal static ConfigEntry<float> OneInTwoDamage;
        internal static ConfigEntry<float> OneInTwoStagger;
        internal static ConfigEntry<float> DualTwoHandedDamage;
        internal static ConfigEntry<float> DualTwoHandedStamina;
        internal static ConfigEntry<float> OffHandDamage;

        internal static ConfigEntry<bool> UseWhileBuilding;

        internal static ConfigEntry<bool> CrossbowReloadEnabled;
        internal static ConfigEntry<float> CrossbowReloadTime;
        internal static ConfigEntry<bool> BowDrawEnabled;
        internal static ConfigEntry<float> BowDrawTime;

        internal static ConfigEntry<KeyCode> GripKey;
        internal static ConfigEntry<KeyCode> SwapKey;

        /// <summary>Raised when a rule about what may be held changes, from the file, a manager window or the server.</summary>
        internal static event Action HandRulesChanged;

        private static HashSet<string> s_excluded;
        private static bool? s_bowsBeforeHoes;

        internal static void Init(ConfigFile cfg)
        {
            LockConfiguration = cfg.Bind(General, "Lock Configuration", true,
                "SERVER: when on, only the server and admins (adminlist.txt) can change the synced settings. Players always use the server's values while connected.");

            DualWield = cfg.Bind(Dual, "Dual Wield", true,
                "SERVER: a second melee weapon goes into the off hand, and combos alternate hands.");
            DualTwoHanded = cfg.Bind(Dual, "Dual Wield Two Handed", true,
                "SERVER: two-handed weapons may be part of a dual-wielded pair, in either hand.");
            ExcludedItems = cfg.Bind(Dual, "Excluded Items", "SpearChitin,PickaxeStone,PickaxeAntler,PickaxeBronze,PickaxeIron,PickaxeBlackMetal",
                "SERVER: prefab names, comma separated, that Stabby leaves exactly as vanilla (no dual wield, no grip change).");

            TwoHandedInOne = cfg.Bind(Grips, "Two Handed In One Hand", true,
                "SERVER: a two-handed weapon may be held in one hand (grip key), also beside a shield, torch or throwable.");
            OneHandedInTwo = cfg.Bind(Grips, "One Handed In Two Hands", true,
                "SERVER: a one-handed sword, axe, mace, club or spear may be held in two hands (grip key).");

            TwoInOneDamage = Multiplier(cfg, "Two Handed In One Hand Damage", 0.7f, "damage of a two-handed weapon held in one hand");
            TwoInOneStamina = Multiplier(cfg, "Two Handed In One Hand Stamina", 1.3f, "attack stamina of a two-handed weapon held in one hand");
            OneInTwoDamage = Multiplier(cfg, "One Handed In Two Hands Damage", 1.4f, "damage of a one-handed weapon held in two hands");
            OneInTwoStagger = Multiplier(cfg, "One Handed In Two Hands Stagger", 1.2f, "stagger of a one-handed weapon held in two hands");
            DualTwoHandedDamage = Multiplier(cfg, "Dual Two Handed Damage", 0.7f, "damage of each weapon when both are two-handed");
            DualTwoHandedStamina = Multiplier(cfg, "Dual Two Handed Stamina", 1.5f, "attack stamina when both weapons are two-handed");
            OffHandDamage = Multiplier(cfg, "Off Hand Damage", 0.8f, "damage of a one-handed weapon's hits from the off hand");

            UseWhileBuilding = cfg.Bind(Building, "Use While Building", true,
                "SERVER: with the hammer, hoe or cultivator out, the Use key still opens doors, chests and the like (keyboard).");

            CrossbowReloadEnabled = cfg.Bind(Ranged, "Crossbow Reload Enabled", true,
                "SERVER: apply the crossbow reload time multiplier.");
            CrossbowReloadTime = Multiplier(cfg, Ranged, "Crossbow Reload Time", 0.5f, "crossbow reload time (0.5 = twice as fast)");
            BowDrawEnabled = cfg.Bind(Ranged, "Bow Draw Enabled", true,
                "SERVER: apply the bow draw time multiplier. Switches itself off on a machine that has BowsBeforeHoes installed.");
            BowDrawTime = Multiplier(cfg, Ranged, "Bow Draw Time", 0.5f, "bow draw time (0.5 = twice as fast)");

            GripKey = cfg.Bind(Keys, "Grip Toggle", KeyCode.I,"LOCAL: switch the held weapon between one-handed and two-handed grip. None = off.");
            SwapKey = cfg.Bind(Keys, "Swap Hands", KeyCode.LeftAlt, "LOCAL: swap the two dual-wielded weapons. None = off.");

            ExcludedItems.SettingChanged += (_, __) => { s_excluded = null; HandRulesChanged?.Invoke(); };
            DualWield.SettingChanged += (_, __) => HandRulesChanged?.Invoke();
            DualTwoHanded.SettingChanged += (_, __) => HandRulesChanged?.Invoke();
            TwoHandedInOne.SettingChanged += (_, __) => HandRulesChanged?.Invoke();
            OneHandedInTwo.SettingChanged += (_, __) => HandRulesChanged?.Invoke();
        }

        private static ConfigEntry<float> Multiplier(ConfigFile cfg, string key, float value, string what) =>
            Multiplier(cfg, Balance, key, value, what);

        private static ConfigEntry<float> Multiplier(ConfigFile cfg, string section, string key, float value, string what) =>
            cfg.Bind(section, key, value, new ConfigDescription($"SERVER: multiplier for {what}. 1.0 = unchanged.",
                new AcceptableValueRange<float>(0.1f, 5f)));

        internal static bool IsLocal(ConfigDefinition d) => d.Section == Keys;

        internal static bool IsExcluded(string prefabName)
        {
            if (s_excluded == null)
            {
                s_excluded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (string part in ExcludedItems.Value.Split(','))
                {
                    if (part.Trim().Length > 0) s_excluded.Add(part.Trim());
                }
            }
            return s_excluded.Contains(prefabName);
        }

        /// <summary>BowsBeforeHoes patches the same draw method, so the bow part stands down on a machine that has it.</summary>
        internal static bool BowDrawActive
        {
            get
            {
                if (s_bowsBeforeHoes == null)
                {
                    s_bowsBeforeHoes = Chainloader.PluginInfos.ContainsKey(BowsBeforeHoesGuid);
                    if (s_bowsBeforeHoes.Value)
                    {
                        Plugin.Log.LogInfo("[ranged] BowsBeforeHoes is installed: it handles bow draw, so Stabby's bow draw setting is off here. Crossbow reload still applies.");
                    }
                }
                return BowDrawEnabled.Value && !s_bowsBeforeHoes.Value;
            }
        }
    }
}
