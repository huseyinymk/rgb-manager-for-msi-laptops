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
using RgbManagerForMsiLaptops.Core;

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>
    /// How a meter fills across the LEDs A LAYER COVERS. The covered LEDs are put in order along the direction
    /// the meter fills in (GaugeDisplay: from the left, from the right, from the bottom row up or from the top row down)
    /// and share the reading evenly: with five keys selected each one is a fifth, the first is on from the first per
    /// cent to 20 %, the second from there to 40 %... so at 50 % the fifth of ten keys is the last one lit, and the
    /// second of four. LEDs that stand at the same place along the meter - a column of keys, a whole row for a meter
    /// that climbs - share a step and come on together.
    /// Before, a meter filled across the whole ZONE whatever the layer covered: five keys in the middle of
    /// the keyboard all came on between 40 % and 60 % of the reading. Four directions, where there
    /// were "across the width" and "up the rows"; and a part - the left or the right half of the covered LEDs - for a
    /// gauge that shows two readings side by side (System load's CPU and memory).
    /// Made once per mask (For() hands the same one back while the zone, the layer's mask, the direction and the part
    /// are the same).
    /// </summary>
    public sealed class GaugeSteps
    {
        /// <summary>Per LED: the share of the reading at which its step begins (the LED is lit above it); 2 = the meter does not cover this LED.</summary>
        public readonly float[] From;
        /// <summary>Per LED: where its step stands along the meter, 0 (the first) .. 1 (the last) - what a gradient along the meter is colored by.</summary>
        public readonly float[] Along;
        /// <summary>The number of steps.</summary>
        public readonly int Count;

        readonly ZoneInfo _zone;
        readonly int[] _mask;
        readonly LedPoint[] _leds;
        readonly int _direction, _part;

        GaugeSteps(ZoneInfo zone, LedPoint[] leds, int[] mask, int direction, int part)
        {
            _zone = zone; _leds = leds; _mask = mask; _direction = direction; _part = part;
            int n = leds.Length;
            From = new float[n]; Along = new float[n];
            for (int i = 0; i < n; i++) { From[i] = 2f; Along[i] = 0f; }
            var idx = new List<int>();
            if (mask == null) for (int i = 0; i < n; i++) idx.Add(i);
            else foreach (int i in mask) if (i >= 0 && i < n) idx.Add(i);
            if (part != 0) idx = Half(idx, leds, part, Tolerance(zone, false));
            if (idx.Count == 0) { Count = 0; return; }
            if (direction >= GaugeDisplay.Out) leds = FromMiddle(zone, leds, idx, direction);
            // along the meter, in the direction it fills
            idx.Sort(delegate(int a, int b)
            {
                int c = Pos(leds[a], direction).CompareTo(Pos(leds[b], direction));
                return c != 0 ? c : a.CompareTo(b);
            });
            double eps = direction < GaugeDisplay.Out ? Tolerance(zone, direction >= GaugeDisplay.Up) : direction == GaugeDisplay.Rings ? 0.5 * EffectSupport.KeyPitch(zone) : 2 * Tolerance(zone, false);
            var stepOf = new int[idx.Count];
            int steps = 0; double start = double.NegativeInfinity;
            for (int k = 0; k < idx.Count; k++)
            {
                double p = Pos(leds[idx[k]], direction);
                if (p - start > eps) { steps++; start = p; }
                stepOf[k] = steps - 1;
            }
            Count = steps;
            for (int k = 0; k < idx.Count; k++)
            {
                From[idx[k]] = (float)stepOf[k] / steps;
                Along[idx[k]] = steps > 1 ? (float)stepOf[k] / (steps - 1) : 1f;
            }
        }

        /// <summary>
        /// The LEDs as a meter sees them that runs from the middle of what the layer covers to both ends (Out), from both ends
        /// to the middle (In) or in rings round the middle (Rings): X is how far from where it begins a LED lies, 0..1 - two
        /// LEDs as far from the middle, one on each side, stand at one place and come on together.
        /// </summary>
        static LedPoint[] FromMiddle(ZoneInfo zone, LedPoint[] leds, List<int> covered, int direction)
        {
            double left = 1, right = 0, top = 1, bottom = 0, aspect = EffectSupport.AspectX(zone), far = 1e-6;
            foreach (int i in covered) { left = Math.Min(left, leds[i].X); right = Math.Max(right, leds[i].X); top = Math.Min(top, leds[i].Y); bottom = Math.Max(bottom, leds[i].Y); }
            var seen = new LedPoint[leds.Length];
            foreach (int i in covered)
            {
                double dx = leds[i].X - (left + right) / 2, dy = leds[i].Y - (top + bottom) / 2;
                seen[i] = new LedPoint { Id = leds[i].Id, X = (float)(direction == GaugeDisplay.Rings ? Math.Sqrt(dx * dx * aspect * aspect + dy * dy) : Math.Abs(dx)), Y = leds[i].Y };
                far = Math.Max(far, seen[i].X);
            }
            foreach (int i in covered) seen[i].X = (float)(direction == GaugeDisplay.In ? 1 - seen[i].X / far : seen[i].X / far);
            return seen;
        }

        /// <summary>Where a LED stands along a meter that fills in this direction (GaugeDisplay.Right, Left, Up, Down; the others by FromMiddle): 0 = where it begins.</summary>
        static double Pos(LedPoint p, int direction)
        {
            switch (direction)
            {
                case GaugeDisplay.Left: return 1.0 - p.X;
                case GaugeDisplay.Up: return 1.0 - p.Y;
                case GaugeDisplay.Down: return p.Y;
                default: return p.X;
            }
        }

        /// <summary>
        /// How far apart along the meter two LEDs must stand to be two steps: the LEDs of one key row stand a little apart
        /// in height (0.02 up and down; 0.004 across) - but never more than half the distance between two neighbouring LEDs
        /// of the zone (EffectSupport.LedPitch). The fixed tolerances merged neighbours on
        /// the large zones the package rules allow: a 300-LED strip filled in 150 steps, one of 4096 LEDs in 241, a grid of
        /// 50 rows filled up in 31. A keyboard's keys stand farther apart than either tolerance: its steps are the same.
        /// </summary>
        static double Tolerance(ZoneInfo zone, bool vertical)
        {
            double eps = vertical ? 0.02 : 0.004;
            return zone != null ? Math.Min(eps, 0.5 * EffectSupport.LedPitch(zone, vertical)) : eps;
        }

        /// <summary>
        /// The left (part 1) or the right half (part 2) of the covered LEDs, by their place across the width, split
        /// between two columns - LEDs at one place across (within eps) go to the same half, and the left half has the odd
        /// column of an odd count, so a single LED is the left half and the right one is empty.
        /// It split by the COUNT of LEDs: the middle column of a 17 x 6 grid went three LEDs to each half, and
        /// with the CPU at 100 % and the memory at 0 % only the top half of that column lit.
        /// </summary>
        static List<int> Half(List<int> idx, LedPoint[] leds, int part, double eps)
        {
            idx.Sort(delegate(int a, int b) { int c = leds[a].X.CompareTo(leds[b].X); return c != 0 ? c : a.CompareTo(b); });
            // where each column begins in the sorted list: as the steps across are grouped (the constructor)
            var columns = new List<int>();
            double start = double.NegativeInfinity;
            for (int k = 0; k < idx.Count; k++)
                if (leds[idx[k]].X - start > eps) { columns.Add(k); start = leds[idx[k]].X; }
            int leftColumns = (columns.Count + 1) / 2;
            int left = leftColumns < columns.Count ? columns[leftColumns] : idx.Count;
            return part == 1 ? idx.GetRange(0, left) : idx.GetRange(left, idx.Count - left);
        }

        /// <summary>The steps for a layer across the LEDs it covers - part: 0 = all, 1 = the left half, 2 = the right half (Half) -: the ones at hand while they were made for the same zone, LEDs, mask and direction.</summary>
        public static GaugeSteps For(GaugeSteps have, RenderContext ctx, int direction, int part = 0)
        {
            // a strip's LEDs by their place along it (SceneKit.SceneLeds; the same LEDs in the same
            // order, so the steps index ctx.Leds as before): an upright strip's fill lit all of it or nothing, a ring filled
            // its two halves at once
            LedPoint[] leds = SceneKit.SceneLeds(ctx);
            if (have != null && ReferenceEquals(have._zone, ctx.Zone) && ReferenceEquals(have._mask, ctx.Mask) && ReferenceEquals(have._leds, leds) && have._direction == direction && have._part == part) return have;
            return new GaugeSteps(ctx.Zone, leds, ctx.Mask, direction, part);
        }

        /// <summary>
        /// How much of a LED is lit at a reading 0..1. stepped: on or off - on from the first per cent of its step,
        /// so a low reading still shows its first LED; smooth: its step fills gradually (half way through it the LED
        /// is half lit). Both agree at the marks: at 40 % of five LEDs exactly two are fully lit.
        /// </summary>
        public double Lit(int led, double level, bool smooth)
        {
            float from = From[led];
            if (from > 1.5f || level <= 0 || level <= from) return 0;
            if (!smooth) return 1;
            double a = (level - from) * Count;
            return a >= 1 ? 1 : a;
        }

        /// <summary>true when the meter covers this LED (it has a step on it).</summary>
        public bool Covers(int led) { return From[led] < 1.5f; }
    }

    /// <summary>
    /// How a gauge shows its value on the LEDs of its layer - the same settings in every gauge
    /// (System load, Battery gauge, the volume and brightness meter, Temperature, Fan speed, GPU load, Network and Disk
    /// activity, the Focus timer and Typing speed):
    ///  * "Display": Fill - the LEDs light one after another in the chosen direction as the value rises, each an equal
    ///    share of it (GaugeSteps: two LEDs = 50 % each, ten = 10 % each); Brightness - all of them in the value's color,
    ///    brighter as it rises; Color - all of them at full brightness in the value's color (every gauge with a color
    ///    of its value offers it: a scale - System load's, the level meter's, the sensors', Typing speed's -, the
    ///    battery's level color; the timer's colors are its phases', not its value's: it has none); Number - the
    ///    value itself in large digits (PaintNumber), where the zone has room for them;
    ///  * "Direction" (key "fillDirection": Network activity's "direction" is the traffic's): left to right, right to
    ///    left, bottom to top, top to bottom - where a fill begins.
    /// A fill with a single step - a single light, a layer on one LED, a fill up or down one row of LEDs - shows the
    /// value as its brightness: one LED cannot fill. A single light shows it as its brightness in Color too
    /// (the user's "a single light: brightness"): Temperature, Network and Disk activity and Typing speed show
    /// Color by default, and their single light stood at full brightness whatever the value. Until then every gauge had
    /// a style list of its own (a meter across the width, one up the rows, one color) and none could fill from the
    /// right or from the top; System load and the timer filled by the zone's own positions, whatever the layer covered
    /// - a single light stayed dark until half the value -, and Typing speed's meter filled the whole zone.
    /// </summary>
    public static class GaugeDisplay
    {
        /// <summary>The ways a gauge shows its value (the "display" setting's values).</summary>
        public const string Fill = "fill", Wave = "wave", Point = "point", Brightness = "brightness", Color = "color", Number = "number";
        /// <summary>The "display" setting's choices and their labels, the same for every gauge (the timer had no Color).</summary>
        public static readonly string[] All = { Fill, Wave, Point, Brightness, Color, Number };
        static readonly string[] AllLabels = { "Fills in order", "Wave", "A single light", "Brightness", "Color", "Number" };
        const string Help = "How the value is shown.";

        /// <summary>The displays that show the value along the LEDs: the ones with a direction, a gradient and a peak.</summary>
        public static bool RunsAlong(string display) { return display == Fill || display == Wave || display == Point; }

        /// <summary>The directions a fill runs in, as GaugeSteps numbers them (the "fillDirection" setting's options in this order).</summary>
        public const int Right = 0, Left = 1, Up = 2, Down = 3, Out = 4, In = 5, Rings = 6;
        public static readonly string[] Directions = { "right", "left", "up", "down", "out", "in", "rings" };
        static readonly string[] DirectionLabels = { "Left to right", "Right to left", "Bottom to top", "Top to bottom", "From the middle to both ends", "From both ends to the middle", "In rings around the middle" };

        /// <summary>
        /// How bright a gauge in Brightness shows a value of 0: never quite dark, so a light that shows 0 is told from one
        /// that shows nothing (a gauge without a reading shows its background). The volume and brightness meter's
        /// one-color style, which every gauge's Brightness is now.
        /// </summary>
        const double Floor = 0.12;

        /// <summary>The "display" setting; own, ownLabel, ownHelp: a choice of the gauge's own that stands in front of the others (Fan speed's turning pattern, Music pulse's pulse).</summary>
        public static ParamSpec DisplayParam(string def, string own = null, string ownLabel = null, string ownHelp = null)
        {
            string[] says = { "The LEDs light one after another as the value rises.", "Like the fill, with a moving surface.", "Only the place of the value is lit.",
                              "All of them in the color of the value, brighter as it rises.", "All of them at full brightness, in the color of the value.", "The value itself in large digits, where the zone has room for them." };
            ParamSpec row = own == null ? ParamSpec.Enum("display", "Display", def, All, AllLabels, Help).Explains(says)
                          : ParamSpec.Enum("display", "Display", def, Before(own, All), Before(ownLabel, AllLabels), Help).Explains(Before(ownHelp, says));
            return (own == null ? row.OnRow() : row).InGroup("Shape").OnDigits(Number);
        }

        static string[] Before(string first, string[] others) { var all = new string[others.Length + 1]; all[0] = first; others.CopyTo(all, 1); return all; }

        /// <summary>The color of the mark that stays at the peak for a moment; black = none, which every gauge that never had one begins with.</summary>
        public static ParamSpec PeakParam(string def)
        {
            return ParamSpec.Color("peakColor", "Peak color", def, "Color of the mark that stays at the highest value for a moment and sinks back (black = none).").InGroup("Colors").When("display", Fill, Wave, Point).OnRow();
        }

        /// <summary>The gradient of a gauge with a scale of colors.</summary>
        public static ParamSpec GradientParam(bool def)
        {
            return ParamSpec.Bool("gradient", "Gradient fill", def, "On: each LED has its place's color. Off: all have the value's color.").InGroup("Colors").When("display", Fill, Wave, Point).OnRow();
        }

        /// <summary>The layer's display; a number where the zone has no room for one (a layer copied from a keyboard to its bar) fills instead.</summary>
        public static string DisplayOf(EffectParams p, string def, string[] options, ZoneInfo zone)
        {
            string d = p.Enum("display", def, options);
            return d == Number && !LargeDigits.Fit(zone, 2) ? Fill : d;
        }

        /// <summary>The "fillDirection" setting: from the left by default, as every gauge's fill of old began (or from the bottom, by a style of its own: UpgradeStyle).</summary>
        public static ParamSpec DirectionParam()
        {
            return ParamSpec.Enum("fillDirection", "Direction", Directions[Right], Directions, DirectionLabels, "Where a fill begins and which way it runs.").InGroup("Shape").When("display", Fill, Wave, Point).OnRow().OptionsOnArea("rings");
        }

        /// <summary>The layer's direction (Right to Rings).</summary>
        public static int DirectionOf(EffectParams p)
        {
            int d = Array.IndexOf(Directions, p.Enum("fillDirection", Directions[Right], Directions));
            return d < 0 ? Right : d;
        }

        /// <summary>
        /// (IUpgradesParams) A gauge's style of old as its "display" and "fillDirection": a meter across the
        /// width = a fill from the left, one up the rows = a fill from the bottom, the one color = glowAs (Color; the
        /// volume meter's one color grew brighter with the level: Brightness). Fan speed's "spin" stays "spin". The old
        /// key goes; a layer that has a display already is left alone.
        /// </summary>
        public static void UpgradeStyle(Dictionary<string, object> p, string key, string glowAs)
        {
            object v;
            if (p == null || p.ContainsKey("display") || !p.TryGetValue(key, out v)) return;
            p.Remove(key);
            switch (v as string)
            {
                case "columns": p["display"] = Fill; p["fillDirection"] = Directions[Right]; break;
                case "rows": p["display"] = Fill; p["fillDirection"] = Directions[Up]; break;
                case "glow": p["display"] = glowAs; break;
                case "spin": p["display"] = "spin"; break;
            }
        }

        /// <summary>
        /// Paints the LEDs for a value 0..1 in a display (Fill, Brightness or Color). The value's color is `color` when
        /// the gauge gives one (the battery's level color, the timer's phase color, the muted volume) - else the point of
        /// the `colors` scale at the value; a fill with `gradient` colors each LED by its place along the meter instead.
        /// A layer on a single light shows the value as its brightness in every display (OneLight). smooth: a fill's LED
        /// comes on gradually over its step, not at once (the sensors and the level meter glide so; the battery gauge
        /// fills at once - its steps are what a device's memory is rewritten for -, and System load, the timer and
        /// Typing speed step as they always did). tmp: six bytes of scratch. Every LED is painted - the compositor keeps
        /// the layer's own.
        /// </summary>
        public static void Paint(RenderContext ctx, GaugeSteps steps, string display, double level, List<int[]> colors, int[] color, int[] bg, bool gradient, bool smooth, byte[] tmp)
        {
            Paint(ctx, steps, display, level, colors, color, bg, gradient, smooth, tmp, false);
        }

        /// <summary>
        /// The value itself in large digits, in the middle of what the
        /// layer covers, in the value's color (`color`, or the point of the `colors` scale at `level`) on the background. As
        /// many digits as the number has and the columns hold; a larger number shows as nines. part: 1 and 2 = the left and
        /// the right half of those columns, for two numbers side by side, 0 = all of them.
        /// </summary>
        public static void PaintNumber(RenderContext ctx, double value, double level, List<int[]> colors, int[] color, int[] bg, byte[] tmp, int part = 0)
        {
            int number = (int)Math.Round(EffectSupport.Clamp(value, 0, 9999), MidpointRounding.AwayFromZero), digits = 1, most = 9;
            int from, columns, top, all = LargeDigits.Columns(ctx.Zone);
            LargeDigits.Room(ctx, part != 0 || number > 999 ? 4 : number > 99 ? 3 : 2, out from, out columns, out top);
            int first = part == 2 ? from + columns / 2 : 0, end = part == 1 ? from + columns / 2 : all;   // the columns this number paints
            if (part == 1) columns /= 2;
            if (part == 2) { from = first; columns -= columns / 2; }
            if (color != null) { tmp[0] = (byte)color[0]; tmp[1] = (byte)color[1]; tmp[2] = (byte)color[2]; }
            else ColorMath.GradientClamped(colors, EffectSupport.Clamp(level, 0, 1), tmp, 0);
            while (number > most && LargeDigits.WidthOf(digits + 1) <= columns) { digits++; most = most * 10 + 9; }
            if (number > most) number = most;
            int left = from + (columns - LargeDigits.WidthOf(digits)) / 2;
            LedPoint[] leds = ctx.Leds;
            for (int i = 0; i < leds.Length; i++)
            {
                int col = (int)Math.Floor(leds[i].X * all);
                if (col < first || col >= end) continue;   // the other number's half
                if (LargeDigits.At(ctx.Zone, leds[i], number, digits, left, top, 0) >= 0) Mix(ctx.Rgb, i * 3, bg, tmp, 0, 1);
                else ColorMath.Set(ctx.Rgb, i * 3, bg, 1.0);
            }
        }

        /// <summary>The same on the LEDs a part's steps cover only (GaugeSteps.For with a part: two readings side by side).</summary>
        public static void PaintPart(RenderContext ctx, GaugeSteps steps, string display, double level, List<int[]> colors, int[] color, int[] bg, bool gradient, bool smooth, byte[] tmp)
        {
            Paint(ctx, steps, display, level, colors, color, bg, gradient, smooth, tmp, true);
        }

        static void Paint(RenderContext ctx, GaugeSteps steps, string display, double level, List<int[]> colors, int[] color, int[] bg, bool gradient, bool smooth, byte[] tmp, bool part)
        {
            LedPoint[] leds = ctx.Leds;
            byte[] rgb = ctx.Rgb;
            double v = level < 0 || double.IsNaN(level) ? 0 : (level > 1 ? 1 : level);
            if (color != null) { tmp[0] = (byte)color[0]; tmp[1] = (byte)color[1]; tmp[2] = (byte)color[2]; }
            else ColorMath.GradientClamped(colors, v, tmp, 0);
            if (display == Color && !OneLight(ctx))
            {
                for (int i = 0; i < leds.Length; i++)
                {
                    if (part && !steps.Covers(i)) continue;
                    int o = i * 3; rgb[o] = tmp[0]; rgb[o + 1] = tmp[1]; rgb[o + 2] = tmp[2];
                }
                return;
            }
            if (display != Fill || steps == null || steps.Count <= 1)
            {
                // Brightness - a fill of a single step, which cannot fill, and Color on a single light
                double k = Floor + (1 - Floor) * v;
                for (int i = 0; i < leds.Length; i++) if (!part || steps.Covers(i)) Mix(rgb, i * 3, bg, tmp, 0, k);
                return;
            }
            for (int i = 0; i < leds.Length; i++)
            {
                if (part && !steps.Covers(i)) continue;
                double a = steps.Lit(i, v, smooth);
                if (a <= 0) { ColorMath.Set(rgb, i * 3, bg, 1.0); continue; }
                int from = 0;
                if (color == null && gradient) { ColorMath.GradientClamped(colors, steps.Along[i], tmp, 3); from = 3; }
                Mix(rgb, i * 3, bg, tmp, from, a);
            }
        }

        /// <summary>true when the layer covers one LED (or none): a single light - a point zone has one LED -, or a layer on one LED of a larger zone.</summary>
        static bool OneLight(RenderContext ctx)
        {
            int n = ctx.Leds.Length;
            int[] mask = ctx.Mask;
            if (mask == null) return n <= 1;
            int covered = 0;
            for (int k = 0; k < mask.Length; k++) if (mask[k] >= 0 && mask[k] < n && ++covered > 1) return false;
            return true;
        }

        /// <summary>rgb = bg + (col - bg) * k, rounded (col: three bytes of src from `from`).</summary>
        static void Mix(byte[] rgb, int o, int[] bg, byte[] src, int from, double k)
        {
            for (int ch = 0; ch < 3; ch++) rgb[o + ch] = EffectSupport.ClampByte((int)(bg[ch] + (src[from + ch] - bg[ch]) * k + 0.5));
        }
    }
}
