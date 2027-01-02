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
    /// A bright head (Head width: 0.06 by default, about one key on a keyboard) with an exponential glow trail. The
    /// glow is "how long ago the head passed this LED" (at most Trail glow, 65 % by default), so the head stays
    /// visible when it crosses its own trail, and the travel range is the real extent of the LEDs - the ones its layer
    /// covers - so bouncing never pauses at the edges (a comet that wraps around runs in
    /// from before the first LED and out past the last; a single light is passed on a track the width of the zone
    /// through it, EffectSupport.Track). At speed 1 the head makes half a pass a second: a pass every 2 s.
    /// </summary>
    public class CometEffect : EffectBase, IHardwareApproximation, IUpgradesParams
    {
        static readonly ParamSpec[] _params =
        {
            EffectSupport.OneColorOrMore("Colors", "#00c8ff", "Colors of the comet, one per pass."),
            // LEDs, and a key width only "on a keyboard": the comet runs on every zone
            EffectSupport.Background("#000000", "Color of the LEDs the comet has not touched."),
            EffectSupport.Speed(1.0, "Travel speed: 1 = one pass across the device every 2 seconds."),
            SceneKit.Count(1, 1, 6),
            ParamSpec.Number("tail", "Tail length", 0.45, 0.05, 2, 0.01, "", "Length of the glowing trail (fraction of a pass).").InGroup("Shape"),
            ParamSpec.Number("headWidth", "Head width", 0.06, 0.01, 0.5, 0.005, "", "Width of the bright head (0.06 ≈ one key on a keyboard).").InGroup("Shape"),
            ParamSpec.Number("glow", "Trail glow", 0.65, 0, 1, 0.05, "", "Peak brightness of the trail right behind the head.").InGroup("Shape"),
            ParamSpec.Bool("bounce", "Bounce", true, "Bounce back at the edges instead of wrapping around.").InGroup("Motion"),
            ParamSpec.Bool("reverse", "Reverse", false, "Run the other way.").InGroup("Motion").When("bounce", "false").OnRow(),
            EffectSupport.Axis("x")
        };

        class Cfg : EffectConfig
        {
            public List<int[]> Colors; public int[] Bg; public double Speed, Tail, HeadWidth, Glow; public bool Bounce, Vertical, Reverse;
            public int Count; public double[] Phase, Pos, Passed;   // of every comet: where on its way there and back, where on the zone, the passes it has made
            public LedPoint[] Leds; public int[] Mask; public double Min, Max;   // the walls, recomputed only when the LED set or the layer's mask changes
        }

        public override string Id { get { return "comet"; } }
        public override string Name { get { return "Comet"; } }
        public override string Description { get { return "A bright comet races across the device leaving a fading trail."; } }
        public override ParamSpec[] Params { get { return _params; } }
        public void Upgrade(Dictionary<string, object> p) { EffectSupport.ColorToColors(p); }

        /// <summary>
        /// Head flash, a tail that follows the stream's exponential one, background hold — travelling along the axis (bounce
        /// ignored: one loop is one way across, a bouncing comet's pass two). The tail's steps are the
        /// color at their level over the background, as Render mixes them: they were the color scaled down alone, so over a
        /// background that is not black the tail dipped below it (a dark band behind the head) and the head was the plain
        /// color where the stream added it to the background. The loop is the crossing counted in ticks
        /// (EffectSupport.FitLoop): each step as long as it reaches its color, the tail as long as the crossing leaves it
        /// room - one longer than that (Tail length near 2, whose glow the stream carries into the next crossing) and
        /// flashes lengthened to reach their colors made the loop 2.24 to 2.40 s for a crossing of 2.
        /// The tail follows the stream's: Render's glow is Glow × e^(-s / tau) s seconds behind the
        /// head (tau, the trail's time constant) and is cut at 0.012 - about four time constants at the default glow -, and
        /// the program meets that curve where it can: the glow right behind the head a tick after it, the glow's 1/e (37 %)
        /// one time constant after the head, its 1/e² (14 %) two, the background four - each the nearest whole tick, one
        /// tick at the least after the one before. Its three tail steps took one time constant between them (35 %, 10 %,
        /// the background after a third, two thirds and the whole of it): the device's tail went out at a quarter of the
        /// stream's length (0.64 s of 1.62 at the defaults). Where the crossing ends before a mark, the trail ends there at
        /// the stream's level of that moment - the glow the next head finds, which the stream carries into its next crossing
        /// too (a Tail length near 2) -, and where the marks end before the crossing, the background holds for the rest of
        /// it. With several colors a comet of each follows the one before, and with several comets one is that
        /// much sooner at a LED: the tail then has the marks the steps leave it (two colors all four, five colors the last, more none).
        /// </summary>
        public DeviceProgram Approximate(EffectParams p, LedPoint[] leds, ZoneInfo zone, ProgramLimits limits)
        {
            double speed = p.Num("speed", 1.0);
            double pass = 2.0 / speed, count = Math.Max(1, p.Int("count", 1)), gap = pass / count;   // from one comet at a LED to the next
            // the trail's time constant in seconds (tau): Render's glow falls to 1/e of itself in it (Glow × e^(-s / tau)) and
            // is cut at 0.012, about four of them behind the head at the default glow. Its comment
            // called it the time the trail stays visible, which is about four times this.
            double tau = Math.Max(0.05, p.Num("tail", 0.45)) * 0.45 * pass;
            double glow = EffectSupport.Clamp(p.Num("glow", 0.65), 0, 1);
            int[] bg = p.Color("bg", "#000000");
            List<int[]> list = EffectSupport.Take(p.Colors("colors", new[] { "#00c8ff" }), DeviceProgram.MaxSteps / 2);
            bool vertical = p.Enum("axis", "x", EffectSupport.AxisOptions) == "y";
            var prog = new DeviceProgram();
            // the head's flash, then the trail's marks (the seconds after the head, the glow's level there) as far as the
            // crossing has room for them: the ticks of the crossing less the head's two - a tick for the glow behind the head
            // at the least (the shortest crossing, at speed 5, is three ticks)
            const int HeadTicks = 2;
            int room = Math.Max(1, EffectSupport.Units(gap) / DeviceProgram.TickUnits - HeadTicks), steps = DeviceProgram.MaxSteps / list.Count;
            // the marks there are steps for: the head and the background's hold take two, the trail's end is always one of them - with
            // six colors and more the trail fades over the whole way to the next head, with no hold
            bool first = steps >= 4, second = steps >= 6, third = steps >= 5;
            double[] markSeconds = { DeviceProgram.TickSeconds, tau, 2 * tau, 4 * tau };
            double[] markLevels = { glow, glow / Math.E, glow / (Math.E * Math.E), 0 };
            var colors = new List<int[]>();
            var asked = new List<double>();
            foreach (int[] color in list)
            {
                colors.Add(color); asked.Add(HeadTicks * DeviceProgram.TickSeconds);
                int done = 0;   // ticks after the head the marks so far take
                for (int m = 0; m < markSeconds.Length && done < room; m++)
                {
                    if (steps < 3 || (m == 0 && !first) || (m == 1 && !second) || (m == 2 && !third)) continue;
                    int end = Math.Max(done + 1, (int)Math.Round(markSeconds[m] / DeviceProgram.TickSeconds));
                    double level = markLevels[m];
                    if (end > room)
                    {
                        // the crossing ends first: the trail ends where the stream's glow is when the next head comes
                        end = room;
                        level = glow * Math.Exp(-end * DeviceProgram.TickSeconds / tau);
                        if (level < 0.012) level = 0;
                    }
                    colors.Add(EffectSupport.Toward(bg, color, level));
                    asked.Add((end - done) * DeviceProgram.TickSeconds);   // whole ticks: FitLoop keeps them as asked where they fit
                    done = end;
                }
                if (done < room) { colors.Add(bg); asked.Add(0); }   // the background holds for the rest of the crossing
            }
            // every step at least the ticks it needs to reach its color, one at the least (FitLoop: never a step of no tick);
            // the loop longer than the crossing only where the head and the trail's first step need more than it has, the
            // device's floor
            int[] units = EffectSupport.FitLoop(gap * list.Count, colors, asked.ToArray());
            for (int i = 0; i < colors.Count; i++) prog.Steps.Add(new ProgramStep(colors[i][0], colors[i][1], colors[i][2], units[i]));
            EffectSupport.StartFromLastStep(prog);
            int way = p.Bool("reverse", false) && !p.Bool("bounce", true) ? -1 : 1;
            EffectSupport.WaveToward(prog.Wave, vertical ? 0 : way, vertical ? way : 0, count / list.Count);
            EffectSupport.FitProgram(prog);
            return prog;
        }

        /// <summary>
        /// One pass across the zone (2 / speed) - there and back when it bounces (4 / speed, one period of Render's
        /// bounce). A bouncing comet's pass was the way there only: a trigger's "once" stopped with
        /// the head at the far end and every next pass jumped it back to the first LED (Scanner has the same rule).
        /// As many passes as it takes the colors to come round, an even number when it bounces.
        /// </summary>
        public override double CycleSeconds(EffectParams p, ZoneInfo zone)
        {
            int colors = EffectSupport.Take(p.Colors("colors", new[] { "#00c8ff" }), ParamSpec.MaxColors).Count;
            int passes = EffectSupport.StepsOfColors(colors, Math.Max(1, p.Int("count", 1)));
            if (p.Bool("bounce", true) && passes % 2 == 1) passes *= 2;
            return passes * 2.0 / EffectSupport.Clamp(p.Num("speed", 1.0), 0.1, 5);
        }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg();
                EffectParams p = ctx.Params;
                c.Colors = EffectSupport.Take(p.Colors("colors", new[] { "#00c8ff" }), ParamSpec.MaxColors);
                c.Bg = p.Color("bg", "#000000");
                c.Speed = p.Num("speed", 1.0);
                c.Tail = Math.Max(0.05, p.Num("tail", 0.45)) * 0.45;   // the glow's decay in passes: 0.45 × the Tail length (taken as 0.05 at the least)
                c.HeadWidth = p.Num("headWidth", 0.06);
                c.Glow = EffectSupport.Clamp(p.Num("glow", 0.65), 0, 1);
                c.Bounce = p.Bool("bounce", true);
                c.Reverse = !c.Bounce && p.Bool("reverse", false);
                c.Count = Math.Max(1, p.Int("count", 1));
                c.Phase = new double[c.Count]; c.Pos = new double[c.Count]; c.Passed = new double[c.Count];
                c.Vertical = p.Enum("axis", "x", EffectSupport.AxisOptions) == "y";
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            LedPoint[] leds = SceneKit.SceneLeds(ctx);   // a strip's LEDs by their place along it, as the scene effects read them: an upright strip showed one color, a ring two mirrored halves
            byte[] rgb = ctx.Rgb;
            double v = ctx.T * c.Speed * 0.5;   // phase: 1 unit = one pass from the first LED to the last
            if (!object.ReferenceEquals(c.Leds, leds) || !object.ReferenceEquals(c.Mask, ctx.Mask))
            {
                c.Leds = leds; c.Mask = ctx.Mask;
                // A single light - or LEDs all at one place along the axis - is passed by the comet as a
                // LED of a line is (EffectSupport.Track): the head runs a track the width of the zone through it, once a pass
                // (twice a bounce), and the light flashes and fades behind it, as the device's program does.
                // Elsewhere the head runs between the outermost LEDs the layer covers (its mask) -
                // where they spread at least a head wide (2 × Head width): a narrower
                // mask has the zone's walls, and its keys shine as the head goes by
                EffectSupport.Track(ctx, leds, c.Vertical, out c.Min, out c.Max, 2 * c.HeadWidth);
            }
            double amin = c.Min, amax = c.Max;
            double span = amax - amin;
            // A comet that wraps around (Bounce off) comes in from outside the first LED and leaves past the last one:
            // its centre used to run from the first LED to the last, so at the end of every pass the head went
            // dark on the last LEDs and came on at full brightness on the first ones in the same frame. A bouncing
            // comet turns on the outermost LEDs as before.
            double halfKey = EffectSupport.HalfKey(ctx.Zone, c.Vertical);
            double reach = c.Bounce ? 0 : EffectSupport.LineReach(c.HeadWidth, halfKey);
            double lo = amin - reach, range = span + 2 * reach;
            double period = c.Bounce ? 2.0 : 1.0;
            for (int j = 0; j < c.Count; j++)
            {
                // several comets follow each other at the same distance all along their way
                double vj = v - j * period / c.Count, ph = vj - Math.Floor(vj / period) * period;
                c.Passed[j] = vj; c.Phase[j] = ph;
                c.Pos[j] = lo + range * (c.Bounce && ph >= 1.0 ? 2.0 - ph : ph);
            }
            for (int i = 0; i < leds.Length; i++)
            {
                LedPoint led = leds[i];
                double x = c.Vertical ? led.Y : led.X, ahead = c.Vertical ? led.Bottom : led.Right, behind = c.Vertical ? led.Top : led.Left;
                if (c.Reverse) { x = amin + amax - x; double b0 = behind; behind = ahead; ahead = b0; }   // seen from the other end
                // the trail begins where the head leaves the key, its far edge (a LED without an area: its place). It
                // is half a letter key later than it was from the key's middle: a letter key's is counted from there still
                double pa = (x + Math.Max(0, ahead - halfKey) - lo) / range;       // phase at which the head passes this LED going forward
                double pb = (x - Math.Max(0, behind - halfKey) - lo) / range;      // and on the way back, the place it passes last then
                double k = 0; int[] color = c.Colors[0];   // the brightest of the heads and trails at the LED
                for (int j = 0; j < c.Count; j++)
                {
                    double ph = c.Phase[j], dph;
                    if (c.Bounce)
                    {
                        double a = (ph - pa) % 2.0; if (a < 0) a += 2.0;
                        double b = (ph - (2.0 - pb)) % 2.0; if (b < 0) b += 2.0;   // passing on the way back
                        dph = Math.Min(a, b);
                    }
                    else
                    {
                        dph = (ph - pa) % 1.0; if (dph < 0) dph += 1.0;
                    }
                    double glow = c.Glow * Math.Exp(-dph / c.Tail);
                    if (glow < 0.012) glow = 0;   // the far tail is invisible on the LEDs; keep the preview clean too
                    double head = Math.Max(0, 1.0 - EffectSupport.LineOff(x - behind, x + ahead, c.Pos[j], c.HeadWidth, halfKey));
                    if (Math.Max(glow, head) <= k) continue;
                    k = Math.Max(glow, head);
                    // the color of the pass in which it came by here
                    if (c.Colors.Count > 1) color = EffectSupport.InTurn(c.Colors, (long)Math.Floor(head >= glow ? c.Passed[j] : c.Passed[j] - dph) * c.Count + j);
                }
                ColorMath.Mix(rgb, i * 3, c.Bg, color, k);   // the color at its level over the background, as the device's steps: it was added to the background
            }
        }
    }
}
