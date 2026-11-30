// Checks added for claims that had not been shown, second part.
//   Q  a spear in a pair, consuming and projectile moves, movement penalties.
//   S  the radial menu with a build tool out, weapon skill on draw and reload, monsters.
//   I  what other players' games read from this one (D8.2, partial), and the swing trail of the off-hand weapon.
//   U  a character coming from DualWielder: both hands flagged equipped, no hand recorded, over a real relog.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Valheim.UI;

namespace StabbyAutoTest
{
    public partial class AutoTest
    {
        // ------------------------------------------------------------------------------------------ Q: combat

        IEnumerator PhaseClaimsCombat()
        {
            yield return Case("D3.4", "a spear inside a pair", SpearInPair);
            yield return Case("D3.5", "consuming and projectile moves in a pair", MovesThatStayInMainHand);
            yield return Case("D3.9", "movement penalties of two weapons", MovementPenalties);
        }

        IEnumerator SpearInPair()
        {
            var got = new List<SwingRec>();
            foreach (var (rightName, leftName) in new[] { ("SpearBronze", "SwordBronze"), ("SwordBronze", "SpearBronze"), ("SpearBronze", "SpearFlint") })
            {
                yield return Reset();
                var r = G(rightName);
                var l = G(leftName);
                yield return Equip(r, l);
                string label = $"[D3.4] {rightName}+{leftName}";
                if (!Ready(label, InHands(r, l))) continue;
                MakeTarget();

                Move right = Expect(rightName, "AxeBerzerkr", false, Plain);
                Move left = Expect(leftName, "AxeBerzerkr", false, OffHand);
                int levels = ComboLength(right);
                yield return Swings(false, levels, got);
                Judge(label + " primary", got, levels, level => (level & 1) == 1 ? (l, left) : (r, right));

                yield return Idle(0.5f);
                projectiles.Clear();
                Move second = Expect(rightName, "AxeBerzerkr", true, Plain);
                yield return Swings(true, 1, got);
                yield return Sec(0.8f);
                Judge(label + " secondary", got, 1, level => (r, second));
                Check(got.Count == 1 && got[0].Anim == Shared("AxeBerzerkr").m_secondaryAttack.m_attackAnimation && got[0].Weapon == r
                      && got[0].Type != Attack.AttackType.Projectile && !got[0].Consume && projectiles.Count == 0 && InHands(r, l) && Has(r) && Has(l),
                    label + ": the secondary is the donor's, with the main-hand weapon; no spear is thrown",
                    $"{(got.Count > 0 ? got[0].ToString() : "no attack")}; {projectiles.Count} projectile(s); {HandsText(P)}");
                RemoveTarget();
            }
        }

        /// <summary>
        /// Starts the pair's second combo step directly: the previous step is faked, the game's own StartAttack runs, the
        /// attack is read and thrown away before it can hit. All in one frame, so the donor's data is never left changed.
        /// </summary>
        static bool SecondStep(Action<Attack> changeDonor, out ItemDrop.ItemData weapon, out int level, out bool consume, out Attack.AttackType type)
        {
            weapon = null;
            level = -1;
            consume = false;
            type = Attack.AttackType.None;
            Attack donor = Shared("AxeBerzerkr").m_attack;
            bool wasConsume = donor.m_consumeItem;
            Attack.AttackType wasType = donor.m_attackType;
            try
            {
                changeDonor?.Invoke(donor);
                Attack previous = donor.Clone();
                previous.m_nextAttackChainLevel = 1;
                P.m_currentAttack = null;
                P.m_previousAttack = previous;
                P.m_timeSinceLastAttack = 0.1f;
                P.AddStamina(1000f);
                bool started = P.StartAttack(null, false);
                Attack now = P.m_currentAttack;
                // take the animation trigger back before the animator sees it, so it cannot fire in a later combo
                if (started && now != null) P.m_animator.ResetTrigger(now.m_attackAnimation + now.m_currentAttackCainLevel);
                if (!started || now == null) return false;
                weapon = now.m_weapon;
                level = now.m_currentAttackCainLevel;
                consume = now.m_consumeItem;
                type = now.m_attackType;
                return true;
            }
            finally
            {
                donor.m_consumeItem = wasConsume;
                donor.m_attackType = wasType;
                // no attack left to act on the animation's events
                P.m_currentAttack = null;
                P.m_previousAttack = null;
            }
        }

