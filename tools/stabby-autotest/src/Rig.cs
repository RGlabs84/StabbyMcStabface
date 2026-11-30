// The test rig: inputs fed into the game's own input path, observers on the attack pipeline, the mod's settings by key
// name, items and hands. Nothing here calls into StabbyMcStabface: everything is driven through the game.
//
// What the rig changes in the game, so a result can be read correctly:
//   - Player.SetControls arguments are replaced while a check holds a button (the same call PlayerController makes);
//   - ZInput.GetKeyDown / GetButtonDown answer "pressed" for one frame when a check presses a key (not a physical key);
//   - Player.GetRandomSkillFactor returns 1 and skills never rise, so damage and stamina are exact numbers;
//   - Player.HaveStamina returns true, so a costly attack is never refused (the cost is still read from UseStamina);
//   - an attack's "lower damage per target" split is turned off on the copy being swung (it divides by what else was hit).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace StabbyAutoTest
{
    public partial class AutoTest
    {
        // ------------------------------------------------------------------------------------------ patches

        static void InstallRig()
        {
            Patch(typeof(Player), nameof(Player.SetControls), prefix: nameof(ControlsPre));
            Patch(typeof(ZInput), nameof(ZInput.GetKeyDown), new[] { typeof(KeyCode), typeof(bool) }, postfix: nameof(KeyDownPost));
            Patch(typeof(ZInput), nameof(ZInput.GetButtonDown), new[] { typeof(string) }, postfix: nameof(ButtonDownPost));
            Patch(typeof(Player), nameof(Player.Message), postfix: nameof(MessagePost));
            Patch(typeof(Player), nameof(Player.GetRandomSkillFactor), postfix: nameof(SkillFactorPost));
            Patch(typeof(Player), nameof(Player.RaiseSkill), prefix: nameof(RaiseSkillPre));
            Patch(typeof(Player), nameof(Player.HaveStamina), postfix: nameof(HaveStaminaPost));
            Patch(typeof(Attack), nameof(Attack.Start), postfix: nameof(AttackStartPost));
            Patch(typeof(Attack), nameof(Attack.OnAttackTrigger), prefix: nameof(TriggerPre), finalizer: nameof(TriggerFin));
            Patch(typeof(Attack), nameof(Attack.Update), prefix: nameof(AttackUpdatePre), finalizer: nameof(AttackUpdateFin));
            Patch(typeof(Player), nameof(Player.UseStamina), prefix: nameof(UseStaminaPre));
            Patch(typeof(Character), nameof(Character.Damage), prefix: nameof(DamagePre));
            Patch(typeof(Projectile), nameof(Projectile.Setup), postfix: nameof(ProjectileSetupPost));
            Patch(typeof(Humanoid), nameof(Humanoid.StartAttack), postfix: nameof(StartAttackPost));
            Patch(typeof(Player), "EquipInventoryItems", prefix: nameof(LoadEquipPre));
            // last of all the postfixes, so the trails are read after any mod's own postfix has run
            Patch(typeof(VisEquipment), nameof(VisEquipment.SetWeaponTrails), postfix: nameof(TrailsPost), postfixPriority: Priority.Last);
        }

        // how often the game asked for an attack while the main weapon was stowed (eating); counted even when a mod refused it
        static int stowedStartCalls;

        static void StartAttackPost(Humanoid __instance)
        {
            if (Out != null && __instance == Player.m_localPlayer && __instance.m_rightItem == null && __instance.m_hiddenRightItem != null)
                stowedStartCalls++;
        }

        // ------------------------------------------------------------------------------------------ inputs

        static bool holdAttack, holdSecondary, holdBlock, drive;

        static void ControlsPre(Player __instance, ref Vector3 movedir, ref bool attack, ref bool attackHold, ref bool secondaryAttack,
            ref bool secondaryAttackHold, ref bool block, ref bool blockHold, ref bool jump, ref bool crouch, ref bool run, ref bool autoRun, ref bool dodge)
        {
            if (!drive || __instance != Player.m_localPlayer) return;
            movedir = Vector3.zero;
            attack = false;
            attackHold = holdAttack;
            secondaryAttack = false;
            secondaryAttackHold = holdSecondary;
            block = false;
            blockHold = holdBlock;
            jump = crouch = run = autoRun = dodge = false;
        }

        static void ReleaseInputs()
        {
            holdAttack = holdSecondary = holdBlock = false;
            pressKey = KeyCode.None;
            pressButton = null;
        }

        static KeyCode pressKey = KeyCode.None;
        static string pressButton;
        static int pressFrame = -1;
        static int keyReads;

        // one frame in which KeyCode.None itself answers "pressed": a mod that does not treat None as "off" would act on it
        static int noneFrame = -1;

        static void KeyDownPost(KeyCode key, ref bool __result)
        {
            if (pressKey != KeyCode.None && key == pressKey && Time.frameCount == pressFrame) { __result = true; keyReads++; }
            if (key == KeyCode.None && Time.frameCount == noneFrame) __result = true;
        }

        static void ButtonDownPost(string name, ref bool __result)
        {
            if (pressButton != null && name == pressButton && Time.frameCount == pressFrame) { __result = true; keyReads++; }
        }

        /// <summary>One press of a key: "pressed" for exactly the next frame's Update.</summary>
        static IEnumerator PressKey(KeyCode key)
        {
            keyReads = 0;
            pressKey = key;
            pressFrame = Time.frameCount + 1;
            while (Time.frameCount <= pressFrame) yield return null;
            pressKey = KeyCode.None;
            Log($"key {key} pressed (read {keyReads} time(s) by the game and mods)");
            yield return Sec(0.35f);
        }

        /// <summary>One press of a game button ("Use", "Hide").</summary>
        static IEnumerator PressButton(string button)
        {
            keyReads = 0;
            pressButton = button;
            pressFrame = Time.frameCount + 1;
            while (Time.frameCount <= pressFrame) yield return null;
            pressButton = null;
            Log($"button {button} pressed (read {keyReads} time(s))");
            yield return Sec(0.35f);
        }

        // ------------------------------------------------------------------------------------------ messages, determinism

        static readonly List<string> messages = new List<string>();

        static void MessagePost(Player __instance, MessageHud.MessageType type, string msg)
        {
            if (Out == null || __instance != Player.m_localPlayer || string.IsNullOrEmpty(msg)) return;
            string shown = Localization.instance != null ? Localization.instance.Localize(msg) : msg;
            lock (messages) messages.Add(shown);
            try { File.AppendAllText(Path.Combine(Out, "messages.log"), $"[{T}] {type}: {shown}\n"); } catch { }
        }

        static int MessageMark() { lock (messages) return messages.Count; }
        static List<string> MessagesSince(int mark) { lock (messages) return messages.Skip(mark).ToList(); }

        static void SkillFactorPost(Player __instance, ref float __result)
        {
            if (drive && __instance == Player.m_localPlayer) __result = 1f;
        }

        static bool RaiseSkillPre(Player __instance) => !(drive && __instance == Player.m_localPlayer);

        static void HaveStaminaPost(Player __instance, ref bool __result)
        {
            if (drive && __instance == Player.m_localPlayer) __result = true;
        }

        // ------------------------------------------------------------------------------------------ attack observation

        internal sealed class Hit
        {
            public float Total, Stagger;
            public Skills.SkillType Skill;
            public string Target;
        }

        internal sealed class SwingRec
        {
            public Attack Attack;
            public ItemDrop.ItemData Weapon;
            public string WeaponName, Anim, Hands;
            public int Level, Levels, Triggers, Statei;
            public float DamageMult, ForceMult, Stamina, Stagger, UsedStamina, LastChainMult;
            public Attack.AttackType Type;
            public bool Consume, InAttack, Stowed;
            public readonly List<Hit> Hits = new List<Hit>();
            public readonly HashSet<string> Clips = new HashSet<string>();

            public override string ToString() =>
                $"{WeaponName} {Anim}[{Level}] dmg x{F(DamageMult)} force x{F(ForceMult)} stam {F(Stamina)} (used {F(UsedStamina)}) stagger x{F(Stagger)}" +
                $" inAttack {(InAttack ? "y" : "n")} triggers {Triggers} hits {Hits.Count}" +
                (Hits.Count > 0 ? $" ratio {F(Weapon != null && Weapon.GetDamage().GetTotalDamage() > 0 ? Hits[0].Total / Weapon.GetDamage().GetTotalDamage() : 0)}" : "") +
                $" clips [{string.Join(",", Clips)}]";
        }

        static readonly List<SwingRec> swings = new List<SwingRec>();
        static readonly List<string> projectiles = new List<string>();
        static int stopAttackAt = int.MaxValue;
        static SwingRec updating, triggering;

        static string F(float v) => v.ToString("0.###", IC);

        static void AttackStartPost(Attack __instance, Humanoid character, bool __result)
        {
            if (!__result || Out == null || character != Player.m_localPlayer) return;
            if (drive) __instance.m_lowerDamagePerHit = false;
            var p = (Player)character;
            var r = new SwingRec
            {
                Attack = __instance,
                Weapon = __instance.m_weapon,
                WeaponName = Name(__instance.m_weapon),
                Anim = __instance.m_attackAnimation,
                Level = __instance.m_currentAttackCainLevel,
                Levels = __instance.m_attackChainLevels,
                DamageMult = __instance.m_damageMultiplier,
                ForceMult = __instance.m_forceMultiplier,
                Stowed = p.m_rightItem == null && p.m_hiddenRightItem != null,
                Stamina = __instance.m_attackStamina,
                Stagger = __instance.m_staggerMultiplier,
                LastChainMult = __instance.m_lastChainDamageMultiplier,
                Type = __instance.m_attackType,
                Consume = __instance.m_consumeItem,
                Statei = p.m_animator != null ? p.m_animator.GetInteger("statei") : -1,
                Hands = HandsText(p),
            };
            swings.Add(r);
            Log($"Attack.Start #{swings.Count}: {r.WeaponName} {r.Anim} level {r.Level}, statei {r.Statei}");
            if (swings.Count >= stopAttackAt) holdAttack = holdSecondary = false;   // let go before the game chains again
        }

        static SwingRec RecordOf(Attack a)
        {
            for (int i = swings.Count - 1; i >= 0; i--) if (swings[i].Attack == a) return swings[i];
            return null;
        }

        static void TriggerPre(Attack __instance)
        {
            triggering = RecordOf(__instance);
            if (triggering == null) return;
            triggering.Triggers++;
            AttackClips(Player.m_localPlayer, triggering.Clips);
        }

        static void TriggerFin() => triggering = null;

        /// <summary>The clips of the animator states tagged "attack" right now: what is really playing at the hit.</summary>
        static void AttackClips(Player p, HashSet<string> into)
        {
            if (p == null || p.m_animator == null) return;
            Animator a = p.m_animator;
            for (int layer = 0; layer < a.layerCount; layer++)
            {
                if (a.GetCurrentAnimatorStateInfo(layer).tagHash == Humanoid.s_animatorTagAttack)
                    foreach (AnimatorClipInfo c in a.GetCurrentAnimatorClipInfo(layer))
                        if (c.clip != null && c.weight > 0.2f) into.Add(c.clip.name);
                if (a.IsInTransition(layer) && a.GetNextAnimatorStateInfo(layer).tagHash == Humanoid.s_animatorTagAttack)
                    foreach (AnimatorClipInfo c in a.GetNextAnimatorClipInfo(layer))
                        if (c.clip != null && c.weight > 0.2f) into.Add(c.clip.name);
            }
        }

        static void AttackUpdatePre(Attack __instance) => updating = RecordOf(__instance);

        static void AttackUpdateFin(Attack __instance)
        {
            if (updating != null && __instance.m_wasInAttack) updating.InAttack = true;
            updating = null;
        }

        static void UseStaminaPre(Player __instance, float v)
        {
            if (updating != null && __instance == Player.m_localPlayer) updating.UsedStamina += v;
        }

        static void DamagePre(Character __instance, HitData hit)
        {
            Player p = Player.m_localPlayer;
            if (triggering == null || p == null || __instance == p || hit == null || hit.m_attacker != p.GetZDOID()) return;
            triggering.Hits.Add(new Hit { Total = hit.m_damage.GetTotalDamage(), Stagger = hit.m_staggerMultiplier, Skill = hit.m_skill, Target = __instance.name });
        }

        static void ProjectileSetupPost(Character owner, ItemDrop.ItemData item)
        {
            if (Out != null && owner != null && owner == Player.m_localPlayer) projectiles.Add(Name(item));
        }

        // ------------------------------------------------------------------------------------------ settings (the mod's, by key name)

        static ConfigFile ModConfig =>
            Chainloader.PluginInfos.TryGetValue(ModGuid, out var pi) && pi.Instance != null ? pi.Instance.Config : null;

        static ConfigEntryBase Entry(string key)
        {
            ConfigFile cfg = ModConfig;
            if (cfg == null) throw new Exception("StabbyMcStabface is not loaded: no config");
            ConfigDefinition d = cfg.Keys.FirstOrDefault(k => k.Key == key);
            if (d == null) throw new Exception($"the mod has no setting called '{key}'");
            return cfg[d];
        }

        static T Get<T>(string key) => (T)Entry(key).BoxedValue;

        static readonly Dictionary<ConfigEntryBase, object> changed = new Dictionary<ConfigEntryBase, object>();

        static void Set(string key, object value)
        {
            ConfigEntryBase e = Entry(key);
            if (!changed.ContainsKey(e)) changed[e] = e.BoxedValue;
            e.BoxedValue = value;
            Log($"setting '{key}' = {value}");
        }

        static void RestoreSettings()
        {
            foreach (var kv in changed.ToList()) kv.Key.BoxedValue = kv.Value;
            changed.Clear();
        }

        // ------------------------------------------------------------------------------------------ items and hands

        static Player P => Player.m_localPlayer;

        static string Name(ItemDrop.ItemData item) =>
            item == null ? "-" : item.m_dropPrefab != null ? item.m_dropPrefab.name : item.m_shared.m_name;

        static string HandsText(Player p) =>
            p == null ? "no player" :
                $"R={Name(p.m_rightItem)} L={Name(p.m_leftItem)}" +
                (p.m_hiddenRightItem != null || p.m_hiddenLeftItem != null ? $" stowed R={Name(p.m_hiddenRightItem)} L={Name(p.m_hiddenLeftItem)}" : "");

        static ItemDrop.ItemData.SharedData Shared(string prefab)
        {
            GameObject go = ObjectDB.instance.GetItemPrefab(prefab);
            if (go == null) throw new Exception("no item prefab " + prefab);
            return go.GetComponent<ItemDrop>().m_itemData.m_shared;
        }

        /// <summary>A new item in the inventory (never merged into an older stack, for non-stackables).</summary>
        static ItemDrop.ItemData Give(string prefab, int stack = 1)
        {
            Inventory inv = P.GetInventory();
            var before = new HashSet<ItemDrop.ItemData>(inv.GetAllItems());
            inv.AddItem(prefab, stack, 1, 0, 0L, "", false);
            ItemDrop.ItemData item = inv.GetAllItems().FirstOrDefault(i => !before.Contains(i))
                                     ?? inv.GetAllItems().FirstOrDefault(i => Name(i) == prefab);
            if (item == null) throw new Exception("could not add " + prefab + " to the inventory");
            item.m_equipped = false;
            return item;
        }

        static bool Has(ItemDrop.ItemData item) => P.GetInventory().GetAllItems().Contains(item);

        static bool InHands(ItemDrop.ItemData right, ItemDrop.ItemData left) => P.m_rightItem == right && P.m_leftItem == left;

        /// <summary>In the inventory, not worn, in neither hand and not stowed.</summary>
        static bool PutAway(ItemDrop.ItemData i) =>
            Has(i) && !i.m_equipped && P.m_rightItem != i && P.m_leftItem != i && P.m_hiddenRightItem != i && P.m_hiddenLeftItem != i;

        static IEnumerator Idle(float extra = 0.4f)
        {
            yield return WaitFor(() => !P.InAttack() && !P.InMinorAction() && !P.InDodge() && P.m_actionQueue.Count == 0, 12f);
            if (!waitOk) Log($"idle: still busy after 12 s (inAttack {P.InAttack()}, queue {P.m_actionQueue.Count})");
            yield return Sec(extra);
        }

        /// <summary>The game's own equip call, once the character is free.</summary>
        static IEnumerator Equip(params ItemDrop.ItemData[] items)
        {
            foreach (ItemDrop.ItemData item in items)
            {
                yield return WaitFor(() => !P.InAttack() && !P.InDodge(), 10f);
                bool ok = P.EquipItem(item);
                Log($"EquipItem({Name(item)}) = {ok}; {HandsText(P)}");
                yield return null;
                yield return null;
                InvariantCheck($"after equipping {Name(item)}");
            }
            yield return Sec(0.35f);
        }

        static IEnumerator Unequip(ItemDrop.ItemData item)
        {
            yield return WaitFor(() => !P.InAttack() && !P.InDodge(), 10f);
            P.UnequipItem(item);
            Log($"UnequipItem({Name(item)}); {HandsText(P)}");
            yield return Sec(0.35f);
            InvariantCheck($"after unequipping {Name(item)}");
        }

        // The invariant: everything flagged as equipped that belongs in a hand IS in a hand, and what is in a hand is flagged.
        static int invariantStates;
        static readonly List<string> invariantBad = new List<string>();

        static void InvariantBegin()
        {
            invariantStates = 0;
            invariantBad.Clear();
        }

        static bool HandType(ItemDrop.ItemData i)
        {
            var t = i.m_shared.m_itemType;
            return t == ItemDrop.ItemData.ItemType.OneHandedWeapon || t == ItemDrop.ItemData.ItemType.TwoHandedWeapon
                   || t == ItemDrop.ItemData.ItemType.TwoHandedWeaponLeft || t == ItemDrop.ItemData.ItemType.Bow
                   || t == ItemDrop.ItemData.ItemType.Shield || t == ItemDrop.ItemData.ItemType.Torch || t == ItemDrop.ItemData.ItemType.Tool;
        }

        static List<string> Handless()
        {
            var bad = new List<string>();
            if (P == null) return bad;
            foreach (ItemDrop.ItemData i in P.GetInventory().GetAllItems())
                if (i.m_equipped && HandType(i) && P.m_rightItem != i && P.m_leftItem != i)
                    bad.Add($"{Name(i)} is flagged equipped but in neither hand");
            foreach (ItemDrop.ItemData held in new[] { P.m_rightItem, P.m_leftItem })
            {
                if (held == null) continue;
                if (!held.m_equipped) bad.Add($"{Name(held)} is in a hand but not flagged equipped");
                if (!P.GetInventory().GetAllItems().Contains(held)) bad.Add($"{Name(held)} is in a hand but not in the inventory");
            }
            if (P.m_rightItem != null && P.m_rightItem == P.m_leftItem) bad.Add($"{Name(P.m_rightItem)} is in both hands");
            return bad;
        }

        static void InvariantCheck(string when)
        {
            invariantStates++;
            foreach (string b in Handless()) invariantBad.Add($"{when}: {b} ({HandsText(P)})");
        }

        static void InvariantReport()
        {
            if (invariantStates == 0) return;
            Check(invariantBad.Count == 0, "no item equipped-but-handless (or held-but-unequipped)",
                invariantBad.Count == 0 ? $"0 violations in {invariantStates} states looked at"
                    : $"{invariantBad.Count} violation(s) in {invariantStates} states: " + string.Join(" || ", invariantBad.Distinct().Take(5)));
        }

        static string Grip(ItemDrop.ItemData i) => i.m_customData.TryGetValue("stabby.grip", out string g) ? g : "native";

        static int Statei => P.m_animator.GetInteger("statei");

        static string State(int v) => ((ItemDrop.ItemData.AnimationState)v).ToString();

        static void CheckPose(string label, ItemDrop.ItemData.AnimationState want) =>
            Check(Statei == (int)want, label + ": pose", $"statei {State(Statei)}, want {want}");

        // ------------------------------------------------------------------------------------------ swinging

        static GameObject target;

        static void MakeTarget()
        {
            if (target != null) return;
            GameObject prefab = ZNetScene.instance.GetPrefab("Greydwarf");
            if (prefab == null) { Log("no Greydwarf prefab: no hit target"); return; }
            Vector3 at = P.transform.position + P.transform.forward * 1.4f;
            target = UnityEngine.Object.Instantiate(prefab, at, Quaternion.LookRotation(-P.transform.forward));
            var ai = target.GetComponent<BaseAI>();
            if (ai != null) ai.enabled = false;
            var c = target.GetComponent<Character>();
            c.SetMaxHealth(1e8f);
            c.SetHealth(1e8f);
        }

        static void HoldTarget()
        {
            if (target == null) return;
            Vector3 at = P.transform.position + P.transform.forward * 1.4f;
            target.transform.position = at;
            target.transform.rotation = Quaternion.LookRotation(-P.transform.forward);
            var body = target.GetComponent<Rigidbody>();
            if (body != null)
            {
                body.position = at;
                if (!body.isKinematic) body.linearVelocity = Vector3.zero;
            }
        }

        static void RemoveTarget()
        {
            if (target != null) ZNetScene.instance.Destroy(target);
            target = null;
        }

        /// <summary>
        /// Holds the attack button until <paramref name="count"/> attacks have started (the game chains them itself), then
        /// lets go and waits for the last one to finish. The records are copied into <paramref name="into"/>.
        /// </summary>
        static IEnumerator Swings(bool secondary, int count, List<SwingRec> into, string shotName = null)
        {
            yield return Idle(0.5f);
            swings.Clear();
            stopAttackAt = count;
            P.AddStamina(1000f);
            Face(Fwd);
            if (secondary) holdSecondary = true; else holdAttack = true;
            float t0 = Time.realtimeSinceStartup;
            int shot = 0;
            while (Time.realtimeSinceStartup - t0 < 4f + count * 2.5f)
            {
                HoldTarget();
                P.AddStamina(1000f);
                if (swings.Count >= count) break;
                // nothing has started or chained for a while: the combo has stalled
                if (swings.Count > 0 && !P.InAttack() && Time.realtimeSinceStartup - t0 > 3f + swings.Count * 2f) break;
                if (swings.Count == 0 && Time.realtimeSinceStartup - t0 > 3f) break;
                if (shotName != null && shot < swings.Count && swings[swings.Count - 1].Triggers > 0)
                {
                    shot = swings.Count;
                    yield return Shot($"{shotName}_hit{shot}", 35f);
                }
                yield return null;
            }
            holdAttack = holdSecondary = false;
            float t1 = Time.realtimeSinceStartup;
            while ((P.InAttack() || Time.realtimeSinceStartup - t1 < 0.8f) && Time.realtimeSinceStartup - t1 < 8f)
            {
                HoldTarget();
                yield return null;
            }
            stopAttackAt = int.MaxValue;
            into.Clear();
            into.AddRange(swings);
            foreach (SwingRec s in into) Log("  swing " + s);
            InvariantCheck("after swinging");
        }

        // ------------------------------------------------------------------------------------------ expectations (from the design, not the mod)

        internal struct Move
        {
            public string Anim;
            public float Damage, Force, Stamina, Stagger;
            public int Levels;
        }

        internal struct Factor
        {
            public float Damage, Stamina, Stagger;
        }

        // Design A9, the owner's numbers (also checked against the settings' defaults in phase A).
        static readonly Factor Plain = new Factor { Damage = 1f, Stamina = 1f, Stagger = 1f };
        static readonly Factor TwoInOne = new Factor { Damage = 0.7f, Stamina = 1.3f, Stagger = 1f };
        static readonly Factor OneInTwo = new Factor { Damage = 1.4f, Stamina = 1f, Stagger = 1.2f };
        static readonly Factor Dual2H = new Factor { Damage = 0.7f, Stamina = 1.5f, Stagger = 1f };
        static readonly Factor OffHand = new Factor { Damage = 0.8f, Stamina = 1f, Stagger = 1f };

        static bool TwoHanded(string prefab) => Shared(prefab).m_itemType == ItemDrop.ItemData.ItemType.TwoHandedWeapon;

        static bool IsSwingAttack(Attack a) =>
            a != null && !string.IsNullOrEmpty(a.m_attackAnimation) && !a.m_consumeItem && a.m_attackType != Attack.AttackType.Projectile;

        static bool HasAttack(Attack a) => a != null && !string.IsNullOrEmpty(a.m_attackAnimation);

        /// <summary>
        /// The donor's motion with the weapon's OWN damage, force and stagger multipliers and stamina for that button, times
        /// the trade-off, so every balance percentage is relative to what the weapon itself does there. The donor's numbers
        /// only when the weapon has no swing on that button (a sledge's secondary, a spear's throw). A donor without that
        /// button (the sledge) leaves the weapon's own attack, motion included.
        /// </summary>
        static Move Expect(string weapon, string donor, bool secondary, Factor f)
        {
            Attack d = secondary ? Shared(donor).m_secondaryAttack : Shared(donor).m_attack;
            Attack own = secondary ? Shared(weapon).m_secondaryAttack : Shared(weapon).m_attack;
            Attack motion = HasAttack(d) ? d : own;
            Attack numbers = !HasAttack(d) || IsSwingAttack(own) ? own : d;
            return new Move
            {
                Anim = motion.m_attackAnimation,
                Damage = numbers.m_damageMultiplier * f.Damage,
                Force = numbers.m_forceMultiplier,
                Stamina = numbers.m_attackStamina * f.Stamina,
                Stagger = numbers.m_staggerMultiplier * f.Stagger,
                Levels = motion.m_attackChainLevels,
            };
        }

        static bool Near(float a, float b, float rel = 0.01f) => Mathf.Abs(a - b) <= Mathf.Max(0.001f, Mathf.Abs(b) * rel);

        // What each vanilla donor looks like when it swings itself: clips at the hit and the number of hit events (phase K).
        static readonly Dictionary<string, (HashSet<string> clips, int triggers)> baseline = new Dictionary<string, (HashSet<string>, int)>();

        static string BaseKey(SwingRec s) => s.Anim + "#" + s.Level;

        static int ComboLength(Move m) => m.Levels > 1 ? m.Levels : 2;

        /// <summary>
        /// Judges one combo: which weapon each step used, which animation, the multipliers on the attack, whether the
        /// animation really played (InAttack and the hit event), whether the clips match the donor's, and what the hits dealt.
        /// </summary>
        static void Judge(string label, List<SwingRec> got, int count, Func<int, (ItemDrop.ItemData weapon, Move move)> expect)
        {
            if (got.Count == 0)
            {
                Result("FAIL", label + ": attack starts", "no attack started");
                return;
            }
            var badWho = new List<string>();
            var badNum = new List<string>();
            var badPlay = new List<string>();
            var badClip = new List<string>();
            var badHit = new List<string>();
            int clipChecked = 0, hitSteps = 0;
            for (int i = 0; i < got.Count; i++)
            {
                SwingRec s = got[i];
                var (weapon, m) = expect(s.Level);
                string step = $"hit {i + 1} (level {s.Level})";
                if (s.Weapon != weapon) badWho.Add($"{step}: {s.WeaponName}, want {Name(weapon)}{(Name(weapon) == s.WeaponName ? " (the other copy)" : "")}");
                if (m.Levels > 1 && s.Level != i % m.Levels) badWho.Add($"{step}: chain level {s.Level}, want {i % m.Levels}");
                if (s.Anim != m.Anim || !Near(s.DamageMult, m.Damage) || !Near(s.ForceMult, m.Force) || !Near(s.Stamina, m.Stamina) || !Near(s.Stagger, m.Stagger))
                    badNum.Add($"{step}: {s.Anim} dmg {F(s.DamageMult)} force {F(s.ForceMult)} stam {F(s.Stamina)} stagger {F(s.Stagger)}, want {m.Anim} {F(m.Damage)} / {F(m.Force)} / {F(m.Stamina)} / {F(m.Stagger)}");

                if (!s.InAttack || s.Triggers == 0) badPlay.Add($"{step}: {s.Anim} InAttack {s.InAttack}, hit events {s.Triggers}, statei {State(s.Statei)}");
                if (baseline.TryGetValue(BaseKey(s), out var b) && b.clips.Count > 0)
                {
                    clipChecked++;
                    if (!s.Clips.Overlaps(b.clips)) badClip.Add($"{step}: clips [{string.Join(",", s.Clips)}], donor's own [{string.Join(",", b.clips)}]");
                    if (s.Triggers != b.triggers) badPlay.Add($"{step}: {s.Triggers} hit event(s), the donor itself fires {b.triggers}");
                }

                // stamina really taken (skill 0, no equipment modifiers)
                if (s.InAttack && !Near(s.UsedStamina, m.Stamina, 0.02f)) badHit.Add($"{step}: stamina used {F(s.UsedStamina)}, want {F(m.Stamina)}");
                if (s.Hits.Count > 0)
                {
                    hitSteps++;
                    Hit h = s.Hits[0];
                    float chain = 1f;
                    if (s.Levels > 1 && s.Level == s.Levels - 1)
                        chain = s.Type == Attack.AttackType.Area ? Mathf.Max(1f, s.LastChainMult) : 2f;
                    float baseDamage = weapon.GetDamage().GetTotalDamage();
                    float ratio = baseDamage > 0 ? h.Total / baseDamage : 0f;
                    if (!Near(ratio, m.Damage * chain, 0.02f))
                        badHit.Add($"{step}: damage {F(h.Total)} = x{F(ratio)} of {Name(weapon)}'s {F(baseDamage)}, want x{F(m.Damage * chain)}");
                    if (!Near(h.Stagger, m.Stagger)) badHit.Add($"{step}: hit stagger x{F(h.Stagger)}, want x{F(m.Stagger)}");
                    if (h.Skill != weapon.m_shared.m_skillType) badHit.Add($"{step}: skill {h.Skill}, want {weapon.m_shared.m_skillType}");
                }
            }
            if (got.Count < count) badWho.Add($"only {got.Count} of {count} attacks started (combo did not chain)");
            string seq = string.Join(" ", got.Select(s => $"{s.Level}:{s.WeaponName}"));
            Check(badWho.Count == 0, label + ": weapon per combo step", badWho.Count == 0 ? $"{got.Count} of {count} steps: {seq}" : string.Join("; ", badWho) + $" [{seq}]");
            Check(badNum.Count == 0, label + ": animation trigger and damage/force/stamina/stagger multipliers",
                badNum.Count == 0 ? $"{got.Count} of {got.Count} steps; first: {got[0].Anim} {F(got[0].DamageMult)} / {F(got[0].ForceMult)} / {F(got[0].Stamina)} / {F(got[0].Stagger)}"
                    : string.Join("; ", badNum.Take(4)));
            Check(badPlay.Count == 0, label + ": the animation plays and its hit event fires",
                badPlay.Count == 0 ? $"{got.Count} of {got.Count} steps went InAttack and fired" : string.Join("; ", badPlay.Take(4)));
            if (clipChecked == 0) NotAssessed(label + ": clips match the donor weapon's", "no donor baseline for these animation steps");
            else
                Check(badClip.Count == 0, label + ": clips match the donor weapon's",
                    badClip.Count == 0 ? $"{clipChecked} of {got.Count} steps compared, all match" : string.Join("; ", badClip.Take(3)));
            if (hitSteps == 0)
                NotAssessed(label + ": hit damage, stagger, skill", $"no step of {got.Count} landed on the target");
            Check(badHit.Count == 0, label + (hitSteps == 0 ? ": stamina taken" : ": hit damage, stagger, skill and stamina taken"),
                badHit.Count == 0 ? $"{hitSteps} of {got.Count} steps hit the target; all as designed" : string.Join("; ", badHit.Take(4)));
        }
    }
}
