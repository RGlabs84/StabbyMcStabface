// Phases about what is in which hand.
//   A  boot: the plugin, its patches, its settings' defaults against the design, the two keys unbound.
//   E  equipping: every pair class, replacements, exclusions, the blocker.
//   H  swap key, unequip promotion, stow and draw (the game's Hide button), tool equip.
//   R  server rules changed while holding things (single player: this process is the server).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;

namespace StabbyAutoTest
{
    public partial class AutoTest
    {
        // ------------------------------------------------------------------------------------------ A: boot

        IEnumerator PhaseBoot()
        {
            bool loaded = Chainloader.PluginInfos.ContainsKey(ModGuid);
            Check(loaded, "plugin loaded", loaded ? ModGuid + " " + Chainloader.PluginInfos[ModGuid].Metadata.Version : "not in Chainloader.PluginInfos");
            if (!loaded) yield break;

            List<string> patched = PatchedBy(ModGuid);
            Check(patched.Count > 0, "the mod's Harmony patches are applied", $"{patched.Count} methods: {string.Join(", ", patched)}");

            // A patch class that throws in PatchAll stops the ones after it and the plugin's own start, before the driver
            // listens for errors: every [HarmonyPatch] class must have its target patched, and the plugin must say Active.
            Assembly modAsm = Chainloader.PluginInfos[ModGuid].Instance.GetType().Assembly;
            var unpatched = new List<string>();
            int classes = 0;
            foreach (Type t in modAsm.GetTypes())
            {
                List<HarmonyMethod> attrs = HarmonyMethodExtensions.GetFromType(t);
                if (attrs == null || attrs.Count == 0) continue;
                HarmonyMethod target = HarmonyMethod.Merge(attrs);
                if (target.declaringType == null || target.methodName == null) continue;
                classes++;
                string name = target.declaringType.Name + "." + target.methodName;
                if (!patched.Contains(name)) unpatched.Add($"{t.Name} -> {name}");
            }
            Check(classes > 0 && unpatched.Count == 0, "every patch class of the mod is applied",
                $"{classes - unpatched.Count} of {classes} applied" + (unpatched.Count > 0 ? "; unpatched: " + string.Join(", ", unpatched) : ""));
            object active = modAsm.GetType("StabbyMcStabface.Plugin")?.GetProperty("Active", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)?.GetValue(null);
            Check(active is bool b && b, "the mod finished starting (Plugin.Active)", $"Active = {active ?? "not found"}");

            var defaults = new (string key, object want)[]
            {
                ("Lock Configuration", true), ("Dual Wield", true), ("Dual Wield Two Handed", true),
                ("Two Handed In One Hand", true), ("One Handed In Two Hands", true), ("Use While Building", true),
                ("Two Handed In One Hand Damage", 0.7f), ("Two Handed In One Hand Stamina", 1.3f),
                ("One Handed In Two Hands Damage", 1.4f), ("One Handed In Two Hands Stagger", 1.2f),
                ("Dual Two Handed Damage", 0.7f), ("Dual Two Handed Stamina", 1.5f), ("Off Hand Damage", 0.8f),
                ("Crossbow Reload Enabled", true), ("Crossbow Reload Time", 0.5f), ("Bow Draw Enabled", true), ("Bow Draw Time", 0.5f),
                ("Grip Toggle", KeyCode.I), ("Swap Hands", KeyCode.LeftAlt),
            };
            var bad = new List<string>();
            foreach (var (key, want) in defaults)
            {
                try
                {
                    object def = Entry(key).DefaultValue;
                    if (!Equals(def, want)) bad.Add($"{key} = {def}, design {want}");
                }
                catch (Exception e) { bad.Add(e.Message); }
            }
            Check(bad.Count == 0, "setting defaults are the design's", bad.Count == 0 ? $"{defaults.Length} of {defaults.Length}" : string.Join("; ", bad));

            string excluded = Get<string>("Excluded Items");
            var need = new[] { "SpearChitin", "PickaxeStone", "PickaxeAntler", "PickaxeBronze", "PickaxeIron", "PickaxeBlackMetal" };
            var missing = need.Where(n => !excluded.Split(',').Select(x => x.Trim()).Contains(n)).ToList();
            Check(missing.Count == 0, "harpoon and pickaxes excluded by default", missing.Count == 0 ? excluded : "missing " + string.Join(",", missing));

            CheckKeyUnbound("grip key", Get<KeyCode>("Grip Toggle"));
            CheckKeyUnbound("swap key", Get<KeyCode>("Swap Hands"));
        }