        IEnumerator MovesThatStayInMainHand()
        {
            var sword = G("SwordBronze");
            var axe = G("AxeBronze");
            yield return Equip(sword, axe);
            const string consumeLabel = "[D3.5] a consuming move at the off hand's combo step stays with the main weapon";
            const string projectileLabel = "[D3.5] a projectile move at the off hand's combo step stays with the main weapon";
            if (!Ready(consumeLabel, InHands(sword, axe))) yield break;

            yield return Idle(0.8f);
            bool ok = SecondStep(null, out var w, out int level, out _, out _);
            if (!ok || level != 1 || w != axe)
            {
                string why = $"control: the unchanged second step did not go to the off-hand weapon (started {ok}, level {level}, weapon {Name(w)})";
                NotAssessed(consumeLabel, why);
                NotAssessed(projectileLabel, why);
                yield break;
            }

            foreach (var (label, change) in new (string, Action<Attack>)[]
                     {
                         (consumeLabel, a => a.m_consumeItem = true),
                         (projectileLabel, a => a.m_attackType = Attack.AttackType.Projectile),
                     })
            {
                yield return Idle(1.5f);
                ok = SecondStep(change, out w, out level, out bool consume, out var type);
                bool applied = label == consumeLabel ? consume : type == Attack.AttackType.Projectile;
                if (!ok || level != 1 || !applied) NotAssessed(label, $"the changed move did not start at the second step (started {ok}, level {level}, applied {applied})");
                else Check(w == sword, label, $"level {level}: made with {Name(w)} (the unchanged move at this step uses {Name(axe)}); the donor's data changed for this one call");
            }
            yield return Idle(1.5f);
            CheckHands("[D3.5] hands unchanged afterwards", sword, axe);
        }

        IEnumerator MovementPenalties()
        {
            foreach (var (a, b) in new[] { ("Battleaxe", "THSwordKrom"), ("THSwordKrom", "SledgeIron"), ("Battleaxe", "SwordBronze") })
            {
                string label = $"[D3.9] {a} + {b}: the movement penalty is both weapons' added up";
                float wantA = Shared(a).m_movementModifier, wantB = Shared(b).m_movementModifier;
                if (wantA == 0f || wantB == 0f) { NotAssessed(label, $"one of them has no movement penalty ({F(wantA)}, {F(wantB)})"); continue; }

                yield return Reset();
                yield return Sec(0.3f);
                float none = P.GetEquipmentMovementModifier();
                yield return Equip(G(a));
                yield return Sec(0.3f);
                float onlyA = P.GetEquipmentMovementModifier() - none;

                yield return Reset();
                yield return Equip(G(b));
                yield return Sec(0.3f);
                float onlyB = P.GetEquipmentMovementModifier() - none;

                yield return Reset();
                var r = G(a);
                var l = G(b);
                yield return Equip(r, l);
                yield return Sec(0.5f);
                if (!Ready(label, InHands(r, l))) continue;
                float both = P.GetEquipmentMovementModifier() - none;
                float jog = P.GetJogSpeedFactor();
                Check(Mathf.Abs(onlyA - wantA) < 0.001f && Mathf.Abs(onlyB - wantB) < 0.001f && Mathf.Abs(both - (wantA + wantB)) < 0.001f
                      && Mathf.Abs(jog - (1f + none + both)) < 0.001f, label,
                    $"{a} alone {F(onlyA)}, {b} alone {F(onlyB)}, the pair {F(both)} (want {F(wantA + wantB)}); jog speed factor {F(jog)}");
            }
        }

        // ------------------------------------------------------------------------------------------ S: world

        IEnumerator PhaseClaimsWorld()
        {
            yield return Case("D9.2", "the radial menu with a build tool out", RadialWithBuildTool);
            yield return Case("D10.3", "weapon skill shortens bow draw and crossbow reload", SkillShortens);
            yield return Case("D1.5", "a monster is left as vanilla has it", MonsterUnchanged);
        }

        static void CloseRadial()
        {
            if (Hud.instance == null || Hud.instance.m_radialMenu == null) return;
            RadialBase radial = Hud.instance.m_radialMenu;
            radial.m_lastUsed = null;   // an element for an item the test is about to remove
            if (Hud.InRadial()) radial.Close(true);
        }

