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
    /// A dark storm sky torn by sudden lightning: most of the time the zone rests near the background color,
    /// then a bolt flashes a whole band of columns bright white-blue for a fraction of a second and fades; a single
    /// light is the whole sky, lit by every bolt. Stateful.
    /// State: A[0] = flash end time, A[1] = flash centre x, A[2] = flash half-width, LastT = next strike time.
    /// Approximated in-device as an occasional bright pulse.
    /// </summary>
    public class LightningEffect : EffectBase, IHardwareApproximation
    {
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Color("bolt", "Bolt color", "#dfefff", "Color of the lightning flash.").InGroup("Colors"),
            EffectSupport.Background("#05060f", "Color of the resting sky."),
            ParamSpec.Number("rate", "Strikes / second", 1.4, 0.2, 8, 0.1, "/s", "How often lightning strikes on average.").InGroup("Motion"),
            // a bolt strikes at its full brightness and fades from that frame on, (age / flash)²
            // (Render), as the device's program steps from the bolt's color to the sky over the flash time: nothing holds it
            // first - the help said a bolt "stays before it fades out"
            ParamSpec.Number("flash", "Flash time", 0.16, 0.04, 0.6, 0.01, "s", "How long a bolt takes to fade out.").InGroup("Shape"),
            // a bolt's band is 1 to 2.4 times the setting wide, falling off to its edges, around a centre
            // anywhere along the zone (Render): at 1 a bolt near an end leaves the far one unlit - its help said that 1 lit all of it
            ParamSpec.Number("width", "Bolt width", 0.28, 0.05, 1, 0.01, "", "How wide a band each bolt lights.").InGroup("Shape").OnRow(),
            // the flicker lives on the bolt's fade (Render: After × its envelope) and lights the whole
            // sky, not the bolt's band alone; it ends with the bolt - the help said it was left in the sky after one
            ParamSpec.Number("afterglow", "Afterglow", 0.18, 0, 1, 0.01, "", "Dim flicker over the whole sky while a bolt fades.").InGroup("Fine tuning")
        };

        class Cfg : EffectConfig { public int[] Bolt, Bg, Delta; public double Rate, Flash, Width, After; }

        /// <summary>
        /// How many times a second the afterglow flickers: a quarter of 20 frames a second - four frames a flicker at the
        /// slowest rate the self-tests hold the effects to (FrameRateTests). Not of the slowest rate
        /// the settings allow, as it said: that is AppSettings.FpsMin, 10 frames a second, where it is half the frame rate -
        /// two frames a flicker, and the afterglow steps between two levels from frame to frame, as far apart as where the
        /// frames fall on its wave.
        /// </summary>
        const double AfterglowRate = 5;

        public override string Id { get { return "lightning"; } }
        public override string Name { get { return "Lightning"; } }
        public override string Description { get { return "A dark sky torn by sudden bright lightning flashes."; } }
        public override ParamSpec[] Params { get { return _params; } }

        /// <summary>
        /// A strike, its fade and the calm sky, one loop per strike. The loop is the stream's mean
        /// time between strikes, 1 / rate (EffectSupport.FitLoop: the strike flashes as fast as the device reaches the
        /// bolt's color, the fade takes its flash time, the calm sky the rest): the calm sky lasted a whole 1 / rate after
        /// the strike and its fade, so the device struck at about two thirds of the rate (at the default 1.4 a
        /// second, every 1.12 s). Only where the strike and its fade need more than 1 / rate is the loop longer - the
        /// device's floor.
        /// </summary>
        public DeviceProgram Approximate(EffectParams p, LedPoint[] leds, ZoneInfo zone, ProgramLimits limits)
        {
            int[] bolt = p.Color("bolt", "#dfefff"), bg = p.Color("bg", "#05060f");
            double rate = Math.Max(0.2, p.Num("rate", 1.4));
            var prog = new DeviceProgram();
            var colors = new List<int[]> { bolt, bg, bg };
            int[] units = EffectSupport.FitLoop(1.0 / rate, colors, new double[] { DeviceProgram.TickSeconds, p.Num("flash", 0.16), 0 });
            for (int i = 0; i < colors.Count; i++) prog.Steps.Add(new ProgramStep(colors[i][0], colors[i][1], colors[i][2], units[i]));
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
                c.Bolt = p.Color("bolt", "#dfefff");
                c.Bg = p.Color("bg", "#05060f");
                c.Rate = Math.Max(0.2, p.Num("rate", 1.4));
                c.Flash = Math.Max(0.04, p.Num("flash", 0.16));
                c.Width = p.Num("width", 0.28);
                c.After = EffectSupport.Clamp(p.Num("afterglow", 0.18), 0, 1);
                c.Delta = new int[] { c.Bolt[0] - c.Bg[0], c.Bolt[1] - c.Bg[1], c.Bolt[2] - c.Bg[2] };
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            EffectState st = ctx.State;
            if (st.A == null || st.A.Length < 3) { st.A = new double[3]; st.A[0] = -1; st.LastT = ctx.T + NextGap(st, c); }
            double t = ctx.T;
            if (st.LastT > t + 20) st.LastT = t + NextGap(st, c);   // the layer clock restarted: re-arm the next strike
            if (t >= st.LastT)
            {
                // The bolt flashes from the frame that sees it, at its full brightness - a flash shorter than a frame is
                // still seen at a low frame rate. The next strike is planned from the moment this
                // one was due, not from that frame: every gap grew by a frame's lateness (up to 50 ms at 20 frames a
                // second), and the storm struck less often the fewer frames there were.
                double due = Math.Max(st.LastT, t - 1);      // (a clock that jumped: from a moment ago)
                st.A[0] = t + c.Flash;                       // this bolt ends here
                st.A[1] = st.Rnd.NextDouble();               // centre
                st.A[2] = c.Width * (0.5 + 0.7 * st.Rnd.NextDouble());
                st.LastT = due + NextGap(st, c);
            }
            double age = st.A[0] - t;                         // >0 while the current bolt is alive
            double env = age > 0 ? age / c.Flash : 0;         // 1 at strike → 0 at end
            env = env * env;                                  // sharp decay
            LedPoint[] leds = SceneKit.SceneLeds(ctx);   // a strip's LEDs by their place along it, as the scene effects read them: an upright strip showed one color, a ring two mirrored halves
            byte[] rgb = ctx.Rgb;
            // the afterglow flickers five times a second: it was fourteen (Sin(t * 90)), more
            // than half of 20 frames a second can show - at 20 it fell into a slower false rhythm of its own
            double flicker = c.After * Math.Max(0, env) * (0.6 + 0.4 * Math.Sin(t * AfterglowRate * 2 * Math.PI));
            // A single light is the whole sky: every bolt lights it, as the device's
            // program flashes at every strike. It saw only the bolts that fell near its place, about half of them and at
            // about half their brightness - bright (above 100) for about 3 % of the time where the program is for over 10 %
            // (measured over 27 seeds of 40 s).
            bool single = leds.Length == 1;
            for (int i = 0; i < leds.Length; i++)
            {
                double d = Math.Abs(leds[i].X - st.A[1]);
                double band = single ? 1 : Math.Max(0, 1.0 - d / Math.Max(0.001, st.A[2]));
                double k = env * band + flicker * 0.5;
                ColorMath.Blend(rgb, i * 3, c.Bg, c.Delta, EffectSupport.Clamp(k, 0, 1));
            }
        }

        static double NextGap(EffectState st, Cfg c)
        {
            // exponential-ish spacing around 1/rate so strikes feel random, never negative
            double mean = 1.0 / c.Rate;
            return mean * (0.35 + 1.3 * st.Rnd.NextDouble());
        }
    }
}
