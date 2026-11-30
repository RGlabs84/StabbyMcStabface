// Phases that involve the world.
//   B  using doors and a chest with a build tool out.
//   F  crossbow reload and bow draw timed at 1.0 and 0.5.
//   V  screenshots: both weapons in hand from front and back, both on the back.
//   L  dual equip over a real relog (log out to the menu, load again).
//   D  death: nothing stays flagged equipped.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace StabbyAutoTest
{
    public partial class AutoTest
    {
        // ------------------------------------------------------------------------------------------ B: use while building

        static Bounds ColliderBounds(GameObject go)
        {
            var cols = go.GetComponentsInChildren<Collider>().Where(c => c.enabled && !c.isTrigger).ToList();
            if (cols.Count == 0) return new Bounds(go.transform.position, Vector3.one);
            Bounds b = cols[0].bounds;
            foreach (Collider c in cols) b.Encapsulate(c.bounds);
            return b;
        }

        /// <summary>A piece 2 m ahead, resting on the ground, and the game camera aimed at its middle.</summary>
        static IEnumerator PlaceAndAim(string prefab, Action<GameObject> got)
        {
            RemoveSpawned();
            yield return Sec(0.3f);
            Face(Fwd);
            Vector3 at = OnGround(Origin + Fwd * 2.2f);
            GameObject go = PlacePiece(prefab, at, Quaternion.LookRotation(Fwd));
            Physics.SyncTransforms();
            go.transform.position += Vector3.up * (at.y - ColliderBounds(go).min.y + 0.02f);
            Physics.SyncTransforms();
            yield return Sec(0.5f);
            Vector3 aim = ColliderBounds(go).center;
            float t0 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t0 < 1.5f)
            {
                Vector3 dir = (aim - GameCamera.instance.transform.position).normalized;
                var flat = new Vector3(dir.x, 0f, dir.z).normalized;
                P.m_lookYaw = Quaternion.LookRotation(flat);
                P.m_lookPitch = -Mathf.Asin(Mathf.Clamp(dir.y, -1f, 1f)) * Mathf.Rad2Deg;
                P.SetLookDir(dir);
                P.transform.rotation = Quaternion.LookRotation(flat);
                yield return null;
            }
            got(go);
        }

        static int DoorState(GameObject door) => door.GetComponent<Door>().m_nview.GetZDO().GetInt(ZDOVars.s_state);

        /// <summary>What the game's own look-at ray finds right now (it is not stored in build mode).</summary>
        static string LookingAt()
        {
            P.FindHoverObject(out GameObject go, out _);
            return go != null ? go.transform.root.name : "nothing";
        }

        IEnumerator PhaseBuildUse()
        {
            GameObject piece = null;

            // control: without a tool the test can open a door at all
            yield return Reset();
            yield return PlaceAndAim("wood_door", g => piece = g);
            string at = LookingAt();
            yield return PressButton("Use");
            yield return Sec(0.8f);
            bool works = DoorState(piece) != 0;
            Check(works, "control: a door opens with empty hands", $"looking at {at}, door state {DoorState(piece)}");
            if (!works)
            {
                NotAssessed("use while building", "the test could not open a door even with empty hands (aim or placement)");
                yield break;
            }

            foreach (string tool in new[] { "Hammer", "Hoe", "Cultivator" })
            {
                yield return Reset();
                yield return Equip(Give(tool));
                yield return PlaceAndAim("wood_door", g => piece = g);
                Check(P.InPlaceMode(), $"{tool}: in build mode", "InPlaceMode " + P.InPlaceMode());
                at = LookingAt();
                Check(P.m_hovering == null, $"{tool} out: the game's hover stays empty, as vanilla", P.m_hovering == null ? "null" : P.m_hovering.name);
                yield return PressButton("Use");
                yield return Sec(0.8f);
                Check(DoorState(piece) != 0, $"{tool} out: the Use key opens a door", $"looking at {at}, door state {DoorState(piece)}");
                if (tool == "Hammer") yield return Capture("build_hammer_door", true);
            }

            yield return Reset();
            Set("Use While Building", false);
            yield return Equip(Give("Hammer"));
            yield return PlaceAndAim("wood_door", g => piece = g);
            at = LookingAt();
            yield return PressButton("Use");
            yield return Sec(0.8f);
            Check(DoorState(piece) == 0, "'Use While Building' off: vanilla, the door stays shut", $"looking at {at}, door state {DoorState(piece)}");
            RestoreSettings();

            // with the build menu open, Use belongs to the menu
            yield return Reset();
            yield return Equip(Give("Hammer"));
            yield return PlaceAndAim("wood_door", g => piece = g);
            at = LookingAt();
            Hud.instance.TogglePieceSelection();
            yield return Sec(0.8f);
            bool open = Hud.IsPieceSelectionVisible();
            yield return PressButton("Use");
            yield return Sec(0.8f);
            if (!open) NotAssessed("build menu open: Use does not interact", "the test could not open the build menu");
            else Check(DoorState(piece) == 0, "build menu open: Use does not interact", $"looking at {at}, door state {DoorState(piece)}");
            Hud.HidePieceSelection();
            yield return Sec(0.8f);

            yield return Reset();
            yield return Equip(Give("Hammer"));
            yield return PlaceAndAim("piece_chest_wood", g => piece = g);
            at = LookingAt();
            yield return PressButton("Use");
            yield return Sec(1f);
            Check(InventoryGui.IsVisible(), "hammer out: the Use key opens a chest", $"looking at {at}, inventory open {InventoryGui.IsVisible()}");
            if (InventoryGui.IsVisible()) InventoryGui.instance.Hide();
            yield return Sec(0.8f);

            yield return PhaseItemStand();
            yield return Reset();
        }

        /// <summary>An empty item stand under the build cursor must not take the weapon whose hotbar slot is pressed.</summary>
        IEnumerator PhaseItemStand()
        {
            const string check = "hammer out, looking at an empty item stand: the weapon's hotbar slot equips it, the stand stays empty";
            GameObject piece = null;
            string standName = null;

            // control: with empty hands the same key does put the weapon on the stand, so the stand takes it and the aim is right
            foreach (string candidate in new[] { "itemstand", "itemstandh" })
            {
                yield return Reset();
                var sample = Give("SwordBronze");
                sample.m_gridPos = new Vector2i(0, 0);
                yield return PlaceAndAim(candidate, g => piece = g);
                string looking = LookingAt();
                yield return PressButton("Hotbar1");
                yield return WaitFor(() => piece.GetComponentInChildren<ItemStand>().HaveAttachment(), 4f);
                Note($"item stand control ({candidate})", $"looking at {looking}; attached {waitOk}");
                if (waitOk) { standName = candidate; break; }
            }
            if (standName == null)
            {
                NotAssessed(check, "control failed: with empty hands the hotbar key did not put the sword on either item stand");
                yield break;
            }

            yield return Reset();
            var sword = Give("SwordBronze");
            sword.m_gridPos = new Vector2i(0, 0);
            var hammer = Give("Hammer");
            yield return Equip(hammer);
            yield return PlaceAndAim(standName, g => piece = g);
            string at = LookingAt();
            ItemStand stand = piece.GetComponentInChildren<ItemStand>();
            yield return PressButton("Hotbar1");
            yield return Idle(1.5f);
            InvariantCheck("after the hotbar key at the item stand");
            Check(!stand.HaveAttachment() && Has(sword) && P.m_rightItem == sword && sword.m_equipped, check,
                $"looking at {at}; stand holds something {stand.HaveAttachment()}; sword in inventory {Has(sword)}; {HandsText(P)}");
        }

        // ------------------------------------------------------------------------------------------ F: ranged speed

        internal sealed class Timing
        {
            public float Seconds = -1f, Nominal = -1f, AnimPercent = -1f;
            public override string ToString() => $"{F(Seconds)} s" + (Nominal >= 0 ? $" (reload action {F(Nominal)} s)" : "") +
                                                 (AnimPercent >= 0 ? $" (animator drawpercent {F(AnimPercent)})" : "");
        }

        static Player.MinorActionData ReloadAction() =>
            P.m_actionQueue.FirstOrDefault(a => a.m_type == Player.MinorActionData.ActionType.Reload);

        static IEnumerator TimeReload(Timing r)
        {
            yield return Reset_KeepSettings();
            Give("BoltBone", 20);
            var xbow = Give("CrossbowArbalest");
            yield return Sec(0.5f);
            P.EquipItem(xbow);
            yield return WaitFor(() => ReloadAction() != null, 10f);
            if (!waitOk) { Log("reload: no reload action was queued"); yield break; }
            float t0 = Time.time;
            r.Nominal = ReloadAction().m_duration;
            yield return WaitFor(() => P.IsWeaponLoaded(), 20f);
            if (waitOk) r.Seconds = Time.time - t0;
            Log("reload: " + r);
        }

        static IEnumerator TimeDraw(Timing r) => TimeDrawWith("Bow", "ArrowWood", r);

        static IEnumerator TimeRodDraw(Timing r) => TimeDrawWith("FishingRod", "FishingBait", r);

        static IEnumerator TimeDrawWith(string weapon, string ammo, Timing r)
        {
            yield return Reset_KeepSettings();
            Give(ammo, 20);
            var bow = Give(weapon);
            P.EquipItem(bow);
            yield return Sec(1f);
            holdAttack = true;
            yield return WaitFor(() => P.m_attackDrawTime > 0f, 5f);
            if (!waitOk) { holdAttack = false; Log("draw: the bow never started drawing"); yield break; }
            yield return WaitFor(() => P.GetAttackDrawPercentage() >= 1f, 15f);
            // m_attackDrawTime is the game's own count of fixed steps: the draw time without frame jitter
            if (waitOk) r.Seconds = P.m_attackDrawTime;
            yield return null;
            yield return null;
            r.AnimPercent = P.m_animator.GetFloat("drawpercent");
            // cancel by blocking, so no arrow leaves
            holdBlock = true;
            yield return Sec(0.4f);
            holdAttack = false;
            yield return Sec(0.2f);
            holdBlock = false;
            Log("draw: " + r);
        }

        /// <summary>Empty hands and inventory, but the settings the check just made stay.</summary>
        static IEnumerator Reset_KeepSettings()
        {
            ReleaseInputs();
            yield return Idle(0.1f);
            P.m_actionQueue.Clear();
            P.UnequipAllItems();
            P.GetInventory().RemoveAll();
            P.m_skills.Clear();
            afterSkillClear?.Invoke();
            P.AddStamina(1000f);
            Face(Fwd);
            yield return Sec(0.4f);
        }

        /// <summary>A check that times something at a skill level sets it here: the reset before each timing clears skills.</summary>
        static Action afterSkillClear;

        /// <summary>Times one thing with the multiplier at 1.0, at 0.5, and at 0.5 with its switch off.</summary>
        static IEnumerator Ratio(string what, string timeKey, string enableKey, Func<Timing, IEnumerator> measure, float wantAt05, float wantSwitchedOff)
        {
            Timing full = new Timing(), half = new Timing(), off = new Timing();
            Set(enableKey, true);
            Set(timeKey, 1f);
            yield return measure(full);
            Set(timeKey, 0.5f);
            yield return measure(half);
            Set(enableKey, false);
            yield return measure(off);
            RestoreSettings();
            Note($"{what} measured", $"at 1.0: {full}; at 0.5: {half}; at 0.5 switched off: {off}");
            if (full.Seconds <= 0f || half.Seconds <= 0f)
            {
                if (Mode == "bbh") NotAssessed($"{what}: measurable", $"1.0 -> {full}, 0.5 -> {half}");
                else Check(false, $"{what}: measurable", $"1.0 -> {full}, 0.5 -> {half}");
                yield break;
            }
            float ratio = half.Seconds / full.Seconds;
            Check(Mathf.Abs(ratio - wantAt05) <= 0.08f, $"{what}: time at 0.5 against 1.0",
                $"{F(half.Seconds)} s / {F(full.Seconds)} s = {F(ratio)}, want {F(wantAt05)}");
            if (off.Seconds <= 0f) Check(false, $"{what}: switched off", "not measurable");
            else Check(Mathf.Abs(off.Seconds / full.Seconds - wantSwitchedOff) <= 0.08f, $"{what}: with '{enableKey}' off it is vanilla's time",
                $"{F(off.Seconds)} s / {F(full.Seconds)} s = {F(off.Seconds / full.Seconds)}, want {F(wantSwitchedOff)}");
        }

        IEnumerator PhaseRanged()
        {
            yield return Reset();
            yield return Ratio("crossbow reload", "Crossbow Reload Time", "Crossbow Reload Enabled", TimeReload, 0.5f, 1f);
            yield return Reset();
            yield return Ratio("bow draw", "Bow Draw Time", "Bow Draw Enabled", TimeDraw, 0.5f, 1f);

            Timing d = new Timing();
            yield return TimeDraw(d);
            float vanilla = Shared("Bow").m_attack.m_drawDurationMin;
            Check(d.Seconds > 0 && Mathf.Abs(d.Seconds - vanilla * 0.5f) <= 0.12f, "bow draw at the default settings, in seconds",
                $"{F(d.Seconds)} s; vanilla at skill 0 is {F(vanilla)} s, so want {F(vanilla * 0.5f)} s");
            Check(d.AnimPercent >= 0.95f, "bow draw: the draw animation reaches full with the bow", $"drawpercent {F(d.AnimPercent)} when the bow was full");

            // the fishing rod also "draws"; it is not a bow and must keep its time
            yield return Reset();
            Timing rodFull = new Timing(), rodHalf = new Timing();
            Set("Bow Draw Time", 1f);
            yield return TimeRodDraw(rodFull);
            Set("Bow Draw Time", 0.5f);
            yield return TimeRodDraw(rodHalf);
            RestoreSettings();
            if (rodFull.Seconds <= 0f || rodHalf.Seconds <= 0f)
                NotAssessed("the bow draw setting leaves the fishing rod alone", $"the rod could not be drawn here (1.0 -> {rodFull}, 0.5 -> {rodHalf})");
            else
                Check(Mathf.Abs(rodHalf.Seconds / rodFull.Seconds - 1f) <= 0.08f, "the bow draw setting leaves the fishing rod alone",
                    $"{F(rodHalf.Seconds)} s at 0.5 / {F(rodFull.Seconds)} s at 1.0 = {F(rodHalf.Seconds / rodFull.Seconds)}, want 1");

            // the grappling hook and the lightning staff reload too; only crossbows are meant to be faster
            yield return Reset();
            foreach (string name in new[] { "GrapplingHook", "StaffLightning" })
            {
                var item = Give(name);
                Set("Crossbow Reload Time", 0.5f);
                float half = item.GetWeaponLoadingTime();
                Set("Crossbow Reload Time", 1f);
                float full = item.GetWeaponLoadingTime();
                RestoreSettings();
                Check(full > 0f && Mathf.Abs(half - full) < 0.001f, $"the crossbow reload setting leaves {name} alone", $"{F(half)} s at 0.5, {F(full)} s at 1.0");
            }

            // a pair never forms with ranged weapons
            yield return Reset();
            yield return Reset();
            var sword = Give("SwordBronze");
            var xbow = Give("CrossbowArbalest");
            yield return Equip(xbow, sword);
            CheckHands("a sword after a crossbow replaces it (no ranged dual wield)", sword, null, xbow);
        }

        // ------------------------------------------------------------------------------------------ V: looks

        static string JointOf(GameObject model) => model == null ? "none" : model.transform.parent != null ? model.transform.parent.name : "(no parent)";

        IEnumerator PhaseVisuals()
        {
            var sets = new (string label, string right, string left, string grip)[]
            {
                ("sword_axe", "SwordBronze", "AxeBronze", null),
                ("battleaxe_greatsword", "Battleaxe", "THSwordKrom", null),
                ("atgeir_sledge", "AtgeirBronze", "SledgeIron", null),
                ("knives", "KnifeCopper", "KnifeFlint", null),
                ("greatsword_shield", "THSwordKrom", "ShieldWood", "1"),
                ("axe_bomb", "AxeBronze", "BombOoze", null),
            };
            foreach (var (label, right, left, grip) in sets)
            {
                yield return Reset();
                var r = Give(right);
                var l = Give(left, left.StartsWith("Bomb") ? 5 : 1);
                if (grip != null) r.m_customData["stabby.grip"] = grip;
                yield return Equip(r, l);
                if (!InHands(r, l)) { Check(false, $"visuals {label}: set-up", HandsText(P)); continue; }
                yield return Sec(0.8f);
                yield return Shot($"hands_{label}_front", 0f);
                yield return Shot($"hands_{label}_back", 180f);
                yield return Shot($"hands_{label}_side", 90f);

                yield return PressButton("Hide");
                yield return Sec(1.5f);
                VisEquipment v = P.m_visEquipment;
                GameObject rm = v.m_rightBackItemInstance, lm = v.m_leftBackItemInstance;
                Check(rm != null && lm != null, $"stowed {label}: both are drawn on the character's back", $"right on {JointOf(rm)}, left on {JointOf(lm)}");
                if (rm != null && lm != null)
                    Check(rm.transform.parent != lm.transform.parent && !JointOf(rm).EndsWith("_stabbyLeft", StringComparison.Ordinal),
                        $"stowed {label}: the two do not share one back joint",
                        $"right on {JointOf(rm)}, left on {JointOf(lm)}, {F(Vector3.Distance(rm.transform.position, lm.transform.position))} m apart");
                // knives hang on the hip: the off-side one must hang as far out on its side as the main one does on the other
                if (label == "knives" && rm != null && lm != null)
                {
                    Vector3 Middle(Component c)
                    {
                        var meshes = c.transform.GetComponentsInChildren<MeshRenderer>();
                        Bounds bounds = meshes[0].bounds;
                        foreach (var mesh in meshes) bounds.Encapsulate(mesh.bounds);
                        return P.transform.InverseTransformPoint(bounds.center);
                    }
                    Vector3 rc = Middle(rm.transform), lc = Middle(lm.transform);
                    // the standing pose turns the hips, and the mod mirrors across the hips: compare how far out from the
                    // body's upright axis each hangs and how high, not x and z one for one
                    float rOut = new Vector2(rc.x, rc.z).magnitude, lOut = new Vector2(lc.x, lc.z).magnitude;
                    Check(rc.x * lc.x < 0f && Mathf.Abs(lOut - rOut) < 0.04f && Mathf.Abs(lc.y - rc.y) < 0.04f,
                        "stowed knives: the off-side knife hangs on the other hip as far out and as high as the main one",
                        $"right {F(rOut)} m out at {F(rc.y)} m (x {F(rc.x)}), left {F(lOut)} m out at {F(lc.y)} m (x {F(lc.x)})");
                }
                yield return Shot($"back_{label}_leftquarter", 225f, 2.5f);
                yield return Shot($"back_{label}_behind", 180f, 2.5f);
                yield return Shot($"back_{label}_quarter", 135f, 2.5f);
                yield return PressButton("Hide");
                yield return Sec(0.8f);
            }
            yield return Reset();
            Note("screenshots", $"{shots} captured so far in img/; they must be LOOKED AT: no check here judges how they look");
        }

        // ------------------------------------------------------------------------------------------ L: relog

        const string TestId = "stabbytest.id";

        static ItemDrop.ItemData ById(string id) =>
            P.GetInventory().GetAllItems().FirstOrDefault(i => i.m_customData.TryGetValue(TestId, out string v) && v == id);

        IEnumerator PhaseRelog()
        {
            // "leftFirst": the off-hand item is earlier in the inventory, so the game re-equips it first on load
            var cases = new (string label, string right, string left, string grip, bool leftFirst)[]
            {
                ("sword+axe, right loads first", "SwordBronze", "AxeBronze", null, false),
                ("battleaxe+greatsword, left loads first", "Battleaxe", "THSwordKrom", null, true),
                ("same weapon twice, left loads first", "AxeIron", "AxeIron", null, true),
                ("axe+bomb", "AxeBronze", "BombOoze", null, true),
                ("one-handed greatsword+shield, shield loads first", "THSwordKrom", "ShieldWood", "1", true),
                ("sword held in two hands", "SwordBronze", null, "2", false),
            };
            foreach (var (label, right, left, grip, leftFirst) in cases)
            {
                if (!inWorld) { NotAssessed($"relog {label}", "not in a world after an earlier relog"); continue; }
                yield return Reset();
                ItemDrop.ItemData r = null, l = null;
                if (left != null && leftFirst) l = Give(left, left.StartsWith("Bomb") ? 5 : 1);
                r = Give(right);
                if (left != null && !leftFirst) l = Give(left, left.StartsWith("Bomb") ? 5 : 1);
                r.m_customData[TestId] = "R";
                if (l != null) l.m_customData[TestId] = "L";
                if (grip != null) r.m_customData["stabby.grip"] = grip;
                if (l != null) yield return Equip(r, l); else yield return Equip(r);
                if (!InHands(r, l)) { Check(false, $"relog {label}: set-up", HandsText(P)); continue; }
                int statei = Statei;

                yield return Relog();
                if (!inWorld) { Check(false, $"relog {label}", "did not get back into the world"); continue; }
                yield return FindSpot();
                yield return Sec(1f);
                InvariantCheck("after relog");
                var r2 = ById("R");
                var l2 = left != null ? ById("L") : null;
                Check(r2 != null && (left == null || l2 != null), $"relog {label}: both items still in the inventory", $"right {(r2 != null)}, left {(left == null || l2 != null)}");
                if (r2 == null) continue;
                Check(P.m_rightItem == r2 && P.m_leftItem == l2 && r2.m_equipped && (l2 == null || l2.m_equipped),
                    $"relog {label}: same hands, still equipped",
                    $"{HandsText(P)}; right flagged {r2.m_equipped}, left flagged {(l2 != null ? l2.m_equipped.ToString() : "-")}; " +
                    $"right is {(P.m_rightItem == r2 ? "the right one" : P.m_rightItem == l2 ? "the LEFT one" : "something else")}");
                Check(Statei == statei, $"relog {label}: same pose", $"{State(statei)} before, {State(Statei)} after");
                if (grip != null) Check(Grip(r2) == grip, $"relog {label}: grip saved with the item", $"grip {Grip(r2)}, want {grip}");
            }
        }

        // ------------------------------------------------------------------------------------------ D: death

        IEnumerator PhaseDeath()
        {
            yield return Reset();
            var sword = Give("SwordBronze");
            var axe = Give("AxeBronze");
            yield return Equip(sword, axe);
            if (!InHands(sword, axe)) { Check(false, "death: set-up", HandsText(P)); yield break; }
            sword.m_customData["stabbytest.id"] = "R";
            axe.m_customData["stabbytest.id"] = "L";

            Player old = P;
            var graves = new HashSet<TombStone>(UnityEngine.Object.FindObjectsOfType<TombStone>());
            old.SetGodMode(false);
            old.SetGhostMode(false);
            var hit = new HitData();
            hit.m_damage.m_damage = 1e7f;
            hit.m_point = old.GetCenterPoint();
            old.Damage(hit);
            yield return WaitFor(() => old == null || old.IsDead(), 10f);
            Check(waitOk, "death: the test character died", "dead " + waitOk);
            if (!waitOk) { Settle(); yield break; }
            yield return Sec(1f);

            TombStone grave = UnityEngine.Object.FindObjectsOfType<TombStone>().FirstOrDefault(g => !graves.Contains(g));
            if (grave == null) NotAssessed("death: items in the grave", "no new tombstone found");
            else
            {
                var items = grave.GetComponent<Container>().GetInventory().GetAllItems();
                var flagged = items.Where(i => i.m_equipped).ToList();
                var names = items.Select(Name).ToList();
                Check(names.Contains("SwordBronze") && names.Contains("AxeBronze") && flagged.Count == 0,
                    "death: both weapons are in the grave and neither is still flagged equipped",
                    $"grave holds {string.Join(", ", names)}; flagged equipped: {flagged.Count} of {items.Count}");
            }

            drive = false;
            yield return WaitFor(() => Player.m_localPlayer != null && Player.m_localPlayer != old && !Player.m_localPlayer.IsDead() && PlayerReady(), 90f);
            if (!waitOk) { Check(false, "death: respawn", "no new player within 90 s"); yield break; }
            yield return Sec(5f);
            Settle();
            InvariantCheck("after respawn");
            Check(P.m_rightItem == null && P.m_leftItem == null && P.m_hiddenRightItem == null && P.m_hiddenLeftItem == null,
                "death: the new character's hands are empty", HandsText(P));

            // the weapons can be taken back and paired again
            if (grave != null)
            {
                Inventory inv = grave.GetComponent<Container>().GetInventory();
                P.GetInventory().MoveAll(inv);
                var r = ById("R");
                var l = ById("L");
                if (r == null || l == null) NotAssessed("death: weapons equip again from the grave", "could not take them out of the grave");
                else
                {
                    yield return Equip(r, l);
                    CheckHands("death: the weapons from the grave pair up again", r, l);
                }
            }
        }
    }
}