        /// <summary>The game's own open call (Player.HandleRadialInput makes exactly this one).</summary>
        static RadialBase OpenRadial()
        {
            RadialBase radial = Hud.instance.m_radialMenu;
            radial.CanOpen = true;
            radial.Open(Hud.instance.m_config);
            return radial;
        }

        /// <summary>The open radial's element for an item, chosen as a click on it would choose it. False: not listed.</summary>
        static bool ChooseInRadial(RadialBase radial, ItemDrop.ItemData item)
        {
            ItemElement element = radial.m_elements?.GetArray.OfType<ItemElement>().FirstOrDefault(e => e.m_data == item);
            if (element == null) return false;
            radial.m_selected = element;
            radial.OnInteract();
            return true;
        }

        IEnumerator RadialWithBuildTool()
        {
            const string stays = "[D9.2] hammer out, radial menu at an empty item stand: choosing the weapon equips it, the stand stays empty";
            const string noHover = "[D9.2] hammer out: the radial menu opened while looking at an item stand is not the stand's own menu";
            const string use = "[D9.2] hammer out, radial menu open: Use does not interact with the door";
            if (Hud.instance == null || Hud.instance.m_radialMenu == null) { NotAssessed(stays, "no radial menu in the HUD"); yield break; }
            Undo(CloseRadial);
            GameObject piece = null;
            string standName = null;

            // control: with empty hands the radial menu at the stand does hand the sword to it
            foreach (string candidate in new[] { "itemstand", "itemstandh" })
            {
                yield return Reset();
                var sample = G("SwordBronze");
                yield return PlaceAndAim(candidate, g => piece = g);
                ItemStand control = piece.GetComponentInChildren<ItemStand>();
                RadialBase menu = OpenRadial();
                bool forStand = Hud.InRadial() && menu.HoverObject != null && menu.HoverObject.GetComponentInParent<ItemStand>() != null;
                bool chosen = forStand && ChooseInRadial(menu, sample);
                yield return WaitFor(() => control.HaveAttachment(), 4f);
                Note($"radial control ({candidate})", $"the stand's own menu {forStand}, sword listed {chosen}, attached {waitOk}");
                CloseRadial();
                if (chosen && waitOk) { standName = candidate; break; }
            }
            if (standName == null)
            {
                NotAssessed(stays, "control failed: with empty hands the radial menu did not put the sword on an item stand");
                NotAssessed(noHover, "control failed");
            }
            else
            {
                yield return Reset();
                var sword = G("SwordBronze");
                var hammer = G("Hammer");
                yield return Equip(hammer);
                yield return PlaceAndAim(standName, g => piece = g);
                ItemStand stand = piece.GetComponentInChildren<ItemStand>();
                string looking = LookingAt();
                RadialBase menu = OpenRadial();
                if (!Hud.InRadial()) NotAssessed(stays, $"the radial menu does not open with this build tool (repair mode {P.InRepairMode()})");
                else
                {
                    Check(menu.HoverObject == null, noHover, $"looking at {looking}; menu's hover object {(menu.HoverObject != null ? menu.HoverObject.name : "none")}");
                    // the same path the menu's hotbar group takes
                    menu.Open(UnityEngine.Object.Instantiate(RadialData.SO.HotbarGroupConfig), RadialData.SO.MainGroupConfig);
                    if (!ChooseInRadial(menu, sword)) NotAssessed(stays, "the sword was not listed in the radial hotbar group");
                    else
                    {
                        yield return Idle(1.5f);
                        yield return WaitFor(() => stand.HaveAttachment(), 2f);
                        InvariantCheck("after the radial menu at the item stand");
                        Check(!stand.HaveAttachment() && Has(sword) && P.m_rightItem == sword && sword.m_equipped, stays,
                            $"looking at {looking}; stand holds something {stand.HaveAttachment()}; sword in inventory {Has(sword)}; {HandsText(P)}");
                    }
                }
                CloseRadial();
            }

            yield return Reset();
            yield return Equip(G("Hammer"));
            yield return PlaceAndAim("wood_door", g => piece = g);
            OpenRadial();
            yield return Sec(0.5f);
            if (!Hud.InRadial()) { NotAssessed(use, $"the radial menu did not stay open (repair mode {P.InRepairMode()})"); yield break; }
            bool openAtRead = false;
            keyReads = 0;
            pressButton = "Use";
            pressFrame = Time.frameCount + 1;
            while (Time.frameCount < pressFrame) yield return null;
            openAtRead = Hud.InRadial();
            while (Time.frameCount <= pressFrame) yield return null;
            pressButton = null;
            yield return Sec(0.8f);
            int state = DoorState(piece);
            CloseRadial();
            yield return Sec(0.8f);
            if (!openAtRead) { NotAssessed(use, "the menu had closed by the frame of the key"); yield break; }
            if (state != 0) { Check(false, use, $"the door opened with the menu open: state {state}"); yield break; }
            // control: the same press with the menu closed opens it, so the aim was right
            yield return PressButton("Use");
            yield return Sec(0.8f);
            if (DoorState(piece) == 0) NotAssessed(use, "control: with the menu closed the same press did not open the door either");
            else Check(true, use, $"door state with the menu open 0; after closing it, the same press: {DoorState(piece)}");
        }