        static List<string> PatchedBy(string owner)
        {
            var list = new List<string>();
            foreach (MethodBase m in Harmony.GetAllPatchedMethods())
            {
                var info = Harmony.GetPatchInfo(m);
                if (info != null && info.Owners.Contains(owner)) list.Add(m.DeclaringType?.Name + "." + m.Name);
            }
            return list.Distinct().OrderBy(x => x).ToList();
        }

        /// <summary>No game button (as bound in this fresh profile) sits on the key. Read through reflection:
        /// Unity.InputSystem is not in libs-Tools.</summary>
        static void CheckKeyUnbound(string what, KeyCode key)
        {
            string path = key >= KeyCode.A && key <= KeyCode.Z ? key.ToString().ToLowerInvariant()
                : key == KeyCode.LeftAlt ? "leftAlt" : null;
            if (path == null) { NotAssessed(what + " unbound in the game's controls", $"no input path mapping in the test for {key}"); return; }
            try
            {
                object zi = AccessTools.Property(typeof(ZInput), "instance")?.GetValue(null, null)
                            ?? AccessTools.Field(typeof(ZInput), "m_instance")?.GetValue(null);
                var buttons = (IDictionary)AccessTools.Field(typeof(ZInput), "m_buttons").GetValue(zi);
                var users = new List<string>();
                int looked = 0;
                foreach (DictionaryEntry e in buttons)
                {
                    object action = AccessTools.Property(e.Value.GetType(), "ButtonAction").GetValue(e.Value, null);
                    if (action == null) continue;
                    var bindings = (IEnumerable)AccessTools.Property(action.GetType(), "bindings").GetValue(action, null);
                    looked++;
                    foreach (object b in bindings)
                    {
                        var effective = AccessTools.Property(b.GetType(), "effectivePath").GetValue(b, null) as string;
                        if (effective != null && effective.EndsWith("/" + path, StringComparison.OrdinalIgnoreCase)
                            && effective.IndexOf("keyboard", StringComparison.OrdinalIgnoreCase) >= 0) users.Add((string)e.Key);
                    }
                }
                if (looked == 0) NotAssessed(what + " unbound in the game's controls", "no button bindings could be read");
                else Check(users.Count == 0, what + " unbound in the game's controls",
                    users.Count == 0 ? $"{key}: none of {looked} buttons" : $"{key} is also bound to {string.Join(", ", users)}");
            }
            catch (Exception e) { NotAssessed(what + " unbound in the game's controls", "could not read ZInput: " + e.Message); }
        }

        // ------------------------------------------------------------------------------------------ E: equipping

        static void CheckHands(string label, ItemDrop.ItemData right, ItemDrop.ItemData left, params ItemDrop.ItemData[] away)
        {
            bool ok = InHands(right, left)
                      && (right == null || right.m_equipped) && (left == null || left.m_equipped)
                      && away.All(PutAway);
            Check(ok, label, $"{HandsText(P)}; want R={Name(right)} L={Name(left)}" +
                             (away.Length > 0 ? "; put away: " + string.Join(", ", away.Select(a => $"{Name(a)}={(PutAway(a) ? "yes" : "NO")}")) : ""));
        }

