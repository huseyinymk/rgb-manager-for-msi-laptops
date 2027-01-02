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
    /// The lights mirror the colors on the screen (ambient light behind a film, the color of a game): every LED
    /// shows the average color of its patch of the screen — the whole screen, or just the bottom band, which on a
    /// laptop is what sits right above the keyboard. The screen is sampled by ScreenSampler at a few frames per
    /// second (only while this effect runs); the colors glide from sample to sample so nothing flickers. Any zone
    /// (streamed); exclusive-fullscreen games are not visible to the desktop capture.
    /// </summary>
    public class ScreenMirrorEffect : EffectBase, IFrameRateHint
    {
        static readonly string[] Regions = { "whole", "bottom", "top", "center" };
        static readonly string[] RegionLabels = { "Whole screen", "Bottom band", "Top band", "Center" };

        static readonly ParamSpec[] _params =
        {
            // the lights and the LEDs, not "the keyboard" and "the keys": every zone mirrors the screen
            ParamSpec.Enum("region", "Screen region", "bottom", Regions, RegionLabels, "Which part of the screen the lights mirror.").InGroup("Shape"),
            ParamSpec.Number("fps", "Captures per second", 5, 2, 12, 1, "fps", "How often the screen is sampled (more = quicker, costs a little CPU).").InGroup("Motion"),
            ParamSpec.Number("smooth", "Smoothing", 0.3, 0, 2, 0.05, "s", "How slowly the LEDs follow a color change.").InGroup("Motion"),
            ParamSpec.Number("saturation", "Saturation boost", 1.4, 0.5, 3, 0.05, "×", "Makes pale screen colors more vivid on the LEDs.").InGroup("Colors"),
            ParamSpec.Number("brightness", "Brightness", 1.3, 0.3, 3, 0.05, "×", "Gain applied to the sampled colors.").InGroup("Colors"),
            ParamSpec.Number("floor", "Minimum level", 0.0, 0, 0.5, 0.01, "", "Keeps the LEDs faintly lit on a dark screen.").InGroup("Colors")
        };

        class Cfg : EffectConfig { public int Region; public double Fps, Smooth, Sat, Gain, Floor; public byte[] Grid = new byte[ScreenSampler.GridW * ScreenSampler.GridH * 3]; }

        public override string Id { get { return "screenMirror"; } }
        public override string Name { get { return "Screen mirror"; } }
        public override string Category { get { return "System"; } }
        public override string Description { get { return "Every LED takes the color of its patch of the screen — ambient light for films and games."; } }
        public override ParamSpec[] Params { get { return _params; } }
        public double MaxFps { get { return 15; } }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg();
                EffectParams p = ctx.Params;
                c.Region = Array.IndexOf(Regions, p.Enum("region", "bottom", Regions)); if (c.Region < 0) c.Region = 1;
                c.Fps = p.Num("fps", 5);
                c.Smooth = Math.Max(0, p.Num("smooth", 0.3));
                c.Sat = p.Num("saturation", 1.4);
                c.Gain = p.Num("brightness", 1.3);
                c.Floor = p.Num("floor", 0);
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            EffectState st = ctx.State;
            LedPoint[] leds = ctx.Leds;
            byte[] rgb = ctx.Rgb;
            int n = leds.Length;
            if (st.A == null || st.A.Length != n * 3) st.A = new double[n * 3];
            ScreenSampler.Touch(c.Fps);
            bool have = ScreenSampler.CopyGrid(c.Grid);
            double a = c.Smooth <= 0 ? 1.0 : 1.0 - Math.Exp(-ctx.Dt / c.Smooth);   // by time, not a step of dt / Smooth a frame
            int gw = ScreenSampler.GridW, gh = ScreenSampler.GridH;
            double y0, y1;
            switch (c.Region)
            {
                case 0: y0 = 0; y1 = 1; break;
                case 2: y0 = 0; y1 = 0.3; break;
                case 3: y0 = 0.3; y1 = 0.7; break;
                default: y0 = 0.7; y1 = 1; break;
            }
            for (int i = 0; i < n; i++)
            {
                double r = 0, g = 0, b = 0;
                if (have)
                {
                    double gx = leds[i].X * (gw - 1);
                    double gy = (y0 + leds[i].PY * (y1 - y0)) * (gh - 1);
                    Bilinear(c.Grid, gw, gh, gx, gy, out r, out g, out b);
                    // saturation boost around the grey axis, then gain
                    double lum = 0.3 * r + 0.59 * g + 0.11 * b;
                    r = lum + (r - lum) * c.Sat; g = lum + (g - lum) * c.Sat; b = lum + (b - lum) * c.Sat;
                    r *= c.Gain; g *= c.Gain; b *= c.Gain;
                    if (c.Floor > 0) { double f = c.Floor * 255; if (r < f) r = f; if (g < f) g = f; if (b < f) b = f; }
                }
                int o = i * 3;
                st.A[o] += (r - st.A[o]) * a; st.A[o + 1] += (g - st.A[o + 1]) * a; st.A[o + 2] += (b - st.A[o + 2]) * a;
                rgb[o] = EffectSupport.ClampByte((int)st.A[o]); rgb[o + 1] = EffectSupport.ClampByte((int)st.A[o + 1]); rgb[o + 2] = EffectSupport.ClampByte((int)st.A[o + 2]);
            }
        }

        static void Bilinear(byte[] grid, int w, int h, double x, double y, out double r, out double g, out double b)
        {
            if (x < 0) x = 0; if (y < 0) y = 0; if (x > w - 1) x = w - 1; if (y > h - 1) y = h - 1;
            int x0 = (int)x, y0 = (int)y, x1 = Math.Min(w - 1, x0 + 1), y1 = Math.Min(h - 1, y0 + 1);
            double fx = x - x0, fy = y - y0;
            int o00 = (y0 * w + x0) * 3, o10 = (y0 * w + x1) * 3, o01 = (y1 * w + x0) * 3, o11 = (y1 * w + x1) * 3;
            r = Lerp2(grid[o00], grid[o10], grid[o01], grid[o11], fx, fy);
            g = Lerp2(grid[o00 + 1], grid[o10 + 1], grid[o01 + 1], grid[o11 + 1], fx, fy);
            b = Lerp2(grid[o00 + 2], grid[o10 + 2], grid[o01 + 2], grid[o11 + 2], fx, fy);
        }

        static double Lerp2(double a, double b, double c, double d, double fx, double fy)
        {
            double top = a + (b - a) * fx, bottom = c + (d - c) * fx;
            return top + (bottom - top) * fy;
        }
    }
}