        static void SetSkill(Skills.SkillType type, float level) => P.m_skills.GetSkill(type).m_level = level;

        IEnumerator SkillShortens()
        {
            Undo(() => { if (Player.m_localPlayer != null) P.m_skills.Clear(); });
            foreach (var (what, skill, key, measure, atFullSkill) in new (string, Skills.SkillType, string, Func<Timing, IEnumerator>, float)[]
                     {
                         // the game's own formulas at skill 100: a bow draws in 20 % of its time, a crossbow reloads in 50 %
                         ("bow draw", Skills.SkillType.Bows, "Bow Draw Time", TimeDraw, 0.2f),
                         ("crossbow reload", Skills.SkillType.Crossbows, "Crossbow Reload Time", TimeReload, 0.5f),
                     })
            {
                Timing zero = new Timing(), full = new Timing(), plain = new Timing();
                float factor = -1f;
                afterSkillClear = null;
                Set(key, 0.5f);
                yield return measure(zero);
                afterSkillClear = () =>
                {
                    SetSkill(skill, 100f);
                    factor = P.GetSkillFactor(skill);
                };
                yield return measure(full);
                Set(key, 1f);
                yield return measure(plain);
                afterSkillClear = null;
                RestoreSettings();
                string label = $"[D10.3] weapon skill still shortens {what} with the multiplier on";
                Note($"{what} by skill", $"skill 0 at 0.5: {zero}; skill 100 at 0.5: {full}; skill 100 at 1.0: {plain}");
                if (Mathf.Abs(factor - 1f) > 0.001f || zero.Seconds <= 0f || full.Seconds <= 0f || plain.Seconds <= 0f)
                {
                    NotAssessed(label, $"skill factor {F(factor)}; skill 0 {zero}, skill 100 {full}, skill 100 at 1.0 {plain}");
                    continue;
                }
                Check(Mathf.Abs(full.Seconds - zero.Seconds * atFullSkill) <= 0.1f && Mathf.Abs(full.Seconds - plain.Seconds * 0.5f) <= 0.1f
                      && full.Seconds < zero.Seconds - 0.1f, label,
                    $"skill 100 at 0.5: {F(full.Seconds)} s; want {F(atFullSkill)} of skill 0's {F(zero.Seconds)} s and half of skill 100's {F(plain.Seconds)} s at 1.0");
            }
        }

        static ItemDrop.ItemData MonsterGive(Humanoid mob, string prefab, int stack = 1)
        {
            Inventory inv = mob.GetInventory();
            var before = new HashSet<ItemDrop.ItemData>(inv.GetAllItems());
            inv.AddItem(prefab, stack, 1, 0, 0L, "", false);
            ItemDrop.ItemData item = inv.GetAllItems().FirstOrDefault(i => !before.Contains(i));
            if (item == null) throw new Exception("could not give the monster " + prefab);
            item.m_equipped = false;
            return item;
        }

        static string MobHands(Humanoid mob) => $"monster R={Name(mob.m_rightItem)} L={Name(mob.m_leftItem)}";

