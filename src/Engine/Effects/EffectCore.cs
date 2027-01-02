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
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using RgbManagerForMsiLaptops.Core;

namespace RgbManagerForMsiLaptops.Engine
{
    [Flags]
    public enum EffectCaps
    {
        None = 0,
        Software = 1,   // can be rendered frame by frame (streamed to a device that takes frames)
        // the device plays it by itself: an in-device program (DeviceProgram, IHardwareEffect) or its own key reaction
        // (IReactiveEffect: Reactive typing, a table with no program). It named the program alone;
        // the compositor and the zone page read the flag with either interface.
        Hardware = 2,
        Static = 4      // output never changes over time (can be written as a static table)
    }

    public enum ParamType
    {
        Number,     // double with Min/Max/Step (slider + numeric box)
        Bool,       // toggle
        Color,      // "#rrggbb"
        ColorList,  // list of "#rrggbb"
        Enum,       // one of Options (string)
        Angle,      // 0..360 degrees (Number with a dial)
        Text,       // free text
        KeyMap,     // Dictionary<idHex, "#rrggbb"> — edited through the live view, not a generic control
        Frames,     // frame animation data — edited through the frame editor
        Shortcuts,  // list of ShortcutList objects - edited through the list's own dialog
        Steps,      // list of { color: "#rrggbb", seconds: double } — the steps of a custom hardware program
        Note,       // UI only, no value: a line of information with an exclamation mark in front (Label = the text)
        Action      // UI only, no value: a button (Label = its caption); the panel raises ActionRequested with the key
    }

    /// <summary>Describes one adjustable parameter of an effect. The UI is generated from these.</summary>
    public class ParamSpec
    {
        public string Key;
        public string Label;
        public ParamType Type;
        public object Default;         // double / bool / string / string[] (ColorList) / null
        public double Min, Max, Step;
        public string Unit;            // "s", "%", "×", "keys"…
        public string[] Options;       // Enum values (stored value)
        public string[] OptionLabels;  // Enum display labels (same length as Options)
        public string Description;     // what it does, in the explain mode
        public string Group;           // optional group header in the panel
        public bool Disabled;                // UI only: the row is shown but cannot be changed (the reason is given in a Note row next to it)
        public string[] Signals;             // the feature shows one of these signals (any of them is enough), null = it needs none
        // SignalReason went: the reason a blocked option shows is its signal driver's (Capabilities.OfParam) -
        // the effects' own sentences named MSI's embedded controller whichever driver gave the signal
        /// <summary>
        /// Words that go into Label's {0}, {1} … as they are, after Label is translated: what
        /// the language pack cannot hold because the zone or a driver brings it - a key's legend from the zone's package
        /// ("Mute ({0})" + "F1"), a performance mode's name in the language of the pages ("{0}" + "Ekstrem Performans").
        /// Null = Label is shown translated, as it is. Only an IZoneParams effect's rows for one zone carry them.
        /// </summary>
        public string[] LabelArgs;
        /// <summary>The setting this one depends on, and the values of it with which it does something (When); null = it always does.</summary>
        public string WhenKey;
        string[] WhenValues;

        public static ParamSpec Number(string key, string label, double def, double min, double max, double step, string unit, string desc)
        {
            var p = new ParamSpec(); p.Key = key; p.Label = label; p.Type = ParamType.Number; p.Default = def; p.Min = min; p.Max = max; p.Step = step; p.Unit = unit; p.Description = desc; return p;
        }
        public static ParamSpec Bool(string key, string label, bool def, string desc)
        {
            var p = new ParamSpec(); p.Key = key; p.Label = label; p.Type = ParamType.Bool; p.Default = def; p.Description = desc; return p;
        }
        public static ParamSpec Color(string key, string label, string def, string desc)
        {
            var p = new ParamSpec(); p.Key = key; p.Label = label; p.Type = ParamType.Color; p.Default = def; p.Description = desc; return p;
        }
        public static ParamSpec Colors(string key, string label, string[] def, string desc)
        {
            var p = new ParamSpec(); p.Key = key; p.Label = label; p.Type = ParamType.ColorList; p.Default = def; p.Min = 1; p.Max = MaxColors; p.Description = desc; return p;
        }
        /// <summary>The most colors a color list holds (the panel's editor stops there).</summary>
        public const int MaxColors = 16;
        /// <summary>What each choice of an Enum is, beside its label: the explain mode shows it with the pointer on the choice in the open list. null: the setting's description under the choice's name.</summary>
        public string[] OptionHelp;
        /// <summary>Gives the choices of an Enum words of their own (OptionHelp), one for each option, in their order.</summary>
        public ParamSpec Explains(params string[] texts) { OptionHelp = texts; return this; }

        public static ParamSpec Enum(string key, string label, string def, string[] options, string[] labels, string desc)
        {
            var p = new ParamSpec(); p.Key = key; p.Label = label; p.Type = ParamType.Enum; p.Default = def; p.Options = options; p.OptionLabels = labels ?? options; p.Description = desc; return p;
        }
        public static ParamSpec Angle(string key, string label, double def, string desc)
        {
            var p = new ParamSpec(); p.Key = key; p.Label = label; p.Type = ParamType.Angle; p.Default = def; p.Min = 0; p.Max = 360; p.Step = 1; p.Unit = "°"; p.Description = desc; return p;
        }
        public static ParamSpec Text(string key, string label, string def, string desc)
        {
            var p = new ParamSpec(); p.Key = key; p.Label = label; p.Type = ParamType.Text; p.Default = def; p.Description = desc; return p;
        }
        public static ParamSpec KeyMap(string key, string label, string desc)
        {
            var p = new ParamSpec(); p.Key = key; p.Label = label; p.Type = ParamType.KeyMap; p.Description = desc; return p;
        }
        public static ParamSpec Frames(string key, string label, string desc)
        {
            var p = new ParamSpec(); p.Key = key; p.Label = label; p.Type = ParamType.Frames; p.Description = desc; return p;
        }
        /// <summary>Lists of shortcuts (ShortcutList), edited one by one in a dialog with the keyboard's picture.</summary>
        public static ParamSpec Shortcuts(string key, string label, string desc)
        {
            var p = new ParamSpec(); p.Key = key; p.Label = label; p.Type = ParamType.Shortcuts; p.Description = desc; return p;
        }
        /// <summary>Step list of a custom hardware program (edited with the step editor); Max = the step limit.</summary>
        public static ParamSpec Steps(string key, string label, int max, string desc)
        {
            var p = new ParamSpec(); p.Key = key; p.Label = label; p.Type = ParamType.Steps; p.Min = 1; p.Max = max; p.Description = desc; return p;
        }

