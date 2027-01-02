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
    /// A radar sweep: a bright line rotates around a centre point and leaves a glow that fades behind it, exactly
    /// like a radar screen. Distinct from Pinwheel (which colors the whole circle): here only a narrow beam is
    /// lit and everything behind it decays. Approximated in-device as a pulse travelling as a wave.
    /// </summary>
    public class RadarEffect : EffectBase, IHardwareApproximation, IOverKeys
    {
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Color("color", "Beam color", "#00ff64", "Color of the sweeping beam.").InGroup("Colors"),
            EffectSupport.Background("#001a08", "Color of the empty screen."),
            ParamSpec.Number("period", "Seconds per turn", 3.0, 0.3, 20, 0.1, "s", "Time for one full revolution.").InGroup("Motion"),
            ParamSpec.Number("beam", "Beam width", 18, 2, 120, 1, "°", "Angular width of the bright beam.").InGroup("Shape"),
            ParamSpec.Number("afterglow", "Afterglow", 120, 5, 350, 5, "°", "How far behind the beam the glow is still visible.").InGroup("Shape"),
            ParamSpec.Number("centerX", "Center X", 0.5, 0, 1, 0.01, "", "Horizontal center of the sweep.").InGroup("Shape"),
            ParamSpec.Number("centerY", "Center Y", 0.5, 0, 1, 0.01, "", "Vertical center of the sweep.").InGroup("Shape"),
            ParamSpec.Bool("reverse", "Reverse", false, "Sweep the other way.").InGroup("Motion").OnRow()
        };

        class Cfg : EffectConfig { public int[] Color, Bg, Diff; public double Period, Beam, After, Cx, Cy, Dir, Widen; }

        public override string Id { get { return "radar"; } }
        public override string Name { get { return "Radar"; } }
        public override string Description { get { return "A beam sweeps around the center and leaves a fading radar glow."; } }
        public override ParamSpec[] Params { get { return _params; } }

        public DeviceProgram Approximate(EffectParams p, LedPoint[] leds, ZoneInfo zone, ProgramLimits limits)
        {
            int[] col = p.Color("color", "#00ff64"), bg = p.Color("bg", "#001a08");
            double period = EffectSupport.Clamp(p.Num("period", 3.0), 0.3, 20);
            double beam = EffectSupport.Clamp(p.Num("beam", 18), 2, 120);
            var prog = new DeviceProgram();
            // The three steps (the beam comes up, its glow fades, the screen rests dark) make one
            // revolution: `period` seconds, as in Render, CycleSeconds and the "Seconds per turn" slider. The fade and
            // the rest were 0.45 of the period each on top of the beam, a turn of about period * (0.9 + beam / 360):
            // 2.72 s instead of 3 at the defaults, 3.52 s with a 120-degree beam, so the device's radar kept a speed
            // of its own. The beam keeps its share and the fade and the rest now halve what is left of the turn
            // (0.475 of the period each at the defaults, next to the old 0.45); the rest takes the tick rounding of
            // the other two, so the turn is the whole number of 160 ms ticks nearest to the period. Every step is at
            // least one tick: periods under 0.48 s still take 0.48 s on the device (its limit, not the effect's).
            int onUnits = EffectSupport.Units(period * beam / 360.0);
            int fadeUnits = EffectSupport.Units((period - onUnits * DeviceProgram.UnitSeconds) / 2);
            int restUnits = EffectSupport.Units(period - (onUnits + fadeUnits) * DeviceProgram.UnitSeconds);
            prog.Steps.Add(new ProgramStep(col[0], col[1], col[2], onUnits));
            prog.Steps.Add(new ProgramStep(bg[0], bg[1], bg[2], fadeUnits));
            prog.Steps.Add(new ProgramStep(bg[0], bg[1], bg[2], restUnits));
            EffectSupport.StartFromLastStep(prog);
            EffectSupport.WaveToward(prog.Wave, p.Bool("reverse", false) ? -1 : 1, 0, 1.0);
            EffectSupport.FitProgram(prog);
            return prog;
        }

        /// <summary>One revolution.</summary>
        public override double CycleSeconds(EffectParams p, ZoneInfo zone) { return EffectSupport.Clamp(p.Num("period", 3.0), 0.3, 20); }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg();
                EffectParams p = ctx.Params;
                c.Color = p.Color("color", "#00ff64");
                c.Bg = p.Color("bg", "#001a08");
                c.Period = EffectSupport.Clamp(p.Num("period", 3.0), 0.3, 20);
                c.Beam = p.Num("beam", 18);
                c.After = p.Num("afterglow", 120);
                c.Cx = EffectSupport.Clamp(p.Num("centerX", 0.5), 0, 1);
                c.Cy = EffectSupport.Clamp(p.Num("centerY", 0.5), 0, 1);
                c.Dir = p.Bool("reverse", false) ? -1 : 1;
                c.Diff = new int[] { c.Color[0] - c.Bg[0], c.Color[1] - c.Bg[1], c.Color[2] - c.Bg[2] };
                // x is widened so the sweep looks round: by 1.8, the value Pinwheel uses, tuned on the
                // reference keyboard (EffectSupport.TunedAspect: 2.94 times as wide as it is tall as its package then
                // measured it, 3.01 since its places follow the real keyboard, the anchor followed). It scales
                // with the zone's shape now (EffectSupport.ShapeScale): on a square grid the beam raced past the sides and
                // crept past the top and the bottom. That keyboard keeps its 1.8 exactly, a strip or a single light too -
                // their LEDs lie on one line, and their aspect says nothing about a shape. (the reason
                // given was "any widening gives the same angles" there - true only with the centre on that line;
                // "centerY" can move it off, and then the widening does change the angles, so today's 1.8 stays.)
                c.Widen = 1.8 * EffectSupport.ShapeScale(ctx.Zone);
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            LedPoint[] leds = ctx.Leds;
            byte[] rgb = ctx.Rgb;
            double sweep = (ctx.T / c.Period) * 360.0 * c.Dir;   // where the beam is
            double lead = Math.Max(4.0, 360.0 / c.Period * 0.06);   // the angle the beam covers in 60 ms: a LED glows up over that ahead of the beam
            for (int i = 0; i < leds.Length; i++)
            {
                double dx = (leds[i].X - c.Cx) * c.Widen;  // widen so the sweep looks round (see Widen)
                double dy = leds[i].Y - c.Cy;
                double ang = Math.Atan2(dy, dx) * 180.0 / Math.PI;
                // angle behind the beam, 0..360 (the beam has just passed a LED with a small value)
                // Reverse turns the whole difference around with the way the beam goes: its afterglow stays behind it.
                // The beam went on in its old way there, its glow running ahead of it.
                double behind = ((sweep - ang) * c.Dir) % 360.0;
                if (behind < 0) behind += 360.0;
                double k;
                if (behind <= c.Beam) k = 1.0;
                else if (behind <= c.Beam + c.After) { k = 1.0 - (behind - c.Beam) / c.After; k *= k; }   // radar glow decays fast at first
                else k = 0;
                // Just ahead of the beam a LED glows up over `lead`. The brighter of that ramp and the
                // afterglow: the sliders allow a beam and an afterglow of more than a full turn together (up to
                // 120 + 350 degrees), and then the glow still covered the LEDs just ahead of the beam, the ramp was
                // never reached and they jumped from what was left of the glow (0.10 at 120 + 350, nothing at 60 + 300)
                // straight to full as the beam arrived. When the glow ends before the ramp (every default-sized beam)
                // this is the ramp exactly as before.
                if (behind > 360.0 - lead) k = Math.Max(k, (behind - (360.0 - lead)) / lead);
                ColorMath.Blend(rgb, i * 3, c.Bg, c.Diff, k);
            }
        }
    }
}