        static IEnumerator Disarm(Humanoid mob)
        {
            yield return WaitFor(() => !mob.InAttack(), 5f);
            mob.UnequipAllItems();
            mob.GetInventory().RemoveAll();
            yield return Sec(0.3f);
        }

        IEnumerator MonsterUnchanged()
        {
            const string label = "[D1.5] a monster";
            GameObject prefab = ZNetScene.instance.GetPrefab("Skeleton");
            if (prefab == null) { NotAssessed(label, "no Skeleton prefab"); yield break; }
            GameObject go = null;
            Undo(() => { if (go != null) ZNetScene.instance.Destroy(go); });
            go = UnityEngine.Object.Instantiate(prefab, OnGround(Origin + Fwd * 3f), Quaternion.LookRotation(-Fwd));
            var ai = go.GetComponent<BaseAI>();
            if (ai != null) ai.enabled = false;
            var mob = go.GetComponent<Humanoid>();
            if (mob == null) { NotAssessed(label, "the Skeleton is not a Humanoid"); yield break; }
            mob.SetMaxHealth(1e8f);
            mob.SetHealth(1e8f);
            yield return Sec(1.5f);   // its own default items arrive in Start

            yield return Disarm(mob);
            var sword = MonsterGive(mob, "SwordBronze");
            var axe = MonsterGive(mob, "AxeBronze");
            bool first = mob.EquipItem(sword), second = mob.EquipItem(axe);
            yield return Sec(0.3f);
            if (!first || !second) NotAssessed(label + ": a second weapon replaces the first", $"EquipItem {first}, {second}");
            else Check(mob.m_rightItem == axe && mob.m_leftItem == null, label + ": a second weapon replaces the first, no pair", MobHands(mob));

            yield return Disarm(mob);
            var bomb = MonsterGive(mob, "BombOoze", 5);
            var after = MonsterGive(mob, "SwordBronze");
            first = mob.EquipItem(bomb);
            second = mob.EquipItem(after);
            yield return Sec(0.3f);
            if (!first || !second) NotAssessed(label + ": a weapon over a bomb replaces it", $"EquipItem {first}, {second}");
            else Check(mob.m_rightItem == after && mob.m_leftItem == null, label + ": a weapon over a bomb replaces it, the bomb does not move over", MobHands(mob));

            yield return Disarm(mob);
            var great = MonsterGive(mob, "THSwordKrom");
            great.m_customData["stabby.grip"] = "1";
            var shield = MonsterGive(mob, "ShieldWood");
            first = mob.EquipItem(great);
            second = mob.EquipItem(shield);
            yield return Sec(0.3f);
            if (!first || !second) NotAssessed(label + ": a shield puts a two-handed weapon away", $"EquipItem {first}, {second}");
            else Check(mob.m_rightItem == null && mob.m_leftItem == shield, label + ": a shield puts a two-handed weapon away, a stored one-hand grip counts for nothing",
                MobHands(mob));

            yield return Disarm(mob);
            great = MonsterGive(mob, "THSwordKrom");
            great.m_customData["stabby.grip"] = "1";
            mob.EquipItem(great);
            yield return Sec(0.5f);
            bool started = mob.m_rightItem == great && mob.StartAttack(null, false);
            Attack attack = mob.m_currentAttack;
            Attack own = Shared("THSwordKrom").m_attack;
            if (!started || attack == null) NotAssessed(label + ": its attack is the weapon's own", $"the monster did not start an attack; {MobHands(mob)}");
            else
                Check(attack.m_attackAnimation == own.m_attackAnimation && Near(attack.m_damageMultiplier, own.m_damageMultiplier) && Near(attack.m_attackStamina, own.m_attackStamina),
                    label + ": its attack with a weapon stored one-handed is the weapon's own move and numbers",
                    $"{attack.m_attackAnimation} dmg x{F(attack.m_damageMultiplier)} stamina {F(attack.m_attackStamina)}");
            mob.m_currentAttack = null;

            int mine = P.GetComponentsInChildren<Transform>(true).Count(t => t.name.EndsWith("_stabbyLeft", StringComparison.Ordinal));
            int its = mob.GetComponentsInChildren<Transform>(true).Count(t => t.name.EndsWith("_stabbyLeft", StringComparison.Ordinal));
            if (mine == 0) NotAssessed(label + ": gets no off-side back joints", "control: the player has none either");
            else Check(its == 0, label + ": gets no off-side back joints", $"monster {its}, player {mine}");
        }

