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
using RgbManagerForMsiLaptops.Core;

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>
    /// The time of day on the LEDs. "Rows" (a keyboard): the F-keys show the hour (F1 = 1 … F12 = 12), the number
    /// row the two digits of the minutes, each in its own color (12:31 = F12, 3 and 1), and (with "Show seconds", off by
    /// default) the seconds sweep along the bottom row. The number row showed
    /// the minutes in steps of five - 1 = 0 to 4, 6 = 25 to 29 -, which nobody read from a lit 6. "Large digits": the time
    /// written across the keys or the grid, 3 x 5 of them a digit (Digits). "Binary": six columns of LEDs - two each for the
    /// hours, the minutes and (with "Show seconds") the seconds, their tens and their ones - count in binary, one bit per
    /// row (rows 1 to 4 the bits 3 to 0; row 0 a dim scale; a zone of four rows has no scale, and one too narrow for the
    /// gaps between the digits has the columns side by side: BinaryLayout). The binary hours are written as Windows writes
    /// the time (TwentyFourHours: 0 to 23 with a Turkish Windows' format, 1 to 12 with an American one); the rows' hours
    /// are 1 to 12, as the F-keys are twelve.
    /// "Day progress" (and what a strip and a matrix too small for the binary clock show): the LEDs of the layer fill
    /// over the day, one after another in the layer's direction (GaugeSteps, as every gauge fills: it
    /// filled by the ZONE's positions from the
    /// left, so a layer on the last five LEDs of a strip stayed dark until 92 % of the day). Reads the wall clock; two
    /// frames a second are plenty, so the loop streams it at that rate.
    /// </summary>
    public class ClockEffect : EffectBase, IFrameRateHint, IBurstAnimation, IHardwareApproximation, IZoneParams, IUpgradesParams
    {
        static readonly string[] Modes = { "rows", "digits", "binary", "day" };
        // the rows display is a keyboard's (its F-keys and number row; a matrix shows the binary clock
        // instead - Render): the label says so, and the other texts speak of hours, minutes and LEDs, which every zone has
        static readonly string[] ModeLabels = { "Rows (on a keyboard: F-keys = hours, number row = minutes)", "Large digits", "Binary clock", "Day progress fill" };

        static readonly ParamSpec[] _params =
        {
            ParamSpec.Enum("mode", "Display", "rows", Modes, ModeLabels, "How the time is shown.").InGroup("Shape").OnDigits("digits")
                .Explains("The hour on the F-keys and the minutes on the number row: 12:31 lights F12, 3 and 1.",
                          "The time in large digits, where the zone has room for them.",
                          "Columns of lights count the hours and the minutes in binary.",
                          "The lights fill one after another from midnight to midnight."),
            // the day is a gauge, and has what every gauge has (the number: how much of it has gone, per cent)
            GaugeDisplay.DisplayParam(GaugeDisplay.Fill).Named("Day shown as").When("mode", "day"),
            GaugeDisplay.DirectionParam().When("mode", "day"), GaugeDisplay.GradientParam(true).When("mode", "day"),
            ParamSpec.Color("hourColor", "Hour color", "#ffa000", "Color of the hours.").InGroup("Colors"),
            ParamSpec.Color("minuteColor", "Minutes, first digit", "#ff0030", "Color of the minutes' first digit: the 3 of 12:31.").InGroup("Colors"),
            ParamSpec.Color("onesColor", "Minutes, second digit", "#0080ff", "Color of the minutes' second digit.").InGroup("Colors").When("mode", "rows", "digits", "binary"),
            ParamSpec.Color("secondColor", "Second color", "#ffffff", "Color of the seconds sweep / bits.").InGroup("Colors").When("seconds", "true"),
            EffectSupport.Background("#000000", "Color of the other LEDs.").OnRow(),
            // off by default: on, a light in the seconds color ran over the day's fill and a single
            // light blinked toward it every second. A layer saved with the switch keeps what it saved (a layer is made with
            // every setting's value: EffectParams.Defaults)
            ParamSpec.Bool("seconds", "Show seconds", false, "Show the seconds as well.").InGroup("Shape"),
            ParamSpec.Number("dim", "Scale glow", 0.12, 0, 0.5, 0.01, "", "Faint light on the LEDs of the scale so the rows are readable.").InGroup("Colors").When("mode", "rows", "binary").OnArea()
        };

        class Cfg : EffectConfig
        {
            public int Mode; public GaugeLook Look; public bool ShowsDay; public int[] Hour, Minute, Minute2, Second, Bg; public bool Seconds; public double Dim; public LedPoint[] Leds; public int[] Usages;
            public bool Hours24;      // the binary clock's hours 0 to 23 (Windows' time format, TwentyFourHours), else 1 to 12
            public double SweepEnd;   // where the seconds sweep along the bottom row ends, 0..1 of the width (EffectSupport.MainWidth)
            public List<int[]> DayColors;   // the day's fill along the layer: from the minute color to the hour color
        }

        /// <summary>Self-tests: the time the clock shows (null = the machine's).</summary>
        public static DateTime? TestNow;

        public override string Id { get { return "clock"; } }
        public override string Name { get { return "Clock"; } }
        public override string Category { get { return "System"; } }
        // what each kind of zone shows (Render): it said "on the keys" on every zone.
        // A single light does not fill: Render drifts it from the minute color to the hour color over the day
        // (leds.Length <= 1) - the text said the day filling up was what a single light shows as well.
        // The seconds only with "Show seconds", which is off by default now. A matrix
        // too small for the binary clock (fewer than four rows, or too few columns for its digits) fills with the day
        public override string Description { get { return "The time of day: in single lights, in large digits, as a binary clock or as the day filling up."; } }
        public override ParamSpec[] Params { get { return _params; } }

        /// <summary>
        /// The rows a zone offers: a strip and a single light show the day alone, which has one color for the
        /// minutes - where it begins - and no display to choose.
        /// </summary>
        public ParamSpec[] ParamsFor(ZoneInfo zone, string language)
        {
            if (zone == null || zone.Is2D) return _params;
            var rows = new List<ParamSpec>();
            foreach (ParamSpec p in _params)
            {
                if (p.Key == "mode" || p.Key == "onesColor") continue;
                if (p.Key != "minuteColor") { rows.Add(p); continue; }
                ParamSpec row = p.Copy();
                row.Label = "Minute color"; row.Description = "Color of the minutes.";
                rows.Add(row);
            }
            return rows.ToArray();
        }

        /// <summary>
        /// IUpgradesParams: a layer of old had one color for the minutes. It keeps it for the first digit; the
        /// second takes a pink, which the blue that was the default is told from.
        /// </summary>
        public void Upgrade(Dictionary<string, object> p)
        {
            if (p.ContainsKey("minuteColor") && !p.ContainsKey("onesColor")) p["onesColor"] = "#ff2d95";
        }
        public double MaxFps { get { return 2; } }
        public double BurstFps(EffectState state) { Cfg c = state != null ? state.Extra as Cfg : null; return c != null && c.ShowsDay ? c.Look.Fps : 0; }

        /// <summary>How far a single light's seconds blink goes toward the seconds color (Render).</summary>
        const double TickShare = 0.45;

        /// <summary>
        /// In-device: the day-progress color is not reproducible with a program; a slow hour pulse stands in - 30 s from
        /// the minute color to the hour color and 30 s back. Each fade is pieces whose change a
        /// tick is a whole number (EffectSupport.AddExactFade), so it arrives: one step of 188 ticks moved every channel by
        /// its rounded change a tick and ended at a dark magenta, never the hour color.
        /// </summary>
        public DeviceProgram Approximate(EffectParams p, LedPoint[] leds, ZoneInfo zone, ProgramLimits limits)
        {
            int[] h = p.Color("hourColor", "#ffa000"), m = p.Color("minuteColor", "#ff0030");
            int ticks = EffectSupport.Units(30) / DeviceProgram.TickUnits;
            var prog = new DeviceProgram();
            EffectSupport.AddExactFade(prog, m, h, ticks);
            EffectSupport.AddExactFade(prog, h, m, ticks);
            EffectSupport.StartFromLastStep(prog);
            prog.Wave.Enabled = false;
            EffectSupport.FitProgram(prog);
            return prog;
        }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg();
                EffectParams p = ctx.Params;
                c.Mode = Array.IndexOf(Modes, p.Enum("mode", "rows", Modes)); if (c.Mode < 0) c.Mode = 0;
                c.Hour = p.Color("hourColor", "#ffa000");
                c.Minute = p.Color("minuteColor", "#ff0030");
                c.Minute2 = p.Color("onesColor", "#0080ff");
                c.Second = p.Color("secondColor", "#ffffff");
                c.Bg = p.Color("bg", "#000000");
                c.Seconds = p.Bool("seconds", false);
                c.Dim = p.Num("dim", 0.12);
                c.Look = new GaugeLook(p, _params, ctx.Zone);
                c.DayColors = new List<int[]> { c.Minute, c.Hour };
                // Windows' own time format, as .NET reads it with the user's choices of the
                // Region settings (the culture of the thread, which the app leaves as Windows gives it): read when the
                // layer's settings are, not every frame
                c.Hours24 = TwentyFourHours(CultureInfo.CurrentCulture.DateTimeFormat.ShortTimePattern);
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            DateTime now = TestNow ?? DateTime.Now;
            LedPoint[] leds = ctx.Leds;
            byte[] rgb = ctx.Rgb;
            // The rows display finds its scales by key (the F-keys, the number row): a grid with rows but no keys (a
            // matrix) has none of them, and showed only the seconds along its bottom row - no hour, no minute. The binary
            // clock, drawn on columns and rows, stands in there. And
            // the binary clock needs four rows for its bits and a column for each digit (BinaryLayout): a matrix too small
            // for it fills with the day as a strip does. On fewer rows it showed a wrong time - a matrix of four rows lost
            // the bit of 1 (07:35:09 read 06:24:08), one of eight columns the ones of the seconds - and a matrix of one row
            // or one column showed no time at all: four dim LEDs of the scale, or nothing.
            const int Rows = 0, Large = 1, Binary = 2, Day = 3;   // Modes
            int mode = c.Mode == Rows && ctx.Zone.Type != ZoneType.Keyboard ? Binary : c.Mode;
            if (mode == Large && !LargeDigits.Fit(ctx.Zone, 4)) mode = ctx.Zone.Type == ZoneType.Keyboard ? Rows : Binary;   // too small for the digits
            bool scale = false, gapped = false;
            if (ctx.Zone.Is2D && mode == Binary && !BinaryLayout(ctx.Zone, c.Seconds, out scale, out gapped)) mode = Day;
            if (!ctx.Zone.Is2D || mode == Day)
            {
                double day = (now.Hour * 3600 + now.Minute * 60 + now.Second) / 86400.0;
                c.ShowsDay = true;
                // the day so far as a gauge shows its value: the LEDs of the layer fill, each an equal share of it, colored from
                // the minute color to the hour color; each LED comes on when the day reaches its step
                c.Look.Paint(ctx, day, day * 100, c.DayColors, null, c.Bg, false);
                if (leds.Length == 1 || GaugeDisplay.RunsAlong(c.Look.Display) && !c.Look.Runs)
                {
                    // a single light (or a layer on one LED, a fill up or down one row) cannot fill: it drifts from the
                    // minute color to the hour color over the day - and with the seconds on, it
                    // blinks toward the seconds color every second (the first half of each: at two pictures a second every
                    // blink is seen). "Show seconds" did nothing there.
                    for (int i = 0; i < leds.Length; i++)
                    {
                        ColorMath.Mix(rgb, i * 3, c.Minute, c.Hour, day);
                        if (c.Seconds && now.Millisecond < 500) for (int ch = 0; ch < 3; ch++) rgb[i * 3 + ch] = (byte)(rgb[i * 3 + ch] + (c.Second[ch] - rgb[i * 3 + ch]) * TickShare);
                    }
                    return;
                }
                if (!c.Seconds) return;
                if (!c.Look.Runs)
                {
                    // all of them alike, or a number: they blink with the seconds, as a single light does
                    if (now.Millisecond < 500) for (int i = 0; i < rgb.Length; i++) rgb[i] = (byte)(rgb[i] + (c.Second[i % 3] - rgb[i]) * TickShare);
                    return;
                }
                GaugeSteps steps = c.Look.Steps;
                // with the seconds on, a light runs along the same steps once a minute over the fill,
                // as the bottom row sweeps on a keyboard: "Show seconds" did nothing where the day fills up
                int second = Math.Min(steps.Count - 1, (int)Math.Floor((now.Second + now.Millisecond / 1000.0) / 60.0 * steps.Count));
                for (int i = 0; i < leds.Length; i++)
                    if (steps.Covers(i) && (int)Math.Round(steps.From[i] * steps.Count) == second) ColorMath.Set(rgb, i * 3, c.Second, 1.0);
                return;
            }
            int hour12 = now.Hour % 12; if (hour12 == 0) hour12 = 12;
            // the binary clock writes the hour as Windows writes the time: 15:00 is 15 with a
            // Turkish Windows' format ("HH:mm"), 03 with an American one ("h:mm tt") - it was 03 everywhere, with no AM or
            // PM to tell it from three at night. The rows stay 1 to 12: they have twelve F-keys
            int binaryHour = c.Hours24 ? now.Hour : hour12;
            int sec = now.Second;
            if (mode == Large) { Digits(c, ctx, now, binaryHour); return; }
            // the keys by their usage codes and the zone's own size: the LED id was taken for the
            // usage code, the bottom row was row 5 and the width 17.64 key units - one keyboard's, on every keyboard
            if (!ReferenceEquals(c.Leds, leds) || c.Usages == null || c.Usages.Length != leds.Length) { c.Leds = leds; c.Usages = EffectSupport.KeyUsages(ctx); c.SweepEnd = EffectSupport.MainWidth(ctx.Zone); }
            int bottomRow = Math.Max(1, ctx.Zone.Rows) - 1;
            double width = EffectSupport.CellsAcross(ctx.Zone);   // key units, a matrix's grid columns (not its size)
            for (int i = 0; i < leds.Length; i++)
            {
                int id = c.Usages[i];              // the key's HID usage code (EffectSupport.KeyUsages), not the LED id
                int o = i * 3;
                ColorMath.Set(rgb, o, c.Bg, 1.0);
                // the scale's glow is its color at that level over the background (ColorMath.Mix): scaled
                // on its own it was darker than a background that is not black
                if (mode == Rows)
                {
                    // F1..F12 = hours, 1..9 and 0 = the minutes' two digits, bottom row = seconds sweep
                    if (id >= 0x3A && id <= 0x45)
                    {
                        int f = id - 0x3A;                 // 0..11
                        ColorMath.Mix(rgb, o, c.Bg, c.Hour, f + 1 == hour12 ? 1.0 : c.Dim);
                    }
                    else if (id >= 0x1E && id <= 0x27)
                    {
                        int k = id == 0x27 ? 0 : id - 0x1D;   // the key's digit
                        bool first = k == now.Minute / 10, second = k == now.Minute % 10;
                        if (first && second) { if (sec % 2 == 0) second = false; else first = false; }   // 12:33: the two colors in turn
                        ColorMath.Mix(rgb, o, c.Bg, first ? c.Minute : c.Minute2, first || second ? 1.0 : c.Dim);
                    }
                    else if (c.Seconds && leds[i].Row == bottomRow && leds[i].X < c.SweepEnd)
                    {
                        // the bottom row sweeps once a minute, up to the numpad (MainWidth)
                        double x = leds[i].X / c.SweepEnd;
                        ColorMath.Mix(rgb, o, c.Bg, c.Second, x <= sec / 59.0 ? 1.0 : c.Dim * 0.5);
                    }
                }
                else
                {
                    // binary: a column per digit - the hours', the minutes' and (with "Show seconds") the seconds' tens and
                    // ones -, one bit per row: with five rows and more the scale in row 0 and the bits 3 to 0 in rows 1 to 4,
                    // with four rows the bits in rows 0 to 3 (BinaryLayout)
                    int col = (int)Math.Floor(leds[i].X * width);   // key-unit column (a matrix: its cell column)
                    int bit = (scale ? 4 : 3) - leds[i].Row;
                    if (bit < 0) continue;
                    int digit = -1;   // 0 / 1 the hours' tens / ones, 2 / 3 the minutes', 4 / 5 the seconds'
                    if (gapped) { if (col == 1 || col == 2) digit = col - 1; else if (col == 4 || col == 5) digit = col - 2; else if (col == 7 || col == 8) digit = col - 3; }
                    else if (col >= 0 && col < 6) digit = col;
                    if (digit < 0 || (digit >= 4 && !c.Seconds)) continue;
                    int value; int[] color;
                    if (digit < 2) { value = digit == 0 ? binaryHour / 10 : binaryHour % 10; color = c.Hour; }
                    else if (digit < 4) { value = digit == 2 ? now.Minute / 10 : now.Minute % 10; color = c.Minute; }
                    else { value = digit == 4 ? sec / 10 : sec % 10; color = c.Second; }
                    if (digit == 3) color = c.Minute2;
                    if (bit > 3) { ColorMath.Mix(rgb, o, c.Bg, color, c.Dim * 0.5); continue; }
                    ColorMath.Mix(rgb, o, c.Bg, color, ((value >> bit) & 1) != 0 ? 1.0 : c.Dim);
                }
            }
        }

        /// <summary>
        /// The time written across the zone, "12:31": hours and
        /// minutes as Windows writes the hours (binaryHour), in the middle of what the layer covers (LargeDigits). The colon blinks with
        /// the seconds where the width has room for it, and (with "Show seconds") stands in the seconds color.
        /// </summary>
        static void Digits(Cfg c, RenderContext ctx, DateTime now, int hour)
        {
            int from, columns, top, width = LargeDigits.WidthOf(4);
            LargeDigits.Room(ctx, 4, out from, out columns, out top);
            bool colon = columns >= width + 2;
            int left = from + (columns - width - (colon ? 2 : 0)) / 2;
            LedPoint[] leds = ctx.Leds;
            for (int i = 0; i < leds.Length; i++)
            {
                int d = LargeDigits.At(ctx.Zone, leds[i], hour * 100 + now.Minute, 4, left, top, colon ? 2 : 0);
                int[] color = d < 0 ? c.Bg : d == 4 ? (now.Millisecond >= 500 ? c.Bg : c.Seconds ? c.Second : c.Hour) : d < 2 ? c.Hour : d == 2 ? c.Minute : c.Minute2;
                ColorMath.Set(ctx.Rgb, i * 3, color, 1.0);
            }
        }

        /// <summary>
        /// Whether the binary clock fits a keyboard or a matrix, and how it lies there: four bits a
        /// digit need four rows (scale: a fifth row and more holds the dim scale above them, the reference keyboard's
        /// row 0), and a column per digit - with gaps between the hours, the minutes and the seconds (columns 1-2, 4-5 and
        /// 7-8: six columns, nine with the seconds; gapped), else side by side from the left (four, six with the seconds).
        /// false: the zone is too small for it, and the day fills it instead.
        /// </summary>
        static bool BinaryLayout(ZoneInfo zone, bool seconds, out bool scale, out bool gapped)
        {
            double width = EffectSupport.CellsAcross(zone);
            scale = zone.Rows >= 5;
            gapped = width >= (seconds ? 9 : 6);
            return zone.Rows >= 4 && (gapped || width >= (seconds ? 6 : 4));
        }

        /// <summary>
        /// Whether a time format writes the hours from 0 to 23 ("H", "HH": a Turkish Windows'
        /// short time, "HH:mm") rather than from 1 to 12 ("h", "hh": an American one, "h:mm tt") - the first of the two
        /// letters it holds; text in quotes and an escaped letter are no hours. A format with neither: 0 to 23.
        /// </summary>
        static bool TwentyFourHours(string pattern)
        {
            if (pattern == null) return true;
            for (int i = 0; i < pattern.Length; i++)
            {
                char ch = pattern[i];
                if (ch == '\\') { i++; continue; }   // an escaped letter (\h) is a letter of the text
                if (ch == '\'' || ch == '"')
                {
                    int end = pattern.IndexOf(ch, i + 1);   // a quoted text ('h') is the text
                    if (end < 0) break;
                    i = end;
                    continue;
                }
                if (ch == 'H') return true;
                if (ch == 'h') return false;
            }
            return true;
        }
    }
}
