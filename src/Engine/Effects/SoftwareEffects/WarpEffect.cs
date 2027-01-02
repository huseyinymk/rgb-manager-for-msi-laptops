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
    /// Hyperspace: stars stream out of one point (the middle by default: Center X / Center Y) and accelerate towards
    /// the edges, stretching into streaks as they go — the classic jump-to-lightspeed shot. Distinct from Starlight
    /// (fixed twinkles) and Meteor (parallel diagonal tracks): every streak points away from one centre and gets
    /// faster and brighter the further out it travels. State per star: A = angle, B = radius, C = speed factor.
    /// </summary>
    public class WarpEffect : EffectBase, IHardwareApproximation, IOverKeys
    {
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Color("color", "Star color", "#dce8ff", "Color of a streak.").InGroup("Colors"),
            EffectSupport.Background("#01010a", "Color of deep space."),
            EffectSupport.Speed(1.0, "How hard the ship is pushing."),
            ParamSpec.Number("stars", "Stars", 22, 2, 80, 1, "", "How many streaks are in flight.").InGroup("Shape"),
            ParamSpec.Number("length", "Streak length", 0.22, 0.02, 0.8, 0.01, "", "How far a star smears behind itself.").InGroup("Shape"),
            ParamSpec.Bool("reverse", "Reverse", false, "Fly backward: the stars draw together into the center.").InGroup("Motion"),
            ParamSpec.Number("centerX", "Center X", 0.5, 0, 1, 0.01, "", "Where the stars come from.").InGroup("Shape"),
            ParamSpec.Number("centerY", "Center Y", 0.5, 0, 1, 0.01, "", "Where the stars come from.").InGroup("Shape")
        };

        /// <summary>The least time a star's fade out before its replacement takes (Fly) - up to the speeds where that takes half the radius (Speed times the star's own factor about 2.8); a faster star fades in a few frames.</summary>
        const double FadeOutSeconds = 0.12;

        class Cfg : EffectConfig
        {
            public int[] Color, Bg; public double Speed, Length, Cx, Cy, Aspect, Width; public int Stars; public bool Reverse;
            public double[] Hx, Hy, Tx, Ty, Lvl;      // head, tail and brightness of every star this frame
        }

        public override string Id { get { return "warp"; } }
        public override string Name { get { return "Hyperspace"; } }
        public override string Description { get { return "Stars stream out of the center and stretch into streaks."; } }
        public override ParamSpec[] Params { get { return _params; } }

        /// <summary>
        /// In-device version: a rapid pulse train radiating outward from the stars' centre (Center X / Center Y).
        /// The pulse goes as high and as low as the streaks do in the stream at a typical LED of the zone
        /// (EffectSupport.TypicalRange: Render's own stars from a fixed seed, 40 s of their flight): a single light at the
        /// centre the stars come out of glows under their heads and never goes dark, and the program flashed there from deep
        /// space to the full color (14..250 against 59..152). On the reference keyboard, where a key sees a streak come and
        /// go, the pulse's top and bottom are the color and deep space as they were; on the reference bar its bottom was a
        /// faint glow (measured) while a strip's aspect was 1 and a streak lit 0.26 of the bar's length either
        /// side of it. Now the bar is drawn as a row of the
        /// reference keyboard (SceneKit.AspectOf, KeyHeight): its LEDs see the streaks as points of that keyboard at the
        /// same places do.
        /// </summary>
        public DeviceProgram Approximate(EffectParams p, LedPoint[] leds, ZoneInfo zone, ProgramLimits limits)
        {
            Cfg c = Settings(p, zone);
            double low = 0, high = 1;
            int[] picks = EffectSupport.SpreadLeds(leds, 12);
            if (picks.Length > 0)
            {
                var st = new EffectState(); st.Rnd = new Random(1);
                Seed(st, c.Stars);
                var samples = new double[picks.Length][];
                for (int k = 0; k < picks.Length; k++) samples[k] = new double[400];
                for (int f = 0; f < 400; f++)
                {
                    Fly(c, st, 0.1 / c.Speed);   // 40 s of the flight at speed 1, whatever the speed
                    for (int k = 0; k < picks.Length; k++) samples[k][f] = Cover(c, leds[picks[k]].X, leds[picks[k]].Y);
                }
                EffectSupport.TypicalRange(samples, out low, out high);
            }
            double gap = 0.5 / c.Speed;
            var prog = new DeviceProgram();
            int[] top = EffectSupport.Toward(c.Bg, c.Color, high), bottom = EffectSupport.Toward(c.Bg, c.Color, low);
            // the tail at 0.3 of the way from the pulse's bottom, as Render mixes a streak: the color scaled
            // on its own dipped below a bright background
            int[] dim = EffectSupport.Toward(bottom, top, 0.3);
            prog.Steps.Add(new ProgramStep(top[0], top[1], top[2], EffectSupport.Units(gap * 0.18)));
            prog.Steps.Add(new ProgramStep(dim[0], dim[1], dim[2], EffectSupport.Units(gap * 0.22)));
            prog.Steps.Add(new ProgramStep(bottom[0], bottom[1], bottom[2], EffectSupport.Units(gap * 0.6)));
            EffectSupport.StartFromLastStep(prog);
            // origin at the centre the stars come from, radiating on both axes: the device's own approximation of "out
            // of the centre". The centre is Center X / Center Y as in Render, and the pulses leave it as its stars do.
            prog.Wave.Enabled = true;
            prog.Wave.Outward = !c.Reverse;
            prog.Wave.AxisX = true; prog.Wave.AxisY = true;
            prog.Wave.OriginX = c.Cx;
            prog.Wave.OriginY = c.Cy;
            prog.Wave.Repeats = 3.0;
            EffectSupport.FitProgram(prog);
            return prog;
        }

        /// <summary>The settings as Render reads them, and the room for the streaks of a frame.</summary>
        static Cfg Settings(EffectParams p, ZoneInfo zone)
        {
            var c = new Cfg();
            c.Color = p.Color("color", "#dce8ff");
            c.Bg = p.Color("bg", "#01010a");
            c.Speed = p.Num("speed", 1.0);
            c.Length = Math.Max(0.02, p.Num("length", 0.22));
            c.Cx = EffectSupport.Clamp(p.Num("centerX", 0.5), 0, 1);
            c.Cy = EffectSupport.Clamp(p.Num("centerY", 0.5), 0, 1);
            c.Stars = p.Int("stars", 22);
            c.Reverse = p.Bool("reverse", false);
            // along a strip the reference keyboard's aspect and key (SceneKit.AspectOf, KeyHeight):
            // the strip a row of that keyboard - with its aspect of 1 and its key of a quarter of its height a streak was 0.26
            // of the strip's LENGTH wide, and the reference bar's LEDs were lit 30.7 % of the time against the keyboard's 4.8 %
            c.Aspect = SceneKit.AspectOf(zone);
            c.Width = SceneKit.KeyHeight(zone) * 1.05;     // a streak at least one key wide
            c.Hx = new double[c.Stars]; c.Hy = new double[c.Stars];
            c.Tx = new double[c.Stars]; c.Ty = new double[c.Stars];
            c.Lvl = new double[c.Stars];
            return c;
        }

        /// <summary>A new flight's stars, spread out from the centre.</summary>
        static void Seed(EffectState st, int n)
        {
            st.A = new double[n]; st.B = new double[n]; st.C = new double[n];
            for (int i = 0; i < n; i++) Spawn(st, i, true);
        }

        static void Spawn(EffectState st, int i, bool initial)
        {
            st.A[i] = st.Rnd.NextDouble() * 6.2832;                    // angle
            st.B[i] = initial ? st.Rnd.NextDouble() * 0.7 : 0.02;      // radius (spread out on the first frame)
            st.C[i] = 0.6 + st.Rnd.NextDouble() * 0.9;                 // per-star speed
        }

        /// <summary>
        /// The stars' flight over dt seconds, and their streaks for the frame. Per star, not per LED: radius, endpoints and
        /// brightness are the star's.
        /// </summary>
        static void Fly(Cfg c, EffectState st, double dt)
        {
            for (int i = 0; i < c.Stars; i++)
            {
                // acceleration: the further out, the faster — that is what makes the streaks fan out
                double step = dt * c.Speed * st.C[i] * (0.16 + st.B[i] * 1.5);
                st.B[i] += c.Reverse ? -step : step;
                if (c.Reverse ? st.B[i] < 0.02 : st.B[i] > 1.15)
                {
                    Spawn(st, i, false);
                    if (c.Reverse) st.B[i] = 1.15;   // backward: from out there to the centre, the same way
                }
                double r = st.B[i];
                double ca = Math.Cos(st.A[i]), sa = Math.Sin(st.A[i]);
                double tail = Math.Max(0.01, Math.Min(r, c.Length * r));      // short near the centre, long far out
                double head = c.Reverse ? r - tail : r, end = c.Reverse ? r : r - tail;   // the streak's bright end goes first
                c.Hx[i] = c.Cx + ca * head; c.Hy[i] = c.Cy + sa * head;
                c.Tx[i] = c.Cx + ca * end; c.Ty[i] = c.Cy + sa * end;
                // fade in as it leaves the centre - and out over the last stretch before it is replaced at 1.15: a long
                // streak (Length up, or the centre near an edge) was still across the zone then and vanished at once.
                // The stretch is what the star flies in FadeOutSeconds there, 0.15 of the radius at
                // the least (half of it at the most: a star of the top speeds is gone in a few frames whatever it does): a fast
                // star crossed 0.15 in three or four frames, and a long streak across the end of a strip lost a quarter of its
                // light at each - with the reference bar drawn as a row of the keyboard, six of its LEDs at once
                // (the effect self-test's NoMassDrop at Length 0.8, measured with a probe: two streaks at 1 and 345 degrees).
                // With the centre in the middle (Center X / Y) the heads are past the zone's edges long before that: only a long
                // streak's body is still on it then (a centre at an edge leaves a head on the zone a little longer, fading)
                double outSpan = Math.Min(0.5, Math.Max(0.15, FadeOutSeconds * c.Speed * st.C[i] * (0.16 + 1.15 * 1.5)));
                c.Lvl[i] = ColorMath.Clamp01(r * 2.2) * ColorMath.Clamp01((1.15 - r) / outSpan);
            }
        }

        /// <summary>How much the streaks light a point: each one's level there (brightest at its leading head), summed.</summary>
        static double Cover(Cfg c, double lx, double ly)
        {
            double invW = 1.0 / c.Width, cover = 0;
            for (int i = 0; i < c.Stars; i++)
            {
                // distance from the LED to the streak segment, in physically square units
                double ax = c.Tx[i], ay = c.Ty[i];
                double vx = (c.Hx[i] - ax) * c.Aspect, vy = c.Hy[i] - ay;
                double wx = (lx - ax) * c.Aspect, wy = ly - ay;
                double vv = vx * vx + vy * vy;
                double u = vv <= 0 ? 0 : (wx * vx + wy * vy) / vv;
                if (u < 0) u = 0; else if (u > 1) u = 1;
                double dx = wx - vx * u, dy = wy - vy * u;
                double d = Math.Sqrt(dx * dx + dy * dy) * invW;
                if (d < 1) cover += (1 - d) * (0.25 + 0.75 * u) * c.Lvl[i];
            }
            return cover;
        }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = Settings(ctx.Params, ctx.Zone);
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            EffectState st = ctx.State;
            if (st.A == null || st.A.Length != c.Stars) Seed(st, c.Stars);
            Fly(c, st, ctx.Dt);
            LedPoint[] leds = ctx.Leds;
            // the streaks move deep space toward the color by their levels (the device's steps:
            // EffectSupport.Toward), and where they cross, their levels summing past 1, the LED is the color (ColorMath.Mix
            // stops at it): each streak moved the background on by its own level, so crossing streaks went past the color -
            // and in a channel where the color is darker than the background, below both of them
            for (int j = 0; j < leds.Length; j++) ColorMath.Mix(ctx.Rgb, j * 3, c.Bg, c.Color, Cover(c, leds[j].X, leds[j].Y));
        }
    }
}
