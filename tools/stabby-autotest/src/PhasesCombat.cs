// Phases that swing.
//   K  baseline: each vanilla donor weapon swings itself; its hit clips and hit-event counts are the oracle.
//   C  dual combos for each pair class: which weapon on which step, the numbers, the hits, durability.
//   G  the grip key per family, off-hand rules around it, the knife refusal.
//   M  eating stows the main weapon: the off hand must not attack meanwhile.
//   T  throwables in the off hand (the bomb-and-axe bug).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace StabbyAutoTest
{
    public partial class AutoTest
    {
        // ------------------------------------------------------------------------------------------ K: donor baselines

        IEnumerator PhaseBaseline()
        {
            var donors = new[]
            {
                "SwordIron", "AxeIron", "MaceIron", "SpearBronze", "THSwordKrom", "Battleaxe", "SledgeIron", "AtgeirIron",
                "AxeBerzerkr", "KnifeSkollAndHati",
            };
            baseline.Clear();
            var got = new List<SwingRec>();
            var silent = new List<string>();
            int steps = 0;
            MakeTarget();
            foreach (string name in donors)
            {
                foreach (bool secondary in new[] { false, true })
                {
                    Attack a = secondary ? Shared(name).m_secondaryAttack : Shared(name).m_attack;
                    if (!IsSwingAttack(a)) continue;
                    yield return Reset();
                    yield return Equip(Give(name));
                    yield return Swings(secondary, secondary ? 1 : Math.Max(1, a.m_attackChainLevels), got);
                    if (got.Count == 0) silent.Add($"{name} {a.m_attackAnimation}: no attack started");
                    foreach (SwingRec s in got)
                    {
                        steps++;
                        if (s.Triggers == 0 || s.Clips.Count == 0) silent.Add($"{name} {BaseKey(s)}: events {s.Triggers}, clips {s.Clips.Count}");
                        else baseline[BaseKey(s)] = (new HashSet<string>(s.Clips), s.Triggers);
                    }
                }
            }
            Note("donor baselines", string.Join("; ", baseline.OrderBy(k => k.Key).Select(k => $"{k.Key}: {string.Join("+", k.Value.clips)} x{k.Value.triggers}")));
            Check(silent.Count == 0 && steps > 0, "the donor weapons themselves play and fire (the oracle for the borrowed moves)",
                silent.Count == 0 ? $"{baseline.Count} animation steps recorded from {donors.Length} weapons" : $"{silent.Count} of {steps} steps unusable: " + string.Join("; ", silent.Take(6)));
        }

        // ------------------------------------------------------------------------------------------ C: dual combos

        IEnumerator PhaseDual()
        {
            var cases = new (string kind, string right, string left, string donor, Factor fRight, Factor fLeft)[]
            {
                ("1H+1H", "SwordBronze", "AxeBronze", "AxeBerzerkr", Plain, OffHand),
                ("1H+1H same weapon", "AxeIron", "AxeIron", "AxeBerzerkr", Plain, OffHand),
                ("1H+2H", "SwordBronze", "Battleaxe", "AxeBerzerkr", Plain, TwoInOne),
                ("2H+1H", "Battleaxe", "SwordBronze", "AxeBerzerkr", TwoInOne, OffHand),
                ("2H+2H", "THSwordKrom", "SledgeIron", "AxeBerzerkr", Dual2H, Dual2H),
                ("knife+sword", "KnifeCopper", "SwordBronze", "AxeBerzerkr", Plain, OffHand),
                ("sword+knife", "SwordBronze", "KnifeCopper", "AxeBerzerkr", Plain, OffHand),
                ("knife+knife", "KnifeCopper", "KnifeFlint", "KnifeSkollAndHati", Plain, OffHand),
            };
            var got = new List<SwingRec>();
            MakeTarget();
            int n = 0;
            foreach (var (kind, rightName, leftName, donor, fRight, fLeft) in cases)
            {
                yield return Reset();
                var r = Give(rightName);
                var l = Give(leftName);
                yield return Equip(r, l);
                if (!InHands(r, l)) { Check(false, $"combo {kind}: set-up", HandsText(P)); continue; }

                Move right = Expect(rightName, donor, false, fRight);
                // the off hand: the same donor step, with the left weapon's own stamina
                Move left = Expect(leftName, donor, false, fLeft);
                float dr = r.m_durability, dl = l.m_durability;
                int levels = ComboLength(right);
                yield return Swings(false, levels + 1, got);
                Judge($"combo {kind} ({rightName}+{leftName})", got, levels + 1,
                    level => (level & 1) == 1 ? (l, left) : (r, right));

                int rightHits = got.Count(s => s.Weapon == r && s.Hits.Count > 0);
                int leftHits = got.Count(s => s.Weapon == l && s.Hits.Count > 0);
                if (rightHits > 0 && leftHits > 0)
                    Check(r.m_durability < dr && l.m_durability < dl, $"combo {kind}: each weapon wears from its own hits",
                        $"{rightName} {F(dr)} -> {F(r.m_durability)} ({rightHits} hits), {leftName} {F(dl)} -> {F(l.m_durability)} ({leftHits} hits)");
                else NotAssessed($"combo {kind}: each weapon wears from its own hits", $"hits landed: right {rightHits}, left {leftHits}");

                Move second = Expect(rightName, donor, true, fRight);
                yield return Swings(true, 1, got);
                Judge($"secondary {kind}", got, 1, level => (r, second));
                CheckHands($"{kind}: hands unchanged after attacking", r, l);
                if (n++ < 2)
                {
                    var pictured = new List<SwingRec>();
                    yield return Swings(false, 2, pictured, $"swing_{kind.Replace('+', '_')}");
                }
            }

            // a broken off-hand weapon is not used
            yield return Reset();
            var sword = Give("SwordBronze");
            var axe = Give("AxeBronze");
            yield return Equip(sword, axe);
            axe.m_durability = 0f;
            yield return Swings(false, 4, got);
            if (got.Count < 2) Check(false, "broken off-hand weapon: combo", $"{got.Count} attacks");
            else Check(got.All(s => s.Weapon == sword), "a broken off-hand weapon is never swung",
                string.Join(" ", got.Select(s => $"{s.Level}:{s.WeaponName}")));
            RemoveTarget();
        }

        // ------------------------------------------------------------------------------------------ G: grips

        IEnumerator PhaseGrips()
        {
            KeyCode gripKey = Get<KeyCode>("Grip Toggle");
            var cases = new (string family, string weapon, int hands, string primary, string secondary)[]
            {
                ("greatsword in one hand", "THSwordKrom", 1, "SwordIron", "SwordIron"),
                ("battleaxe in one hand", "Battleaxe", 1, "AxeIron", "AxeIron"),
                ("sledge in one hand", "SledgeIron", 1, "MaceIron", "MaceIron"),
                ("atgeir in one hand", "AtgeirBronze", 1, "SpearBronze", "SwordIron"),
                ("sword in two hands", "SwordBronze", 2, "THSwordKrom", "THSwordKrom"),
                ("axe in two hands", "AxeBronze", 2, "Battleaxe", "Battleaxe"),
                ("mace in two hands", "MaceBronze", 2, "SledgeIron", "SledgeIron"),
                ("club in two hands", "Club", 2, "SledgeIron", "SledgeIron"),
                ("spear in two hands", "SpearBronze", 2, "AtgeirIron", "AtgeirIron"),
            };
            var got = new List<SwingRec>();
            MakeTarget();
            int n = 0;
            foreach (var (family, weapon, hands, primary, secondary) in cases)
            {
                yield return Reset();
                var w = Give(weapon);
                yield return Equip(w);
                CheckPose($"{family}: before the grip key", Shared(weapon).m_animationState);
                yield return PressKey(gripKey);
                Check(Grip(w) == hands.ToString() && P.m_rightItem == w, $"{family}: grip key {gripKey} switches", $"grip {Grip(w)}, want {hands}; {HandsText(P)}");
                CheckPose(family, Shared(primary).m_animationState);
                RemoveTarget();
                yield return Shot($"pose_grip{++n:00}_{weapon}_{hands}h", 25f);
                MakeTarget();

                Factor f = hands == 1 ? TwoInOne : OneInTwo;
                Move m = Expect(weapon, primary, false, f);
                int levels = ComboLength(m);
                yield return Swings(false, levels, got);
                Judge(family, got, levels, level => (w, m));

                // a donor without a secondary (the sledge) leaves the weapon its own: a mace must still animate it in that pose
                Move s = Expect(weapon, secondary, true, f);
                yield return Swings(true, 1, got);
                if (string.IsNullOrEmpty(s.Anim))
                    Check(got.Count == 0, $"{family}: no secondary (neither the weapon nor the donor {secondary} has one)",
                        got.Count == 0 ? "none started" : got[0].ToString());
                else
                {
                    Judge($"{family}: secondary ({s.Anim}{(HasAttack(Shared(secondary).m_secondaryAttack) ? "" : ", the weapon's own")})",
                        got, 1, level => (w, s));
                    CheckPose($"{family}: pose after the secondary", Shared(primary).m_animationState);
                }

                // the grip belongs to the item
                yield return Unequip(w);
                yield return Equip(w);
                Check(Grip(w) == hands.ToString() && Statei == (int)Shared(primary).m_animationState,
                    $"{family}: the grip is still on the weapon after putting it away and back", $"grip {Grip(w)}, pose {State(Statei)}");

                yield return PressKey(gripKey);
                CheckPose($"{family}: grip key again", Shared(weapon).m_animationState);
                yield return Swings(false, 1, got);
                Check(Grip(w) == "native" && got.Count > 0 && got[0].Anim == Shared(weapon).m_attack.m_attackAnimation
                      && Near(got[0].DamageMult, Shared(weapon).m_attack.m_damageMultiplier) && got[0].Triggers > 0,
                    $"{family}: back to its own attack and numbers", $"grip {Grip(w)}; {(got.Count > 0 ? got[0].ToString() : "no attack")}");
            }

            // knives have no two-handed donor
            yield return Reset();
            var knife = Give("KnifeCopper");
            yield return Equip(knife);
            int mark = MessageMark();
            yield return PressKey(gripKey);
            var said = MessagesSince(mark);
            Check(Grip(knife) == "native" && Statei == (int)Shared("KnifeCopper").m_animationState
                  && said.Any(m => m.IndexOf("two hands", StringComparison.OrdinalIgnoreCase) >= 0),
                "knife: the grip key refuses with a message", $"grip {Grip(knife)}, pose {State(Statei)}, message '{string.Join(" / ", said)}'");

            // a two-handed weapon in one hand, with each off-hand thing
            yield return Reset();
            var great = Give("THSwordKrom");
            var shield = Give("ShieldWood");
            var torch = Give("Torch");
            var bomb = Give("BombOoze", 5);
            yield return Equip(great);
            yield return PressKey(gripKey);
            yield return Equip(shield);
            CheckHands("one-handed greatsword takes a shield", great, shield);
            var got2 = new List<SwingRec>();
            Move one = Expect("THSwordKrom", "SwordIron", false, TwoInOne);
            yield return Swings(false, ComboLength(one), got2);
            Judge("greatsword beside a shield", got2, ComboLength(one), level => (great, one));
            RemoveTarget();
            yield return Shot("pose_greatsword_shield", 25f);
            MakeTarget();
            yield return Equip(torch);
            CheckHands("one-handed greatsword takes a torch", great, torch, shield);
            yield return Unequip(torch);
            yield return Equip(bomb);
            CheckHands("one-handed greatsword takes a bomb", great, bomb, torch);
            yield return PressKey(gripKey);
            CheckHands("back to two hands: the off-hand item returns to the inventory", great, null, bomb);
            CheckPose("back to two hands", Shared("THSwordKrom").m_animationState);

            yield return Reset();
            var sword = Give("SwordBronze");
            var axe = Give("AxeBronze");
            yield return Equip(sword, axe);
            yield return PressKey(gripKey);
            Check(Grip(sword) == "2", "grip key on a pair gives the right weapon a two-hand grip", $"grip {Grip(sword)}");
            CheckHands("grip key on a pair: the off-hand weapon returns to the inventory", sword, null, axe);

            // the settings forbid a grip: the key says no
            yield return Reset();
            Set("Two Handed In One Hand", false);
            great = Give("THSwordKrom");
            yield return Equip(great);
            mark = MessageMark();
            yield return PressKey(gripKey);
            Check(Grip(great) == "native" && Statei == (int)Shared("THSwordKrom").m_animationState,
                "'Two Handed In One Hand' off: the grip key refuses", $"grip {Grip(great)}, message '{string.Join(" / ", MessagesSince(mark))}'");
            RestoreSettings();
            RemoveTarget();
        }

        // ------------------------------------------------------------------------------------------ M: eating

        /// <summary>Eating stows only the right hand; meanwhile the off-hand weapon or bomb must not attack.</summary>
        IEnumerator PhaseEating()
        {
            foreach (string offHand in new[] { "AxeBronze", "BombOoze" })
            {
                yield return Reset();
                var sword = Give("SwordBronze");
                var left = Give(offHand, offHand.StartsWith("Bomb") ? 5 : 1);
                var food = Give("Raspberry", 10);
                yield return Equip(sword, left);
                if (!InHands(sword, left)) { Check(false, $"eating with {offHand} in the off hand: set-up", HandsText(P)); continue; }
                int bombs = left.m_stack;
                foreach (bool secondary in new[] { false, true })
                {
                    string label = $"eating with {offHand} in the off hand, {(secondary ? "secondary" : "primary")} button";
                    yield return Idle(0.8f);
                    P.m_foods.Clear();
                    swings.Clear();
                    projectiles.Clear();
                    stowedStartCalls = 0;
                    P.UseItem(P.GetInventory(), food, false);
                    yield return null;
                    if (P.m_rightItem == sword)
                    {
                        // the game finds the food's prefab by reference, which an item in a real game does not share, so
                        // eating stows nothing here; put the right hand away the way eating would, to test the guard
                        Note($"{label}: the game's own eating", "did not stow the main weapon; stowing it directly instead");
                        P.HideHandItems(true, false);
                        yield return null;
                    }
                    bool stowed = P.m_rightItem == null && P.m_hiddenRightItem == sword && P.m_leftItem == left;
                    Check(stowed, $"{label}: with only the main weapon stowed, the off hand stays", HandsText(P));
                    if (!stowed) continue;
                    float t0 = Time.realtimeSinceStartup;
                    while (P.m_rightItem == null && Time.realtimeSinceStartup - t0 < 3f)
                    {
                        if (secondary) holdSecondary = true; else holdAttack = true;
                        yield return null;
                    }
                    holdAttack = holdSecondary = false;
                    if (P.m_rightItem == null) P.ShowHandItems(true, false);
                    yield return Idle(1f);
                    InvariantCheck("after eating");
                    var bad = swings.Where(s => s.Stowed || s.Weapon == left).ToList();
                    if (stowedStartCalls == 0) NotAssessed($"{label}: nothing attacks", "the held button never reached StartAttack while the weapon was stowed");
                    else Check(bad.Count == 0 && Has(left) && left.m_stack == bombs && projectiles.All(x => x != offHand), $"{label}: nothing attacks from the off hand",
                        $"{stowedStartCalls} attack request(s) while stowed, {bad.Count} attack(s) with the off hand or while stowed" +
                        (bad.Count > 0 ? ": " + bad[0] : "") + $"; count {left.m_stack} of {bombs}");
                    CheckHands($"{label}: the main weapon comes back afterwards", sword, left);
                }
            }
        }

        // ------------------------------------------------------------------------------------------ T: throwables

        /// <summary>One off-hand throw with the secondary button: the bomb stack goes down by one, nothing else is used up.</summary>
        static IEnumerator Throw(string label, ItemDrop.ItemData weapon, ItemDrop.ItemData bomb, bool secondary)
        {
            int count = bomb.m_stack;
            var inventory = P.GetInventory().GetAllItems().Where(i => i != bomb).ToList();
            projectiles.Clear();
            var got = new List<SwingRec>();
            yield return Swings(secondary, 1, got);
            yield return Sec(0.6f);
            SwingRec s = got.Count > 0 ? got[0] : null;
            Check(got.Count == 1 && s.Weapon == bomb && s.Consume && s.Anim == bomb.m_shared.m_attack.m_attackAnimation,
                $"{label}: the throw is the bomb's own attack with the bomb as its weapon",
                got.Count == 0 ? "no attack started" : $"{got.Count} attack(s): {s}");
            Check(s != null && s.InAttack && s.Triggers > 0, $"{label}: the throw animation plays and its event fires",
                s == null ? "no attack" : $"InAttack {s.InAttack}, events {s.Triggers}, statei {State(s.Statei)}");
            bool gone = count == 1 ? !Has(bomb) : Has(bomb) && bomb.m_stack == count - 1;
            Check(gone, $"{label}: bomb count {count} -> {count - 1}", Has(bomb) ? $"stack {bomb.m_stack}" : "bomb no longer in the inventory");
            var lost = inventory.Where(i => !Has(i)).ToList();
            Check(lost.Count == 0 && (weapon == null || (Has(weapon) && P.m_rightItem == weapon && weapon.m_equipped)),
                $"{label}: nothing but the bomb is used up; the weapon stays in hand",
                (lost.Count == 0 ? $"0 of {inventory.Count} other items lost" : "LOST " + string.Join(", ", lost.Select(Name))) + "; " + HandsText(P));
            if (projectiles.Count == 0) Check(false, $"{label}: a projectile flies", "no projectile was set up");
            else Check(projectiles.All(x => x == Name(bomb)), $"{label}: the projectile carries the bomb", string.Join(", ", projectiles));
        }

        IEnumerator PhaseThrowables()
        {
            var got = new List<SwingRec>();
            foreach (bool bombFirst in new[] { false, true })
            {
                string order = bombFirst ? "bomb equipped first" : "axe equipped first";
                yield return Reset();
                var axe = Give("AxeBronze");
                var bomb = Give("BombOoze", 5);
                if (bombFirst) yield return Equip(bomb, axe); else yield return Equip(axe, bomb);
                CheckHands($"axe + ooze bomb ({order}): axe right, bomb left", axe, bomb);
                CheckPose($"axe + bomb ({order}): the axe's own pose", Shared("AxeBronze").m_animationState);
                Check(P.GetCurrentBlocker() == axe, $"axe + bomb ({order}): the axe blocks", "blocker " + Name(P.GetCurrentBlocker()));
                if (!InHands(axe, bomb)) continue;

                yield return Shot($"pose_axe_bomb_{(bombFirst ? 2 : 1)}", 25f);
                MakeTarget();
                int levels = Shared("AxeBronze").m_attack.m_attackChainLevels;
                for (int round = 0; round < 2; round++)
                {
                    yield return Swings(false, levels + 1, got);
                    Check(got.Count >= levels && got.All(s => s.Weapon == axe && !s.Consume && s.Anim == Shared("AxeBronze").m_attack.m_attackAnimation) && bomb.m_stack == 5 && Has(axe),
                        $"axe + bomb ({order}), primary combo {round + 1}: every step is the axe's own swing, no bomb used",
                        $"{got.Count} steps: {string.Join(" ", got.Select(s => $"{s.Level}:{s.WeaponName}/{s.Anim}"))}; bombs {bomb.m_stack}");
                }
                RemoveTarget();
                for (int t = 1; t <= 3; t++)
                    yield return Throw($"axe + bomb ({order}), off-hand throw {t} of 3", axe, bomb, true);
                CheckHands($"axe + bomb ({order}): hands as before after the throws", axe, bomb);
                yield return PressKey(Get<KeyCode>("Swap Hands"));
                CheckHands("the swap key does not move a bomb into the right hand", axe, bomb);
            }

            // every other kind of one-handed weapon beside a bomb: the bomb is thrown, never the weapon.
            // The spear matters most: its own secondary attack throws the spear itself.
            foreach (string weaponName in new[] { "SwordBronze", "MaceBronze", "Club", "KnifeCopper", "SpearBronze" })
            {
                yield return Reset();
                var weapon = Give(weaponName);
                var held = Give("BombOoze", 5);
                yield return Equip(weapon, held);
                CheckHands($"{weaponName} + ooze bomb: weapon right, bomb left", weapon, held);
                if (!InHands(weapon, held)) continue;

                MakeTarget();
                int steps = Math.Max(1, Shared(weaponName).m_attack.m_attackChainLevels);
                yield return Swings(false, steps, got);
                Check(got.Count >= steps && got.All(s => s.Weapon == weapon && !s.Consume && s.Anim == Shared(weaponName).m_attack.m_attackAnimation) && held.m_stack == 5 && Has(weapon),
                    $"{weaponName} + bomb, primary: every step is the weapon's own attack, no bomb used",
                    $"{got.Count} steps: {string.Join(" ", got.Select(s => $"{s.Level}:{s.WeaponName}/{s.Anim}"))}; bombs {held.m_stack}");
                RemoveTarget();
                for (int t = 1; t <= 2; t++)
                    yield return Throw($"{weaponName} + bomb, off-hand throw {t} of 2", weapon, held, true);
                CheckHands($"{weaponName} + bomb: hands as before after the throws", weapon, held);
            }

            // the last bomb, from the off hand
            yield return Reset();
            var a = Give("AxeBronze");
            var last = Give("BombOoze", 1);
            yield return Equip(a, last);
            yield return Throw("last bomb from the off hand", a, last, true);
            InvariantCheck("after the last bomb");
            CheckHands("after the last bomb: axe alone", a, null);

            // beside a two-handed weapon held in one hand
            yield return Reset();
            var great = Give("THSwordKrom");
            great.m_customData["stabby.grip"] = "1";
            var b = Give("BombOoze", 5);
            yield return Equip(great, b);
            CheckHands("bomb beside a one-handed greatsword", great, b);
            yield return Throw("bomb beside a one-handed greatsword", great, b, true);
            MakeTarget();
            yield return Swings(false, 1, got);
            Move m = Expect("THSwordKrom", "SwordIron", false, TwoInOne);
            Judge("greatsword beside a bomb, primary", got, 1, level => (great, m));
            RemoveTarget();

            // a pair, then a bomb: the bomb takes the off hand
            yield return Reset();
            var sword = Give("SwordBronze");
            var axe2 = Give("AxeBronze");
            var b2 = Give("BombOoze", 5);
            yield return Equip(sword, axe2, b2);
            CheckHands("a bomb replaces the off-hand weapon", sword, b2, axe2);

            // unequip the weapon: the bomb moves right and throws as vanilla does
            yield return Unequip(sword);
            CheckHands("weapon put away: the bomb moves to the right hand", b2, null, sword);
            yield return Throw("bomb in the right hand (primary, vanilla)", null, b2, false);
        }
    }
}
