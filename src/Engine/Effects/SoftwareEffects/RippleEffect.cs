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
    /// Expanding rings from random points. State per ring slot: A = birth time, B = centre x, C = centre y;
    /// Tag = the slot after the last ring born (the next one looks there first), LastT = when the last ring was born. The
    /// defaults: a ring every 2 s that lives 2.8 s, its radius growing 0.42 of the width a second.
    /// A new ring takes a slot whose ring has faded out; with every slot's ring still alive it waits until the
    /// first of them has - as Fireworks' launches do: it took the slot of the oldest ring as it was, and where Max rings ×
    /// Spawn interval is shorter than Ring life (one ring, or an interval under 0.7 s with four) that ring was cut off in one
    /// frame while it still glowed (one ring at the other defaults: at 29 % of its light, every 2 s).
    /// </summary>
    public class RippleEffect : EffectBase, IHardwareApproximation, IOverKeys
    {
        static readonly string[] DefaultColors = { "#00ffc8", "#a000ff", "#ffc800" };

        static readonly ParamSpec[] _params =
        {
            ParamSpec.Colors("colors", "Ring colors", DefaultColors, "Ring slots take these colors in turn.").InGroup("Colors"),
            EffectSupport.Background("#030308", "Color of the water between the rings."),
            EffectSupport.Speed(1.0, "Overall pace: scales spawn interval, expansion and fading together."),
            // with every slot's ring alive the next waits for the first to fade
            // (Render), and the device's program as well (Approximate): the help said the time between two rings was this
            ParamSpec.Number("interval", "Spawn interval", 2.0, 0.4, 10, 0.1, "s", "Time between two new rings.").InGroup("Motion"),
            ParamSpec.Number("life", "Ring life", 2.8, 0.5, 10, 0.1, "s", "How long a ring stays visible while it fades out.").InGroup("Motion"),
            ParamSpec.Number("expansion", "Expansion", 0.42, 0.05, 2, 0.01, "/s", "How fast the radius grows (device widths per second).").InGroup("Motion"),
            ParamSpec.Number("bandWidth", "Ring width", 0.09, 0.01, 0.5, 0.005, "", "Thickness of a ring (fraction of the device width).").InGroup("Shape"),
            ParamSpec.Number("aspect", "Vertical squash", 0.45, 0.1, 2, 0.01, "×", "How flat the rings are.").InGroup("Shape"),
            ParamSpec.Number("maxRings", "Max rings", 4, 1, 12, 1, "", "How many rings can be alive at the same time.").InGroup("Shape")
        };

        class Cfg : EffectConfig { public List<int[]> Colors; public int[] Bg; public double Speed, Interval, Life, Expansion, Band, Aspect; public int MaxRings; }

        public override string Id { get { return "ripple"; } }
        public override string Name { get { return "Ripple"; } }
        public override string Description { get { return "Colored rings spread out from random points like drops on water."; } }
        public override ParamSpec[] Params { get { return _params; } }

        /// <summary>
        /// Each ring color rises briefly and fades back to the water over its life, one color per interval.
        /// The peak is the color at 0.8 over the water, as Render mixes a ring: it was the color scaled on its own,
        /// darker than a bright water. A ring as
        /// often as the stream's on average: where every slot's ring is still alive when the next is due (Max rings ×
        /// Spawn interval under Ring life) the stream waits for the first of them to fade (Render) - each slot
        /// takes a ring again as its ring fades, a ring every Ring life / Max rings -, and the program played one every
        /// Spawn interval: with one ring at the other defaults a ring every 2.08 s where the stream has one every 2.8 s. At
        /// the defaults (four rings every 2 s) nothing changes.
        /// </summary>
        public DeviceProgram Approximate(EffectParams p, LedPoint[] leds, ZoneInfo zone, ProgramLimits limits)
        {
            double speed = Math.Max(0.1, p.Num("speed", 1.0));
            double lifeSeconds = p.Num("life", 2.8) / speed;   // a ring's life in the stream's seconds (Render: its age × the speed)
            double interval = Math.Max(Math.Max(0.4, p.Num("interval", 2.0)) / speed, lifeSeconds / Math.Max(1, p.Int("maxRings", 4)));
            double life = Math.Min(interval, Math.Max(2 * DeviceProgram.TickSeconds, lifeSeconds));
            int[] bg = p.Color("bg", "#030308");
            List<int[]> colors = EffectSupport.Take(p.Colors("colors", DefaultColors), DeviceProgram.MaxSteps / 3);
            var prog = new DeviceProgram();
            foreach (int[] c in colors)
            {
                int[] peak = EffectSupport.Toward(bg, c, 0.8);
                prog.Steps.Add(new ProgramStep(peak[0], peak[1], peak[2], DeviceProgram.TickUnits));
                prog.Steps.Add(new ProgramStep(bg[0], bg[1], bg[2], EffectSupport.Units(life - DeviceProgram.TickSeconds)));
                double rest = interval - life;
                if (rest > DeviceProgram.TickSeconds) prog.Steps.Add(new ProgramStep(bg[0], bg[1], bg[2], EffectSupport.Units(rest)));
            }
            EffectSupport.StartFromLastStep(prog);
            EffectSupport.WaveToward(prog.Wave, 1, 1, 0.5);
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
                c.Bg = p.Color("bg", "#030308");
                c.Speed = Math.Max(0.1, p.Num("speed", 1.0));
                c.Interval = Math.Max(0.4, p.Num("interval", 2.0));
                c.Life = p.Num("life", 2.8);
                c.Expansion = p.Num("expansion", 0.42);
                c.Band = p.Num("bandWidth", 0.09);
                // The squash multiplies a vertical distance (in 0..1 of the height) to put it in the units of
                // the horizontal one (0..1 of the width). Its default 0.45 was tuned on the reference keyboard
                // (EffectSupport.TunedAspect: 2.94 times as wide as it is tall as its package then measured it, 3.01 since
                // its places follow the real keyboard, the anchor followed), where it gives rings flatter than
                // round: their height about three quarters of their width in key units (5.6 / (0.45 × 17) = 0.73 on its regular
                // grid, 5.608 / (0.45 × 16.892) = 0.74 before,
                // and 0.76 on its old size of 17.64 × 6); taken as it is on every zone, a square grid got rings more than
                // twice as tall as wide (1 / 0.45). The value now counts on that keyboard's shape and is divided by the
                // zone's shape against it (EffectSupport.ShapeScale): the same value gives the same physical rings on any
                // 2-D zone, and that keyboard - and every saved value on it - keeps the very same numbers. A strip or a
                // single light keeps the value as it is: the rings' centres lie off their line of LEDs, and the squash
                // sets how far a ring is from it, as before.
                c.Aspect = p.Num("aspect", 0.45) / EffectSupport.ShapeScale(ctx.Zone);
                c.MaxRings = p.Int("maxRings", 4);
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            EffectState st = ctx.State;
            int rings = c.MaxRings;
            double t = ctx.T;
            if (st.A == null || st.A.Length != rings)
            {
                st.A = new double[rings]; st.B = new double[rings]; st.C = new double[rings];
                for (int i = 0; i < rings; i++) st.A[i] = -100;
                st.Tag = 0; st.LastT = -100;
            }
            if (st.LastT > t) st.LastT = -100;   // layer time restarted: spawn immediately
            double every = c.Interval / c.Speed;
            if (t - st.LastT > every)
            {
                // the next ring takes a slot whose ring has faded out - or none was born in it
                // yet, or its ring is of a layer clock that went back since (born later than now, it is not drawn) -,
                // looking from the slot after the last one born: with every slot's ring alive it waits until the first of
                // them has faded. The ring of the slot it took was cut off in one frame (see the class)
                int slot = -1;
                double freeAt = double.NegativeInfinity;   // when the ring that slot held faded out
                for (int k = 0; k < rings && slot < 0; k++)
                {
                    int s = (st.Tag + k) % rings;
                    double age = (t - st.A[s]) * c.Speed;
                    if (st.A[s] < -50 || age < 0 || age > c.Life)
                    {
                        slot = s;
                        if (st.A[s] >= -50 && age > c.Life) freeAt = st.A[s] + c.Life / c.Speed;
                    }
                }
                if (slot >= 0)
                {
                    // a ring is born when it was due - an interval after the one before,
                    // or when its slot came free if that was later (the first at once; a clock that jumped: an
                    // interval ago at the most) - not on the frame that found it due: every interval grew by up to a frame,
                    // the rings came less often the fewer frames there were, and they were not where they are at 60
                    // frames a second at the same moment
                    double due = st.LastT < -50 ? t : Math.Max(Math.Min(Math.Max(st.LastT + every, freeAt), t), t - every);
                    st.LastT = due;
                    st.A[slot] = due;
                    st.B[slot] = st.Rnd.NextDouble();
                    st.C[slot] = st.Rnd.NextDouble();
                    st.Tag = slot + 1;
                }
            }
            LedPoint[] leds = ctx.Leds;
            byte[] rgb = ctx.Rgb;
            int colorCount = c.Colors.Count;
            for (int i = 0; i < leds.Length; i++)
            {
                double r = 0, g = 0, b = 0, cover = 0;
                for (int w = 0; w < rings; w++)
                {
                    double age = (t - st.A[w]) * c.Speed;
                    if (age < 0 || age > c.Life) continue;
                    double radius = age * c.Expansion;
                    double dx = leds[i].X - st.B[w];
                    double dy = (leds[i].Y - st.C[w]) * c.Aspect;
                    double dist = Math.Sqrt(dx * dx + dy * dy);
                    double band = Math.Abs(dist - radius);
                    double k = Math.Max(0, 1.0 - band / c.Band) * Math.Max(0, 1.0 - age / c.Life);
                    if (k > 0)
                    {
                        int[] col = c.Colors[w % colorCount];
                        r += col[0] * k; g += col[1] * k; b += col[2] * k; cover += k;
                    }
                }
                // the rings over the water, which gives way where they are (as the device's steps show
                // them, EffectSupport.Toward): they were added to it, so over water that is not black a ring was brighter
                // than its color
                ColorMath.Light(rgb, i * 3, c.Bg, r, g, b, cover);
            }
        }
    }
}
