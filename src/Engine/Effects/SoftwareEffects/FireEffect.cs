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
    /// Procedural fire: heat cells that rise through the height plus a per-LED flicker, the heat falling off from row to
    /// row toward the top. Render measures the height from the bottom (1 - Y: Y 0 is the TOP of a
    /// keyboard or a matrix), so the flames burn hottest on the bottom row and their cells rise, as the device's program
    /// sends its heat up (Approximate). It measured from the top until then: the stream burned upside down (measured on the
    /// reference keyboard at the default cooling: the F-key row brightest, 395 a LED, the bottom row dimmest, 93; a cell's
    /// time later the picture matched the one a key row lower, not higher). The cooling needs
    /// rows: a strip's and a single light's LEDs all sit at the middle height, and it lowered the heat of every one of them
    /// alike (to about 66 % of the light at the default, with no drop anywhere) - they keep their heat now, as Aurora's
    /// "Brighter at top" leaves them. The "classic" palette is an orange ramp (PaletteColor, the same in Render): red rises
    /// first (min(1, heat × 2) of 255), then green (heat × 1.5 - 0.45 kept within 0..1, of 200), then blue (heat × 0.9 -
    /// 0.72 above 0, of 255: a fifth of it at the most, at full heat). The other palettes put the three ramps on other
    /// channels (purple with the 200 on its green and the 255 on its red).
    /// </summary>
    public class FireEffect : EffectBase, IHardwareApproximation
    {
        static readonly string[] PaletteOptions = { "classic", "blue", "green", "purple", "own" };
        static readonly string[] PaletteLabels = { "Classic (orange)", "Blue", "Green", "Purple", "Colors of your own" };
        static readonly string[] OwnColors = { "#600010", "#ff2040", "#ffd0a0" };

        static readonly ParamSpec[] _params =
        {
            EffectSupport.Speed(1.0, "Overall pace of the flames (scales rise and flicker together)."),
            // LEDs, not keys, and the automatic cell count by the zone's kind (EffectSupport.AutoColumns):
            // the fire burns on every zone, and "the bar" was one laptop's
            ParamSpec.Number("intensity", "Intensity", 1.0, 0.1, 2, 0.05, "×", "Overall heat: higher values push more LEDs into the bright yellow-white range.").InGroup("Shape"),
            ParamSpec.Number("flickerRate", "Flicker rate", 3.5, 0.5, 15, 0.1, "Hz", "How many times per second each LED's flicker changes.").InGroup("Motion"),
            // the rising cells a second (Render: y × Rise cell height - T × this), not key rows
            ParamSpec.Number("riseSpeed", "Rise speed", 2.2, 0.2, 10, 0.1, "cells/s", "How fast the heat cells drift upwards.").InGroup("Motion"),
            // Render: heat × (1 - height × this), the height from the bottom row -
            // toward the top now, as the label always said. On a keyboard or a matrix
            // only: every LED of a strip or a single light sits at the middle height (0.5), where it lowered every LED's
            // heat alike (measured at the default, 0.85: the reference bar's byte sum 66 % of the one without cooling)
            ParamSpec.Number("coolTop", "Cooling toward top", 0.85, 0, 1, 0.01, "", "How much the heat drops from row to row.").InGroup("Shape").OnArea(),
            ParamSpec.Enum("palette", "Palette", "classic", PaletteOptions, PaletteLabels, "Color ramp of the flames.").InGroup("Colors"),
            ParamSpec.Colors("colors", "Colors", OwnColors, "The flames' colors from the coolest to the hottest.").InGroup("Colors").When("palette", "own"),
            ParamSpec.Number("cellScaleX", "Cell columns", 0, 0, 60, 1, "cells", "Flicker cells across the width (0 = automatic).").InGroup("Fine tuning"),
            ParamSpec.Number("cellScaleY", "Cell rows", 6, 1, 20, 1, "cells", "Number of flicker cells over the height.").InGroup("Fine tuning"),
            ParamSpec.Number("riseScale", "Rise cell height", 5, 1, 20, 0.5, "cells", "Rising heat cells over the height.").InGroup("Fine tuning"),
            ParamSpec.Number("noiseMix", "Rise / flicker mix", 0.6, 0, 1, 0.05, "", "Share of the rising cells; the rest is flicker.").InGroup("Fine tuning"),
            ParamSpec.Number("baseHeat", "Base heat", 0.45, 0, 1, 0.01, "", "Heat floor before the noise is added.").InGroup("Fine tuning"),
            ParamSpec.Number("heatRange", "Heat range", 0.7, 0, 2, 0.01, "", "How much the noise can add to the base heat.").InGroup("Fine tuning")
        };

        class Cfg : EffectConfig
        {
            public double Speed, Intensity, Flicker, Rise, CellX, CellY, CoolTop, RiseScale, NoiseMix, BaseHeat, HeatRange;
            public int Palette; public List<int[]> Own;
            public bool Rows;   // the zone has rows to cool from one to the next (a keyboard or a matrix)
        }

        public override string Id { get { return "fire"; } }
        public override string Name { get { return "Fire"; } }
        // the rows are a keyboard's or a matrix's: a strip or a single light flickers without
        // them. The direction again: the stream burns hottest on the bottom row and rises now (it
        // said no direction while it burned upside down)
        public override string Description { get { return "Flickering flames rise from the bottom, cooling from row to row toward the top on a keyboard or a matrix."; } }
        public override ParamSpec[] Params { get { return _params; } }

        const int Own = 4;   // of PaletteOptions

        /// <summary>The color list at heat 0..1: the first color where it only just glows, the last at the hottest, and darker below half the heat as the palettes are.</summary>
        static void OwnColor(List<int[]> colors, double heat, byte[] rgb, int o)
        {
            ColorMath.GradientClamped(colors, ColorMath.Clamp01(heat * 1.4 - 0.35), rgb, o);
            ColorMath.Scale(rgb, o, Math.Min(1, heat * 2.0));
        }

        static double Hash(double x, double y, double z)
        {
            double v = Math.Sin(x * 12.9898 + y * 78.233 + z * 37.719) * 43758.5453;
            return v - Math.Floor(v);
        }

        /// <summary>Value noise that changes smoothly (smoothstep) over time.</summary>
        static double SmoothT(double x, double y, double t)
        {
            double t0 = Math.Floor(t), f = t - t0;
            f = f * f * (3 - 2 * f);
            return Hash(x, y, t0) * (1 - f) + Hash(x, y, t0 + 1) * f;
        }

        /// <summary>Color of the palette at heat 0..1 (same ramp as Render).</summary>
        static int[] PaletteColor(int palette, double heat, List<int[]> own)
        {
            if (palette == Own) { var tmp = new byte[3]; OwnColor(own, heat, tmp, 0); return new int[] { tmp[0], tmp[1], tmp[2] }; }
            double hi = Math.Min(1, heat * 2.0);
            double mid = Math.Max(0, Math.Min(1, heat * 1.5 - 0.45));
            double lo = Math.Max(0, heat * 0.9 - 0.72);
            switch (palette)
            {
                case 1: return new int[] { (int)(lo * 255), (int)(mid * 200), (int)(hi * 255) };
                case 2: return new int[] { (int)(mid * 200), (int)(hi * 255), (int)(lo * 255) };
                case 3: return new int[] { (int)(mid * 255), (int)(lo * 200), (int)(hi * 255) };
                default: return new int[] { (int)(hi * 255), (int)(mid * 200), (int)(lo * 255) };
            }
        }

        /// <summary>
        /// Heat pulses in the palette colors rising from the bottom edge (wave block along the height) on a keyboard or a
        /// matrix; on a strip or a single light their phases are scattered along the zone instead (see below), and their
        /// heats span the stream's range of heat there (the stream is not cooled there).
        /// </summary>
        public DeviceProgram Approximate(EffectParams p, LedPoint[] leds, ZoneInfo zone, ProgramLimits limits)
        {
            double speed = Math.Max(0.1, p.Num("speed", 1.0));
            double intensity = EffectSupport.Clamp(p.Num("intensity", 1.0), 0.1, 2);
            int palette = Array.IndexOf(PaletteOptions, p.Enum("palette", "classic", PaletteOptions)); if (palette < 0) palette = 0;
            // the flames' heats in turn, as a keyboard's or a matrix's LED sees them - its rows are cooled in the stream,
            // and the program plays at every LED alike
            double[] heats = { 0.45, 0.75, 0.95, 0.6, 0.35, 0.8, 0.5, 0.65 };
            bool rows = zone != null && zone.Is2D;
            if (!rows)
            {
                // a strip or a single light is not cooled: the stream's heat there is Base heat +
                // Heat range × its noise (0..1), and the program plays the same pattern over that range - its lowest heat
                // (0.35) as the noise's 0, its highest (0.95) as its 1. The heats of rows went below all the stream shows
                // there (with the defaults 0.45 at the least: the brightest channel near full; on a single light the
                // program swung 72 levels of it where the stream held it at 255)
                double baseHeat = p.Num("baseHeat", 0.45), range = p.Num("heatRange", 0.7);
                for (int k = 0; k < heats.Length; k++) heats[k] = baseHeat + range * (heats[k] - 0.35) / 0.6;
            }
            var prog = new DeviceProgram();
            List<int[]> own = p.Colors("colors", OwnColors);
            int units = EffectSupport.Units(0.35 / speed);
            foreach (double h in heats)
            {
                int[] c = PaletteColor(palette, Math.Min(1, h * intensity), own);
                prog.Steps.Add(new ProgramStep(c[0], c[1], c[2], units));
            }
            EffectSupport.StartFromLastStep(prog);
            // heat travels upwards. A strip has one row: a wave up it put all its LEDs in step (the whole
            // strip pulsed as one, where the stream flickers every LED on its own), so there the phases are scattered along
            // it, as Confetti's are
            EffectSupport.WaveToward(prog.Wave, rows ? 0 : 1, rows ? -1 : 0, rows ? 1.5 : 6.0);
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
                c.Speed = p.Num("speed", 1.0);
                c.Intensity = p.Num("intensity", 1.0);
                c.Flicker = p.Num("flickerRate", 3.5);
                c.Rise = p.Num("riseSpeed", 2.2);
                c.CellX = EffectSupport.ColumnsOf(p, "cellScaleX", ctx);
                c.CellY = Math.Max(1, p.Num("cellScaleY", 6));
                c.CoolTop = p.Num("coolTop", 0.85);
                c.Rows = ctx.Zone != null && ctx.Zone.Is2D;
                c.RiseScale = p.Num("riseScale", 5);
                c.NoiseMix = EffectSupport.Clamp(p.Num("noiseMix", 0.6), 0, 1);
                c.BaseHeat = p.Num("baseHeat", 0.45);
                c.HeatRange = p.Num("heatRange", 0.7);
                string pal = p.Enum("palette", "classic", PaletteOptions);
                c.Palette = Array.IndexOf(PaletteOptions, pal); if (c.Palette < 0) c.Palette = 0;
                c.Own = EffectSupport.Take(p.Colors("colors", OwnColors), ParamSpec.MaxColors);
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            LedPoint[] leds = ctx.Leds;
            byte[] rgb = ctx.Rgb;
            double tt = ctx.T * c.Speed;
            for (int i = 0; i < leds.Length; i++)
            {
                // y is the height from the bottom row (Y 0 is the top of a keyboard or a
                // matrix, and the picture was worked out from it - the fire burned upside down; now it is the same
                // picture flipped)
                double x = leds[i].X, y = 1.0 - leds[i].Y;
                double kx = Math.Round(x * c.CellX), ky = Math.Round(y * c.CellY);
                // heat cells rising through the height: a cell's heat moves on to a greater height as the time goes
                // on; the default 5 over the height: about a key row each on a keyboard
                double drift = y * c.RiseScale - tt * c.Rise;
                double cy = Math.Floor(drift), fy = drift - cy;
                fy = fy * fy * (3 - 2 * fy);
                double n1 = Hash(kx, cy, 1.0) * (1 - fy) + Hash(kx, cy + 1, 1.0) * fy;
                // per-LED flicker: its noise changes Flicker rate times a second at speed 1 (3.5 by default)
                double n2 = SmoothT(kx, ky, tt * c.Flicker);
                double n = c.NoiseMix * n1 + (1 - c.NoiseMix) * n2;
                // cooled toward the top where there are rows (not a strip or a single light, see the summary)
                double heat = (c.Rows ? 1.0 - y * c.CoolTop : 1.0) * c.Intensity * (c.BaseHeat + c.HeatRange * n);
                heat = Math.Max(0, Math.Min(1, heat));
                if (c.Palette == Own) { OwnColor(c.Own, heat, rgb, i * 3); continue; }
                double hi = Math.Min(1, heat * 2.0);
                double mid = Math.Max(0, Math.Min(1, heat * 1.5 - 0.45));
                double lo = Math.Max(0, heat * 0.9 - 0.72);
                int o = i * 3;
                switch (c.Palette)
                {
                    case 1:  // blue
                        rgb[o] = (byte)(lo * 255); rgb[o + 1] = (byte)(mid * 200); rgb[o + 2] = (byte)(hi * 255);
                        break;
                    case 2:  // green
                        rgb[o] = (byte)(mid * 200); rgb[o + 1] = (byte)(hi * 255); rgb[o + 2] = (byte)(lo * 255);
                        break;
                    case 3:  // purple
                        rgb[o] = (byte)(mid * 255); rgb[o + 1] = (byte)(lo * 200); rgb[o + 2] = (byte)(hi * 255);
                        break;
                    default: // classic (orange)
                        rgb[o] = (byte)(hi * 255); rgb[o + 1] = (byte)(mid * 200); rgb[o + 2] = (byte)(lo * 255);
                        break;
                }
            }
        }
    }
}