        // ------------------------------------------------------------------------------------------ I: what others read; trails

        IEnumerator PhaseClaimsSeen()
        {
            yield return Case("D8.2", "synced values with a pair held and stowed", SyncedValues);
            yield return Case("TRAIL", "the off-hand weapon's swing trail", TrailWithPair);
            yield return Case("TRAIL", "a shield or bomb in the off hand", TrailWithShieldOrBomb);
        }

        IEnumerator SyncedValues()
        {
            foreach (var (r, l, donor) in new[] { ("SwordBronze", "AxeBronze", "AxeBerzerkr"), ("KnifeCopper", "KnifeFlint", "KnifeSkollAndHati") })
            {
                yield return Reset();
                var right = G(r);
                var left = G(l);
                yield return Equip(right, left);
                if (!Ready($"[D8.2] {r}+{l}", InHands(right, left))) continue;
                yield return CheckSynced($"[D8.2] {r}+{l} held", right, left, donor);

                yield return PressButton("Hide");
                yield return Sec(1.2f);
                string label = $"[D8.2] {r}+{l} stowed: the synced data holds both back items";
                if (!Ready(label, P.m_hiddenRightItem == right && P.m_hiddenLeftItem == left)) continue;
                ZDO zdo = P.m_nview.GetZDO();
                int backLeft = zdo.GetInt(ZDOVars.s_leftBackItem), backRight = zdo.GetInt(ZDOVars.s_rightBackItem), handLeft = zdo.GetInt(ZDOVars.s_leftItem);
                Check(backLeft == Hash(left) && backRight == Hash(right) && handLeft == 0, label,
                    $"left back {backLeft} (want {Hash(left)} = {Name(left)}), right back {backRight} (want {Hash(right)}), left hand {handLeft} (want 0)");
                yield return PressButton("Hide");
                yield return Sec(1f);
            }
        }

        static int Hash(ItemDrop.ItemData item) => item.m_dropPrefab.name.GetStableHashCode();

        /// <summary>
        /// What another player's game builds this character from: ZSyncAnimation's lists say which animator values it reads,
        /// the ZDO holds them (key 438569 + parameter hash) and the item in the left hand.
        /// </summary>
        static IEnumerator CheckSynced(string label, ItemDrop.ItemData right, ItemDrop.ItemData left, string donor)
        {
            yield return Sec(0.6f);
            ZSyncAnimation sync = P.GetComponent<ZSyncAnimation>();
            if (sync == null) { NotAssessed(label, "the player has no ZSyncAnimation"); yield break; }
            bool ints = sync.m_syncInts.Contains("statei"), floats = sync.m_syncFloats.Contains("statef");
            Check(ints || floats, label + ": the pose is among the animation values other clients read",
                $"statei in m_syncInts {ints} (in m_syncFloats {sync.m_syncFloats.Contains("statei")}), " +
                $"statef in m_syncFloats {floats} (in m_syncInts {sync.m_syncInts.Contains("statef")})");

            ZDO zdo = P.m_nview.GetZDO();
            int want = (int)Shared(donor).m_animationState;
            if (ints)
            {
                int value = zdo.GetInt(438569 + ZSyncAnimation.GetHash("statei"), int.MinValue);
                Check(value == want, label + ": synced 'statei' is the donor's pose", $"{value}, want {want} ({State(want)}, {donor})");
            }
            if (floats)
            {
                float value = zdo.GetFloat(438569 + ZSyncAnimation.GetHash("statef"), float.MinValue);
                Check(Mathf.Abs(value - want) < 0.001f, label + ": synced 'statef' is the donor's pose", $"{F(value)}, want {want} ({State(want)}, {donor})");
            }
            int leftHash = zdo.GetInt(ZDOVars.s_leftItem), rightHash = zdo.GetInt(ZDOVars.s_rightItem);
            Check(leftHash == Hash(left) && rightHash == Hash(right), label + ": the synced data holds the left item",
                $"left {leftHash} (want {Hash(left)} = {Name(left)}), right {rightHash} (want {Hash(right)} = {Name(right)})");
        }

