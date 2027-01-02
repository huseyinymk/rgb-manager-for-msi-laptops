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
    /// Two halves in two colors strobe together and swap sides: Render's one strobe level lights both halves at once, only
    /// the colors change sides. The defaults: the strobe switches between bright and dim 8 times a second - 4 flashes -,
    /// the sides swap every 0.5 s, the dim level is 25 %.
    /// </summary>
    public class PoliceEffect : EffectBase, IHardwareApproximation
    {
        static readonly string[] SplitOptions = { "horizontal", "vertical" };
        static readonly string[] SplitLabels = { "Left / right", "Top / bottom" };

        static readonly ParamSpec[] _params =
        {
            ParamSpec.Color("colorA", "Color A", "#ff0000", "Color of the first half.").InGroup("Colors"),
            ParamSpec.Color("colorB", "Color B", "#0000ff", "Color of the second half.").InGroup("Colors"),
            EffectSupport.Speed(1.0, "Overall pace: scales the strobe and the side swaps together."),
            // the limit of the frames (Render, SceneKit.FrameFlash). The
            // setting is the strobe's switches a second - a flash is two of them, bright and dim (Render: strobe = t × rate /
            // 2): it said "Flash rate" in Hz, and 8 flashed 4 times a second. The look stays; the words say it.
            ParamSpec.Number("flashRate", "Strobe switches", 8, 1, 30, 0.5, "/s", "How many times a second each half changes.").InGroup("Motion"),
            ParamSpec.Number("dimLevel", "Dim level", 0.25, 0, 1, 0.01, "", "Brightness of the off phase of the strobe.").InGroup("Shape"),
            ParamSpec.Enum("split", "Split", "horizontal", SplitOptions, SplitLabels, "Whether the device is split into left/right or top/bottom halves.").InGroup("Shape").OnRow(),
            ParamSpec.Number("swapRate", "Side swaps", 2, 0.1, 10, 0.1, "Hz", "How often the two colors swap sides.").InGroup("Fine tuning")
        };

        class Cfg : EffectConfig { public int[] ColorA, ColorB; public double Speed, FlashRate, Dim, SwapRate; public bool Vertical; }

        public override string Id { get { return "police"; } }
        public override string Name { get { return "Police"; } }
        public override string Description { get { return "Red and blue strobes that swap sides like emergency lights."; } }
        public override ParamSpec[] Params { get { return _params; } }

        /// <summary>
        /// A held, B held - each reached as fast as the device can: a full swing from blue to red takes two of its 160 ms
        /// ticks (DeviceProgram.ReachTicks; Compile takes the second from the hold after it). The strobe cannot be
        /// reproduced with 160 ms ticks. The change was one tick, which reaches half the swing:
        /// the zone showed #7f0080 and then faded to red over the whole "hold" - it never held a color.
        /// </summary>
        public DeviceProgram Approximate(EffectParams p, LedPoint[] leds, ZoneInfo zone, ProgramLimits limits)
        {
            double swap = Math.Max(0.1, p.Num("swapRate", 2)), speed = p.Num("speed", 1.0);
            double half = 1.0 / (swap * speed);   // one side-swap
            int[] a = p.Color("colorA", "#ff0000"), b = p.Color("colorB", "#0000ff");
            int hold = Math.Max(DeviceProgram.TickUnits, EffectSupport.Units(half) - DeviceProgram.TickUnits);
            var prog = new DeviceProgram();
            prog.Steps.Add(new ProgramStep(a[0], a[1], a[2], DeviceProgram.TickUnits));
            prog.Steps.Add(new ProgramStep(a[0], a[1], a[2], hold));
            prog.Steps.Add(new ProgramStep(b[0], b[1], b[2], DeviceProgram.TickUnits));
            prog.Steps.Add(new ProgramStep(b[0], b[1], b[2], hold));
            EffectSupport.StartFromLastStep(prog);
            prog.Wave.Enabled = false;
            EffectSupport.FitProgram(prog);
            return prog;
        }

        /// <summary>
        /// One pass: both halves have had their turn (a full side swap, 2 / (swap rate × speed)) and the strobe is where
        /// it started (its flash and dim phase, 2 / (strobe switches × speed)) - the least common multiple of the two. With
        /// the defaults (8 strobe switches, 2 swaps a second) one swap holds whole flashes and the pass is the swap's, 1 s.
        /// It was the swap alone: at 1 strobe switch a second a trigger's pass never showed the dim
        /// phase, at 1.5 every pass cut it short. The rates are counted in thousandths.
        /// </summary>
        public override double CycleSeconds(EffectParams p, ZoneInfo zone)
        {
            long swap = (long)Math.Round(Math.Max(0.1, p.Num("swapRate", 2)) * 1000), flash = (long)Math.Round(p.Num("flashRate", 8) * 1000);
            long a = swap, b = flash;
            while (b != 0) { long r = a % b; a = b; b = r; }   // a = gcd of the two rates in mHz: both periods fit into 2 / (a Hz)
            return 2.0 * 1000 / a / Math.Max(0.1, p.Num("speed", 1.0));
        }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg();
                EffectParams p = ctx.Params;
                c.ColorA = p.Color("colorA", "#ff0000");
                c.ColorB = p.Color("colorB", "#0000ff");
                c.Speed = p.Num("speed", 1.0);
                c.FlashRate = p.Num("flashRate", 8);
                c.Dim = EffectSupport.Clamp(p.Num("dimLevel", 0.25), 0, 1);
                c.SwapRate = p.Num("swapRate", 2);
                c.Vertical = p.Enum("split", "horizontal", SplitOptions) == "vertical";
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            double t = Math.Max(0, ctx.T) * c.Speed;
            // both sides have had their turn every 2 / (swap rate × speed) s; a flash is one period of the strobe, 2 / strobe
            // switches, bright for its first half and dim for the second (a pass waits for both: CycleSeconds).
            // Both as the frames show them (SceneKit.FrameFlash): a flash or a swap that falls between two
            // frames shows on the next one, and faster than half the frame rate they alternate at half the frame rate.
            // Measured before, at 20 frames a second: the most strobe switches (30) showed 5 flashes a second where 60 frames
            // showed 15, and at speed 5 the default flash stood still. State: A[0..1] the swaps, A[2..3] the flashes.
            EffectState st = ctx.State;
            if (st.A == null || st.A.Length < 4) { st.A = new double[4]; st.A[0] = -1; st.A[2] = -1; }
            double swap = t * c.SwapRate / 2, strobe = t * c.FlashRate / 2;
            long swapCycle = (long)Math.Floor(swap), strobeCycle = (long)Math.Floor(strobe);
            bool firstA = swap - swapCycle < 0.5, bright = strobe - strobeCycle < 0.5;
            bool firstIsA = SceneKit.FrameFlash(st.A, 0, swapCycle, true, !firstA, firstA ? 1 : 0, 1) > 0;
            double flash = SceneKit.FrameFlash(st.A, 2, strobeCycle, true, !bright, bright ? 1 : 0, 1) > 0 ? 1.0 : c.Dim;
            LedPoint[] leds = SceneKit.SceneLeds(ctx);   // a strip's LEDs by their place along it, as the scene effects read them: an upright strip showed one color, a ring two mirrored halves
            byte[] rgb = ctx.Rgb;
            for (int i = 0; i < leds.Length; i++)
            {
                bool first = (c.Vertical ? leds[i].Y : leds[i].X) < 0.5;
                int[] col = (first == firstIsA) ? c.ColorA : c.ColorB;
                ColorMath.Set(rgb, i * 3, col, flash);
            }
        }
    }
}