        IEnumerator PhaseEquip()
        {
            // every pair class: second melee weapon goes to the left hand; the pose is the donor's
            var pairs = new (string kind, string right, string left, string donor)[]
            {
                ("1H+1H", "SwordBronze", "AxeBronze", "AxeBerzerkr"),
                ("1H+1H same weapon twice", "AxeIron", "AxeIron", "AxeBerzerkr"),
                ("1H+2H", "SwordBronze", "Battleaxe", "AxeBerzerkr"),
                ("2H+1H", "Battleaxe", "SwordBronze", "AxeBerzerkr"),
                ("2H+2H", "THSwordKrom", "SledgeIron", "AxeBerzerkr"),
                ("2H atgeir+1H mace", "AtgeirBronze", "MaceBronze", "AxeBerzerkr"),
                ("knife+sword", "KnifeCopper", "SwordBronze", "AxeBerzerkr"),
                ("sword+knife", "SwordBronze", "KnifeCopper", "AxeBerzerkr"),
                ("knife+knife", "KnifeCopper", "KnifeFlint", "KnifeSkollAndHati"),
            };
            int n = 0;
            foreach (var (kind, rightName, leftName, donor) in pairs)
            {
                yield return Reset();
                var r = Give(rightName);
                var l = Give(leftName);
                yield return Equip(r, l);
                CheckHands($"pair {kind}: {rightName} right, {leftName} left", r, l);
                yield return Sec(0.3f);
                CheckPose($"pair {kind}", Shared(donor).m_animationState);
                var blocker = P.GetCurrentBlocker();
                Check(blocker == r, $"pair {kind}: the right-hand weapon blocks", "blocker " + Name(blocker) + (blocker == l ? " (the left)" : ""));
                Check(P.m_visEquipment.m_rightItemInstance != null && P.m_visEquipment.m_leftItemInstance != null,
                    $"pair {kind}: both weapons drawn on the character", $"right model {(P.m_visEquipment.m_rightItemInstance != null)}, left model {(P.m_visEquipment.m_leftItemInstance != null)}");
                yield return Shot($"pose_pair{++n:00}_{rightName}_{leftName}", 25f);
            }

            // the player's own path: use from the inventory (a queued equip action)
            yield return Reset();
            var sword = Give("SwordBronze");
            var axe = Give("AxeBronze");
            P.UseItem(P.GetInventory(), sword, false);
            yield return Idle(0.5f);
            P.UseItem(P.GetInventory(), axe, false);
            yield return Idle(0.5f);
            InvariantCheck("after the queued equips");
            CheckHands("equip from the inventory (queued action) makes a pair", sword, axe);
            P.UseItem(P.GetInventory(), axe, false);
            yield return Idle(0.5f);
            CheckHands("using the off-hand weapon again puts it away", sword, null, axe);

            // a third weapon replaces the off hand
            yield return Equip(axe);
            var mace = Give("MaceBronze");
            yield return Equip(mace);
            CheckHands("a third melee weapon replaces the off hand", sword, mace, axe);

            // torch and shield take the off hand, the right weapon stays
            var torch = Give("Torch");
            yield return Equip(torch);
            CheckHands("a torch takes the off hand of a pair", sword, torch, mace);
            var shield = Give("ShieldWood");
            yield return Equip(shield);
            CheckHands("a shield replaces the torch", sword, shield, torch);
            yield return Equip(axe);
            CheckHands("a second weapon beside a shield: vanilla, the shield stays and the right-hand weapon changes", axe, shield, sword);

            // bow: vanilla, both go
            yield return Reset();
            sword = Give("SwordBronze");
            axe = Give("AxeBronze");
            var bow = Give("Bow");
            yield return Equip(sword, axe, bow);
            CheckHands("a bow puts a pair away", null, bow, sword, axe);

            // a two-handed weapon alone and a shield: vanilla (the shield replaces it)
            yield return Reset();
            var great = Give("THSwordKrom");
            shield = Give("ShieldWood");
            yield return Equip(great, shield);
            CheckHands("a shield with a two-handed weapon in two hands is vanilla", null, shield, great);

            // excluded and not-melee items stay vanilla
            foreach (string name in new[] { "PickaxeIron", "SpearChitin", "KnifeButcher" })
            {
                yield return Reset();
                sword = Give("SwordBronze");
                var other = Give(name);
                yield return Equip(sword, other);
                CheckHands($"{name} after a sword replaces it (never part of a pair)", other, null, sword);
                yield return Equip(sword);
                CheckHands($"a sword after {name} replaces it", sword, null, other);
            }

            // a broken weapon is refused, as vanilla refuses it
            yield return Reset();
            sword = Give("SwordBronze");
            axe = Give("AxeBronze");
            axe.m_durability = 0f;
            yield return Equip(sword);
            bool accepted = P.EquipItem(axe);
            yield return Sec(0.3f);
            Check(!accepted && InHands(sword, null), "a broken weapon cannot go into the off hand", $"EquipItem = {accepted}; {HandsText(P)}");
        }

        // ------------------------------------------------------------------------------------------ H: swap, promotion, stow, tools

