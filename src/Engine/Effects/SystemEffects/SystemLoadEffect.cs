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

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>
    /// CPU and memory as live meters on the LEDs of the layer: the CPU load, the memory use, or - side by side - the CPU
    /// load on the left half of the LEDs and the memory use on the right half, each shown the way every gauge shows its
    /// value (GaugeDisplay: a fill in one of four directions, brightness, or the load's color). Colors run cool → hot
    /// with the load. The readings come through the signal bus, from the first driver that has them - Windows, asked
    /// first (SystemStats, sampled once a second only while this effect is on screen);
    /// the meter glides towards each new reading so it never jumps. State: A[0] = smoothed CPU, A[1] = smoothed memory.
    /// Until then a LED was lit while its place in the ZONE was below the load: a single light (at
    /// the middle) stayed dark below 50 % and showed only the memory side by side, and a layer on a few keys filled by
    /// where they sat on the keyboard. A single light shows side by side as the CPU load's brightness in the color of
    /// the memory use: the one light has both. The load has a color of its own - the scale - so it
    /// offers Color as every such gauge does; a fill's LEDs come on at once, as they always did.
    /// </summary>
    public class SystemLoadEffect : EffectBase, IFrameRateHint, IBurstAnimation, INeedsSignals, IUpgradesParams
    {
        static readonly string[] DefaultColors = { "#00c060", "#e0e000", "#ff3000" };
        const string Cpu = "cpu", Memory = "memory", Both = "both";
        static readonly string[] Sources = { Cpu, Memory, Both };
        static readonly string[] SourceLabels = { "CPU", "Memory", "CPU left half, memory right half" };

        static readonly ParamSpec[] _params =
        {
            ParamSpec.Colors("colors", "Load colors", DefaultColors, "Color at a low load through to a full load.").InGroup("Colors"),
            EffectSupport.Background("#050505", "Color of the unfilled part."),
            ParamSpec.Enum("source", "Shows", Cpu, Sources, SourceLabels, "Which load the meter shows.").InGroup("Shape"),
            GaugeDisplay.DisplayParam(GaugeDisplay.Fill),
            GaugeDisplay.DirectionParam(),
            ParamSpec.Number("smooth", "Smoothing", 1.0, 0.1, 5, 0.1, "s", "How slowly the meter follows a new reading.").InGroup("Motion"),
            GaugeDisplay.PeakParam("#000000"),
            GaugeDisplay.GradientParam(true)
        };

        class Cfg : EffectConfig
        {
            public List<int[]> Colors; public int[] Bg; public string Source; public double Smooth;
            public readonly byte[] Tmp = new byte[6];
            public readonly int[] MemColor = new int[3];
            public GaugeLook Look, Other;   // the meter across all the layer's LEDs or on their left half, and the one on their right half
        }

        public override string Id { get { return "sysload"; } }
        static readonly string[] _signals = { SignalNames.CpuLoad, SignalNames.MemoryLoad };
        public string[] Signals { get { return _signals; } }
        public override string Name { get { return "System load"; } }
        public override string Category { get { return "System"; } }
        public override string Description { get { return "CPU and memory load as live meters on the LEDs of the layer."; } }
        public override ParamSpec[] Params { get { return _params; } }
        public double MaxFps { get { return 10; } }
        public double BurstFps(EffectState state) { Cfg c = state != null ? state.Extra as Cfg : null; return c != null ? c.Look.Fps : 0; }

        /// <summary>Self-tests: the CPU load and the memory use the meter sees, 0..1 (below 0 = the machine's).</summary>
        public static double TestCpu = -1, TestMemory = -1;

        /// <summary>
        /// IUpgradesParams: the "layout" of old - CPU across the width, CPU up the rows, CPU left half and
        /// memory right half - as what is shown, the display (a fill) and its direction.
        /// </summary>
        public void Upgrade(Dictionary<string, object> p)
        {
            object v;
            if (p == null || p.ContainsKey("source") || !p.TryGetValue("layout", out v)) return;
            p.Remove("layout");
            string layout = v as string;
            p["source"] = layout == "split" ? Both : Cpu;
            p["display"] = GaugeDisplay.Fill;
            p["fillDirection"] = GaugeDisplay.Directions[layout == "rows" ? GaugeDisplay.Up : GaugeDisplay.Right];
        }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg();
                EffectParams p = ctx.Params;
                c.Colors = EffectSupport.Take(p.Colors("colors", DefaultColors), ParamSpec.MaxColors);
                c.Bg = p.Color("bg", "#050505");
                c.Source = p.Enum("source", Cpu, Sources);
                c.Look = new GaugeLook(p, _params, ctx.Zone); c.Other = new GaugeLook(p, _params, ctx.Zone);
                c.Smooth = p.Num("smooth", 1.0);
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            EffectState st = ctx.State;
            if (st.A == null || st.A.Length < 2) st.A = new double[2];
            // the glide by time, the same at every frame rate: a step of dt / Smooth a frame glided a
            // little faster the fewer frames there were, and a LED near its step came on a frame sooner or later at 20
            // frames a second than at 60
            double a = 1.0 - Math.Exp(-ctx.Dt / c.Smooth);
            // the loads through the signal bus, from whichever driver gives them (Windows' first): they
            // were read from Windows' sampler past the bus. No reading is an idle meter (0), as the sampler's first second was
            st.A[0] += ((TestCpu >= 0 ? TestCpu : Math.Max(0.0, SignalBus.GetFraction(SignalNames.CpuLoad))) - st.A[0]) * a;
            st.A[1] += ((TestMemory >= 0 ? TestMemory : Math.Max(0.0, SignalBus.GetFraction(SignalNames.MemoryLoad))) - st.A[1]) * a;
            double cpu = st.A[0], mem = st.A[1];
            double load = c.Source == Memory ? mem : cpu;
            if (c.Source != Both || c.Look.Display == GaugeDisplay.Number && !LargeDigits.Fit(ctx.Zone, 4))
            {
                // one meter - and where two numbers do not fit beside each other, the processor's alone
                c.Look.Paint(ctx, load, load * 100, c.Colors, null, c.Bg, false);
                return;
            }
            if (c.Look.Display != GaugeDisplay.Number && GaugeSteps.For(c.Other.Steps, ctx, GaugeDisplay.Right, 2).Count == 0)
            {
                // a single light (or a layer on one LED): no right half - the CPU load as its brightness, in the memory
                // use's color of the scale
                ColorMath.GradientClamped(c.Colors, mem, c.Tmp, 0);
                c.MemColor[0] = c.Tmp[0]; c.MemColor[1] = c.Tmp[1]; c.MemColor[2] = c.Tmp[2];
                GaugeDisplay.Paint(ctx, null, GaugeDisplay.Brightness, cpu, c.Colors, c.MemColor, c.Bg, false, false, c.Tmp);
                return;
            }
            // each half its own meter, on its own LEDs
            c.Look.Paint(ctx, cpu, cpu * 100, c.Colors, null, c.Bg, false, 1);
            c.Other.Paint(ctx, mem, mem * 100, c.Colors, null, c.Bg, false, 2);
        }
    }
}
