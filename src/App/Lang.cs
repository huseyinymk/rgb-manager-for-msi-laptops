// RGB Manager for MSI Laptops - lighting for the keyboards, light bars and lid logos of MSI laptops
// Copyright (C) 2026, 2027 Hüseyin Yamakoğlu <huseyin@yamakoglu.com>
//
// This file is part of RGB Manager for MSI Laptops.
//
// RGB Manager for MSI Laptops is free software: you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation, version 3.
//
// RGB Manager for MSI Laptops is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
// GNU General Public License for more details.
//
// You should have received a copy of the GNU General Public License
// along with RGB Manager for MSI Laptops.  If not, see <https://www.gnu.org/licenses/>.
//
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// UI language, as language packs. Every user-visible string is written in English in the code and
    /// passed through L.T() where it is shown (L.In for a text that has a context of its own). A language is a
    /// JSON file "&lt;code&gt;.json": an object whose keys are the exact English texts (a text in a context: the context in
    /// square brackets before it) and whose values are the translations, plus "_name" (shown in Settings). The file's
    /// name (or the embedded resource's) is the language's code; the pack's "_code" is not read here - the language
    /// check (tools\lang-check.ps1) asks for it and prints it -, and like every other key that starts with "_" (the
    /// translators' "_notes") it is left out (Parse); "_words" are the words of a language that writes them without spaces
    /// (Thai), for the places a line may end at (LineBreaks). Packs are looked for in three places, the first hit per code
    /// wins: the languages folder of the data folder (UserDir - the user's own or edited files), the languages folder
    /// next to the exe (written by the installer from the copies embedded in the exe, so a translator can start from
    /// tr.json there) and the resources embedded in the exe (RgbManagerForMsiLaptops.App.languages.&lt;code&gt;.json - build.ps1
    /// embeds languages\*.json).
    /// A missing entry falls back to the English text, so a new string or an incomplete pack never breaks the app.
    /// The language is chosen in Settings and takes effect after a restart (the pages build their controls once). The
    /// setting (AppSettings.Language, Resolve): "" - the default, and what the installer saves - follows the Windows
    /// display language at every start when a pack for it exists (WindowsCode), "en" is English, anything else a pack.
    /// A number the pages show is written by the language too (Num, F, Count): its decimal mark, and its unit or word as
    /// the pack places it ("0,16 sn", "%20", "3 katman" in Turkish).
    /// </summary>
    public static class L
    {
        public class LanguageInfo
        {
            public string Code;     // "en" = English (built in), else the file name without .json, lower case
            public string Name;     // "_name" of the pack (the code when it has none)
        }

        /// <summary>
        /// The name of the folder of language packs - beside the exe (the installer writes the
        /// embedded packs there: Installer.ExtractLanguages) and in the data folder (UserDir: Program) -, and the start of
        /// an embedded pack's resource name (build.ps1 embeds languages\*.json under it): written once, for the reader here,
        /// the installer and the start. They stood in four places, and a folder renamed in one would have been looked for in
        /// vain in another (the embedded copy is taken then, without a word).
        /// </summary>
        public const string FolderName = "languages";
        public const string ResourcePrefix = "RgbManagerForMsiLaptops.App.languages.";
        static Dictionary<string, string> _dict;
        static string _code = "";
        static CultureInfo _culture = CultureInfo.InvariantCulture;   // the casing rules of the pack in use (Upper)
        static NumberFormatInfo _numbers = NumberFormatInfo.InvariantInfo;   // the number format of the pack in use (Numbers)

        /// <summary>The languages folder of the data folder (the user's own packs); set by Program before Use().</summary>
        public static string UserDir;

        /// <summary>"" for English, else the code of the pack in use.</summary>
        public static string Code { get { return _code; } }

        /// <summary>The languages folder next to the exe (the installer writes the embedded packs there).</summary>
        static string AppDir
        {
            get
            {
                try { return Path.Combine(Path.GetDirectoryName(RgbAppContext.ExePath), FolderName); }
                catch { return null; }
            }
        }

        static bool ValidCode(string code)
        {
            if (string.IsNullOrEmpty(code) || code.Length > 16) return false;
            foreach (char c in code) if (!(char.IsLetterOrDigit(c) || c == '-' || c == '_')) return false;
            return true;
        }

        /// <summary>Every language the app can show: English first, then the packs by name (app and embedded packs; one row per code).</summary>
        public static List<LanguageInfo> Available()
        {
            var list = new List<LanguageInfo>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var en = new LanguageInfo(); en.Code = "en"; en.Name = "English";
            list.Add(en); seen.Add("en");
            var packs = new List<LanguageInfo>();
            AddFiles(packs, seen, UserDir, false);
            AddFiles(packs, seen, AppDir, true);
            try
            {
                foreach (string res in Assembly.GetExecutingAssembly().GetManifestResourceNames())
                {
                    if (!res.StartsWith(ResourcePrefix, StringComparison.Ordinal) || !res.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) continue;
                    string code = res.Substring(ResourcePrefix.Length, res.Length - ResourcePrefix.Length - 5).ToLowerInvariant();
                    if (!ValidCode(code) || seen.Contains(code)) continue;
                    string name;
                    using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(res)) name = NameAtTop(s);
                    var li = new LanguageInfo(); li.Code = code; li.Name = name ?? code;
                    packs.Add(li); seen.Add(code);
                }
            }
            catch { }
            packs.Sort(delegate(LanguageInfo a, LanguageInfo b) { return string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase); });
            list.AddRange(packs);
            return list;
        }

        /// <summary>
        /// A pack's "_name" from its first lines, null when it is not there: the list of the languages needs the
        /// name alone, and reading some thirty packs of 4,000 texts through held the settings page up.
        /// </summary>
        static string NameAtTop(Stream s)
        {
            using (var r = new StreamReader(s, Encoding.UTF8))
            {
                string line;
                for (int i = 0; i < 5 && (line = r.ReadLine()) != null; i++)
                {
                    line = line.Trim().TrimEnd(',');
                    string name;
                    if (line.StartsWith("\"_name\"", StringComparison.Ordinal) && Parse("{" + line + "}", out name) != null) return name;
                }
            }
            return null;
        }

        /// <param name="ours">the packs the installer writes: their name is read at the top; a user's own file is read whole, so a broken one is not offered</param>
        static void AddFiles(List<LanguageInfo> packs, HashSet<string> seen, string dir, bool ours)
        {
            try
            {
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;
                foreach (string f in Directory.GetFiles(dir, "*.json"))
                {
                    string code = Path.GetFileNameWithoutExtension(f).ToLowerInvariant();
                    if (!ValidCode(code) || seen.Contains(code)) continue;
                    string name = null;
                    if (ours) using (Stream s = File.OpenRead(f)) name = NameAtTop(s);
                    if (name == null && Parse(File.ReadAllText(f, Encoding.UTF8), out name) == null) continue;
                    var li = new LanguageInfo(); li.Code = code; li.Name = name ?? code;
                    packs.Add(li); seen.Add(code);
                }
            }
            catch { }
        }

        /// <summary>true when a pack with this code can be loaded from any of the three places.</summary>
        static bool Exists(string code)
        {
            string name;
            return Load(code, out name) != null;
        }

        /// <summary>
        /// The code of the pack the language setting stands for, as Use takes it ("" = English): "" (the default) =
        /// Windows' display language (WindowsCode), "en" = English, anything else that code. The
        /// Windows language used to be looked at only while no settings file existed - and the installer writes one, with
        /// Language "", before the installed copy's first start: a Turkish Windows got an English app from its first start on.
        /// </summary>
        public static string Resolve(string setting)
        {
            string s = (setting ?? "").Trim().ToLowerInvariant();
            if (s.Length == 0) return WindowsCode();
            return s == "en" ? "" : s;
        }

        /// <summary>
        /// The code of the pack a start shows (Program, before the first window): the saved language setting (Resolve) -
        /// saved null (no settings file: a first start) is Windows' language too. The loop self-test runs it with the
        /// installer's settings on a Turkish Windows.
        /// </summary>
        public static string ForStart(RgbManagerForMsiLaptops.Engine.AppSettings saved)
        {
            return Resolve(saved != null ? saved.Language : "");
        }

        /// <summary>The code of the pack of the Windows display language, "" (English) when the app has none for it.</summary>
        public static string WindowsCode()
        {
            try { return CodeForCulture(CultureInfo.CurrentUICulture); }
            catch { return ""; }
        }

        /// <summary>
        /// The code of the pack for a culture, "" (English) when the app has none: the full culture name first ("zh-tw",
        /// "pt-br" - languages whose packs differ by country or script), then the two-letter one ("tr" for tr-TR). A culture
        /// with a country the app has no pack for does not take another country's: zh-TW never gets zh-CN, pt-PT never pt-BR.
        /// Chinese goes by its script: Hong Kong and Macao write as Taiwan does, Singapore as China does.
        /// </summary>
        static string CodeForCulture(CultureInfo culture)
        {
            if (culture == null) return "";
            string full = (culture.Name ?? "").ToLowerInvariant(), two = (culture.TwoLetterISOLanguageName ?? "").ToLowerInvariant();
            string script = two == "zh" ? (ScriptOf(culture) == "zh-Hant" ? "zh-tw" : "zh-cn") : "";
            foreach (string c in new[] { full, script, two })
                if (c.Length > 0 && c != "en" && Exists(c)) return c;
            return "";
        }

        /// <summary>"zh-Hant" or "zh-Hans" for a Chinese culture, the culture's own name for another.</summary>
        static string ScriptOf(CultureInfo culture)
        {
            for (CultureInfo c = culture; c.Name.Length > 0; c = c.Parent) if (c.Name == "zh-Hant" || c.Name == "zh-Hans") return c.Name;
            return culture.Name;
        }

        /// <summary>Selects the language: "" / "en" / an unknown or unloadable code = English.</summary>
        public static void Use(string code)
        {
            code = (code ?? "").Trim().ToLowerInvariant();
            Dictionary<string, string> d = null;
            string name;   // the pack's "_name": the settings list shows it (Available), not the pack in use
            if (code.Length > 0 && code != "en") d = Load(code, out name);
            if (d == null) { _code = ""; _dict = null; }
            else { _code = code; _dict = d; }
            _culture = CultureInfo.InvariantCulture;
            if (_code.Length > 0) { try { _culture = CultureInfo.GetCultureInfo(_code.Replace('_', '-')); } catch { } }   // a code Windows does not know keeps the invariant rules
            _numbers = NumbersOf(_culture);
            string words = null;
            if (_dict != null) _dict.TryGetValue("_words", out words);
            RgbManagerForMsiLaptops.Core.LineBreaks.Words = words;
            RgbManagerForMsiLaptops.Ui.Application.RightToLeft = _culture.TextInfo.IsRightToLeft;
            RgbManagerForMsiLaptops.Ui.Faces.Language = _code.Length > 0 ? ScriptOf(_culture) : null;
            RgbManagerForMsiLaptops.Engine.EffectRegistry.NameTranslator = _dict == null ? (Func<string, string>)null : T;
            RgbManagerForMsiLaptops.Engine.Package.Translator = _dict == null ? (Func<string, string, string>)null : (language, text) => language == _code ? OfPackage(text) : null;
            RgbManagerForMsiLaptops.Engine.SignalDrivers.Language = _code;   // a driver's reason in this language, where its package translates it
        }

        /// <summary>
        /// The number format of a language: the invariant one with the language's decimal mark and
        /// thousands separator - the pack's language, not the Windows region's (a Turkish pack on an English Windows writes
        /// "0,16"; English on a Turkish Windows "0.16"). Only the marks are taken: a negative sign or a digit shape of a
        /// culture stays out of the app's numbers.
        /// </summary>
        static NumberFormatInfo NumbersOf(CultureInfo culture)
        {
            if (culture == null || culture.Equals(CultureInfo.InvariantCulture)) return NumberFormatInfo.InvariantInfo;
            var nf = (NumberFormatInfo)NumberFormatInfo.InvariantInfo.Clone();
            NumberFormatInfo own = culture.NumberFormat;
            nf.NumberDecimalSeparator = own.NumberDecimalSeparator == "٫" ? "." : own.NumberDecimalSeparator;   // the marks of the Arabic digits: the app's are 0-9
            nf.NumberGroupSeparator = own.NumberGroupSeparator == "٬" ? "," : own.NumberGroupSeparator;
            return NumberFormatInfo.ReadOnly(nf);
        }

        static Dictionary<string, string> Load(string code, out string name)
        {
            name = null;
            code = (code ?? "").Trim().ToLowerInvariant();
            if (!ValidCode(code)) return null;
            string[] dirs = { UserDir, AppDir };
            foreach (string dir in dirs)
            {
                try
                {
                    if (string.IsNullOrEmpty(dir)) continue;
                    string path = Path.Combine(dir, code + ".json");
                    // Linux tells "pt-BR.json" from "pt-br.json": the list offered the first, and nothing loaded it
                    if (!File.Exists(path) && Directory.Exists(dir)) path = Array.Find(Directory.GetFiles(dir, "*.json"), f => string.Equals(Path.GetFileName(f), code + ".json", StringComparison.OrdinalIgnoreCase));
                    if (path == null || !File.Exists(path)) continue;
                    Dictionary<string, string> d = Parse(File.ReadAllText(path, Encoding.UTF8), out name);
                    if (d != null) return d;
                }
                catch { }
            }
            try
            {
                string json = ReadResource(ResourcePrefix + code + ".json");
                if (json != null) return Parse(json, out name);
            }
            catch { }
            return null;
        }

        /// <summary>
        /// An embedded resource's text, its name compared without regard to case: the codes are lower case here, build.ps1
        /// names a pack's resource after its file (a "zh-TW.json" would be "…languages.zh-TW.json"), and a resource name is
        /// case-sensitive. null when there is none.
        /// </summary>
        static string ReadResource(string resourceName)
        {
            Assembly asm = Assembly.GetExecutingAssembly();
            foreach (string name in asm.GetManifestResourceNames())
                if (string.Equals(name, resourceName, StringComparison.OrdinalIgnoreCase)) { resourceName = name; break; }
            using (Stream s = asm.GetManifestResourceStream(resourceName))
            {
                if (s == null) return null;
                using (var r = new StreamReader(s, Encoding.UTF8)) return r.ReadToEnd();
            }
        }

        /// <summary>The dictionary of a pack's JSON text (keys starting with "_" are metadata; "_name" comes back in name); null when the text is not such an object.</summary>
        static Dictionary<string, string> Parse(string json, out string name)
        {
            name = null;
            if (string.IsNullOrEmpty(json)) return null;
            try
            {
                var obj = Json.DeserializeObject(json) as Dictionary<string, object>;
                if (obj == null) return null;
                var d = new Dictionary<string, string>(obj.Count, StringComparer.Ordinal);
                foreach (KeyValuePair<string, object> kv in obj)
                {
                    string v = kv.Value as string;
                    if (kv.Key.StartsWith("_", StringComparison.Ordinal))
                    {
                        if (kv.Key == "_name" && !string.IsNullOrEmpty(v)) name = v.Trim();
                        if (kv.Key != "_words") continue;
                    }
                    if (v != null) d[kv.Key] = v;
                }
                return d;
            }
            catch { return null; }
        }

        /// <summary>
        /// Upper case by the rules of the language in use (the headings of the lists). The invariant rules turn the
        /// Turkish "i" into "I", which is a different letter there: "ETKILEŞIMLI" instead of "ETKİLEŞİMLİ". Greek writes its
        /// capitals without the accent ("ΡΥΘΜΙΣΕΙΣ"), which .NET keeps.
        /// </summary>
        public static string Upper(string text)
        {
            if (string.IsNullOrEmpty(text)) return text ?? "";
            try
            {
                if (_code == "el") text = text.Normalize(NormalizationForm.FormD).Replace(((char)0x301).ToString(), "").Normalize(NormalizationForm.FormC);
                return text.ToUpper(_culture);
            }
            catch { return text.ToUpperInvariant(); }
        }

        /// <summary>
        /// The text with its first letter in upper case, by the rules of the language in use ("ışık çubuğu …" →
        /// "Işık çubuğu …"): for a sentence whose translation starts with a word the English one has in its middle - a
        /// zone's word "in a sentence" (the Turkish "{0} tasarımında …" began with a small letter).
        /// </summary>
        public static string Sentence(string text)
        {
            if (string.IsNullOrEmpty(text)) return text ?? "";
            string first;
            try { first = text.Substring(0, 1).ToUpper(_culture); }
            catch { first = text.Substring(0, 1).ToUpperInvariant(); }
            return first + text.Substring(1);
        }

        /// <summary>
        /// The other way: a name that starts as a sentence does, put inside one ("Voltage regulator temperature" →
        /// "voltage regulator temperature") - a word in capitals stays ("USB charging", "GPU mode"), and in German every name
        /// does: it begins with a noun, which keeps its capital ("Lüftermodus").
        /// </summary>
        public static string InSentence(string text)
        {
            if (string.IsNullOrEmpty(text) || _code == "de" || (text.Length > 1 && (char.IsUpper(text[1]) || char.IsDigit(text[1])))) return text ?? "";
            return text.Substring(0, 1).ToLower(_culture) + text.Substring(1);
        }

        /// <summary>
        /// Sentences as a list under a message's first line: each on a line of its own after a
        /// bullet, at most max of them, then "… and N more". The LED mapping tool and the EC dump tool each had this
        /// helper (Lines), letter for letter.
        /// </summary>
        public static string Bullets(IList<string> list, int max)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < list.Count && i < max; i++) sb.Append("\r\n• ").Append(list[i]);
            if (list.Count > max) sb.Append("\r\n• ").Append(L.F("… and {0} more", list.Count - max));   // (L.F rather than F: the language check finds a text by its call through L)
            return sb.ToString();
        }

        /// <summary>Compares two shown texts for sorting, by the rules of the language in use and without regard to case (the effect list is in the order of the names it SHOWS).</summary>
        public static int Compare(string a, string b)
        {
            try { return string.Compare(a ?? "", b ?? "", true, _culture); }
            catch { return string.Compare(a ?? "", b ?? "", StringComparison.OrdinalIgnoreCase); }
        }

        /// <summary>Whether a shown text begins with what was typed, by the rules of the language in use and without regard to case (the terminal's names: "Gün" for "Gündoğumu").</summary>
        public static bool Begins(string text, string start)
        {
            text = text ?? ""; start = start ?? "";
            try { return text.Length >= start.Length && string.Compare(text, 0, start, 0, start.Length, true, _culture) == 0; }
            catch { return text.StartsWith(start, StringComparison.OrdinalIgnoreCase); }
        }

        /// <summary>
        /// What went wrong, for the user: .NET writes its exceptions' messages in English alone - the .NET Framework of
        /// version 3 had them in Windows' language -, so the common ones of files and folders get a sentence of the app's, in
        /// its language. Any other keeps its own words: Windows' (a Win32Exception's are in Windows' language), or .NET's.
        /// </summary>
        public static string Why(Exception ex)
        {
            if (ex == null) return "";
            var missing = ex as System.IO.FileNotFoundException;
            if (missing != null) return string.IsNullOrEmpty(missing.FileName) ? L.T("The file is not there.") : L.F("The file is not there: {0}", missing.FileName);
            if (ex is System.IO.DirectoryNotFoundException) return L.T("The folder is not there.");
            if (ex is UnauthorizedAccessException) return L.T("Access was denied: the file or folder is protected or read-only.");
            if (ex is System.IO.PathTooLongException) return L.T("The path is too long.");
            if (ex is System.IO.IOException)
            {
                switch (ex.HResult & 0xFFFF)
                {
                    case 32: case 33: return L.T("Another program is using the file.");   // ERROR_SHARING_VIOLATION, ERROR_LOCK_VIOLATION
                    case 39: case 112: return L.T("The disk is full.");                     // ERROR_HANDLE_DISK_FULL, ERROR_DISK_FULL
                }
            }
            if (ex is OutOfMemoryException) return L.T("There is not enough memory.");
            return ex.Message;
        }

        /// <summary>The translation of an English UI text, or the text itself.</summary>
        public static string T(string english)
        {
            if (english == null) return null;
            Dictionary<string, string> d = _dict;
            if (d == null) return english;
            string t;
            return d.TryGetValue(english, out t) ? t : english;
        }

        /// <summary>
        /// The translation of a text in a context of its own, or the text itself: the pack's key is
        /// the context in square brackets, a space and the text ("[color] orange", Keyed), and English - or a pack without
        /// that key - shows the text alone. One English word can be two texts a language says differently. tools\lang-check.ps1 knows the form: it asks the pack for the keyed text of
        /// a call whose text is written in it.
        /// </summary>
        public static string In(string context, string english)
        {
            if (english == null) return null;
            Dictionary<string, string> d = _dict;
            string t;
            return d != null && d.TryGetValue(Keyed(context, english), out t) ? t : english;
        }

        /// <summary>
        /// A built-in package's own text - the name of a device, a zone, a value or a reading, a word of a zone,
        /// a driver's reason - from the language pack, or null: its key is the English text in the context "package". Asked
        /// where the package itself does not translate it (ZoneText, Package.Translator).
        /// </summary>
        public static string OfPackage(string english)
        {
            Dictionary<string, string> d = _dict;
            string t;
            return d != null && english != null && d.TryGetValue(Keyed("package", english), out t) ? t : null;
        }

        /// <summary>The pack's key of a text in a context (In): "[context] text".</summary>
        static string Keyed(string context, string english) { return "[" + context + "] " + english; }

        /// <summary>
        /// A sentence of the package tools (RgbManagerForMsiLaptops.Engine.Sentence: an import's or an export's
        /// reason, the LED mapping tool's problems, a controller the developer tools cannot light, why the store left a
        /// package out - PackageStore.Errors) in the language in use: its format through the pack, filled with its values -
        /// a value that is a sentence itself translated first; a plain one (a package rule's sentence, an exception's
        /// message) as it is. null for none.
        /// </summary>
        public static string T(RgbManagerForMsiLaptops.Engine.Sentence sentence)
        {
            if (sentence == null) return null;
            if (sentence.IsPlain) return sentence.Format;
            object[] args = sentence.Args;
            for (int i = 0; i < args.Length; i++)
            {
                var inner = args[i] as RgbManagerForMsiLaptops.Engine.Sentence;
                if (inner != null) args[i] = T(inner);
            }
            // a pattern of its maker's own (Sentence.Joined) is no text of the pack: filled as it
            // is, with the language's numbers as F fills a text
            if (sentence.IsJoined)
            {
                try { return string.Format(_numbers, sentence.Format, args); }
                catch (FormatException) { return sentence.Format; }
            }
            return F(sentence.Format, args);
        }

        /// <summary>
        /// T() with String.Format arguments. A number among them is written by the language
        /// (Numbers): 12.5 is "12,5" in Turkish - it was the Windows region's, while every caller wrote its numbers with
        /// a dot beforehand, two rules in one helper. A number with a set count of decimals is given as Num's text.
        /// </summary>
        public static string F(string english, params object[] args)
        {
            try { return string.Format(_numbers, T(english), args); }
            catch
            {
                // a pack whose entry has a broken placeholder: the English text WITH its values, not the bare "{0}" pattern
                try { return string.Format(_numbers, english, args); } catch { return english; }
            }
        }

        /// <summary>
        /// The number format of the language in use (the decimal mark: "0,16" in Turkish, "0.16" in
        /// English): what Num and F write numbers with, and what the engine is given for the texts it builds (the trigger
        /// summaries, TriggerKinds.Label).
        /// </summary>
        public static IFormatProvider Numbers { get { return _numbers; } }

        /// <summary>A number as the language writes it: Num(0.16, "0.##") is "0.16" in English, "0,16" in Turkish. For a number inside a sentence, whose pattern holds the unit.</summary>
        public static string Num(double value, string format) { return value.ToString(format, _numbers); }

        /// <summary>
        /// A number with its unit as the language writes them - the one way a value shown with its
        /// unit is written (a slider, a list row, a card): the number as Num writes it, placed into the unit's pattern
        /// (RgbManagerForMsiLaptops.Engine.ValueUnits) as the pack translates it. Num(0.16, "0.##", "s") is "0.16 s" in English and "0,16 sn"
        /// in Turkish, Num(20, "0", "%") "20%" and "%20".
        /// </summary>
        public static string Num(double value, string format, string unit) { return RgbManagerForMsiLaptops.Engine.ValueUnits.Format(value, format, unit, _numbers, T); }

        /// <summary>The unit's text before and after the number as the language places it, for a box with the unit written beside it ("%" before it in Turkish, after it in English).</summary>
        public static void UnitAround(string unit, out string before, out string after) { RgbManagerForMsiLaptops.Engine.ValueUnits.Around(unit, T, out before, out after); }

        /// <summary>
        /// A count with its word as the language writes it: each form is one text of the pack with the
        /// number in it - Count(3, "1 layer", "{0} layers") is "3 layers", "3 katman" in Turkish; Count(1, …) "1 layer". The
        /// pages put the number and a word chosen by hand side by side ("3" + " " + "layers"), which left a language no say
        /// over the order or the form.
        /// </summary>
        public static string Count(int n, string one, string many) { return n == 1 ? T(one) : F(many, n); }
    }
}
