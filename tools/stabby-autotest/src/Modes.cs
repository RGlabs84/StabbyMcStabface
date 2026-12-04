// What each run mode does.
//   sp           single player with Stabby: every phase (letters selectable with STABBY_AUTOTEST_ONLY).
//   control      no Stabby: the same game and driver, to compare error lines.
//   dualwielder  with RustyMods DualWielder: Stabby must stand down; its version check and config sync stay on
//                (also shown by joining a test server, when the runner could start one).
//   bbh          with BowsBeforeHoes: the bow part off, the crossbow part still on.
//   mp-live      client + dedicated server, both with Stabby: server values, a rule turned off while connected.
//   mp-noserver  client with Stabby, server without: logged out with ServerSync's message.
//   mp-noclient  client without Stabby, server with: refused.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;

namespace StabbyAutoTest
{
    public partial class AutoTest
    {
        IEnumerator RunMode()
        {
            switch (Mode)
            {
                case "sp": return ModeSinglePlayer();
                case "control": return ModeControl();
                case "dualwielder": return ModeDualWielder();
                case "bbh": return ModeBowsBeforeHoes();
                case "mp-live": return ModeLive();
                case "mp-noserver": return ModeNoServer();
                case "mp-noclient": return ModeNoClient();
                default: return ModeUnknown();
            }
        }

        IEnumerator ModeUnknown()
        {
            Result("FAIL", "mode", "unknown mode " + Mode);
            yield break;
        }

