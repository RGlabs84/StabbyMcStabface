using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using BepInEx;
using HarmonyLib;

namespace StabbyMcStabface
{
    // 0.1.2 (9L): every string a player sees is a "$stabby_" token, translated by Valheim's own Localization.
    //
    // Where a translation comes from (later wins, key by key):
    //   1. English, compiled in below: the fallback that is always there, so a token can never show as "[stabby_...]".
    //   2. Translations/<Language>/stabbymcstabface.json, embedded in the DLL (English is the source file for translators).
    //   3. BepInEx/config/StabbyMcStabface/Translations/<Language>/*.json on the player's own machine: fix a word or add a
    //      language without a rebuild. A broken file is a warning and is skipped.
    // <Language> is Valheim's own name for it (Localization.LocalizationConstants): German, French, Spanish,
    // Portuguese_Brazilian, Russian, Polish, Chinese, Korean, Japanese, ...
    //
    // Stabby has no Jotunn, so the words go in through a postfix on Localization.SetupLanguage: English first, then the
    // language on top, so a key the language lacks stays English. Every message is local (Player.Message on the local
    // player); nothing Stabby says travels to another player.
    internal static class StabbyText
    {
        public const string GripTwo = "$stabby_grip_two";
        public const string GripOne = "$stabby_grip_one";
        public const string RefuseTwo = "$stabby_refuse_two";
        public const string RefuseOne = "$stabby_refuse_one";

        // The English source. Translations/English/stabbymcstabface.json must say exactly the same (tools/check_translations.py).
        public static readonly Dictionary<string, string> English = new Dictionary<string, string>
        {
            { "stabby_grip_two", "Two-handed grip" },
            { "stabby_grip_one", "One-handed grip" },
            { "stabby_refuse_two", "That can't be held in two hands" },
            { "stabby_refuse_one", "That can't be held in one hand" },
        };
    }

    internal static class StabbyLocalization
    {
        public const string ResourcePrefix = "StabbyMcStabface.Translations.";
        public const string TemplateFile = "TEMPLATE-English.json";
        public static string OverrideDir => Path.Combine(Paths.ConfigPath, Plugin.Name, "Translations");

        /// <summary>Language -> words (English merged under every language), built once in <see cref="Setup"/>.</summary>
        private static readonly Dictionary<string, Dictionary<string, string>> Merged = new Dictionary<string, Dictionary<string, string>>();

        private static readonly Action<Localization, string, string> AddWord =
            AccessTools.MethodDelegate<Action<Localization, string, string>>(AccessTools.Method(typeof(Localization), "AddWord"));
        private static readonly AccessTools.FieldRef<Localization> Instance =
            AccessTools.StaticFieldRefAccess<Localization>(AccessTools.Field(typeof(Localization), "m_instance"));

        /// <summary>From Awake: build every language, log them, and fill a Localization the game has already made.</summary>
        internal static void Setup()
        {
            Merged.Clear();
            Merged["English"] = new Dictionary<string, string>(StabbyText.English);

            try { LoadEmbedded(); }
            catch (Exception e) { Plugin.Log.LogWarning($"[9L] built-in translations not loaded (English stays): {e.Message}"); }
            try { LoadOverrides(); }
            catch (Exception e) { Plugin.Log.LogWarning($"[9L] translation overrides not loaded: {e.Message}"); }

            var parts = new List<string>();
            foreach (var kv in Merged) parts.Add($"{kv.Key} {kv.Value.Count}");
            Plugin.Log.LogInfo($"Localization: {Merged.Count} languages ({string.Join(", ", parts)}) of {StabbyText.English.Count} tokens.");

            WriteTemplate();

            // Headless servers never make a Localization; do not make one here either.
            Localization live = Instance();
            if (live != null) Apply(live, live.GetSelectedLanguage());
        }

        /// <summary>English words first, then the language's own on top.</summary>
        internal static void Apply(Localization loc, string language)
        {
            try
            {
                if (!Merged.TryGetValue("English", out var english)) return;     // before Setup: nothing built yet
                foreach (var kv in english) AddWord(loc, kv.Key, kv.Value);
                if (language != null && language != "English" && Merged.TryGetValue(language, out var words))
                    foreach (var kv in words) AddWord(loc, kv.Key, kv.Value);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"[9L] words for {language} not added: {e.Message}");
            }
        }

        private static void LoadEmbedded()
        {
            Assembly asm = typeof(StabbyLocalization).Assembly;
            foreach (string name in asm.GetManifestResourceNames())
            {
                if (!name.StartsWith(ResourcePrefix, StringComparison.Ordinal) || !name.EndsWith(".json", StringComparison.Ordinal)) continue;
                string lang = name.Substring(ResourcePrefix.Length, name.Length - ResourcePrefix.Length - ".json".Length);
                try
                {
                    using (Stream s = asm.GetManifestResourceStream(name))
                    using (var r = new StreamReader(s, Encoding.UTF8))
                        Merge(lang, r.ReadToEnd(), "built-in " + lang);
                }
                catch (Exception e)
                {
                    Plugin.Log.LogWarning($"[9L] built-in {lang} translation skipped: {e.Message}");
                }
            }
        }

        private static void LoadOverrides()
        {
            string root = OverrideDir;
            if (!Directory.Exists(root)) return;
            foreach (string dir in Directory.GetDirectories(root))
            {
                string lang = Path.GetFileName(dir);
                foreach (string file in Directory.GetFiles(dir, "*.json"))
                {
                    try
                    {
                        Merge(lang, File.ReadAllText(file, Encoding.UTF8), file);
                        Plugin.Log.LogInfo($"[9L] translation override loaded: {lang}/{Path.GetFileName(file)}");
                    }
                    catch (Exception e)
                    {
                        Plugin.Log.LogWarning($"[9L] translation override {file} skipped: {e.Message}");
                    }
                }
            }
        }

