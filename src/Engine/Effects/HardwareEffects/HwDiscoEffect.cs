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
    /// Device-side "disco": a fast loop through many vivid colors combined with a wave that
    /// repeats them many times across the zone, so neighbouring LEDs sit at different phases of the loop and every LED seems to change color on
    /// its own. An in-device program (LightCaps.DevicePrograms): the device plays it on every LED of the zone.
    /// Render() is the firmware simulation. The texts do not promise that it
    /// outlasts the app - only a device that keeps its memory
    /// (LightCaps.PersistentTable) does that, and the page says so where it is true (DevicePage's H text).
    /// </summary>
    public class HwDiscoEffect : HardwareEffectBase, IUpgradesParams
    {
        // vivid hues in a scrambled order so consecutive keys never show neighbouring hues
        static readonly string[] DefaultColors = { "#ff0000", "#00c8ff", "#ffe000", "#c000ff", "#00ff40", "#ff0090", "#0040ff", "#ff7000", "#00ffd0", "#ff00ff", "#80ff00", "#ffffff" };

        static readonly ParamSpec[] _params =
        {
            ParamSpec.Colors("colors", "Colors", DefaultColors, "Colors of the loop (max 16). A scrambled order looks more random.").InGroup("Colors"),
            // "one program tick": 0.16 s is the tick of the engine's program model
            // (DeviceProgram.TickSeconds), not a fact of every device
            ParamSpec.Number("stepSeconds", "Step time", 0.3, 0.16, 5, 0.01, "s", "Time of each fade from one color to the next (0.16 s = one program tick).").InGroup("Motion"),
            // LEDs, not keys: the disco plays on every zone that takes in-device programs
            WaveRows.Spread("xy"),
            WaveRows.CenterX(),
            WaveRows.CenterY(),
            WaveRows.Repeats(50, 120)
        };

        public override string Id { get { return "hwDisco"; } }
        public override string Name { get { return "Disco"; } }
        // no "survives closing the app" (see the summary)
        public override string Description { get { return "Every LED flashes through vivid colors at its own moment."; } }
        public override ParamSpec[] Params { get { return _params; } }

        public void Upgrade(Dictionary<string, object> p)
        {
            var old = new EffectParams(p);
            WaveRows.Upgrade(p, EffectSupport.Units(old.Num("stepSeconds", 0.3)) * EffectSupport.Take(old.Colors("colors", DefaultColors), DeviceProgram.MaxSteps).Count);
            p.Remove("direction");
        }

        public override DeviceProgram Compile(EffectParams p, LedPoint[] leds, ZoneInfo zone, ProgramLimits limits)
        {
            double step = EffectSupport.Clamp(p.Num("stepSeconds", 0.3), 0.16, 5);
            List<int[]> colors = EffectSupport.Take(p.Colors("colors", DefaultColors), DeviceProgram.MaxSteps);

            var prog = new DeviceProgram();
            int units = EffectSupport.Units(step);
            foreach (int[] c in colors) prog.Steps.Add(new ProgramStep(c[0], c[1], c[2], units));
            EffectSupport.StartFromLastStep(prog);

            WaveRows.Read(p, zone, prog.Wave, 50, "xy");
            EffectSupport.FitProgram(prog);
            return prog;
        }
    }
}
