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
    /// TV glow: the light a television throws into a dark room — mostly cool bluish whites, a warm scene now and
    /// then, sudden cuts between brightnesses and the odd flicker burst. Distinct from Candle (a warm flame) and
    /// from the color cycle (smooth, regular): the changes are irregular and mostly abrupt.
    /// State: A = [current r g b, target r g b, seconds left in this scene, fade rate, burst count, blob x, blob speed,
    /// layer time of the blob's next turn].
    /// The same picture at every frame rate: the shimmer changes NoiseRate times a second
    /// (it was drawn anew every frame - 60 changes a second at 60 frames a second, 20 at 20), a scene is timed from when the
    /// one before was due to end (each one lasted up to a frame longer, the longer the fewer frames there were), a fade
    /// runs by its rate whatever the frames (it stepped a share of dt × rate a frame: slower at 20 frames a second), and the
    /// blob turns at planned moments (a chance each frame drew from the random numbers a different number of times, so
    /// every scene after it differed between two frame rates).
    /// </summary>
    public class TvGlowEffect : EffectBase, IHardwareApproximation
    {
        /// <summary>
        /// How many times a second the shimmer changes, and its salt: half of 20 frames a second, the slowest rate the
        /// self-tests hold the effects to (FrameRateTests) - every level shows on two frames there.
        /// It took 20 frames a second for the slowest there is: the settings go down to AppSettings.FpsMin, 10 frames a
        /// second, where a level lasts one frame, and a frame that comes a little late can pass one by.
        /// </summary>
        const double NoiseRate = 10; const int NoiseSalt = 101;

        static readonly ParamSpec[] _params =
        {
            ParamSpec.Number("brightness", "Brightness", 0.85, 0.2, 1, 0.01, "", "Brightest the glow gets.").InGroup("Colors"),
            ParamSpec.Number("pace", "Pace", 1.2, 0.3, 4, 0.1, "×", "How often the picture cuts (1 = about every second).").InGroup("Motion"),
            ParamSpec.Number("saturation", "Colorfulness", 0.55, 0, 1, 0.01, "", "0 = only shades of white, 1 = vivid colors.").InGroup("Colors"),
            ParamSpec.Bool("spread", "Uneven glow", true, "The glow is a little brighter on one side and drifts, like light from a screen.").InGroup("Shape")
        };

        class Cfg : EffectConfig { public double Level, Pace, Sat; public bool Spread; public readonly byte[] Tmp = new byte[3]; }

        public override string Id { get { return "tvGlow"; } }
        public override string Name { get { return "TV glow"; } }
        public override string Description { get { return "The flickering light of a television in a dark room."; } }
        public override ParamSpec[] Params { get { return _params; } }

        /// <summary>
        /// A few seconds of television as steps: cool whites, a dark scene, a warm one, a flash - cut at the layer's pace
        /// and as colorful as its Colorfulness. The scenes' times are those of the default pace (a cut about every
        /// second) and are divided by the pace over it; their colors are the default's (0.55) and move away from their grey
        /// or toward it in proportion (0 = only shades of white). Both sliders did nothing in the
        /// device: the same 8.6 s at every pace and colorfulness.
        /// </summary>
        public DeviceProgram Approximate(EffectParams p, LedPoint[] leds, ZoneInfo zone, ProgramLimits limits)
        {
            double level = p.Num("brightness", 0.85);
            double pace = p.Num("pace", 1.2), colorful = EffectSupport.Clamp(p.Num("saturation", 0.55), 0, 1) / 0.55;
            int[][] scenes = { new[] { 96, 112, 160 }, new[] { 192, 200, 255 }, new[] { 32, 48, 96 }, new[] { 255, 176, 96 }, new[] { 128, 144, 192 }, new[] { 48, 56, 96 }, new[] { 224, 232, 255 }, new[] { 64, 80, 128 } };
            double[] secs = { 1.6, 0.3, 2.2, 0.8, 0.2, 1.4, 0.16, 1.9 };
            var prog = new DeviceProgram();
            for (int i = 0; i < scenes.Length; i++)
            {
                int[] c = scenes[i];
                double grey = (c[0] + c[1] + c[2]) / 3.0;
                int[] s = EffectSupport.Scaled(new[] { (int)Math.Round(grey + (c[0] - grey) * colorful), (int)Math.Round(grey + (c[1] - grey) * colorful), (int)Math.Round(grey + (c[2] - grey) * colorful) }, level);
                prog.Steps.Add(new ProgramStep(s[0], s[1], s[2], EffectSupport.Units(secs[i] * 1.2 / pace)));
            }
            EffectSupport.StartFromLastStep(prog);
            prog.Wave.Enabled = false;
            EffectSupport.FitProgram(prog);
            return prog;
        }

        static void Pick(Cfg c, Random rnd, double[] a)
        {
            // the palette of a screen: bluish whites most of the time, warm scenes sometimes, any hue now and then
            double roll = rnd.NextDouble();
            double h = roll < 0.55 ? 200 + rnd.NextDouble() * 35 : roll < 0.8 ? 15 + rnd.NextDouble() * 35 : rnd.NextDouble() * 360;
            double s = c.Sat * (0.15 + rnd.NextDouble() * 0.85);
            double v = c.Level * (0.25 + rnd.NextDouble() * 0.75);
            ColorMath.HsvToRgb(h, s, v, c.Tmp, 0);   // into the cache's scratch: a new array at every cut before
            a[3] = c.Tmp[0]; a[4] = c.Tmp[1]; a[5] = c.Tmp[2];
        }

        /// <summary>The shown color (a[0..2]) over some seconds of the scene: at once to the scene's color (a[3..5]) at a hard cut, else a fade at the scene's rate (a[7], per second).</summary>
        static void Toward(double[] a, double seconds)
        {
            if (a[7] <= 0) { a[0] = a[3]; a[1] = a[4]; a[2] = a[5]; return; }
            double k = 1.0 - Math.Exp(-seconds * a[7]);
            a[0] += (a[3] - a[0]) * k; a[1] += (a[4] - a[1]) * k; a[2] += (a[5] - a[2]) * k;
        }

        /// <summary>Seconds until the blob turns again: ten on average, as the chance of 0.1 a second each frame gave (an exponential wait).</summary>
        static double NextTurn(Random rnd) { return -10.0 * Math.Log(1.0 - rnd.NextDouble()); }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg();
                EffectParams p = ctx.Params;
                c.Level = p.Num("brightness", 0.85);
                c.Pace = p.Num("pace", 1.2);
                c.Sat = EffectSupport.Clamp(p.Num("saturation", 0.55), 0, 1);
                c.Spread = p.Bool("spread", true);
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            EffectState st = ctx.State;
            Random rnd = st.Rnd;
            if (st.A == null || st.A.Length != 12)
            {
                st.A = new double[12];
                Pick(c, rnd, st.A);
                st.A[0] = st.A[3]; st.A[1] = st.A[4]; st.A[2] = st.A[5];
                st.A[6] = 0.5; st.A[7] = 0; st.A[8] = 0; st.A[9] = 0.5; st.A[10] = 0.05; st.A[11] = ctx.T + NextTurn(rnd);
            }
            double[] a = st.A;
            double dt = ctx.Dt;
            a[6] -= dt;
            if (a[6] <= 0)
            {
                // the next scene from when this one was due to end: a[6] is how late this frame is (at most a second); the
                // old scene fades until then, the new one from then
                double late = Math.Min(dt, Math.Min(1, -a[6]));
                Toward(a, dt - late);
                Pick(c, rnd, a);
                if (a[8] > 0) { a[8]--; a[6] = 0.05 + rnd.NextDouble() * 0.15; a[7] = 0; }   // inside a flicker burst: short hard cuts
                else if (rnd.NextDouble() < 0.18) { a[8] = 2 + rnd.Next(4); a[6] = 0.06; a[7] = 0; }
                else
                {
                    a[6] = (0.3 + rnd.NextDouble() * 2.2) / c.Pace;
                    a[7] = rnd.NextDouble() < 0.3 ? 2.5 + rnd.NextDouble() * 5 : 0;   // 0 = a hard cut, else a fade rate per second
                }
                a[6] -= late;   // a scene shorter than the lateness ends on the next frame: every scene shows on one at least
                Toward(a, late);
            }
            else Toward(a, dt);
            // the blob of brighter light drifts slowly across the zone, turning now and then (about every ten seconds)
            a[9] += a[10] * dt;
            if (a[9] < 0.15) { a[9] = 0.15; a[10] = Math.Abs(a[10]); }
            if (a[9] > 0.85) { a[9] = 0.85; a[10] = -Math.Abs(a[10]); }
            if (a[11] > ctx.T + 300) a[11] = ctx.T + NextTurn(rnd);   // the layer clock restarted
            if (ctx.T >= a[11]) { a[10] = (rnd.NextDouble() - 0.5) * 0.12; a[11] = Math.Max(a[11], ctx.T - 1) + NextTurn(rnd); }
            double noise = 1.0 + (SceneKit.Hash(NoiseSalt, (int)Math.Floor(ctx.T * NoiseRate)) - 0.5) * 0.06;
            LedPoint[] leds = SceneKit.SceneLeds(ctx);   // a strip's LEDs by their place along it, as the scene effects read them: an upright strip showed one color, a ring two mirrored halves
            byte[] rgb = ctx.Rgb;
            for (int i = 0; i < leds.Length; i++)
            {
                double k = noise;
                if (c.Spread) k *= 0.72 + 0.28 * Math.Max(0, 1.0 - Math.Abs(leds[i].X - a[9]) / 0.55);
                int o = i * 3;
                rgb[o] = (byte)Math.Min(255, a[0] * k); rgb[o + 1] = (byte)Math.Min(255, a[1] * k); rgb[o + 2] = (byte)Math.Min(255, a[2] * k);
            }
        }
    }
}