        // read by the SetWeaponTrails postfix, which runs after every other one
        static bool trailWatch;
        static int trailOnCalls, rightLit, leftLit;

        static MeleeWeaponTrail[] Trails(GameObject model) =>
            model == null ? new MeleeWeaponTrail[0] : model.GetComponentsInChildren<MeleeWeaponTrail>();

        static void TrailsPost(VisEquipment __instance, bool enabled)
        {
            if (!trailWatch || Player.m_localPlayer == null || __instance != Player.m_localPlayer.m_visEquipment || !enabled) return;
            trailOnCalls++;
            if (Trails(__instance.m_rightItemInstance).Any(t => t._emit)) rightLit++;
            MeleeWeaponTrail[] left = Trails(__instance.m_leftItemInstance);
            if (left.Length > 0 && left.All(t => t._emit)) leftLit++;
        }

        static void WatchTrails()
        {
            trailOnCalls = rightLit = leftLit = 0;
            trailWatch = true;
        }

        IEnumerator TrailWithPair()
        {
            const string on = "[TRAIL] pair: the off-hand weapon's trail emits during a swing";
            const string off = "[TRAIL] pair: the off-hand weapon's trail is off again after the attack";
            var got = new List<SwingRec>();
            var looked = new List<string>();
            foreach (var (r, l) in new[] { ("SwordBronze", "AxeBronze"), ("SwordIron", "SwordBronze"), ("AxeIron", "SwordIron"), ("SwordSilver", "SwordBlackmetal") })
            {
                yield return Reset();
                var right = G(r);
                var left = G(l);
                yield return Equip(right, left);
                if (!InHands(right, left)) { looked.Add($"{r}+{l}: no pair"); continue; }
                yield return Sec(0.8f);
                GameObject model = P.m_visEquipment.m_leftItemInstance;
                MeleeWeaponTrail[] trails = Trails(model);
                if (trails.Length == 0) { looked.Add($"{l}: left model {(model == null ? "missing" : "has no MeleeWeaponTrail")}"); continue; }

                bool litBefore = trails.Any(t => t._emit);
                foreach (MeleeWeaponTrail t in trails) t.Emit = false;
                WatchTrails();
                yield return Swings(false, 2, got);
                yield return Sec(0.8f);
                trailWatch = false;
                string detail = $"{r}+{l}: {trails.Length} left trail(s), {trailOnCalls} 'on' call(s), left lit in {leftLit}, right lit in {rightLit}; emitting before the swing {litBefore}";
                if (got.Count == 0 || trailOnCalls == 0)
                {
                    NotAssessed(on, $"no attack or no trail event ({got.Count} attacks); {detail}");
                    NotAssessed(off, "no trail event");
                    yield break;
                }
                Check(leftLit > 0, on, detail);
                if (leftLit == 0) NotAssessed(off, "it never emitted");
                else if (P.m_visEquipment.m_leftItemInstance != model) NotAssessed(off, "the left model was replaced during the swing");
                else Check(trails.All(t => !t._emit), off, $"{trails.Count(t => t._emit)} of {trails.Length} still emitting");
                yield break;
            }
            NotAssessed(on, "none of the weapons tried has a trail on its left-hand model: " + string.Join("; ", looked));
            NotAssessed(off, "no trail to watch");
        }

        IEnumerator TrailWithShieldOrBomb()
        {
            var got = new List<SwingRec>();
            foreach (string other in new[] { "ShieldWood", "BombOoze" })
            {
                yield return Reset();
                var sword = G("SwordBronze");
                var held = G(other);
                yield return Equip(sword, held);
                string label = $"[TRAIL] {other} in the left hand: swinging with the trail switched on and off raises no error";
                if (!Ready(label, InHands(sword, held))) continue;
                yield return Sec(0.8f);
                int mark = ErrorWatch.Mark();
                WatchTrails();
                yield return Swings(false, 2, got);
                yield return Sec(0.8f);
                trailWatch = false;
                List<string> errors = ErrorWatch.Since(mark);
                if (got.Count == 0 || trailOnCalls == 0) NotAssessed(label, $"{got.Count} attack(s), {trailOnCalls} trail 'on' call(s): the patch was not run");
                else
                    Check(errors.Count == 0 && InHands(sword, held) && got.All(s => s.Weapon == sword), label,
                        $"{got.Count} attacks, {trailOnCalls} trail 'on' call(s), {errors.Count} error line(s) {string.Join(" || ", errors.Take(2).Select(Short))}; {HandsText(P)}");
            }
        }

