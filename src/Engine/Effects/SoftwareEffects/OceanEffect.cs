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
    /// Rolling sea: a deep-water color with lighter foam crests that scroll across the zone, plus a slow swell
    /// that lifts the whole surface. Approximated in-device as a wave between the deep and the foam color.
    /// </summary>
    public class OceanEffect : EffectBase, IHardwareApproximation
    {
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Color("deep", "Deep water", "#00204a", "Color of the troughs between the crests.").InGroup("Colors"),
            ParamSpec.Color("foam", "Foam / crest", "#30d0ff", "Color of the bright wave crests.").InGroup("Colors"),
            EffectSupport.Speed(1.0, "How fast the waves roll."),
            ParamSpec.Number("waves", "Wave count", 2.0, 0.5, 8, 0.1, "", "How many crests are on the device at once.").InGroup("Shape"),
            ParamSpec.Number("sharpness", "Crest sharpness", 2.2, 1, 6, 0.1, "×", "Higher = thin bright crests, lower = broad swells.").InGroup("Shape"),
            ParamSpec.Bool("reverse", "Reverse", false, "Run the other way.").InGroup("Motion").OnRow(),
            EffectSupport.Axis("x")
        };

        class Cfg : EffectConfig { public int[] Deep, Foam, Diff; public double Speed, Waves, Sharp; public bool Vertical, Reverse; }

        public override string Id { get { return "ocean"; } }
        public override string Name { get { return "Ocean"; } }
        public override string Description { get { return "Deep-blue water with bright foam crests rolling across the device."; } }
        public override ParamSpec[] Params { get { return _params; } }

        /// <summary>
        /// The sea is the same again when the swell (0.6 a second of the effect's time) and
        /// the crests have both come round: after 10π of it, three swells and ten crests - 31.4 s at speed 1.
        /// </summary>
        public override double CycleSeconds(EffectParams p, ZoneInfo zone) { return 10 * Math.PI / p.Num("speed", 1.0); }

        public DeviceProgram Approximate(EffectParams p, LedPoint[] leds, ZoneInfo zone, ProgramLimits limits)
        {
            int[] deep = p.Color("deep", "#00204a"), foam = p.Color("foam", "#30d0ff");
            double speed = p.Num("speed", 1.0);
            double waves = Math.Max(0.5, p.Num("waves", 2.0));
            var prog = new DeviceProgram();
            int rise = EffectSupport.Units(0.6 / speed), fall = EffectSupport.Units(1.4 / speed);
            prog.Steps.Add(new ProgramStep(foam[0], foam[1], foam[2], rise));
            prog.Steps.Add(new ProgramStep(deep[0], deep[1], deep[2], fall));
            EffectSupport.StartFromLastStep(prog);
            bool vertical = p.Enum("axis", "x", EffectSupport.AxisOptions) == "y";
            int way = p.Bool("reverse", false) ? -1 : 1;
            EffectSupport.WaveToward(prog.Wave, vertical ? 0 : way, vertical ? way : 0, waves);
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
                c.Deep = p.Color("deep", "#00204a");
                c.Foam = p.Color("foam", "#30d0ff");
                c.Speed = p.Num("speed", 1.0);
                c.Waves = Math.Max(0.5, p.Num("waves", 2.0));
                c.Sharp = Math.Max(1, p.Num("sharpness", 2.2));
                c.Vertical = p.Enum("axis", "x", EffectSupport.AxisOptions) == "y";
                c.Reverse = p.Bool("reverse", false);
                c.Diff = Diff(c.Foam, c.Deep);   // hoisted out of the per-key loop
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            // a strip's LEDs by their place along it, as the effects that draw along a line read
            // them (SceneKit.SceneLeds): the crests roll along the strip. Read by their x, an upright strip saw
            // one wave height for all of them, shaded only by the crest's slant (its "cross" term): nearly one color
            LedPoint[] leds = SceneKit.SceneLeds(ctx);
            byte[] rgb = ctx.Rgb;
            double t = ctx.T * c.Speed;
            for (int i = 0; i < leds.Length; i++)
            {
                double u = c.Vertical ? leds[i].Y : leds[i].X;
                if (c.Reverse) u = 1 - u;
                double cross = c.Vertical ? leds[i].X : leds[i].Y;
                double swell = 0.15 * Math.Sin(u * Math.PI * 2 * 0.5 + t * 0.6);
                double wave = 0.5 + 0.5 * Math.Sin((u + swell) * Math.PI * 2 * c.Waves - t * 2.0 + cross * 0.6);
                double crest = Math.Pow(wave, c.Sharp);
                ColorMath.Blend(rgb, i * 3, c.Deep, c.Diff, crest);
            }
        }

        static int[] Diff(int[] a, int[] b) { return new int[] { a[0] - b[0], a[1] - b[1], a[2] - b[2] }; }
    }
}