        /// <summary>BepInEx's own log file: the lines written before the driver was listening are there too.</summary>
        static List<string> BepLog()
        {
            var lines = new List<string>();
            try
            {
                using (var fs = new FileStream(Path.Combine(Paths.BepInExRootPath, "LogOutput.log"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var sr = new StreamReader(fs))
                {
                    string line;
                    while ((line = sr.ReadLine()) != null) lines.Add(line);
                }
            }
            catch (Exception e) { Log("could not read LogOutput.log: " + e.Message); }
            return lines;
        }

        // ------------------------------------------------------------------------------------------ sp

        IEnumerator ModeSinglePlayer()
        {
            yield return RunPhase("A", "boot", PhaseBoot);
            if (!Chainloader.PluginInfos.ContainsKey(ModGuid)) yield break;
            yield return RunPhase("W", "into a single-player world", EnterWorld);
            if (inWorld) yield return RunPhase("W2", "a clear spot", FindSpot);

            var phases = new (string id, string title, Func<IEnumerator> body)[]
            {
                ("K", "donor baselines: the vanilla weapons themselves", PhaseBaseline),
                ("E", "equipping: pair classes, replacements, exclusions", PhaseEquip),
                ("T", "throwables in the off hand", PhaseThrowables),
                ("M", "eating: the off hand does not attack", PhaseEating),
                ("C", "dual combos: hands, numbers, hits", PhaseDual),
                ("G", "grip key per family", PhaseGrips),
                ("P", "spear and atgeir: which end leads", PhaseSpearEnds),
                ("H", "swap key, promotion, stow and draw, tools", PhaseHandsKeys),
                ("R", "rules changed while holding things", PhaseRules),
                ("B", "doors and chests with a build tool out", PhaseBuildUse),
                ("F", "crossbow reload and bow draw", PhaseRanged),
                ("V", "screenshots and back joints", PhaseVisuals),
                // the design-claim cases (PhasesClaims*.cs): none leaves the world, so a failure cannot hide L or D
                ("N", "claims: which items count, which hand, refusals", PhaseClaimsEquip),
                ("J", "claims: grip and swap keys, rules during an attack", PhaseClaimsKeys),
                ("Q", "claims: spear pairs, moves kept in the main hand, penalties", PhaseClaimsCombat),
                ("S", "claims: radial menu, skill and reload, monsters", PhaseClaimsWorld),
                ("I", "claims: synced values and swing trails", PhaseClaimsSeen),
                ("Z", "9L: every message in every shipped language", PhaseLanguages),
                ("L", "relog", PhaseRelog),
                ("D", "death", PhaseDeath),
                // relogs of its own, last: a failure to come back cannot hide anything
                ("U", "claims: a character coming from DualWielder", PhaseUpgrade),
            };
            string only = Environment.GetEnvironmentVariable("STABBY_AUTOTEST_ONLY");
            foreach (var (id, title, body) in phases)
            {
                if (finished) yield break;
                phase = id;
                if (!string.IsNullOrEmpty(only) && only.IndexOf(id, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    NotAssessed(title, $"not selected (STABBY_AUTOTEST_ONLY={only})");
                    continue;
                }
                if (!inWorld || Player.m_localPlayer == null)
                {
                    NotAssessed(title, "not in a world");
                    continue;
                }
                yield return RunPhase(id, title, body);
            }
        }

        // ------------------------------------------------------------------------------------------ control

        IEnumerator ModeControl()
        {
            phase = "A";
            Check(!Chainloader.PluginInfos.ContainsKey(ModGuid), "control: StabbyMcStabface is not installed",
                Chainloader.PluginInfos.ContainsKey(ModGuid) ? "it IS loaded" : "not loaded");
            yield return RunPhase("W", "into a single-player world without the mod", EnterWorld);
            phase = "W";
            if (!inWorld) { NotAssessed("control", "no world"); yield break; }
            yield return Sec(30f);
            Note("control: error lines without the mod", $"{ErrorWatch.Since(0).Count} since the driver started");
        }

        // ------------------------------------------------------------------------------------------ DualWielder

        IEnumerator ModeDualWielder()
        {
            phase = "DW";
            yield return Sec(5f);
            bool dw = Chainloader.PluginInfos.ContainsKey(DualWielderGuid);
            if (!dw)
            {
                NotAssessed("stand-down beside DualWielder", "DualWielder did not load (see LogOutput.log)");
                yield break;
            }
            Check(Chainloader.PluginInfos.ContainsKey(ModGuid), "StabbyMcStabface loaded beside DualWielder", "");
            var said = BepLog().Where(l => l.Contains("stands down") && l.Contains("DualWielder")).ToList();
            Check(said.Count == 1, "one stand-down warning naming DualWielder", $"{said.Count} line(s): {string.Join(" || ", said.Take(2))}");
            var mine = PatchedBy(ModGuid);
            Check(mine.Count == 0, "no game method is patched by StabbyMcStabface", mine.Count == 0 ? "0 patched methods" : string.Join(", ", mine));
            var theirs = Chainloader.PluginInfos[DualWielderGuid];
            Note("DualWielder", theirs.Metadata.Version.ToString());
            yield return Flat(SyncStaysOn(), "[D12.1] version check and config sync patches");
            yield return Flat(JoinBesideDualWielder(), "[D12.1] join beside DualWielder");
        }

        /// <summary>Every Harmony patch whose method lives in the mod's own DLL, whoever applied it.</summary>
        static List<(string target, Type patchClass, string owner)> PatchesFromModDll()
        {
            var list = new List<(string, Type, string)>();
            Assembly mod = Chainloader.PluginInfos[ModGuid].Instance.GetType().Assembly;
            foreach (MethodBase m in Harmony.GetAllPatchedMethods())
            {
                var info = Harmony.GetPatchInfo(m);
                if (info == null) continue;
                foreach (var patch in info.Prefixes.Concat(info.Postfixes).Concat(info.Transpilers).Concat(info.Finalizers))
                    if (patch.PatchMethod.DeclaringType != null && patch.PatchMethod.DeclaringType.Assembly == mod)
                        list.Add((m.DeclaringType?.Name + "." + m.Name, patch.PatchMethod.DeclaringType, patch.owner));
            }
            return list;
        }

        IEnumerator SyncStaysOn()
        {
            var applied = PatchesFromModDll();
            bool InClass(Type t, string name) => t.FullName == name || (t.FullName ?? "").StartsWith(name + "+", StringComparison.Ordinal);
            var version = applied.Where(a => InClass(a.patchClass, "ServerSync.VersionCheck")).Select(a => a.target).Distinct().OrderBy(x => x).ToList();
            var config = applied.Where(a => InClass(a.patchClass, "ServerSync.ConfigSync")).Select(a => a.target).Distinct().OrderBy(x => x).ToList();
            var game = applied.Where(a => (a.patchClass.FullName ?? "").StartsWith("StabbyMcStabface.", StringComparison.Ordinal)).ToList();

            var needVersion = new[] { "ZNet.RPC_PeerInfo", "ZNet.OnNewConnection", "ZNet.Disconnect", "FejdStartup.ShowConnectError" };
            var needConfig = new[] { "ZNet.Awake", "ZNet.OnNewConnection", "ZNet.RPC_PeerInfo", "ZNet.Shutdown", "ZRpc.HandlePackage" };
            Check(needVersion.All(version.Contains), "[D12.1] the version check's patches are applied beside DualWielder",
                $"{needVersion.Count(version.Contains)} of {needVersion.Length}: {string.Join(", ", version)}");
            Check(needConfig.All(config.Contains), "[D12.1] the config sync's patches are applied beside DualWielder",
                $"{needConfig.Count(config.Contains)} of {needConfig.Length}: {string.Join(", ", config)}");
            Check(game.Count == 0, "[D12.1] none of Stabby's own game patches is applied, under any owner",
                game.Count == 0 ? $"0 of {applied.Count} patches from the mod's DLL" : string.Join(", ", game.Select(g => g.target)));
            var said = BepLog().Where(l => l.Contains("[sync]") && l.Contains("18 settings follow the server")).ToList();
            Check(said.Count == 1, "[D12.1] the config sync was set up: 18 settings follow the server", $"{said.Count} line(s): {string.Join(" || ", said.Take(2))}");
            yield break;
        }

        /// <summary>
        /// The behaviour itself: this client (Stabby standing down beside DualWielder) joins a test server that also has
        /// both. The runner checks the server log for the received version.
        /// </summary>
        IEnumerator JoinBesideDualWielder()
        {
            const string label = "[D12.1] beside DualWielder the client takes the server's values (config sync on)";
            if (Environment.GetEnvironmentVariable("STABBY_AUTOTEST_SERVER") != "1")
            {
                NotAssessed(label, "the runner has no test server for this mode");
                yield break;
            }
            var j = new JoinResult();
            yield return Join(j);
            if (!j.Spawned)
            {
                string why = $"never joined: status {j.Status}, message '{j.ErrorText}'";
                if (j.ErrorText.Contains("StabbyMcStabface")) Check(false, label, why);
                else NotAssessed(label, why);
                yield break;
            }
            yield return Sec(8f);
            Settle();
            // the runner wrote these two into the SERVER's cfg before it started
            yield return WaitFor(() => Mathf.Abs(Get<float>("Off Hand Damage") - 0.6f) < 0.001f, 30f);
            Check(waitOk && Mathf.Abs(Get<float>("Bow Draw Time") - 0.75f) < 0.001f, label,
                $"Off Hand Damage {F(Get<float>("Off Hand Damage"))} (server 0.6), Bow Draw Time {F(Get<float>("Bow Draw Time"))} (server 0.75)");
            var mine = PatchedBy(ModGuid);
            Check(mine.Count == 0, "[D12.1] still no game method patched by StabbyMcStabface once in a world", mine.Count == 0 ? "0 patched methods" : string.Join(", ", mine));
            drive = false;
        }

        // ------------------------------------------------------------------------------------------ BowsBeforeHoes

        IEnumerator ModeBowsBeforeHoes()
        {
            phase = "BBH";
            if (!Chainloader.PluginInfos.ContainsKey(BbhGuid))
            {
                NotAssessed("beside BowsBeforeHoes", "BowsBeforeHoes did not load (see LogOutput.log)");
                yield break;
            }
            yield return RunPhase("A", "boot", PhaseBoot);
            yield return RunPhase("W", "into a single-player world", EnterWorld);
            if (!inWorld) { phase = "BBH"; NotAssessed("beside BowsBeforeHoes", "no world"); yield break; }
            yield return RunPhase("W2", "a clear spot", FindSpot);
            yield return RunPhase("BBH", "bow part off, crossbow part on", PhaseWithBbh);
        }

        IEnumerator PhaseWithBbh()
        {
            yield return Reset();
            // the bow multiplier must change nothing; the crossbow's must still halve
            yield return Ratio("bow draw beside BowsBeforeHoes", "Bow Draw Time", "Bow Draw Enabled", TimeDraw, 1f, 1f);
            yield return Reset();
            yield return Ratio("crossbow reload beside BowsBeforeHoes", "Crossbow Reload Time", "Crossbow Reload Enabled", TimeReload, 0.5f, 1f);
            yield return Sec(3f);
            var said = BepLog().Where(l => l.Contains("[ranged]") && l.Contains("BowsBeforeHoes")).ToList();
            Check(said.Count == 1, "one log line saying the bow part is off", $"{said.Count} line(s): {string.Join(" || ", said.Take(2))}");
        }

        // ------------------------------------------------------------------------------------------ multiplayer

        static bool ConfigFileSays(string key, string value)
        {
            string path = ModConfig.ConfigFilePath;
            return File.Exists(path) && File.ReadAllLines(path).Any(l => l.Trim() == $"{key} = {value}");
        }

        IEnumerator ModeLive()
        {
            phase = "MP";
            var j = new JoinResult();
            yield return Join(j);
            Check(j.Spawned, "a client with Stabby joins a server with Stabby", $"spawned {j.Spawned}, status {j.Status} {j.ErrorText}");
            if (!j.Spawned)
            {
                yield return Capture("mp_live_refused", true);
                NotAssessed("server values and live rule change", "never joined");
                yield break;
            }
            yield return Sec(8f);
            Settle();
            yield return FindSpot();
            Check(!ZNet.instance.IsServer(), "this process is a client", "IsServer " + ZNet.instance.IsServer());

            // the runner wrote these two into the SERVER's cfg before it started
            yield return WaitFor(() => Mathf.Abs(Get<float>("Off Hand Damage") - 0.6f) < 0.001f, 30f);
            Check(waitOk && Mathf.Abs(Get<float>("Bow Draw Time") - 0.75f) < 0.001f, "the client uses the server's values",
                $"Off Hand Damage {F(Get<float>("Off Hand Damage"))} (server 0.6), Bow Draw Time {F(Get<float>("Bow Draw Time"))} (server 0.75)");
            Check(ConfigFileSays("Off Hand Damage", "0.8") && ConfigFileSays("Bow Draw Time", "0.5"), "the client's own cfg file is not rewritten",
                "own file still has the defaults 0.8 and 0.5: " + (ConfigFileSays("Off Hand Damage", "0.8") && ConfigFileSays("Bow Draw Time", "0.5")));

            InvariantBegin();
            yield return Reset_KeepSettings();
            var sword = Give("SwordBronze");
            var axe = Give("AxeBronze");
            yield return Equip(sword, axe);
            CheckHands("on the server: a pair forms", sword, axe);
            if (InHands(sword, axe)) yield return Flat(CheckSynced("[D8.2] as a client of a dedicated server, pair held", sword, axe, "AxeBerzerkr"), "[D8.2] synced values on the server");
            else NotAssessed("[D8.2] as a client of a dedicated server", "no pair formed");
            if (InHands(sword, axe))
            {
                yield return PressButton("Hide");
                yield return Sec(1.2f);
                ZDO zdo = P.m_nview.GetZDO();
                Check(zdo.GetInt(ZDOVars.s_leftBackItem) == Hash(axe) && zdo.GetInt(ZDOVars.s_rightBackItem) == Hash(sword) && zdo.GetInt(ZDOVars.s_leftItem) == 0,
                    "[D8.2] as a client of a dedicated server, stowed: the synced data holds both back items",
                    $"left back {zdo.GetInt(ZDOVars.s_leftBackItem)} (want {Hash(axe)}), right back {zdo.GetInt(ZDOVars.s_rightBackItem)} (want {Hash(sword)}); {HandsText(P)}");
                yield return PressButton("Hide");
                yield return Sec(1f);
            }
            var got = new List<SwingRec>();
            yield return Swings(false, 2, got);
            Check(got.Count >= 2 && got[1].Weapon == axe && Near(got[1].DamageMult, Shared("AxeBronze").m_attack.m_damageMultiplier * 0.6f),
                "on the server: the off-hand hit uses the server's 0.6", got.Count >= 2 ? got[1].ToString() : $"{got.Count} attacks");

            yield return Reset_KeepSettings();
            var battle = Give("Battleaxe");
            var great = Give("THSwordKrom");
            yield return Equip(battle, great);
            CheckHands("on the server: two two-handed weapons pair up", battle, great);
            File.WriteAllText(Path.Combine(Out, "toggle.request"), "Dual Wield Two Handed = false\n");
            Log("asked the runner to turn 'Dual Wield Two Handed' off in the server's cfg");
            yield return WaitFor(() => Get<bool>("Dual Wield Two Handed") == false, 60f);
            if (!waitOk)
            {
                Check(false, "a server-side change reaches the connected client", "the value did not change within 60 s");
            }
            else
            {
                Check(true, "a server-side change reaches the connected client", "'Dual Wield Two Handed' is now false");
                yield return Sec(1f);
                InvariantCheck("after the server turned it off");
                CheckHands("server turns the feature off: the left two-handed weapon goes back to the inventory", battle, null, great);
                yield return Equip(great);
                CheckHands("and it cannot be paired again", great, null, battle);
            }
            InvariantReport();

            ReleaseInputs();
            drive = false;
            Game.instance.Logout(true, true);
            yield return WaitFor(() => ZNet.instance == null && FejdStartup.instance != null, 120f);
            yield return Sec(3f);
            Check(Mathf.Abs(Get<float>("Off Hand Damage") - 0.8f) < 0.001f && Get<bool>("Dual Wield Two Handed"),
                "after leaving, the client's own values are back",
                $"Off Hand Damage {F(Get<float>("Off Hand Damage"))}, Dual Wield Two Handed {Get<bool>("Dual Wield Two Handed")}");
        }

        IEnumerator ModeNoServer()
        {
            phase = "MP";
            Check(Chainloader.PluginInfos.ContainsKey(ModGuid), "the client has Stabby", "");
            var j = new JoinResult();
            yield return Join(j);
            yield return Capture("mp_noserver_result", true);
            Check(!j.Spawned && j.ErrorText.Contains("StabbyMcStabface is not installed on the server"),
                "a client with Stabby is logged out of a server without it, with the reason",
                $"spawned {j.Spawned}, status {j.Status}, message '{j.ErrorText}'");
        }

        IEnumerator ModeNoClient()
        {
            phase = "MP";
            Check(!Chainloader.PluginInfos.ContainsKey(ModGuid), "the client does not have Stabby", "");
            var j = new JoinResult();
            yield return Join(j);
            yield return Capture("mp_noclient_result", true);
            // the vanilla client only learns "incompatible version"; the runner reads the server's log for the reason
            Check(!j.Spawned && j.Status == "ErrorVersion", "a client without Stabby is refused by a Stabby server",
                $"spawned {j.Spawned}, status {j.Status}, message '{j.ErrorText}'");
        }
    }
}