        /// <summary>UI only (no value): a note across the panel, with an exclamation mark in front of it.</summary>
        public static ParamSpec Note(string key, string text)
        {
            var p = new ParamSpec(); p.Key = key; p.Label = text; p.Type = ParamType.Note; return p;
        }
        /// <summary>UI only (no value): a button; a click raises the panel's ActionRequested with the key.</summary>
        public static ParamSpec Action(string key, string label, string desc)
        {
            var p = new ParamSpec(); p.Key = key; p.Label = label; p.Type = ParamType.Action; p.Description = desc; return p;
        }

        public ParamSpec InGroup(string group) { Group = group; return this; }
        /// <summary>
        /// A color list that holds at most n colors (the list editor stops there): for an effect that
        /// uses only its first n - until then the editor took 16 and the rest were dropped without a word.
        /// </summary>
        public ParamSpec UpTo(int n) { Max = Math.Max(1, Math.Min(MaxColors, n)); return this; }
        /// <summary>UI only: shows the row dimmed and unchangeable.</summary>
        public ParamSpec AsDisabled(bool disabled) { Disabled = disabled; return this; }
        /// <summary>
        /// Marks a parameter whose feature shows a signal: where the signal's
        /// driver is there but blocked - it needs administrator rights the app does not have - the panel dims the row and
        /// explains on a click with the driver's own reason; where no driver can read it the feature is not offered at
        /// all (Capabilities.OfParam). Standard signal names only: the reason the call took first is the
        /// driver's now.
        /// </summary>
        public ParamSpec NeedsSignal(params string[] signals) { Signals = signals; return this; }
        /// <summary>
        /// The setting does something only while another one - a choice or a switch ("true", "false") - has one
        /// of these values: the panel shows its row then (Applies). Until then every gauge offered the direction of a fill
        /// with a display that does not fill, and the clock the color of seconds it did not show.
        /// </summary>
        public ParamSpec When(string key, params string[] values) { WhenKey = key; WhenValues = values; return this; }
        /// <summary>The same condition as another setting's.</summary>
        public ParamSpec WhenAs(ParamSpec other) { WhenKey = other.WhenKey; WhenValues = other.WhenValues; return this; }
        /// <summary>Whether a setting does something with these values (When). A condition on a setting the zone does not offer is met: what is left is what the zone shows.</summary>
        public static bool Applies(ParamSpec spec, ParamSpec[] specs, EffectParams values)
        {
            if (spec.WhenKey == null) return true;
            foreach (ParamSpec s in specs)
            {
                if (s == null || s.Key != spec.WhenKey) continue;
                string now = s.Type == ParamType.Bool ? (values.Bool(s.Key, (bool)s.Default) ? "true" : "false") : values.Enum(s.Key, (string)s.Default, s.Options);
                return Array.IndexOf(spec.WhenValues, now) >= 0;
            }
            return true;
        }
        /// <summary>What a zone must have for the setting to do something there: 0 = any zone, Row = more than one light, Area = rows and columns.</summary>
        public int Zone;
        public const int Row = 1, Area = 2;
        /// <summary>A setting a single light has no use for (where something stands, how wide it is, which way it runs).</summary>
        public ParamSpec OnRow() { Zone = Row; return this; }
        /// <summary>A setting only a zone with rows and columns has a use for (what is above what).</summary>
        public ParamSpec OnArea() { Zone = Area; return this; }
        /// <summary>The one choice of an Enum that is written in large digits: a zone without room for two of them is not offered it (LargeDigits.Fit; null = none).</summary>
        string DigitsOption;
        public ParamSpec OnDigits(string option) { DigitsOption = option; return this; }
        /// <summary>The choices of an Enum that only a zone with rows and columns has (a wave down the height): a strip is offered the others.</summary>
        string[] AreaOptions;
        public ParamSpec OptionsOnArea(params string[] options) { AreaOptions = options; return this; }
        /// <summary>The setting as a zone offers it: itself, or a copy without the choices the zone has no room for.</summary>
        public ParamSpec For(ZoneInfo zone)
        {
            if (zone == null) return this;
            bool digits = DigitsOption != null && !LargeDigits.Fit(zone, 2), line = AreaOptions != null && !zone.Is2D;
            if (!digits && !line) return this;
            ParamSpec p = Copy();
            var options = new List<string>(); var labels = new List<string>();
            for (int i = 0; i < Options.Length; i++)
            {
                if ((digits && Options[i] == DigitsOption) || (line && Array.IndexOf(AreaOptions, Options[i]) >= 0)) continue;
                options.Add(Options[i]); labels.Add(OptionLabels[i]);
            }
            p.Options = options.ToArray(); p.OptionLabels = labels.ToArray();
            return p;
        }
        /// <summary>A copy to name for one zone (IZoneParams): the effect's own list stays as it is.</summary>
        public ParamSpec Copy() { return (ParamSpec)MemberwiseClone(); }
        /// <summary>The row's label as a pattern with the zone's or a driver's words in it (LabelArgs).</summary>
        public ParamSpec Named(string label, params string[] args) { Label = label; LabelArgs = args; return this; }
    }

    /// <summary>
    /// An effect whose settings depend on the zone and the machine: which rows a zone offers
    /// at all, and names made of the zone's own words (a key's legend from its package: "Mute") or of a signal
    /// driver's (one color row per performance mode, named in the language of the pages). Params stays the effect's
    /// whole list with every default - what the profiles, the stack and the tests read; ParamsFor gives the rows the
    /// settings panel shows for one zone (EffectRegistry.ParamsFor). Until then a row's name was a fixed text, so the
    /// lock-key effect named the reference laptop's keys ("Mute") on every keyboard.
    /// </summary>
    public interface IZoneParams : IEffect
    {
        /// <param name="zone">the zone the layer is on (its keys: zone.Layout)</param>
        /// <param name="language">the language of the pages ("tr"; "" = English): a driver's names for values come in it</param>
        ParamSpec[] ParamsFor(ZoneInfo zone, string language);
    }

