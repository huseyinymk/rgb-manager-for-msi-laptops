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
using System.Threading;
using RgbManagerForMsiLaptops.Core;

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>
    /// The battery as a gauge: the LEDs the layer covers fill up to the charge level in the layer's direction
    /// (GaugeSteps: ten LEDs selected = a tenth each, so at 50 % the fifth is the last one lit), colored from empty (red)
    /// to full (green) - or all of them show the level as their brightness, or in the level's color (GaugeDisplay;
    /// a single light shows the level as its brightness in every display, where it showed the level color
    /// alone). A STATIC
    /// effect (a color table where a zone plays from its device's memory) that the loop re-evaluates every 30 s: the
    /// table changes only when the level crosses a step, so a full discharge costs about twenty memory writes. While
    /// charging the gauge takes the charging color; below the warning level the whole gauge turns to the low color - a
    /// charge above 0 shows its first step at the least. A charge Windows does not know shows the
    /// background alone.
    ///
    /// while the battery CHARGES a light runs from the charge level to the full end, again and again (it
    /// can be switched off); in Brightness and Color the gauge dips once a run instead. Only a streamed zone plays it
    /// (IBurstAnimation asks for the frames): at T = 0 - the static evaluation the tables of Hardware mode are made
    /// from - the light is not there, so the movement never becomes a flash write.
    /// </summary>
    public class BatteryGaugeEffect : EffectBase, IDynamicStatic, IFrameRateHint, IBurstAnimation, INeedsSignals, IUpgradesParams
    {
        static readonly string[] DefaultColors = { "#ff2000", "#ffb000", "#40ff40" };
        const double RunSeconds = 1.6, RestSeconds = 0.5;   // one run of the charging light, and the pause before the next

        static readonly ParamSpec[] _params =
        {
            ParamSpec.Colors("colors", "Empty → full colors", DefaultColors, "Color of the gauge from an empty to a full battery.").InGroup("Colors"),
            EffectSupport.Background("#000000", "Color of the part above the charge level."),
            ParamSpec.Color("chargeColor", "Charging color", "#3090ff", "Color of the gauge while the charger is plugged in.").InGroup("Colors"),
            ParamSpec.Color("lowColor", "Low battery color", "#ff0000", "Color of the whole gauge below the warning level.").InGroup("Colors"),
            ParamSpec.Number("lowLevel", "Warning level", 15, 0, 50, 1, "%", "Charge below which the low color is used (0 = never).").InGroup("Shape"),
            // "a zone kept in the device's memory" (a color table, IDynamicStatic), not one laptop's bar and logo
            ParamSpec.Number("step", "Step", 5, 1, 25, 1, "%", "The size of the gauge's steps.").InGroup("Shape").When("display", GaugeDisplay.Fill, GaugeDisplay.Wave, GaugeDisplay.Point, GaugeDisplay.Brightness),
            GaugeDisplay.DisplayParam(GaugeDisplay.Fill),
            GaugeDisplay.DirectionParam(),
            GaugeDisplay.PeakParam("#000000"),
            GaugeDisplay.GradientParam(false),
            ParamSpec.Bool("chargeAnim", "Charging animation", true, "While the battery charges, a light runs up the empty part. Not in Hardware mode.").InGroup("Motion")
        };

        class Cfg : EffectConfig
        {
            public List<int[]> Colors; public int[] Bg, Charge, Low; public double LowLevel, Step; public GaugeLook Look; public bool ChargeAnim, Gradient; public readonly byte[] Tmp = new byte[6]; public readonly int[] Col = new int[3];
            public long AnimTick = Ticks.Now - 60000;   // the last frame in which this layer showed its charging light (BurstFps; Volatile: the render thread writes, the loop reads)
        }

        public override string Id { get { return "battery"; } }
        static readonly string[] _signals = { SignalNames.Battery };
        public string[] Signals { get { return _signals; } }   // a desktop has no battery: nothing to show there
        public override string Name { get { return "Battery gauge"; } }
        public override string Category { get { return "System"; } }
        // the steps as the setting makes them, for every zone kept in the device's memory - "the bar and
        // the logo" were one laptop's zones
        public override string Description { get { return "The battery charge as a colored gauge; while it charges, a light runs up the empty part."; } }
        public override EffectCaps Caps { get { return EffectCaps.Software | EffectCaps.Static; } }
        public override ParamSpec[] Params { get { return _params; } }
        public double RefreshSeconds { get { return 30; } }
        public double MaxFps { get { return 1; } }
        /// <summary>Frames for the charging light while this layer showed it within the last second and a half; else it stands still.</summary>
        public double BurstFps(EffectState state)
        {
            Cfg c = state != null ? state.Extra as Cfg : null;
            return c == null ? 0 : Ticks.Since(Volatile.Read(ref c.AnimTick)) < 1500 ? 30 : c.Look.Fps;
        }

        /// <summary>IUpgradesParams: the switch "fill" of old as the display - on: a fill from the left; off (every LED in the level color): Color.</summary>
        public void Upgrade(Dictionary<string, object> p)
        {
            object v;
            if (p == null || p.ContainsKey("display") || !p.TryGetValue("fill", out v)) return;
            p.Remove("fill");
            bool fill = !(v is bool) || (bool)v;
            p["display"] = fill ? GaugeDisplay.Fill : GaugeDisplay.Color;
            if (fill) p["fillDirection"] = GaugeDisplay.Directions[GaugeDisplay.Right];
        }

        /// <summary>Self-tests: the charging state the gauge sees (null = the machine's).</summary>
        public static bool? TestCharging;
        /// <summary>Self-tests: the charge the gauge sees, per cent (-1 = the machine's; any other value below 0 = a charge Windows does not know).</summary>
        public static int TestPercent = -1;

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg();
                EffectParams p = ctx.Params;
                c.Colors = EffectSupport.Take(p.Colors("colors", DefaultColors), ParamSpec.MaxColors);
                c.Bg = p.Color("bg", "#000000");
                c.Charge = p.Color("chargeColor", "#3090ff");
                c.Low = p.Color("lowColor", "#ff0000");
                c.LowLevel = p.Num("lowLevel", 15);
                c.Step = p.Num("step", 5);
                c.Look = new GaugeLook(p, _params, ctx.Zone); c.Gradient = p.Bool("gradient", false);
                c.ChargeAnim = p.Bool("chargeAnim", true);
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            // the readings through the signal bus, from whichever driver gives them (Windows' first),
            // as the pages decide what is offered: they were read from Windows' sampler past the bus
            int pct = TestPercent != -1 ? TestPercent : SignalBus.GetInt(SignalNames.Battery, -1);
            LedPoint[] leds = ctx.Leds;
            byte[] rgb = ctx.Rgb;
            if (pct < 0)
            {
                // No reading (no driver knows the charge, or it is unknown or stale: the bus gives -1):
                // the background alone, as every other gauge shows it (MeterEffectBase) - the truth is "unknown". It showed
                // a full gauge, which a zone in Hardware mode would have kept in its device's memory as if the battery were
                // full.
                for (int i = 0; i < leds.Length; i++) ColorMath.Set(rgb, i * 3, c.Bg, 1.0);
                return;
            }
            bool reallyCharging = TestCharging.HasValue ? TestCharging.Value : SignalBus.IsOn(SignalNames.Charging);
            bool charging = reallyCharging || (SignalBus.IsOn(SignalNames.OnAc) && !TestCharging.HasValue);
            bool low = c.LowLevel > 0 && pct < c.LowLevel && !charging;
            // Quantised to the step (fewer table changes). Halves round up (Math.Round rounded them to
            // the even step: at a step of 10 %, 25 % showed 20 % and 35 % 40 %), and a charge above 0 - or below the warning
            // level - shows one step at the least: 1 to 12 % rounded down to nothing at a step of 25 % (1 and 2 % at the
            // default 5 %), and the gauge went dark - its low battery color with it, at the very moment it was there for.
            double level = Math.Round(pct / c.Step, MidpointRounding.AwayFromZero) * c.Step / 100.0;
            if ((pct > 0 || low) && level < c.Step / 100.0) level = c.Step / 100.0;
            if (level > 1) level = 1;
            int[] col;
            if (low) col = c.Low;
            else if (charging) col = c.Charge;
            else
            {
                ColorMath.GradientClamped(c.Colors, level, c.Tmp, 0);
                c.Col[0] = c.Tmp[0]; c.Col[1] = c.Tmp[1]; c.Col[2] = c.Tmp[2];
                col = c.Col;
            }
            // the charging light: only in a running stream (T > 0) - the static evaluation never sees it
            bool moving = c.ChargeAnim && reallyCharging && pct < 100 && level < 0.999;
            if (moving) Volatile.Write(ref c.AnimTick, Ticks.Now);
            double run = -1;   // 0..1 through one run of the light, -1 = none in this frame
            if (moving && ctx.T > 0)
            {
                double t = ctx.T % (RunSeconds + RestSeconds);
                if (t < RunSeconds) run = t / RunSeconds;
            }
            // with the gradient each LED has its own color of the scale, but for a charging or a low battery, which have one for all
            c.Look.Paint(ctx, level, pct, c.Colors, c.Gradient && !low && !charging ? null : col, c.Bg, false);
            if (run < 0) return;
            double glow = Math.Sin(run * Math.PI);
            if (!c.Look.Runs)
            {
                // every LED alike: they dip once per run while it charges (full at both ends of the run, so nothing jumps
                // where the run meets the pause)
                for (int i = 0; i < leds.Length; i++) ColorMath.Scale(rgb, i * 3, 1.0 - 0.45 * glow);
                return;
            }
            // the charging light, over the LEDs the charge has not reached
            GaugeSteps steps = c.Look.Steps;
            double head = level + (1.0 - level) * run, width = Math.Max(1.2 / Math.Max(1, steps.Count), 0.06);
            for (int i = 0; i < leds.Length; i++)
            {
                if (!steps.Covers(i) || steps.Lit(i, level, false) > 0) continue;
                double a = (1.0 - Math.Abs(steps.From[i] + 0.5 / steps.Count - head) / width) * glow;
                if (a <= 0) continue;
                for (int ch = 0; ch < 3; ch++) rgb[i * 3 + ch] = (byte)(c.Bg[ch] + (c.Charge[ch] - c.Bg[ch]) * a + 0.5);
            }
        }
    }
}