        IEnumerator PhaseHandsKeys()
        {
            KeyCode swap = Get<KeyCode>("Swap Hands");
            yield return Reset();
            var sword = Give("SwordBronze");
            var axe = Give("AxeBronze");
            yield return Equip(sword, axe);
            yield return PressKey(swap);
            CheckHands($"swap key {swap} swaps the pair", axe, sword);
            yield return PressKey(swap);
            CheckHands($"swap key {swap} swaps back", sword, axe);

            yield return Unequip(sword);
            CheckHands("unequipping the right weapon moves the left one into the right hand", axe, null, sword);
            yield return Equip(sword);
            yield return Unequip(sword);
            CheckHands("unequipping the left weapon leaves the right one", axe, null, sword);

            yield return Reset();
            var great = Give("THSwordKrom");
            var sledge = Give("SledgeIron");
            yield return Equip(great, sledge);
            yield return PressKey(swap);
            CheckHands("swap key swaps two two-handed weapons", sledge, great);
            yield return Unequip(sledge);
            CheckHands("promotion of a two-handed weapon from the left", great, null, sledge);

            // stow and draw through the game's Hide button (Player.Update -> HideHandItems / ShowHandItems)
            var cases = new (string label, string[] items, string grip)[]
            {
                ("sword+axe", new[] { "SwordBronze", "AxeBronze" }, null),
                ("same weapon twice", new[] { "AxeIron", "AxeIron" }, null),
                ("battleaxe+greatsword", new[] { "Battleaxe", "THSwordKrom" }, null),
                ("axe+bomb", new[] { "AxeBronze", "BombOoze" }, null),
                ("one-handed-grip greatsword+shield", new[] { "THSwordKrom", "ShieldWood" }, "1"),
            };
            foreach (var (label, items, grip) in cases)
            {
                yield return Reset();
                var a = Give(items[0], items[0].StartsWith("Bomb") ? 5 : 1);
                var b = Give(items[1], items[1].StartsWith("Bomb") ? 5 : 1);
                if (grip != null) a.m_customData["stabby.grip"] = grip;
                yield return Equip(a, b);
                if (!InHands(a, b)) { Check(false, $"stow {label}: set-up", HandsText(P)); continue; }
                yield return PressButton("Hide");
                yield return Sec(1f);
                InvariantCheck("stowed");
                Check(P.m_rightItem == null && P.m_leftItem == null && P.m_hiddenRightItem == a && P.m_hiddenLeftItem == b,
                    $"stow {label}: both put on the back and stay there", HandsText(P));
                yield return PressButton("Hide");
                yield return Sec(1f);
                InvariantCheck("drawn");
                CheckHands($"draw {label}: the same item back in each hand", a, b);
            }

            // only the right hand stowed (the game does this when sitting or attached): the left must not move over
            yield return Reset();
            sword = Give("SwordBronze");
            axe = Give("AxeBronze");
            yield return Equip(sword, axe);
            P.HideHandItems(true);
            yield return Sec(0.8f);
            InvariantCheck("right hand stowed");
            Check(P.m_rightItem == null && P.m_hiddenRightItem == sword && P.m_leftItem == axe,
                "stowing only the right hand: the left weapon stays in the left", HandsText(P));
            P.ShowHandItems(true);
            yield return Sec(0.8f);
            InvariantCheck("right hand drawn");
            CheckHands("drawing it again restores the pair", sword, axe);

            // tools: put both away, nothing left half-equipped
            foreach (string tool in new[] { "Hammer", "Hoe", "Cultivator" })
            {
                yield return Reset();
                sword = Give("SwordBronze");
                axe = Give("AxeBronze");
                var t = Give(tool);
                yield return Equip(sword, axe, t);
                yield return Sec(0.5f);
                InvariantCheck("tool over a pair");
                CheckHands($"{tool} over a pair: tool alone, both weapons put away", t, null, sword, axe);
                yield return Unequip(t);
                CheckHands($"{tool} put away: hands empty", null, null, sword, axe, t);
            }

            // tool equipped while the pair is stowed
            yield return Reset();
            sword = Give("SwordBronze");
            axe = Give("AxeBronze");
            var hammer = Give("Hammer");
            yield return Equip(sword, axe);
            yield return PressButton("Hide");
            yield return Equip(hammer);
            CheckHands("hammer taken out while a pair is stowed", hammer, null, sword, axe);
        }

        // ------------------------------------------------------------------------------------------ R: rules changed at run time