    /// <summary>
    /// Read-only, JSON-shaped parameter bag (Dictionary&lt;string, object&gt; as Json reads it: numbers as double - as int
    /// where the default profiles write them so -, bool, string, List&lt;object&gt; or an array, Dictionary&lt;string, object&gt;).
    /// </summary>
    public class EffectParams
    {
        readonly Dictionary<string, object> _d;
        public EffectParams(Dictionary<string, object> d) { _d = d ?? new Dictionary<string, object>(); }
        public Dictionary<string, object> Raw { get { return _d; } }

        /// <summary>
        /// A number from the layer parameters, or def. Non-finite values are rejected: NaN survives every
        /// Clamp/Math.Max (all comparisons against it are false) and would reach the gradient helpers, where
        /// (int)Math.Floor(NaN) is int.MinValue and indexes the color list out of range. A hand-edited or
        /// externally generated profile can carry the quoted string "NaN", which double.TryParse accepts. Text is a
        /// number only in the invariant form (NumberOf, TryNumber).
        /// </summary>
        public double Num(string name, double def)
        {
            object v;
            return _d.TryGetValue(name, out v) ? NumberOf(v, def) : def;
        }

        /// <summary>
        /// A JSON-shaped value as a finite number, or def: what TryNumber reads, unless it is not
        /// finite (NaN, infinity - see Num). The one reader of a number of a layer's parameters and of the values inside
        /// them (a custom program's step seconds, a frame's duration) - and of the settings panel that shows them.
        /// </summary>
        public static double NumberOf(object v, double def)
        {
            double d;
            return TryNumber(v, out d) ? Finite(d, def) : def;
        }

        /// <summary>
        /// A JSON-shaped value as a number: a number type as it is; text only in the invariant form
        /// of a number (NumberStyles.Float: "1.5", "-2", "1e3" - with no thousands separator: "1,5" is no number); anything
        /// else that converts to one (a bool is 1 or 0). false for null and for anything that is not a number. Text was
        /// tried a second time with Convert.ToDouble, whose number styles take thousands separators: "1,5" - a Turkish
        /// Windows' 1.5 typed into a hand-edited or imported profile - was read as 15 and played at its setting's top.
        /// </summary>
        public static bool TryNumber(object v, out double d)
        {
            d = 0;
            if (v == null) return false;
            if (v is double) { d = (double)v; return true; }
            if (v is int) { d = (int)v; return true; }
            if (v is long) { d = (long)v; return true; }
            if (v is float) { d = (float)v; return true; }
            string s = v as string;
            if (s != null) return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out d);
            try { d = Convert.ToDouble(v, CultureInfo.InvariantCulture); return true; }
            catch { d = 0; return false; }
        }

        static double Finite(double d, double def) { return double.IsNaN(d) || double.IsInfinity(d) ? def : d; }

        /// <summary>
        /// A whole number from the layer parameters, or def: the number rounded to the nearest whole one, a half away from
        /// zero (2.5 is 3, 3.5 is 4, -2.5 is -3), within int's range. A half went to the even
        /// one (Math.Round's default: 2.5 was 2, 3.5 was 4), where the settings panel's slider shows the value a half step up
        /// (Slider.Snap): a count of 2.5 in a hand-edited or imported profile showed 3 on the panel and
        /// played 2. Juggle and Eyes in the dark read their counts here too since then: they cut theirs off with (int) (2.6
        /// played 2 dots, where Fireflies, which read its count here, played 3).
        /// </summary>
        public int Int(string name, int def)
        {
            double d = Num(name, def);
            if (d > int.MaxValue) return int.MaxValue;
            if (d < int.MinValue) return int.MinValue;
            return (int)Math.Round(d, MidpointRounding.AwayFromZero);
        }

        public bool Bool(string name, bool def)
        {
            object v;
            if (_d.TryGetValue(name, out v) && v != null)
            {
                if (v is bool) return (bool)v;
                string s = v as string;
                if (s != null) { if (s == "true" || s == "1") return true; if (s == "false" || s == "0") return false; }
            }
            return def;
        }

        public string Str(string name, string def)
        {
            object v;
            if (_d.TryGetValue(name, out v) && v is string) return (string)v;
            return def;
        }

        /// <summary>Returns the stored enum value if it is one of the allowed options, else def.</summary>
        public string Enum(string name, string def, string[] options)
        {
            string s = Str(name, def);
            if (options != null) { foreach (string o in options) if (o == s) return s; return def; }
            return s;
        }

        int[] Color(string name, int[] def)
        {
            object v;
            if (_d.TryGetValue(name, out v) && v is string) { int[] c = ParseHex((string)v); if (c != null) return c; }
            return def;
        }

        public int[] Color(string name, string defHex) { return Color(name, ParseHex(defHex) ?? new int[] { 255, 255, 255 }); }

        List<int[]> Colors(string name, List<int[]> def)
        {
            object v;
            if (_d.TryGetValue(name, out v))
            {
                IEnumerable e = v as IEnumerable;
                if (e != null && !(v is string))
                {
                    var list = new List<int[]>();
                    foreach (object o in e) { int[] c = ParseHex(o as string); if (c != null) list.Add(c); }
                    if (list.Count > 0) return list;
                }
            }
            return def;
        }

        public List<int[]> Colors(string name, string[] defHex)
        {
            var def = new List<int[]>();
            if (defHex != null) foreach (string h in defHex) { int[] c = ParseHex(h); if (c != null) def.Add(c); }
            if (def.Count == 0) def.Add(new int[] { 255, 255, 255 });
            return Colors(name, def);
        }

        public Dictionary<string, object> Map(string name)
        {
            object v;
            if (_d.TryGetValue(name, out v)) return v as Dictionary<string, object>;
            return null;
        }

        /// <summary>Returns the value as a list of objects (List&lt;object&gt; or an array), or null.</summary>
        public List<object> List(string name)
        {
            object v;
            if (!_d.TryGetValue(name, out v) || v == null || v is string) return null;
            IEnumerable e = v as IEnumerable;
            if (e == null) return null;
            var list = new List<object>();
            foreach (object o in e) list.Add(o);
            return list;
        }