        // ------------------------------------------------------------------------------------------ U: coming from DualWielder

        static bool recordLoads;
        static readonly List<(string id, bool equipped, bool hand)> loadRecords = new List<(string, bool, bool)>();

        /// <summary>The character's inventory as it comes out of the save, before anything is equipped again.</summary>
        static void LoadEquipPre(Player __instance)
        {
            if (!recordLoads) return;
            foreach (ItemDrop.ItemData i in __instance.GetInventory().GetAllItems())
                if (i.m_customData.TryGetValue(TestId, out string id))
                    loadRecords.Add((id, i.m_equipped, i.m_customData.ContainsKey("stabby.hand")));
        }

        IEnumerator PhaseUpgrade()
        {
            // "first" is the item earlier in the inventory: the game re-equips it first on load
            foreach (var (label, right, left, leftFirst) in new[]
                     {
                         ("sword + axe", "SwordBronze", "AxeBronze", false),
                         ("battleaxe + sword", "Battleaxe", "SwordBronze", false),
                         ("axe + bomb, the axe earlier in the inventory", "AxeBronze", "BombOoze", false),
                         ("axe + bomb, the bomb earlier in the inventory", "AxeBronze", "BombOoze", true),
                     })
            {
                yield return Case("UPGRADE", label, () => FromDualWielder(label, right, left, leftFirst));
            }
        }

        IEnumerator FromDualWielder(string label, string rightName, string leftName, bool leftFirst)
        {
            string name = $"[UPGRADE] {label}, saved without 'stabby.hand'";
            ItemDrop.ItemData r = null, l = null;
            if (leftFirst) l = G(leftName);
            r = G(rightName);
            if (!leftFirst) l = G(leftName);
            r.m_customData[TestId] = "R";
            l.m_customData[TestId] = "L";
            int stack = l.m_stack;
            yield return Equip(r, l);
            if (!Ready(name, InHands(r, l))) yield break;
            // what DualWielder leaves behind: both flagged equipped, nothing saying which hand
            r.m_customData.Remove("stabby.hand");
            l.m_customData.Remove("stabby.hand");
            if (!Ready(name, r.m_equipped && l.m_equipped)) yield break;
            int items = P.GetInventory().GetAllItems().Count;

            loadRecords.Clear();
            recordLoads = true;
            yield return Relog();
            recordLoads = false;
            if (!inWorld) { Check(false, name, "did not get back into the world"); yield break; }
            yield return FindSpot();
            yield return Sec(1.5f);

            var seenR = loadRecords.LastOrDefault(x => x.id == "R");
            var seenL = loadRecords.LastOrDefault(x => x.id == "L");
            if (seenR.id == null || seenL.id == null || !seenR.equipped || !seenL.equipped || seenR.hand || seenL.hand)
            {
                NotAssessed(name, $"the loaded save did not look as intended: right (seen {seenR.id != null}, equipped {seenR.equipped}, hand key {seenR.hand}), " +
                                  $"left (seen {seenL.id != null}, equipped {seenL.equipped}, hand key {seenL.hand})");
                yield break;
            }
            InvariantCheck("after the relog from a save without hands");
            var r2 = ById("R");
            var l2 = ById("L");
            int now = P.GetInventory().GetAllItems().Count;
            Check(r2 != null && l2 != null && now == items && l2.m_stack == stack, name + ": nothing lost",
                $"{Name(r2)} {(r2 != null ? "there" : "GONE")}, {Name(l2)} {(l2 != null ? $"there (stack {l2.m_stack} of {stack})" : "GONE")}; {now} of {items} items");
            if (r2 == null || l2 == null) yield break;
            bool oneEach = (P.m_rightItem == r2 && P.m_leftItem == l2) || (P.m_rightItem == l2 && P.m_leftItem == r2);
            Check(oneEach && r2.m_equipped && l2.m_equipped, name + ": both still equipped, one in each hand",
                $"{HandsText(P)}; {Name(r2)} flagged {r2.m_equipped}, {Name(l2)} flagged {l2.m_equipped}");
        }
    }
}
