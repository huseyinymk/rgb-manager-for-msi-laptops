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
    /// A real spectrum analyser on the LEDs: the width of the zone is split into columns, each column rises
    /// with the level of one frequency band of whatever the laptop is playing (WASAPI loopback, see
    /// AudioCapture). Low frequencies on the left, treble on the right; a peak marker hangs at the top of each
    /// column. Streams on every zone alike (on the reference machine's bar and logo too); a strip or a
    /// single light, which has no height, shows each band's level as brightness in the two bar layouts.
    /// State per column: A = displayed level, B = peak.
    /// </summary>
    public class AudioBarsEffect : EffectBase, IFrameRateHint
    {
        static readonly string[] DefaultColors = { "#00ff40", "#b4ff00", "#ffcc00", "#ff3000" };
        static readonly string[] Layouts = { "bars", "mirror", "rows" };
        static readonly string[] LayoutLabels = { "Bars from the bottom", "Bars from the middle", "Bands across the rows" };

        static readonly ParamSpec[] _params =
        {
            EffectSupport.SoundParam(),
            ParamSpec.Colors("colors", "Level colors", DefaultColors, "Color from the bottom of a bar to its top.").InGroup("Colors"),
            EffectSupport.Background("#000000", "Color of the unlit part."),
            ParamSpec.Color("peak", "Peak color", "#ffffff", "Color of the peak marker (black = none).").InGroup("Colors"),
            ParamSpec.Enum("layout", "Layout", "bars", Layouts, LayoutLabels, "How the bands are drawn.").InGroup("Shape"),
            // up to the analyser's bands: EffectParams.WithDefaults keeps a layer's value in this range,
            // so Render reads it as it is (it clamped to 2..AudioLevels.Bands of its own)
            ParamSpec.Number("bands", "Bands", 16, 4, AudioLevels.Bands, 1, "", "How many frequency bands are shown across the width.").InGroup("Shape"),
            ParamSpec.Number("gain", "Gain", 1.0, 0.2, 3, 0.05, "×", "Scales the levels.").InGroup("Motion"),
            ParamSpec.Number("fall", "Fall speed", 3.0, 0.5, 10, 0.1, "/s", "How fast a bar drops after a peak.").InGroup("Motion"),
            ParamSpec.Number("peakFall", "Peak fall speed", 0.6, 0, 4, 0.05, "/s", "How fast the peak marker sinks (0 = stays).").InGroup("Motion")
        };

        class Cfg : EffectConfig
        {
            public List<int[]> Colors; public int[] Bg, Peak; public int Layout, Bands; public double Gain, Fall, PeakFall; public bool ShowPeak; public AudioCapture Sound;
            public AudioLevels Levels = new AudioLevels(); public byte[] Tmp = new byte[3];
            public LedPoint[] CellLeds; public double[] CellLo, CellHi;   // rows layout: the stretch of its row each LED stands for (RowCells)
        }

        /// <summary>The logical row an LED is drawn in by the rows layout (clamped to the zone's rows; a strip is one row).</summary>
        static int RowOf(LedPoint p, int rows)
        {
            int row = p.Row;
            if (row > rows - 1) row = rows - 1;
            if (row < 0) row = 0;
            return row;
        }

        /// <summary>
        /// Rows layout: the stretch of the width every LED stands for in its row, from halfway to its left neighbour to
        /// halfway to its right one (the first and the last LED of a row reach past the ends). The peak marker is the
        /// LED whose stretch holds the peak - always exactly one per row, a wide key (Shift, Enter) or the gap of an
        /// LED-less one (e.g. the reference keyboard's space bar) included, where a fixed distance around the peak found
        /// none.
        /// </summary>
        static void RowCells(Cfg c, LedPoint[] leds, int rows)
        {
            int n = leds.Length;
            c.CellLo = new double[n]; c.CellHi = new double[n];
            var order = new List<int>(n);
            for (int i = 0; i < n; i++) order.Add(i);
            order.Sort(delegate(int a, int b)
            {
                int ra = RowOf(leds[a], rows), rb = RowOf(leds[b], rows);
                if (ra != rb) return ra.CompareTo(rb);
                int cx = leds[a].X.CompareTo(leds[b].X);
                return cx != 0 ? cx : a.CompareTo(b);   // the index as the last key: List.Sort is not stable
            });
            for (int k = 0; k < n; k++)
            {
                int i = order[k], row = RowOf(leds[i], rows);
                bool first = k == 0 || RowOf(leds[order[k - 1]], rows) != row;
                bool last = k == n - 1 || RowOf(leds[order[k + 1]], rows) != row;
                c.CellLo[i] = first ? double.NegativeInfinity : 0.5 * (leds[order[k - 1]].X + leds[i].X);
                c.CellHi[i] = last ? double.PositiveInfinity : 0.5 * (leds[i].X + leds[order[k + 1]].X);
            }
            c.CellLeds = leds;
        }

        /// <summary>
        /// The two bar layouts: whether a LED shows the peak marker at this peak - its key
        /// row's stretch of the height (EffectSupport.RowStretch, one row at every height) holds it. Bars from the bottom
        /// measure the height from the bottom (1 - Y); bars from the middle from the middle outwards (|Y - 0.5| × 2), so
        /// a stretch there counts twice and folds at the middle (a row across it reaches down to 0).
        /// </summary>
        static bool BarHolds(ZoneInfo zone, LedPoint p, bool fromMiddle, double peak)
        {
            double top, bottom;
            EffectSupport.RowStretch(zone, p, out top, out bottom);
            if (!fromMiddle) { double y = 1.0 - peak; return y >= top && y < bottom; }
            double a = Math.Abs(top - 0.5) * 2, b = Math.Abs(bottom - 0.5) * 2;
            double lo = top < 0.5 && bottom > 0.5 ? 0 : Math.Min(a, b), hi = Math.Max(a, b);
            return peak >= lo && peak < hi;
        }

        public override string Id { get { return "audioBars"; } }
        public override string Name { get { return "Music spectrum"; } }
        public override string Category { get { return "System"; } }
        // "across the zone", not "across the keys": the spectrum plays on every zone
        public override string Description { get { return "A spectrum of the sound the laptop plays or its microphone hears."; } }
        public override ParamSpec[] Params { get { return _params; } }
        public double MaxFps { get { return 30; } }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg();
                EffectParams p = ctx.Params;
                c.Colors = EffectSupport.Take(p.Colors("colors", DefaultColors), ParamSpec.MaxColors);
                c.Sound = EffectSupport.SoundOf(p);
                c.Bg = p.Color("bg", "#000000");
                c.Peak = p.Color("peak", "#ffffff");
                c.ShowPeak = c.Peak[0] + c.Peak[1] + c.Peak[2] > 0;
                c.Layout = Array.IndexOf(Layouts, p.Enum("layout", "bars", Layouts)); if (c.Layout < 0) c.Layout = 0;
                c.Bands = p.Int("bands", 16);
                c.Gain = p.Num("gain", 1.0);
                c.Fall = p.Num("fall", 3.0);
                c.PeakFall = Math.Max(0, p.Num("peakFall", 0.6));
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            EffectState st = ctx.State;
            int nb = c.Bands;
            if (st.A == null || st.A.Length != nb) { st.A = new double[nb]; st.B = new double[nb]; }
            c.Sound.Touch();
            c.Sound.CopyLevels(c.Levels);
            double dt = ctx.Dt;
            for (int b = 0; b < nb; b++)
            {
                // every column takes its share of the 32 analysis bands, so the treble is never dropped when the
                // column count does not divide 32 (20 columns used to show only the lowest 20 bands)
                int lo = b * AudioLevels.Bands / nb, hi = (b + 1) * AudioLevels.Bands / nb;
                if (hi <= lo) hi = lo + 1;
                double v = 0;
                for (int k = lo; k < hi && k < AudioLevels.Bands; k++) v = Math.Max(v, c.Levels.Band[k]);
                v = Math.Min(1.0, v * c.Gain);
                if (v >= st.A[b]) st.A[b] = v; else st.A[b] = Math.Max(v, st.A[b] - c.Fall * dt);
                if (st.A[b] >= st.B[b]) st.B[b] = st.A[b]; else st.B[b] = Math.Max(st.A[b], st.B[b] - c.PeakFall * dt);
            }
            LedPoint[] leds = SceneKit.SceneLeds(ctx);   // a strip's bands by the place along it: an upright strip showed one band
            byte[] rgb = ctx.Rgb;
            ZoneInfo zone = ctx.Zone;
            bool is2D = zone != null && zone.Is2D;
            int rows = is2D ? Math.Max(1, zone.Rows) : 1;
            // The peak marker is one LED thick along the axis the level runs on. Half a key
            // row around the peak served all three layouts: the mirrored bars run twice as fast as the rows (for 38 of 89
            // peak heights no key was close enough and the marker was gone), and the rows layout runs along the width,
            // where half a row is a key and a half on either side (the marker was three keys wide) - it now marks the
            // LED whose stretch of the row holds the peak (RowCells). A strip has no height: in the two bar layouts all
            // its LEDs sit at one level, and a marker there only flashed whole segments when the peak passed that level.
            // The bar layouts mark the key row whose stretch of the height holds the peak
            // (EffectSupport.RowStretch, BarHolds), not the rows within half a key unit of it: that took the rows as
            // evenly spaced, 1 high - on the reference keyboard, whose rows follow the real keyboard
            // (a function row 0.61 high), the marker went out between two main rows and lit the function row and the
            // number row at once.
            bool marker = c.ShowPeak && (is2D || c.Layout == 2);
            if (c.Layout == 2 && !object.ReferenceEquals(c.CellLeds, leds)) RowCells(c, leds, rows);
            for (int i = 0; i < leds.Length; i++)
            {
                int o = i * 3;
                int band = (int)(leds[i].X * nb); if (band >= nb) band = nb - 1; if (band < 0) band = 0;
                double level = st.A[band], peak = st.B[band];
                if (!is2D && c.Layout != 2)
                {
                    // A strip or a single light has no height : in the two bar
                    // layouts all its LEDs sit at one level, so a segment only switched on and off - at half the level
                    // from the bottom, at any sound at all from the middle. Each LED shows its band's level as
                    // brightness instead: the color the top of a bar that high has on a keyboard, from the background
                    // (silence) up to its full strength (the loudest level). The rows layout already runs along a strip.
                    double lv = ColorMath.Clamp01(level);
                    ColorMath.GradientClamped(c.Colors, lv, c.Tmp, 0);
                    rgb[o] = (byte)(c.Bg[0] + (c.Tmp[0] - c.Bg[0]) * lv);
                    rgb[o + 1] = (byte)(c.Bg[1] + (c.Tmp[1] - c.Bg[1]) * lv);
                    rgb[o + 2] = (byte)(c.Bg[2] + (c.Tmp[2] - c.Bg[2]) * lv);
                    continue;
                }
                double h;
                switch (c.Layout)
                {
                    case 1: h = Math.Abs(leds[i].Y - 0.5) * 2; break;               // from the middle outwards
                    case 2:
                        {
                            // bands across the rows, the level along the width: every row shows its share of the bands,
                            // the loudest of them, as every column does (the zone's rows - a laptop keyboard's six were a constant
                            // here once; and a row showed one band of its share and the
                            // others never showed - with 16 bands on six rows ten of them, the top treble among them)
                            int row = RowOf(leds[i], rows);
                            int lo = row * nb / rows, hi = (row + 1) * nb / rows;
                            if (hi <= lo) hi = lo + 1;
                            level = 0; peak = 0;
                            for (int b = lo; b < hi && b < nb; b++) { level = Math.Max(level, st.A[b]); peak = Math.Max(peak, st.B[b]); }
                            h = leds[i].X;
                            break;
                        }
                    default: h = 1.0 - leds[i].Y; break;
                }
                bool atPeak = marker && peak > 0.05
                              && (c.Layout == 2 ? peak >= c.CellLo[i] && peak < c.CellHi[i] : BarHolds(zone, leds[i], c.Layout == 1, peak));
                if (atPeak) { ColorMath.Set(rgb, o, c.Peak, 1.0); continue; }
                // lit once the level has passed the LED: a LED at level 0 (the middle of the mirrored bars on a strip, or
                // on a keyboard with an odd number of rows) lit at 0 <= 0, with no sound at all
                if (level > h) ColorMath.GradientClamped(c.Colors, h, rgb, o);
                else ColorMath.Set(rgb, o, c.Bg, 1.0);
            }
        }
    }
}
