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
    /// Car welcome lights: the greeting of a modern car's tail lights when it is unlocked. A bright band with a
    /// glowing trail sweeps from one end to the other, bounces and comes back, bounces again and now leaves everything lit
    /// that it passes, until the whole strip is; it holds; then the segments switch off one after another
    /// from the far end, and after a rest the greeting plays again (or, with looping off, the strip stays lit).
    /// One wave: the band left past the first end, the strip was dark for a moment, and a
    /// second light of another pace built it up. The passes follow each other without a gap and at one pace - as many before the
    /// one that stays as "Passes before" says.
    /// Written for a light strip; on a keyboard or a matrix the columns are the segments. The in-device version runs
    /// the same steps through the controller's wave, so a zone that plays from its device's memory keeps greeting
    /// (every sweep then runs the same way, the wave cannot turn around).
    /// </summary>
    public class CarWelcomeEffect : EffectBase, IHardwareApproximation
    {
        static readonly string[] DirOptions = { "right", "left" };
        static readonly string[] DirLabels = { "Left → right", "Right → left" };

        static readonly ParamSpec[] _params =
        {
            ParamSpec.Color("color", "Light color", "#ff0a00", "Color of the lights (tail-light red by default).").InGroup("Colors"),
            EffectSupport.Background("#000000", "Color of the unlit parts."),
            EffectSupport.Speed(1.0, "Pace of the greeting."),
            ParamSpec.Number("sweeps", "Passes before", 2, 0, 6, 1, "", "How many times the light runs across before everything stays lit.").InGroup("Motion"),
            ParamSpec.Number("hold", "Stay lit", 2.5, 0, 10, 0.1, "s", "How long the lights stay fully lit before they switch off again.").InGroup("Motion"),
            ParamSpec.Number("rest", "Rest", 1.5, 0, 10, 0.1, "s", "Dark pause before the greeting plays again.").InGroup("Motion").When("loop", "true"),
            // the slider went to 52 - one light bar's LED count; it is a bound of the panel now, and Render keeps
            // the count within the LEDs of the zone it draws on (MaxSegments). "1 or more": Render draws
            // every count above 0 in that many chunks - 1 the whole zone at once, 2 its halves -; the help named 3 and up only
            // the width and the trail, which were constants; their defaults are what those were
            ParamSpec.Number("lightWidth", "Light width", 0.1, 0.02, 0.5, 0.01, "", "How wide the light is.").InGroup("Shape"),
            ParamSpec.Number("trail", "Trail length", 0.3, 0.02, 1.5, 0.02, "", "How long the glow behind the light is.").InGroup("Shape"),
            ParamSpec.Number("segments", "Segments", 0, 0, MaxSegments, 1, "", "0 = smooth; 1 or more = in that many chunks.").InGroup("Shape"),
            ParamSpec.Enum("direction", "Direction", "right", DirOptions, DirLabels, "The end the greeting starts from.").InGroup("Motion"),
            ParamSpec.Bool("loop", "Repeat", true, "Off: the greeting plays once and the lights stay lit — for a start-up layer.").InGroup("Motion")   // (the lights, not the strip - every zone is offered the greeting)
        };

        // durations at speed 1 (seconds)
        const double Pass = 0.55, Off = 0.6;

        /// <summary>The most segments the panel offers - the ceiling Render has always clamped to (the slider stopped at 52).</summary>
        const int MaxSegments = 200;

        class Cfg : EffectConfig
        {
            public int[] Color, Bg; public double Speed, Hold, Rest, Segments, HeadW, Trail; public bool Left, Loop; public int Sweeps;
            public double SegmentsAsked;   // the layer's value; Segments = it within the LEDs the layer covers (see Render)
            public LedPoint[] Leds; public int[] Mask; public double Min, Max, Soft;   // the ends, worked out again when the LEDs or the layer's mask change
        }

        public override string Id { get { return "carWelcome"; } }
        public override string Name { get { return "Car welcome lights"; } }
        public override string Description { get { return "A tail-light greeting: a light sweeps out and back, and on its next pass leaves everything lit; it holds and switches off."; } }
        public override ParamSpec[] Params { get { return _params; } }

        public DeviceProgram Approximate(EffectParams p, LedPoint[] leds, ZoneInfo zone, ProgramLimits limits)
        {
            int[] col = p.Color("color", "#ff0a00"), bg = p.Color("bg", "#000000");
            // the spec's speed range, as in Render and CycleSeconds (EffectParams.WithDefaults already keeps a
            // layer's numbers in it; this clamp said 0.05 and no upper end)
            double speed = EffectSupport.Clamp(p.Num("speed", 1.0), 0.1, 5);
            double hold = EffectSupport.Clamp(p.Num("hold", 2.5), 0, 10), rest = EffectSupport.Clamp(p.Num("rest", 1.5), 0, 10);
            bool left = p.Enum("direction", "right", DirOptions) == "left";
            double sweep = Pass / speed, tick = DeviceProgram.TickSeconds;
            // three steps a pass and three for the rest
            int sweeps = Math.Min(Sweeps(p), (DeviceProgram.MaxSteps - 3) / 3);
            var prog = new DeviceProgram();
            // the trail is the color at 0.35 over the background, as Render mixes it: scaled on its own
            // it dipped below a background that is not black
            int[] dim = EffectSupport.Toward(bg, col, 0.35);
            // the flashes as short as the device can reach their colors (DeviceProgram.ReachTicks):
            // one tick peaked at half the color from a dark background (#850a00 for #ff0a00); laid out here rather than
            // lengthened by Compile, so the loop the wave below is measured on is the one the device plays.
            // "Segments" has no device version: the wave gives every LED a phase of its own along the strip, so no group
            // of LEDs can come on together - the build-up in the device is always the smooth one, whatever the step budget.
            if (p.Bool("loop", true))
            {
                // The greeting and its rest, the stream's loop, counted in ticks (EffectSupport.FitLoop):
                // the sweeps' flashes as short as they reach their colors, the rest as asked, and the lit hold takes what the
                // flashes need beyond the stream's sweeps - each step rounded on its own, the loop was 6.24 s where the
                // stream greets every 6.65 (5.15 with no rest). The steps: every sweep, its trail and the dark after it,
                // the build-up (the wave staggers it), the lit hold, and the switch-off with the rest.
                var colors = new List<int[]>();
                var asked = new List<double>();
                for (int k = 0; k < sweeps; k++)
                {
                    colors.Add(col); colors.Add(dim); colors.Add(bg);
                    asked.Add(tick); asked.Add(tick); asked.Add(sweep * (k == sweeps - 1 ? 0.3 : 0.5));
                }
                colors.Add(col); colors.Add(col); colors.Add(bg);
                asked.Add(tick); asked.Add(hold + sweep); asked.Add(Off / speed + rest);
                int[] units = EffectSupport.FitLoop((sweeps + 1) * sweep + Off / speed + hold + rest, colors, asked.ToArray());
                for (int i = 0; i < colors.Count; i++) prog.Steps.Add(new ProgramStep(colors[i][0], colors[i][1], colors[i][2], units[i]));
            }
            else
            {
                int up = DeviceProgram.ReachTicks(bg, col) * DeviceProgram.TickUnits, down = DeviceProgram.ReachTicks(col, dim) * DeviceProgram.TickUnits;
                for (int k = 0; k < sweeps; k++)
                {
                    prog.Steps.Add(new ProgramStep(col[0], col[1], col[2], up));                                         // a sweep
                    prog.Steps.Add(new ProgramStep(dim[0], dim[1], dim[2], down));                                       // its trail
                    prog.Steps.Add(new ProgramStep(bg[0], bg[1], bg[2], EffectSupport.Units(sweep * (k == sweeps - 1 ? 0.3 : 0.5))));
                }
                prog.Steps.Add(new ProgramStep(col[0], col[1], col[2], up));                                             // the build-up: the wave staggers it
                // "Repeat" off: Render plays the greeting once and stays lit, but until now the device went on
                // switching off, resting and greeting again as with Repeat on - "loop" was never read here. A program
                // always loops, so the lit strip now holds as long as the loop can be while the greeting keeps its pace:
                // a controller whose waves are counted by the share of the loop allows one of about 19 sweeps - about 10.6 s at
                // speed 1, 106 s at speed 0.1, but only about 2.1 s at speed 5, where the lit strip holds under a second before
                // it greets again; any loop will do where the length is a speed (ProgramLimits.LongestLoop). A longer loop
                // would stretch both sweeps and the build-up into a crawl across the strip (the sweep's pace wins over the
                // hold's length). Never shorter than the lit hold with Repeat on. Then the strip switches off at the
                // greeting's pace and the loop starts again from dark, where the first greeting starts too (the loop's
                // start color is its last step's).
                int before = 0;
                foreach (ProgramStep s in prog.Steps) before += s.Duration;
                int off = Math.Max(EffectSupport.Units(Off / speed), DeviceProgram.ReachTicks(col, bg) * DeviceProgram.TickUnits);   // dark in the ticks it takes
                int longest = (limits ?? ProgramLimits.Model).LongestLoop(sweep);
                int lit = Math.Max(EffectSupport.Units(hold + sweep), longest - before - off);
                prog.Steps.Add(new ProgramStep(col[0], col[1], col[2], lit));
                prog.Steps.Add(new ProgramStep(bg[0], bg[1], bg[2], off));
            }
            EffectSupport.StartFromLastStep(prog);
            // one sweep must take about a Pass (at the layer's speed) to cross the zone: the phase offset across the
            // width is that fraction of the loop
            double period = 0;
            foreach (ProgramStep s in prog.Steps) period += s.Duration * DeviceProgram.UnitSeconds;
            EffectSupport.WaveToward(prog.Wave, left ? -1 : 1, 0, Math.Max(0.0001, sweep / Math.Max(0.5, period)));
            EffectSupport.FitProgram(prog);
            return prog;
        }

        /// <summary>The light's passes before the one that leaves everything lit.</summary>
        static int Sweeps(EffectParams p) { return (int)EffectSupport.Clamp(p.Int("sweeps", 2), 0, 6); }

        /// <summary>
        /// One greeting: the sweeps, the build-up, the hold and the switch-off - not the rest before the next, in which
        /// the effect stands still as it starts (ICycleLength). With "Repeat" off the greeting ends
        /// lit - Render never switches off -, so the pass ends with the hold, where the effect comes to rest for good: it
        /// counted the switch-off Render does not play there, and a trigger's pass held the lit strip that much longer
        /// before the next one started from dark.
        /// </summary>
        public override double CycleSeconds(EffectParams p, ZoneInfo zone)
        {
            double speed = EffectSupport.Clamp(p.Num("speed", 1.0), 0.1, 5);   // the spec's ranges, as in Approximate (here 0.02.. and 0..60)
            double hold = EffectSupport.Clamp(p.Num("hold", 2.5), 0, 10);
            return ((Sweeps(p) + 1) * Pass + (p.Bool("loop", true) ? Off : 0)) / speed + hold;
        }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg();
                EffectParams p = ctx.Params;
                c.Color = p.Color("color", "#ff0a00");
                c.Bg = p.Color("bg", "#000000");
                c.Speed = EffectSupport.Clamp(p.Num("speed", 1.0), 0.1, 5);   // the spec's ranges, as in Approximate (here 0.02.. and 0..60)
                c.Hold = EffectSupport.Clamp(p.Num("hold", 2.5), 0, 10);
                c.Rest = EffectSupport.Clamp(p.Num("rest", 1.5), 0, 10);
                c.SegmentsAsked = EffectSupport.Clamp(p.Num("segments", 0), 0, MaxSegments);   // 0 = smooth (LED by LED), the default
                if (c.SegmentsAsked > 0 && c.SegmentsAsked < 1) c.SegmentsAsked = 1;
                c.HeadW = EffectSupport.Clamp(p.Num("lightWidth", 0.1), 0.02, 0.5);
                c.Trail = EffectSupport.Clamp(p.Num("trail", 0.3), 0.02, 1.5);
                c.Left = p.Enum("direction", "right", DirOptions) == "left";
                c.Loop = p.Bool("loop", true);
                c.Sweeps = Sweeps(p);
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            LedPoint[] leds = SceneKit.SceneLeds(ctx);   // a strip's LEDs by their place along it, as the scene effects read them: an upright strip showed one color, a ring two mirrored halves
            byte[] rgb = ctx.Rgb;
            if (!object.ReferenceEquals(c.Leds, leds) || !object.ReferenceEquals(c.Mask, ctx.Mask))
            {
                c.Leds = leds; c.Mask = ctx.Mask;
                // from the first to the last LED the layer covers (its mask): a greeting on part
                // of a strip swept on past its end, out of sight, and came back late.
                // Where they spread at least a LED or a key column: the sweeps and the build-up grow with their ends
                EffectSupport.Extent(ctx, leds, false, out c.Min, out c.Max, EffectSupport.LedPitch(ctx.Zone, false));
                // the smooth build-up's front is about one and a half LEDs (key columns) wide: every LED comes on by
                // itself, and none of them jumps from dark to full within a single frame
                c.Soft = 1.5 / Math.Max(2, EffectSupport.AutoColumns(ctx.Zone, leds));
                // the front is measured in "along" - 0 at the first LED the
                // greeting runs over, 1 at the last -, and where the walls are the mask's that is the covered span, not the
                // zone's: the front stays one and a half LEDs wide when it is that much wider in "along" as the covered span
                // is narrower than all the LEDs'. It was 0.87 of a LED on a strip of 52 with LEDs 10 to 40 covered (1.47
                // without a mask): moments with no LED on its way up, the build-up ticking on LED by LED. An unmasked layer
                // and the deck (no mask) keep the very numbers they had
                double allMin, allMax;
                EffectSupport.Extent(leds, false, out allMin, out allMax);
                if (c.Max - c.Min < allMax - allMin) c.Soft *= (allMax - allMin) / (c.Max - c.Min);
                // no more segments than the zone has LEDs: a segment without a LED of its own is never seen
                // (the slider went to 52, one light bar's count, and a longer strip could not have one per LED) -
                // than the LEDs the layer covers, where it has a mask: 40 segments over 31 covered LEDs left
                // nine without one, and the build-up stood still in each. A single light keeps the count as asked: it is its
                // only LED either way, and the count sets how early in the build-up it comes on (at 1 / segments of it), as
                // it always did.
                int shown = leds.Length;
                if (ctx.Mask != null)
                {
                    shown = 0;
                    foreach (int i in ctx.Mask) if (i >= 0 && i < leds.Length) shown++;
                }
                c.Segments = leds.Length > 1 ? Math.Min(c.SegmentsAsked, shown) : c.SegmentsAsked;
            }
            double span = Math.Max(0.01, c.Max - c.Min);
            double pass = Pass / c.Speed, k2 = c.Sweeps * pass, k4 = k2 + pass;   // a pass; when the last one begins and ends
            double k5 = k4 + c.Hold, k6 = k5 + Off / c.Speed, total = k6 + c.Rest;
            double t = ctx.T;
            if (c.Loop) t -= Math.Floor(t / total) * total;
            // "along": 0 at the starting end, 1 at the far end
            int phase; double f;
            if (t < k2) { phase = 0; f = 0; }
            else if (t < k4) { phase = 3; f = (t - k2) / (k4 - k2); }
            else if (t < k5 || !c.Loop) { phase = 4; f = 1; }
            else if (t < k6) { phase = 5; f = (t - k5) / (k6 - k5); }
            else { phase = 6; f = 0; }
            // fill = how much of the strip is lit (0..1). With segments it is counted in segments, and the segment the
            // fill is passing through glows up with it. Smooth (segments 0): the front is a
            // soft edge that travels LED by LED - the user kept seeing "two LEDs at a time" with 12 segments, whatever
            // the frame rate and the speed were: 12 segments on 21 key columns (or the reference bar's 52 LEDs) IS two
            // (four) at a time.
            double fill = -1;
            switch (phase)
            {
                case 3: fill = f; break;
                case 4: fill = 1.0; break;
                case 5: fill = 1.0 - f; break;
            }
            double fillSeg = fill * c.Segments, front = fill * (1.0 + c.Soft);
            double headW = c.HeadW, tail = c.Trail;
            // The two sweeps are heads that keep travelling past the ends of the strip, each with its trail.
            // Before, a sweep existed only during its own phase: at the turn the trail of the outgoing head went
            // dark in one frame, at the end of the return the head AND its trail did (nine keys at once), and at the
            // start the head appeared on the first LEDs at full brightness. Now the outgoing head comes in from
            // outside the first LED and runs on past the last one while its trail fades where it is; the returning
            // head turns at the first LED the same way, and what is left of its trail fades under the third pass - whose
            // head is the front of the build-up: the same light, going on at the same pace.
            // any number of them: the first from outside, every next one back from the end the last one turned at
            bool sweeping = t < k2 + 1.5 * pass;   // after that nothing of the last sweep is left
            double halfKey = EffectSupport.HalfKey(ctx.Zone, false) / span, outside = EffectSupport.LineReach(headW, halfKey);
            bool building = phase == 3 && t < k4, far = c.Sweeps % 2 == 1;   // far: the last pass starts at the far end
            double front0 = c.Sweeps > 0 ? f : -outside + (1.0 + outside) * f;   // the last pass's head; with no pass before it comes in from outside
            int newest = Math.Min(c.Sweeps - 1, (int)Math.Floor(t / pass));
            for (int i = 0; i < leds.Length; i++)
            {
                // the key's area along the way (EffectSupport.LineOff): the sweeps light it while they touch it, the
                // build-up as its front comes to the first letter-wide part of it - a letter key's middle, as before
                double from = (leds[i].X - leds[i].Left - c.Min) / span, to = (leds[i].X + leds[i].Right - c.Min) / span;
                if (c.Left) { double f0 = from; from = 1.0 - to; to = 1.0 - f0; }
                double along = to - from > 2 * halfKey ? from + halfKey : 0.5 * (from + to);
                double k = 0;
                if (sweeping)
                {
                    // the sweeps whose light or trail can still be there: the newest and the two before it
                    for (int j = Math.Max(0, newest - 2); j <= newest; j++)
                    {
                        double gone = t / pass - j, head = j == 0 ? -outside + (1.0 + outside) * gone : j % 2 == 0 ? gone : 1.0 - gone;
                        double light = SweepLight(from, to, head, j % 2 == 0 ? 1 : -1, headW, tail, halfKey);
                        if (light > k) k = light;
                    }
                }
                if (fill >= 0)
                {
                    if (far) { double f1 = from; from = 1.0 - to; to = 1.0 - f1; along = 1.0 - along; }
                    double sweepK = k;
                    if (c.Segments < 1) k = ColorMath.Clamp01((front - along) / c.Soft);   // smooth: the soft front has reached this LED by that much
                    else
                    {
                        // a LED belongs to a segment by its position; the segment is as bright as the fill has advanced into it
                        double seg = Math.Min(c.Segments - 1, Math.Floor(along * c.Segments));
                        k = ColorMath.Clamp01(fillSeg - seg);
                    }
                    if (sweepK > k) k = sweepK;   // what is left of the return sweep's trail fades under the build-up
                    // the head of the third pass, as bright and as wide as it came back, and what it has passed stays lit
                    if (building) { double head = from <= front0 ? 1.0 : 1.0 - EffectSupport.LineOff(from, to, front0, headW, halfKey); if (head > k) k = head; }
                }
                ColorMath.Mix(rgb, i * 3, c.Bg, c.Color, k);
            }
        }

        /// <summary>
        /// The light of one sweeping head at a LED (0..1), whose area is from .. to along the strip: the bright core around the
        /// head and the trail behind it - from where the head left the area, a letter key's and a point's middle as before. dir =
        /// the way the head travels along the strip (+1 / -1).
        /// </summary>
        static double SweepLight(double from, double to, double head, int dir, double headW, double tail, double halfKey)
        {
            double k = 0, mid = 0.5 * (from + to), wide = Math.Max(0, 0.5 * (to - from) - halfKey);
            double d = (mid - head) * dir + wide;   // > 0: the head has not left it
            if (d <= 0) { k = 0.55 * Math.Exp(3.0 * d / tail); if (k < 0.004) k = 0; }
            double core = 1.0 - EffectSupport.LineOff(from, to, head, headW, halfKey);
            return core > k ? core : k;
        }
    }
}