        /// <summary>
        /// "#rrggbb" (or "rrggbb", white space around it allowed) as (r, g, b); null for anything else.
        /// Six hexadecimal digits and nothing between them: each pair was read with NumberStyles.HexNumber, which lets white
        /// space lead and trail, so "ff 000" was red and "#12 345" 18,3,69 - a damaged color of a profile played as another
        /// color, where "not a color" falls back on the setting's default.
        /// </summary>
        public static int[] ParseHex(string s)
        {
            if (string.IsNullOrEmpty(s)) return null;
            s = s.Trim().TrimStart('#');
            int v;
            if (s.Length != 6 || !int.TryParse(s, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out v)) return null;
            return new int[] { (v >> 16) & 0xff, (v >> 8) & 0xff, v & 0xff };
        }

        public static string ToHex(int r, int g, int b)
        {
            return "#" + EffectSupport.ClampByte(r).ToString("x2") + EffectSupport.ClampByte(g).ToString("x2") + EffectSupport.ClampByte(b).ToString("x2");
        }

        public static string ToHex(int[] c) { return ToHex(c[0], c[1], c[2]); }

        /// <summary>
        /// Builds a parameter dictionary holding every spec's default value - a copy of each (Json.CloneValue: a string[]
        /// becomes a List&lt;object&gt; of its strings, a list is copied through). Only a string[] default
        /// was copied: a list default - the custom program's steps, one static list shared as read-only - went by reference
        /// into every layer made with it, and into every layer reset to it.
        /// </summary>
        public static Dictionary<string, object> Defaults(ParamSpec[] specs)
        {
            var d = new Dictionary<string, object>();
            if (specs == null) return d;
            foreach (ParamSpec s in specs)
            {
                if (s == null || s.Default == null) continue;
                d[s.Key] = Json.CloneValue(s.Default);
            }
            return d;
        }

        /// <summary>
        /// Returns a copy of prm with missing keys filled from the specs' defaults, every Number parameter within its
        /// spec's range and every color list at most its spec's Max colors long. The spec is the one range of
        /// a parameter: the slider keeps a value in it, but a hand-edited or imported profile can hold any number, and the
        /// effects' own clamps differed from their specs - such a value played one way in the stream and another in the
        /// device's program. A color list's length is a range too (ParamSpec.MaxColors, or UpTo:
        /// the list editor stops there): a longer list of such a profile was cut by some effects' streams and programs
        /// and not by others' - Aurora's and Chevron's streams played every color of it where their programs played the
        /// first 16, and the streams of Radial waves, Ripple, Starlight, Dissolve, Eyes in the dark, Glitch, Gradient scroll
        /// and Juggle all of them (ColorsUpTo).
        /// Everything that renders or compiles a layer (the compositor, StillBuilder, the triggers' cycle lengths, the
        /// panels) reads its parameters through here.
        /// </summary>
        public static Dictionary<string, object> WithDefaults(Dictionary<string, object> prm, ParamSpec[] specs)
        {
            Dictionary<string, object> d = Defaults(specs);
            if (prm != null) foreach (var kv in prm) d[kv.Key] = kv.Value;
            if (specs != null)
            {
                var read = new EffectParams(d);
                foreach (ParamSpec s in specs)
                {
                    if (s == null || !d.ContainsKey(s.Key)) continue;
                    object cut;
                    if (s.Type == ParamType.ColorList && ColorsUpTo(d[s.Key], (int)s.Max, out cut)) { d[s.Key] = cut; continue; }
                    if (s.Type != ParamType.Number || !(s.Max > s.Min)) continue;
                    double v = read.Num(s.Key, double.NaN);
                    if (double.IsNaN(v)) continue;   // not a number: the effect falls back on its default when it reads it
                    if (v < s.Min) d[s.Key] = s.Min;
                    else if (v > s.Max) d[s.Key] = s.Max;
                }
            }
            return d;
        }

