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
using RgbManagerForMsiLaptops.Core;

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>
    /// Checkerboard: the zone is tiled into blocks that alternate between two colors, and the whole board
    /// cross-fades so the two colors trade places. An optional diagonal offset makes the swap sweep across the
    /// zone instead of flipping everywhere at once. Distinct from Marquee chase (moving dots) and Strobe
    /// (whole-zone flashes): here the pattern stays put and only the colors travel through it.
    /// </summary>
    public class CheckerEffect : EffectBase, IHardwareApproximation
    {
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Color("colorA", "Color A", "#ff2a5a", "Color of the first set of tiles.").InGroup("Colors"),
            ParamSpec.Color("colorB", "Color B", "#00c8ff", "Color of the other set.").InGroup("Colors"),
            EffectSupport.Speed(1.0, "How often the two colors trade places."),
            ParamSpec.Number("tileX", "Tiles across", 8, 1, 30, 1, "", "How many tiles fit across the device.").InGroup("Shape"),
            ParamSpec.Number("tileY", "Tiles down", 3, 1, 12, 1, "", "How many tiles fit down the device.").InGroup("Shape"),
            ParamSpec.Number("sweep", "Sweep", 0.35, 0, 1, 0.05, "", "0 = the whole board flips at once, 1 = the swap sweeps across it.").InGroup("Motion"),
            ParamSpec.Number("sharpness", "Sharpness", 0.5, 0, 1, 0.05, "", "0 = a slow cross-fade, 1 = a hard snap.").InGroup("Motion")
        };

        class Cfg : EffectConfig
        {
            public int[] A, B; public double Speed, Sweep, Sharp; public int TileX, TileY;
        }

        public override string Id { get { return "checker"; } }
        public override string Name { get { return "Checkerboard"; } }
        public override string Description { get { return "Two colors tile the device and keep trading places."; } }
        public override ParamSpec[] Params { get { return _params; } }

        /// <summary>One pass = the two colors have traded places and traded back (half a swap cycle per second × speed).</summary>
        public override double CycleSeconds(EffectParams p, ZoneInfo zone) { return 2.0 / p.Num("speed", 1.0); }

        /// <summary>
        /// In-device version: the two colors alternating, with the wave giving neighbouring tiles their offset.
        /// One loop is the pass, 2 / speed, counted in ticks and shared by the two fades (EffectSupport.ShareLoop):
        /// each fade was 0.9 / speed, so the device traded the colors a tenth faster than the stream (17.92 s for 20 at the
        /// slowest speed).
        /// </summary>
        public DeviceProgram Approximate(EffectParams p, LedPoint[] leds, ZoneInfo zone, ProgramLimits limits)
        {
            int[] a = p.Color("colorA", "#ff2a5a"), b = p.Color("colorB", "#00c8ff");
            var prog = new DeviceProgram();
            int[] units = EffectSupport.ShareLoop(CycleSeconds(p, zone), new[] { a, b });
            prog.Steps.Add(new ProgramStep(a[0], a[1], a[2], units[0]));
            prog.Steps.Add(new ProgramStep(b[0], b[1], b[2], units[1]));
            EffectSupport.StartFromLastStep(prog);
            EffectSupport.WaveToward(prog.Wave, 1, 0, Math.Max(1, p.Num("tileX", 8) / 2.0));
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
                c.A = p.Color("colorA", "#ff2a5a");
                c.B = p.Color("colorB", "#00c8ff");
                c.Speed = p.Num("speed", 1.0);
                c.Sweep = EffectSupport.Clamp(p.Num("sweep", 0.35), 0, 1);
                c.Sharp = EffectSupport.Clamp(p.Num("sharpness", 0.5), 0, 1);
                c.TileX = p.Int("tileX", 8);
                c.TileY = p.Int("tileY", 3);
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            LedPoint[] leds = ctx.Leds;
            byte[] rgb = ctx.Rgb;
            double t = ctx.T * c.Speed * 0.5;
            // sharpness pushes the cross-fade towards a square wave by steepening the curve around the midpoint
            double exp = 1.0 + c.Sharp * 8.0;
            for (int i = 0; i < leds.Length; i++)
            {
                int tx = (int)(leds[i].X * c.TileX); if (tx >= c.TileX) tx = c.TileX - 1; if (tx < 0) tx = 0;
                int ty = (int)(leds[i].Y * c.TileY); if (ty >= c.TileY) ty = c.TileY - 1; if (ty < 0) ty = 0;
                bool odd = ((tx + ty) & 1) != 0;
                double ph = t - c.Sweep * (tx + ty) * 0.12;             // diagonal offset: the swap sweeps across
                double f = 0.5 - 0.5 * Math.Cos(ph * 2 * Math.PI);      // 0 → 1 → 0
                f = f <= 0.5 ? 0.5 * Math.Pow(f * 2, exp) : 1.0 - 0.5 * Math.Pow((1 - f) * 2, exp);
                if (odd) f = 1.0 - f;
                ColorMath.Mix(rgb, i * 3, c.A, c.B, f);
            }
        }
    }
}
