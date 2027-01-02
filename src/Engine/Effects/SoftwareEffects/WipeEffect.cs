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
    /// Paint-roller wipe: a solid color sweeps in from one edge and fills the zone, then the next color of the
    /// list wipes over it, and so on around the list. Distinct from the band sweep — this is a moving fill FRONT,
    /// not a stripe. Approximated in-device as the palette running through the wave block.
    /// </summary>
    public class WipeEffect : EffectBase, IHardwareApproximation
    {
        static readonly string[] DefaultColors = { "#ff0040", "#ff9000", "#00c8ff", "#8000ff" };
        static readonly string[] DirOptions = { "left", "right", "up", "down", "middle", "ends" };
        static readonly string[] DirLabels = { "From the left", "From the right", "From the top", "From the bottom", "From the middle", "From both sides" };

        static readonly ParamSpec[] _params =
        {
            ParamSpec.Colors("colors", "Colors", DefaultColors, "Colors wiped over one another in turn.").InGroup("Colors"),
            ParamSpec.Number("period", "Seconds per wipe", 1.4, 0.2, 10, 0.1, "s", "Time for one color to cover the device.").InGroup("Motion"),
            ParamSpec.Number("softness", "Edge softness", 0.12, 0.01, 0.6, 0.01, "", "Width of the soft boundary of the wipe front.").InGroup("Shape"),
            ParamSpec.Enum("direction", "Direction", "left", DirOptions, DirLabels, "Where each wipe starts.").InGroup("Motion").OnRow()
        };

        class Cfg : EffectConfig { public List<int[]> Colors; public double Period, Soft; public int Dir; }

        public override string Id { get { return "wipe"; } }
        public override string Name { get { return "Color wipe"; } }
        public override string Description { get { return "Solid colors sweep in and paint over one another like a roller."; } }
        public override ParamSpec[] Params { get { return _params; } }

        static int DirIndex(EffectParams p) { int d = Array.IndexOf(DirOptions, p.Enum("direction", "left", DirOptions)); return d < 0 ? 0 : d; }
        static double Coord(LedPoint p, int dir)
        {
            switch (dir) { case 1: return 1 - p.X; case 2: return p.Y; case 3: return 1 - p.Y; case 4: return 2 * Math.Abs(p.X - 0.5); case 5: return 1 - 2 * Math.Abs(p.X - 0.5); default: return p.X; }
        }

        /// <summary>
        /// The colors in list order, each wiping over the one before as in Render (color k + 1 over color k).
        /// They were added from the last to the first: red, orange, cyan, purple streamed, purple, cyan, orange,
        /// red on the device.
        /// One front at a time, as in Render: the wave spreads a wipe's time - the time the front
        /// takes to cross the zone, period / (1 + softness) - over the zone, so one loop of all the colors spans 1 /
        /// (colors × (1 + softness)) of a cycle across it. It spread a whole loop across the zone: every color was on it
        /// at once as stripes creeping one stripe a period (a tenth of the stream's front speed). And a color comes in as
        /// the stream's soft edge passes a LED (softness / (1 + softness) of the period) and then holds, where one fade over
        /// the whole period drew the edge the width of the zone; more than eight colors keep one fade each (a fade and a
        /// hold for each would take more than the 16 steps), as does a wipe too short for an edge and a hold.
        /// </summary>
        public DeviceProgram Approximate(EffectParams p, LedPoint[] leds, ZoneInfo zone, ProgramLimits limits)
        {
            List<int[]> colors = EffectSupport.Take(p.Colors("colors", DefaultColors), DeviceProgram.MaxSteps);
            double period = Math.Max(0.2, p.Num("period", 1.4));
            double soft = p.Num("softness", 0.12);
            int n = colors.Count;
            int[] wipes = EffectSupport.ShareLoop(n * period, colors);   // the loop in whole ticks, shared out
            var prog = new DeviceProgram();
            for (int i = 0; i < n; i++)
            {
                int[] c = colors[i];
                int ticks = wipes[i] / DeviceProgram.TickUnits, edge = Math.Max(1, (int)Math.Round(ticks * soft / (1 + soft)));
                bool hold = 2 * n <= DeviceProgram.MaxSteps && edge < ticks;
                prog.Steps.Add(new ProgramStep(c[0], c[1], c[2], (hold ? edge : ticks) * DeviceProgram.TickUnits));
                if (hold) prog.Steps.Add(new ProgramStep(c[0], c[1], c[2], (ticks - edge) * DeviceProgram.TickUnits));
            }
            EffectSupport.StartFromLastStep(prog);
            int dir = DirIndex(p);
            int tx = dir == 0 ? 1 : dir == 1 ? -1 : 0;
            int ty = dir == 2 ? 1 : dir == 3 ? -1 : 0;
            EffectSupport.WaveToward(prog.Wave, tx, ty, 1.0 / (n * (1 + soft)));
            if (dir >= 4)
            {
                // from the middle out or from both ends to it: half the width
                prog.Wave.AxisX = true; prog.Wave.AxisY = false;
                prog.Wave.OriginX = 0.5; prog.Wave.OriginY = 0.5; prog.Wave.Outward = dir == 4;
                prog.Wave.Repeats = 2.0 / (n * (1 + soft));
            }
            EffectSupport.FitProgram(prog);
            return prog;
        }

        /// <summary>
        /// One wipe per color: every color has covered the zone once and the first one is on top again.
        /// It was one wipe, but Render picks the colors from floor(T / period) and a trigger starts every pass from
        /// T = 0: "N times" wiped the second color over the first every pass, the third and fourth never showed, and each
        /// pass snapped the zone back to the first color.
        /// </summary>
        public override double CycleSeconds(EffectParams p, ZoneInfo zone)
        {
            return EffectSupport.Take(p.Colors("colors", DefaultColors), ParamSpec.MaxColors).Count * Math.Max(0.2, p.Num("period", 1.4));
        }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg();
                EffectParams p = ctx.Params;
                c.Colors = EffectSupport.Take(p.Colors("colors", DefaultColors), ParamSpec.MaxColors);
                c.Period = Math.Max(0.2, p.Num("period", 1.4));
                c.Soft = p.Num("softness", 0.12);
                c.Dir = ctx.Leds.Length == 1 ? 0 : DirIndex(p);   // a single light has no sides to start from
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            LedPoint[] leds = SceneKit.SceneLeds(ctx);   // a strip's LEDs by their place along it, as the scene effects read them: an upright strip showed one color, a ring two mirrored halves
            byte[] rgb = ctx.Rgb;
            int count = c.Colors.Count;
            double u = ctx.T / c.Period;
            int step = (int)Math.Floor(u);
            double frac = u - step;                          // 0..1 progress of the current wipe front
            int prevIdx = ((step % count) + count) % count;  // color already covering the zone
            int newIdx = (prevIdx + 1) % count;              // color wiping in now
            int[] prev = c.Colors[prevIdx], next = c.Colors[newIdx];
            double front = frac * (1 + c.Soft);              // front position incl. soft edge
            for (int i = 0; i < leds.Length; i++)
            {
                double x = Coord(leds[i], c.Dir);
                double m = (front - x) / c.Soft;             // 1 = fully new, 0 = still previous
                if (m <= 0) ColorMath.Set(rgb, i * 3, prev, 1.0);
                else if (m >= 1) ColorMath.Set(rgb, i * 3, next, 1.0);
                else ColorMath.Mix(rgb, i * 3, prev, next, m);
            }
        }
    }
}