        IEnumerator PhaseRules()
        {
            IEnumerator Pair(string a, string b, List<ItemDrop.ItemData> o, string grip = null)
            {
                yield return Reset();
                var x = Give(a);
                var y = Give(b, b.StartsWith("Bomb") ? 5 : 1);
                if (grip != null) x.m_customData["stabby.grip"] = grip;
                yield return Equip(x, y);
                o.Clear();
                o.Add(x);
                o.Add(y);
                if (!InHands(x, y)) Check(false, $"rules: set-up {a}+{b}", HandsText(P));
            }
            var it = new List<ItemDrop.ItemData>();

            yield return Pair("SwordBronze", "AxeBronze", it);
            Set("Dual Wield", false);
            yield return Sec(0.8f);
            InvariantCheck("Dual Wield off");
            CheckHands("Dual Wield turned off: the off-hand weapon goes back to the inventory", it[0], null, it[1]);
            CheckPose("Dual Wield turned off", Shared("SwordBronze").m_animationState);
            yield return Equip(it[1]);
            CheckHands("Dual Wield off: a second weapon replaces the first", it[1], null, it[0]);

            yield return Pair("SwordBronze", "AxeBronze", it);
            yield return Equip(Give("BombOoze", 5));
            var bomb = P.m_leftItem;
            Set("Dual Wield", false);
            yield return Sec(0.8f);
            CheckHands("Dual Wield turned off with a bomb in the off hand: bomb put away", it[0], null, bomb);

            foreach (var (r, l) in new[] { ("SwordBronze", "Battleaxe"), ("Battleaxe", "SwordBronze"), ("THSwordKrom", "SledgeIron") })
            {
                yield return Pair(r, l, it);
                Set("Dual Wield Two Handed", false);
                yield return Sec(0.8f);
                InvariantCheck("Dual 2H off");
                CheckHands($"Dual 2H turned off with {r}+{l}: left back to the inventory", it[0], null, it[1]);
            }

            yield return Pair("THSwordKrom", "ShieldWood", it, "1");
            Set("Two Handed In One Hand", false);
            yield return Sec(0.8f);
            InvariantCheck("2H-in-one off");
            CheckHands("'Two Handed In One Hand' turned off: the shield is put away", it[0], null, it[1]);
            CheckPose("'Two Handed In One Hand' turned off: greatsword back to its own pose", Shared("THSwordKrom").m_animationState);
            var got = new List<SwingRec>();
            yield return Swings(false, 1, got);
            Check(got.Count > 0 && got[0].Anim == Shared("THSwordKrom").m_attack.m_attackAnimation && Near(got[0].DamageMult, Shared("THSwordKrom").m_attack.m_damageMultiplier),
                "'Two Handed In One Hand' turned off: its own attack, full damage", got.Count > 0 ? got[0].ToString() : "no attack");

            yield return Reset();
            var sword = Give("SwordBronze");
            sword.m_customData["stabby.grip"] = "2";
            yield return Equip(sword);
            CheckPose("sword saved with a two-hand grip", Shared("THSwordKrom").m_animationState);
            Set("One Handed In Two Hands", false);
            yield return Sec(0.8f);
            CheckPose("'One Handed In Two Hands' turned off: pose back to one hand", Shared("SwordBronze").m_animationState);
            yield return Swings(false, 1, got);
            Check(got.Count > 0 && got[0].Anim == Shared("SwordBronze").m_attack.m_attackAnimation && Near(got[0].DamageMult, 1f),
                "'One Handed In Two Hands' turned off: its own attack, no bonus", got.Count > 0 ? got[0].ToString() : "no attack");

            yield return Pair("SwordBronze", "AxeBronze", it);
            Set("Excluded Items", Get<string>("Excluded Items") + ",SwordBronze");
            yield return Sec(0.8f);
            InvariantCheck("right excluded");
            CheckHands("right-hand weapon added to Excluded Items: the left weapon is put away", it[0], null, it[1]);

            yield return Pair("SwordBronze", "AxeBronze", it);
            Set("Excluded Items", Get<string>("Excluded Items") + ",AxeBronze");
            yield return Sec(0.8f);
            InvariantCheck("left excluded");
            CheckHands("off-hand weapon added to Excluded Items: it is put away", it[0], null, it[1]);

            // rules changed while stowed: drawing must not bring a forbidden pair back or lose track of an item
            yield return Pair("SwordBronze", "AxeBronze", it);
            yield return PressButton("Hide");
            yield return Sec(0.8f);
            Set("Dual Wield", false);
            yield return Sec(0.5f);
            yield return PressButton("Hide");
            yield return Sec(1f);
            InvariantCheck("drawn after the rule changed");
            Check(P.m_rightItem != null && P.m_leftItem == null, "Dual Wield turned off while stowed: drawing gives one weapon only", HandsText(P));

            // a balance number changed while the pair is out applies to the next swing
            yield return Pair("SwordBronze", "AxeBronze", it);
            Set("Off Hand Damage", 0.5f);
            yield return Sec(0.3f);
            yield return Swings(false, 2, got);
            Check(got.Count >= 2 && got[1].Weapon == it[1] && Near(got[1].DamageMult, Shared("AxeBronze").m_attack.m_damageMultiplier * 0.5f),
                "Off Hand Damage changed to 0.5: the next off-hand hit uses it", got.Count >= 2 ? got[1].ToString() : $"{got.Count} attacks");
            RestoreSettings();
        }
    }
}
