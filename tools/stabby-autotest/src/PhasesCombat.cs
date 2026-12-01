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

        // ------------------------------------------------------------------------------------------ P: which end leads

        static Quaternion? RightModelRotation()
        {
            GameObject m = P.m_visEquipment.m_rightItemInstance;
            return m ? m.transform.localRotation : (Quaternion?)null;
        }

        static string Angle(Quaternion? a, Quaternion? b) =>
            a.HasValue && b.HasValue ? F(Quaternion.Angle(a.Value, b.Value)) + " deg" : "no model";

        // a spear in two hands is also laid on the atgeir's line, so its turn is half a circle give or take that lean
        static bool Turned(Quaternion? rest, Quaternion? now) =>
            rest.HasValue && now.HasValue && Quaternion.Angle(rest.Value, now.Value) > 150f;

        static bool AsPlaced(Quaternion? rest, Quaternion? now) =>
            rest.HasValue && now.HasValue && Quaternion.Angle(rest.Value, now.Value) < 1f;

        static Vector3? RightModelPosition()
        {
            GameObject m = P.m_visEquipment.m_rightItemInstance;
            return m ? m.transform.localPosition : (Vector3?)null;
        }

        // the right-hand model's shaft, measured by the mod's own line fit (Shaft.cs, compiled into this driver too)
        static GameObject shaftModel;
        static Vector3 shaftCentre, shaftAxis;
        static float shaftLength;
        static string shaftHow = "";

        static bool MeasureShaft()
        {
            GameObject m = P.m_visEquipment.m_rightItemInstance;
            if (!m) return false;
            if (m == shaftModel) return true;
            if (!StabbyMcStabface.Shaft.Of(m, m.transform, out shaftCentre, out shaftAxis, out shaftLength, out shaftHow)) return false;
            shaftModel = m;
            return true;
        }

        /// <summary>The right-hand model's shaft as a world segment, end to end.</summary>
        static bool Shaft(out Vector3 a, out Vector3 b)
        {
            a = b = Vector3.zero;
            if (!MeasureShaft()) return false;
            Transform root = shaftModel.transform;
            a = root.TransformPoint(shaftCentre - shaftAxis * shaftLength / 2f);
            b = root.TransformPoint(shaftCentre + shaftAxis * shaftLength / 2f);
            return true;
        }

        /// <summary>The held shaft as a line in the main hand's space (where the game attaches it): a point on it and its way.</summary>
        static bool HandLine(out Vector3 point, out Vector3 dir)
        {
            point = dir = Vector3.zero;
            Transform hand = P.m_visEquipment.m_rightHand;
            if (!hand || !Shaft(out Vector3 a, out Vector3 b)) return false;
            point = hand.InverseTransformPoint((a + b) / 2f);
            dir = hand.InverseTransformDirection(b - a).normalized;
            return true;
        }

        /// <summary>How far the off hand is from the held shaft, in metres (-1: nothing to measure).</summary>
        static float OffHandGap()
        {
            Transform hand = P.m_visEquipment.m_leftHand;
            if (!hand || !Shaft(out Vector3 a, out Vector3 b)) return -1f;
            Vector3 ab = b - a;
            float t = Mathf.Clamp01(Vector3.Dot(hand.position - a, ab) / ab.sqrMagnitude);
            return Vector3.Distance(hand.position, a + t * ab);
        }

        /// <summary>How far the shaft reaches in front of the main hand, along the way the player faces, in metres.</summary>
        static float Reach()
        {
            Transform hand = P.m_visEquipment.m_rightHand;
            if (!hand || !Shaft(out Vector3 a, out Vector3 b)) return -1f;
            Vector3 fwd = P.transform.forward;
            return Mathf.Max(Vector3.Dot(a - hand.position, fwd), Vector3.Dot(b - hand.position, fwd));
        }

        const float OnShaft = 0.08f;   // an off hand this close to the shaft line is holding it
        static bool gapSampling;
        static float gapMax;
        static int gapSamples, gapNear;

        IEnumerator SampleGap()
        {
            while (gapSampling)
            {
                float g = OffHandGap();
                if (g >= 0f) { gapSamples++; if (g <= OnShaft) gapNear++; if (g > gapMax) gapMax = g; }
                yield return null;
            }
        }

        /// <summary>Swings while measuring the off hand's distance from the shaft every frame:
        /// [0] the largest, [1] frames measured, [2] the share of frames with the hand on the shaft.</summary>
        IEnumerator SwingsMeasured(int count, List<SwingRec> got, string shotName, float[] gap)
        {
            gapMax = 0f; gapSamples = 0; gapNear = 0; gapSampling = true;
            StartCoroutine(SampleGap());
            yield return Swings(false, count, got, shotName);
            gapSampling = false;
            yield return null;
            gap[0] = gapSamples > 0 ? gapMax : -1f;
            gap[1] = gapSamples;
            gap[2] = gapSamples > 0 ? (float)gapNear / gapSamples : -1f;
        }

        /// <summary>
        /// D8.4: a spear in two hands borrows the atgeir's moves and is turned end for end in the hand so the point leads.
        /// The turn is checked by numbers; whether the point now leads is judged from the hit screenshots (spear_*,
        /// atgeir_*), which a person must look at. The atgeir in one hand (the spear's moves) is shot for the same look.
        /// </summary>
        IEnumerator PhaseSpearEnds()
        {
            KeyCode gripKey = Get<KeyCode>("Grip Toggle");
            var got = new List<SwingRec>();
            MakeTarget();

            // references: the two vanilla weapons swinging their own moves; the iron atgeir is the oracle for where the off
            // hand and the head sit in the moves a two-handed spear borrows
            float atgeirIdleGap = -1f, atgeirReach = -1f;
            var atgeirSwingGap = new float[3];
            bool atgeirLine = false;
            Vector3 atgeirPoint = Vector3.zero, atgeirDir = Vector3.zero;
            foreach (string vanilla in new[] { "AtgeirIron", "SpearBronze" })
            {
                yield return Reset();
                var v = Give(vanilla);
                yield return Equip(v);
                yield return Sec(0.8f);
                if (vanilla == "AtgeirIron")
                {
                    atgeirIdleGap = OffHandGap();
                    atgeirReach = Reach();
                    atgeirLine = HandLine(out atgeirPoint, out atgeirDir);
                    Note("[D8.4] iron atgeir (vanilla): shaft measured", $"{F(shaftLength)} m long, {shaftHow}");
                    yield return SwingsMeasured(3, got, $"ends_{vanilla}_vanilla", atgeirSwingGap);
                }
                else
                {
                    if (MeasureShaft()) Note("[D8.4] bronze spear: shaft measured", $"{F(shaftLength)} m long, {shaftHow}");
                    yield return Swings(false, 2, got, $"ends_{vanilla}_vanilla");
                }
            }
            Note("[D8.4] iron atgeir (vanilla): off hand to shaft",
                $"standing {F(atgeirIdleGap)} m; over {atgeirSwingGap[1]} frames of 3 swings the hand is on the shaft (within {F(OnShaft)} m) " +
                $"in {F(100f * atgeirSwingGap[2])}% of them, at most {F(atgeirSwingGap[0])} m off; head {F(atgeirReach)} m in front of the hand");

            yield return Reset();
            var spear = Give("SpearBronze");
            yield return Equip(spear);
            yield return Sec(0.8f);
            Quaternion? rest = RightModelRotation();
            Vector3? restPos = RightModelPosition();
            if (!Ready("[D8.4] spear in the right hand", P.m_rightItem == spear && rest.HasValue)) yield break;

            yield return PressKey(gripKey);
            yield return Sec(0.8f);
            Quaternion? twoHands = RightModelRotation();
            int zdoState = P.m_nview.GetZDO().GetInt(438569 + ZSyncAnimation.GetHash("statei"));
            Check(Grip(spear) == "2" && Statei == (int)ItemDrop.ItemData.AnimationState.Atgeir && Turned(rest, twoHands),
                "[D8.4] spear in two hands: the model is turned end for end",
                $"grip {Grip(spear)}, pose {State(Statei)}, turned {Angle(rest, twoHands)} from where the game placed it");
            Check(zdoState == (int)ItemDrop.ItemData.AnimationState.Atgeir,
                "[D8.4] spear in two hands: the pose the turn follows is on the player's ZDO (what other players read)",
                $"ZDO statei {State(zdoState)}");
            float spearIdleGap = OffHandGap(), spearReach = Reach();
            Check(spearIdleGap >= 0f && atgeirIdleGap >= 0f && spearIdleGap <= atgeirIdleGap + 0.05f,
                "[D8.4] spear in two hands, standing: the off hand is on the shaft (as on the iron atgeir's, within 5 cm)",
                $"off hand {F(spearIdleGap)} m from the spear's shaft; the atgeir's {F(atgeirIdleGap)} m");
            Check(spearReach >= 0f && atgeirReach >= 0f && spearReach >= 0.6f * atgeirReach,
                "[D8.4] spear in two hands, standing: the head reaches out in front of the hand (at least 60% of the iron atgeir's reach)",
                $"spear {F(spearReach)} m in front of the hand; the atgeir {F(atgeirReach)} m");
            if (HandLine(out Vector3 spearPoint, out Vector3 spearDir) && atgeirLine)
            {
                float lean = Vector3.Angle(spearDir, atgeirDir);
                lean = Mathf.Min(lean, 180f - lean);
                Vector3 off = atgeirPoint - spearPoint;
                float apart = (off - Vector3.Dot(off, spearDir) * spearDir).magnitude;
                Check(lean < 3f && apart < 0.02f,
                    "[D8.4] spear in two hands: its shaft lies on the iron atgeir's line in the hand (within 3 deg and 2 cm)",
                    $"{F(lean)} deg and {F(apart)} m off the atgeir's line; spear {shaftHow}");
            }
            else NotAssessed("[D8.4] spear in two hands: its shaft lies on the iron atgeir's line in the hand", "a shaft could not be measured");
            yield return Shot("ends_spear_2h_side", 90f);
            yield return Shot("ends_spear_2h_front", 0f);
            var spearSwingGap = new float[3];
            yield return SwingsMeasured(3, got, "ends_spear_2h", spearSwingGap);
            Check(spearSwingGap[2] >= 0f && atgeirSwingGap[2] >= 0f && spearSwingGap[2] >= atgeirSwingGap[2] - 0.05f,
                $"[D8.4] spear in two hands: through its swings the off hand is on the shaft as often as on the iron atgeir's (within 5 points)",
                $"on the shaft (within {F(OnShaft)} m) in {F(100f * spearSwingGap[2])}% of {spearSwingGap[1]} frames, at most {F(spearSwingGap[0])} m off; " +
                $"the atgeir {F(100f * atgeirSwingGap[2])}%, at most {F(atgeirSwingGap[0])} m");
            Quaternion? afterSwing = RightModelRotation();
            Check(Turned(rest, afterSwing) && got.Count > 0, "[D8.4] spear in two hands: still turned after its swings",
                $"{got.Count} attack(s); turned {Angle(rest, afterSwing)}");

            yield return PressKey(gripKey);
            yield return Sec(0.5f);
            Quaternion? back = RightModelRotation();
            Vector3? backPos = RightModelPosition();
            float moved = restPos.HasValue && backPos.HasValue ? Vector3.Distance(restPos.Value, backPos.Value) : -1f;
            Check(Grip(spear) == "native" && AsPlaced(rest, back) && moved >= 0f && moved < 0.001f,
                "[D8.4] spear back in one hand: the model is as the game placed it",
                $"grip {Grip(spear)}, pose {State(Statei)}, {Angle(rest, back)} and {F(moved)} m from the game's placement");

            var shield = Give("ShieldWood");
            yield return Equip(shield);
            yield return Sec(0.5f);
            Quaternion? withShield = RightModelRotation();
            if (Ready("[D8.4] spear beside a shield", InHands(spear, shield)))
                Check(AsPlaced(rest, withShield), "[D8.4] spear beside a shield: not turned",
                    $"pose {State(Statei)}, {Angle(rest, withShield)} from the game's placement");

            yield return Reset();
            spear = Give("SpearBronze");
            var sword = Give("SwordBronze");
            yield return Equip(spear, sword);
            yield return Sec(0.5f);
            Quaternion? inPair = RightModelRotation();
            if (Ready("[D8.4] spear in a pair", InHands(spear, sword)))
                Check(AsPlaced(rest, inPair), "[D8.4] spear in a pair: not turned",
                    $"pose {State(Statei)}, {Angle(rest, inPair)} from the game's placement");

            // the other way round: an atgeir in one hand borrows the bronze spear's stab
            yield return Reset();
            var atgeir = Give("AtgeirBronze");
            yield return Equip(atgeir);
            yield return Sec(0.8f);
            Quaternion? atgeirRest = RightModelRotation();
            if (Ready("[D8.4] atgeir in the right hand", P.m_rightItem == atgeir && atgeirRest.HasValue))
            {
                Check(Statei == (int)ItemDrop.ItemData.AnimationState.Atgeir && AsPlaced(atgeirRest, RightModelRotation()),
                    "[D8.4] atgeir in two hands (its own grip): not turned", $"pose {State(Statei)}");
                yield return Shot("ends_atgeir_vanilla_side", 90f);

                yield return PressKey(gripKey);
                yield return Sec(0.8f);
                Quaternion? oneHand = RightModelRotation();
                Check(Grip(atgeir) == "1" && Statei == (int)ItemDrop.ItemData.AnimationState.OneHanded && Turned(atgeirRest, oneHand),
                    "[D8.4] atgeir in one hand: the model is turned end for end",
                    $"grip {Grip(atgeir)}, pose {State(Statei)}, turned {Angle(atgeirRest, oneHand)} from where the game placed it");
                yield return Shot("ends_atgeir_1h_side", 90f);
                yield return Shot("ends_atgeir_1h_front", 0f);
                yield return Swings(false, 2, got, "ends_atgeir_1h");
                Check(Turned(atgeirRest, RightModelRotation()) && got.Count > 0, "[D8.4] atgeir in one hand: still turned after its swings",
                    $"{got.Count} attack(s); turned {Angle(atgeirRest, RightModelRotation())}");

                var buckler = Give("ShieldWood");
                yield return Equip(buckler);
                yield return Sec(0.5f);
                if (Ready("[D8.4] atgeir in one hand beside a shield", InHands(atgeir, buckler)))
                {
                    Check(Turned(atgeirRest, RightModelRotation()), "[D8.4] atgeir in one hand beside a shield: turned",
                        $"pose {State(Statei)}, turned {Angle(atgeirRest, RightModelRotation())}");
                    yield return Swings(false, 1, got, "ends_atgeir_1h_shield");
                }

                yield return Reset();
                atgeir = Give("AtgeirBronze");
                var mace = Give("MaceBronze");
                yield return Equip(atgeir, mace);
                yield return Sec(0.5f);
                if (Ready("[D8.4] atgeir in a pair", InHands(atgeir, mace)))
                    Check(AsPlaced(atgeirRest, RightModelRotation()), "[D8.4] atgeir in a pair: not turned",
                        $"pose {State(Statei)}, {Angle(atgeirRest, RightModelRotation())} from the game's placement");
            }

            // vanilla standing poses, to compare with the turned ones by eye
            RemoveTarget();
            yield return Reset();
            var plainSpear = Give("SpearBronze");
            yield return Equip(plainSpear);
            yield return Sec(0.8f);
            yield return Shot("ends_SpearBronze_vanilla_side", 90f);
            Note("[D8.4] which end leads", "judged by eye: img/ends_spear_2h_* against img/ends_AtgeirIron_vanilla_* and " +
                 "img/ends_atgeir_vanilla_side; img/ends_atgeir_1h_* against img/ends_SpearBronze_vanilla_*");
        }
    }
}
