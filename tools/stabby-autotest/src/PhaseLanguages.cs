// Phase Z (9L, 0.1.2): StabbyMcStabface's four messages in every shipped language, in the live game.
// The expected text is read from the repo's Translations/<Language>/stabbymcstabface.json (STABBY_AUTOTEST_TRANSLATIONS), so a
// wrong word in a file is the file's fault and a wrong word on screen is the code's. The language is switched the way the
// game's own settings do it (Localization.SetLanguage: clear, load the vanilla CSV, the mod's postfix adds English and then
// the language on top) and put back at the end, by RunPhase too if the phase dies half way.
// The runner adds a Swedish override (one key + one unknown key) and a broken French file before the game starts.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;

namespace StabbyAutoTest
{
    public partial class AutoTest
    {
        static readonly string[] Langs9L = { "English", "German", "French", "Spanish", "Portuguese_Brazilian", "Russian", "Polish", "Chinese", "Korean", "Japanese" };
        static readonly HashSet<string> ShotLangs = new HashSet<string> { "German", "Russian", "Polish", "Chinese", "Korean", "Japanese" };
        static readonly string[] Keys9L = { "stabby_grip_two", "stabby_grip_one", "stabby_refuse_two", "stabby_refuse_one" };

        /// <summary>Set while phase Z has the language switched; RunPhase puts it back whatever happened.</summary>
        static string languageToRestore;

        static void RestoreLanguage()
        {
            if (languageToRestore == null) return;
            try
            {
                if (Localization.instance.GetSelectedLanguage() != languageToRestore) Localization.instance.SetLanguage(languageToRestore);
                Log("language put back to " + languageToRestore);
            }
            catch (Exception e) { Log("language not put back: " + e.Message); }
            languageToRestore = null;
        }

        /// <summary>A flat {"key": "text"} file, as the repo writes it (json.dumps, indent 2, no ASCII escaping).</summary>
        static Dictionary<string, string> ReadFlatJson(string path)
        {
            var d = new Dictionary<string, string>();
            foreach (Match m in Regex.Matches(File.ReadAllText(path, Encoding.UTF8), "\"([A-Za-z0-9_]+)\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\""))
                d[m.Groups[1].Value] = Regex.Unescape(m.Groups[2].Value);
            return d;
        }

