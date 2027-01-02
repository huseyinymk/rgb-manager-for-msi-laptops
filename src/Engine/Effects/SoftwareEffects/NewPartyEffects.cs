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
    // Parties and things: what pops, bounces, burns and fills. Physics in the scene's own units: a place across 0..1, a
    // height 0 (the top edge) to 1 (the bottom).

    /// <summary>Popcorn: kernels leap out of the pan, burst into white puffs and fall back. Along a strip they pop here and there.</summary>
    public class PopcornEffect : SceneEffect, IOverKeys
    {
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Color("kernel", "Kernel color", "#ffa000", "Color of a kernel before it pops.").InGroup("Colors"),
            ParamSpec.Color("puff", "Puff color", "#fff4d0", "Color of a kernel that has popped.").InGroup("Colors"),
            EffectSupport.Background("#140400", "Color of the pan."),
            EffectSupport.Speed(1.0, "How fast everything goes."),
            ParamSpec.Number("rate", "Pops", 5, 0.5, 20, 0.5, "/s", "How many kernels pop a second.").InGroup("Motion")
        };
        const int Most = 40;
        class Cfg : SceneConfig { public int[] Kernel, Puff; public double Rate, Due; public int Next; public readonly double[] X = new double[Most], Y = new double[Most], Vx = new double[Most], Vy = new double[Most], Age = new double[Most]; }
        public override string Id { get { return "popcorn"; } }
        public override string Name { get { return "Popcorn"; } }
        public override string Description { get { return "Kernels leap out of the pan, burst into white puffs and fall back."; } }
        public override ParamSpec[] Params { get { return _params; } }
        protected override SceneConfig New() { return new Cfg(); }
        const double Life = 1.5, Pop = 0.28;   // seconds a kernel is seen, and after how many it bursts

        protected override void Start(RenderContext ctx, SceneConfig scene, EffectParams p)
        {
            var c = (Cfg)scene;
            c.Kernel = Color(p, "kernel"); c.Puff = Color(p, "puff"); c.Rate = Num(p, "rate"); c.Due = 1;
            for (int k = 0; k < Most; k++) c.Age[k] = Life;
        }

        /// <summary>A single light's pan: the background, warmed by the kernels in it.</summary>
        static double Pan(Cfg c, int ch) { return c.Bg[ch] + (c.Kernel[ch] - c.Bg[ch]) * 0.3; }

        protected override void Move(RenderContext ctx, SceneConfig scene, double seconds)
        {
            var c = (Cfg)scene; double dt = seconds * c.Speed;
            Random rnd = ctx.State.Rnd;
            for (c.Due += dt * c.Rate; c.Due >= 1; c.Due -= 1)
            {
                int k = (c.Next++ & int.MaxValue) % Most;   // the count runs over after weeks at the fastest: its place stays one of the list
                c.Age[k] = 0; c.X[k] = rnd.NextDouble(); c.Y[k] = 1.05; c.Vx[k] = (rnd.NextDouble() - 0.5) * 0.35; c.Vy[k] = -(1.3 + 0.75 * rnd.NextDouble());
            }
            for (int k = 0; k < Most; k++)
            {
                if (c.Age[k] >= Life) continue;
                c.Age[k] += dt; c.Vy[k] += 2.3 * dt; c.X[k] += c.Vx[k] * dt; c.Y[k] += c.Vy[k] * dt;
                if (c.Y[k] > 1.2) c.Age[k] = Life;
            }
        }

        protected override void Paint(RenderContext ctx, SceneConfig scene, LedPoint[] leds)
        {
            var c = (Cfg)scene;
            double key = SceneKit.KeyHeight(ctx.Zone);
            if (c.Single)
            {
                // one light: the warm pan, and a flash for every kernel that pops
                double pop = 0;
                for (int k = 0; k < Most; k++) if (c.Age[k] < Life && c.Age[k] >= Pop) pop = Math.Max(pop, Math.Exp(-(c.Age[k] - Pop) * 9));
                SceneKit.Put(ctx.Rgb, 0, Pan(c, 0) + (c.Puff[0] - Pan(c, 0)) * pop, Pan(c, 1) + (c.Puff[1] - Pan(c, 1)) * pop, Pan(c, 2) + (c.Puff[2] - Pan(c, 2)) * pop);
                return;
            }
            for (int i = 0; i < leds.Length; i++)
            {
                double r = c.Bg[0], g = c.Bg[1], b = c.Bg[2];
                for (int k = 0; k < Most; k++)
                {
                    if (c.Age[k] >= Life) continue;
                    double burst = c.Age[k] < Pop ? 0 : Math.Min(1, (c.Age[k] - Pop) / 0.07), size = key * (0.6 + 0.75 * burst);
                    double du = (leds[i].X - c.X[k]) * c.Aspect, dv = c.Strip ? 0 : leds[i].Y - c.Y[k], d = Math.Sqrt(du * du + dv * dv) / size;
                    if (d >= 1.2) continue;
                    double lvl = ColorMath.SmoothStep((1.2 - d) * 1.6) * (c.Strip ? ColorMath.SmoothStep((Life * 0.75 - c.Age[k]) * 2.5) : 1) * (burst > 0 ? 1 : 0.8);
                    r += (c.Kernel[0] + (c.Puff[0] - c.Kernel[0]) * burst - r) * lvl; g += (c.Kernel[1] + (c.Puff[1] - c.Kernel[1]) * burst - g) * lvl; b += (c.Kernel[2] + (c.Puff[2] - c.Kernel[2]) * burst - b) * lvl;
                }
                SceneKit.Put(ctx.Rgb, i, r, g, b);
            }
        }
    }

    /// <summary>Ball pit: colored balls rain down, bounce lower and lower and are thrown up again. Along a strip they fall toward one end and bounce there.</summary>
    public class BallPitEffect : SceneEffect, IOverKeys
    {
        static readonly ParamSpec[] _params =
        {
            SceneKit.Colors(new[] { "#ff2040", "#ffb000", "#20d060", "#2090ff", "#c040ff" }),
            EffectSupport.Background("#04040a", "Color behind the balls."),
            EffectSupport.Speed(1.0, "How fast the balls fall."),
            SceneKit.Count(9, 1, 24),
            ParamSpec.Number("bounce", "Bounce", 0.78, 0.4, 0.95, 0.01, "", "How much of its height a ball keeps at every bounce.").InGroup("Motion")
        };
        class Cfg : SceneConfig { public int Count; public double Bounce; public double[] X, Y, Vx, Vy, Still; }
        public override string Id { get { return "ballPit"; } }
        public override string Name { get { return "Ball pit"; } }
        public override string Description { get { return "Colored balls rain down, bounce lower and lower and are thrown up again."; } }
        public override ParamSpec[] Params { get { return _params; } }
        protected override SceneConfig New() { return new Cfg(); }
        const double Gravity = 2.4;

        protected override void Start(RenderContext ctx, SceneConfig scene, EffectParams p)
        {
            var c = (Cfg)scene;
            c.Count = Int(p, "count"); c.Bounce = Math.Sqrt(Num(p, "bounce"));   // (of its speed: the height goes by its square)
            c.X = new double[c.Count]; c.Y = new double[c.Count]; c.Vx = new double[c.Count]; c.Vy = new double[c.Count]; c.Still = new double[c.Count];
            for (int k = 0; k < c.Count; k++) { Throw(c, k, ctx.State.Rnd); c.Y[k] = -ctx.State.Rnd.NextDouble(); c.Vy[k] = 0; }
        }

        static void Throw(Cfg c, int k, Random rnd)
        {
            c.Still[k] = 0; c.Y[k] = 1; c.Vy[k] = -Math.Sqrt(2 * Gravity * (0.7 + 0.35 * rnd.NextDouble()));
            c.X[k] = 0.05 + 0.9 * rnd.NextDouble(); c.Vx[k] = (rnd.NextDouble() - 0.5) * 0.3;
        }

        protected override void Move(RenderContext ctx, SceneConfig scene, double seconds)
        {
            var c = (Cfg)scene; double dt = seconds * c.Speed;
            for (int k = 0; k < c.Count; k++)
            {
                c.Vy[k] += Gravity * dt; c.Y[k] += c.Vy[k] * dt; c.X[k] += c.Vx[k] * dt;
                if (c.X[k] < 0.02 && c.Vx[k] < 0 || c.X[k] > 0.98 && c.Vx[k] > 0) c.Vx[k] = -c.Vx[k];
                if (c.Y[k] > 1) { c.Y[k] = 1 - (c.Y[k] - 1) * c.Bounce; c.Vy[k] = -Math.Abs(c.Vy[k]) * c.Bounce; }
                if (c.Y[k] > 0.97 && Math.Abs(c.Vy[k]) < 0.35) { c.Still[k] += dt; if (c.Still[k] > 0.35 + 0.1 * k) Throw(c, k, ctx.State.Rnd); } else c.Still[k] = 0;
            }
        }

        protected override void Paint(RenderContext ctx, SceneConfig scene, LedPoint[] leds)
        {
            var c = (Cfg)scene;
            double key = SceneKit.KeyHeight(ctx.Zone);
            for (int i = 0; i < leds.Length; i++)
            {
                double r = c.Bg[0], g = c.Bg[1], b = c.Bg[2];
                for (int k = 0; k < c.Count; k++)
                {
                    double d;
                    if (c.Single) d = Math.Abs(c.Y[k] - 0.5) * 5;
                    else if (c.Strip) d = Math.Abs(leds[i].X - (1 - c.Y[k])) * c.Aspect / (key * 0.75);   // the floor is the strip's left end
                    else { double du = (leds[i].X - c.X[k]) * c.Aspect, dv = leds[i].Y - (c.Y[k] * 0.93 + 0.02); d = Math.Sqrt(du * du + dv * dv) / (key * 0.85); }
                    if (d >= 1.2) continue;
                    double lvl = ColorMath.SmoothStep((1.2 - d) * 2);
                    int[] col = c.Colors[k % c.Colors.Count];
                    r += (col[0] - r) * lvl; g += (col[1] - g) * lvl; b += (col[2] - b) * lvl;
                }
                SceneKit.Put(ctx.Rgb, i, r, g, b);
            }
        }
    }

    /// <summary>Sparkler: a burning tip wanders about and throws sparks in every direction. Along a strip it burns from one end to the other and starts anew.</summary>
    public class SparklerEffect : SceneEffect, IOverKeys
    {
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Colors("colors", "Colors", new[] { "#ffffff", "#ffe080", "#ff9020", "#801000" }, "Color of a spark from its birth until it goes out.").InGroup("Colors"),
            EffectSupport.Background("#020104", "Color of the night around it."),
            EffectSupport.Speed(1.0, "How fast the tip wanders and the sparks fly."),
            ParamSpec.Number("count", "Sparks", 40, 5, 90, 1, "", "How many sparks are in the air at once.").InGroup("Shape"),
            ParamSpec.Number("reach", "Reach", 1, 0.3, 2.5, 0.1, "×", "How far the sparks fly.").InGroup("Shape").OnRow()
        };
        class Cfg : SceneConfig { public int Count, Next; public double Reach, Due, Way; public double[] X, Y, Vx, Vy, Age, Life; }
        public override string Id { get { return "sparkler"; } }
        public override string Name { get { return "Sparkler"; } }
        public override string Description { get { return "A burning tip wanders about and throws sparks in every direction."; } }
        public override ParamSpec[] Params { get { return _params; } }
        protected override SceneConfig New() { return new Cfg(); }

        protected override void Start(RenderContext ctx, SceneConfig scene, EffectParams p)
        {
            var c = (Cfg)scene;
            c.Count = Int(p, "count"); c.Reach = Num(p, "reach");
            c.X = new double[c.Count]; c.Y = new double[c.Count]; c.Vx = new double[c.Count]; c.Vy = new double[c.Count]; c.Age = new double[c.Count]; c.Life = new double[c.Count];
            for (int k = 0; k < c.Count; k++) { c.Age[k] = 1; c.Life[k] = 1; }
        }

        /// <summary>Where the burning tip is: across in heights, from the middle, and its height.</summary>
        static void Tip(Cfg c, out double x, out double y)
        {
            y = 0.5;
            if (c.Strip) x = (SceneKit.Fract(c.Way / 7) * 1.1 - 0.55) * c.Aspect;
            else { x = 0.36 * c.Aspect * Math.Sin(c.Way * 0.9); y = 0.5 + 0.28 * Math.Sin(c.Way * 1.37 + 0.6); }
        }

        protected override void Move(RenderContext ctx, SceneConfig scene, double seconds)
        {
            var c = (Cfg)scene; double dt = seconds * c.Speed;
            Random rnd = ctx.State.Rnd;
            c.Way += dt;
            double tipX, tipY; Tip(c, out tipX, out tipY);
            for (c.Due += dt * c.Count / 0.45; c.Due >= 1; c.Due -= 1)
            {
                int k = (c.Next++ & int.MaxValue) % c.Count; double a = rnd.NextDouble() * 6.2832, v = (0.7 + 1.1 * rnd.NextDouble()) * c.Reach;
                c.X[k] = tipX; c.Y[k] = tipY; c.Vx[k] = Math.Cos(a) * v; c.Vy[k] = Math.Sin(a) * v; c.Age[k] = 0; c.Life[k] = 0.2 + 0.5 * rnd.NextDouble();
            }
            for (int k = 0; k < c.Count; k++) { if (c.Age[k] >= c.Life[k]) continue; c.Age[k] += dt; c.Vy[k] += 0.8 * dt; c.X[k] += c.Vx[k] * dt; c.Y[k] += c.Vy[k] * dt; }
        }

        protected override void Paint(RenderContext ctx, SceneConfig scene, LedPoint[] leds)
        {
            var c = (Cfg)scene;
            double key = SceneKit.KeyHeight(ctx.Zone), tipX, tipY; Tip(c, out tipX, out tipY);
            double flicker = 0.75 + 0.25 * SceneKit.Noise(c.Way * 23, 4);
            for (int i = 0; i < leds.Length; i++)
            {
                double u = (leds[i].X - 0.5) * c.Aspect, v = c.Strip ? 0.5 : leds[i].Y, r = 0, g = 0, b = 0, w = 0;
                if (c.Single) { double wild = SceneKit.Noise(c.Way * 11, 9) * (0.35 + 0.65 * Math.Min(1, c.Count / 60.0)); ColorMath.GradientClamped(c.Colors, 1 - wild, c.Rgb3, 0); ColorMath.Light(ctx.Rgb, 0, c.Bg, c.Rgb3[0] * wild, c.Rgb3[1] * wild, c.Rgb3[2] * wild, wild); continue; }
                double tip = Math.Sqrt((u - tipX) * (u - tipX) + (v - tipY) * (v - tipY)) / (key * 0.95);
                if (tip < 1.2) { double lvl = ColorMath.SmoothStep((1.2 - tip) * 1.5) * flicker; int[] col = c.Colors[0]; r = col[0] * lvl; g = col[1] * lvl; b = col[2] * lvl; w = lvl; }
                for (int k = 0; k < c.Count; k++)
                {
                    if (c.Age[k] >= c.Life[k]) continue;
                    double dv = c.Strip ? 0 : v - c.Y[k], d = Math.Sqrt((u - c.X[k]) * (u - c.X[k]) + dv * dv) / (key * 0.95);
                    if (d >= 1) continue;
                    double f = c.Age[k] / c.Life[k], lvl = (1 - d) * (1 - f * f) * (c.Strip ? 0.6 : 1);
                    ColorMath.GradientClamped(c.Colors, f, c.Rgb3, 0);
                    r += c.Rgb3[0] * lvl; g += c.Rgb3[1] * lvl; b += c.Rgb3[2] * lvl; w += lvl;
                }
                ColorMath.Light(ctx.Rgb, i * 3, c.Bg, r, g, b, w);
            }
        }
    }

    /// <summary>Soda: a glass fills up, fizzing, until the foam runs over, and is emptied again.</summary>
    public class SodaEffect : SceneEffect
    {
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Color("drink", "Drink color", "#ff5a10", "Color of the soda.").InGroup("Colors"),
            ParamSpec.Color("foam", "Foam color", "#fff0d8", "Color of the foam and the bubbles.").InGroup("Colors"),
            EffectSupport.Background("#060204", "Color of the empty glass."),
            EffectSupport.Speed(1.0, "How fast the glass is filled and emptied."),
            ParamSpec.Number("fizz", "Fizz", 0.6, 0, 1, 0.01, "", "How much the soda fizzes.").InGroup("Motion"),
            ParamSpec.Number("head", "Foam", 1.2, 0, 3, 0.1, "keys", "How high the foam stands on the soda.").InGroup("Shape").OnRow()
        };
        class Cfg : SceneConfig { public int[] Drink, Foam; public double Fizz, Head; }
        public override string Id { get { return "soda"; } }
        public override string Name { get { return "Soda"; } }
        public override string Description { get { return "A glass of soda fills up, fizzing, until the foam runs over, and is emptied again."; } }
        public override ParamSpec[] Params { get { return _params; } }
        protected override SceneConfig New() { return new Cfg(); }
        const double Pour = 5, Stand = 2.2, Drain = 1.8;   // seconds, at speed 1

        protected override void Start(RenderContext ctx, SceneConfig scene, EffectParams p) { var c = (Cfg)scene; c.Drink = Color(p, "drink"); c.Foam = Color(p, "foam"); c.Fizz = Num(p, "fizz"); c.Head = Num(p, "head") * SceneKit.KeyHeight(ctx.Zone); }

        protected override void Paint(RenderContext ctx, SceneConfig scene, LedPoint[] leds)
        {
            var c = (Cfg)scene;
            double way = ctx.T * c.Speed, t = way % (Pour + Stand + Drain), span = c.Strip ? c.Aspect : 1;   // a strip is a glass that lies on its side: it fills from the left
            double full = t < Pour ? Math.Pow(t / Pour, 0.85) : t < Pour + Stand ? 1 : 1 - ColorMath.SmoothStep((t - Pour - Stand) / Drain);
            double level = full * (span + c.Head), head = c.Head * (t < Pour + Stand ? Math.Min(1, t) : full);
            for (int i = 0; i < leds.Length; i++)
            {
                double up = c.Strip ? leds[i].X * c.Aspect : c.Single ? 0.35 : 1 - leds[i].Y, x = c.Strip ? up : leds[i].X * c.Aspect;
                double wave = 0.045 * Math.Sin(x * 6 + way * 4) * (1 - full * 0.4), over = level - up + (c.Strip ? 0 : wave);   // how far the surface stands over this LED
                double fizz = ColorMath.SmoothStep((SceneKit.Noise(x * 7, (c.Strip ? -up : leds[i].Y) * 7 + way * 5) - 1 + 0.55 * c.Fizz) / 0.12) * (c.Fizz > 0 ? 1 : 0);
                double wet = ColorMath.SmoothStep(over / 0.12 + 0.5), foam = Math.Max(wet * fizz * 0.75, wet * ColorMath.SmoothStep((head - over) / 0.1 + 0.5) * (c.Head > 0 ? 1 : 0) * (0.8 + 0.2 * SceneKit.Noise(x * 9, way * 3)));
                if (c.Single) { wet = 0.15 + 0.85 * full; foam = Math.Max(fizz * 0.8, t > Pour - 0.5 && t < Pour + Stand ? 0.6 : 0); }
                double r = c.Drink[0] + (c.Foam[0] - c.Drink[0]) * foam, g = c.Drink[1] + (c.Foam[1] - c.Drink[1]) * foam, b = c.Drink[2] + (c.Foam[2] - c.Drink[2]) * foam;
                SceneKit.Put(ctx.Rgb, i, c.Bg[0] + (r - c.Bg[0]) * wet, c.Bg[1] + (g - c.Bg[1]) * wet, c.Bg[2] + (b - c.Bg[2]) * wet);
            }
        }
    }

    /// <summary>Light swords: two blades of light swing at each other and flash where they clash. Along a strip they come from both ends and meet between them.</summary>
    public class LightSwordsEffect : SceneEffect, IOverKeys
    {
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Color("first", "Left blade", "#2080ff", "Color of the left blade.").InGroup("Colors"),
            ParamSpec.Color("second", "Right blade", "#ff1818", "Color of the right blade.").InGroup("Colors"),
            ParamSpec.Color("flash", "Flash color", "#ffffff", "Color of the flash where the blades clash.").InGroup("Colors"),
            EffectSupport.Background("#000000", "Color of the zone around the blades."),
            EffectSupport.Speed(1.0, "How fast the blades are swung.")
        };
        class Cfg : SceneConfig { public int[] First, Second, Flash; }
        public override string Id { get { return "lightSwords"; } }
        public override string Name { get { return "Light swords"; } }
        public override string Description { get { return "Two blades of light swing at each other and flash where they clash."; } }
        public override ParamSpec[] Params { get { return _params; } }
        protected override SceneConfig New() { return new Cfg(); }

        protected override void Start(RenderContext ctx, SceneConfig scene, EffectParams p) { var c = (Cfg)scene; c.First = Color(p, "first"); c.Second = Color(p, "second"); c.Flash = Color(p, "flash"); }

        protected override void Paint(RenderContext ctx, SceneConfig scene, LedPoint[] leds)
        {
            var c = (Cfg)scene;
            // blow after blow (0.9 s each): the blades draw back, swing and clash at its end, each time in another place
            double at = ctx.T * c.Speed / 0.9, f = SceneKit.Fract(at); int n = (int)((long)Math.Floor(at) % 100000);
            double close = f < 0.45 ? 1 - ColorMath.SmoothStep(f / 0.45) : Math.Pow((f - 0.45) / 0.55, 2.2);   // 1 = the blades touch
            double spark = Math.Exp(-f * 7) * (at >= 1 ? 1 : 0), where = Place(f < 0.45 ? n : n + 1), key = SceneKit.KeyHeight(ctx.Zone);
            double hum = 0.92 + 0.08 * Math.Sin(ctx.T * 37);
            double far = 0.5 * c.Aspect * 0.92, mx = (where - 0.5) * 0.5 * c.Aspect, my = 0.28 + 0.3 * SceneKit.Hash(f < 0.45 ? n : n + 1, 5);   // the hilts stand below the bottom edge; the blades cross at (mx, my)
            for (int i = 0; i < leds.Length; i++)
            {
                double u = (leds[i].X - 0.5) * c.Aspect, v = leds[i].Y, a, b, s;
                if (c.Single) { a = 0.35 + 0.35 * Math.Sin(ctx.T * c.Speed * 1.7); b = 0.7 - a; s = spark; }
                else if (c.Strip)
                {
                    double tip = where * close + 0.12 * (1 - close), tip2 = (1 - where) * close + 0.12 * (1 - close);   // how far each reaches from its end
                    a = ColorMath.SmoothStep((tip - leds[i].X) * 26 + 0.5); b = ColorMath.SmoothStep((tip2 - (1 - leds[i].X)) * 26 + 0.5);
                    s = ColorMath.SmoothStep(1.1 - Math.Abs(leds[i].X - Place(n)) * c.Aspect / (key * 2.2)) * spark;
                }
                else
                {
                    a = Blade(u, v, -far, 1.12, mx, my, 1 - close, -1, key); b = Blade(u, v, far, 1.12, mx, my, 1 - close, 1, key);
                    double cx = (Place(n) - 0.5) * 0.5 * c.Aspect, cy = 0.28 + 0.3 * SceneKit.Hash(n, 5);
                    s = ColorMath.SmoothStep(1.2 - Math.Sqrt((u - cx) * (u - cx) + (v - cy) * (v - cy)) / (key * (1.2 + 2.2 * (1 - spark)))) * spark;
                }
                a *= hum; b *= hum;
                double r = c.First[0] * a + c.Second[0] * b, g = c.First[1] * a + c.Second[1] * b, bl = c.First[2] * a + c.Second[2] * b, w = a + b;
                r += (c.Flash[0] - r) * s; g += (c.Flash[1] - g) * s; bl += (c.Flash[2] - bl) * s;
                ColorMath.Light(ctx.Rgb, i * 3, c.Bg, r, g, bl, Math.Max(w, s));
            }
        }

        /// <summary>Where the blades of a blow clash, across 0..1.</summary>
        static double Place(int blow) { return 0.32 + 0.36 * SceneKit.Hash(blow, 41); }

        /// <summary>A blade from its hilt (hx, hy) through the place of the clash, swung back by `open` to its own side.</summary>
        static double Blade(double u, double v, double hx, double hy, double mx, double my, double open, int side, double key)
        {
            double a = Math.Atan2(my - hy, mx - hx) + side * open * 0.75, dx = Math.Cos(a), dy = Math.Sin(a), along = (u - hx) * dx + (v - hy) * dy;
            double length = Math.Sqrt((mx - hx) * (mx - hx) + (my - hy) * (my - hy)) * 1.35, end = Math.Max(0, Math.Min(length, along));
            double ox = u - hx - dx * end, oy = v - hy - dy * end;
            return ColorMath.SmoothStep(1.35 - Math.Sqrt(ox * ox + oy * oy) / (key * 0.72));
        }
    }

    /// <summary>Traffic light: red, red and amber, green, amber - each lamp has a third of the device.</summary>
    public class TrafficLightEffect : SceneEffect
    {
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Color("red", "Red lamp", "#ff0800", "Color of the first lamp.").InGroup("Colors"),
            ParamSpec.Color("amber", "Amber lamp", "#ffa000", "Color of the middle lamp.").InGroup("Colors"),
            ParamSpec.Color("green", "Green lamp", "#00e040", "Color of the last lamp.").InGroup("Colors"),
            ParamSpec.Number("unlit", "Lamps that are off", 0.06, 0, 0.5, 0.01, "", "How much light a lamp shows while it is off.").InGroup("Colors").OnRow(),
            ParamSpec.Number("stop", "Red time", 5, 1, 60, 1, "s", "How long the light is red.").InGroup("Motion"),
            ParamSpec.Number("go", "Green time", 5, 1, 60, 1, "s", "How long the light is green.").InGroup("Motion"),
            ParamSpec.Enum("order", "Order", "right", Orders, OrderLabels, "Which way the lamps stand.").InGroup("Shape").OnArea()
        };
        static string[] Orders { get { return new[] { "right", "down" }; } }
        static string[] OrderLabels { get { return new[] { "Side by side", "One above the other" }; } }
        class Cfg : SceneConfig { public int[][] Lamp; public double Unlit, Stop, Go; public bool Down; public readonly double[] On = new double[3]; }
        public override string Id { get { return "trafficLight"; } }
        public override string Name { get { return "Traffic light"; } }
        public override string Description { get { return "Red, red and amber, green, amber: each lamp has a third of the device."; } }
        public override ParamSpec[] Params { get { return _params; } }
        protected override SceneConfig New() { return new Cfg(); }
        const double Ready = 1.2, Amber = 2;   // seconds of red and amber together, and of amber alone
        public override double CycleSeconds(EffectParams p, ZoneInfo zone) { return Num(p, "stop") + Ready + Num(p, "go") + Amber; }

        protected override void Start(RenderContext ctx, SceneConfig scene, EffectParams p)
        {
            var c = (Cfg)scene;
            c.Lamp = new[] { Color(p, "red"), Color(p, "amber"), Color(p, "green") };
            c.Unlit = Num(p, "unlit"); c.Stop = Num(p, "stop"); c.Go = Num(p, "go"); c.Down = Choice(p, "order") == "down";
        }

        protected override void Paint(RenderContext ctx, SceneConfig scene, LedPoint[] leds)
        {
            var c = (Cfg)scene;
            double t = ctx.T % (c.Stop + Ready + c.Go + Amber);
            c.On[0] = Lit(t, 0, c.Stop + Ready); c.On[1] = Math.Max(Lit(t, c.Stop, c.Stop + Ready), Lit(t, c.Stop + Ready + c.Go, c.Stop + Ready + c.Go + Amber)); c.On[2] = Lit(t, c.Stop + Ready, c.Stop + Ready + c.Go);
            for (int i = 0; i < leds.Length; i++)
            {
                int n; double k;
                if (c.Single) { n = c.On[2] > 0 ? 2 : c.On[1] > 0 ? 1 : 0; k = 1; }
                else
                {
                    double at = (c.Down && !c.Strip ? leds[i].Y : leds[i].X) * 3; n = Math.Max(0, Math.Min(2, (int)at));
                    double edge = Math.Abs(at - n - 0.5) * 2; k = (c.Unlit + (1 - c.Unlit) * c.On[n]) * (c.Down && !c.Strip ? 1 : ColorMath.SmoothStep((1.04 - edge) * 5));   // a dark gap between two lamps
                }
                ColorMath.Set(ctx.Rgb, i * 3, c.Lamp[n], k);
            }
        }

        /// <summary>A lamp that is on from one moment to another: it glows up and goes out within a tenth of a second.</summary>
        static double Lit(double t, double from, double to) { return Math.Min(ColorMath.Clamp01((t - from) / 0.1 + (from == 0 ? 1 : 0)), ColorMath.Clamp01((to - t) / 0.1)); }
    }

    /// <summary>Loading: a ring that chases its tail, a bar that fills in fits and starts, or three dots that take turns.</summary>
    public class LoadingEffect : SceneEffect, IOverKeys
    {
        static readonly string[] Styles = { "ring", "bar", "dots" }, StyleLabels = { "Ring", "Bar", "Dots" };
        static readonly ParamSpec[] _params =
        {
            SceneKit.Color("#00b0ff"),
            EffectSupport.Background("#02060c", "Color of the zone behind it."),
            EffectSupport.Speed(1.0, "How fast it goes."),
            ParamSpec.Enum("style", "Style", "ring", Styles, StyleLabels, "A ring that chases its tail, a bar that fills or dots that take turns. A strip shows the bar.").InGroup("Shape").OptionsOnArea("ring")
        };
        class Cfg : SceneConfig { public int[] Color; public string Style; }
        public override string Id { get { return "loading"; } }
        public override string Name { get { return "Loading"; } }
        public override string Description { get { return "A ring that chases its tail, a bar that fills or dots that take turns."; } }
        public override ParamSpec[] Params { get { return _params; } }
        protected override SceneConfig New() { return new Cfg(); }
        const double Ring = 1.3, Fill = 5.5, Dots = 1.8;   // seconds of a round, at speed 1

        static string StyleOn(string style, ZoneInfo zone) { return style == "ring" && zone != null && !zone.Is2D ? "bar" : style; }

        public override double CycleSeconds(EffectParams p, ZoneInfo zone)
        {
            string style = StyleOn(Choice(p, "style"), zone);
            return (style == "ring" ? Ring : style == "bar" ? Fill : Dots) / Num(p, "speed");
        }

        protected override void Start(RenderContext ctx, SceneConfig scene, EffectParams p) { var c = (Cfg)scene; c.Color = Color(p, "color"); c.Style = StyleOn(Choice(p, "style"), ctx.Zone); }

        protected override void Paint(RenderContext ctx, SceneConfig scene, LedPoint[] leds)
        {
            var c = (Cfg)scene;
            double t = ctx.T * c.Speed, key = SceneKit.KeyHeight(ctx.Zone);
            double f = SceneKit.Fract(t / (c.Style == "ring" ? Ring : c.Style == "bar" ? Fill : Dots)), done = f < 0.82 ? Progress(f / 0.82) : 1, end = f < 0.82 ? 0 : Math.Sin((f - 0.82) / 0.18 * Math.PI * 2) * 0.5 + 0.5;
            for (int i = 0; i < leds.Length; i++)
            {
                double u = (leds[i].X - 0.5) * c.Aspect, v = c.Strip ? 0 : leds[i].Y - 0.5, k;
                if (c.Style == "ring")
                {
                    double r = Math.Sqrt(u * u + v * v), behind = SceneKit.Fract(f - Math.Atan2(v, u) / (2 * Math.PI));
                    k = ColorMath.SmoothStep(1.4 - Math.Abs(r - 0.34) / (key * 0.75)) * (0.06 + 0.94 * Math.Pow(1 - behind, 1.6));
                }
                else if (c.Style == "bar")
                {
                    if (c.Single) k = f < 0.82 ? 0.1 + 0.75 * done : end;
                    else
                    {
                        double bar = c.Strip ? 1 : ColorMath.SmoothStep(1.6 - Math.Abs(v) / key);   // the two rows in the middle
                        k = bar * (f < 0.82 ? ColorMath.SmoothStep((done * 1.04 - leds[i].X) * 22 + 0.5) * 0.94 + 0.06 : 0.06 + 0.94 * end);
                    }
                }
                else
                {
                    k = 0;
                    for (int n = 0; n < 3; n++)
                    {
                        double beat = Math.Max(0, Math.Sin(2 * Math.PI * (f - n * 0.16))), d = c.Single ? (n == 1 ? 0 : 9) : Math.Sqrt((u - (n - 1) * 3 * key) * (u - (n - 1) * 3 * key) + v * v) / (key * (0.75 + 0.45 * beat));
                        k = Math.Max(k, ColorMath.SmoothStep(1.3 - d) * (0.2 + 0.8 * beat));
                    }
                }
                SceneKit.Put(ctx.Rgb, i, c.Bg[0] + (c.Color[0] - c.Bg[0]) * k, c.Bg[1] + (c.Color[1] - c.Bg[1]) * k, c.Bg[2] + (c.Color[2] - c.Bg[2]) * k);
            }
        }

        /// <summary>How far a bar has come that stops here and there on its way, as they do.</summary>
        static double Progress(double f)
        {
            double at = f * 5, n = Math.Floor(at), step = at - n;
            return Math.Min(1, (Mark((int)n) + (Mark((int)n + 1) - Mark((int)n)) * ColorMath.SmoothStep(step / 0.6)));
        }

        static double Mark(int n) { return n <= 0 ? 0 : n == 1 ? 0.17 : n == 2 ? 0.46 : n == 3 ? 0.58 : n == 4 ? 0.91 : 1; }
    }

    /// <summary>Balance: beads roll to and fro as the device seems to be tilted, knock against each other and come to rest at the low end.</summary>
    public class BalanceEffect : SceneEffect, IOverKeys
    {
        static readonly ParamSpec[] _params =
        {
            SceneKit.Colors(new[] { "#00e0ff", "#4060ff", "#ff40c0", "#ffb020" }),
            EffectSupport.Background("#02030a", "Color of the groove the beads roll in.").OnRow(),
            EffectSupport.Speed(1.0, "How fast the device tilts and the beads roll."),
            ParamSpec.Number("count", "Beads", 7, 1, 16, 1, "", "How many beads roll in a row.").InGroup("Shape")
        };
        const int MostRows = 8;
        class Cfg : SceneConfig { public int Count, Rows; public double Way, Bead; public double[] X, V; }
        public override string Id { get { return "balance"; } }
        public override string Name { get { return "Balance"; } }
        public override string Description { get { return "Beads roll to and fro as if the device were tilted, and knock against each other."; } }
        public override ParamSpec[] Params { get { return _params; } }
        protected override SceneConfig New() { return new Cfg(); }

        protected override void Start(RenderContext ctx, SceneConfig scene, EffectParams p)
        {
            var c = (Cfg)scene;
            c.Count = Int(p, "count"); c.Rows = ctx.Zone.Is2D ? Math.Max(1, Math.Min(MostRows, ctx.Zone.Rows)) : 1;
            c.Bead = Math.Min(0.9 / c.Count, (c.Single ? 0.12 : SceneKit.KeyHeight(ctx.Zone) / c.Aspect) * 1.02);   // as wide as a key, and never more than the row holds
            c.X = new double[c.Count * c.Rows]; c.V = new double[c.X.Length];
            for (int k = 0; k < c.X.Length; k++) c.X[k] = (k % c.Count + 0.5) / c.Count;
        }

        protected override void Paint(RenderContext ctx, SceneConfig scene, LedPoint[] leds)
        {
            var c = (Cfg)scene;
            double left = SceneKit.Dt(ctx) * c.Speed;
            // in steps of a 120th of a second at the most: a bead must not jump over its neighbor
            while (left > 1e-9) { double dt = Math.Min(left, 1 / 120.0); left -= dt; c.Way += dt; Roll(c, dt); }
            for (int i = 0; i < leds.Length; i++)
            {
                int row = c.Rows > 1 ? Math.Max(0, Math.Min(c.Rows - 1, leds[i].Row)) : 0;
                double r = c.Bg[0], g = c.Bg[1], b = c.Bg[2];
                for (int k = 0; k < c.Count; k++)
                {
                    double d = Math.Abs(leds[i].X - c.X[row * c.Count + k]) / (c.Bead * (c.Single ? 1 : 0.6));
                    if (d >= 1.2) continue;
                    double lvl = ColorMath.SmoothStep((1.2 - d) * 2);
                    int[] col = c.Colors[k % c.Colors.Count];
                    r += (col[0] - r) * lvl; g += (col[1] - g) * lvl; b += (col[2] - b) * lvl;
                }
                SceneKit.Put(ctx.Rgb, i, r, g, b);
            }
        }

        static void Roll(Cfg c, double dt)
        {
            double tilt = 1.5 * (Math.Sin(c.Way * 0.83) + 0.6 * Math.Sin(c.Way * 0.83 * 1.618 + 1));
            for (int row = 0; row < c.Rows; row++)
            {
                int o = row * c.Count; double drag = 0.55 + 0.12 * row;   // every row's groove is a little rougher than the one above
                for (int k = 0; k < c.Count; k++) { c.V[o + k] += (tilt - c.V[o + k] * drag) * dt; c.X[o + k] += c.V[o + k] * dt; }
                if (c.X[o] < c.Bead / 2) { c.X[o] = c.Bead / 2; c.V[o] = Math.Abs(c.V[o]) * 0.45; }
                for (int k = 1; k < c.Count; k++) Knock(c, o + k - 1, o + k, true);
                int last = o + c.Count - 1;
                if (c.X[last] > 1 - c.Bead / 2) { c.X[last] = 1 - c.Bead / 2; c.V[last] = -Math.Abs(c.V[last]) * 0.45; }
                for (int k = c.Count - 1; k > 0; k--) Knock(c, o + k - 1, o + k, false);
            }
        }

        /// <summary>Two neighbors that touch hand each other their speed; the one nearer the wall just passed keeps its place.</summary>
        static void Knock(Cfg c, int a, int b, bool keepLeft)
        {
            double gap = c.X[b] - c.X[a] - c.Bead;
            if (gap >= 0) return;
            if (keepLeft) c.X[b] -= gap; else c.X[a] += gap;
            if (c.V[a] <= c.V[b]) return;
            double va = c.V[a], vb = c.V[b], mean = (va + vb) / 2, rest = (va - vb) * 0.4;
            c.V[a] = mean - rest; c.V[b] = mean + rest;
        }
    }

    /// <summary>Springs: points of light hang on springs between two walls; one is plucked, and the swing runs through all of them.</summary>
    public class SpringsEffect : SceneEffect, IOverKeys
    {
        static readonly ParamSpec[] _params =
        {
            SceneKit.Colors(new[] { "#ff4080", "#ffa030", "#40ff90", "#30a0ff" }),
            EffectSupport.Background("#020206", "Color behind the springs."),
            EffectSupport.Speed(1.0, "How fast the springs swing."),
            ParamSpec.Number("count", "Points", 9, 2, 20, 1, "", "How many points hang on the springs.").InGroup("Shape"),
            ParamSpec.Number("damping", "Damping", 0.35, 0.05, 2, 0.05, "", "How soon the springs come to rest.").InGroup("Motion")
        };
        class Cfg : SceneConfig { public int Count; public double Damping, Wait; public double[] D, V; }
        public override string Id { get { return "springs"; } }
        public override string Name { get { return "Springs"; } }
        public override string Description { get { return "Points of light hang on springs: one is plucked, and the swing runs through all of them."; } }
        public override ParamSpec[] Params { get { return _params; } }
        protected override SceneConfig New() { return new Cfg(); }

        protected override void Start(RenderContext ctx, SceneConfig scene, EffectParams p) { var c = (Cfg)scene; c.Count = Int(p, "count"); c.Damping = Num(p, "damping"); c.D = new double[c.Count]; c.V = new double[c.Count]; }

        protected override void Move(RenderContext ctx, SceneConfig scene, double seconds)
        {
            var c = (Cfg)scene; double dt = seconds * c.Speed;
            Random rnd = ctx.State.Rnd; double left = dt;
            c.Wait -= left;
            if (c.Wait <= 0) { c.V[rnd.Next(c.Count)] += (rnd.Next(2) == 0 ? 1 : -1) * (16 + 10 * rnd.NextDouble()); c.Wait = 1.6 + 1.8 * rnd.NextDouble(); }
            while (left > 1e-9)
            {
                double step = Math.Min(left, 1 / 240.0); left -= step;   // (a stiff spring needs small steps)
                for (int k = 0; k < c.Count; k++)
                {
                    double before = k > 0 ? c.D[k - 1] : 0, after = k < c.Count - 1 ? c.D[k + 1] : 0;
                    c.V[k] += ((before + after - 2 * c.D[k]) * 130 - c.D[k] * 9 - c.V[k] * c.Damping * 2) * step;
                }
                for (int k = 0; k < c.Count; k++) c.D[k] += c.V[k] * step;
            }
        }

        protected override void Paint(RenderContext ctx, SceneConfig scene, LedPoint[] leds)
        {
            var c = (Cfg)scene;
            double key = SceneKit.KeyHeight(ctx.Zone);
            double room = 0.5 / (c.Count + 1);   // on a strip a point swings along it, no farther than its neighbors let it
            for (int i = 0; i < leds.Length; i++)
            {
                double r = c.Bg[0], g = c.Bg[1], b = c.Bg[2];
                for (int k = 0; k < c.Count; k++)
                {
                    double rest = (k + 1.0) / (c.Count + 1), swing = c.D[k] / (1 + Math.Abs(c.D[k])), d;
                    if (c.Single) d = k == c.Count / 2 ? 1.1 - Math.Min(1, Math.Abs(swing) * 2.5) : 2;
                    else if (c.Strip) d = Math.Abs(leds[i].X - rest - swing * room * 2.4) * c.Aspect / (key * 0.7);
                    else { double du = (leds[i].X - rest) * c.Aspect, dv = leds[i].Y - 0.5 - swing * 0.62; d = Math.Sqrt(du * du + dv * dv) / (key * 0.85); }
                    if (d >= 1.2) continue;
                    double lvl = ColorMath.SmoothStep((1.2 - d) * 2) * (0.55 + 0.45 * Math.Min(1, Math.Abs(swing) * 3));
                    int[] col = c.Colors[k % c.Colors.Count];
                    r += (col[0] - r) * lvl; g += (col[1] - g) * lvl; b += (col[2] - b) * lvl;
                }
                SceneKit.Put(ctx.Rgb, i, r, g, b);
            }
        }
    }

    /// <summary>Two tides: two colors flow in from both sides, run over each other and draw back.</summary>
    public class TwoTidesEffect : SceneEffect
    {
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Color("first", "First color", "#ff2060", "The color that comes from the left.").InGroup("Colors"),
            ParamSpec.Color("second", "Second color", "#1060ff", "The color that comes from the right.").InGroup("Colors"),
            EffectSupport.Background("#000000", "Color of the shore between them."),
            EffectSupport.Speed(1.0, "How fast the tides come and go."),
            SceneKit.Softness(0.4).OnRow(),
            ParamSpec.Number("ripple", "Ripples", 0.5, 0, 1, 0.01, "", "How uneven the edge of a tide is.").InGroup("Shape").OnArea()
        };
        class Cfg : SceneConfig { public int[] First, Second; public double Soft, Ripple; }
        public override string Id { get { return "twoTides"; } }
        public override string Name { get { return "Two tides"; } }
        public override string Description { get { return "Two colors flow in from both sides, run over each other and draw back."; } }
        public override ParamSpec[] Params { get { return _params; } }
        protected override SceneConfig New() { return new Cfg(); }

        protected override void Start(RenderContext ctx, SceneConfig scene, EffectParams p) { var c = (Cfg)scene; c.First = Color(p, "first"); c.Second = Color(p, "second"); c.Soft = 0.03 + 0.35 * Num(p, "softness"); c.Ripple = Num(p, "ripple"); }

        protected override void Paint(RenderContext ctx, SceneConfig scene, LedPoint[] leds)
        {
            var c = (Cfg)scene;
            double t = ctx.T * c.Speed, left = 0.5 + 0.42 * Math.Sin(t * 0.9), right = 0.5 + 0.42 * Math.Sin(t * 0.9 * 0.7862 + 2.2);
            for (int i = 0; i < leds.Length; i++)
            {
                double edge = c.Strip || c.Single ? 0 : 0.08 * c.Ripple * Math.Sin(leds[i].Y * 9 + t * 2.3), edge2 = c.Strip || c.Single ? 0 : 0.08 * c.Ripple * Math.Sin(leds[i].Y * 8 - t * 1.9 + 2);
                double a = ColorMath.SmoothStep((left + edge - leds[i].X) / c.Soft + 0.5), b = ColorMath.SmoothStep((right + edge2 - (1 - leds[i].X)) / c.Soft + 0.5);
                ColorMath.Light(ctx.Rgb, i * 3, c.Bg, c.First[0] * a + c.Second[0] * b, c.First[1] * a + c.Second[1] * b, c.First[2] * a + c.Second[2] * b, a + b);
            }
        }
    }
}
