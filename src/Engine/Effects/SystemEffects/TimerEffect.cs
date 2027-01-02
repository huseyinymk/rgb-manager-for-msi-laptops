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
    /// A work-and-break timer on the LEDs: the LEDs of the layer fill over the work period (in its direction; or all of
    /// them grow brighter - GaugeDisplay), flash when it ends, then run the break period in the break color
    /// and start over. The timer runs on the layer clock — it starts when the layer is applied (Save) and restarts when
    /// the effect is re-applied. When the device plays it by itself (its program) every LED shows the phase colors in
    /// turn, with the alarms between them (Approximate).
    /// The fill went by the ZONE's positions until then: a single light (at the middle) was dark
    /// for the first half of every period, and a layer on a few keys at the right end filled only at its end.
    /// Its pass is the user's periods (IContentPass): a trigger's "once" and a sequence step of
    /// "one pass" play a work period and its break whole, not the 30 s an animation's pass counts at most.
    /// </summary>
    public class TimerEffect : EffectBase, IFrameRateHint, IBurstAnimation, IHardwareApproximation, IContentPass
    {
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Number("work", "Work minutes", 25, 1, 180, 1, "min", "Length of the work period.").InGroup("Motion"),
            ParamSpec.Number("rest", "Break minutes", 5, 0, 60, 1, "min", "Length of the break that follows (0 = none).").InGroup("Motion"),
            ParamSpec.Color("workColor", "Work color", "#ff5000", "Color of the filling bar during work.").InGroup("Colors"),
            ParamSpec.Color("restColor", "Break color", "#00c060", "Color during the break.").InGroup("Colors"),
            ParamSpec.Color("flashColor", "Alarm color", "#ffffff", "Color of the flashes when a period ends.").InGroup("Colors"),
            EffectSupport.Background("#000000", "Color of the part not yet reached."),
            // not "the keyboard": the timer runs on every zone; "the LEDs of the
            // layer", as its description says: "the zone" flashed only where the layer covered it
            ParamSpec.Number("flashSeconds", "Alarm length", 4, 0, 15, 0.5, "s", "How long the LEDs of the layer flash at the end of a period.").InGroup("Motion"),
            ParamSpec.Bool("countDown", "Count down", false, "Empty the bar instead of filling it.").InGroup("Shape").When("display", GaugeDisplay.Fill, GaugeDisplay.Wave, GaugeDisplay.Point, GaugeDisplay.Brightness),
            GaugeDisplay.DisplayParam(GaugeDisplay.Fill),   // (the number: the minutes left)
            GaugeDisplay.DirectionParam()
        };

        class Cfg : EffectConfig
        {
            public double Work, Rest, Flash; public int[] WorkC, RestC, FlashC, Bg; public bool Down; public GaugeLook Look;
        }

        public override string Id { get { return "timer"; } }
        // "Focus timer": POMODORO is a registered trademark (Francesco Cirillo); the id "timer" stays,
        // so saved designs keep working
        public override string Name { get { return "Focus timer"; } }
        public override string Category { get { return "System"; } }
        // "the LEDs of the layer": the fill runs across them
        public override string Description { get { return "Fills over a work period, flashes at the end and shows the break."; } }
        public override ParamSpec[] Params { get { return _params; } }
        public double MaxFps { get { return 8; } }
        public double BurstFps(EffectState state) { Cfg c = state != null ? state.Extra as Cfg : null; return c != null ? c.Look.Fps : 0; }

        /// <summary>
        /// The lengths of one pass in seconds - the work period, the break (0 = none) and each alarm - as Render,
        /// Approximate and CycleSeconds all read them. One reader for the three: Render took a work period
        /// down to 0.1 min where the program took 1 min (the spec's minimum), and the program never read the alarm's length.
        /// </summary>
        static void Lengths(EffectParams p, out double work, out double rest, out double flash)
        {
            work = Math.Max(1, p.Num("work", 25)) * 60;
            rest = Math.Max(0, p.Num("rest", 5)) * 60;
            flash = Math.Max(0, p.Num("flashSeconds", 4));
        }

        /// <summary>One pass as Render plays it: the work period, its alarm, the break and its alarm (no break: one alarm).</summary>
        static double PassOf(double work, double rest, double flash) { return work + flash + rest + (rest > 0 ? flash : 0); }

        /// <summary>
        /// One pass = one work period and one break with their alarms. Until now the timer had no pass, so a
        /// trigger that plays it "once" and a sequence step gave it the 5 s of an effect without one - not even the
        /// first minute of the work period; now "once" is one whole work period and break, the length the stream plays.
        /// Whole however long, as a content pass (IContentPass): 30 min 8 s at the defaults.
        /// </summary>
        public override double CycleSeconds(EffectParams p, ZoneInfo zone)
        {
            double work, rest, flash;
            Lengths(p, out work, out rest, out flash);
            return PassOf(work, rest, flash);
        }

        /// <summary>
        /// Ticks of a jump into a phase's color: the device moves a channel at most 127 a tick, so black to full takes
        /// two - to within one of full (2 x 127 = 254; the hold that follows aims at the same color and moves by 0).
        /// </summary>
        const int JumpTicks = 2;

        /// <summary>
        /// The longest loop a program can have, in ticks: 4095 = 655.2 s. Its total length is a 16-bit count of 10 ms units
        /// (DeviceProgram.MaxTotalUnits; DeviceProgram.Compile keeps a loop within DeviceProgram.MaxLoopUnits, whole ticks).
        /// </summary>
        const int MaxLoopTicks = DeviceProgram.MaxLoopUnits / DeviceProgram.TickUnits;

        /// <summary>
        /// The timer as the device plays it by itself (rewritten). Why it is built the way it is:
        ///  * a step fades to its color by a whole number per 160 ms tick (DeviceProgram.Delta, rounded), so a fade over
        ///    minutes moves by 0 a tick and never leaves the color it started from. The old program faded into each
        ///    phase over its whole length: the zone kept the alarm's white through the work period and the break alike
        ///    (after a short break, the color its fade had got to: cyan on the defaults' colors) - the phase colors
        ///    never showed. A phase is now a jump to its color (JumpTicks) and a hold at it: a step to the color the
        ///    zone already has moves by 0.
        ///  * one loop is at most 655 s (MaxLoopTicks), so a longer timer - the default 25 + 5 min - cannot play at its
        ///    real length, however many steps its periods were split into (every step is also at most 655 s, and the
        ///    loop's total is the limit). Up to 655 s every period plays at its real length, to the tick. Beyond it the
        ///    work period and the break shrink in proportion and the alarms keep their length: the old cap of 600 s per
        ///    phase, scaled down again by FitProgram, played the default's 25 : 5 as 7.3 : 3.6 min, a 2 : 1.
        ///  * the alarms honour flashSeconds, and the break has one too, as in Render. Render blinks the alarm color
        ///    and the background at 2 Hz; the device needs two ticks for a full swing, and 16 steps hold the two phases
        ///    (two steps each) and the alarms - so an alarm keeps its length and its blinks are fewer and slower: with a
        ///    break 6 halves per alarm (a 4 s alarm blinks 3 times instead of 8), without one up to 14. Every alarm ends
        ///    at the background, as Render's does - within the device's pace: a half of one tick moves a channel 127 at
        ///    most, so the 0.5 s alarm (three ticks: two on, one off) gets a second tick for its "off" from
        ///    DeviceProgram.Compile (it ended half-way to the background) and the loop is a tick
        ///    longer. An alarm shorter
        ///    than two ticks gets two (an "on" and an "off").
        ///  * a device with fewer steps (limits) gets fewer halves; where not even one blink is left beside the phases,
        ///    the alarms have no steps and their time stays in the phase before them (the loop keeps its length). The
        ///    engine would otherwise merge the 16 steps into a few fades to the colors the groups end at - every one
        ///    the alarm's background here: a zone dark from start to end. With a break, fewer than four steps cannot
        ///    show both phases at all (the engine merges the jumps and holds into slow fades); no device made so far has
        ///    fewer than 16.
        ///  * the fill's direction (countDown) cannot show here: the program plays one color on every LED (no wave),
        ///    and a bar that fills and one that empties hold the same phase color on average.
        /// </summary>
        public DeviceProgram Approximate(EffectParams p, LedPoint[] leds, ZoneInfo zone, ProgramLimits limits)
        {
            int[] w = p.Color("workColor", "#ff5000"), r = p.Color("restColor", "#00c060"), f = p.Color("flashColor", "#ffffff"), bg = p.Color("bg", "#000000");
            double work, rest, flash;
            Lengths(p, out work, out rest, out flash);
            double tick = DeviceProgram.TickSeconds;
            int phases = rest > 0 ? 2 : 1;
            int alarms = flash > 0 ? phases : 0;
            // an alarm to the nearest tick, at least an "on" and an "off" one. No cap of its own:
            // EffectParams.WithDefaults keeps flashSeconds within its range, a few dozen ticks of the loop's 4095.
            int flashT = alarms > 0 ? (int)Math.Max(2, Math.Round(flash / tick)) : 0;
            int room = MaxLoopTicks - alarms * flashT;   // what the loop leaves the two phases
            double workT = Math.Round(work / tick), restT = rest > 0 ? Math.Max(JumpTicks + 1, Math.Round(rest / tick)) : 0;
            if (workT + restT > room)
            {
                // longer than a loop can be: work and break shrink in proportion, the work period takes the rounding
                restT = rest > 0 ? Math.Min(room - (JumpTicks + 1), Math.Max(JumpTicks + 1, Math.Floor(restT * room / (workT + restT)))) : 0;
                workT = room - restT;
            }
            // the alarms share the steps the phases leave, an even number of halves each (so that each ends at the
            // background), each half two ticks or more where the alarm is long enough
            int halves = 0;
            if (alarms > 0)
            {
                int maxSteps = limits != null ? limits.MaxSteps : DeviceProgram.MaxSteps;
                int budget = (maxSteps - 2 * phases) / alarms / 2 * 2;
                halves = Math.Min(budget, Math.Max(2, flashT / 2 / 2 * 2));
                if (halves < 2)
                {
                    // no room for a blink: the alarms' ticks go to the phases they follow
                    halves = 0;
                    workT += flashT;
                    if (rest > 0) restT += flashT;
                }
            }
            var prog = new DeviceProgram();
            AddPhase(prog, w, (int)workT);
            AddAlarm(prog, f, bg, flashT, halves);
            if (rest > 0)
            {
                AddPhase(prog, r, (int)restT);
                AddAlarm(prog, f, bg, flashT, halves);
            }
            EffectSupport.StartFromLastStep(prog);   // the loop starts where it ends: at the last alarm's background (or the last phase's color)
            prog.Wave.Enabled = false;
            EffectSupport.FitProgram(prog);          // a net: the loop was planned within the limit
            return prog;
        }

        /// <summary>A phase of the program: a jump to its color, then a hold at it for the rest of the phase.</summary>
        static void AddPhase(DeviceProgram prog, int[] c, int ticks)
        {
            prog.Steps.Add(new ProgramStep(c[0], c[1], c[2], JumpTicks * DeviceProgram.TickUnits));
            prog.Steps.Add(new ProgramStep(c[0], c[1], c[2], Math.Max(1, ticks - JumpTicks) * DeviceProgram.TickUnits));
        }

        /// <summary>An alarm of the program: halves that blink between the alarm color and the background, the ticks shared out evenly.</summary>
        static void AddAlarm(DeviceProgram prog, int[] f, int[] bg, int ticks, int halves)
        {
            if (ticks <= 0 || halves <= 0) return;
            int each = ticks / halves, extra = ticks % halves;
            for (int i = 0; i < halves; i++)
            {
                int[] c = i % 2 == 0 ? f : bg;   // Render's alarm starts "on" and its last half is "off"
                prog.Steps.Add(new ProgramStep(c[0], c[1], c[2], (each + (i < extra ? 1 : 0)) * DeviceProgram.TickUnits));
            }
        }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg();
                EffectParams p = ctx.Params;
                Lengths(p, out c.Work, out c.Rest, out c.Flash);
                c.WorkC = p.Color("workColor", "#ff5000");
                c.RestC = p.Color("restColor", "#00c060");
                c.FlashC = p.Color("flashColor", "#ffffff");
                c.Bg = p.Color("bg", "#000000");
                c.Down = p.Bool("countDown", false);
                c.Look = new GaugeLook(p, _params, ctx.Zone);
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            double cycle = PassOf(c.Work, c.Rest, c.Flash);   // the pass CycleSeconds gives the triggers
            double t = ctx.T % cycle;   // never below 0: the layer clock starts at 0
            LedPoint[] leds = ctx.Leds;
            byte[] rgb = ctx.Rgb;
            int[] col; double progress; bool flash = false;
            if (t < c.Work) { col = c.WorkC; progress = t / c.Work; }
            else if (t < c.Work + c.Flash) { col = c.FlashC; progress = 1; flash = true; }
            else if (t < c.Work + c.Flash + c.Rest) { col = c.RestC; progress = (t - c.Work - c.Flash) / Math.Max(0.001, c.Rest); }
            else { col = c.FlashC; progress = 1; flash = true; }
            if (flash)
            {
                bool on = ((int)Math.Floor((t - Math.Floor(t)) * 4)) % 2 == 0;   // 2 Hz blink
                for (int i = 0; i < leds.Length; i++) ColorMath.Set(rgb, i * 3, on ? c.FlashC : c.Bg, 1.0);
                return;
            }
            // the period so far across the LEDs the layer covers (or as their brightness); counting down, what is left.
            // Each LED comes on at once when the period reaches its step, as the timer's LEDs always did
            // (a gradual step was a change of its look that nobody asked for)
            c.Look.Paint(ctx, c.Down ? 1.0 - progress : progress, Math.Ceiling((1.0 - progress) * (t < c.Work ? c.Work : c.Rest) / 60.0 - 1e-9), null, col, c.Bg, false);
        }
    }
}
