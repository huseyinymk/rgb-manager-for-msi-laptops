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
    /// A hand-made in-device program: you list the color steps (each a fade to the color over its seconds) and
    /// the wave block, exactly what a device with in-device programs stores in its memory and plays by itself - on a
    /// strip or a single light just as on a keyboard. Up to 16 steps; each step's seconds become the nearest whole
    /// number of program ticks (0.16 s: EffectSupport.Units), one at the least. The steps
    /// stay as typed (DeviceProgram.AsWritten): the rule that lengthens an effect's flash to reach its color does not
    /// re-time them, so a step of one tick moves a channel by at most 127 - on the device and in the preview alike.
    /// A fade that the device's whole changes a tick would end well off its color (more than a
    /// tenth of its change) is written as up to four steps that end on it, over the same ticks (EvenFades), as far as the
    /// 16 steps allow.
    /// Render() is the firmware simulation from HardwareEffectBase.
    /// Steps parameter: [ { "color": "#rrggbb", "seconds": 1.5 }, … ].
    /// Its pass - one run through the program (HardwareEffectBase.CycleSeconds) - is the
    /// user's own steps (IContentPass): a trigger's "once" plays all of them however long they last, where a
    /// program an effect makes counts only up to 30 s.
    /// </summary>
    public class HwProgramEffect : HardwareEffectBase, IContentPass, IUpgradesParams
    {
        static ParamSpec StepsSpec()
        {
            // what the device makes of a fade: whole changes a tick (EvenFades)
            ParamSpec s = ParamSpec.Steps("steps", "Steps", DeviceProgram.MaxSteps, "The LED fades to each color over its seconds, then begins again.").InGroup("Steps");
            s.Default = DefaultSteps();   // shared read-only default: editors always store a fresh list
            return s;
        }

        static readonly ParamSpec[] _params =
        {
            StepsSpec(),
            WaveRows.SpreadOrNone(),
            WaveRows.Way("out").When("axis", "x", "y", "xy"),
            WaveRows.CenterX(),
            WaveRows.CenterY(),
            WaveRows.Repeats(1.5, 20).When("axis", "x", "y", "xy")
        };

        public override string Id { get { return "hwProgram"; } }
        public override string Name { get { return "Custom program"; } }
        // no "survives closing the app": only a device that keeps its memory (LightCaps.PersistentTable)
        // does, and the page says so where it is true (DevicePage's H text)
        public override string Description { get { return "Your own color steps, played by the device itself."; } }
        public override ParamSpec[] Params { get { return _params; } }

        public void Upgrade(Dictionary<string, object> p)
        {
            int units = 0;
            foreach (ProgramStep s in ParseSteps(new EffectParams(p).List("steps"))) units += s.Duration;
            WaveRows.Upgrade(p, units);
        }

        /// <summary>The default step list (a two-color breathing) as JSON-shaped objects.</summary>
        public static List<object> DefaultSteps()
        {
            var l = new List<object>();
            l.Add(Step("#ff0000", 1.5)); l.Add(Step("#000000", 1.5)); l.Add(Step("#0040ff", 1.5)); l.Add(Step("#000000", 1.5));
            return l;
        }

        public static Dictionary<string, object> Step(string hex, double seconds)
        {
            var d = new Dictionary<string, object>();
            d["color"] = hex; d["seconds"] = seconds;
            return d;
        }

        /// <summary>Parses the step list; malformed entries are skipped, an empty result falls back to the default steps.</summary>
        public static List<ProgramStep> ParseSteps(List<object> items)
        {
            var steps = new List<ProgramStep>();
            if (items != null)
                foreach (object o in items)
                {
                    var d = o as Dictionary<string, object>;
                    if (d == null) continue;
                    object v;
                    int[] col = null; double secs = 1;
                    if (d.TryGetValue("color", out v)) col = EffectParams.ParseHex(v as string);
                    // read as a layer's numbers are (EffectParams.NumberOf): Convert.ToDouble took a
                    // thousands separator, and a step of "1,5" seconds played 15.04 s; text that is no number, or not finite,
                    // is the default second
                    if (d.TryGetValue("seconds", out v)) secs = EffectParams.NumberOf(v, 1);
                    if (col == null) continue;
                    if (secs < 0) secs = 0;
                    if (secs > DeviceProgram.MaxStepSeconds) secs = DeviceProgram.MaxStepSeconds;
                    steps.Add(new ProgramStep(col[0], col[1], col[2], EffectSupport.Units(secs)));
                    if (steps.Count >= DeviceProgram.MaxSteps) break;
                }
            if (steps.Count == 0) return ParseSteps(DefaultSteps());
            return steps;
        }

        /// <summary>
        /// How much of its change a fade may end off its color before EvenFades lays it out anew:
        /// a tenth. The device's rounding leaves a fade at most half a level a tick off - a few levels on a step of a second
        /// or two (the default steps' 1.5 s fades from black end 3 of 255 short), which the eye does not see and which the
        /// steps written as they are (AsWritten) keep; a slow fade can miss by far more - a quarter of its change from black
        /// to white over 30 s, all of it from 82 s on.
        /// </summary>
        const double MostMiss = 0.1;

        /// <summary>
        /// The steps, every fade that would end off its color by more than MostMiss of its change
        /// split into steps that end on it - as far as the program's steps (DeviceProgram.MaxSteps) allow, the fades that end
        /// farthest off first. The device changes a channel by the same whole number every tick of a step
        /// (DeviceProgram.Compile rounds it): a fade of 30 s from black to white moved 1 a tick and ended at 188, and one of
        /// 82 s or more moved 0 - the LED stayed black for the whole step (the editor takes up to 600 s).
        /// EffectSupport.AddExactFade lays such a fade out as up to four steps of whole changes that add up to the color,
        /// over the step's own ticks: the loop keeps its length, and a fade slower than a level a tick reaches its color
        /// early and holds it there (the device moves no slower). A fade faster than the device can move stays one step (a
        /// step of one tick from black to white ends at 127: the steps as written, AsWritten). The step's "from" is the
        /// step before it - the last one for the first (the loop starts on the last step's color).
        /// </summary>
        static List<ProgramStep> EvenFades(List<ProgramStep> steps)
        {
            int n = steps.Count;
            var pieces = new List<ProgramStep>[n];
            var miss = new double[n];
            var order = new List<int>(n);
            for (int i = 0; i < n; i++)
            {
                ProgramStep from = steps[(i + n - 1) % n], to = steps[i];
                int ticks = Math.Max(1, to.Duration / DeviceProgram.TickUnits);
                miss[i] = Miss(from, to, ticks);
                if (miss[i] <= MostMiss) continue;
                var laid = new DeviceProgram();
                EffectSupport.AddExactFade(laid, new int[] { from.R, from.G, from.B }, new int[] { to.R, to.G, to.B }, ticks);
                pieces[i] = laid.Steps;
                order.Add(i);
            }
            if (order.Count == 0) return steps;
            order.Sort(delegate(int a, int b) { int c = miss[b].CompareTo(miss[a]); return c != 0 ? c : a.CompareTo(b); });
            int room = DeviceProgram.MaxSteps - n;
            var split = new bool[n];
            foreach (int i in order)
            {
                int more = pieces[i].Count - 1;
                if (more > room) continue;
                split[i] = true; room -= more;
            }
            var result = new List<ProgramStep>(DeviceProgram.MaxSteps);
            for (int i = 0; i < n; i++)
            {
                if (split[i]) result.AddRange(pieces[i]);
                else result.Add(steps[i]);
            }
            return result;
        }

        /// <summary>
        /// How far a fade from one step's color to the next over `ticks` ticks ends off its color on
        /// the device, as a share of its change (the worst channel; 1 = it does not move at all): a channel changes by the
        /// same whole number a tick (the nearest to its share, as DeviceProgram.Compile rounds it). A level off counts as
        /// on it (the reach rule's "within one level", DeviceProgram.ReachTicks). 0 where it lands on it, and where the
        /// fade is faster than a channel moves (DeviceProgram.MaxTickChange a tick): no split reaches a color sooner than
        /// the device can.
        /// </summary>
        static double Miss(ProgramStep from, ProgramStep to, int ticks)
        {
            int[] a = { from.R, from.G, from.B }, b = { to.R, to.G, to.B };
            double worst = 0;
            for (int c = 0; c < 3; c++)
            {
                int d = b[c] - a[c];
                if (Math.Abs(d) > DeviceProgram.MaxTickChange * ticks) return 0;
                int perTick = (int)Math.Round(d / (double)ticks, MidpointRounding.AwayFromZero);
                int end = Math.Max(0, Math.Min(255, a[c] + perTick * ticks));
                int off = Math.Abs(end - b[c]);
                if (off > 1) worst = Math.Max(worst, off / (double)Math.Abs(d));   // (off > 1 needs a change: d is not 0)
            }
            return worst;
        }

        public override DeviceProgram Compile(EffectParams p, LedPoint[] leds, ZoneInfo zone, ProgramLimits limits)
        {
            var prog = new DeviceProgram();
            prog.AsWritten = true;   // the user's steps as typed: Compile gives no step ticks it was not given
            prog.Steps.AddRange(EvenFades(ParseSteps(p.List("steps"))));
            EffectSupport.StartFromLastStep(prog);
            WaveRows.Read(p, zone, prog.Wave, 1.5, "none");
            EffectSupport.FitProgram(prog);
            return prog;
        }
    }
}