        private static void Merge(string lang, string json, string source)
        {
            if (string.IsNullOrEmpty(lang) || !char.IsUpper(lang[0]))
            {
                Plugin.Log.LogWarning($"[9L] {source}: '{lang}' is not a Valheim language name (e.g. German, Portuguese_Brazilian); skipped.");
                return;
            }
            Dictionary<string, string> parsed = FlatJson.Parse(json);     // throws on a broken file: nothing of it is used
            if (!Merged.TryGetValue(lang, out var words)) Merged[lang] = words = new Dictionary<string, string>();
            int unknown = 0;
            foreach (var kv in parsed)
            {
                string key = kv.Key.TrimStart('$');
                if (kv.Value == null || kv.Value.Length == 0) continue;     // empty = "not translated yet": English shows
                if (!StabbyText.English.ContainsKey(key)) { unknown++; continue; }
                words[key] = kv.Value;
            }
            if (unknown > 0) Plugin.Log.LogWarning($"[9L] {source}: {unknown} unknown key(s) ignored.");
        }

        // The current English next to the overrides, for anyone writing a translation. It sits at the folder's top level,
        // where nothing is loaded from, and is rewritten only when the English changed.
        private static void WriteTemplate()
        {
            try
            {
                var sb = new StringBuilder("{\n");
                int i = 0;
                foreach (var kv in StabbyText.English)
                {
                    sb.Append("  \"").Append(kv.Key).Append("\": \"").Append(kv.Value.Replace("\\", "\\\\").Replace("\"", "\\\""))
                      .Append(++i < StabbyText.English.Count ? "\",\n" : "\"\n");
                }
                sb.Append("}\n");
                string path = Path.Combine(OverrideDir, TemplateFile);
                if (File.Exists(path) && File.ReadAllText(path, Encoding.UTF8) == sb.ToString()) return;
                Directory.CreateDirectory(OverrideDir);
                File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            }
            catch (Exception e)
            {
                Plugin.Log.LogDebug($"[9L] translation template not written (non-fatal): {e.Message}");
            }
        }
    }

    /// <summary>Puts Stabby's words into every language Valheim sets up: at start and after each language switch.</summary>
    [HarmonyPatch(typeof(Localization), nameof(Localization.SetupLanguage))]
    internal static class LocalizationSetupPatch
    {
        private static void Postfix(Localization __instance, string language) => StabbyLocalization.Apply(__instance, language);
    }

    /// <summary>
    /// A reader for one flat JSON object of string values ({"key": "text", ...}), enough for a translation file, so Stabby
    /// needs no JSON library. Values that are not strings are skipped; anything malformed throws.
    /// </summary>
    internal static class FlatJson
    {
        internal static Dictionary<string, string> Parse(string s)
        {
            var result = new Dictionary<string, string>();
            int i = 0;
            if (s.Length > 0 && s[0] == '﻿') i++;
            Ws(s, ref i);
            Expect(s, ref i, '{');
            Ws(s, ref i);
            if (Peek(s, i) == '}') { i++; End(s, i); return result; }
            while (true)
            {
                Ws(s, ref i);
                string key = Str(s, ref i);
                Ws(s, ref i);
                Expect(s, ref i, ':');
                Ws(s, ref i);
                if (Peek(s, i) == '"') result[key] = Str(s, ref i);
                else SkipPrimitive(s, ref i);
                Ws(s, ref i);
                char c = Peek(s, i);
                i++;
                if (c == ',') continue;
                if (c == '}') break;
                throw new FormatException($"expected ',' or '}}' at character {i - 1}");
            }
            End(s, i);
            return result;
        }

        private static char Peek(string s, int i) => i < s.Length ? s[i] : '\0';

        private static void Ws(string s, ref int i)
        {
            while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
        }

        private static void Expect(string s, ref int i, char c)
        {
            if (Peek(s, i) != c) throw new FormatException($"expected '{c}' at character {i}");
            i++;
        }

        private static void End(string s, int i)
        {
            Ws(s, ref i);
            if (i != s.Length) throw new FormatException($"unexpected text after the closing '}}' at character {i}");
        }

        private static void SkipPrimitive(string s, ref int i)
        {
            int start = i;
            while (i < s.Length && (char.IsLetterOrDigit(s[i]) || s[i] == '-' || s[i] == '+' || s[i] == '.')) i++;
            string word = s.Substring(start, i - start);
            if (word.Length == 0) throw new FormatException($"a value must be text in quotes (character {start})");
            if (word != "true" && word != "false" && word != "null" && !double.TryParse(word, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out _))
                throw new FormatException($"'{word}' is not a JSON value (character {start})");
        }

        private static string Str(string s, ref int i)
        {
            Expect(s, ref i, '"');
            var sb = new StringBuilder();
            while (true)
            {
                if (i >= s.Length) throw new FormatException("text in quotes is not closed");
                char c = s[i++];
                if (c == '"') return sb.ToString();
                if (c != '\\') { sb.Append(c); continue; }
                if (i >= s.Length) throw new FormatException("text in quotes is not closed");
                char e = s[i++];
                switch (e)
                {
                    case '"': sb.Append('"'); break;
                    case '\\': sb.Append('\\'); break;
                    case '/': sb.Append('/'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'u':
                        if (i + 4 > s.Length) throw new FormatException("short \\u escape");
                        sb.Append((char)Convert.ToInt32(s.Substring(i, 4), 16));
                        i += 4;
                        break;
                    default: throw new FormatException($"unknown escape '\\{e}' at character {i - 1}");
                }
            }
        }
    }
}
