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
    // Space: plain functions of the time, round their middle on a keyboard or a matrix and along a strip with a form of
    // their own.

    /// <summary>Galaxy: arms full of stars wind round a bright core. Along a strip the stars stream past at different speeds.</summary>
    public class GalaxyEffect : SceneEffect
    {
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Colors("colors", "Colors", new[] { "#fff0c0", "#b080ff", "#3050ff", "#180c50" }, "Colors from the core to the rim.").InGroup("Colors"),
            EffectSupport.Background("#000006", "Color of the space around it."),
            EffectSupport.Speed(1.0, "How fast the galaxy turns."),
            ParamSpec.Number("arms", "Arms", 2, 1, 5, 1, "", "How many arms the galaxy has.").InGroup("Shape").OnArea(),
            ParamSpec.Number("wind", "Winding", 1.1, 0.2, 3, 0.1, "", "How far the arms wind round the core.").InGroup("Shape").OnArea(),
            ParamSpec.Number("stars", "Stars", 0.6, 0, 1, 0.01, "", "How much the stars twinkle in it.").InGroup("Shape")
        };
        class Cfg : SceneConfig { public double Arms, Wind, Stars; }
        public override string Id { get { return "galaxy"; } }
        public override string Name { get { return "Galaxy"; } }
        public override string Description { get { return "Arms full of stars wind slowly round a bright core."; } }
        public override ParamSpec[] Params { get { return _params; } }
        protected override SceneConfig New() { return new Cfg(); }

        protected override void Start(RenderContext ctx, SceneConfig scene, EffectParams p) { var c = (Cfg)scene; c.Arms = Int(p, "arms"); c.Wind = Num(p, "wind"); c.Stars = Num(p, "stars"); }

        protected override void Paint(RenderContext ctx, SceneConfig scene, LedPoint[] leds)
        {
            var c = (Cfg)scene;
            double t = ctx.T * c.Speed, rim = 0.5 * c.Aspect * 0.92;
            for (int i = 0; i < leds.Length; i++)
            {
                double u = (leds[i].X - 0.5) * c.Aspect, v = c.Strip ? 0 : (leds[i].Y - 0.5) * 1.5, r = Math.Sqrt(u * u + v * v), far = Math.Min(1, r / rim), light;   // seen at a slant: flatter than it is wide
                double twinkle = 0.5 + 0.5 * Math.Sin(t * (2 + 3 * SceneKit.Hash(i, 3)) + 40 * SceneKit.Hash(i, 8));
                if (c.Single) { far = 0.3 + 0.3 * Math.Sin(t * 0.7); light = 0.6 + 0.4 * ((1 - c.Stars) * Math.Sin(t * 0.43 + 1) + c.Stars * (2 * twinkle - 1)); }
                else if (c.Strip) light = Math.Max(0.25 * (1 - far), Stream(leds[i].X, t, c.Stars));
                else
                {
                    double arm = 0.5 + 0.5 * Math.Cos(c.Arms * Math.Atan2(v, u) + c.Arms * c.Wind * Math.Log(r + 0.08) * 1.6 + t * 0.55);
                    light = (Math.Pow(arm, 1.8) * (1 - far * far) + Math.Exp(-r * r * 22)) * (1 - c.Stars * 0.65 * (1 - twinkle) * Math.Min(1, far * 3));
                }
                double k = ColorMath.Clamp01(light);
                ColorMath.GradientClamped(c.Colors, far, c.Rgb3, 0);
                SceneKit.Put(ctx.Rgb, i, c.Bg[0] + (c.Rgb3[0] - c.Bg[0]) * k, c.Bg[1] + (c.Rgb3[1] - c.Bg[1]) * k, c.Bg[2] + (c.Rgb3[2] - c.Bg[2]) * k);
            }
        }

        /// <summary>A strip's stars: three layers of them, each at its own pace - the near ones are bright and pass fast.</summary>
        static double Stream(double x, double t, double stars)
        {
            double light = 0;
            for (int n = 0; n < 3; n++)
            {
                double at = x * 26 + t * (0.8 + 1.1 * n), cell = Math.Floor(at);
                if (SceneKit.Hash((int)cell, 100 + n) < 0.2 + 0.25 * stars) light = Math.Max(light, ColorMath.SmoothStep(1.5 - Math.Abs(at - cell - 0.5) * 2.4) * (0.45 + 0.27 * n));
            }
            return light;
        }
    }

    /// <summary>Supernova: a star swells, falls in on itself and bursts; a ring of light flies out, and what is left glows away.</summary>
    public class SupernovaEffect : SceneEffect, IOverKeys
    {
        static readonly ParamSpec[] _params =
        {
            SceneKit.Colors(new[] { "#ff8020", "#40a0ff", "#ff3080" }),
            ParamSpec.Color("flash", "Flash color", "#ffffff", "Color of the burst.").InGroup("Colors"),
            EffectSupport.Background("#000004", "Color of the space around the star."),
            EffectSupport.Speed(1.0, "How fast it all goes."),
            ParamSpec.Number("pause", "Pause", 1, 0, 10, 0.5, "s", "How long it stays dark before the next star is born.").InGroup("Motion")
        };
        class Cfg : SceneConfig { public int[] Flash; public double Pause, Reach; }
        public override string Id { get { return "supernova"; } }
        public override string Name { get { return "Supernova"; } }
        public override string Description { get { return "A star swells, falls in on itself and bursts, and a ring of light flies out from it."; } }
        public override ParamSpec[] Params { get { return _params; } }
        protected override SceneConfig New() { return new Cfg(); }
        const double Grow = 3.2, Fall = 0.5, Blast = 3.2;   // seconds, at speed 1

        public override double CycleSeconds(EffectParams p, ZoneInfo zone)
        {
            int n = Math.Min(ParamSpec.MaxColors, p.Colors("colors", (string[])_params[0].Default).Count);
            return n * ((Grow + Fall + Blast) / Num(p, "speed") + Num(p, "pause"));
        }

        protected override void Start(RenderContext ctx, SceneConfig scene, EffectParams p) { var c = (Cfg)scene; c.Flash = Color(p, "flash"); c.Pause = Num(p, "pause"); c.Reach = 0.5 * Math.Sqrt(c.Aspect * c.Aspect + (c.Strip ? 0 : 1)); }

        protected override void Paint(RenderContext ctx, SceneConfig scene, LedPoint[] leds)
        {
            var c = (Cfg)scene;
            double pass = (Grow + Fall + Blast) / c.Speed + c.Pause, at = ctx.T / pass; long n = (long)Math.Floor(at); int star0 = (int)(n % c.Colors.Count);
            double t = (at - n) * pass * c.Speed, star = 0, ring = -1, left = 0, flash = 0;
            int[] col = c.Colors[star0];
            if (t < Grow) star = 0.12 + 0.5 * ColorMath.SmoothStep(t / Grow) * (1 + 0.06 * Math.Sin(t * 14) * t / Grow);
            else if (t < Grow + Fall) star = 0.62 * (1 - ColorMath.SmoothStep((t - Grow) / Fall)) + 0.03;
            else if (t < Grow + Fall + Blast) { double f = (t - Grow - Fall) / Blast; ring = Math.Sqrt(f) * 1.15; left = (1 - f) * (1 - f); flash = Math.Exp(-f * 9); }
            for (int i = 0; i < leds.Length; i++)
            {
                double u = (leds[i].X - 0.5) * c.Aspect, v = c.Strip ? 0 : leds[i].Y - 0.5, r = Math.Sqrt(u * u + v * v), d = r / c.Reach, lvl, white;
                if (ring < 0)
                {
                    lvl = star <= 0 ? 0 : c.Single ? star * 1.5 : ColorMath.SmoothStep((star * 0.62 - r) / 0.16 + 0.5);
                    white = ColorMath.Clamp01(1 - r / Math.Max(0.02, star * 0.35)) * (t > Grow ? 1 : 0.35);
                }
                else
                {
                    double shell = c.Single ? 0.6 * left : ColorMath.SmoothStep(1 - Math.Abs(d - ring) / 0.16) * Math.Min(1, left * 2.2), dust = !c.Single && d < ring ? left * 0.55 * SceneKit.Noise(u * 5 + star0 * 7, v * 5 + 3) : 0;
                    lvl = Math.Max(flash, Math.Max(shell, dust)); white = Math.Max(flash, shell * 0.4 * left);
                }
                lvl = Math.Min(1, lvl);
                SceneKit.Put(ctx.Rgb, i, Mix(c, col, 0, white, lvl), Mix(c, col, 1, white, lvl), Mix(c, col, 2, white, lvl));
            }
        }

        static double Mix(Cfg c, int[] col, int ch, double white, double lvl) { return c.Bg[ch] + (col[ch] + (c.Flash[ch] - col[ch]) * white - c.Bg[ch]) * lvl; }
    }

    /// <summary>Solar flares: the seething face of a sun with tongues of fire that shoot out of its rim. Along a strip the fire flares up here and there.</summary>
    public class SolarFlaresEffect : SceneEffect
    {
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Colors("colors", "Colors", new[] { "#500800", "#e03000", "#ff9a10", "#fff4b0" }, "Colors from the coolest to the hottest.").InGroup("Colors"),
            EffectSupport.Background("#040006", "Color of the space around the sun.").OnArea(),
            EffectSupport.Speed(1.0, "How fast the sun seethes."),
            SceneKit.Size(0.62, 0.3, 1.2).OnArea(),
            ParamSpec.Number("flares", "Flares", 0.6, 0, 1, 0.01, "", "How far the flares shoot out.").InGroup("Shape")
        };
        class Cfg : SceneConfig { public double Size, Flares; }
        public override string Id { get { return "solarFlares"; } }
        public override string Name { get { return "Solar flares"; } }
        public override string Description { get { return "The seething face of a sun, with tongues of fire that shoot out of its rim."; } }
        public override ParamSpec[] Params { get { return _params; } }
        protected override SceneConfig New() { return new Cfg(); }

        protected override void Start(RenderContext ctx, SceneConfig scene, EffectParams p) { var c = (Cfg)scene; c.Size = Num(p, "size"); c.Flares = Num(p, "flares"); }

        protected override void Paint(RenderContext ctx, SceneConfig scene, LedPoint[] leds)
        {
            var c = (Cfg)scene;
            double t = ctx.T * c.Speed * (c.Single ? 1.6 : 0.7);
            for (int i = 0; i < leds.Length; i++)
            {
                double u = (leds[i].X - 0.5) * c.Aspect, v = c.Strip ? 0 : leds[i].Y - 0.5, hot, k = 1;
                double grain = 0.6 * SceneKit.Noise(u * 4 + t * 0.6, v * 4 - t * 0.5 + 12) + 0.4 * SceneKit.Noise(u * 8 - t, v * 8 + t * 0.7);
                if (c.Strip || c.Single) hot = 0.15 + 0.4 * grain + c.Flares * 1.3 * Math.Max(0, SceneKit.Noise(u * 2.2 + 60, t * 0.9) - 0.55) / 0.45;
                else
                {
                    double r = Math.Sqrt(u * u + v * v), disc = c.Size * 0.5;
                    if (r < disc) hot = 0.4 + 0.6 * grain + 0.15 * (1 - r / disc);
                    else
                    {
                        // the flares: where the rim is restless, and how far its fire reaches there - the same from 0 to a full turn
                        double f = SceneKit.Noise(u / r * 2.2 + 30, v / r * 2.2 + t * 0.55 + 30), up = (r - disc) / (disc * (0.18 + c.Flares * 3.2 * Math.Max(0, f - 0.42)));
                        hot = 0.75 * (1 - up) * (0.6 + 0.4 * grain); k = ColorMath.SmoothStep((1 - up) * 1.6);
                    }
                }
                ColorMath.GradientClamped(c.Colors, ColorMath.Clamp01(hot), c.Rgb3, 0);
                SceneKit.Put(ctx.Rgb, i, c.Bg[0] + (c.Rgb3[0] - c.Bg[0]) * k, c.Bg[1] + (c.Rgb3[1] - c.Bg[1]) * k, c.Bg[2] + (c.Rgb3[2] - c.Bg[2]) * k);
            }
        }
    }
}
