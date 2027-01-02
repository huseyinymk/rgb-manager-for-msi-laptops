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
    /// Device-side wave (an in-device program with the wave block): the color cycle is phase-shifted per LED by its
    /// distance from the center. Up to 16 colors. Render() is the firmware simulation from HardwareEffectBase.
    /// </summary>
    public class HwWaveEffect : HardwareEffectBase, IUpgradesParams
    {
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Colors("colors", "Colors", EffectSupport.RainbowSix, "Colors of the wave in order (max 16).").InGroup("Colors"),
            ParamSpec.Number("fadeSeconds", "Fade time", 1.5, 0.16, 60, 0.01, "s", "Time of each fade from one color to the next.").InGroup("Motion"),
            WaveRows.Spread("x"),
            WaveRows.Way("out"),
            WaveRows.CenterX(),
            WaveRows.CenterY(),
            WaveRows.Repeats(1.5, 20)
        };

        public override string Id { get { return "hwWave"; } }
        public override string Name { get { return "Wave"; } }
        // "where it has in-device programs" and no "survives reboots": that is only true of a device
        // that keeps its memory (LightCaps.PersistentTable), which the page tells where it is so (DevicePage's H text)
        public override string Description { get { return "A color wave spreading from a center."; } }
        public override ParamSpec[] Params { get { return _params; } }

        public void Upgrade(Dictionary<string, object> p)
        {
            var old = new EffectParams(p);
            WaveRows.Upgrade(p, EffectSupport.Units(old.Num("fadeSeconds", 1.5)) * EffectSupport.Take(old.Colors("colors", EffectSupport.RainbowSix), DeviceProgram.MaxSteps).Count);
        }

        public override DeviceProgram Compile(EffectParams p, LedPoint[] leds, ZoneInfo zone, ProgramLimits limits)
        {
            double fade = EffectSupport.Clamp(p.Num("fadeSeconds", 1.5), 0.16, 60);
            List<int[]> colors = EffectSupport.Take(p.Colors("colors", EffectSupport.RainbowSix), DeviceProgram.MaxSteps);

            var prog = new DeviceProgram();
            int[] last = colors[colors.Count - 1];
            prog.StartR = EffectSupport.ClampByte(last[0]); prog.StartG = EffectSupport.ClampByte(last[1]); prog.StartB = EffectSupport.ClampByte(last[2]);
            int fadeUnits = EffectSupport.Units(fade);
            foreach (int[] c in colors) prog.Steps.Add(new ProgramStep(c[0], c[1], c[2], fadeUnits));

            WaveRows.Read(p, zone, prog.Wave, 1.5, "x");
            EffectSupport.FitProgram(prog);
            return prog;
        }
    }
}
