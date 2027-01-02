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
    /// A clean adjustable strobe: the whole zone flashes one color for a short moment at a fixed rate. Unlike
    /// Police there are no halves and no side swaps — this is a single, precise flash with an adjustable on-time,
    /// and optionally a soft ramp instead of a hard edge.
    /// </summary>
    public class StrobeEffect : EffectBase, IHardwareApproximation, IUpgradesParams
    {
        static readonly ParamSpec[] _params =
        {
            EffectSupport.OneColorOrMore("Colors", "#ffffff", "Colors of the flashes, in turn."),
            EffectSupport.Background("#000000", "Color between the flashes."),
            // the limit of the frames (Render, SceneKit.FrameFlash)
            ParamSpec.Number("rate", "Rate", 4, 0.2, 20, 0.1, "Hz", "Flashes per second.").InGroup("Motion"),
            ParamSpec.Number("onTime", "On time", 0.2, 0.02, 0.9, 0.01, "", "Share of each cycle the flash is on.").InGroup("Shape"),
            ParamSpec.Number("softness", "Softness", 0, 0, 1, 0.01, "", "0 = hard on/off, 1 = a smooth pulse.").InGroup("Shape"),
            ParamSpec.Number("burst", "Flashes per burst", 1, 1, 8, 1, "", "Flashes fired back to back, then a longer rest.").InGroup("Motion")
        };

        class Cfg : EffectConfig { public List<int[]> Colors; public int[] Bg; public double Rate, On, Soft; public int Burst; }

        public override string Id { get { return "strobe"; } }
        public override string Name { get { return "Strobe"; } }
        public override string Description { get { return "A precise flash at an adjustable rate, on its own or in bursts."; } }
        public override ParamSpec[] Params { get { return _params; } }
        public void Upgrade(Dictionary<string, object> p) { EffectSupport.ColorToColors(p); }

        public DeviceProgram Approximate(EffectParams p, LedPoint[] leds, ZoneInfo zone, ProgramLimits limits)
        {
            int[] bg = p.Color("bg", "#000000");
            List<int[]> colors = EffectSupport.Take(p.Colors("colors", new[] { "#ffffff" }), DeviceProgram.MaxSteps / 2);
            double rate = EffectSupport.Clamp(p.Num("rate", 4), 0.2, 20);
            double on = EffectSupport.Clamp(p.Num("onTime", 0.2), 0.02, 0.9);
            int burst = (int)EffectSupport.Clamp(p.Int("burst", 1), 1, 8);
            double cycle = 1.0 / rate;
            var prog = new DeviceProgram();
            // the controller steps every 160 ms, so a very fast strobe becomes the slowest it can do - and
            // a flash takes the ticks it needs to reach its color and to go dark again (DeviceProgram.ReachTicks: two
            // for a full swing, which Compile gives it): a white flash on black is at least 0.64 s a flash on the device,
            // where one tick each way flashed a grey #7f7f7f
            // single flashes: one of each color; a burst: its own flashes in the colors it begins with
            for (int i = 0; i < (burst > 1 ? burst : colors.Count) && prog.Steps.Count + 2 <= DeviceProgram.MaxSteps; i++)
            {
                int[] col = EffectSupport.InTurn(colors, i);
                prog.Steps.Add(new ProgramStep(col[0], col[1], col[2], EffectSupport.Units(cycle * on)));
                prog.Steps.Add(new ProgramStep(bg[0], bg[1], bg[2], EffectSupport.Units(cycle * (1 - on))));
            }
            if (burst > 1)
            {
                // the rest after a burst (two cycles, as in Render and CycleSeconds). Eight flashes fill all
                // 16 steps and the rest was dropped: the device strobed on without a pause. Then the last gap takes the
                // rest too - its fade out of the last flash is slower, but the burst keeps its rhythm and its length.
                int rest = EffectSupport.Units(cycle * 2);
                if (prog.Steps.Count < DeviceProgram.MaxSteps) prog.Steps.Add(new ProgramStep(bg[0], bg[1], bg[2], rest));
                else prog.Steps[prog.Steps.Count - 1].Duration += rest;
            }
            EffectSupport.StartFromLastStep(prog);
            prog.Wave.Enabled = false;
            EffectSupport.FitProgram(prog);
            return prog;
        }

        /// <summary>One flash (or one burst with its rest) - as many of them as it takes the colors to come round.</summary>
        public override double CycleSeconds(EffectParams p, ZoneInfo zone)
        {
            double cycle = 1.0 / EffectSupport.Clamp(p.Num("rate", 4), 0.2, 20);
            int burst = (int)EffectSupport.Clamp(p.Int("burst", 1), 1, 8);
            int n = EffectSupport.Take(p.Colors("colors", new[] { "#ffffff" }), ParamSpec.MaxColors).Count;
            return cycle * (burst + (burst > 1 ? 2 : 0)) * EffectSupport.StepsOfColors(n, burst);
        }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg();
                EffectParams p = ctx.Params;
                c.Colors = EffectSupport.Take(p.Colors("colors", new[] { "#ffffff" }), ParamSpec.MaxColors);
                c.Bg = p.Color("bg", "#000000");
                c.Rate = EffectSupport.Clamp(p.Num("rate", 4), 0.2, 20);
                c.On = EffectSupport.Clamp(p.Num("onTime", 0.2), 0.02, 0.9);
                c.Soft = EffectSupport.Clamp(p.Num("softness", 0), 0, 1);
                c.Burst = (int)EffectSupport.Clamp(p.Int("burst", 1), 1, 8);
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            // the flash cycle of this frame since the layer began, and where in it the frame lies; a burst is Burst cycles
            // with a flash, then two without (its rest)
            double pos = Math.Max(0, ctx.T) * c.Rate;
            long cycle = (long)Math.Floor(pos);
            double ph = pos - cycle;                           // 0..1 inside one flash cycle
            int round = c.Burst + (c.Burst > 1 ? 2 : 0);
            bool flashes = cycle % round < c.Burst;
            double k = 0;
            if (flashes && ph < c.On)
            {
                if (c.Soft <= 0.001) k = 1;
                else
                {
                    double f = ph / c.On;                      // 0..1 across the on-time
                    k = Math.Min(1.0, Math.Min(f, 1 - f) / (0.5 * c.Soft));
                }
            }
            // as the frames show it (SceneKit.FrameFlash): a flash that falls between two
            // frames shows on the next one, a dark gap too, and a rate above half the frame rate flashes at half the frame
            // rate. Measured before, at 20 frames a second: 7 Hz showed 4 flashes a second, 15 Hz 3, 4 Hz on for 90 % never
            // went dark - and 20 Hz showed about 3 at 20 and at 60 frames a second alike (the frames fell on the edges of its
            // 10 ms flashes, by the rounding of their seconds). State: A[0] = the cycle whose flash showed last, A[1] = 1
            // while the frame before was lit.
            EffectState st = ctx.State;
            if (st.A == null || st.A.Length < 2) { st.A = new double[2]; st.A[0] = -1; }
            k = SceneKit.FrameFlash(st.A, 0, cycle, flashes, ph >= c.On, k, 1);
            byte[] rgb = ctx.Rgb;
            int n = ctx.Leds.Length;
            int[] col = EffectSupport.InTurn(c.Colors, cycle / round * c.Burst + Math.Min(cycle % round, c.Burst - 1));   // the flashes so far
            for (int i = 0; i < n; i++) ColorMath.Mix(rgb, i * 3, c.Bg, col, k);
        }
    }
}
