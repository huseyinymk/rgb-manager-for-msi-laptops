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
    /// Oscilloscope: a sine curve is drawn across the zone and scrolls sideways, lighting only the LEDs the line
    /// actually passes through — so on a keyboard or a matrix you see a wave shape travelling through the rows, not a
    /// color gradient. Distinct from Rainbow wave and Gradient scroll, which color every LED by its position: here
    /// most of the zone stays dark and the curve is a thin, moving trace.
    /// </summary>
    public class SineWaveEffect : EffectBase, IHardwareApproximation, IOverKeys
    {
        static readonly string[] DefaultColors = { "#00ff9b", "#00c8ff" };
        static readonly string[] Shapes = { "sine", "triangle", "square", "saw" };
        static readonly string[] ShapeLabels = { "Sine", "Triangle", "Square", "Sawtooth" };

        static readonly ParamSpec[] _params =
        {
            ParamSpec.Colors("colors", "Trace colors", DefaultColors, "The trace runs through these colors.").InGroup("Colors"),
            EffectSupport.Background("#020608", "Color of the screen behind the trace."),
            EffectSupport.Speed(1.0, "How fast the trace scrolls."),
            ParamSpec.Enum("shape", "Wave", "sine", Shapes, ShapeLabels, "The shape of the wave the trace draws.").InGroup("Shape"),
            ParamSpec.Number("cycles", "Cycles", 1.5, 0.25, 8, 0.25, "", "How many full waves fit across the device.").InGroup("Shape"),
            ParamSpec.Number("amplitude", "Amplitude", 0.8, 0.1, 1, 0.05, "", "Height of the wave (1 = edge to edge).").InGroup("Shape"),
            // rows of LEDs, a key row only on a keyboard (EffectSupport.KeyPitch): the trace runs on every zone
            ParamSpec.Number("thickness", "Thickness", 1.0, 0.3, 4, 0.1, "", "How thick the trace is, in rows of LEDs (a key row on a keyboard).").InGroup("Shape"),
            ParamSpec.Number("glow", "Afterglow", 0.35, 0, 1, 0.05, "", "Phosphor glow left around the trace.").InGroup("Colors"),
            ParamSpec.Bool("reverse", "Reverse", false, "Scroll the other way.").InGroup("Motion").OnRow()
        };

        class Cfg : EffectConfig
        {
            public List<int[]> Colors; public int[] Bg;
            public double Speed, Cycles, Amp, Thick, Glow, Dir, Aspect; public int Shape;
            public byte[] Tmp = new byte[3];
        }

        public override string Id { get { return "sinewave"; } }
        public override string Name { get { return "Oscilloscope"; } }
        public override string Description { get { return "A trace scrolls across the device as on an oscilloscope's screen, lighting only the LEDs it crosses."; } }
        public override ParamSpec[] Params { get { return _params; } }

        /// <summary>
        /// The trace has scrolled by one sine period: its phase grows by 2 × speed a second
        /// (Render), so the picture is the same again every 0.5 / speed s, whatever the other settings are. The phosphor
        /// (SlewLimit) starts afresh with a new pass, as it does whenever the layer starts.
        /// </summary>
        public override double CycleSeconds(EffectParams p, ZoneInfo zone) { return 0.5 / p.Num("speed", 1.0); }

        /// <summary>
        /// In-device version: the trace colors sweeping past, with dark gaps where the curve is elsewhere.
        /// At the stream's pace: the trace crosses a LED of the middle row twice a sine period (0.5 / speed s), so
        /// every crossing is a flash of the next trace color and its dark gap (0.25 / speed s, lit 44 % of it), and the
        /// wave lays the crossings across the zone as the sine does (two for each of its cycles). A flash was 1.6 / speed
        /// s apart and the pattern crossed the zone 3.2 times slower than the stream. What the device cannot follow: a
        /// flash and its gap each take the ticks their swing needs (DeviceProgram.ReachTicks), so from a speed of about
        /// 0.4 the flashes come at the device's own pace (0.64 s apart for a full swing); and every LED shows every trace
        /// color in turn, where Render colors each LED by its place along the trace - one program plays at every LED.
        /// </summary>
        public DeviceProgram Approximate(EffectParams p, LedPoint[] leds, ZoneInfo zone, ProgramLimits limits)
        {
            List<int[]> colors = EffectSupport.Take(p.Colors("colors", DefaultColors), DeviceProgram.MaxSteps / 2);
            int[] bg = p.Color("bg", "#020608");
            double speed = p.Num("speed", 1.0);
            double cycles = Math.Max(0.25, p.Num("cycles", 1.5));
            int n = colors.Count;
            int[] shares = EffectSupport.ShareLoop(n * 0.25 / speed, n);
            var prog = new DeviceProgram();
            for (int i = 0; i < n; i++)
            {
                int ticks = shares[i] / DeviceProgram.TickUnits, on = Math.Max(1, (int)Math.Round(ticks * 0.44, MidpointRounding.AwayFromZero));
                prog.Steps.Add(new ProgramStep(colors[i][0], colors[i][1], colors[i][2], on * DeviceProgram.TickUnits));
                prog.Steps.Add(new ProgramStep(bg[0], bg[1], bg[2], Math.Max(1, ticks - on) * DeviceProgram.TickUnits));
            }
            EffectSupport.StartFromLastStep(prog);
            EffectSupport.WaveToward(prog.Wave, p.Bool("reverse", false) ? -1 : 1, 0, 2 * cycles / n);
            EffectSupport.FitProgram(prog);
            return prog;
        }

        /// <summary>The wave's height, -1 to 1, at `at` of its cycles: a sine, or one of an oscilloscope's other test signals.</summary>
        static double Height(int shape, double at)
        {
            double f = EffectSupport.Wrap01(at);
            switch (shape)
            {
                case 1: return f < 0.25 ? 4 * f : f < 0.75 ? 2 - 4 * f : 4 * f - 4;
                case 2: return f < 0.5 ? 1 : -1;
                case 3: return f < 0.5 ? 2 * f : 2 * f - 2;
                default: return Math.Sin(at * 2 * Math.PI);
            }
        }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg();
                EffectParams p = ctx.Params;
                c.Colors = EffectSupport.Take(p.Colors("colors", DefaultColors), ParamSpec.MaxColors);
                c.Bg = p.Color("bg", "#020608");
                c.Speed = p.Num("speed", 1.0);
                c.Cycles = p.Num("cycles", 1.5);
                c.Shape = Math.Max(0, Array.IndexOf(Shapes, p.Enum("shape", "sine", Shapes)));
                c.Aspect = EffectSupport.AspectX(ctx.Zone);
                c.Amp = p.Num("amplitude", 0.8);
                c.Glow = EffectSupport.Clamp(p.Num("glow", 0.35), 0, 1);
                c.Dir = p.Bool("reverse", false) ? -1 : 1;
                // thickness in the zone's normalised height: one "row" is a key pitch (KeyPitch), so the trace is visible between the rows
                c.Thick = p.Num("thickness", 1.0) * EffectSupport.KeyPitch(ctx.Zone);
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            LedPoint[] leds = ctx.Leds;
            byte[] rgb = ctx.Rgb;
            double phase = ctx.T * c.Speed * 2.0 * c.Dir;
            double mid = 0.5, amp = c.Amp * 0.5;
            double invT = 1.0 / c.Thick;
            double glowT = c.Thick * (1.0 + 4.0 * c.Glow);
            double invG = 1.0 / glowT;
            for (int i = 0; i < leds.Length; i++)
            {
                double x = leds[i].X;
                double at = x * c.Cycles - phase;
                double d = Math.Abs(leds[i].Y - (mid + amp * Height(c.Shape, at)));
                if (c.Shape >= 2)
                {
                    // the upright stretch of a square wave and a sawtooth, where the trace jumps
                    double jump = c.Shape == 2 ? Math.Abs(EffectSupport.Wrap01(at * 2 + 0.5) - 0.5) / 2 : Math.Abs(EffectSupport.Wrap01(at) - 0.5);
                    double across = jump / c.Cycles * c.Aspect, beyond = Math.Max(0, Math.Abs(leds[i].Y - mid) - amp);
                    d = Math.Min(d, Math.Sqrt(across * across + beyond * beyond));
                }
                double core = d >= c.Thick ? 0 : 1.0 - d * invT;
                double halo = c.Glow <= 0 || d >= glowT ? 0 : c.Glow * (1.0 - d * invG);
                double k = Math.Max(core, halo);
                if (k <= 0) { ColorMath.Set(rgb, i * 3, c.Bg, 1.0); continue; }
                ColorMath.GradientClamped(c.Colors, x, c.Tmp, 0);
                int o = i * 3;
                rgb[o] = (byte)(c.Bg[0] + (c.Tmp[0] - c.Bg[0]) * k);
                rgb[o + 1] = (byte)(c.Bg[1] + (c.Tmp[1] - c.Bg[1]) * k);
                rgb[o + 2] = (byte)(c.Bg[2] + (c.Tmp[2] - c.Bg[2]) * k);
            }
            // the trace is one row thick and crosses a row in well under a frame at its steepest: the phosphor's
            // rise and decay take a few frames instead, which is also how a real scope screen behaves
            EffectSupport.SlewLimit(ctx.State, rgb, leds.Length, ctx.Dt, 0.06);
        }
    }
}
