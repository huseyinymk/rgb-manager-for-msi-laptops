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
    /// A bright band with a wide soft halo sweeping across columns, rows or diagonals.
    /// core = max(0, 1 - d), halo the same over band*haloWidth, d from the LED's area (EffectSupport.LineOff),
    /// k = max(core, halo), rgb = bg + (color - bg) * k. Vertical directions use LedPoint.Y (logical rows).
    /// A bouncing band travels between the first and the last LED along the axis - of the LEDs its layer covers
    /// - and turns on them, so it never pauses at the ends; one that restarts at the first
    /// edge runs in from before the first LED and out past the last with its halo (reach), so no LED jumps
    /// where a pass meets the next. LEDs that all sit at one place along the axis (a single light; a strip swept up or
    /// down) get a track the width of the zone through them.
    /// </summary>
    public class SweepEffect : EffectBase, IHardwareApproximation, IUpgradesParams
    {
        static readonly string[] DirectionOptions = { "left-right", "right-left", "top-bottom", "bottom-top", "diagonal", "diagonal-reverse" };
        static readonly string[] DirectionLabels = { "Left → right", "Right → left", "Top → bottom", "Bottom → top", "Diagonal (top-left → bottom-right)", "Diagonal (bottom-right → top-left)" };

        static readonly ParamSpec[] _params =
        {
            ParamSpec.Enum("direction", "Direction", "left-right", DirectionOptions, DirectionLabels, "Which way the band travels.").InGroup("Motion"),
            ParamSpec.Number("period", "Seconds per pass", 4, 0.2, 30, 0.1, "s", "Time for one pass from one edge to the other.").InGroup("Motion"),
            // "on a keyboard": the width is a share of the zone, one key only where it is a keyboard
            ParamSpec.Number("bandWidth", "Band width", 0.06, 0.01, 0.5, 0.005, "", "Width of the bright core.").InGroup("Shape").When("direction", "left-right", "right-left", "diagonal", "diagonal-reverse"),
            ParamSpec.Number("rowBandWidth", "Row band width", 0.09, 0.01, 0.5, 0.005, "", "Height of the bright core for row sweeps (top/bottom directions).").InGroup("Shape").When("direction", "top-bottom", "bottom-top"),
            ParamSpec.Number("haloWidth", "Halo width", 3.5, 1, 10, 0.1, "×", "Width of the soft halo as a multiple of the band width.").InGroup("Shape"),
            ParamSpec.Number("haloLevel", "Halo level", 0.55, 0, 1, 0.01, "", "Brightness of the halo right next to the core.").InGroup("Shape"),
            ParamSpec.Bool("bounce", "Bounce", false, "Travel back and forth instead of restarting at the first edge.").InGroup("Motion"),
            EffectSupport.OneColorOrMore("Colors", "#ffffff", "Colors of the band, one per pass."),
            EffectSupport.Background("#000028", "Color of the LEDs outside the band.")
        };

        class Cfg : EffectConfig
        {
            public int Dir; public double Period, Band, HaloWidth, HaloLevel; public bool Bounce; public List<int[]> Colors; public int[] Bg;
            public LedPoint[] Leds; public int[] Mask; public double[] Proj, From, To; public double Min, Max, HalfKey;   // the walls along the way the band goes, recomputed only when the LED set or the layer's mask changes
        }

        public override string Id { get { return "sweep"; } }
        public override string Name { get { return "Sweep"; } }
        public override string Description { get { return "A bright band with a soft halo sweeps across the columns, rows or diagonals."; } }
        public override ParamSpec[] Params { get { return _params; } }
        public void Upgrade(Dictionary<string, object> p) { EffectSupport.ColorToColors(p); }

        static double Project(LedPoint p, int dir)
        {
            switch (dir)
            {
                case 2: case 3: return p.Y;
                case 4: case 5: return (p.X + p.Y) * 0.5;
                default: return p.X;
            }
        }

        static int DirIndex(EffectParams p)
        {
            int d = Array.IndexOf(DirectionOptions, p.Enum("direction", "left-right", DirectionOptions));
            return d < 0 ? 0 : d;
        }

        /// <summary>
        /// One pass from edge to edge - there and back with Bounce (Render's triangle takes two periods).
        /// With Bounce the pass was one period: a trigger's next pass jumped the band back from the far edge.
        /// As many of them as it takes the colors to come round.
        /// </summary>
        public override double CycleSeconds(EffectParams p, ZoneInfo zone)
        {
            double period = p.Num("period", 4);
            int n = EffectSupport.Take(p.Colors("colors", new[] { "#ffffff" }), ParamSpec.MaxColors).Count;
            return (p.Bool("bounce", false) && n % 2 == 1 ? 2 * n : n) * period;
        }

        /// <summary>One pulse (color up, color down, background hold) per pass with a wave block along the direction (bounce ignored).</summary>
        public DeviceProgram Approximate(EffectParams p, LedPoint[] leds, ZoneInfo zone, ProgramLimits limits)
        {
            int dir = DirIndex(p);
            double period = p.Num("period", 4);
            bool rows = dir == 2 || dir == 3;
            double band = rows ? p.Num("rowBandWidth", 0.09) : p.Num("bandWidth", 0.06);
            double halo = Math.Max(1, p.Num("haloWidth", 3.5));
            int[] bg = p.Color("bg", "#000028");
            List<int[]> colors = EffectSupport.Take(p.Colors("colors", new[] { "#ffffff" }), DeviceProgram.MaxSteps / 2);
            double width = EffectSupport.Clamp(2 * band * halo, 0.05, 0.9);   // visible width as a fraction of the zone
            double pulse = Math.Max(0.32, width * period);
            var prog = new DeviceProgram();
            double rest = period - pulse;
            foreach (int[] color in colors)
            {
                prog.Steps.Add(new ProgramStep(color[0], color[1], color[2], EffectSupport.Units(pulse / 2)));
                // with six colors and more no step is left for the rest: the band fades out over it
                bool hold = rest > 0.16 && colors.Count * 3 <= DeviceProgram.MaxSteps;
                prog.Steps.Add(new ProgramStep(bg[0], bg[1], bg[2], EffectSupport.Units(hold || rest <= 0.16 ? pulse / 2 : pulse / 2 + rest)));
                if (hold) prog.Steps.Add(new ProgramStep(bg[0], bg[1], bg[2], EffectSupport.Units(rest)));
            }
            EffectSupport.StartFromLastStep(prog);
            int tx = 0, ty = 0;
            switch (dir)
            {
                case 0: tx = 1; break;
                case 1: tx = -1; break;
                case 2: ty = 1; break;
                case 3: ty = -1; break;
                case 4: tx = 1; ty = 1; break;
                default: tx = -1; ty = -1; break;
            }
            EffectSupport.WaveToward(prog.Wave, tx, ty, 1.0 / colors.Count);   // one band crosses at a time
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
                c.Dir = DirIndex(p);
                c.Period = p.Num("period", 4);
                bool rows = c.Dir == 2 || c.Dir == 3;
                c.Band = rows ? p.Num("rowBandWidth", 0.09) : p.Num("bandWidth", 0.06);
                c.HaloWidth = Math.Max(1, p.Num("haloWidth", 3.5));
                c.HaloLevel = EffectSupport.Clamp(p.Num("haloLevel", 0.55), 0, 1);
                c.Bounce = p.Bool("bounce", false);
                c.Colors = EffectSupport.Take(p.Colors("colors", new[] { "#ffffff" }), ParamSpec.MaxColors);
                c.Bg = p.Color("bg", "#000028");
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            LedPoint[] leds = SceneKit.SceneLeds(ctx);   // a strip's LEDs by their place along it, as the scene effects read them: an upright strip showed one color, a ring two mirrored halves
            byte[] rgb = ctx.Rgb;
            if (!object.ReferenceEquals(c.Leds, leds) || !object.ReferenceEquals(c.Mask, ctx.Mask))
            {
                // The projection of a LED onto the sweep axis is fixed: resolve it once per LED set, not per frame.
                c.Leds = leds; c.Mask = ctx.Mask;
                c.Proj = new double[leds.Length]; c.From = new double[leds.Length]; c.To = new double[leds.Length];
                c.HalfKey = c.Dir >= 4 ? 0.5 * (EffectSupport.HalfKey(ctx.Zone, false) + EffectSupport.HalfKey(ctx.Zone, true)) : EffectSupport.HalfKey(ctx.Zone, c.Dir >= 2);
                double lo = 1, hi = 0;
                for (int i = 0; i < leds.Length; i++)
                {
                    double v = Project(leds[i], c.Dir);
                    c.Proj[i] = v;
                    // the key's area along the way the band goes (EffectSupport.LineOff)
                    LedPoint p = leds[i];
                    double before = c.Dir >= 4 ? 0.5 * (p.Left + p.Top) : c.Dir >= 2 ? p.Top : p.Left, after = c.Dir >= 4 ? 0.5 * (p.Right + p.Bottom) : c.Dir >= 2 ? p.Bottom : p.Right;
                    c.From[i] = v - before; c.To[i] = v + after;
                    if (v < lo) lo = v;
                    if (v > hi) hi = v;
                }
                if (hi < lo) { lo = 0; hi = 1; }
                // between the LEDs the layer covers (its mask), where they spread along the way
                // the band goes, as the other moving effects take their walls (EffectSupport.Extent): a band on the main keys
                // of the reference keyboard ran on over the numpad, out of sight, and a bouncing one turned there.
                // Sweep keeps them: an earlier change named six effects, and there were the
                // band, a moving thing of their kind (an earlier change counts it), take its walls as they do.
                // Where the covered LEDs spread at least a band's core wide (2 × Band width): a narrower mask has the zone's
                // walls, and its keys shine as the band goes by
                int[] mask = ctx.Mask;
                if (mask != null)
                {
                    double mlo = double.PositiveInfinity, mhi = double.NegativeInfinity;
                    for (int k = 0; k < mask.Length; k++)
                    {
                        int i = mask[k];
                        if (i < 0 || i >= leds.Length) continue;
                        if (c.Proj[i] < mlo) mlo = c.Proj[i];
                        if (c.Proj[i] > mhi) mhi = c.Proj[i];
                    }
                    if (mhi - mlo >= Math.Max(EffectSupport.OnePlace, 2 * c.Band)) { lo = mlo; hi = mhi; }
                }
                // LEDs that all sit at one place along the axis - a single light, a strip swept top
                // to bottom - get a track the width of the zone through them, as EffectSupport.Track gives Comet and Juggle:
                // the band passes them and they flash. A bouncing band (no reach) stood still on them at full strength for
                // good (the logo and the bar swept top to bottom at 255 all the time), where the device's
                // program pulses once a pass.
                if (hi - lo < EffectSupport.OnePlace) { double mid = 0.5 * (lo + hi); lo = mid - 0.5; hi = mid + 0.5; }
                c.Min = lo; c.Max = hi;
            }
            double min = c.Min, max = c.Max;
            double u = ctx.T / c.Period;
            double f = c.Bounce ? EffectSupport.Triangle(u) : EffectSupport.Wrap01(u);
            if (c.Dir == 1 || c.Dir == 3 || c.Dir == 5) f = 1.0 - f;   // reversed directions
            int[] color = EffectSupport.InTurn(c.Colors, (long)Math.Floor(u));   // one pass, one color
            double haloR = c.Band * c.HaloWidth;
            // A pass that restarts at the first edge (no bounce) runs from "the light has not reached the first LED
            // yet" to "it has left the last one": before, the band's centre ran from the first LED to the last, so at
            // the end of every pass the halo around it (a fifth of the zone wide) went dark in one frame and the halo
            // at the other end came on in the same frame - 36 of the reference keyboard's 98 keys jumped at once. A
            // bouncing band turns on the outermost LEDs as before (it must not leave the zone, or it would pause at
            // the ends).
            double reach = c.Bounce ? 0 : EffectSupport.LineReach(Math.Max(c.Band, c.HaloLevel > 0 ? haloR : 0), c.HalfKey);
            double pos = (min - reach) + (max - min + 2 * reach) * f;
            for (int i = 0; i < leds.Length; i++)
            {
                double core = Math.Max(0, 1.0 - EffectSupport.LineOff(c.From[i], c.To[i], pos, c.Band, c.HalfKey));
                double halo = c.HaloLevel * Math.Max(0, 1.0 - EffectSupport.LineOff(c.From[i], c.To[i], pos, haloR, c.HalfKey));
                double k = Math.Max(core, halo);
                ColorMath.Mix(rgb, i * 3, c.Bg, color, k);
            }
        }
    }
}
