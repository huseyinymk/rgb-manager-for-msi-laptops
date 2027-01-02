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
    /// Music-style level meter: the zone is split into columns that jump up on a beat and fall back down, with a
    /// bright peak marker that drops more slowly. The color of a segment comes from its height on the zone (green →
    /// yellow → red by default, from the bottom row to the top one), as Music spectrum colors its bars: a low bar is
    /// green to its top, and only a bar that climbs near the top shows the last color
    /// (the colors ran from the bottom of a bar to its own top, so a bar a third of the height ended in an
    /// orange near red, as a full one did). No audio input — the beats are generated, so it works offline. A strip or a
    /// single light has no height: each LED shows its column's level as brightness, without a peak marker
    /// (as Music spectrum's bar layouts).
    /// State per column: A = level, B = peak, C = time of the next kick; Extra = a Live object with the level each
    /// column's last kick is climbing to, beside the parameter cache.
    /// </summary>
    public class EqualizerEffect : EffectBase, IHardwareApproximation, IKeepsStateOnEdit
    {
        static readonly string[] DefaultColors = { "#00ff40", "#b4ff00", "#ffcc00", "#ff3000" };

        static readonly ParamSpec[] _params =
        {
            ParamSpec.Colors("colors", "Level colors", DefaultColors, "Color from the bottom of a bar to its top.").InGroup("Colors"),
            EffectSupport.Background("#000000", "Color of the unlit part of a column."),
            ParamSpec.Color("peak", "Peak color", "#ffffff", "Color of the marker that hangs at the highest level.").InGroup("Colors").OnArea(),
            EffectSupport.Speed(1.0, "Overall pace of the beats."),
            // the automatic count by the zone's kind (EffectSupport.AutoColumns), not "the bar" of one laptop
            ParamSpec.Number("columns", "Columns", 0, 0, 60, 1, "", "Number of bars (0 = automatic).").InGroup("Shape"),
            ParamSpec.Number("decay", "Fall speed", 1.6, 0.2, 6, 0.1, "/s", "How fast a bar falls back after a beat.").InGroup("Motion"),
            ParamSpec.Number("peakFall", "Peak fall speed", 0.45, 0, 4, 0.05, "/s", "How fast the peak marker sinks (0 = it stays).").InGroup("Motion").OnArea(),
            ParamSpec.Number("beat", "Beat interval", 0.45, 0.1, 3, 0.05, "s", "Average time between two kicks of the same column.").InGroup("Motion")
        };

        class Cfg : EffectConfig
        {
            public List<int[]> Colors; public int[] Bg, Peak;
            public double Speed, Decay, PeakFall, Beat; public int Columns;
            public byte[] Tmp = new byte[3]; public int[] Col = new int[3];
        }

        /// <summary>
        /// What the layer keeps between frames in EffectState.Extra: the parameter cache and, beside it,
        /// the kicks under way. The targets used to sit in the Cfg itself, which is rebuilt whenever the parameters
        /// are handed over anew (EffectConfig: a new version or a new dictionary) while the levels in A go on: every
        /// bar that was climbing stopped half-way and fell back. Here only the Cfg is replaced. The compositor keeps the
        /// state through an edit (IKeepsStateOnEdit).
        /// </summary>
        sealed class Live
        {
            public Cfg Cfg;           // the parameter cache (derived settings only)
            public double[] Target;   // per column: the level a kick sends the bar to (0 = none pending)
        }

        public override string Id { get { return "equalizer"; } }
        public override string Name { get { return "Equalizer"; } }
        public override string Description { get { return "Level bars jump on the beat and fall back, each with a peak marker."; } }
        public override ParamSpec[] Params { get { return _params; } }

        public DeviceProgram Approximate(EffectParams p, LedPoint[] leds, ZoneInfo zone, ProgramLimits limits)
        {
            // the list the stream draws with: the program takes only its top and its middle color, so
            // it has no reason to cut it. Cut to 6 colors, a list of 7 or more kicked in its 6th color on the device
            // instead of the last one, the top of a full bar in the stream.
            List<int[]> colors = EffectSupport.Take(p.Colors("colors", DefaultColors), ParamSpec.MaxColors);
            int[] bg = p.Color("bg", "#000000");
            double speed = Math.Max(0.1, p.Num("speed", 1.0));
            double beat = Math.Max(0.1, p.Num("beat", 0.45)) / speed;
            var prog = new DeviceProgram();
            int[] top = colors[colors.Count - 1];
            prog.Steps.Add(new ProgramStep(top[0], top[1], top[2], DeviceProgram.TickUnits));          // kick
            int[] mid = colors[colors.Count / 2];
            prog.Steps.Add(new ProgramStep(mid[0], mid[1], mid[2], EffectSupport.Units(beat * 0.35)));     // fall
            prog.Steps.Add(new ProgramStep(bg[0], bg[1], bg[2], EffectSupport.Units(beat * 0.65)));
            EffectSupport.StartFromLastStep(prog);
            // One wave cycle for every four bars. The columns are read as Render reads them (a whole
            // number, 0 = automatic), and the cycles have no floor of 1 any more: with it 1, 2, 3 and 4 bars all made
            // the same program, a kick sweeping the whole zone, where two bars are its halves out of step. One bar
            // is the whole zone kicking as one piece, as it does in the stream (every LED reads the one level):
            // no wave at all, rather than a quarter of a cycle that still swept the kick across it.
            // Read by Render's own EffectSupport.ColumnsOf: a cap of 64 kept here gave a strip of
            // more LEDs fewer bars on the device (a strip of 120 LEDs got the wave of 64 bars where Render draws 120)
            int approxCols = EffectSupport.ColumnsOf(p, "columns", zone, leds);
            if (approxCols > 1) EffectSupport.WaveToward(prog.Wave, 1, 0, approxCols / 4.0);
            else prog.Wave.Enabled = false;
            EffectSupport.FitProgram(prog);
            return prog;
        }

        public override void Render(RenderContext ctx)
        {
            // the kicks under way outlast a rebuilt parameter cache (Live)
            Live live = ctx.State.Extra as Live;
            if (live == null) { live = new Live(); ctx.State.Extra = live; }
            Cfg c = live.Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg();
                EffectParams p = ctx.Params;
                c.Colors = EffectSupport.Take(p.Colors("colors", DefaultColors), ParamSpec.MaxColors);
                c.Bg = p.Color("bg", "#000000");
                c.Peak = p.Color("peak", "#ffffff");
                c.Speed = p.Num("speed", 1.0);
                // one column is allowed, as the slider offers it: one bar the width of the zone, every LED
                // measured against its level (a LED's column is X * (columns - 1), 0 for all). The floor of 2 played an
                // explicit 1 as two bars, and the one-LED logo (automatic: its one LED) ran two bars to show one of them.
                c.Columns = EffectSupport.ColumnsOf(p, "columns", ctx);
                c.Decay = p.Num("decay", 1.6);
                c.PeakFall = Math.Max(0, p.Num("peakFall", 0.45));
                c.Beat = p.Num("beat", 0.45);
                c.Stamp(ctx);
                live.Cfg = c;
            }
            EffectState st = ctx.State;
            int cols = c.Columns;
            double t = ctx.T, dt = ctx.Dt;
            if (st.A == null || st.A.Length != cols)
            {
                st.A = new double[cols]; st.B = new double[cols]; st.C = new double[cols];
                for (int i = 0; i < cols; i++) { st.A[i] = st.Rnd.NextDouble() * 0.4; st.B[i] = st.A[i]; st.C[i] = t + st.Rnd.NextDouble() * c.Beat; }
            }
            if (live.Target == null || live.Target.Length != cols) live.Target = new double[cols];
            double[] target = live.Target;
            for (int i = 0; i < cols; i++)
            {
                if (st.C[i] > t + 60) st.C[i] = t;                       // the layer clock restarted
                if (t >= st.C[i])
                {
                    target[i] = 0.35 + 0.65 * st.Rnd.NextDouble();       // a kick: the bar climbs there over a few frames, like a meter needle
                    // the next kick from when this one was due (a clock that jumped: from a
                    // second ago), not from the frame that found it: every beat grew by up to a frame, the bars kicked less
                    // often the fewer frames there were
                    st.C[i] = Math.Max(st.C[i], t - 1) + c.Beat / c.Speed * (0.55 + 0.9 * st.Rnd.NextDouble());
                }
                if (st.A[i] < target[i])
                {
                    st.A[i] += 14.0 * c.Speed * dt;                        // full scale in ~70 ms at speed 1
                    if (st.A[i] >= target[i]) { st.A[i] = target[i]; target[i] = 0; }
                }
                else
                {
                    target[i] = 0;
                    st.A[i] -= c.Decay * c.Speed * dt;
                    if (st.A[i] < 0) st.A[i] = 0;
                }
                if (st.A[i] > st.B[i]) st.B[i] = st.A[i];
                else { st.B[i] -= c.PeakFall * c.Speed * dt; if (st.B[i] < st.A[i]) st.B[i] = st.A[i]; }
            }
            LedPoint[] leds = SceneKit.SceneLeds(ctx);   // a strip's LEDs by their place along it, as the scene effects read them: an upright strip showed one color, a ring two mirrored halves
            byte[] rgb = ctx.Rgb;
            bool is2D = ctx.Zone != null && ctx.Zone.Is2D;
            for (int i = 0; i < leds.Length; i++)
            {
                int col = (int)(leds[i].X * (cols - 1) + 0.5);
                if (col < 0) col = 0; else if (col >= cols) col = cols - 1;
                double h = 1.0 - leds[i].Y;                 // height of this LED above the bottom
                double level = st.A[col], peak = st.B[col];
                if (!is2D)
                {
                    // A strip or a single light has no height: all its LEDs sit at one level (0.5), so
                    // a LED only switched on once its bar passed half the height, and while the peak hung within a quarter
                    // of the middle the peak marker painted the whole segment (measured: the built-in Equalizer
                    // profile's bar white 38 % of the time and black 25 %). Each LED shows its column's level as brightness
                    // instead, in the level's color - as Music spectrum's bar layouts do on such a zone
                    // and in step with the device's program (the top color at a kick, the middle
                    // one while the bar falls, then the background); no peak marker.
                    double lv = ColorMath.Clamp01(level);
                    ColorMath.GradientClamped(c.Colors, lv, c.Tmp, 0);
                    int o = i * 3;
                    rgb[o] = (byte)(c.Bg[0] + (c.Tmp[0] - c.Bg[0]) * lv);
                    rgb[o + 1] = (byte)(c.Bg[1] + (c.Tmp[1] - c.Bg[1]) * lv);
                    rgb[o + 2] = (byte)(c.Bg[2] + (c.Tmp[2] - c.Bg[2]) * lv);
                    continue;
                }
                // the peak marker: the key row whose stretch of the height holds the peak - one row at every height.
                // It was half a key unit around the LED (KeyPitch / 2): a row while rows were 1
                // high, but on the reference keyboard (rows as far apart as on the real one:
                // the function row 0.61 high, nearer the number row) it lit the function row and the number row at once,
                // and between rows a little more than 1 apart it went out (EffectSupport.RowStretch)
                double top, bottom;
                EffectSupport.RowStretch(ctx.Zone, leds[i], out top, out bottom);
                double peakY = 1.0 - peak;
                if (peakY >= top && peakY < bottom && peak > 0.02)
                {
                    ColorMath.Set(rgb, i * 3, c.Peak, 1.0);
                    continue;
                }
                if (h <= level)
                {
                    // the color of the LED's own height on the zone: a VU meter's - the segments
                    // keep their colors and a bar lights as many of them as it is high, as Music spectrum's bars and this
                    // effect's own strip (above) take the level's color; it was the height within the bar (h / level)
                    ColorMath.GradientClamped(c.Colors, h, c.Tmp, 0);
                    c.Col[0] = c.Tmp[0]; c.Col[1] = c.Tmp[1]; c.Col[2] = c.Tmp[2];
                    ColorMath.Set(rgb, i * 3, c.Col, 1.0);
                }
                else ColorMath.Set(rgb, i * 3, c.Bg, 1.0);
            }
            // a bar's top and the peak marker move by whole key rows: the rows hand over in a few frames, not one
            EffectSupport.SlewLimit(ctx.State, rgb, leds.Length, dt, 0.05);
        }
    }
}
