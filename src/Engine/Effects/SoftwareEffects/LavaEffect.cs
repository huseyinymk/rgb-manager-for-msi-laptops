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
    /// Lava lamp: a handful of soft blobs drift slowly up and down and merge into each other where they overlap
    /// (a metaball field), so the shapes constantly stretch and split. Distinct from Plasma (regular interference
    /// pattern): these are discrete, wobbling drops. State per blob: A = the column it wobbles about (x), B = its phase up
    /// and down (its wobble's too), C = its radius as a share of Blob size (0.6 to 1.4).
    /// </summary>
    public class LavaEffect : EffectBase, IHardwareApproximation
    {
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Color("color", "Lava color", "#ff3000", "Color at the center of a blob.").InGroup("Colors"),
            ParamSpec.Color("edgeColor", "Edge color", "#ffcc00", "Color at the edge where blobs thin out.").InGroup("Colors"),
            EffectSupport.Background("#120200", "Color of the glass between the blobs.").OnRow(),
            EffectSupport.Speed(1.0, "How fast the blobs drift."),
            ParamSpec.Number("blobs", "Blobs", 5, 1, 12, 1, "", "How many blobs are in the lamp.").InGroup("Shape"),
            ParamSpec.Number("size", "Blob size", 0.3, 0.08, 0.8, 0.01, "", "Radius of a blob.").InGroup("Shape"),
            ParamSpec.Number("threshold", "Surface", 0.55, 0.1, 1.5, 0.01, "", "Where the surface of a blob sits (lower = fatter blobs).").InGroup("Fine tuning")
        };

        class Cfg : EffectConfig
        {
            public int[] Color, Edge, Bg; public double Speed, Size, Threshold, Aspect; public int Blobs;
            public double[] Bx, By, InvR2;    // per-blob centre and falloff, resolved once a frame
        }

        public override string Id { get { return "lava"; } }
        public override string Name { get { return "Lava lamp"; } }
        public override string Description { get { return "Slow glowing blobs drift, stretch and merge like a lava lamp."; } }
        public override ParamSpec[] Params { get { return _params; } }

        /// <summary>
        /// The core color, the edge color and the glass in turn, carried across the zone by the wave.
        /// As deep and as bright as the lamp gets in the stream at a typical LED of the zone (EffectSupport
        /// .TypicalRange: Render's own lamp from a fixed seed, over five of its blobs' rises and falls): on a single light the
        /// blobs never leave it, and the program went down to the glass color where the stream stays in the blobs (22..255
        /// against 158..255). It went from the core to the glass on every zone; the reference keyboard's typical key sees
        /// only the blobs' edges (at most 0.45 of the way, below the core color: the program's top is that now), and the
        /// reference bar's went from a core to just above the glass (measured) while a strip's aspect was 1 and
        /// the blobs covered the bar. Now the bar is drawn as a row
        /// of the reference keyboard (SceneKit.AspectOf): its LEDs see the blobs as points of that keyboard at the same
        /// places do.
        /// </summary>
        public DeviceProgram Approximate(EffectParams p, LedPoint[] leds, ZoneInfo zone, ProgramLimits limits)
        {
            Cfg c = Settings(p, zone);
            double low = 0, high = 1;
            int[] picks = EffectSupport.SpreadLeds(leds, 12);
            if (picks.Length > 0)
            {
                var st = new EffectState(); st.Rnd = new Random(1);
                Seed(st, c.Blobs);
                var samples = new double[picks.Length][];
                for (int k = 0; k < picks.Length; k++) samples[k] = new double[200];
                for (int f = 0; f < 200; f++)
                {
                    Move(c, st, f * 0.35);   // 70 of the motion's units: five rises and falls of a blob (2π / 0.45 each)
                    for (int k = 0; k < picks.Length; k++) samples[k][f] = Level(c, leds[picks[k]].X, leds[picks[k]].Y);
                }
                EffectSupport.TypicalRange(samples, out low, out high);
            }
            var prog = new DeviceProgram();
            int seg = EffectSupport.Units(1.6 / c.Speed);
            var px = new byte[3];
            foreach (double k in new[] { high, 0.5 * (low + high), low })
            {
                Paint(c, k, px, 0);
                prog.Steps.Add(new ProgramStep(px[0], px[1], px[2], seg));
            }
            EffectSupport.StartFromLastStep(prog);
            EffectSupport.WaveToward(prog.Wave, 1, 0, Math.Max(1, p.Num("blobs", 5) / 2.0));
            EffectSupport.FitProgram(prog);
            return prog;
        }

        /// <summary>The settings as Render reads them, and the room for the blobs of a frame.</summary>
        static Cfg Settings(EffectParams p, ZoneInfo zone)
        {
            var c = new Cfg();
            c.Color = p.Color("color", "#ff3000");
            c.Edge = p.Color("edgeColor", "#ffcc00");
            c.Bg = p.Color("bg", "#120200");
            c.Speed = p.Num("speed", 1.0);
            c.Size = p.Num("size", 0.3);
            c.Threshold = p.Num("threshold", 0.55);
            c.Blobs = p.Int("blobs", 5);
            // along a strip the reference keyboard's aspect (SceneKit.AspectOf): the strip a row
            // of that keyboard, a blob as long along it as across the keyboard. With a strip's aspect of 1 the blobs covered
            // the reference bar - its LEDs lit 70 % of the time against the keyboard's 16 %
            c.Aspect = SceneKit.AspectOf(zone);
            c.Bx = new double[c.Blobs]; c.By = new double[c.Blobs]; c.InvR2 = new double[c.Blobs];
            return c;
        }

        /// <summary>A new lamp's blobs from the state's random numbers.</summary>
        static void Seed(EffectState st, int nb)
        {
            st.A = new double[nb]; st.B = new double[nb]; st.C = new double[nb];
            for (int i = 0; i < nb; i++)
            {
                st.A[i] = st.Rnd.NextDouble();                    // column
                st.B[i] = st.Rnd.NextDouble() * 6.28;             // vertical phase
                st.C[i] = 0.6 + st.Rnd.NextDouble() * 0.8;        // relative radius
            }
        }

        /// <summary>
        /// The blobs' centres and falloffs at `t` (the motion's own time: seconds × speed). A blob's centre depends on the
        /// blob, not the LED: two sines per blob per frame, not per key.
        /// </summary>
        static void Move(Cfg c, EffectState st, double t)
        {
            for (int b = 0; b < c.Blobs; b++)
            {
                c.Bx[b] = st.A[b] + 0.06 * Math.Sin(t * 0.7 + st.B[b] * 1.3);
                c.By[b] = 0.5 + 0.5 * Math.Sin(t * 0.45 + st.B[b]);
                double r = c.Size * st.C[b];
                c.InvR2[b] = 4.0 / (r * r);
            }
        }

        /// <summary>The lamp at a point: 0 = the glass, 0.5 = where a blob's edge color is full, 1 = a core (the metaball field over Surface).</summary>
        static double Level(Cfg c, double lx, double ly)
        {
            double field = 0;
            for (int b = 0; b < c.Blobs; b++)
            {
                double dx = (lx - c.Bx[b]) * c.Aspect;
                double dy = ly - c.By[b];
                field += 1.0 / (1.0 + (dx * dx + dy * dy) * c.InvR2[b]);    // smooth metaball falloff
            }
            return EffectSupport.Clamp((field - c.Threshold * 0.5) / c.Threshold, 0, 1);
        }

        /// <summary>The lamp's color at a level: the glass → the edge color → the core color.</summary>
        static void Paint(Cfg c, double k, byte[] rgb, int o)
        {
            if (k <= 0) ColorMath.Set(rgb, o, c.Bg, 1.0);
            else if (k < 0.5) ColorMath.Mix(rgb, o, c.Bg, c.Edge, k * 2);
            else ColorMath.Mix(rgb, o, c.Edge, c.Color, (k - 0.5) * 2);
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
            if (st.A == null || st.A.Length != c.Blobs) Seed(st, c.Blobs);
            Move(c, st, ctx.T * c.Speed);
            LedPoint[] leds = ctx.Leds;
            for (int i = 0; i < leds.Length; i++) Paint(c, Level(c, leds[i].X, leds[i].Y), ctx.Rgb, i * 3);
        }
    }
}
