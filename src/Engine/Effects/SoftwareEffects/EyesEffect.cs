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
    /// Eyes in the dark: pairs of glowing eyes open somewhere on the zone, blink now and then, glance to the
    /// side, and fade away; a while later another pair opens elsewhere (the "Halloween eyes" of the LED strips).
    /// Distinct from Starlight and Fireflies: the lights come in pairs, they blink, and they live for seconds.
    /// A single light is a single eye. State: A = Slot (nine) values per eye pair (see the slot layout), B[0] = the
    /// spawn timer; the eyes' spacing is the zone's (Cfg.Spacing).
    /// </summary>
    public class EyesEffect : EffectBase, IHardwareApproximation, IOverKeys
    {
        // a pair's values: active, x, y, color index, seconds left, seconds to the next blink, seconds left of the blink
        // under way, look offset, and the pair's whole life (its fade in and out are timed against it)
        const int Slot = 9;
        static readonly string[] DefaultColors = { "#ffd000", "#ff2000", "#40ff40" };

        /// <summary>
        /// The colors of the list the device's own program plays (Approximate): four steps
        /// each - open, a blink, open, closed. As many as the program's steps hold, four: it kept
        /// three once (12 of the 16 steps), and now the device plays a fourth color
        /// of a longer list (the effect self-test holds the program to it).
        /// </summary>
        const int ProgramColors = DeviceProgram.MaxSteps / 4;

        static readonly ParamSpec[] _params =
        {
            ParamSpec.Colors("colors", "Eye colors", DefaultColors, "Every new pair picks one of these colors.").InGroup("Colors"),
            EffectSupport.Background("#000000", "Color of the dark around the eyes."),
            ParamSpec.Number("count", "Pairs", 2, 1, 4, 1, "", "How many pairs of eyes can be open at once.").InGroup("Shape"),
            ParamSpec.Number("life", "Open for", 4, 1, 12, 0.5, "s", "How long a pair stays before it fades away.").InGroup("Motion"),
            ParamSpec.Number("blinks", "Blinks", 0.6, 0.1, 3, 0.1, "/s", "How often a pair blinks.").InGroup("Motion"),
            // "on a keyboard": one key is what 1 means only there (on a strip an eye is sized by its LEDs)
            ParamSpec.Number("size", "Eye size", 1.0, 0.5, 2, 0.05, "", "Size of an eye (1 ≈ one key on a keyboard).").InGroup("Shape").OnRow(),
            ParamSpec.Bool("look", "Glance around", true, "The eyes shift to the side now and then.").InGroup("Motion")
        };

        class Cfg : EffectConfig
        {
            public List<int[]> Colors; public int[] Bg; public int Count; public double Life, Blinks, Size; public bool Look;
            public double Radius, Spacing, Aspect;   // per zone shape
            public double[] Glow;                    // per LED, this frame: the eyes' light (r, g, b) and how much of the LED they cover
        }

        public override string Id { get { return "eyes"; } }
        public override string Name { get { return "Eyes in the dark"; } }
        public override string Description { get { return "Pairs of glowing eyes open in the dark, blink, glance around and fade away."; } }
        public override ParamSpec[] Params { get { return _params; } }

        /// <summary>In-device stand-in: an eye color that opens, blinks and closes, then the next color.</summary>
        public DeviceProgram Approximate(EffectParams p, LedPoint[] leds, ZoneInfo zone, ProgramLimits limits)
        {
            List<int[]> colors = EffectSupport.Take(p.Colors("colors", DefaultColors), ProgramColors);
            int[] bg = p.Color("bg", "#000000");
            double life = EffectSupport.Clamp(p.Num("life", 4), 1, 12);
            var prog = new DeviceProgram();
            foreach (int[] c in colors)
            {
                prog.Steps.Add(new ProgramStep(c[0], c[1], c[2], EffectSupport.Units(life * 0.55)));
                prog.Steps.Add(new ProgramStep(bg[0], bg[1], bg[2], DeviceProgram.TickUnits));   // a blink
                prog.Steps.Add(new ProgramStep(c[0], c[1], c[2], EffectSupport.Units(life * 0.45)));
                prog.Steps.Add(new ProgramStep(bg[0], bg[1], bg[2], EffectSupport.Units(Math.Max(0.32, life * 0.4))));
            }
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
                c.Colors = p.Colors("colors", DefaultColors);
                c.Bg = p.Color("bg", "#000000");
                c.Count = p.Int("count", 2);   // rounded as every count is (EffectParams.Int): (int) cut 2.6 off to 2
                c.Life = p.Num("life", 4);
                c.Blinks = p.Num("blinks", 0.6);
                c.Size = p.Num("size", 1.0);
                c.Look = p.Bool("look", true);
                c.Aspect = EffectSupport.AspectX(ctx.Zone);
                int ledCount = ctx.Leds.Length;
                // in cells: a matrix's grid, not its size (EffectSupport.CellsAcross)
                if (ctx.Zone.Is2D) { c.Radius = 0.55 / EffectSupport.CellsDown(ctx.Zone) * c.Size; c.Spacing = 2.2 / EffectSupport.CellsAcross(ctx.Zone); }
                else if (ledCount > 1) { c.Radius = 1.1 / (ledCount - 1) * c.Size; c.Spacing = 3.0 / (ledCount - 1); }
                else { c.Radius = 1; c.Spacing = 0; }
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            EffectState st = ctx.State;
            LedPoint[] leds = SceneKit.SceneLeds(ctx);   // a strip's eyes lie side by side along it: on an upright one the second eye was off the strip
            byte[] rgb = ctx.Rgb;
            int n = leds.Length;
            if (st.A == null || st.A.Length != c.Count * Slot) { st.A = new double[c.Count * Slot]; st.B = new double[1]; st.B[0] = 0.3; }
            double dt = ctx.Dt;
            Random rnd = st.Rnd;
            double[] a = st.A;
            // ---- spawn ----
            // the spawn and the blink timers count on from when they ran out, not from the
            // frame that found them out (B[0] and a[s + 5] are how late this frame is): every wait grew by up to a frame,
            // fewer eyes opened and blinked the fewer frames there were
            st.B[0] -= dt;
            if (st.B[0] <= 0)
            {
                st.B[0] = Math.Max(st.B[0], -1) + 0.5 + rnd.NextDouble() * 1.8;
                for (int e = 0; e < c.Count; e++)
                {
                    int s = e * Slot;
                    if (a[s] > 0) continue;
                    LedPoint pick = leds[rnd.Next(n)];
                    double x = pick.X, y = pick.Y;
                    if (x + c.Spacing > 1.0) x = Math.Max(0, 1.0 - c.Spacing);
                    bool clash = false;
                    for (int o = 0; o < c.Count && !clash; o++)
                    {
                        int so = o * Slot;
                        if (o == e || a[so] <= 0) continue;
                        double dx = (a[so + 1] - x) * c.Aspect, dy = a[so + 2] - y;
                        if (Math.Sqrt(dx * dx + dy * dy) < c.Spacing * 2.5 * c.Aspect) clash = true;
                    }
                    if (clash) break;
                    a[s] = 1; a[s + 1] = x; a[s + 2] = y; a[s + 3] = rnd.Next(c.Colors.Count);
                    a[s + 4] = c.Life * (0.6 + rnd.NextDouble() * 0.8);
                    a[s + 5] = 0.6 + rnd.NextDouble() / c.Blinks; a[s + 6] = 0; a[s + 7] = 0; a[s + 8] = a[s + 4];
                    break;   // one pair per spawn tick
                }
            }
            // ---- eyes ----
            // The eyes' light and how much of each LED they cover, summed, are laid over the
            // background at the end (ColorMath.Light: the background gives way where an eye is, as the device's program
            // steps from the background to the eye's color). Each channel took the higher of the background and
            // the eye (Math.Max): on a light background the eyes were gone (not one of 117600 LED-frames on white
            // showed an eye, where the program played them), and an eye took the background's lighter channels.
            if (c.Glow == null || c.Glow.Length != n * 4) c.Glow = new double[n * 4];
            double[] glow = c.Glow;
            Array.Clear(glow, 0, glow.Length);
            double invR = 1.0 / c.Radius;
            for (int e = 0; e < c.Count; e++)
            {
                int s = e * Slot;
                if (a[s] <= 0) continue;
                a[s + 4] -= dt;
                if (a[s + 4] <= 0) { a[s] = 0; continue; }
                double total = a[s + 8], left = a[s + 4];
                double env = Math.Min(1.0, Math.Min((total - left) / 0.5, left / 0.5));   // fade in, fade out
                // blink: the timer counts down to the next blink; a blink closes both eyes for 0.12 s (sometimes twice)
                a[s + 5] -= dt;
                if (a[s + 5] <= 0)
                {
                    a[s + 6] = rnd.NextDouble() < 0.25 ? 0.36 : 0.12;
                    a[s + 5] = Math.Max(a[s + 5], -1) + (0.4 + rnd.NextDouble() * 1.2) / c.Blinks;
                }
                // a blink lasts 0.12 s; a double blink (0.36 s) is closed, open for 0.12 s, closed again
                bool closed = false;
                if (a[s + 6] > 0)
                {
                    a[s + 6] -= dt;
                    double bt = a[s + 6];
                    closed = bt > 0 && (bt > 0.24 || bt <= 0.12);
                }
                if (closed || env <= 0) continue;
                // glance: now and then the pair shifts a little to one side, or back to the middle
                if (c.Look && rnd.NextDouble() < dt * 0.4)
                    a[s + 7] = rnd.NextDouble() < 0.4 ? 0 : (rnd.NextDouble() < 0.5 ? -1 : 1) * c.Spacing * 0.3;
                double look = c.Look ? a[s + 7] : 0;
                int[] col = c.Colors[Math.Max(0, Math.Min(c.Colors.Count - 1, (int)a[s + 3]))];
                double x1 = a[s + 1] + look, y1 = a[s + 2], x2 = x1 + c.Spacing;
                for (int i = 0; i < n; i++)
                {
                    double dy = (leds[i].Y - y1);
                    double dxa = (leds[i].X - x1) * c.Aspect, dxb = (leds[i].X - x2) * c.Aspect;
                    double d = Math.Min(Math.Sqrt(dxa * dxa + dy * dy), Math.Sqrt(dxb * dxb + dy * dy)) * invR;
                    if (d >= 1) continue;
                    double k = (1.0 - d) * env;
                    int g4 = i * 4;
                    glow[g4] += col[0] * k; glow[g4 + 1] += col[1] * k; glow[g4 + 2] += col[2] * k; glow[g4 + 3] += k;
                }
            }
            for (int i = 0; i < n; i++)
            {
                int g4 = i * 4;
                ColorMath.Light(rgb, i * 3, c.Bg, glow[g4], glow[g4 + 1], glow[g4 + 2], glow[g4 + 3]);
            }
        }
    }
}
