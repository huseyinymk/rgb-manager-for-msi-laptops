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
    /// Breathing: per color fade in, hold, fade out to the minimum level, rest. ONE effect for the app and the device: it
    /// is an in-device program (DeviceProgram), the device plays it by itself where it can, and Render() - the firmware
    /// simulation of HardwareEffectBase - is what the app streams in Software mode, so both look the same.
    /// The soft curve: a program knows straight fades only, so an eased fade is written as up to FOUR straight
    /// pieces through the points of the cosine (at most 4 % of the full level away from it). The 16 steps of a program are
    /// shared: a color costs two fades plus its holds, the colors come first (8 without holds, 5 with one of them, 4
    /// with both; the list stops at 8) and the pieces get what is left - without holds one or two colors get four per
    /// fade, three or four colors two, five colors and more one (and never more pieces than the fade has ticks).
    /// </summary>
    public class BreathingEffect : HardwareEffectBase
    {
        const double DefaultFade = 1.28;   // eight ticks: a breath, two fades, takes 2.56 s
        const double DefaultMinLevel = 0.06;
        static readonly string[] DefaultColors = { "#00a0ff", "#a000ff" };
        const int MaxPieces = 4;

        static readonly ParamSpec[] _params =
        {
            // the counts Compile keeps (DeviceProgram.MaxSteps / (2 + holds)): it said "4 with both hold
            // times" and nothing of one, which keeps 5 - a sixth to eighth color was left out without a word
            ParamSpec.Colors("colors", "Colors", DefaultColors, "One color per breath, in turn.").InGroup("Colors").UpTo(DeviceProgram.MaxSteps / 2),
            ParamSpec.Number("fadeSeconds", "Fade time", DefaultFade, 0.16, 60, 0.01, "s", "Time of the fade in and of the fade out.").InGroup("Motion"),
            ParamSpec.Number("holdSeconds", "Hold at peak", 0, 0, 60, 0.01, "s", "Time the color is held at full brightness (0 = none).").InGroup("Motion"),
            ParamSpec.Number("darkSeconds", "Hold at the bottom", 0, 0, 60, 0.01, "s", "Time the light rests at its lowest level between two breaths (0 = none).").InGroup("Motion"),
            ParamSpec.Number("minLevel", "Minimum level", DefaultMinLevel, 0, 0.5, 0.01, "", "Brightness at the bottom of the breath (0 = fully dark).").InGroup("Shape"),
            ParamSpec.Bool("smooth", "Soft curve", true, "Eases the fades like a breath.").InGroup("Shape")
        };

        public override string Id { get { return "breathing"; } }
        public override string Name { get { return "Breathing"; } }
        public override string Category { get { return "Animated"; } }
        // "a zone with in-device programs" and no "(also with the app closed)": not every device plays
        // programs, and only one that keeps its memory (LightCaps.PersistentTable) outlasts the app (DevicePage's H text)
        public override string Description { get { return "The whole zone fades in and out, in a new color with every breath."; } }
        public override ParamSpec[] Params { get { return _params; } }

        // One pass is the whole program (HardwareEffectBase.CycleSeconds): every color breathes once.
        // It was one breath, but a trigger starts every pass from T = 0, so "N times" breathed the first color N times -
        // and the fitted program of long times is shorter than their raw sum.

        public override DeviceProgram Compile(EffectParams p, LedPoint[] leds, ZoneInfo zone, ProgramLimits limits)
        {
            double fade = EffectSupport.Clamp(p.Num("fadeSeconds", DefaultFade), 0.16, 60);
            double hold = EffectSupport.Clamp(p.Num("holdSeconds", 0), 0, 60);
            double dark = EffectSupport.Clamp(p.Num("darkSeconds", 0), 0, 60);
            double minLevel = p.Num("minLevel", DefaultMinLevel);
            bool useHold = hold > 0.0005, useDark = dark > 0.0005;
            int holds = (useHold ? 1 : 0) + (useDark ? 1 : 0);
            List<int[]> colors = EffectSupport.Take(p.Colors("colors", DefaultColors), DeviceProgram.MaxSteps / (2 + holds));

            int fadeUnits = EffectSupport.Units(fade), holdUnits = EffectSupport.Units(hold), darkUnits = EffectSupport.Units(dark);
            int fadeTicks = Math.Max(1, fadeUnits / DeviceProgram.TickUnits);
            int pieces = 1;
            if (p.Bool("smooth", true))
            {
                int room = DeviceProgram.MaxSteps / colors.Count - holds;   // the steps one color may spend on its two fades
                pieces = Math.Max(1, Math.Min(MaxPieces, Math.Min(room / 2, fadeTicks)));   // a piece is at least one tick long
            }

            var prog = new DeviceProgram();
            foreach (int[] c in colors)
            {
                int[] low = EffectSupport.Scaled(c, minLevel);
                AddFade(prog, low, c, fadeTicks, pieces);
                if (useHold) prog.Steps.Add(new ProgramStep(c[0], c[1], c[2], holdUnits));
                AddFade(prog, c, low, fadeTicks, pieces);
                if (useDark) prog.Steps.Add(new ProgramStep(low[0], low[1], low[2], darkUnits));
            }
            EffectSupport.StartFromLastStep(prog);   // the loop begins at the bottom of the last color
            prog.Wave.Enabled = false;
            EffectSupport.FitProgram(prog);
            return prog;
        }

        /// <summary>
        /// One fade from a to b over ticks: one straight step, or `pieces` steps through the points of the cosine
        /// ease (0.5 - 0.5 cos) at their whole-tick times - straight lines between them, which is what the device draws.
        /// </summary>
        static void AddFade(DeviceProgram prog, int[] a, int[] b, int ticks, int pieces)
        {
            int done = 0;
            for (int j = 1; j <= pieces; j++)
            {
                int upTo = j == pieces ? ticks : (int)Math.Round(j * ticks / (double)pieces);
                if (upTo <= done) continue;
                double k = 0.5 - 0.5 * Math.Cos(Math.PI * upTo / ticks);
                if (j == pieces) k = 1.0;
                prog.Steps.Add(new ProgramStep(
                    (int)Math.Round(a[0] + (b[0] - a[0]) * k), (int)Math.Round(a[1] + (b[1] - a[1]) * k), (int)Math.Round(a[2] + (b[2] - a[2]) * k),
                    (upTo - done) * DeviceProgram.TickUnits));
                done = upTo;
            }
        }
    }
}
