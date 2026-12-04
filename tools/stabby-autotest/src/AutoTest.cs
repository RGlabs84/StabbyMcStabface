// StabbyAutoTest: drives the real Valheim CLIENT unattended through StabbyMcStabface's in-game checks. Inert unless
// STABBY_AUTOTEST_OUT is set. Modelled on ThunderFeet's tools/thunderfeet-autotest (itself from Runic, Better Continents
// and DwarvenDefender). Facts: libs-Tools/VALHEIM-CLIENT-TEST-DRIVER-FACTS.md.
//
// Verdicts: PASS, FAIL or NOT ASSESSED (never a silent pass); INFO lines are measurements, not checks.
// Modes (STABBY_AUTOTEST_MODE): sp, control, bbh, dualwielder, mp-live, mp-noserver, mp-noclient (Modes.cs).
// Checks whose name starts with [Dx.y] are evidence for that claim of DESIGN.md (PhasesClaims*.cs).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace StabbyAutoTest
{
    [BepInPlugin("wubarrk.stabbyautotest", "Stabby AutoTest", "0.1.0")]
    // soft: the driver must also load without the mod (control, mp-noclient), and after it when it is there
    [BepInDependency(ModGuid, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(DualWielderGuid, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(BbhGuid, BepInDependency.DependencyFlags.SoftDependency)]
    public partial class AutoTest : BaseUnityPlugin
    {
        internal const string ModGuid = "wubarrk.stabbymcstabface";
        internal const string DualWielderGuid = "RustyMods.DualWielder";
        internal const string BbhGuid = "Azumatt.BowsBeforeHoes";

        internal static string Out, Img, Mode;
        internal static ManualLogSource L;
        internal static AutoTest Self;
        internal static Harmony H;
        static readonly CultureInfo IC = CultureInfo.InvariantCulture;

        static readonly List<string> results = new List<string>();
        static int pass, fail, na, info;
        static string phase = "-";
        static bool finished;
        static float timeoutSeconds = 1800f;
        static DateTime startedUtc;
        static Coroutine mainRoutine;

        void Awake()
        {
            Out = Environment.GetEnvironmentVariable("STABBY_AUTOTEST_OUT");
            L = Logger;
            if (string.IsNullOrEmpty(Out))
            {
                Logger.LogInfo("StabbyAutoTest is inert: STABBY_AUTOTEST_OUT is not set.");
                return;
            }
            Self = this;
            Mode = Environment.GetEnvironmentVariable("STABBY_AUTOTEST_MODE");
            if (string.IsNullOrEmpty(Mode)) Mode = "sp";
            startedUtc = DateTime.UtcNow;
            Img = Path.Combine(Out, "img");
            Directory.CreateDirectory(Out);
            Directory.CreateDirectory(Img);
            if (float.TryParse(Environment.GetEnvironmentVariable("STABBY_AUTOTEST_TIMEOUT") ?? "", NumberStyles.Float, IC, out float t) && t > 60f)
                timeoutSeconds = t;

            // Windows has no throwaway HOME: the saves go to a folder of the test's own, or the driver does not run at all,
            // so it can never write its character and world into the user's real save folder. -savedir is server-only.
            string saveDir = Environment.GetEnvironmentVariable("STABBY_AUTOTEST_SAVEDIR");
            if (!string.IsNullOrEmpty(saveDir))
            {
                Directory.CreateDirectory(saveDir);
                Utils.SetSaveDataPath(saveDir);
                Log("saves go to " + saveDir);
            }
            else if (Environment.OSVersion.Platform == PlatformID.Win32NT)
            {
                Logger.LogError("StabbyAutoTest: STABBY_AUTOTEST_SAVEDIR is not set on Windows; refusing to run against the real saves");
                File.WriteAllText(Path.Combine(Out, "done.txt"), "SETUP ERROR - STABBY_AUTOTEST_SAVEDIR not set\n");
                Application.Quit();
                return;
            }

            ErrorWatch.Install();
            H = new Harmony("wubarrk.stabbyautotest");
            InstallRig();

            // Last resort if the main thread itself hangs: a plain thread kills the process (the launcher kills too).
            var backstop = new System.Threading.Thread(() =>
            {
                System.Threading.Thread.Sleep(TimeSpan.FromSeconds(timeoutSeconds + 120f));
                try { File.AppendAllText(Path.Combine(Out, "driver.log"), "backstop: the game did not quit in time; killing it\n"); } catch { }
                System.Diagnostics.Process.GetCurrentProcess().Kill();
            }) { IsBackground = true, Name = "StabbyAutoTest backstop" };
            backstop.Start();

            // Nothing that touches the engine runs here (DDPlaytest: setting engine state from Awake crashed the
            // graphics thread). Main waits for FejdStartup first.
            mainRoutine = StartCoroutine(Main());
            StartCoroutine(Watchdog());
        }

        // ------------------------------------------------------------------------------------------ logging and results

        static string T => Time.realtimeSinceStartup.ToString("0.0", IC).PadLeft(7);

        internal static void Log(string s)
        {
            L.LogInfo(s);
            try { File.AppendAllText(Path.Combine(Out, "driver.log"), $"[{T}] {s}\n"); } catch { }
        }

        internal static void Result(string verdict, string name, string detail)
        {
            switch (verdict)
            {
                case "PASS": pass++; break;
                case "FAIL": fail++; break;
                case "NOT ASSESSED": na++; break;
                default: info++; break;
            }
            detail = (detail ?? "").Replace("\r", " ").Replace("\n", " | ").Replace("\t", " ");
            string line = $"{verdict}\t{phase}\t{name}\t{detail}";
            results.Add(line);
            Log("RESULT " + line);
            try
            {
                File.WriteAllText(Path.Combine(Out, "results.tsv"), "verdict\tphase\tcheck\tdetail\n" + string.Join("\n", results) + "\n");
                File.WriteAllText(Path.Combine(Out, "results.txt"), Summary() + "\n\n" + string.Join("\n", results.Select(Pretty)) + "\n");
            }
            catch { }
        }

        static string Pretty(string tsv)
        {
            var c = tsv.Split('\t');
            return c.Length < 4 ? tsv : $"{c[0],-4}  {c[1]}  {c[2]}: {c[3]}";
        }

        static string Summary() =>
            $"StabbyAutoTest[{Mode}]: {pass} PASS, {fail} FAIL, {na} NOT ASSESSED of {pass + fail + na} checks; {info} info lines (phase {phase}, {(DateTime.UtcNow - startedUtc).TotalSeconds:0} s)";

        internal static void Check(bool ok, string name, string detail) => Result(ok ? "PASS" : "FAIL", name, detail);
        internal static void NotAssessed(string name, string reason) => Result("NOT ASSESSED", name, reason);
        internal static void Note(string name, string detail) => Result("INFO", name, detail);

        static void Patch(Type type, string method, Type[] args = null, string prefix = null, string postfix = null, string finalizer = null,
            int postfixPriority = -1)
        {
            try
            {
                MethodInfo target = args != null ? AccessTools.Method(type, method, args) : AccessTools.Method(type, method);
                if (target == null) { patchFailures.Add($"{type.Name}.{method} not found"); Log($"patch: {type.Name}.{method} not found"); return; }
                HarmonyMethod post = postfix != null ? new HarmonyMethod(typeof(AutoTest), postfix) : null;
                if (post != null && postfixPriority >= 0) post.priority = postfixPriority;
                H.Patch(target,
                    prefix: prefix != null ? new HarmonyMethod(typeof(AutoTest), prefix) : null,
                    postfix: post,
                    finalizer: finalizer != null ? new HarmonyMethod(typeof(AutoTest), finalizer) : null);
            }
            catch (Exception e)
            {
                patchFailures.Add($"{type.Name}.{method}: {e.Message}");
                Log($"patch {type.Name}.{method} failed: {e}");
            }
        }

        static readonly List<string> patchFailures = new List<string>();

        // ------------------------------------------------------------------------------------------ coroutine helpers

        /// <summary>Set by <see cref="WaitFor"/>: did the condition come true before the timeout?</summary>
        static bool waitOk;

        static IEnumerator WaitFor(Func<bool> cond, float timeout)
        {
            float start = Time.realtimeSinceStartup;
            while (true)
            {
                bool ok = false;
                try { ok = cond(); } catch { }
                if (ok) { waitOk = true; yield break; }
                if (Time.realtimeSinceStartup - start > timeout) { waitOk = false; yield break; }
                yield return null;
            }
        }

        static IEnumerator Sec(float s) { yield return new WaitForSecondsRealtime(s); }

        /// <summary>Runs nested IEnumerators on one Unity coroutine, catching an exception at any depth, so a throwing check
        /// ends its phase with a FAIL line instead of killing the run.</summary>
        static IEnumerator Flat(IEnumerator inner, string what)
        {
            var stack = new Stack<IEnumerator>();
            stack.Push(inner);
            while (stack.Count > 0)
            {
                if (finished) yield break;   // the watchdog is quitting
                object current = null;
                bool more;
                try
                {
                    more = stack.Peek().MoveNext();
                    if (more) current = stack.Peek().Current;
                }
                catch (Exception e)
                {
                    Result("FAIL", what + " threw", e.ToString());
                    yield break;
                }
                if (!more) { stack.Pop(); continue; }
                if (current is IEnumerator nested) { stack.Push(nested); continue; }
                yield return current;
            }
        }

        /// <summary>One phase: its own name on every result line, run in Flat, then the hand invariant and the error lines
        /// the game logged during it.</summary>
        IEnumerator RunPhase(string name, string title, Func<IEnumerator> body)
        {
            phase = name;
            Log($"==== phase {name}: {title}");
            int mark = ErrorWatch.Mark();
            float t0 = Time.realtimeSinceStartup;
            InvariantBegin();
            IEnumerator e = null;
            try { e = body(); }
            catch (Exception ex) { Result("FAIL", "phase setup", ex.ToString()); }
            if (e != null) yield return StartCoroutine(Flat(e, "phase " + name));
            ReleaseInputs();
            RestoreLanguage();     // phase Z switches languages; never leave a later phase in German
            if (ZNetScene.instance != null) RemoveTarget();
            InvariantReport();
            ReportErrors(mark, "log during phase " + name);
            Log($"==== phase {name} done in {Time.realtimeSinceStartup - t0:0.0} s");
        }

        static void ReportErrors(int mark, string label)
        {
            List<string> lines = ErrorWatch.Since(mark);
            List<string> mine = lines.Where(ErrorWatch.MentionsMod).ToList();
            if (mine.Count > 0)
                Result("FAIL", label, $"{mine.Count} StabbyMcStabface error/exception line(s) of {lines.Count}: " + string.Join(" || ", mine.Take(4).Select(Short)));
            else if (lines.Count > 0)
                Result("INFO", label, $"no StabbyMcStabface errors; {lines.Count} other error line(s): " + string.Join(" || ", lines.Take(3).Select(Short)));
            else
                Result("PASS", label, "0 error or exception lines");
        }

        static string Short(string s) => s.Length > 400 ? s.Substring(0, 400) + "..." : s;

        // ------------------------------------------------------------------------------------------ main

        static bool inWorld;

        IEnumerator Main()
        {
            Log($"StabbyAutoTest mode {Mode}: results in {Out}; overall timeout {timeoutSeconds:0} s");
            yield return WaitFor(() => FejdStartup.instance != null, 300f);
            if (!waitOk)
            {
                Result("FAIL", "main menu", "FejdStartup never appeared within 300 s");
                yield return Quit();
                yield break;
            }
            StartCoroutine(Mute());
            yield return new WaitForSecondsRealtime(5f);
            if (patchFailures.Count > 0) Result("FAIL", "test driver patches", string.Join("; ", patchFailures));

            yield return StartCoroutine(Flat(RunMode(), "mode " + Mode));

            phase = "end";
            ReportErrors(0, "log over the whole run");
            yield return Quit();
        }

        static void WriteDone(string why)
        {
            try { File.WriteAllText(Path.Combine(Out, "done.txt"), Summary() + (why != null ? " - " + why : "") + "\n"); } catch { }
            Log("DONE " + Summary() + (why != null ? " - " + why : ""));
        }

        /// <summary>Results final, then leave cleanly: Logout (saves, back to the menu; a joined client ends its Steam
        /// session), Application.Quit, and Kill if the game is still up 30 s later.</summary>
        IEnumerator Quit(string why = null)
        {
            if (finished) yield break;
            finished = true;
            WriteDone(why);
            if (Game.instance != null && ZNet.instance != null)
            {
                Log("logging out");
                try { Game.instance.Logout(true, true); } catch (Exception e) { Log("logout threw: " + e.Message); }
                float t0 = Time.realtimeSinceStartup;
                while (ZNet.instance != null && Time.realtimeSinceStartup - t0 < 60f) yield return new WaitForSecondsRealtime(0.5f);
                yield return new WaitForSecondsRealtime(2f);
            }
            Log("Application.Quit");
            Application.Quit();
            yield return new WaitForSecondsRealtime(30f);
            Log("still running 30 s after Quit: killing the process");
            System.Diagnostics.Process.GetCurrentProcess().Kill();
        }

        IEnumerator Watchdog()
        {
            while (!finished)
            {
                if ((DateTime.UtcNow - startedUtc).TotalSeconds > timeoutSeconds)
                {
                    Result("FAIL", "overall timeout", $"still running after {timeoutSeconds:0} s (in phase {phase}); quitting");
                    if (mainRoutine != null) StopCoroutine(mainRoutine);
                    yield return Quit("overall timeout");
                    yield break;
                }
                yield return new WaitForSecondsRealtime(1f);
            }
        }

        IEnumerator Mute()
        {
            while (true)
            {
                AudioListener.volume = 0f;
                yield return new WaitForSecondsRealtime(0.5f);
            }
        }

        // ------------------------------------------------------------------------------------------ screenshots

        static MethodInfo captureMethod;
        static int shots;

        /// <summary>A PNG of the window in &lt;out&gt;/img, HUD hidden. ScreenCapture through reflection:
        /// UnityEngine.ScreenCaptureModule is not in libs-Tools (DDPlaytest).</summary>
        static IEnumerator Capture(string name, bool keepHud = false)
        {
            bool hid = false;
            if (!keepHud && Hud.instance != null && !Hud.instance.m_userHidden) { Hud.instance.m_userHidden = true; hid = true; }
            yield return new WaitForSecondsRealtime(0.3f);
            string path = Path.Combine(Img, name + ".png");
            try
            {
                if (captureMethod == null)
                {
                    Type sc = Type.GetType("UnityEngine.ScreenCapture, UnityEngine.ScreenCaptureModule");
                    captureMethod = sc?.GetMethod("CaptureScreenshot", new[] { typeof(string) });
                }
                if (captureMethod == null) Log("screenshot: ScreenCapture not found");
                else { captureMethod.Invoke(null, new object[] { path }); shots++; }
            }
            catch (Exception e) { Log("screenshot failed: " + e.Message); }
            yield return new WaitForSecondsRealtime(0.5f);
            if (hid && Hud.instance != null) Hud.instance.m_userHidden = false;
            Log("screenshot " + path + (File.Exists(path) ? "" : " (not written yet)"));
        }

        /// <summary>
        /// A shot of the player from a chosen side. The game's camera component is switched off for the moment of the shot,
        /// so the camera can stand in front of the player (which the game's own camera never does).
        /// <paramref name="yaw"/> is measured from the player's facing: 0 = from the front, 180 = from behind.
        /// </summary>
        static IEnumerator Shot(string name, float yaw, float distance = 2.9f)
        {
            Player p = Player.m_localPlayer;
            GameCamera cam = GameCamera.instance;
            if (p == null || cam == null) { Log($"shot {name}: no player or camera"); yield break; }
            cam.enabled = false;
            Vector3 centre = p.transform.position + Vector3.up * 1.0f;
            Vector3 dir = Quaternion.Euler(0f, yaw, 0f) * p.transform.forward;
            cam.transform.position = centre + dir * distance + Vector3.up * 0.4f;
            cam.transform.rotation = Quaternion.LookRotation(centre - cam.transform.position);
            p.SetVisible(true);
            yield return Capture(name);
            cam.enabled = true;
        }
    }

    /// <summary>Every error, fatal, and exception line any BepInEx log source (Unity's included) writes while the driver
    /// runs.</summary>
    internal sealed class ErrorWatch : ILogListener
    {
        static readonly List<string> lines = new List<string>();
        static bool installed;

        internal static void Install()
        {
            if (installed) return;
            installed = true;
            BepInEx.Logging.Logger.Listeners.Add(new ErrorWatch());
        }

        internal static int Mark() { lock (lines) return lines.Count; }
        internal static List<string> Since(int mark) { lock (lines) return lines.Skip(mark).ToList(); }

        internal static bool IsBad(LogLevel level, string text)
        {
            if ((level & (LogLevel.Error | LogLevel.Fatal)) != 0) return true;
            return text.IndexOf("Exception", StringComparison.Ordinal) >= 0 || text.IndexOf("Feature Lost", StringComparison.Ordinal) >= 0;
        }

        internal static bool MentionsMod(string line) =>
            line.IndexOf("StabbyMcStabface", StringComparison.OrdinalIgnoreCase) >= 0 && line.IndexOf("StabbyAutoTest", StringComparison.Ordinal) < 0;

        public void LogEvent(object sender, LogEventArgs e)
        {
            try
            {
                string text = e.Data?.ToString() ?? "";
                if (!IsBad(e.Level, text)) return;
                string src = e.Source?.SourceName ?? "?";
                if (src == "Stabby AutoTest" && (e.Level & (LogLevel.Error | LogLevel.Fatal)) == 0) return;   // our own RESULT lines quote exceptions
                string line = $"[{e.Level}:{src}] {text}";
                lock (lines) lines.Add(line);
                if (AutoTest.Out != null)
                    File.AppendAllText(Path.Combine(AutoTest.Out, "errors.log"), line + "\n");
            }
            catch { }
        }

        public void Dispose() { }
    }
}
