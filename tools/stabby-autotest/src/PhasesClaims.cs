// Checks added for the design claims that had not been shown. Every check's name starts with the claim ID.
//   N  which items count, which hand they go into, and the game's own refusals.
//   J  the grip and swap keys: off-hand items, None, states in which they are dead; rule changes during an attack.
// Each case runs on its own: a throw ends that case only, and what it changed is put back before the next one.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace StabbyAutoTest
{
    public partial class AutoTest
    {
        // ------------------------------------------------------------------------------------------ one case

        static readonly Stack<Action> undo = new Stack<Action>();

        /// <summary>Registered BEFORE the change it takes back, so a throw half way still restores.</summary>
        static void Undo(Action a) => undo.Push(a);

        IEnumerator Case(string id, string title, Func<IEnumerator> body)
        {
            string name = $"[{id}] {title}";
            if (!inWorld || Player.m_localPlayer == null)
            {
                NotAssessed(name, "not in a world");
                yield break;
            }
            Log("-- case " + name);
            yield return StartCoroutine(Flat(Fresh(body), name));
            RunUndo(name);
            if (inWorld && Player.m_localPlayer != null) yield return StartCoroutine(Flat(Reset(), name + ": reset after the case"));
        }

        static IEnumerator Fresh(Func<IEnumerator> body)
        {
            yield return Reset();
            yield return body();
        }

        static void RunUndo(string name)
        {
            ReleaseInputs();
            noneFrame = -1;
            trailWatch = false;
            recordLoads = false;
            afterSkillClear = null;
            stopAttackAt = int.MaxValue;
            while (undo.Count > 0)
            {
                try { undo.Pop()(); }
                catch (Exception e) { Result("FAIL", name + ": restoring after the case", e.ToString()); }
            }
            try
            {
                RestoreSettings();
                RemoveTarget();
            }
            catch (Exception e) { Result("FAIL", name + ": restoring after the case", e.ToString()); }
        }

        /// <summary>A precondition: when it does not hold the check is NOT ASSESSED, never passed.</summary>
        static bool Ready(string name, bool ok)
        {
            if (!ok) NotAssessed(name, "could not be set up: " + HandsText(P));
            return ok;
        }

        static ItemDrop.ItemData G(string prefab) => Give(prefab, prefab.StartsWith("Bomb") || prefab == "Snowball" ? 5 : 1);

        static bool InDb(string prefab) => ObjectDB.instance.GetItemPrefab(prefab) != null;

        static void Exclude(string prefab) => Set("Excluded Items", Get<string>("Excluded Items") + "," + prefab);

        static List<string> GripMessages(int mark) =>
            MessagesSince(mark).Where(m => m.IndexOf("held in", StringComparison.OrdinalIgnoreCase) >= 0
                                           || m.IndexOf("handed grip", StringComparison.OrdinalIgnoreCase) >= 0).ToList();

        /// <summary>The grip key on something Stabby does not handle: no grip, no pose or hand change, no message.</summary>
        static IEnumerator GripKeyDoesNothing(string name, ItemDrop.ItemData held)
        {
            var right = P.m_rightItem;
            var left = P.m_leftItem;
            int statei = Statei;
            string grip = Grip(held);
            int mark = MessageMark();
            yield return PressKey(Get<KeyCode>("Grip Toggle"));
            var said = GripMessages(mark);
            if (keyReads == 0) NotAssessed(name, "the pressed key was never read");
            else Check(Grip(held) == grip && P.m_rightItem == right && P.m_leftItem == left && Statei == statei && said.Count == 0, name,
                $"grip {grip} -> {Grip(held)}, pose {State(statei)} -> {State(Statei)}, {HandsText(P)}, message '{string.Join(" / ", said)}'");
        }

        /// <summary>Whether the blocking state held in the very frame the key was read (set by <see cref="PressKeyDuring"/>).</summary>
        static bool stateAtRead;

        static IEnumerator PressKeyDuring(KeyCode key, Func<bool> state, Action afterRead = null)
        {
            keyReads = 0;
            pressKey = key;
            pressFrame = Time.frameCount + 1;
            while (Time.frameCount < pressFrame) yield return null;
            stateAtRead = state();   // resumed after that frame's Update: what the mod saw
            afterRead?.Invoke();
            while (Time.frameCount <= pressFrame) yield return null;
            pressKey = KeyCode.None;
            yield return Sec(0.35f);
        }

        static bool attackBegan;

        /// <summary>One attack started and still running when this returns (<see cref="attackBegan"/>).</summary>
        static IEnumerator StartSwing(bool secondary)
        {
            yield return Idle(0.5f);
            swings.Clear();
            stopAttackAt = 1;
            P.AddStamina(1000f);
            Face(Fwd);
            if (secondary) holdSecondary = true; else holdAttack = true;
            yield return WaitFor(() => P.InAttack(), 3f);
            holdAttack = holdSecondary = false;
            attackBegan = waitOk;
        }

        static IEnumerator StartDodge()
        {
            yield return Idle(0.5f);
            P.AddStamina(1000f);
            Face(Fwd);
            P.Dodge(Fwd);
            yield return WaitFor(() => P.InDodge(), 3f);
        }

        static void BackToSpot()
        {
            P.transform.position = Origin;
            P.m_body.position = Origin;
            P.m_body.linearVelocity = Vector3.zero;
            Face(Fwd);
        }

        // ------------------------------------------------------------------------------------------ N: items and hands

        IEnumerator PhaseClaimsEquip()
        {
            yield return Case("D1.1", "pickaxes taken off the excluded list", PickaxesListed);
            yield return Case("D1.1", "modded weapons sorted by the same rule", ModdedWeapons);
            yield return Case("D1.2", "fists and paired weapons", FistsAndPaired);
            yield return Case("D1.3", "the grip key on excluded items", ExcludedGripKey);
            yield return Case("D1.4", "a snowball and an excluded bomb", SnowballAndExcludedBomb);
            yield return Case("D2.3", "a two-handed weapon onto a shield or torch", TwoHandedOntoShield);
            yield return Case("D2.4", "a shield or torch with something already in the off hand", ShieldWithOffHandTaken);
            yield return Case("D2.5", "a shield or torch over an off-hand weapon or bomb", ShieldReplacesOffHand);
            yield return Case("D2.6", "a bomb with Dual Wield or the one-hand grip setting off", BombWithSettingsOff);
            yield return Case("D2.7", "a weapon over a bomb with Dual Wield off", WeaponOverBombDualOff);
            yield return Case("D2.10", "refused mid-attack", RefusedMidAttack);
            yield return Case("D2.10", "refused mid-dodge", RefusedMidDodge);
            yield return Case("D2.10", "refused while swimming", RefusedSwimming);
            yield return Case("D2.10", "refused without the DLC", RefusedWithoutDlc);
        }

        IEnumerator PickaxesListed()
        {
            foreach (bool pickFirst in new[] { false, true })
            {
                yield return Reset();
                Set("Excluded Items", "SpearChitin");
                var sword = G("SwordBronze");
                var pick = G("PickaxeIron");
                var right = pickFirst ? pick : sword;
                var left = pickFirst ? sword : pick;
                yield return Equip(right, left);
                CheckHands($"[D1.1] pickaxe off the excluded list pairs as a melee weapon ({Name(right)} right, {Name(left)} left)", right, left);
                yield return Sec(0.3f);
                CheckPose($"[D1.1] {Name(right)}+{Name(left)} pair", Shared("AxeBerzerkr").m_animationState);
                // not swung on purpose: a pickaxe digs the terrain of the test world
            }
        }

        static GameObject modHolder;

        /// <summary>
        /// A weapon "from another mod": a copy of a vanilla item prefab under a new name, with its data changed, registered
        /// in ObjectDB only. Made under an inactive holder, so no Awake runs on the prefab itself.
        /// </summary>
        static bool RegisterModded(string name, string from, Action<ItemDrop.ItemData.SharedData> change, out string why)
        {
            why = null;
            if (modHolder == null)
            {
                modHolder = new GameObject("StabbyAutoTestPrefabs");
                modHolder.SetActive(false);
            }
            GameObject source = ObjectDB.instance.GetItemPrefab(from);
            if (source == null) { why = "no prefab " + from; return false; }
            if (ObjectDB.instance.GetItemPrefab(name) != null) { why = name + " is already registered"; return false; }
            GameObject clone = UnityEngine.Object.Instantiate(source, modHolder.transform, false);
            clone.name = name;
            ItemDrop.ItemData.SharedData shared = clone.GetComponent<ItemDrop>().m_itemData.m_shared;
            ItemDrop.ItemData.SharedData original = source.GetComponent<ItemDrop>().m_itemData.m_shared;
            if (ReferenceEquals(shared, original) || ReferenceEquals(shared.m_attack, original.m_attack))
            {
                UnityEngine.Object.Destroy(clone);
                why = "the copied prefab shares its data with the vanilla one: changing it would change vanilla";
                return false;
            }
            change?.Invoke(shared);
            int hash = name.GetStableHashCode();
            Undo(() =>
            {
                // nothing may still point at the prefab when it goes
                if (Player.m_localPlayer != null)
                {
                    P.m_hiddenRightItem = null;
                    P.m_hiddenLeftItem = null;
                    P.UnequipAllItems();
                    P.GetInventory().RemoveAll();
                }
                ObjectDB.instance.m_items.Remove(clone);
                ObjectDB.instance.m_itemByHash.Remove(hash);
                ObjectDB.instance.m_itemByData.Remove(shared);
                UnityEngine.Object.Destroy(clone);
            });
            ObjectDB.instance.m_items.Add(clone);
            ObjectDB.instance.m_itemByHash[hash] = clone;
            ObjectDB.instance.m_itemByData[shared] = clone;
            return true;
        }

        IEnumerator ModdedWeapons()
        {
            string why;
            const string blade = "StabbyTestModBlade", great = "StabbyTestModGreataxe", wand = "StabbyTestModWand", tool = "StabbyTestModNoSkill";
            if (!RegisterModded(blade, "SwordBronze", null, out why)
                || !RegisterModded(great, "Battleaxe", null, out why)
                || !RegisterModded(wand, "SwordBronze", s => s.m_attack.m_attackType = Attack.AttackType.Projectile, out why)
                || !RegisterModded(tool, "SwordBronze", s => s.m_skillType = Skills.SkillType.Unarmed, out why))
            {
                NotAssessed("[D1.1] modded weapons are sorted by the same rule", why);
                yield break;
            }

            var axe = G("AxeBronze");
            var mod = G(blade);
            if (Name(mod) != blade)
            {
                NotAssessed("[D1.1] modded weapons are sorted by the same rule", $"the added item reads as {Name(mod)}, not {blade}");
                yield break;
            }
            yield return Equip(axe, mod);
            CheckHands("[D1.1] a modded one-handed sword pairs like a vanilla one (off hand)", axe, mod);
            if (InHands(axe, mod))
            {
                var got = new List<SwingRec>();
                yield return Swings(false, 2, got);
                string dual = Shared("AxeBerzerkr").m_attack.m_attackAnimation;
                Check(got.Count >= 2 && got[1].Weapon == mod && got[1].Anim == dual, "[D1.1] the modded weapon takes the off hand's combo step",
                    got.Count >= 2 ? got[1].ToString() : $"{got.Count} attacks");
            }

            yield return Reset();
            var two = G(great);
            yield return Equip(two);
            yield return PressKey(Get<KeyCode>("Grip Toggle"));
            Check(Grip(two) == "1" && P.m_rightItem == two && Statei == (int)Shared("AxeIron").m_animationState,
                "[D1.1] a modded battleaxe takes the one-hand grip like a vanilla one", $"grip {Grip(two)}, pose {State(Statei)}; {HandsText(P)}");

            foreach (var (name, what) in new[] { (wand, "a modded sword whose primary attack is a projectile"), (tool, "a modded sword with a non-weapon skill (Unarmed)") })
            {
                yield return Reset();
                var sword = G("SwordBronze");
                var other = G(name);
                yield return Equip(sword, other);
                CheckHands($"[D1.1] {what} never pairs: it replaces the sword", other, null, sword);
            }
        }

        IEnumerator FistsAndPaired()
        {
            foreach (string name in new[] { "FistFenrirClaw", "FistBjornClaw", "AxeBerzerkr", "KnifeSkollAndHati" })
            {
                if (!InDb(name)) { NotAssessed($"[D1.2] {name} is never a melee weapon", "no such item prefab"); continue; }
                yield return Reset();
                var sword = G("SwordBronze");
                var other = G(name);
                yield return Equip(sword, other);
                CheckHands($"[D1.2] {name} after a sword replaces it (never part of a pair)", other, null, sword);
                if (P.m_rightItem == other) yield return GripKeyDoesNothing($"[D1.2] {name}: the grip key does nothing", other);
                yield return Equip(sword);
                CheckHands($"[D1.2] a sword after {name} replaces it", sword, null, other);
            }
        }

        IEnumerator ExcludedGripKey()
        {
            KeyCode key = Get<KeyCode>("Grip Toggle");
            foreach (string name in new[] { "PickaxeIron", "SpearChitin" })
            {
                yield return Reset();
                var item = G(name);
                yield return Equip(item);
                if (Ready($"[D1.3] grip key on {name}", P.m_rightItem == item))
                    yield return GripKeyDoesNothing($"[D1.3] grip key on {name} (excluded by default) does nothing", item);
            }

            // weapons that DO have another grip, so the check can tell: first not excluded, then excluded
            foreach (string name in new[] { "THSwordKrom", "SwordBronze" })
            {
                yield return Reset();
                var item = G(name);
                yield return Equip(item);
                yield return PressKey(key);
                bool control = Grip(item) != "native";
                yield return PressKey(key);
                string label = $"[D1.3] grip key on {name} added to Excluded Items does nothing";
                if (!control || Grip(item) != "native") { NotAssessed(label, $"control: the key did not switch {name} there and back before it was excluded"); continue; }
                Exclude(name);
                yield return Sec(0.8f);
                yield return GripKeyDoesNothing(label, item);
            }
        }

        IEnumerator SnowballAndExcludedBomb()
        {
            var axe = G("AxeBronze");
            var snow = G("Snowball");
            yield return Equip(axe, snow);
            CheckHands("[D1.4] a snowball is a throwable: it goes into the off hand beside an axe", axe, snow);
            if (InHands(axe, snow))
            {
                yield return Throw("[D1.4] snowball from the off hand", axe, snow, true);
                yield return Sec(0.5f);
            }

            foreach (bool bombFirst in new[] { false, true })
            {
                yield return Reset();
                Exclude("BombOoze");
                var a = G("AxeBronze");
                var bomb = G("BombOoze");
                if (bombFirst) yield return Equip(bomb, a); else yield return Equip(a, bomb);
                if (bombFirst) CheckHands("[D1.4] an excluded bomb is no off-hand throwable: an axe equipped after it replaces it", a, null, bomb);
                else CheckHands("[D1.4] an excluded bomb is no off-hand throwable: equipped after an axe it replaces it", bomb, null, a);
            }
        }

        IEnumerator TwoHandedOntoShield()
        {
            foreach (string off in new[] { "ShieldWood", "Torch" })
            {
                foreach (bool oneHand in new[] { false, true })
                {
                    yield return Reset();
                    var sword = G("SwordBronze");
                    var held = G(off);
                    var great = G("THSwordKrom");
                    if (oneHand) great.m_customData["stabby.grip"] = "1";
                    yield return Equip(sword, held);
                    string label = oneHand
                        ? $"[D2.3] greatsword set to one hand onto sword + {off}: it replaces the sword and keeps the {off}"
                        : $"[D2.3] greatsword in its own grip onto sword + {off}: vanilla, both are put away";
                    if (!Ready(label, InHands(sword, held))) continue;
                    yield return Equip(great);
                    if (oneHand) CheckHands(label, great, held, sword);
                    else CheckHands(label, great, null, sword, held);
                }

                // only the off hand holds something (the sword beside it put away again)
                foreach (bool oneHand in new[] { false, true })
                {
                    yield return Reset();
                    var sword = G("SwordBronze");
                    var held = G(off);
                    var great = G("THSwordKrom");
                    if (oneHand) great.m_customData["stabby.grip"] = "1";
                    yield return Equip(sword, held);
                    yield return Unequip(sword);
                    string label = oneHand
                        ? $"[D2.3] greatsword set to one hand, only the {off} in the off hand: the {off} stays"
                        : $"[D2.3] greatsword in its own grip, only the {off} in the off hand: vanilla, the {off} is put away";
                    if (!Ready(label, InHands(null, held))) continue;
                    yield return Equip(great);
                    if (oneHand) CheckHands(label, great, held, sword);
                    else CheckHands(label, great, null, held, sword);
                }
            }
        }

        IEnumerator ShieldWithOffHandTaken()
        {
            foreach (string off in new[] { "ShieldWood", "Torch" })
            {
                foreach (var (main, first) in new[] { ("Battleaxe", "SwordBronze"), ("THSwordKrom", "BombOoze") })
                {
                    yield return Reset();
                    var two = G(main);
                    var there = G(first);
                    var held = G(off);
                    yield return Equip(two, there);
                    string label = $"[D2.4] {off} onto {main} (own grip) + {first}: it takes the off hand, the {main} stays";
                    if (!Ready(label, InHands(two, there) && Grip(two) == "native")) continue;
                    yield return Equip(held);
                    CheckHands(label, two, held, there);
                }
            }

            // the other side of the rule: nothing in the off hand, no one-hand grip
            yield return Reset();
            var great = G("THSwordKrom");
            var torch = G("Torch");
            yield return Equip(great, torch);
            CheckHands("[D2.4] torch onto a lone greatsword in its own grip: vanilla, the greatsword is put away", torch, null, great);
        }

        IEnumerator ShieldReplacesOffHand()
        {
            foreach (var (first, off) in new[] { ("AxeBronze", "ShieldWood"), ("BombOoze", "ShieldWood"), ("BombOoze", "Torch") })
            {
                yield return Reset();
                var sword = G("SwordBronze");
                var there = G(first);
                var held = G(off);
                yield return Equip(sword, there);
                string label = $"[D2.5] {off} onto sword + {first}: it replaces the off-hand {first}, the sword stays";
                if (!Ready(label, InHands(sword, there))) continue;
                yield return Equip(held);
                CheckHands(label, sword, held, there);
            }

            foreach (string off in new[] { "ShieldWood", "Torch" })
            {
                yield return Reset();
                Set("Two Handed In One Hand", false);
                var two = G("Battleaxe");
                var sword = G("SwordBronze");
                var held = G(off);
                yield return Equip(two, sword);
                string label = $"[D2.5] 'Two Handed In One Hand' off, {off} onto battleaxe + sword: vanilla, both are put away";
                if (!Ready(label, InHands(two, sword))) continue;
                yield return Equip(held);
                // vanilla holds a shield in the left hand and a torch (with no one-handed weapon) in the right
                if (off == "Torch") CheckHands(label, held, null, two, sword);
                else CheckHands(label, null, held, two, sword);
            }
        }

        IEnumerator BombWithSettingsOff()
        {
            foreach (var (setting, weapon) in new[] { ("Dual Wield", "SwordBronze"), ("Dual Wield", "THSwordKrom"), ("Two Handed In One Hand", "THSwordKrom") })
            {
                yield return Reset();
                Set(setting, false);
                var w = G(weapon);
                var bomb = G("BombOoze");
                yield return Equip(w);
                string label = $"[D2.6] '{setting}' off, bomb onto {weapon}: vanilla, the bomb takes the right hand";
                if (!Ready(label, P.m_rightItem == w)) continue;
                yield return Equip(bomb);
                CheckHands(label, bomb, null, w);
            }

            // control for the second setting: it only concerns two-handed weapons
            yield return Reset();
            Set("Two Handed In One Hand", false);
            var sword = G("SwordBronze");
            var b = G("BombOoze");
            yield return Equip(sword, b);
            CheckHands("[D2.6] 'Two Handed In One Hand' off does not stop a bomb beside a one-handed sword", sword, b);
        }

        IEnumerator WeaponOverBombDualOff()
        {
            foreach (string weapon in new[] { "AxeBronze", "THSwordKrom" })
            {
                yield return Reset();
                Set("Dual Wield", false);
                var bomb = G("BombOoze");
                var w = G(weapon);
                yield return Equip(bomb);
                string label = $"[D2.7] 'Dual Wield' off, {weapon} onto a bomb: the weapon takes the right hand, the bomb is put away";
                if (!Ready(label, P.m_rightItem == bomb)) continue;
                yield return Equip(w);
                CheckHands(label, w, null, bomb);
            }
        }

        // ------------------------------------------------------------------------------------------ N: the game's refusals

        /// <summary>The equip call as it stands now: accepted or not, and whether anything in the hands changed.</summary>
        static (bool refused, string detail) TryNow(ItemDrop.ItemData item)
        {
            var right = P.m_rightItem;
            var left = P.m_leftItem;
            bool accepted = P.EquipItem(item);
            bool refused = !accepted && P.m_rightItem == right && P.m_leftItem == left && !item.m_equipped;
            return (refused, $"EquipItem = {accepted}; {HandsText(P)}");
        }

        /// <summary>A refusal counts only when the same equip works once the reason is gone.</summary>
        static IEnumerator Judged(string label, (bool refused, string detail) tried, ItemDrop.ItemData item)
        {
            if (!tried.refused)
            {
                Check(false, label, tried.detail);
                yield break;
            }
            yield return Idle(0.5f);
            yield return Equip(item);
            if (P.m_rightItem != item && P.m_leftItem != item)
                NotAssessed(label, "control: the same equip did not work afterwards either: " + HandsText(P));
            else Check(true, label, $"{tried.detail}; afterwards {HandsText(P)}");
        }

        IEnumerator RefusedMidAttack()
        {
            var sword = G("SwordBronze");
            var axe = G("AxeBronze");
            var bomb = G("BombOoze");
            yield return Equip(sword);
            yield return StartSwing(true);
            string a = "[D2.10] mid-attack: a second weapon is not put into the off hand";
            string b = "[D2.10] mid-attack: a bomb is not put into the off hand";
            if (!attackBegan || !P.InAttack()) { NotAssessed(a, "no attack was running"); NotAssessed(b, "no attack was running"); yield break; }
            var first = TryNow(axe);
            var second = TryNow(bomb);
            yield return Judged(a, first, axe);
            yield return Judged(b, second, bomb);
        }

        IEnumerator RefusedMidDodge()
        {
            foreach (string other in new[] { "AxeBronze", "BombOoze" })
            {
                yield return Reset();
                var sword = G("SwordBronze");
                var item = G(other);
                yield return Equip(sword);
                yield return StartDodge();
                string label = $"[D2.10] mid-dodge: {other} is not put into the off hand";
                if (!P.InDodge()) { NotAssessed(label, "the character did not dodge"); continue; }
                var tried = TryNow(item);
                yield return Judged(label, tried, item);
                BackToSpot();
            }
        }

        /// <summary>
        /// The game's swimming state (IsSwimming and not on the ground) set for one call, in one frame: no water needed, and
        /// the hands are not yet stowed as the next physics step of real swimming would do.
        /// </summary>
        static bool TrySwimming(ItemDrop.ItemData item, out (bool refused, string detail) tried)
        {
            float swim = P.m_swimTimer, ground = P.m_lastGroundTouch;
            tried = (false, "");
            try
            {
                P.m_body.WakeUp();
                P.m_swimTimer = 0f;
                P.m_lastGroundTouch = 1f;
                if (!P.IsSwimming() || P.IsOnGround()) return false;
                tried = TryNow(item);
                tried.detail += " (swimming state set for this one call)";
                return true;
            }
            finally
            {
                P.m_swimTimer = swim;
                P.m_lastGroundTouch = ground;
            }
        }

        IEnumerator RefusedSwimming()
        {
            // the three placements the mod makes itself: a second weapon, a bomb, a weapon over a bomb
            foreach (var (held, other) in new[] { ("SwordBronze", "AxeBronze"), ("SwordBronze", "BombOoze"), ("BombOoze", "AxeBronze") })
            {
                yield return Reset();
                var first = G(held);
                var item = G(other);
                yield return Equip(first);
                string label = $"[D2.10] swimming: {other} is not equipped beside {held}";
                if (!Ready(label, P.m_rightItem == first)) continue;
                yield return Idle(0.5f);
                if (!TrySwimming(item, out var tried)) { NotAssessed(label, "the swimming state could not be set"); continue; }
                yield return Judged(label, tried, item);
            }
        }

        IEnumerator RefusedWithoutDlc()
        {
            foreach (var (held, other) in new[] { ("SwordBronze", "AxeBronze"), ("SwordBronze", "BombOoze"), ("BombOoze", "AxeBronze") })
            {
                yield return Reset();
                var first = G(held);
                var item = G(other);
                yield return Equip(first);
                string label = $"[D2.10] missing DLC: {other} is not equipped beside {held}, with the game's message";
                if (!Ready(label, P.m_rightItem == first)) continue;
                yield return Idle(0.5f);
                string was = item.m_shared.m_dlc;
                Undo(() => item.m_shared.m_dlc = was);
                item.m_shared.m_dlc = "stabbyautotest_nodlc";
                int mark = MessageMark();
                var tried = TryNow(item);
                item.m_shared.m_dlc = was;
                string wanted = Localization.instance.Localize("$msg_dlcrequired");
                bool said = MessagesSince(mark).Contains(wanted);
                yield return Judged(label, (tried.refused && said, $"{tried.detail}; message shown {said}"), item);
            }
        }

        // ------------------------------------------------------------------------------------------ J: grips and keys

        IEnumerator PhaseClaimsKeys()
        {
            yield return Case("D4.2", "going to two hands with a shield or torch", GripKeyPutsShieldAway);
            yield return Case("D4.4", "pickaxes off the excluded list have no other grip", PickaxeHasNoOtherGrip);
            yield return Case("D4.6", "the stored two-hand grip comes back", StoredGripComesBack);
            yield return Case("D6.3", "pairs with the grip toggles off", PairsWithGripTogglesOff);
            yield return Case("D7.1", "keys set to None", KeysSetToNone);
            yield return Case("D7.2", "swap key with a shield or torch", SwapWithShield);
            yield return Case("D7.3", "keys mid-attack", KeysMidAttack);
            yield return Case("D7.3", "keys mid-dodge", KeysMidDodge);
            yield return Case("D7.3", "keys while dead", KeysWhileDead);
            yield return Case("D7.3", "keys with a build tool out", KeysWithBuildTool);
            yield return Case("D7.3", "keys with the inventory open", KeysWithInventory);
            yield return Case("D7.3", "keys with the pause menu open", KeysWithMenu);
            yield return Case("D7.3", "keys with the console open", KeysWithConsole);
            yield return Case("D7.3", "keys while typing in chat", KeysWithChat);
            yield return Case("D11.7", "Dual Wield turned off during an attack", RuleDuringAttackDual);
            yield return Case("D11.7", "a grip toggle turned off during an attack", RuleDuringAttackGrip);
        }

        IEnumerator GripKeyPutsShieldAway()
        {
            KeyCode key = Get<KeyCode>("Grip Toggle");
            foreach (var (weapon, grip) in new[] { ("THSwordKrom", "1"), ("SwordBronze", (string)null) })
            {
                foreach (string off in new[] { "ShieldWood", "Torch" })
                {
                    yield return Reset();
                    var w = G(weapon);
                    var held = G(off);
                    if (grip != null) w.m_customData["stabby.grip"] = grip;
                    yield return Equip(w, held);
                    string label = $"[D4.2] grip key with {weapon} + {off}: two hands, and the {off} goes back to the inventory";
                    if (!Ready(label, InHands(w, held))) continue;
                    yield return PressKey(key);
                    string want = grip == null ? "2" : "native";
                    var pose = Shared(grip == null ? "THSwordKrom" : weapon).m_animationState;
                    Check(Grip(w) == want && P.m_rightItem == w && P.m_leftItem == null && PutAway(held) && Statei == (int)pose, label,
                        $"grip {Grip(w)} (want {want}), pose {State(Statei)}, {HandsText(P)}; {off} put away {PutAway(held)}");
                }
            }
        }

        IEnumerator PickaxeHasNoOtherGrip()
        {
            Set("Excluded Items", "SpearChitin");
            var pick = G("PickaxeIron");
            yield return Equip(pick);
            string label = "[D4.4] pickaxe off the excluded list: the grip key refuses with the one-hand message";
            if (!Ready(label, P.m_rightItem == pick)) yield break;
            int statei = Statei;
            int mark = MessageMark();
            yield return PressKey(Get<KeyCode>("Grip Toggle"));
            var said = GripMessages(mark);
            Check(Grip(pick) == "native" && Statei == statei && P.m_rightItem == pick && said.Contains("That can't be held in one hand"), label,
                $"grip {Grip(pick)}, pose {State(statei)} -> {State(Statei)}, message '{string.Join(" / ", said)}'");
        }

        IEnumerator StoredGripComesBack()
        {
            var got = new List<SwingRec>();
            Attack own = Shared("SwordBronze").m_attack;
            foreach (string off in new[] { "ShieldWood", "AxeBronze" })
            {
                yield return Reset();
                var sword = G("SwordBronze");
                var held = G(off);
                sword.m_customData["stabby.grip"] = "2";
                yield return Equip(sword);
                string label = $"[D4.6] sword stored two-handed, {off} in the off hand";
                if (!Ready(label, P.m_rightItem == sword && Statei == (int)Shared("THSwordKrom").m_animationState)) continue;
                yield return Equip(held);
                if (!Ready(label, InHands(sword, held))) continue;

                bool pair = off == "AxeBronze";
                string anim = pair ? Shared("AxeBerzerkr").m_attack.m_attackAnimation : own.m_attackAnimation;
                yield return Swings(false, 1, got);
                Check(got.Count > 0 && got[0].Weapon == sword && got[0].Anim == anim && Near(got[0].DamageMult, own.m_damageMultiplier) && Grip(sword) == "2",
                    label + ": it counts as one-handed (no two-hand move, no bonus), the stored grip is kept",
                    $"grip {Grip(sword)}; {(got.Count > 0 ? got[0].ToString() : "no attack")}");

                yield return Idle(0.5f);
                yield return Unequip(held);
                yield return Sec(0.5f);
                CheckPose($"[D4.6] {off} taken out of the off hand: the stored two-hand grip applies again", Shared("THSwordKrom").m_animationState);
                yield return Swings(false, 1, got);
                Check(got.Count > 0 && got[0].Anim == Shared("THSwordKrom").m_attack.m_attackAnimation
                      && Near(got[0].DamageMult, own.m_damageMultiplier * OneInTwo.Damage),
                    $"[D4.6] {off} taken out: the two-hand attack and bonus are back", got.Count > 0 ? got[0].ToString() : "no attack");
            }
        }

        IEnumerator PairsWithGripTogglesOff()
        {
            var got = new List<SwingRec>();
            foreach (var (r, l, fr, fl) in new[]
                     {
                         ("SwordBronze", "AxeBronze", Plain, OffHand),
                         ("Battleaxe", "SwordBronze", TwoInOne, OffHand),
                         ("THSwordKrom", "SledgeIron", Dual2H, Dual2H),
                     })
            {
                yield return Reset();
                Set("Two Handed In One Hand", false);
                Set("One Handed In Two Hands", false);
                var right = G(r);
                var left = G(l);
                yield return Equip(right, left);
                yield return Sec(0.5f);
                CheckHands($"[D6.3] both grip toggles off: {r} + {l} still pair", right, left);
                if (!InHands(right, left)) continue;
                CheckPose($"[D6.3] both grip toggles off, {r} + {l}", Shared("AxeBerzerkr").m_animationState);
                MakeTarget();
                Move mr = Expect(r, "AxeBerzerkr", false, fr);
                Move ml = Expect(l, "AxeBerzerkr", false, fl);
                yield return Swings(false, 2, got);
                Judge($"[D6.3] both grip toggles off, {r} + {l} combo", got, 2, level => (level & 1) == 1 ? (left, ml) : (right, mr));
                RemoveTarget();
            }

            // turning them off while a pair is out does not split it
            yield return Reset();
            var a = G("Battleaxe");
            var b = G("THSwordKrom");
            yield return Equip(a, b);
            if (!Ready("[D6.3] turning the grip toggles off leaves a held pair alone", InHands(a, b))) yield break;
            Set("Two Handed In One Hand", false);
            Set("One Handed In Two Hands", false);
            yield return Sec(1f);
            CheckHands("[D6.3] turning the grip toggles off leaves a held pair of two-handed weapons alone", a, b);
        }

        IEnumerator KeysSetToNone()
        {
            KeyCode grip = Get<KeyCode>("Grip Toggle"), swap = Get<KeyCode>("Swap Hands");
            var sword = G("SwordBronze");
            var axe = G("AxeBronze");
            yield return Equip(sword, axe);
            yield return PressKey(swap);
            bool works = InHands(axe, sword);
            yield return PressKey(swap);
            if (!Ready("[D7.1] a key set to None is off", works && InHands(sword, axe))) yield break;

            Set("Grip Toggle", KeyCode.None);
            Set("Swap Hands", KeyCode.None);
            yield return Sec(0.8f);
            foreach (var (what, key) in new[] { ("Swap Hands", swap), ("Grip Toggle", grip) })
            {
                yield return PressKey(key);
                noneFrame = Time.frameCount + 1;
                yield return Sec(0.35f);
                noneFrame = -1;
                Check(InHands(sword, axe) && Grip(sword) == "native", $"[D7.1] '{what}' set to None: neither the old key {key} nor 'None' does anything",
                    $"grip {Grip(sword)}; {HandsText(P)}");
            }
            RestoreSettings();
            yield return Sec(0.8f);
            yield return PressKey(swap);
            CheckHands("[D7.1] the swap key works again once it is set back", axe, sword);
        }

        IEnumerator SwapWithShield()
        {
            KeyCode swap = Get<KeyCode>("Swap Hands");
            foreach (var (weapon, off) in new[] { ("SwordBronze", "ShieldWood"), ("SwordBronze", "Torch"), ("THSwordKrom", "ShieldWood"), ("THSwordKrom", "Torch") })
            {
                yield return Reset();
                var w = G(weapon);
                var held = G(off);
                if (weapon == "THSwordKrom") w.m_customData["stabby.grip"] = "1";
                yield return Equip(w, held);
                string label = $"[D7.2] swap key with {weapon} + {off} does nothing";
                if (!Ready(label, InHands(w, held))) continue;
                yield return PressKey(swap);
                if (keyReads == 0) NotAssessed(label, "the pressed key was never read");
                else CheckHands(label, w, held);
            }
        }

        /// <summary>Both keys pressed on a sword + axe pair while <paramref name="state"/> holds: nothing may change.</summary>
        static IEnumerator BothKeysDead(string label, ItemDrop.ItemData right, ItemDrop.ItemData left, Func<bool> state, Func<IEnumerator> enter)
        {
            foreach (string key in new[] { "Grip Toggle", "Swap Hands" })
            {
                string name = $"{label}: '{key}' does nothing";
                if (enter != null) yield return enter();
                if (!state()) { NotAssessed(name, "the state could not be set up"); continue; }
                yield return PressKeyDuring(Get<KeyCode>(key), state);
                if (!stateAtRead) NotAssessed(name, "the state was over in the frame the key was read");
                else Check(InHands(right, left) && Grip(right) == "native", name, $"grip {Grip(right)}; {HandsText(P)}");
            }
        }

        /// <summary>The control: with the state gone the swap key does work, so the presses above could have.</summary>
        static IEnumerator SwapWorksAgain(string label, ItemDrop.ItemData right, ItemDrop.ItemData left)
        {
            yield return Idle(0.8f);
            if (!InHands(right, left)) yield break;   // already reported as a failure
            yield return PressKey(Get<KeyCode>("Swap Hands"));
            Check(InHands(left, right), $"{label}: control, the swap key works again afterwards", HandsText(P));
        }

        IEnumerator KeysMidAttack()
        {
            var sword = G("SwordBronze");
            var axe = G("AxeBronze");
            yield return Equip(sword, axe);
            if (!Ready("[D7.3] keys mid-attack", InHands(sword, axe))) yield break;
            IEnumerator Enter()
            {
                yield return StartSwing(true);
                yield return Sec(0.15f);
            }
            yield return BothKeysDead("[D7.3] mid-attack", sword, axe, () => P.InAttack(), Enter);
            yield return SwapWorksAgain("[D7.3] mid-attack", sword, axe);
        }

        IEnumerator KeysMidDodge()
        {
            var sword = G("SwordBronze");
            var axe = G("AxeBronze");
            yield return Equip(sword, axe);
            if (!Ready("[D7.3] keys mid-dodge", InHands(sword, axe))) yield break;
            IEnumerator Enter()
            {
                BackToSpot();
                yield return StartDodge();
            }
            yield return BothKeysDead("[D7.3] mid-dodge", sword, axe, () => P.InDodge(), Enter);
            yield return SwapWorksAgain("[D7.3] mid-dodge", sword, axe);
            BackToSpot();
        }

        IEnumerator KeysWhileDead()
        {
            var sword = G("SwordBronze");
            var axe = G("AxeBronze");
            yield return Equip(sword, axe);
            if (!Ready("[D7.3] keys while dead", InHands(sword, axe))) yield break;
            yield return Idle(0.5f);
            ZDO zdo = P.m_nview.GetZDO();
            Undo(() => zdo.Set(ZDOVars.s_dead, false));
            foreach (string key in new[] { "Grip Toggle", "Swap Hands" })
            {
                string name = $"[D7.3] while dead: '{key}' does nothing";
                // the game's own "dead" flag for the one frame of the key, weapons still in hand; a real death empties them
                zdo.Set(ZDOVars.s_dead, true);
                yield return PressKeyDuring(Get<KeyCode>(key), () => P.IsDead(), () => zdo.Set(ZDOVars.s_dead, false));
                if (!stateAtRead) NotAssessed(name, "the character did not read as dead in the frame of the key");
                else Check(InHands(sword, axe) && Grip(sword) == "native", name, $"grip {Grip(sword)}; {HandsText(P)} (the dead flag set for that frame only)");
            }
            yield return SwapWorksAgain("[D7.3] while dead", sword, axe);
        }

        IEnumerator KeysWithBuildTool()
        {
            KeyCode grip = Get<KeyCode>("Grip Toggle"), swap = Get<KeyCode>("Swap Hands");

            // a real hammer: nothing to grip or swap, and nothing may come of it
            var hammer = G("Hammer");
            yield return Equip(hammer);
            if (Ready("[D7.3] hammer out: both keys do nothing", P.InPlaceMode()))
            {
                int mark = MessageMark();
                yield return PressKey(grip);
                yield return PressKey(swap);
                Check(P.m_rightItem == hammer && P.m_leftItem == null && P.InPlaceMode() && GripMessages(mark).Count == 0,
                    "[D7.3] hammer out: both keys do nothing", $"{HandsText(P)}; message '{string.Join(" / ", GripMessages(mark))}'");
            }

            // a hammer cannot show whether the keys are switched off (it has no grip to change), so also a weapon that
            // builds: the hammer's piece table on this one sword
            yield return Reset();
            var sword = G("SwordBronze");
            var axe = G("AxeBronze");
            PieceTable was = sword.m_shared.m_buildPieces;
            Undo(() =>
            {
                sword.m_shared.m_buildPieces = was;
                P.SetupEquipment();
            });
            sword.m_shared.m_buildPieces = Shared("Hammer").m_buildPieces;
            yield return Equip(sword, axe);
            string label = "[D7.3] build mode with weapons in hand";
            if (!Ready(label, InHands(sword, axe) && P.InPlaceMode())) yield break;
            yield return BothKeysDead(label, sword, axe, () => P.InPlaceMode(), null);
            sword.m_shared.m_buildPieces = was;
            P.SetupEquipment();
            yield return Sec(0.5f);
            if (!Ready(label + ": control", !P.InPlaceMode())) yield break;
            yield return SwapWorksAgain(label, sword, axe);
        }

        /// <summary>A pair, then a window opened by <paramref name="open"/> that stops the game taking player input.</summary>
        IEnumerator KeysWithWindow(string label, Action open, Action close, Func<bool> shown)
        {
            var sword = G("SwordBronze");
            var axe = G("AxeBronze");
            yield return Equip(sword, axe);
            if (!Ready(label, InHands(sword, axe))) yield break;
            yield return Idle(0.5f);
            Undo(close);
            open();
            yield return WaitFor(() => shown() && !P.TakeInput(), 4f);
            if (!waitOk)
            {
                NotAssessed(label, $"the window did not open (shown {shown()}, game takes input {P.TakeInput()})");
                yield break;
            }
            yield return Sec(0.3f);
            yield return BothKeysDead(label, sword, axe, () => shown() && !P.TakeInput(), null);
            close();
            yield return WaitFor(() => !shown() && P.TakeInput(), 5f);
            if (!waitOk) { NotAssessed(label + ": control", "the game did not take input again after closing"); yield break; }
            yield return Sec(0.5f);
            yield return SwapWorksAgain(label, sword, axe);
        }

        IEnumerator KeysWithInventory() => KeysWithWindow("[D7.3] inventory open",
            () => InventoryGui.instance.Show(null), () => InventoryGui.instance.Hide(), () => InventoryGui.IsVisible());

        IEnumerator KeysWithMenu() => KeysWithWindow("[D7.3] pause menu open",
            () => Menu.instance.Show(), () => { Menu.instance.Hide(); Game.Unpause(); }, () => Menu.IsVisible());

        IEnumerator KeysWithConsole()
        {
            if (global::Console.instance == null) { NotAssessed("[D7.3] console open", "no console in this game"); return null; }
            return KeysWithWindow("[D7.3] console open",
                () => global::Console.instance.m_chatWindow.gameObject.SetActive(true),
                () => global::Console.instance.m_chatWindow.gameObject.SetActive(false),
                () => global::Console.IsVisible());
        }

        IEnumerator KeysWithChat()
        {
            if (Chat.instance == null) { NotAssessed("[D7.3] typing in chat", "no chat window"); return null; }
            return KeysWithWindow("[D7.3] typing in chat",
                () =>
                {
                    Chat.instance.m_hideTimer = 0f;
                    Chat.instance.m_chatWindow.gameObject.SetActive(true);
                    Chat.instance.m_input.gameObject.SetActive(true);
                    Chat.instance.m_input.ActivateInputField();
                },
                () =>
                {
                    Chat.instance.m_input.DeactivateInputField();
                    Chat.instance.m_input.gameObject.SetActive(false);
                    Chat.instance.m_hideTimer = 9999f;
                    Chat.instance.m_chatWindow.gameObject.SetActive(false);
                },
                () => Chat.instance.HasFocus());
        }

        /// <summary>The rule changes while an attack runs: the left item stays until the attack is over, then goes back.</summary>
        IEnumerator RuleDuringAttackDual()
        {
            var sword = G("SwordBronze");
            var axe = G("AxeBronze");
            yield return Equip(sword, axe);
            string during = "[D11.7] 'Dual Wield' turned off mid-attack: the off-hand weapon stays while the attack runs";
            string after = "[D11.7] 'Dual Wield' turned off mid-attack: after the attack it goes back to the inventory";
            if (!Ready(during, InHands(sword, axe))) yield break;
            yield return StartSwing(true);
            yield return Sec(0.15f);
            if (!attackBegan || !P.InAttack()) { NotAssessed(during, "no attack was running"); NotAssessed(after, "no attack was running"); yield break; }
            Set("Dual Wield", false);
            int samples = 0, kept = 0;
            float t0 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t0 < 8f)
            {
                yield return null;
                if (!P.InAttack()) break;
                samples++;
                if (InHands(sword, axe)) kept++;
            }
            if (samples < 3) NotAssessed(during, $"only {samples} frame(s) of the attack were left after the change");
            else Check(kept == samples, during, $"held in {kept} of {samples} frames of the attack after the change");
            yield return Idle(0.8f);
            InvariantCheck("after the rule change during an attack");
            CheckHands(after, sword, null, axe);
        }

        IEnumerator RuleDuringAttackGrip()
        {
            var sword = G("SwordBronze");
            sword.m_customData["stabby.grip"] = "2";
            yield return Equip(sword);
            string during = "[D11.7] 'One Handed In Two Hands' turned off mid-attack: the held weapon is not re-checked while the attack runs";
            string after = "[D11.7] 'One Handed In Two Hands' turned off mid-attack: after the attack the grip is ignored";
            if (!Ready(during, P.m_rightItem == sword && Statei == (int)Shared("THSwordKrom").m_animationState)) yield break;
            yield return StartSwing(true);
            yield return Sec(0.15f);
            if (!attackBegan || !P.InAttack()) { NotAssessed(during, "no attack was running"); NotAssessed(after, "no attack was running"); yield break; }
            Set("One Handed In Two Hands", false);
            int samples = 0, kept = 0;
            float t0 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t0 < 8f)
            {
                yield return null;
                if (!P.InAttack()) break;
                samples++;
                if (Statei == (int)Shared("THSwordKrom").m_animationState) kept++;
            }
            if (samples < 3) NotAssessed(during, $"only {samples} frame(s) of the attack were left after the change");
            else Check(kept == samples, during, $"two-hand pose in {kept} of {samples} frames of the attack after the change");
            yield return Idle(0.8f);
            CheckPose(after, Shared("SwordBronze").m_animationState);
            var got = new List<SwingRec>();
            yield return Swings(false, 1, got);
            Check(got.Count > 0 && got[0].Anim == Shared("SwordBronze").m_attack.m_attackAnimation && Near(got[0].DamageMult, Shared("SwordBronze").m_attack.m_damageMultiplier),
                after + " (own attack, no bonus)", got.Count > 0 ? got[0].ToString() : "no attack");
        }
    }
}
