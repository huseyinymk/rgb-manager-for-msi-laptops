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

using System.Collections.Generic;
using RgbManagerForMsiLaptops.Core;

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>
    /// Color cycle: fade to each color in turn, optionally hold it. ONE effect for the app and the device: it is an
    /// in-device program, the device plays it by itself where it can, and Render() - the firmware simulation of
    /// HardwareEffectBase - is what the app streams in Software mode, so both look the same. The six colors of the default list ARE the hue circle:
    /// between two neighbours of it a straight fade is exactly the walk around the circle. A program has 16 steps,
    /// so without hold up to 16 colors fit, with hold up to 8 (extra colors are dropped).
    /// </summary>
    public class ColorCycleEffect : HardwareEffectBase
    {
        const double DefaultFade = 1.6;   // six colors: one loop in 9.6 s

        static readonly ParamSpec[] _params =
        {
            ParamSpec.Colors("colors", "Colors", EffectSupport.RainbowSix, "Colors the effect fades through in turn (max 16, or 8 when a hold time is set).").InGroup("Colors"),
            ParamSpec.Number("fadeSeconds", "Fade time", DefaultFade, 0.16, 60, 0.01, "s", "Time of each fade from one color to the next.").InGroup("Motion"),
            ParamSpec.Number("holdSeconds", "Hold time", 0, 0, 60, 0.01, "s", "Time each color is held before the next fade (0 = no hold).").InGroup("Motion")
        };

        public override string Id { get { return "colorCycle"; } }
        public override string Name { get { return "Color cycle"; } }
        public override string Category { get { return "Animated"; } }
        // "a zone with in-device programs" and no "(also with the app closed)", as Breathing's
        public override string Description { get { return "The whole zone fades through your colors in turn."; } }
        public override ParamSpec[] Params { get { return _params; } }

        public override DeviceProgram Compile(EffectParams p, LedPoint[] leds, ZoneInfo zone, ProgramLimits limits)
        {
            double fade = EffectSupport.Clamp(p.Num("fadeSeconds", DefaultFade), 0.16, 60);
            double hold = EffectSupport.Clamp(p.Num("holdSeconds", 0), 0, 60);
            bool useHold = hold > 0.0005;
            int perColor = useHold ? 2 : 1;
            List<int[]> colors = EffectSupport.Take(p.Colors("colors", EffectSupport.RainbowSix), DeviceProgram.MaxSteps / perColor);

            var prog = new DeviceProgram();
            int[] last = colors[colors.Count - 1];
            prog.StartR = EffectSupport.ClampByte(last[0]); prog.StartG = EffectSupport.ClampByte(last[1]); prog.StartB = EffectSupport.ClampByte(last[2]);
            int fadeUnits = EffectSupport.Units(fade), holdUnits = EffectSupport.Units(hold);
            foreach (int[] c in colors)
            {
                prog.Steps.Add(new ProgramStep(c[0], c[1], c[2], fadeUnits));
                if (useHold) prog.Steps.Add(new ProgramStep(c[0], c[1], c[2], holdUnits));
            }
            prog.Wave.Enabled = false;
            EffectSupport.FitProgram(prog);
            return prog;
        }
    }
}
