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
    /// The welcome sweep that used to be hard-wired as the start-up animation, now an ordinary effect: one bright
    /// band with a soft halo runs from the left edge to the right edge, then the zone stays dark for a while
    /// before the next pass. The built-in profiles' start-up trigger plays it in the designs of the standard zones
    /// "keyboard" and "bar" (DefaultProfile.Build; a strip or a matrix shows the bar's).
    ///
    /// In-device version (Approximate: what a device plays from its own memory - Hardware mode, the screen-off
    /// standby, the lights kept after the app; verified on the reference machine's light bar): a program of a dark
    /// hold, a short pulse and a dark tail, with a wave toward the right edge that needs one pass of the loop to cross the
    /// zone: LEDs far from its center run ahead, so the pulse shows up at the left end first and travels right. The loop is
    /// the pass and the pause after it, as far as the device's waves reach (ProgramLimits.LongestLoop). The pause
    /// could not be set there: the longest wavelength was taken for a share of the loop, so the loop was always 19.25 passes.
    /// </summary>
    public class WelcomeSweepEffect : EffectBase, IHardwareApproximation
    {
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Color("color", "Color", "#ffc400", "Color of the band.").InGroup("Colors"),
            ParamSpec.Number("pass", "Pass time", 2.08, 0.5, 10, 0.01, "s", "Seconds the band needs from the left edge to the right edge.").InGroup("Motion"),
            // what the delay is for, without one laptop's zones ("the keyboard", "the bar")
            ParamSpec.Number("delay", "Start delay", 0, 0, 5, 0.05, "s", "Dark time before the first pass.").InGroup("Motion"),
            ParamSpec.Number("gap", "Pause between passes", 40, 0, 120, 0.5, "s", "Dark time after a pass.").InGroup("Motion"),
            ParamSpec.Number("width", "Band width", 0.055, 0.02, 0.3, 0.005, "", "Half-width of the bright core (the halo is three times wider).").InGroup("Shape")
        };

        class Cfg : EffectConfig { public int[] Color; public double Pass, Delay, Gap, Width; }

        public override string Id { get { return "welcomeSweep"; } }
        public override string Name { get { return "Welcome sweep"; } }
        public override string Description { get { return "One bright band sweeps from left to right, then the device rests in the dark until the next pass."; } }
        public override ParamSpec[] Params { get { return _params; } }

        /// <summary>Band level at a LED for t seconds into the pass (0 = the band enters on the left, pass = it has left on the right). halfKey: EffectSupport.HalfKey.</summary>
        static double Band(LedPoint led, double t, double pass, double width, double halfKey)
        {
            // the band starts and ends outside the zone WITH its halo (3.1 band widths): with the default width that
            // is the -0.18 .. 1.18 the timing was tuned for; a wider band used to come up already over the first LEDs
            // and was cut off over the last ones when the pass ended
            double reach = Math.Max(0.18, width * 3.1);
            double xc = -reach + (1.0 + 2.0 * reach) * (t / pass);
            double core = Math.Max(0, 1.0 - EffectSupport.LineOff(led, false, xc, width, halfKey));
            double halo = 0.6 * Math.Max(0, 1.0 - EffectSupport.LineOff(led, false, xc, width * 3.1, halfKey));
            return Math.Max(core, halo);
        }

        public DeviceProgram Approximate(EffectParams p, LedPoint[] leds, ZoneInfo zone, ProgramLimits limits)
        {
            int[] col = p.Color("color", "#ffc400");
            double pass = EffectSupport.Clamp(p.Num("pass", 2.08), 0.5, 10);
            double hold = pass + 0.12;                       // the far end runs ahead by one pass: the pulse shows there first
            double pulse = 0.32;
            double loop = Math.Min((limits ?? ProgramLimits.Model).LongestLoop(pass) * DeviceProgram.UnitSeconds, Math.Max(pass + EffectSupport.Clamp(p.Num("gap", 40), 0, 120), hold + 3 * pulse));
            var prog = new DeviceProgram();
            prog.Steps.Add(new ProgramStep(0, 0, 0, EffectSupport.Units(hold)));
            prog.Steps.Add(new ProgramStep(col[0], col[1], col[2], EffectSupport.Units(pulse)));
            prog.Steps.Add(new ProgramStep(0, 0, 0, EffectSupport.Units(pulse)));
            prog.Steps.Add(new ProgramStep(0, 0, 0, EffectSupport.Units(loop - hold - 2 * pulse)));
            prog.StartR = 0; prog.StartG = 0; prog.StartB = 0;
            WaveSettings w = prog.Wave;
            w.Enabled = true; w.AxisX = true; w.AxisY = false; w.Outward = false;
            w.OriginX = 1.0; w.OriginY = 0.5;                // toward the right edge: the pulse travels left → right
            int units = 0;
            foreach (ProgramStep s in prog.Steps) units += s.Duration;
            w.Repeats = pass / (units * DeviceProgram.UnitSeconds);   // the zone's width is one pass of the loop
            EffectSupport.FitProgram(prog);
            return prog;
        }

        /// <summary>One pass: the start delay plus the band's travel (a trigger playing it "N times" restarts it after each).</summary>
        public override double CycleSeconds(EffectParams p, ZoneInfo zone)
        {
            return EffectSupport.Clamp(p.Num("delay", 0), 0, 5) + EffectSupport.Clamp(p.Num("pass", 2.08), 0.5, 10);
        }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg();
                EffectParams p = ctx.Params;
                c.Color = p.Color("color", "#ffc400");
                c.Pass = p.Num("pass", 2.08);
                c.Delay = p.Num("delay", 0);
                c.Gap = p.Num("gap", 40);
                c.Width = p.Num("width", 0.055);
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            LedPoint[] leds = SceneKit.SceneLeds(ctx);   // a strip's LEDs by their place along it, as the scene effects read them: an upright strip showed one color, a ring two mirrored halves
            byte[] rgb = ctx.Rgb;
            Array.Clear(rgb, 0, leds.Length * 3);
            double t = ctx.T - c.Delay;
            if (t < 0) return;
            double cycle = c.Pass + c.Gap;
            double u = cycle > 0 ? t % cycle : t;
            if (u > c.Pass + 0.3) return;                     // the band has left; dark until the next pass
            double halfKey = EffectSupport.HalfKey(ctx.Zone, false);
            for (int i = 0; i < leds.Length; i++)
            {
                double k = Band(leds[i], u, c.Pass, c.Width, halfKey);
                if (k <= 0) continue;
                int o = i * 3;
                rgb[o] = (byte)(c.Color[0] * k); rgb[o + 1] = (byte)(c.Color[1] * k); rgb[o + 2] = (byte)(c.Color[2] * k);
            }
        }
    }
}
