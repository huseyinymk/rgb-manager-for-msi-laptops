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
    /// <summary>Random LEDs light up and fade out like twinkling stars. State: A = brightness per LED, B = color index per LED.</summary>
    public class StarlightEffect : EffectBase, IHardwareApproximation
    {
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Colors("colors", "Star colors", new string[] { "#ffffff", "#78b4ff" }, "Each new star picks one of these colors.").InGroup("Colors"),
            EffectSupport.Background("#05050c", "Color of the sky behind the stars."),
            ParamSpec.Number("density", "Density", 0.15, 0.01, 1, 0.01, "", "How many stars appear per second (relative to the LED count).").InGroup("Motion"),
            EffectSupport.Speed(1.0, "Overall pace: scales both how fast stars appear and how fast they fade."),
            // Render takes fade × dt × (0.5 .. 1) from a star every frame, a new draw each frame: over a
            // second every star loses about three quarters of the rate (measured at 60 frames a second: 0.69 to 0.80, the mean
            // 0.750, 611 of 614 stars 0.70 to 0.80; at 20: 0.65 to 0.85, the mean 0.749) - it said the rate was the
            // brightness lost a second, and then (the item's first wording) that each star had a pace of its own between
            // half and all of it
            ParamSpec.Number("fade", "Fade rate", 0.8, 0.1, 5, 0.05, "/s", "How quickly a star fades out.").InGroup("Motion"),
            ParamSpec.Number("minLevel", "Min brightness", 0.7, 0, 1, 0.01, "", "The lowest brightness a new star starts at.").InGroup("Shape"),
            ParamSpec.Number("maxLevel", "Max brightness", 1.0, 0, 1, 0.01, "", "The highest brightness a new star starts at.").InGroup("Shape")
        };

        class Cfg : EffectConfig { public List<int[]> Colors; public int[] Bg; public double Density, Speed, Fade, Min, Max; }

        public override string Id { get { return "starlight"; } }
        public override string Name { get { return "Starlight"; } }
        // LEDs, not keys: the stars twinkle on every zone
        public override string Description { get { return "Random LEDs twinkle like stars and slowly fade away."; } }
        public override ParamSpec[] Params { get { return _params; } }

        /// <summary>
        /// Slow twinkle: each star color glows up and fades back into the sky (a gentle radial wave spreads the phases).
        /// A LED's twinkle as Render lights one: a star at the middle of the brightness range,
        /// fading out at Render's mean pace (three quarters of Fade rate × speed a second), then the sky for as long as a LED
        /// waits for its next star on average (Render's chance of 3 × Density × speed a second). The star peaked at 0.55 of
        /// that level - half as bright as the stream's -, faded in 1 / Fade rate s and came back after 0.6 of that whatever
        /// the density: the program's mean brightness was the stream's, its flashes half of them.
        /// </summary>
        public DeviceProgram Approximate(EffectParams p, LedPoint[] leds, ZoneInfo zone, ProgramLimits limits)
        {
            double speed = Math.Max(0.1, p.Num("speed", 1.0));
            double fade = Math.Max(0.1, p.Num("fade", 0.8)) * speed;
            // the brightness range as Render reads it: a maximum below the minimum is the minimum (every star
            // starts there). The raw average made min 0.9 / max 0.1 twinkle at 0.9 in the stream and 0.5 here.
            double minLevel = EffectSupport.Clamp(p.Num("minLevel", 0.7), 0, 1);
            double maxLevel = Math.Max(minLevel, EffectSupport.Clamp(p.Num("maxLevel", 1.0), 0, 1));
            // no floor of 0.05 any more: at 0 the stream shows no stars at all (a star is its color at its
            // level over the sky), and the program now holds the plain sky too instead of a faint blink at level 0.05 (the peak)
            double level = 0.5 * (minLevel + maxLevel);
            int[] bg = p.Color("bg", "#05050c");
            // 3 steps a color: the first five colors fit the program; the stream uses them all (the 16-step budget)
            List<int[]> colors = EffectSupport.Take(p.Colors("colors", new string[] { "#ffffff", "#78b4ff" }), DeviceProgram.MaxSteps / 3);
            // at least two ticks for the fade out: one would be a jump, not a fade (the 160 ms tick), so a star that fades out
            // quicker plays as the quickest fade the device can show
            double life = EffectSupport.Clamp(level / (0.75 * fade), 2 * DeviceProgram.TickSeconds, 10);
            double dark = 1.0 / (3.0 * p.Num("density", 0.15) * speed);   // Render: a chance of 3 × density × speed a second
            var prog = new DeviceProgram();
            foreach (int[] c in colors)
            {
                // the star's color at its level over the sky, as Render mixes it: Render added the star
                // to the sky and this took the brighter of the two per channel - scaled on its own a faint star came out
                // darker than the sky (a dark blink)
                int[] peak = EffectSupport.Toward(bg, c, level);
                prog.Steps.Add(new ProgramStep(peak[0], peak[1], peak[2], DeviceProgram.ReachTicks(bg, peak) * DeviceProgram.TickUnits));
                prog.Steps.Add(new ProgramStep(bg[0], bg[1], bg[2], EffectSupport.Units(life)));
                prog.Steps.Add(new ProgramStep(bg[0], bg[1], bg[2], EffectSupport.Units(dark)));
            }
            EffectSupport.StartFromLastStep(prog);
            EffectSupport.WaveToward(prog.Wave, 1, 1, 3.0);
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
                c.Colors = p.Colors("colors", new string[] { "#ffffff", "#78b4ff" });
                c.Bg = p.Color("bg", "#05050c");
                c.Density = p.Num("density", 0.15);
                c.Speed = p.Num("speed", 1.0);
                c.Fade = p.Num("fade", 0.8);
                c.Min = EffectSupport.Clamp(p.Num("minLevel", 0.7), 0, 1);
                c.Max = EffectSupport.Clamp(p.Num("maxLevel", 1.0), 0, 1);
                if (c.Max < c.Min) c.Max = c.Min;
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            EffectState st = ctx.State;
            LedPoint[] leds = ctx.Leds;
            byte[] rgb = ctx.Rgb;
            int n = leds.Length;
            if (st.A == null || st.A.Length != n)
            {
                st.A = new double[n];   // brightness
                st.B = new double[n];   // color index
            }
            double dt = ctx.Dt;
            double fade = c.Fade * c.Speed;
            double spawnChance = c.Density * c.Speed * dt * 3.0;
            Random rnd = st.Rnd;
            int colorCount = c.Colors.Count;
            for (int i = 0; i < n; i++)
            {
                st.A[i] -= fade * dt * (0.5 + rnd.NextDouble() * 0.5);
                if (st.A[i] < 0) st.A[i] = 0;
                if (st.A[i] <= 0 && rnd.NextDouble() < spawnChance)
                {
                    st.A[i] = c.Min + rnd.NextDouble() * (c.Max - c.Min);
                    st.B[i] = rnd.Next(colorCount);
                }
                int ci = (int)st.B[i]; if (ci < 0 || ci >= colorCount) ci = 0;
                ColorMath.Mix(rgb, i * 3, c.Bg, c.Colors[ci], st.A[i]);   // the star at its level over the sky, as the device's steps: it was added to the sky
            }
            // a star brightens over ~100 ms rather than appearing between two frames (the fade is slower and unaffected)
            EffectSupport.SlewLimit(ctx.State, rgb, n, dt, 0.1);
        }
    }
}
