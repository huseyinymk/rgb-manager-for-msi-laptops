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
using System.Text;
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// What is typed after a command's "=": an effect's setting, a color, a share, keys - read the same
    /// way wherever it stands, and refused in a sentence that says what would do.
    /// </summary>
    static class CommandValues
    {
        // the colors by name: the everyday ones, in English and in the app's language (L.In with ColorContext; tools\lang-check.ps1
        // reads the words from here)
        const string ColorContext = "color";
        static readonly string[] ColorWords = { "red", "orange", "amber", "yellow", "lime", "green", "mint", "cyan", "sky", "blue", "purple", "magenta", "pink", "white", "gray", "black" };
        static readonly string[] ColorCodes = { "#ff0000", "#ff8000", "#ffbf00", "#ffff00", "#80ff00", "#00ff00", "#00ff80", "#00ffff", "#0080ff", "#0000ff", "#8000ff", "#ff00ff", "#ff0080", "#ffffff", "#808080", "#000000" };

        public static string ColorNames() { return string.Join(", ", ColorWords); }

        /// <summary>A color by name, "#rrggbb", "rrggbb" or "#rgb", as "#rrggbb"; null for anything else.</summary>
        public static string Color(string text)
        {
            string s = (text ?? "").Trim();
            for (int i = 0; i < ColorWords.Length; i++)
                if (string.Equals(ColorWords[i], s, StringComparison.OrdinalIgnoreCase) || L.Compare(L.In(ColorContext, ColorWords[i]), s) == 0) return ColorCodes[i];
            string hex = s.TrimStart('#');
            if (hex.Length == 3) hex = new string(new[] { hex[0], hex[0], hex[1], hex[1], hex[2], hex[2] });
            return EffectParams.ParseHex(hex) != null ? "#" + hex.ToLowerInvariant() : null;
        }

        public static string ColorOrThrow(string text)
        {
            string c = Color(text);
            if (c == null) throw new CommandException(L.F("\"{0}\" is no color: write one as #ff8000 or by its name ({1}).", text, ColorNames()), 2);
            return c;
        }

        /// <summary>on / off, yes / no, true / false, 1 / 0 - in English or the app's language; null for anything else.</summary>
        public static bool? Switch(string text)
        {
            // the app's language's words as they were typed: lowered by the invariant rules first, the
            // Turkish "HAYIR" was "hayir" and no "Hayır"
            string typed = (text ?? "").Trim(), s = typed.ToLowerInvariant();
            if (s == "on" || s == "yes" || s == "true" || s == "1" || L.Compare(L.T("On"), typed) == 0 || L.Compare(L.T("Yes"), typed) == 0) return true;
            if (s == "off" || s == "no" || s == "false" || s == "0" || L.Compare(L.T("Off"), typed) == 0 || L.Compare(L.T("No"), typed) == 0) return false;
            return null;
        }

        /// <summary>A number with a dot or a comma, a unit after it or none; false for anything else.</summary>
        public static bool Number(string text, out double value)
        {
            string s = (text ?? "").Trim().TrimEnd('%');
            int end = s.Length;
            while (end > 0 && !char.IsAsciiDigit(s[end - 1]) && s[end - 1] != '.') end--;   // "1.5s", "60fps"
            return double.TryParse(s.Substring(0, end).Replace(',', '.'), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value)
                   && !double.IsNaN(value) && !double.IsInfinity(value);
        }

        /// <summary>A share in percent, 0..100; "+10" and "-10" from what it is now.</summary>
        public static double Percent(string text, double now)
        {
            double v;
            if (!Number(text, out v)) throw new CommandException(L.F("\"{0}\" is no percentage: 0 to 100, or +10 and -10 for a step.", text), 2);
            if (text.TrimStart().StartsWith("+", StringComparison.Ordinal) || text.TrimStart().StartsWith("-", StringComparison.Ordinal)) v += now;
            return Math.Max(0, Math.Min(100, v));
        }

        /// <summary>A value for an effect's setting, as the profile keeps it.</summary>
        public static object Param(ParamSpec p, string text, AppSettings s)
        {
            switch (p.Type)
            {
                case ParamType.Number:
                case ParamType.Angle:
                    {
                        double v;
                        if (!Number(text, out v) || v < p.Min || v > p.Max)
                            throw new CommandException(L.F("{0} is a number from {1} to {2}.", p.Key, L.Num(p.Min, "0.###"), L.Num(p.Max, "0.###", p.Unit)), 2);
                        return v;
                    }
                case ParamType.Bool:
                    {
                        bool? b = Switch(text);
                        if (b == null) throw new CommandException(L.F("{0} is on or off.", p.Key), 2);
                        return b.Value;
                    }
                case ParamType.Color: return ColorOrThrow(text);
                case ParamType.ColorList:
                    {
                        var list = new List<object>();
                        ColorTheme theme = Color(text) != null ? null : ColorThemes.All(s).Find(t => string.Equals(t.Name, text, StringComparison.OrdinalIgnoreCase) || L.Compare(L.T(t.Name), text) == 0);   // "colors=ocean"
                        if (theme != null) return new List<object>(theme.Colors.GetRange(0, Math.Min(theme.Colors.Count, (int)p.Max)));
                        foreach (string c in text.Split(',')) list.Add(ColorOrThrow(c));
                        if (list.Count > p.Max) throw new CommandException(L.F("{0} takes at most {1}.", p.Key, (int)p.Max), 2);
                        return list;
                    }
                case ParamType.Enum: return Choice(p.Key, text, p.Options, p.OptionLabels);
                case ParamType.Text: return text;
                case ParamType.Steps:
                    {
                        // red:1,blue:0.5 - a color and its seconds
                        var list = new List<object>();
                        foreach (string step in text.Split(','))
                        {
                            string[] parts = step.Split(':');
                            double seconds = 1;
                            if (parts.Length > 2 || (parts.Length == 2 && (!Number(parts[1], out seconds) || seconds <= 0))) throw new CommandException(L.F("{0} is a list of colors with their seconds: red:1,blue:0.5", p.Key), 2);
                            list.Add(new Dictionary<string, object> { { "color", ColorOrThrow(parts[0]) }, { "seconds", seconds } });
                        }
                        if (list.Count > p.Max) throw new CommandException(L.F("{0} takes at most {1}.", p.Key, (int)p.Max), 2);
                        return list;
                    }
                default: throw new CommandException(L.F("{0} is set in the app's window alone.", p.Key), 2);
            }
        }

        /// <summary>One of a list of choices, by its value, its name in the app's language or in English, or the beginning of one.</summary>
        public static string Choice(string key, string text, string[] values, string[] labels)
        {
            string s = (text ?? "").Trim();
            string begins = null;
            int begin = 0;
            for (int i = 0; i < values.Length; i++)
            {
                string label = labels != null && i < labels.Length ? labels[i] : values[i];
                if (string.Equals(values[i], s, StringComparison.OrdinalIgnoreCase) || string.Equals(label, s, StringComparison.OrdinalIgnoreCase) || L.Compare(L.T(label), s) == 0) return values[i];
                if (s.Length > 0 && values[i].StartsWith(s, StringComparison.OrdinalIgnoreCase)) { begins = values[i]; begin++; }
            }
            if (begin == 1) return begins;
            throw new CommandException(L.F("{0} is one of: {1}", key, string.Join(", ", values)), 2);
        }

        /// <summary>Sentences in a row; an empty one is left out.</summary>
        public static string Sentences(params string[] all) { return string.Join(" ", Array.FindAll(all, s => !string.IsNullOrEmpty(s))); }

        /// <summary>"Did you mean comet?" - the nearest of the words there are, "" when none is near.</summary>
        public static string DidYouMean(string text, IEnumerable<string> words)
        {
            string best = null;
            int least = Math.Max(1, text.Length / 3) + 1;
            foreach (string w in words)
            {
                int d = Distance(text.ToLowerInvariant(), w.ToLowerInvariant());
                if (d < least) { least = d; best = w; }
            }
            return best == null ? "" : L.F("Did you mean \"{0}\"?", best);
        }

        /// <summary>How many letters must be changed, put in or left out to make one word of the other.</summary>
        static int Distance(string a, string b)
        {
            var row = new int[b.Length + 1];
            for (int j = 0; j <= b.Length; j++) row[j] = j;
            for (int i = 1; i <= a.Length; i++)
            {
                int corner = row[0];
                row[0] = i;
                for (int j = 1; j <= b.Length; j++)
                {
                    int up = row[j];
                    row[j] = Math.Min(Math.Min(row[j], row[j - 1]) + 1, corner + (a[i - 1] == b[j - 1] ? 0 : 1));
                    corner = up;
                }
            }
            return row[b.Length];
        }

        /// <summary>A stored value as it would be typed.</summary>
        public static string Shown(ParamSpec p, object v, CommandOutput o)
        {
            if (v == null) return "-";
            switch (p.Type)
            {
                case ParamType.Bool: return v is bool && (bool)v ? "on" : "off";
                case ParamType.Color: return o.Swatch(Convert.ToString(v, CultureInfo.InvariantCulture));
                case ParamType.Number:
                case ParamType.Angle: return Typed.Number(Convert.ToDouble(v, CultureInfo.InvariantCulture));
                case ParamType.ColorList:
                case ParamType.Steps:
                    {
                        var l = new List<string>();
                        foreach (object c in (System.Collections.IEnumerable)v)
                        {
                            var d = c as Dictionary<string, object>;
                            object color = d != null && d.ContainsKey("color") ? d["color"] : c, seconds = d != null && d.ContainsKey("seconds") ? d["seconds"] : null;
                            l.Add(o.Swatch(Convert.ToString(color, CultureInfo.InvariantCulture)) + (seconds != null ? ":" + Convert.ToString(seconds, CultureInfo.InvariantCulture) : ""));
                        }
                        return string.Join(o.Color ? " " : ",", l);
                    }
                case ParamType.KeyMap: { var d = v as Dictionary<string, object>; return L.Count(d != null ? d.Count : 0, "1 LED", "{0} LEDs"); }
                case ParamType.Frames: return "…";
                case ParamType.Shortcuts: { var l = v as System.Collections.ICollection; return L.Count(l != null ? l.Count : 0, "1 list", "{0} lists"); }
                default: return Convert.ToString(v, CultureInfo.InvariantCulture);
            }
        }

        /// <summary>What a setting takes, in a few words: "1 to 10 s", "on, off", "#rrggbb".</summary>
        public static string Takes(ParamSpec p)
        {
            switch (p.Type)
            {
                case ParamType.Number:
                case ParamType.Angle: return L.F("{0} to {1}", L.Num(p.Min, "0.###"), L.Num(p.Max, "0.###", p.Unit));
                case ParamType.Bool: return "on, off";
                case ParamType.Color: return L.T("a color");
                case ParamType.ColorList: return L.F("up to {0} colors: red,#00ff80,blue - or a theme: ocean", (int)p.Max);
                case ParamType.Enum: return string.Join(", ", p.Options);
                case ParamType.Steps: return L.T("colors with their seconds: red:1,blue:0.5");
                case ParamType.Text: return L.T("a text");
                default: return L.T("in the app's window");
            }
        }

        /// <summary>
        /// LEDs of a zone by what is typed, more of them with commas between: on a keyboard a group of keys ("wasd", "arrows"),
        /// a key by its legend ("esc", "f5", "3") or a range of them ("f1-f4", "1-5"), elsewhere a LED by its place ("3",
        /// "1-10"); on both a LED by its id ("0x1E"). null = all.
        /// </summary>
        public static List<int> Leds(ZoneInfo z, string text)
        {
            if (string.IsNullOrWhiteSpace(text) || string.Equals(text, "all", StringComparison.OrdinalIgnoreCase)) return null;
            var result = new List<int>();
            foreach (string part in text.Split(','))
            {
                string s = part.Trim();
                if (s.Length == 0) continue;
                List<int> found = ById(z, s) ?? (z.Layout != null ? Keys(z.Layout, s) : Places(z, s));
                if (found == null)
                    throw new CommandException(z.Layout != null ? L.F("\"{0}\" is no key of the {1}: a key by its legend (esc, f5), a range of them (f1-f4), or a group ({2}).", s, ZoneText.InSentence(z), string.Join(", ", KeyboardLayout.GroupNames))
                                                                : L.F("\"{0}\" is no light of the {1}: 1 to {2}, or a range of them (1-5).", s, ZoneText.InSentence(z), z.Leds.Length), 2);
                foreach (int id in found) if (!result.Contains(id)) result.Add(id);
            }
            return result;
        }

        static List<int> ById(ZoneInfo z, string s)
        {
            int id;
            if (!s.StartsWith("0x", StringComparison.OrdinalIgnoreCase) || !int.TryParse(s.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out id)) return null;
            foreach (RgbManagerForMsiLaptops.Core.LedPoint p in z.Leds) if (p.Id == id) return new List<int> { id };
            return null;
        }

        static List<int> Keys(KeyboardLayout k, string s)
        {
            foreach (string g in KeyboardLayout.GroupNames) if (string.Equals(g, s, StringComparison.OrdinalIgnoreCase)) return k.KeyGroup(g);
            List<int> one = Legend(k, s);
            if (one != null) return one;
            // "f1-f4", "1-5": the same letters before two numbers
            int dash = s.IndexOf('-', 1);
            if (dash < 0) return null;
            string from = s.Substring(0, dash), to = s.Substring(dash + 1);
            string word = from.TrimEnd("0123456789".ToCharArray());
            int a, b;
            if (!to.StartsWith(word, StringComparison.OrdinalIgnoreCase) || !int.TryParse(from.AsSpan(word.Length), NumberStyles.None, CultureInfo.InvariantCulture, out a)
                || !int.TryParse(to.AsSpan(word.Length), NumberStyles.None, CultureInfo.InvariantCulture, out b) || b < a || b - a > 100) return null;
            var all = new List<int>();
            for (int i = a; i <= b; i++)
            {
                List<int> l = Legend(k, word + i.ToString(CultureInfo.InvariantCulture));
                if (l == null) return null;
                all.AddRange(l);
            }
            return all;
        }

        /// <summary>The keys with this legend: "0" is one above the letters and one of the number pad.</summary>
        static List<int> Legend(KeyboardLayout k, string s)
        {
            var found = new List<int>();
            foreach (KeyDef d in k.Keys) if (d.Code >= 0 && string.Equals(d.Label, s, StringComparison.OrdinalIgnoreCase) && !found.Contains(d.Code)) found.Add(d.Code);
            return found.Count > 0 ? found : null;
        }

        static List<int> Places(ZoneInfo z, string s)
        {
            int a, b;
            string[] ends = s.Split('-');
            if (ends.Length > 2 || !int.TryParse(ends[0], NumberStyles.None, CultureInfo.InvariantCulture, out a)) return null;
            b = a;
            if (ends.Length == 2 && !int.TryParse(ends[1], NumberStyles.None, CultureInfo.InvariantCulture, out b)) return null;
            if (a < 1 || b < a || b > z.Leds.Length) return null;
            var l = new List<int>();
            for (int i = a; i <= b; i++) l.Add(z.Leds[i - 1].Id);
            return l;
        }

        /// <summary>"fade", "fade:0.5", "wipe:1:left" as an entrance or an exit; "none" for none.</summary>
        public static LayerTransition Transition(string key, string text, ZoneType zone)
        {
            string[] parts = text.Split(':');
            string kind = Choice(key, parts[0], TransitionKinds.For(zone), null);
            if (kind == TransitionKinds.None) return null;
            string[] directions = TransitionKinds.Directions(kind, zone);
            // more than it takes: "fade:0.5:left" was answered with a list of no directions, "wipe:1:left:3" was taken
            if (parts.Length > (directions.Length > 0 ? 3 : 2)) throw new CommandException(L.F("Like this: rmfml {0}", "<zone> set 1 " + key + "=" + kind + ":0.5" + (directions.Length > 0 ? ":" + directions[0] : "")), 2);
            double seconds = TransitionKinds.DefaultSeconds;
            if (parts.Length > 1 && (!Number(parts[1], out seconds) || seconds < TransitionKinds.MinSeconds || seconds > TransitionKinds.MaxSeconds))
                throw new CommandException(L.F("{0} is a number from {1} to {2}.", key, L.Num(TransitionKinds.MinSeconds, "0.#"), L.Num(TransitionKinds.MaxSeconds, "0.#", "s")), 2);
            string direction = parts.Length > 2 ? Choice(key, parts[2], directions, null) : "";
            return new LayerTransition(kind, seconds, direction);
        }

        /// <summary>"mon-fri", "sat,sun", "every" as the schedule's days (bit 0 = Monday).</summary>
        public static int Days(string text)
        {
            string[] names = { "mon", "tue", "wed", "thu", "fri", "sat", "sun" };
            string t = text.Trim().ToLowerInvariant();
            if (t == "every" || t == "all" || t == "daily") return 127;
            if (t == "weekdays") return 31;
            if (t == "weekend") return 96;
            int days = 0;
            foreach (string part in t.Split(','))
            {
                string[] ends = part.Trim().Split('-');
                int a = Array.FindIndex(names, n => ends[0].StartsWith(n, StringComparison.Ordinal)), b = ends.Length > 1 ? Array.FindIndex(names, n => ends[1].StartsWith(n, StringComparison.Ordinal)) : a;
                if (a < 0 || b < 0 || ends.Length > 2) throw new CommandException(L.F("\"{0}\" are no days: every, weekdays, weekend, or mon,wed and mon-fri.", text), 2);
                for (int d = a; ; d = (d + 1) % 7) { days |= 1 << d; if (d == b) break; }
            }
            return days;
        }

        public static string DaysShown(int days)
        {
            if (days == 127) return "every";
            if (days == 31) return "weekdays";
            if (days == 96) return "weekend";
            string[] names = { "mon", "tue", "wed", "thu", "fri", "sat", "sun" };
            var sb = new StringBuilder();
            for (int i = 0; i < 7; i++) if ((days & (1 << i)) != 0) sb.Append(sb.Length > 0 ? "," : "").Append(names[i]);
            return sb.ToString();
        }
    }
}
