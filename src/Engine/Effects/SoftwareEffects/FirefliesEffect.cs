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
    /// Fireflies: a handful of soft glows drift slowly around the zone on their own wandering paths, each fading
    /// in and out on its own rhythm. Distinct from Starlight (fixed points that twinkle in place) and from Confetti
    /// (color noise): these MOVE, and they are dark most of the time, so the zone stays calm between blinks.
    /// State per fly: A, B = the phases of its drift across and down, C = the offset of its blink; its place is worked
    /// out every frame from them (two sines of unrelated periods, the Cfg's Fx / Fy).
    /// </summary>
    public class FirefliesEffect : EffectBase, IHardwareApproximation, IOverKeys, IUpgradesParams
    {
        static readonly ParamSpec[] _params =
        {
            EffectSupport.OneColorOrMore("Glow colors", "#c8ff32", "Colors of the fireflies, in turn."),
            EffectSupport.Background("#01030a", "Color of the night around them."),
            EffectSupport.Speed(1.0, "How fast they drift and blink."),
            ParamSpec.Number("count", "Fireflies", 7, 1, 30, 1, "", "How many are in the air.").InGroup("Shape"),
            ParamSpec.Number("size", "Glow size", 0.22, 0.05, 0.8, 0.01, "", "Radius of one glow.").InGroup("Shape"),
            ParamSpec.Number("blink", "Blink time", 2.4, 0.4, 10, 0.1, "s", "How long one fade-in / fade-out cycle takes.").InGroup("Motion"),
            ParamSpec.Number("duty", "Lit fraction", 0.4, 0.05, 1, 0.05, "", "How much of that cycle the fly is visible.").InGroup("Motion")
        };

        class Cfg : EffectConfig
        {
            public List<int[]> Colors; public int[] Bg; public double Speed, Size, Blink, Duty, Aspect; public int Count;
            public double[] Fx, Fy, Lvl;
        }

        public override string Id { get { return "fireflies"; } }
        public override string Name { get { return "Fireflies"; } }
        public override string Description { get { return "Soft glows drift slowly through the dark, fading in and out."; } }
        public override ParamSpec[] Params { get { return _params; } }
        public void Upgrade(Dictionary<string, object> p) { EffectSupport.ColorToColors(p); }

        /// <summary>
        /// In-device version: a slow fade up to the glow color and back to the night, offset along the zone.
        /// The half glow is the color at 0.45 over the night, as Render mixes a fly: scaled on its own it dipped
        /// below a night that is not black.
        /// </summary>
        public DeviceProgram Approximate(EffectParams p, LedPoint[] leds, ZoneInfo zone, ProgramLimits limits)
        {
            int[] bg = p.Color("bg", "#01030a");
            List<int[]> colors = EffectSupport.Take(p.Colors("colors", new[] { "#c8ff32" }), DeviceProgram.MaxSteps / 2);
            double speed = p.Num("speed", 1.0);
            double blink = Math.Max(0.4, p.Num("blink", 2.4)) / speed;
            double duty = EffectSupport.Clamp(p.Num("duty", 0.4), 0.05, 1);
            var prog = new DeviceProgram();
            foreach (int[] col in colors)
            {
                if (colors.Count * 4 > DeviceProgram.MaxSteps)
                {
                    // five colors and more: up and down again, two steps each
                    prog.Steps.Add(new ProgramStep(col[0], col[1], col[2], EffectSupport.Units(blink * duty * 0.5)));
                    prog.Steps.Add(new ProgramStep(bg[0], bg[1], bg[2], EffectSupport.Units(blink * (1 - duty * 0.5))));
                    continue;
                }
                int[] half = EffectSupport.Toward(bg, col, 0.45);
                prog.Steps.Add(new ProgramStep(half[0], half[1], half[2], EffectSupport.Units(blink * duty * 0.4)));
                prog.Steps.Add(new ProgramStep(col[0], col[1], col[2], EffectSupport.Units(blink * duty * 0.2)));
                prog.Steps.Add(new ProgramStep(half[0], half[1], half[2], EffectSupport.Units(blink * duty * 0.4)));
                prog.Steps.Add(new ProgramStep(bg[0], bg[1], bg[2], EffectSupport.Units(blink * (1 - duty))));
            }
            EffectSupport.StartFromLastStep(prog);
            EffectSupport.WaveToward(prog.Wave, 1, 1, Math.Max(1, p.Num("count", 7) / 2.5) / colors.Count);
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
                c.Colors = EffectSupport.Take(p.Colors("colors", new[] { "#c8ff32" }), ParamSpec.MaxColors);
                c.Bg = p.Color("bg", "#01030a");
                c.Speed = p.Num("speed", 1.0);
                c.Size = p.Num("size", 0.22);
                c.Blink = p.Num("blink", 2.4);
                c.Duty = EffectSupport.Clamp(p.Num("duty", 0.4), 0.05, 1);
                c.Count = p.Int("count", 7);
                c.Aspect = EffectSupport.AspectX(ctx.Zone);
                if (c.Size < EffectSupport.KeyPitch(ctx.Zone)) c.Size = EffectSupport.KeyPitch(ctx.Zone);
                c.Fx = new double[c.Count]; c.Fy = new double[c.Count]; c.Lvl = new double[c.Count];
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            EffectState st = ctx.State;
            int n = c.Count;
            if (st.A == null || st.A.Length != n)
            {
                st.A = new double[n]; st.B = new double[n]; st.C = new double[n];
                for (int i = 0; i < n; i++)
                {
                    st.A[i] = st.Rnd.NextDouble() * 6.28;        // drift phase x
                    st.B[i] = st.Rnd.NextDouble() * 6.28;        // drift phase y
                    st.C[i] = st.Rnd.NextDouble();               // blink offset
                }
            }
            double t = ctx.T * c.Speed;
            // Per-fly pre-pass: position and brightness depend on the fly, so they cost O(flies), not O(flies x LEDs).
            for (int i = 0; i < n; i++)
            {
                // two sines of unrelated periods give an unhurried, non-repeating wander inside the zone
                c.Fx[i] = 0.5 + 0.42 * Math.Sin(t * 0.23 + st.A[i]) * Math.Cos(t * 0.11 + st.B[i] * 0.5);
                c.Fy[i] = 0.5 + 0.40 * Math.Sin(t * 0.17 + st.B[i]);
                double ph = (t / Math.Max(0.05, c.Blink) + st.C[i]) % 1.0;   // never below 0: neither t nor the blink offset (0..1) is
                c.Lvl[i] = ph >= c.Duty ? 0 : Math.Sin(ph / c.Duty * Math.PI);   // one smooth rise and fall, then dark
            }
            LedPoint[] leds = ctx.Leds;
            byte[] rgb = ctx.Rgb;
            double invSize = 1.0 / c.Size;
            for (int j = 0; j < leds.Length; j++)
            {
                double r = 0, g = 0, b = 0, cover = 0;
                double lx = leds[j].X, ly = leds[j].Y;
                for (int i = 0; i < n; i++)
                {
                    double lvl = c.Lvl[i];
                    if (lvl <= 0) continue;
                    double dx = (lx - c.Fx[i]) * c.Aspect, dy = ly - c.Fy[i];
                    double d = Math.Sqrt(dx * dx + dy * dy) * invSize;
                    if (d >= 1) continue;
                    double k = (1 - d) * (1 - d) * lvl;
                    int[] col = EffectSupport.InTurn(c.Colors, i);
                    r += col[0] * k; g += col[1] * k; b += col[2] * k;
                    cover += k;
                }
                // where glows overlap, their levels summing past 1, the LED is the color (as Warp's
                // streaks) - of several colors their mix: each moved the night on toward the color and together they went
                // beyond it - past the color, and in a channel where the color is darker than the night below both of them
                if (cover > 1) { r /= cover; g /= cover; b /= cover; }
                ColorMath.Light(rgb, j * 3, c.Bg, r, g, b, cover);
            }
        }
    }
}