        /// <summary>
        /// The first `most` colors of a color list's stored value as a new list, when it holds more
        /// colors than that; false when it holds no more, or is no list - the value then stays as it is (the caller's own,
        /// never changed). What is no color is left out on the way, as Colors leaves it out.
        /// </summary>
        static bool ColorsUpTo(object v, int most, out object cut)
        {
            cut = null;
            IEnumerable e = v as IEnumerable;
            if (e == null || v is string || most < 1) return false;
            var kept = new List<object>();
            foreach (object o in e)
            {
                if (ParseHex(o as string) == null) continue;
                if (kept.Count == most) { cut = kept; return true; }
                kept.Add(o);
            }
            return false;
        }
    }

    /// <summary>
    /// Per-layer scratch state that survives between frames. The compositor gives a layer a fresh one when its effect
    /// changes, when the layer (re)enters the stack (switched on, its trigger fired) or a trigger starts a new pass of it
    /// (Compositor.RestartGroup), and when its parameters change - except for an IKeepsStateOnEdit effect, which keeps
    /// its state through an edit and only sees ParamsVersion go up.
    /// </summary>
    public class EffectState
    {
        public Random Rnd = NewRandom();

        /// <summary>
        /// Test harness only (tools/golden-trace, and the loop self-test's deck tests): when not 0,
        /// every new layer state draws its random numbers from this seed, so a stack with random effects compiles to the
        /// same bytes on every run. The app never sets it.
        /// </summary>
        public static int TestSeed;

        /// <summary>
        /// A seed of its own for every state: new Random() seeds from the millisecond clock,
        /// and the states of one design are made within the same millisecond (Compositor.Build) - two random layers of
        /// one stack (two Starlight layers in two colors) drew the same numbers and twinkled at the very same LEDs, the
        /// upper one covering the lower.
        /// </summary>
        static Random NewRandom()
        {
            int s = TestSeed;
            if (s != 0) return new Random(s);
            return new Random(unchecked(Environment.TickCount * 31 + System.Threading.Interlocked.Increment(ref _seedCounter) * 7919));
        }
        static int _seedCounter;
        public double[] A, B, C;
        public double LastT;
        public int Tag;
        public object Extra;
        public long ParamsVersion;   // set by the compositor; effects may compare it to detect parameter edits
        public double[] Slew;        // the previous output of EffectSupport.SlewLimit (per channel), or null
    }

    /// <summary>
    /// The key events an input-driven effect sees in one frame: every press / release since the previous frame
    /// of the same layer stack (oldest first), the keys held down right now and a few rolling statistics. Filled
    /// by the compositor from the InputState bus; empty (Count = 0, Held = null) when no key input is available.
    /// Reused every frame — never keep a reference across frames.
    /// </summary>
    public sealed class InputFrame
    {
        public const int MaxEvents = 64;

        public int Count;                                    // events in Led / Down / Age / X / Y
        public readonly int[] Led = new int[MaxEvents];      // LED index of the key; -1 = a key without a LED (e.g. the reference keyboard's space bar)
        public readonly bool[] Down = new bool[MaxEvents];   // true = pressed, false = released
        public readonly double[] Age = new double[MaxEvents];// seconds since the event
        public readonly float[] X = new float[MaxEvents];    // position of the key (LedPoint.X / .Y units) — valid for every event, LED or not
        public readonly float[] Y = new float[MaxEvents];
        public readonly float[] HalfW = new float[MaxEvents];// half the key's width in X units: a wide key (the space bar) reacts along its whole length
        public bool[] Held;                                  // per LED: currently pressed (null when unknown)
        public bool[] VirtualHeld;                           // per virtual (LED-less) key: currently pressed (null when unknown)
        public double LastPressAge = 1e9;                    // seconds since the last key-down of any key
        public double PressesPerMinute;                      // key-downs in the last 60 seconds

        public void Clear() { Count = 0; }

        /// <summary>
        /// Distance (in aspect-corrected units, x already multiplied by aspect) from a LED to a key drawn as a
        /// horizontal segment of half-width halfW around (cx, cy) — a point when halfW is 0. Effects use it so a
        /// wide key ripples, flashes and glows along its whole length instead of from its centre only.
        /// </summary>
        public static double SegmentDistance(double lx, double ly, double cx, double cy, double halfW)
        {
            double dx = Math.Abs(lx - cx) - halfW; if (dx < 0) dx = 0;
            double dy = ly - cy;
            return Math.Sqrt(dx * dx + dy * dy);
        }
    }

    /// <summary>Everything an effect needs to render one frame.</summary>
    public class RenderContext
    {
        public LedPoint[] Leds;     // LED positions of the zone (all its LEDs, masks are applied by the compositor); a device may drive several zones
        public byte[] Rgb;          // output: Leds.Length * 3, pre-filled with black
        public double T;            // seconds since the layer (re)started
        public double Dt;           // seconds since the previous frame (0 on the first frame, clamped to 0.25)
        public EffectParams Params;
        public EffectState State;
        public ZoneInfo Zone;       // the zone the layer renders on: its shape, its size, its program limits
        public InputFrame Input;    // key events of this frame (IInputEffect layers); may be null
        /// <summary>
        /// The indices of the LEDs the layer covers, null = all of them. The compositor still applies the mask; a
        /// meter reads it to fill across the LEDs it was given (GaugeSteps), and
        /// the moving effects take their walls from these LEDs (EffectSupport.Extent / Track with the context) and
        /// work them out again when the array changes: the compositor keeps a layer's array while its mask stays the same
        /// and makes a new one when it changes (Compositor.Build), so an effect may tell a change by the reference. The
        /// picture DeckScenes draws for linked layers has the deck's indices of the LEDs those layers cover, on a deck of the
        /// link's own - null where they cover every LED.
        /// </summary>
        public int[] Mask;
        /// <summary>How much of the layer is there in this frame, 0..1. Set to 1 before every Render; an effect that shows itself only for a while lowers it - at 0 the layer is not there and what lies under it shows.</summary>
        public double Show = 1.0;
    }

    /// <summary>
    /// A layer that asks for frames of its own right now, beyond what its effect's IFrameRateHint asks for every layer
    /// of it: BurstFps = the frame rate the layer with this state wants now, 0 = nothing more. Two
    /// kinds use it. A STATIC effect that moves for a while (the battery gauge while the battery charges) - only a
    /// streamed zone plays that: the static evaluation (T = 0: the tables of Hardware mode) must not show the movement,
    /// or every frame of it would be a flash write. And an animated effect whose pace depends on what its layer shows
    /// right now: Key indicators while a key pulses (30 where their hint is 6), the volume and brightness meter while
    /// it shows, Fan speed's turning pattern (the full rate where its hint is a gauge's 20). It said "a STATIC effect"
    /// only, and the compositor's comments "a static layer". Asked for each layer, of its own state:
    /// the effects are shared by every layer, and a clock kept by the effect made a gauge that showed nothing moving ask
    /// for frames while another one moved.
    /// </summary>
    public interface IBurstAnimation : IEffect
    {
        double BurstFps(EffectState state);
    }

    /// <summary>
    /// An effect that is only there at times (the volume meter shows while the volume is turned) and hides
    /// itself through RenderContext.Show. ShowsWhenStill = whether the layer is part of the STILL picture of a
    /// design - what the device's memory holds in Hardware mode. When it is not, the hardware compiler leaves the
    /// LEDs to the layers under it: an animation the device plays there keeps playing.
    /// </summary>
    public interface ISelfShowing : IEffect
    {
        bool ShowsWhenStill(EffectParams p);
    }

    /// <summary>
    /// A software effect that reacts to key presses (ripples, glows, heatmaps…). While a layer with such an effect
    /// is in a design the app listens to the keyboard through RawInput (only key identities, no text) and hands
    /// the events over in RenderContext.Input. Keyboard only, streaming only.
    /// </summary>
    public interface IInputEffect : IEffect { }

    /// <summary>
    /// An effect that lights particular keys (the lock-key indicators: the lock keys, and the keys the zone's package
    /// names for the other states): it needs a keyboard zone. (Key presses need one too: IReactiveEffect and
    /// IInputEffect say so by themselves.)
    /// </summary>
    public interface IKeysEffect : IEffect { }

    /// <summary>
    /// An effect that shows what it shows key by key: a pressed key's own light and what starts from it (a
    /// glow, a ring, sparks, a cross, the typing's heat), a lock key's light. On a keyboard it needs a LED for every key:
    /// where one LED colors a zone of keys (KeyboardLayout.SharesLeds) a press would light the whole zone, and the app
    /// shows such an effect grayed out instead of playing what it can of it (Capabilities.NeedsKeyLeds -
    /// a picture in rows and columns, IRowsEffect, is drawn key by key too). The typing rate's gauge belongs to no key: it
    /// is not one.
    /// </summary>
    public interface IPerKeyEffect : IEffect { }

    /// <summary>
    /// An effect meant to sit ON TOP of other layers (its background is transparent black): applying it from the
    /// library stacks it above the existing layers with additive blending instead of replacing them.
    /// </summary>
    public interface IOverlayEffect : IEffect { }

    /// <summary>
    /// An effect whose running animation outlives a parameter edit: what is under way (a ripple's ring, a key's glow,
    /// a glitch block) keeps what it was born with, and only what starts after the edit takes the new settings - or, for
    /// the key effects of NewGameEffects (Key lightning, Key paint, Key drops, Key equalizer), what the typing made goes on
    /// and is drawn with the new look from the next frame (those draw a bolt's color, width and life,
    /// the drops' gravity, the paint's fade and the bars' colors from the settings in every frame). The
    /// compositor then keeps the layer's EffectState when only the parameters change - ParamsVersion goes up, so every
    /// EffectConfig is rebuilt - where every other effect gets a fresh state and starts afresh. Such an effect MUST
    /// size its state arrays by what it draws (the LED count, a fixed slot count, a column count checked each frame),
    /// never trust them to match the new parameters. (the effects had moved their live data out
    /// of the parameter cache, but an edited layer still got a new state, so the rings restarted all the same.)
    /// What a thing was born with is its look - its color, its place, its width -, kept beside
    /// the parameter cache (Reactive typing's press colors were the cache's, and a fading key switched to the new color
    /// half-way); how fast things go on - Key glow's fade, Key ripple's spread and life, Reactive typing's duration - is
    /// the cache's, read every frame: what is under way goes on at the edited pace.
    /// </summary>
    public interface IKeepsStateOnEdit : IEffect { }

    /// <summary>
    /// An effect that comes to an end - a countdown: an edit of its settings starts its layer's clock anew, where
    /// every other layer's runs on from where it was. A countdown that was over stayed over, whatever was set.
    /// </summary>
    public interface IStartsOnEdit : IEffect { }

    /// <summary>
    /// An effect whose saved settings had other keys or values in an earlier build: Upgrade turns
    /// a layer's parameters of that form into the present ones when a design is loaded (AppStore.NormalizeLayer), so the
    /// layer looks as it did. It runs on every load, so it leaves parameters of the present form as they are.
    /// </summary>
    public interface IUpgradesParams : IEffect
    {
        void Upgrade(Dictionary<string, object> p);
    }

    /// <summary>
    /// A software effect whose output changes slowly (a clock, an indicator): the render loop may stream it at
    /// MaxFps instead of the full rate when nothing faster is in the same stack, which keeps the CPU and the USB
    /// link quiet. Effects without this hint are rendered at the configured streaming rate.
    /// </summary>
    public interface IFrameRateHint : IEffect
    {
        double MaxFps { get; }
    }

    /// <summary>
    /// An effect with a natural pass: the seconds one pass takes with the given parameters (a sweep from edge to
    /// edge - and back when it bounces -, one greeting, one flash, one round through its colors, one loop of the
    /// frames). A trigger that plays its layers "once" or "N times", and a sequence step that plays "one pass", uses it
    /// to know when a pass is over and starts the next from T = 0 with a fresh state (Compositor.RestartGroup). So a
    /// pass is a whole loop: the frame at T = CycleSeconds is the frame at T = 0, and every frame a pass later is the
    /// frame it was - anything Render derives from floor(T / x) (a color index, a bounce direction, a picture) has gone
    /// round. Or it is the loop without the rest it ends in: from T = CycleSeconds on the effect stands still until it
    /// starts over as it started (a greeting and its pause), or for good (a greeting that stays lit).
    /// The effect self-test checks this for every effect with a pass on every zone shape (PassLoops). 0 = no natural
    /// pass. EffectBase implements it (returning 0); effects with a pass override CycleSeconds.
    /// The triggers count a pass up to TriggerEngine.EndlessPassSeconds (30 s): no pass, or a longer one, counts as
    /// endless and plays 30 s (it was 5 s for none, and a pass of any length counted whole) - except a pass that is the
    /// user's content, which plays whole (IContentPass).
    /// </summary>
    public interface ICycleLength
    {
        double CycleSeconds(EffectParams p, ZoneInfo zone);
    }

    /// <summary>
    /// An effect whose pass (ICycleLength) is content the user set - a timer's work period and
    /// break, a message, their own frames or color steps -, not the loop of an animation: a trigger's "once" or "N
    /// times" and a sequence step of "one pass" play it whole, however long it is (within a day). Any other pass counts
    /// only up to TriggerEngine.EndlessPassSeconds: a longer one counts that long, the upper limit - a slow sea's
    /// 31.4 s is an animation going round, a 25-minute work period is what the user asked for. The effect declares it;
    /// the engine asks for the declaration and never for effect ids.
    /// </summary>
    public interface IContentPass : ICycleLength
    {
    }

    /// <summary>
    /// A STATIC effect (EffectCaps.Static: a color table on a device that keeps colors) whose colors depend on
    /// something outside the design — the battery level, the time of day. The loop re-evaluates such a layer every
    /// RefreshSeconds; the device is rewritten only when the table actually changed (the writer compares bytes),
    /// so a gauge that moves in 5 % steps costs a handful of memory writes per battery cycle where the zone plays from
    /// its device's memory. In Auto mode a zone whose device takes a stream streams such a layer instead of writing a
    /// table (RenderLoop.ZoneMode).
    /// </summary>
    public interface IDynamicStatic : IEffect
    {
        double RefreshSeconds { get; }
    }

    /// <summary>
    /// An effect that shows a reading of the machine (the temperature, the fans, the battery): the signals it
    /// can show - ANY of them is enough (a temperature gauge can show the processor's or the graphics chip's). Where
    /// none of them can be read the effect has nothing to show (Capabilities.OfEffect).
    /// </summary>
    public interface INeedsSignals : IEffect
    {
        string[] Signals { get; }
    }

    public interface IEffect
    {
        string Id { get; }
        string Name { get; }
        string Category { get; }     // "Static", "Animated", "Hardware", "Reactive", "System", "Custom"
        string Description { get; }
        EffectCaps Caps { get; }
        ParamSpec[] Params { get; }
        void Render(RenderContext ctx);
    }

    /// <summary>An effect that can run inside the device as an in-device program (DeviceProgram). Render() must simulate the compiled program.</summary>
    public interface IHardwareEffect : IEffect
    {
        DeviceProgram Compile(EffectParams p, LedPoint[] leds, ZoneInfo zone, ProgramLimits limits);
    }

    /// <summary>
    /// A keyboard-only in-device key reaction (LightCaps.Reactive; e.g. table records of mode 8 on the SteelSeries
    /// controllers): every key rests at the base color (its Render output) and switches to the reactive color for
    /// ReactiveMs when it is pressed. No program.
    /// </summary>
    public interface IReactiveEffect : IEffect
    {
        /// <summary>Color a pressed key switches to (r, g, b).</summary>
        int[] ReactiveColor(EffectParams p);
        /// <summary>How long the reactive color stays (ms) as the layer asks it; the device's range (ProgramLimits.ClampReactiveMs) is applied by whoever writes it.</summary>
        int ReactiveMs(EffectParams p);
    }

    /// <summary>A device-side reactive effect whose press color differs per key (the table record carries one per key).</summary>
    public interface IReactivePerKey : IReactiveEffect
    {
        /// <summary>Press color of every LED, rgbOut = leds.Length × 3 (r, g, b), unscaled.</summary>
        void ReactiveColors(EffectParams p, LedPoint[] leds, byte[] rgbOut);
    }

    /// <summary>
    /// A software effect that can be approximated by ONE in-device program (DeviceProgram, optionally with the wave block) so
    /// the design keeps playing inside the controller when the app is not streaming (hardware mode, app exit).
    /// The approximation may be coarse (the program model's 160 ms ticks, 16 steps); exact hardware effects implement
    /// IHardwareEffect instead.
    /// </summary>
    public interface IHardwareApproximation : IEffect
    {
        DeviceProgram Approximate(EffectParams p, LedPoint[] leds, ZoneInfo zone, ProgramLimits limits);
    }

    public abstract class EffectBase : IEffect, ICycleLength
    {
        public abstract string Id { get; }
        public abstract string Name { get; }
        public virtual string Category { get { return "Animated"; } }
        public virtual string Description { get { return ""; } }
        public virtual EffectCaps Caps { get { return EffectCaps.Software; } }
        public abstract ParamSpec[] Params { get; }
        public abstract void Render(RenderContext ctx);

        /// <summary>Seconds of one natural pass of the effect (see ICycleLength); 0 = none.</summary>
        public virtual double CycleSeconds(EffectParams p, ZoneInfo zone) { return 0; }
    }

    /// <summary>
    /// Base for hardware effects: Render() evaluates the compiled DeviceProgram per LED with the
    /// simulated wave phase, so the preview matches the device.
    /// </summary>
    public abstract class HardwareEffectBase : EffectBase, IHardwareEffect, IHardwareApproximation
    {
        public override string Category { get { return "Hardware"; } }
        public override EffectCaps Caps { get { return EffectCaps.Hardware | EffectCaps.Software; } }

        public abstract DeviceProgram Compile(EffectParams p, LedPoint[] leds, ZoneInfo zone, ProgramLimits limits);

        /// <summary>Exact hardware effects are their own approximation.</summary>
        public DeviceProgram Approximate(EffectParams p, LedPoint[] leds, ZoneInfo zone, ProgramLimits limits) { return Compile(p, leds, zone, limits); }

        /// <summary>
        /// One pass of an in-device effect = one run through its program (the sum of its steps), fitted to the zone's
        /// device as Render plays it: the whole program, every color of it (Breathing gave one
        /// breath, and a trigger that starts every pass from T = 0 breathed the first color only).
        /// </summary>
        public override double CycleSeconds(EffectParams p, ZoneInfo zone)
        {
            try
            {
                ProgramLimits limits = EffectSupport.LimitsOf(zone);
                DeviceProgram prog = Compile(p, new LedPoint[0], zone, limits);
                if (prog == null || prog.Steps.Count == 0) return 0;
                prog.FitTo(limits);
                return prog.PeriodSeconds;
            }
            catch { return 0; }
        }

        public override void Render(RenderContext ctx)
        {
            DeviceProgram prog = ctx.State.Extra as DeviceProgram;
            if (prog == null)
            {
                ProgramLimits limits = EffectSupport.LimitsOf(ctx.Zone);
                prog = Compile(ctx.Params, ctx.Leds, ctx.Zone, limits);
                prog.FitTo(limits);   // the program the zone's device would play (StillBuilder fits it the same way)
                prog.Compile();
                ctx.State.Extra = prog;
            }
            LedPoint[] leds = ctx.Leds;
            for (int i = 0; i < leds.Length; i++)
            {
                double ph = prog.PhaseSecondsFor(leds[i]);
                prog.Evaluate(ctx.T, ph, ctx.Rgb, i * 3);
            }
        }
    }

    public static class ColorMath
    {
        public static void HsvToRgb(double h, double s, double v, byte[] outRgb, int off)
        {
            h = h % 360.0; if (h < 0) h += 360.0;
            double c = v * s;
            double x = c * (1 - Math.Abs((h / 60.0) % 2 - 1));
            double m = v - c;
            double r = 0, g = 0, b = 0;
            if (h < 60) { r = c; g = x; }
            else if (h < 120) { r = x; g = c; }
            else if (h < 180) { g = c; b = x; }
            else if (h < 240) { g = x; b = c; }
            else if (h < 300) { r = x; b = c; }
            else { r = c; b = x; }
            // clamped: a value a hair above 1 (rounding in the caller) would otherwise wrap 256 round to 0 - one black LED
            outRgb[off] = EffectSupport.ClampByte((int)Math.Round((r + m) * 255));
            outRgb[off + 1] = EffectSupport.ClampByte((int)Math.Round((g + m) * 255));
            outRgb[off + 2] = EffectSupport.ClampByte((int)Math.Round((b + m) * 255));
        }

        public static void RgbToHsv(int r, int g, int b, out double h, out double s, out double v)
        {
            double rf = r / 255.0, gf = g / 255.0, bf = b / 255.0;
            double max = Math.Max(rf, Math.Max(gf, bf)), min = Math.Min(rf, Math.Min(gf, bf));
            double d = max - min;
            v = max;
            s = max <= 0 ? 0 : d / max;
            if (d <= 0) h = 0;
            else if (max == rf) h = 60 * (((gf - bf) / d) % 6);
            else if (max == gf) h = 60 * ((bf - rf) / d + 2);
            else h = 60 * ((rf - gf) / d + 4);
            if (h < 0) h += 360;
        }

        /// <summary>Smooth, looping interpolation through a color list at position pos (0..1 = one full loop).</summary>
        public static void Gradient(List<int[]> colors, double pos, byte[] outRgb, int off)
        {
            if (colors == null || colors.Count == 0) { outRgb[off] = 255; outRgb[off + 1] = 255; outRgb[off + 2] = 255; return; }
            if (colors.Count == 1) { outRgb[off] = (byte)colors[0][0]; outRgb[off + 1] = (byte)colors[0][1]; outRgb[off + 2] = (byte)colors[0][2]; return; }
            if (double.IsNaN(pos) || double.IsInfinity(pos)) pos = 0;   // (a time divided by a speed of 0): Floor(NaN) as an index is int.MinValue
            pos = pos - Math.Floor(pos);
            double seg = pos * colors.Count;
            int i0 = (int)Math.Floor(seg) % colors.Count;
            int i1 = (i0 + 1) % colors.Count;
            double f = seg - Math.Floor(seg);
            int[] a = colors[i0], b = colors[i1];
            outRgb[off] = (byte)(a[0] + (b[0] - a[0]) * f);
            outRgb[off + 1] = (byte)(a[1] + (b[1] - a[1]) * f);
            outRgb[off + 2] = (byte)(a[2] + (b[2] - a[2]) * f);
        }

        /// <summary>Non-looping interpolation (pos 0 = first color, 1 = last color).</summary>
        public static void GradientClamped(List<int[]> colors, double pos, byte[] outRgb, int off)
        {
            if (colors == null || colors.Count == 0) { outRgb[off] = 255; outRgb[off + 1] = 255; outRgb[off + 2] = 255; return; }
            if (colors.Count == 1 || pos <= 0 || double.IsNaN(pos)) { outRgb[off] = (byte)colors[0][0]; outRgb[off + 1] = (byte)colors[0][1]; outRgb[off + 2] = (byte)colors[0][2]; return; }
            if (pos >= 1) { int[] l = colors[colors.Count - 1]; outRgb[off] = (byte)l[0]; outRgb[off + 1] = (byte)l[1]; outRgb[off + 2] = (byte)l[2]; return; }
            double seg = pos * (colors.Count - 1);
            int i0 = (int)Math.Floor(seg);
            double f = seg - i0;
            int[] a = colors[i0], b = colors[i0 + 1];
            outRgb[off] = (byte)(a[0] + (b[0] - a[0]) * f);
            outRgb[off + 1] = (byte)(a[1] + (b[1] - a[1]) * f);
            outRgb[off + 2] = (byte)(a[2] + (b[2] - a[2]) * f);
        }

        public static void Scale(byte[] rgb, int off, double k)
        {
            rgb[off] = EffectSupport.ClampByte((int)(rgb[off] * k));
            rgb[off + 1] = EffectSupport.ClampByte((int)(rgb[off + 1] * k));
            rgb[off + 2] = EffectSupport.ClampByte((int)(rgb[off + 2] * k));
        }

        public static void Set(byte[] rgb, int off, int[] c, double k)
        {
            rgb[off] = EffectSupport.ClampByte((int)(c[0] * k));
            rgb[off + 1] = EffectSupport.ClampByte((int)(c[1] * k));
            rgb[off + 2] = EffectSupport.ClampByte((int)(c[2] * k));
        }

        /// <summary>rgb = bg + c * k (clamped).</summary>
        public static void Blend(byte[] rgb, int off, int[] bg, int[] c, double k)
        {
            rgb[off] = EffectSupport.ClampByte((int)(bg[0] + c[0] * k));
            rgb[off + 1] = EffectSupport.ClampByte((int)(bg[1] + c[1] * k));
            rgb[off + 2] = EffectSupport.ClampByte((int)(bg[2] + c[2] * k));
        }

        /// <summary>
        /// Light over a background: rgb = bg × (1 - cover) + (r, g, b), clamped. (r, g, b) is the light
        /// of the things at a LED - their colors at their levels, summed - and cover their levels summed (1 and more hide
        /// the background). Over black it is the light as it is; over any other background the background gives way where
        /// the things are, as the device's program steps show them (EffectSupport.Toward) - added to it, a lit LED went past
        /// its color (on white every one vanished).
        /// </summary>
        public static void Light(byte[] rgb, int off, int[] bg, double r, double g, double b, double cover)
        {
            double keep = 1.0 - Clamp01(cover);
            rgb[off] = EffectSupport.ClampByte((int)(bg[0] * keep + r));
            rgb[off + 1] = EffectSupport.ClampByte((int)(bg[1] * keep + g));
            rgb[off + 2] = EffectSupport.ClampByte((int)(bg[2] * keep + b));
        }

        /// <summary>Linear mix of two colors: rgb = a*(1-f) + b*f.</summary>
        public static void Mix(byte[] rgb, int off, int[] a, int[] b, double f)
        {
            if (f < 0) f = 0; if (f > 1) f = 1;
            rgb[off] = (byte)(a[0] + (b[0] - a[0]) * f);
            rgb[off + 1] = (byte)(a[1] + (b[1] - a[1]) * f);
            rgb[off + 2] = (byte)(a[2] + (b[2] - a[2]) * f);
        }

        public static double Clamp01(double v) { return v < 0 ? 0 : (v > 1 ? 1 : v); }
        public static double SmoothStep(double f) { f = Clamp01(f); return f * f * (3 - 2 * f); }
    }
}
