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
    /// Two pulses start at opposite ends, race towards each other, flash white where they meet in the middle and
    /// then carry on to the far side. Distinct from Sweep (one band, which goes back and forth only with Bounce on):
    /// the interest here is the collision. Approximated in-device as a pulse pair with a flash.
    /// Like a bouncing Comet, the pulses travel between the first and the last LED along the axis - of the LEDs the layer
    /// covers - and turn there (or in the middle) the moment they arrive: a pulse never
    /// leaves the LEDs and never restarts from its edge — passing through, the pair bounces off the far edges and meets
    /// again on the way back, so the motion is one endless loop (the earlier wrap-around looked like the animation
    /// starting over). A single light - or LEDs that all sit at one place along
    /// the axis, a strip swept up and down - is passed on a track the width of the zone through it, the light in its
    /// middle (EffectSupport.Track): the pulses leave the light and come back, and meet on it.
    /// </summary>
    public class CollideEffect : EffectBase, IHardwareApproximation
    {
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Color("colorA", "Left color", "#ff2000", "Color of the pulse starting on the left / top.").InGroup("Colors"),
            ParamSpec.Color("colorB", "Right color", "#0080ff", "Color of the pulse starting on the right / bottom.").InGroup("Colors"),
            ParamSpec.Color("flash", "Collision color", "#ffffff", "Color of the flash where the two meet.").InGroup("Colors"),
            EffectSupport.Background("#000000", "Color of the rest of the device."),
            // one period takes a pulse to the middle when it bounces back (Render: 0.5 × the triangle),
            // to the other end when it passes through, and a trigger's pass is two (CycleSeconds): its help spoke of a
            // crossing of the whole zone under the label of a pass
            ParamSpec.Number("period", "Travel time", 2.0, 0.3, 15, 0.1, "s", "Time for a pulse to reach the middle, or the other end.").InGroup("Motion"),
            ParamSpec.Number("width", "Pulse width", 0.14, 0.02, 0.5, 0.01, "", "Width of each traveling pulse.").InGroup("Shape"),
            ParamSpec.Bool("meetInMiddle", "Bounce back", true, "Turn back in the middle instead of passing through.").InGroup("Motion"),
            EffectSupport.Axis("x")
        };

        class Cfg : EffectConfig
        {
            public int[] A, B, Flash, Bg; public double Period, Width; public bool Bounce, Vertical;
            public LedPoint[] Leds; public int[] Mask; public double Min, Max;   // the walls, recomputed only when the LED set or the layer's mask changes
        }

        public override string Id { get { return "collide"; } }
        public override string Name { get { return "Collision"; } }
        public override string Description { get { return "Two pulses race from both ends and flash where they meet."; } }
        public override ParamSpec[] Params { get { return _params; } }

        /// <summary>One pass = the pulses run in, meet and run back to the ends (the period is one way).</summary>
        public override double CycleSeconds(EffectParams p, ZoneInfo zone) { return 2.0 * EffectSupport.Clamp(p.Num("period", 2.0), 0.3, 15); }

        /// <summary>
        /// A pulse, the flash and the other pulse, then the dark, about once a travel time at a LED - the pulses pass most
        /// LEDs twice a pass, there and back -, carried across the zone by the wave. Where the
        /// LEDs all sit at one place along the axis (a single light, a strip swept up and down: EffectSupport.AtOnePlace)
        /// the stream's pulses run a track through them that has them in its middle (EffectSupport.Track), and bouncing
        /// back they meet there once a pass, two travel times: the program's loop is a pass there, the dark what the pulses
        /// and the flash leave of it - it flashed twice as often as the stream (the reference logo: every 2.08 s, the
        /// stream every 4 s). It stays, with the LEDs as the stream
        /// lays them (SceneKit.SceneLeds) - a strip placed otherwise than along one line across is a row along it there.
        /// </summary>
        public DeviceProgram Approximate(EffectParams p, LedPoint[] leds, ZoneInfo zone, ProgramLimits limits)
        {
            int[] a = p.Color("colorA", "#ff2000"), b = p.Color("colorB", "#0080ff");
            int[] fl = p.Color("flash", "#ffffff"), bg = p.Color("bg", "#000000");
            double period = EffectSupport.Clamp(p.Num("period", 2.0), 0.3, 15);
            bool vertical = p.Enum("axis", "x", EffectSupport.AxisOptions) == "y";
            var prog = new DeviceProgram();
            int seg = EffectSupport.Units(period * 0.22), dark = EffectSupport.Units(period * 0.5);
            // (the loop of a pass stays) the LEDs as the stream lays them
            // (SceneKit.SceneLeds: a strip placed upright, in a ring or slanted is a row along it, its height the middle):
            // the zone's own places put the two apart - an upright strip swept across had every LED at one x, where the
            // stream runs its pulses along it, and one swept up and down had them spread, where the stream has them in the
            // middle of its track
            if (p.Bool("meetInMiddle", true) && EffectSupport.AtOnePlace(SceneKit.SceneLeds(zone, leds), vertical))
                dark = Math.Max(DeviceProgram.TickUnits, EffectSupport.Units(2 * period) - 2 * seg - DeviceProgram.TickUnits);   // a pass a loop (see above)
            prog.Steps.Add(new ProgramStep(a[0], a[1], a[2], seg));
            prog.Steps.Add(new ProgramStep(fl[0], fl[1], fl[2], DeviceProgram.TickUnits));
            prog.Steps.Add(new ProgramStep(b[0], b[1], b[2], seg));
            prog.Steps.Add(new ProgramStep(bg[0], bg[1], bg[2], dark));
            EffectSupport.StartFromLastStep(prog);
            EffectSupport.WaveToward(prog.Wave, vertical ? 0 : 1, vertical ? 1 : 0, 2.0);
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
                c.A = p.Color("colorA", "#ff2000");
                c.B = p.Color("colorB", "#0080ff");
                c.Flash = p.Color("flash", "#ffffff");
                c.Bg = p.Color("bg", "#000000");
                c.Period = EffectSupport.Clamp(p.Num("period", 2.0), 0.3, 15);
                c.Width = p.Num("width", 0.14);
                c.Bounce = p.Bool("meetInMiddle", true);
                c.Vertical = p.Enum("axis", "x", EffectSupport.AxisOptions) == "y";
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            LedPoint[] leds = SceneKit.SceneLeds(ctx);   // a strip's LEDs by their place along it, as the scene effects read them: an upright strip showed one color, a ring two mirrored halves
            byte[] rgb = ctx.Rgb;
            if (!object.ReferenceEquals(c.Leds, leds) || !object.ReferenceEquals(c.Mask, ctx.Mask))
            {
                c.Leds = leds; c.Mask = ctx.Mask;
                // the pulses start at the outermost LEDs the layer covers (its mask), and turn
                // there and in the middle of them. A single light - or a strip swept up and down, its LEDs at one
                // place along the axis - is passed by the pulses as a LED of a line is (EffectSupport.Track, as Comet's head
                // and Juggle's dots): they run a track the width of the zone through it, the light in its middle, and it
                // flashes where they meet - once a pass bouncing back, as the device's program does there (Approximate),
                // twice passing through. On the light's own place (with a floor of 0.01 under the span) both pulses started
                // on the light, flashed there and moved off it at once: every pass began with the light lit, and it stayed
                // dark until the next. The mask's walls where its LEDs spread at least
                // a LED or a key of the axis: the pulses grow with their walls (Pulse width is a share of them)
                EffectSupport.Track(ctx, leds, c.Vertical, out c.Min, out c.Max, EffectSupport.LedPitch(ctx.Zone, c.Vertical));
            }
            double span = c.Max - c.Min;   // at least 0.01 (Track)
            // 0 → 1 → 0 over two passes: the pulses turn the moment they reach the middle (bouncing) or the far
            // edge (passing through) — no wrap, no pause beyond the outermost key
            double f = EffectSupport.Triangle(ctx.T / c.Period);
            double posA = c.Min + span * (c.Bounce ? 0.5 * f : f);
            double posB = c.Max - (posA - c.Min);              // the mirror image of A
            double width = Math.Max(0.001, c.Width * span);
            double meet = Math.Max(0, 1.0 - Math.Abs(posA - posB) / width);   // 1 when they overlap
            double halfKey = EffectSupport.HalfKey(ctx.Zone, c.Vertical);
            for (int i = 0; i < leds.Length; i++)
            {
                double ka = Math.Max(0, 1.0 - EffectSupport.LineOff(leds[i], c.Vertical, posA, width, halfKey));
                double kb = Math.Max(0, 1.0 - EffectSupport.LineOff(leds[i], c.Vertical, posB, width, halfKey));
                double r = c.A[0] * ka + c.B[0] * kb;
                double g = c.A[1] * ka + c.B[1] * kb;
                double b = c.A[2] * ka + c.B[2] * kb;
                double fk = meet > 0 ? meet * Math.Max(ka, kb) : 0;
                r += c.Flash[0] * fk; g += c.Flash[1] * fk; b += c.Flash[2] * fk;
                // the pulses and the flash over the background, which gives way where they are (as
                // the device's steps show them: the plain colors): they were added to it, so over a background that is
                // not black a pulse was brighter than its color. Over black nothing changes.
                ColorMath.Light(rgb, i * 3, c.Bg, r, g, b, ka + kb + fk);
            }
        }
    }
}