        static string ReadBepLog()
        {
            try
            {
                using (var fs = new FileStream(Path.Combine(BepInEx.Paths.BepInExRootPath, "LogOutput.log"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var r = new StreamReader(fs)) return r.ReadToEnd();
            }
            catch (Exception e) { Log("LogOutput.log not read: " + e.Message); return ""; }
        }

        IEnumerator PhaseLanguages()
        {
            Localization loc = Localization.instance;
            string original = loc.GetSelectedLanguage();
            KeyCode gripKey = Get<KeyCode>("Grip Toggle");

            // ---- the expected words, from the files the DLL embeds
            string dir = Environment.GetEnvironmentVariable("STABBY_AUTOTEST_TRANSLATIONS");
            var expect = new Dictionary<string, Dictionary<string, string>>();
            foreach (string lang in Langs9L)
            {
                string f = dir != null ? Path.Combine(Path.Combine(dir, lang), "stabbymcstabface.json") : null;
                if (f != null && File.Exists(f)) expect[lang] = ReadFlatJson(f);
            }
            Check(expect.Count == Langs9L.Length && expect.Values.All(d => d.Count == Keys9L.Length),
                "9L: expected words read", $"{expect.Count} of {Langs9L.Length} language files, {string.Join("/", expect.Values.Select(d => d.Count))} keys, from {dir ?? "(STABBY_AUTOTEST_TRANSLATIONS not set)"}");
            if (expect.Count != Langs9L.Length) yield break;
            var english = expect["English"];

            // ---- what the mod loaded at start
            string bep = ReadBepLog();
            Match loaded = Regex.Match(bep, @"Localization: (\d+) languages \(([^)]*)\) of (\d+) tokens");
            var counts = loaded.Success
                ? loaded.Groups[2].Value.Split(',').Select(s => s.Trim().Split(' ')).Where(a => a.Length == 2).ToDictionary(a => a[0], a => int.Parse(a[1]))
                : new Dictionary<string, int>();
            Check(loaded.Success && loaded.Groups[3].Value == "4" && Langs9L.All(l => counts.TryGetValue(l, out int n) && n == 4),
                "9L: all ten languages loaded, every key", loaded.Success ? loaded.Value : "no 'Localization: N languages' line in LogOutput.log");
            Check(counts.TryGetValue("Swedish", out int sw) && sw == 1 && bep.Contains("translation override loaded: Swedish/test.json")
                  && bep.Contains("1 unknown key(s) ignored"),
                "9L: a player's override folder adds a language, unknown keys ignored",
                $"Swedish {(counts.ContainsKey("Swedish") ? sw.ToString() : "not loaded")} key(s) (want 1); override line {bep.Contains("translation override loaded: Swedish/test.json")}; unknown-key warning {bep.Contains("1 unknown key(s) ignored")}");
            var brokenLines = bep.Split('\n').Where(l => l.Contains("broken.json")).ToList();
            Check(brokenLines.Any(l => l.Contains("skipped") && l.Contains("[Warning")) && !brokenLines.Any(l => l.Contains("[Error") || l.Contains("[Fatal")),
                "9L: a broken translation file is skipped with a warning, never an error",
                brokenLines.Count > 0 ? Short(string.Join(" || ", brokenLines.Select(l => l.Trim()))) : "no broken.json line in LogOutput.log");
            string template = Path.Combine(Path.Combine(Path.Combine(BepInEx.Paths.ConfigPath, "StabbyMcStabface"), "Translations"), "TEMPLATE-English.json");
            var tmpl = File.Exists(template) ? ReadFlatJson(template) : null;
            Check(tmpl != null && tmpl.Count == english.Count && english.All(kv => tmpl.TryGetValue(kv.Key, out string v) && v == kv.Value),
                "9L: the English template is written beside the overrides", tmpl == null ? "no " + template : $"{tmpl.Count} keys, same as Translations/English: {tmpl.Count == english.Count && english.All(kv => tmpl.TryGetValue(kv.Key, out string v) && v == kv.Value)}");

            languageToRestore = original;
            yield return Reset();
            // only Stabby's lines count (a skill-up or other vanilla message may land in the same moment); a wrong language,
            // a raw token or an English fallback is still one of these, so it is still caught
            var ours = new HashSet<string>(expect.Values.SelectMany(d => d.Values));
            List<string> Ours(int from) => MessagesSince(from).Where(m => ours.Contains(m) || m.IndexOf("stabby", StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            var sword = Give("SwordIron");
            var knife = Give("KnifeCopper");
            var great = Give("THSwordKrom");

            // ---- every language: every token, then the real grip key and what the screen shows
            foreach (string lang in Langs9L)
            {
                loc.SetLanguage(lang);
                yield return null;
                yield return Sec(0.3f);
                var want = expect[lang];
                string W(string key) => want.TryGetValue(key, out string v) && !string.IsNullOrEmpty(v) ? v : english[key];
                var bad = new List<string>();
                int n = 0;

                foreach (string key in Keys9L)
                {
                    n++;
                    string got = loc.Localize("$" + key);
                    if (got != W(key)) bad.Add($"${key} = '{got}' want '{W(key)}'");
                }

                // a one-handed sword: two hands, then back to one (top-left messages)
                yield return Equip(sword);
                int mark = MessageMark();
                yield return PressKey(gripKey);
                yield return PressKey(gripKey);
                var said = Ours(mark);
                n++;
                if (!(said.Count == 2 && said[0] == W("stabby_grip_two") && said[1] == W("stabby_grip_one")))
                    bad.Add($"sword grip key said '{string.Join(" / ", said)}' want '{W("stabby_grip_two")} / {W("stabby_grip_one")}'");
                yield return Unequip(sword);

                // a two-handed weapon with 'Two Handed In One Hand' off: refused (centre message)
                Set("Two Handed In One Hand", false);
                yield return Equip(great);
                mark = MessageMark();
                yield return PressKey(gripKey);
                said = Ours(mark);
                n++;
                if (!(said.Count == 1 && said[0] == W("stabby_refuse_one") && Grip(great) == "native"))
                    bad.Add($"greatsword refusal said '{string.Join(" / ", said)}' grip {Grip(great)}, want '{W("stabby_refuse_one")}'");
                RestoreSettings();
                yield return Unequip(great);

                // a knife has no two-handed grip: refused, and the centre text as the HUD shows it
                yield return Equip(knife);
                mark = MessageMark();
                yield return PressKey(gripKey);
                said = Ours(mark);
                n++;
                if (!(said.Count == 1 && said[0] == W("stabby_refuse_two"))) bad.Add($"knife refusal said '{string.Join(" / ", said)}' want '{W("stabby_refuse_two")}'");
                TMP_Text centre = MessageHud.instance != null ? MessageHud.instance.m_messageCenterText : null;
                string onScreen = centre != null ? centre.text : "(no centre text)";
                n++;
                if (onScreen != W("stabby_refuse_two") || Regex.IsMatch(onScreen, @"\[[A-Za-z0-9_]+\]")) bad.Add($"centre text on screen '{onScreen}'");

                Check(bad.Count == 0, $"9L {lang}: every message in {lang}",
                    bad.Count == 0 ? $"{n} of {n} as the file says (centre '{onScreen}')" : $"{bad.Count} of {n} wrong: " + string.Join(" || ", bad.Take(6)));

                // glyphs: does the centre text's font (or its fallbacks) hold every letter? The screenshot is the judge.
                if (centre != null && centre.font != null)
                {
                    string missing = new string(onScreen.Where(c => !char.IsWhiteSpace(c) && !centre.font.HasCharacter(c, true)).Distinct().ToArray());
                    Result(missing.Length == 0 ? "INFO" : "WARN", $"9L {lang}: centre-text font glyphs",
                        missing.Length == 0 ? $"'{centre.font.name}' (with fallbacks) holds all {onScreen.Length} characters" : $"'{centre.font.name}' lacks {missing.Length}: {missing}; see the screenshot");
                }
                if (ShotLangs.Contains(lang)) yield return Capture($"Z_{lang}_refusal", keepHud: true);
                yield return Unequip(knife);
            }

            // ---- a key a language lacks shows in English (the Swedish override holds one key only)
            loc.SetLanguage("Swedish");
            yield return null;
            string svTwo = loc.Localize("$stabby_grip_two"), svOne = loc.Localize("$stabby_refuse_one");
            Check(svTwo == "Tvåhandsgrepp" && svOne == english["stabby_refuse_one"],
                "9L: a missing key falls back to English", $"Swedish grip '{svTwo}' (from the override, want 'Tvåhandsgrepp'), refusal '{svOne}' (want the English)");

            // ---- back as it was
            RestoreLanguage();
            yield return null;
            string back = loc.Localize("$stabby_grip_two");
            Check(loc.GetSelectedLanguage() == original && back == (expect.TryGetValue(original, out var o) && o.TryGetValue("stabby_grip_two", out string ov) ? ov : english["stabby_grip_two"]),
                "9L: language put back", $"{loc.GetSelectedLanguage()} (was {original}), grip message '{back}'");
            yield return Reset();
        }
    }
}
