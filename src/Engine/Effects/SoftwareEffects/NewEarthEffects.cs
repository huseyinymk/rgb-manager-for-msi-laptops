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
    // Earth. Things that drift, swim and fly keep their places in the scene's own state; a strip sees them from above or
    // from the side as they pass (SceneKit.Dist measures along it), a single light through a window in the middle.

    /// <summary>Falling petals: cherry blossom or autumn leaves sway down in the wind. A strip sees them glide past and settle.</summary>
    public class PetalsEffect : SceneEffect, IOverKeys
    {
        static readonly string[] Seasons = { "spring", "autumn", "own" }, SeasonLabels = { "Cherry blossom", "Autumn leaves", "Colors of your own" };
        static readonly string[] Spring = { "#ff9ec8", "#ffc4de", "#ff6fa8", "#ffe6f0" }, Autumn = { "#ff5a10", "#e02000", "#ffb000", "#8a3a08" };
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Enum("season", "Season", "spring", Seasons, SeasonLabels, "What falls: pink petals, leaves in red and gold, or anything in colors of your own.").InGroup("Colors"),
            SceneKit.Colors(new[] { "#80ff60", "#20c060" }).When("season", "own"),
            EffectSupport.Background("#0a0410", "Color of the air behind them."),
            EffectSupport.Speed(1.0, "How fast they fall."),
            SceneKit.Count(16, 2, 60),
            ParamSpec.Number("wind", "Wind", 0.4, -1, 1, 0.05, "", "How strongly the wind blows them to one side (0 = none, below 0 = to the left).").InGroup("Motion").OnRow()
        };
        class Cfg : SceneConfig { public int Count; public double Wind; public double[] X, Y, Phase, Pace, Sway, Seen; }
        public override string Id { get { return "petals"; } }
        public override string Name { get { return "Falling petals"; } }
        public override string Description { get { return "Cherry blossom or autumn leaves sway down in the wind."; } }
        public override ParamSpec[] Params { get { return _params; } }
        protected override SceneConfig New() { return new Cfg(); }

        protected override void Start(RenderContext ctx, SceneConfig scene, EffectParams p)
        {
            var c = (Cfg)scene;
            string season = Choice(p, "season");
            if (season != "own") c.Colors = new EffectParams(null).Colors("colors", season == "autumn" ? Autumn : Spring);
            c.Count = Int(p, "count"); c.Wind = Num(p, "wind");
            c.X = new double[c.Count]; c.Y = new double[c.Count]; c.Phase = new double[c.Count]; c.Pace = new double[c.Count]; c.Sway = new double[c.Count]; c.Seen = new double[c.Count];
            for (int k = 0; k < c.Count; k++) { Loose(c, k, ctx.State.Rnd); c.Y[k] = -0.15 + 1.3 * ctx.State.Rnd.NextDouble(); }
        }

        static void Loose(Cfg c, int k, Random rnd) { c.X[k] = rnd.NextDouble() * 1.3 - 0.15 - c.Wind * 0.25; c.Y[k] = -0.15; c.Phase[k] = rnd.NextDouble() * 6.28; c.Pace[k] = 0.7 + 0.6 * rnd.NextDouble(); }

        protected override void Move(RenderContext ctx, SceneConfig scene, double seconds)
        {
            var c = (Cfg)scene; double dt = seconds * c.Speed;
            for (int k = 0; k < c.Count; k++)
            {
                c.Phase[k] += dt * 1.9 * c.Pace[k];
                double side = Math.Cos(c.Phase[k]);
                c.Y[k] += dt * 0.2 * c.Pace[k] * (1.25 - 0.75 * Math.Abs(side));   // it falls slowly while it glides sideways
                c.X[k] += dt * (0.16 * side + c.Wind * 0.14);
                if (c.Y[k] > 1.15) Loose(c, k, ctx.State.Rnd);
                c.Sway[k] = 0.65 + 0.35 * Math.Abs(side);                          // it turns, and shows more or less of itself
                c.Seen[k] = !c.Strip ? 1 : ColorMath.SmoothStep((c.Y[k] + 0.15) * 4) * ColorMath.SmoothStep((1.15 - c.Y[k]) * 4);
            }
        }

        protected override void Paint(RenderContext ctx, SceneConfig scene, LedPoint[] leds)
        {
            var c = (Cfg)scene;
            double reach = SceneKit.Reach(ctx, 1.05);
            for (int i = 0; i < leds.Length; i++)
            {
                double r = 0, g = 0, b = 0, w = 0;
                for (int k = 0; k < c.Count; k++)
                {
                    double d = c.Single ? SceneKit.Window(c.X[k], c.Y[k], 0.3) : SceneKit.Dist(ctx, leds[i], c.X[k], c.Y[k], c.Aspect) / reach;
                    if (d >= 1) continue;
                    double lvl = ColorMath.SmoothStep((1 - d) * 1.8) * c.Sway[k] * c.Seen[k];
                    int[] col = c.Colors[k % c.Colors.Count];
                    r += col[0] * lvl; g += col[1] * lvl; b += col[2] * lvl; w += lvl;
                }
                SceneKit.PutSeen(ctx.Rgb, i, c.Bg, r, g, b, w, 2.6);
            }
        }
    }

    /// <summary>Smoke: plumes curl up from below and thin out. Along a strip fog creeps past.</summary>
    public class SmokeEffect : SceneEffect
    {
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Colors("colors", "Colors", new[] { "#e0e4ff", "#7080b0", "#303860" }, "Color of the smoke from where it is thick to where it has thinned out.").InGroup("Colors"),
            EffectSupport.Background("#020208", "Color of the air behind the smoke."),
            EffectSupport.Speed(1.0, "How fast the smoke rises."),
            ParamSpec.Number("density", "Density", 0.6, 0.1, 1, 0.01, "", "How thick the smoke is.").InGroup("Shape"),
            ParamSpec.Number("curl", "Curls", 0.7, 0, 1.5, 0.05, "", "How strongly the smoke curls.").InGroup("Motion")
        };
        class Cfg : SceneConfig { public double Density, Curl; }
        public override string Id { get { return "smoke"; } }
        public override string Name { get { return "Smoke"; } }
        public override string Description { get { return "Plumes of smoke curl up from below and thin out on their way."; } }
        public override ParamSpec[] Params { get { return _params; } }
        protected override SceneConfig New() { return new Cfg(); }

        protected override void Start(RenderContext ctx, SceneConfig scene, EffectParams p) { var c = (Cfg)scene; c.Density = Num(p, "density"); c.Curl = Num(p, "curl"); }

        protected override void Paint(RenderContext ctx, SceneConfig scene, LedPoint[] leds)
        {
            var c = (Cfg)scene;
            double t = ctx.T * c.Speed * (c.Single ? 0.9 : 0.5);
            for (int i = 0; i < leds.Length; i++)
            {
                double u = leds[i].X * c.Aspect, v = c.Strip ? 0.5 : leds[i].Y, up = c.Strip ? t * 0.35 : t;
                double bend = c.Curl * (SceneKit.Noise(u * 1.3 + 7, v * 1.4 + up * 0.8) - 0.5) * 1.6;
                double n = 0.6 * SceneKit.Noise((u + bend) * 1.6 + (c.Strip ? t * 0.8 : 0), v * 1.1 + up) + 0.4 * SceneKit.Noise((u + bend) * 3.4 + 30, v * 2.3 + up * 1.8);
                double thin = c.Strip || c.Single ? 0.2 : 0.45 * (1 - v);   // it thins out as it rises
                double k = ColorMath.SmoothStep((n - 0.62 + 0.45 * c.Density - thin * 0.35) / 0.4);
                ColorMath.GradientClamped(c.Colors, 1 - k, c.Rgb3, 0);
                SceneKit.Put(ctx.Rgb, i, c.Bg[0] + (c.Rgb3[0] - c.Bg[0]) * k, c.Bg[1] + (c.Rgb3[1] - c.Bg[1]) * k, c.Bg[2] + (c.Rgb3[2] - c.Bg[2]) * k);
            }
        }
    }

    /// <summary>Volcano: it glows and rumbles, then throws up fire, and lava runs down its slopes. Along a strip the lava breaks out in the middle and runs to both sides.</summary>
    public class VolcanoEffect : SceneEffect, IOverKeys
    {
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Colors("colors", "Colors", new[] { "#fff0a0", "#ff9000", "#ff2800", "#700800" }, "Color of the lava from the hottest to the coldest.").InGroup("Colors"),
            ParamSpec.Color("mountain", "Mountain color", "#24121c", "Color of the mountain.").InGroup("Colors").OnArea(),
            EffectSupport.Background("#02020a", "Color of the sky."),
            EffectSupport.Speed(1.0, "How fast everything goes."),
            ParamSpec.Number("rest", "Quiet time", 3, 0, 20, 0.5, "s", "How long the volcano rests between two eruptions.").InGroup("Motion"),
            SceneKit.Count(34, 5, 80).OnRow()
        };
        class Cfg : SceneConfig { public int[] Mountain; public double Rest, Phase, Length, Due; public int Count, Next; public double[] X, Y, Vx, Vy, Age; }
        public override string Id { get { return "volcano"; } }
        public override string Name { get { return "Volcano"; } }
        public override string Description { get { return "A volcano glows and rumbles, then throws up fire, and lava runs down its slopes."; } }
        public override ParamSpec[] Params { get { return _params; } }
        protected override SceneConfig New() { return new Cfg(); }
        const double Crater = 0.45, Slope = 0.6, Gravity = 1.5, Cold = 2.2;   // the crater's height (0 = the top edge), how steep it is, and the seconds a rock glows

        protected override void Start(RenderContext ctx, SceneConfig scene, EffectParams p)
        {
            var c = (Cfg)scene;
            c.Mountain = Color(p, "mountain"); c.Rest = Num(p, "rest"); c.Count = Int(p, "count"); c.Length = 4;
            c.X = new double[c.Count]; c.Y = new double[c.Count]; c.Vx = new double[c.Count]; c.Vy = new double[c.Count]; c.Age = new double[c.Count];
            for (int k = 0; k < c.Count; k++) c.Age[k] = Cold;
        }

        /// <summary>How strongly it throws up fire now: 0 = it rests.</summary>
        static double Power(Cfg c) { return c.Phase < c.Length ? ColorMath.SmoothStep(c.Phase / 0.5) * ColorMath.SmoothStep((c.Length - c.Phase) / 1.2) : 0; }

        protected override void Move(RenderContext ctx, SceneConfig scene, double seconds)
        {
            var c = (Cfg)scene; double dt = seconds * c.Speed;
            Random rnd = ctx.State.Rnd;
            c.Phase += dt;
            if (c.Phase >= c.Length + c.Rest) { c.Phase -= c.Length + c.Rest; c.Length = 3.2 + 2 * rnd.NextDouble(); }
            c.Due += dt * Power(c) * c.Count / 1.4;
            while (c.Due >= 1)
            {
                c.Due -= 1; int k = (c.Next++ & int.MaxValue) % c.Count;
                c.Age[k] = 0; c.X[k] = 0; c.Y[k] = Crater; c.Vx[k] = (rnd.NextDouble() - 0.5) * (c.Strip ? 2.4 : 1.1); c.Vy[k] = -(0.6 + 0.5 * rnd.NextDouble());
            }
            for (int k = 0; k < c.Count; k++) if (c.Age[k] < Cold) { c.Age[k] += dt; c.Vy[k] += Gravity * dt; c.X[k] += c.Vx[k] * dt; c.Y[k] += c.Vy[k] * dt; }
        }

        protected override void Paint(RenderContext ctx, SceneConfig scene, LedPoint[] leds)
        {
            var c = (Cfg)scene;
            double power = Power(c);
            // how far down its slopes the lava has come, and how hot it still is
            double flow = c.Phase < c.Length ? c.Phase / c.Length : 1, heat = c.Phase < c.Length ? Math.Min(1, c.Phase / 0.6) : Math.Max(0.12, 1 - (c.Phase - c.Length) / 3), rumble = 0.75 + 0.25 * SceneKit.Noise(ctx.T * 7, 1);
            double reach = SceneKit.KeyHeight(ctx.Zone) * 0.95;
            for (int i = 0; i < leds.Length; i++)
            {
                double u = (leds[i].X - 0.5) * c.Aspect, v = leds[i].Y, r = c.Bg[0], g = c.Bg[1], b = c.Bg[2], lava = 0;
                if (c.Single) lava = heat * rumble * (0.35 + 0.65 * power);
                else if (c.Strip) { double f = Math.Abs(u) / (0.5 * c.Aspect); lava = ColorMath.SmoothStep((flow * 1.05 - f) * 6) * heat * (1 - 0.55 * f); }
                else
                {
                    double down = Math.Abs(u) * Slope, under = v - Crater - down;   // how far below the crater its slope is here
                    if (under > -0.08) { r = c.Mountain[0]; g = c.Mountain[1]; b = c.Mountain[2]; }
                    if (under > -0.08 && under < 0.18) lava = ColorMath.SmoothStep((flow * 0.8 - down) * 5) * heat * (0.65 + 0.35 * SceneKit.Noise(u * 4, v * 4 - ctx.T * c.Speed * 2));
                    double mouth = Math.Sqrt(u * u + (v - Crater) * (v - Crater)) / (reach * 1.5);
                    if (mouth < 1) lava = Math.Max(lava, (1 - mouth) * (0.4 + 0.6 * Math.Max(power, heat * 0.6)) * rumble);
                }
                if (lava > 0) { ColorMath.GradientClamped(c.Colors, 1 - lava, c.Rgb3, 0); double k = Math.Min(1, lava * 1.5); r += (c.Rgb3[0] - r) * k; g += (c.Rgb3[1] - g) * k; b += (c.Rgb3[2] - b) * k; }
                for (int k = 0; k < c.Count && !c.Single; k++)
                {
                    if (c.Age[k] >= Cold || c.Y[k] > 1.1) continue;
                    double du = u - c.X[k], dv = c.Strip ? 0 : v - c.Y[k], d = Math.Sqrt(du * du + dv * dv) / reach;
                    if (d >= 1) continue;
                    double lvl = (1 - d) * Math.Min(1, (1 - c.Age[k] / Cold) * 1.6);
                    ColorMath.GradientClamped(c.Colors, c.Age[k] / Cold, c.Rgb3, 0);
                    r += (c.Rgb3[0] - r) * lvl; g += (c.Rgb3[1] - g) * lvl; b += (c.Rgb3[2] - b) * lvl;
                }
                SceneKit.Put(ctx.Rgb, i, r, g, b);
            }
        }
    }

    /// <summary>Aquarium: fish swim past each other, turn at the glass, and bubbles rise.</summary>
    public class AquariumEffect : SceneEffect, IOverKeys
    {
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Colors("colors", "Fish colors", new[] { "#ff7a00", "#ffe040", "#ff3060", "#e8f0ff" }, "Colors of the fish, in turn.").InGroup("Colors"),
            ParamSpec.Color("water", "Water color", "#0050a0", "Color of the water near the surface; it gets darker toward the bottom.").InGroup("Colors"),
            EffectSupport.Speed(1.0, "How fast the fish swim."),
            ParamSpec.Number("count", "Fish", 5, 1, 12, 1, "", "How many fish there are.").InGroup("Shape"),
            ParamSpec.Bool("bubbles", "Bubbles", true, "Bubbles rise through the water.").InGroup("Shape").OnArea()
        };
        const int Bubbles = 6;
        class Cfg : SceneConfig { public int[] Water; public int Count; public bool HasBubbles; public double[] X, Y, V, Phase, Home; public readonly double[] Bx = new double[Bubbles], By = new double[Bubbles]; }
        public override string Id { get { return "aquarium"; } }
        public override string Name { get { return "Aquarium"; } }
        public override string Description { get { return "Fish swim past each other, turn at the glass, and bubbles rise to the surface."; } }
        public override ParamSpec[] Params { get { return _params; } }
        protected override SceneConfig New() { return new Cfg(); }

        protected override void Start(RenderContext ctx, SceneConfig scene, EffectParams p)
        {
            var c = (Cfg)scene;
            Random rnd = ctx.State.Rnd;
            c.Water = Color(p, "water"); c.Count = Int(p, "count"); c.HasBubbles = Flag(p, "bubbles");
            c.X = new double[c.Count]; c.Y = new double[c.Count]; c.V = new double[c.Count]; c.Phase = new double[c.Count]; c.Home = new double[c.Count];
            for (int k = 0; k < c.Count; k++)
            {
                c.X[k] = rnd.NextDouble(); c.Home[k] = 0.15 + 0.7 * (k + rnd.NextDouble()) / c.Count; c.Phase[k] = rnd.NextDouble() * 6.28;
                c.V[k] = (0.06 + 0.1 * rnd.NextDouble()) * (k % 2 == 0 ? 1 : -1);
            }
            for (int k = 0; k < Bubbles; k++) { c.Bx[k] = rnd.NextDouble(); c.By[k] = rnd.NextDouble() * 1.4; }
        }

        protected override void Move(RenderContext ctx, SceneConfig scene, double seconds)
        {
            var c = (Cfg)scene; double dt = seconds * c.Speed;
            for (int k = 0; k < c.Count; k++)
            {
                c.Phase[k] += dt * (1.2 + 6 * Math.Abs(c.V[k]));
                c.X[k] += c.V[k] * dt * (1 + 0.45 * Math.Sin(c.Phase[k] * 0.7));
                if (c.X[k] > 1.06 && c.V[k] > 0 || c.X[k] < -0.06 && c.V[k] < 0) c.V[k] = -c.V[k];
                c.Y[k] = c.Home[k] + 0.06 * Math.Sin(c.Phase[k] * 0.9);
            }
            if (c.HasBubbles && ctx.Zone.Is2D)
                for (int k = 0; k < Bubbles; k++) { c.By[k] -= dt * (0.28 + 0.04 * k); if (c.By[k] < -0.1) { c.By[k] = 1.1 + ctx.State.Rnd.NextDouble(); c.Bx[k] = ctx.State.Rnd.NextDouble(); } }
        }

        protected override void Paint(RenderContext ctx, SceneConfig scene, LedPoint[] leds)
        {
            var c = (Cfg)scene;
            double t = ctx.T * c.Speed, key = SceneKit.KeyHeight(ctx.Zone); bool bubbles = c.HasBubbles && ctx.Zone.Is2D;
            for (int i = 0; i < leds.Length; i++)
            {
                double depth = c.Strip || c.Single ? 0.5 : leds[i].Y, light = (1 - 0.72 * depth) * (0.8 + 0.2 * SceneKit.Noise(leds[i].X * 6 + t * 0.5, depth * 2 - t * 0.3));
                double r = c.Water[0] * light, g = c.Water[1] * light, b = c.Water[2] * light;
                for (int k = 0; bubbles && k < Bubbles; k++)
                {
                    double d = SceneKit.Dist(ctx, leds[i], c.Bx[k] + 0.012 * Math.Sin(c.By[k] * 20), c.By[k], c.Aspect) / (key * 0.75);
                    if (d < 1) { double lvl = (1 - d) * 0.6; r += (200 - r) * lvl; g += (235 - g) * lvl; b += (255 - b) * lvl; }
                }
                for (int k = 0; k < c.Count; k++)
                {
                    double dir = c.V[k] > 0 ? 1 : -1, along, off;   // along its body, the head in front; a body 2.4 keys long and 1.2 high
                    if (c.Single) { along = SceneKit.Window(c.X[k], 0.5, 0.1); off = 0; }
                    else { along = (leds[i].X - c.X[k]) * c.Aspect * dir / key; off = c.Strip ? 0 : (leds[i].Y - c.Y[k]) / key; }
                    double body = 1 - along * along / 1.6 - off * off / 0.55, tail = along < -0.9 && along > -2.2 ? (1 - Math.Abs(off) * 1.3) * (0.55 + 0.35 * Math.Sin(c.Phase[k] * 5)) : 0;
                    double lit = Math.Max(ColorMath.SmoothStep(body * 2), tail);
                    if (lit <= 0) continue;
                    int[] col = c.Colors[k % c.Colors.Count];
                    r += (col[0] - r) * lit; g += (col[1] - g) * lit; b += (col[2] - b) * lit;
                }
                SceneKit.Put(ctx.Rgb, i, r, g, b);
            }
        }
    }

    /// <summary>Jellyfish: glowing bells draw together and let go, rise with every stroke and trail their threads behind them.</summary>
    public class JellyfishEffect : SceneEffect, IOverKeys
    {
        static readonly ParamSpec[] _params =
        {
            SceneKit.Colors(new[] { "#c050ff", "#40c0ff", "#ff60b0" }),
            EffectSupport.Background("#000614", "Color of the deep water."),
            EffectSupport.Speed(1.0, "How fast they swim."),
            SceneKit.Count(4, 1, 8),
            SceneKit.Size(0.62, 0.2, 1).OnRow()
        };
        class Cfg : SceneConfig { public int Count; public double Size, Way; public double[] X, Y, Phase, Pace; }
        public override string Id { get { return "jellyfish"; } }
        public override string Name { get { return "Jellyfish"; } }
        public override string Description { get { return "Glowing jellyfish draw together and let go, rise with every stroke and trail their threads."; } }
        public override ParamSpec[] Params { get { return _params; } }
        protected override SceneConfig New() { return new Cfg(); }

        protected override void Start(RenderContext ctx, SceneConfig scene, EffectParams p)
        {
            var c = (Cfg)scene;
            Random rnd = ctx.State.Rnd;
            c.Count = Int(p, "count"); c.Size = Num(p, "size"); c.X = new double[c.Count]; c.Y = new double[c.Count]; c.Phase = new double[c.Count]; c.Pace = new double[c.Count];
            for (int k = 0; k < c.Count; k++) { c.X[k] = (k + 0.2 + 0.6 * rnd.NextDouble()) / c.Count; c.Y[k] = 0.1 + rnd.NextDouble(); c.Phase[k] = rnd.NextDouble(); c.Pace[k] = 0.8 + 0.4 * rnd.NextDouble(); }
        }

        protected override void Move(RenderContext ctx, SceneConfig scene, double seconds)
        {
            var c = (Cfg)scene; double dt = seconds * c.Speed;
            c.Way += dt;
            for (int k = 0; k < c.Count; k++)
            {
                double was = SceneKit.Fract(c.Phase[k]); c.Phase[k] += dt * 0.42 * c.Pace[k];
                c.Y[k] -= dt * 0.2 * Math.Max(0, Math.Sin(was * 2 * Math.PI)) * c.Pace[k] * (0.6 + c.Size) - dt * 0.012;   // a stroke lifts it, between two it sinks a little
                c.X[k] += dt * 0.02 * Math.Sin(c.Way * 0.31 + k * 2.1);
                if (c.Y[k] < -0.6 * c.Size - 0.1) { c.Y[k] = 1.15 + c.Size * 0.6; c.X[k] = 0.08 + 0.84 * ctx.State.Rnd.NextDouble(); }
            }
        }

        protected override void Paint(RenderContext ctx, SceneConfig scene, LedPoint[] leds)
        {
            var c = (Cfg)scene;
            for (int i = 0; i < leds.Length; i++)
            {
                double r = 0, g = 0, b = 0, w = 0;
                for (int k = 0; k < c.Count; k++)
                {
                    double stroke = Math.Sin(SceneKit.Fract(c.Phase[k]) * 2 * Math.PI), wide = c.Size * 0.5 * (1 - 0.22 * stroke), high = c.Size * 0.42 * (1 + 0.2 * stroke), glow = 0.8 + 0.2 * stroke, lvl = 0;
                    if (c.Single) lvl = glow * ColorMath.SmoothStep((0.5 - Math.Abs(0.5 - c.Y[k])) * 3) / c.Count * 1.6;
                    else if (c.Strip)
                    {
                        double d = Math.Abs(leds[i].X - c.X[k]) * c.Aspect / wide, seen = ColorMath.SmoothStep((1.15 + c.Size * 0.6 - c.Y[k]) * 4) * ColorMath.SmoothStep((c.Y[k] + 0.6 * c.Size + 0.1) * 4);
                        if (d < 1) lvl = (0.55 + 0.45 * d * d) * glow * ColorMath.SmoothStep((1 - d) * 4) * seen;
                    }
                    else
                    {
                        double u = (leds[i].X - c.X[k]) * c.Aspect / wide, v = leds[i].Y - c.Y[k], d = Math.Sqrt(u * u + v * v / (high * high));
                        if (v <= 0.02) { if (d < 1.15) lvl = (0.5 + 0.5 * d * d) * glow * ColorMath.SmoothStep((1.15 - d) * 4); }   // the bell, brightest at its rim
                        else
                        {
                            double sway = 0.25 * Math.Sin(v * 9 - c.Way * 3 + k), thread = 0.5 + 0.5 * Math.Cos((u - sway) * 7), len = v / (c.Size * 1.1);
                            if (Math.Abs(u - sway) < 0.9 && len < 1) lvl = thread * (1 - len) * 0.75 * glow;
                        }
                    }
                    if (lvl <= 0) continue;
                    int[] col = c.Colors[k % c.Colors.Count];
                    r += col[0] * lvl; g += col[1] * lvl; b += col[2] * lvl; w += lvl;
                }
                ColorMath.Light(ctx.Rgb, i * 3, c.Bg, r, g, b, w);
            }
        }
    }

    /// <summary>Bees and flowers: flowers stand on a meadow, and bees fly from one to the next; a flower a bee sits on glows up.</summary>
    public class BeesEffect : SceneEffect, IOverKeys
    {
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Color("bee", "Bee color", "#ffd000", "Color of the bees.").InGroup("Colors"),
            ParamSpec.Colors("colors", "Flower colors", new[] { "#ff3090", "#a040ff", "#4080ff", "#ff6020" }, "Colors of the flowers, in turn.").InGroup("Colors"),
            EffectSupport.Background("#001a04", "Color of the meadow."),
            EffectSupport.Speed(1.0, "How fast the bees fly."),
            ParamSpec.Number("count", "Bees", 4, 1, 10, 1, "", "How many bees there are.").InGroup("Shape"),
            ParamSpec.Number("flowers", "Flowers", 6, 2, 12, 1, "", "How many flowers there are.").InGroup("Shape").OnRow()
        };
        class Cfg : SceneConfig { public int[] Bee; public int Count, Flowers; public double[] Fx, Fy, Glow, X, Y, Rest, Buzz; public int[] To; }
        public override string Id { get { return "bees"; } }
        public override string Name { get { return "Bees and flowers"; } }
        public override string Description { get { return "Bees fly from flower to flower, and the flower a bee sits on glows up."; } }
        public override ParamSpec[] Params { get { return _params; } }
        protected override SceneConfig New() { return new Cfg(); }

        protected override void Start(RenderContext ctx, SceneConfig scene, EffectParams p)
        {
            var c = (Cfg)scene;
            Random rnd = ctx.State.Rnd;
            c.Bee = Color(p, "bee"); c.Count = Int(p, "count"); c.Flowers = Int(p, "flowers");
            c.Fx = new double[c.Flowers]; c.Fy = new double[c.Flowers]; c.Glow = new double[c.Flowers];
            for (int k = 0; k < c.Flowers; k++) { c.Fx[k] = (k + 0.25 + 0.5 * rnd.NextDouble()) / c.Flowers; c.Fy[k] = 0.15 + 0.7 * SceneKit.Fract(k * 0.618 + 0.2); }
            c.X = new double[c.Count]; c.Y = new double[c.Count]; c.Rest = new double[c.Count]; c.Buzz = new double[c.Count]; c.To = new int[c.Count];
            for (int k = 0; k < c.Count; k++) { c.X[k] = rnd.NextDouble(); c.Y[k] = rnd.NextDouble(); c.To[k] = rnd.Next(c.Flowers); c.Buzz[k] = rnd.NextDouble() * 9; }
        }

        protected override void Move(RenderContext ctx, SceneConfig scene, double seconds)
        {
            var c = (Cfg)scene; double dt = seconds * c.Speed;
            Random rnd = ctx.State.Rnd;
            for (int k = 0; k < c.Flowers; k++) c.Glow[k] = Math.Max(0, c.Glow[k] - dt * 0.7);
            for (int k = 0; k < c.Count; k++)
            {
                int f = c.To[k]; c.Buzz[k] += dt * 9;
                double dx = (c.Fx[f] - c.X[k]) * c.Aspect, dy = c.Fy[f] - c.Y[k], d = Math.Sqrt(dx * dx + dy * dy), step = dt * 0.75;
                if (c.Rest[k] > 0)
                {
                    c.Rest[k] -= dt; c.Glow[f] = Math.Min(1, c.Glow[f] + dt * 3);
                    if (c.Rest[k] <= 0) c.To[k] = (f + 1 + rnd.Next(c.Flowers - 1)) % c.Flowers;
                }
                else if (d <= step + 0.01) { c.X[k] = c.Fx[f]; c.Y[k] = c.Fy[f]; c.Rest[k] = 0.5 + 1.1 * rnd.NextDouble(); }
                else { c.X[k] += dx / d * step / c.Aspect; c.Y[k] += dy / d * step; }
            }
        }

        protected override void Paint(RenderContext ctx, SceneConfig scene, LedPoint[] leds)
        {
            var c = (Cfg)scene;
            double key = SceneKit.KeyHeight(ctx.Zone), along = c.Strip ? c.Aspect : 1;
            // a single light stands at the middle flower
            int mid = c.Flowers / 2;
            for (int i = 0; i < leds.Length; i++)
            {
                double r = c.Bg[0], g = c.Bg[1], b = c.Bg[2];
                for (int k = c.Single ? mid : 0; k < (c.Single ? mid + 1 : c.Flowers); k++)
                {
                    double d = SceneKit.Dist(ctx, leds[i], c.Fx[k], c.Fy[k], c.Aspect) * along / (key * (1.5 + 0.5 * c.Glow[k]));
                    if (d >= 1) continue;
                    double lvl = ColorMath.SmoothStep((1 - d) * 2) * (0.4 + 0.6 * c.Glow[k]);
                    int[] col = c.Colors[k % c.Colors.Count];
                    r += (col[0] - r) * lvl; g += (col[1] - g) * lvl; b += (col[2] - b) * lvl;
                }
                for (int k = 0; k < c.Count; k++)
                {
                    bool sits = c.Rest[k] > 0;   // in the air it buzzes about its way
                    double x = c.X[k] + (sits ? 0 : 0.35 * key / c.Aspect * Math.Sin(c.Buzz[k] * 1.7)), y = c.Y[k] + (sits ? 0 : 0.3 * key * Math.Sin(c.Buzz[k]));
                    double d = c.Single ? Math.Abs(x - c.Fx[mid]) * 5 : SceneKit.Dist(ctx, leds[i], x, y, c.Aspect) * along / (key * 0.95);
                    if (d >= 1) continue;
                    double lvl = ColorMath.SmoothStep((1 - d) * 2) * (sits ? 0.85 : 0.75 + 0.25 * Math.Sin(c.Buzz[k] * 4));
                    r += (c.Bee[0] - r) * lvl; g += (c.Bee[1] - g) * lvl; b += (c.Bee[2] - b) * lvl;
                }
                SceneKit.Put(ctx.Rgb, i, r, g, b);
            }
        }
    }

    /// <summary>Dripping tap: a drop swells, lets go, falls and splashes, and its ring runs out over the water. Along a strip the splash runs to both sides.</summary>
    public class DripEffect : SceneEffect, IOverKeys
    {
        static readonly ParamSpec[] _params =
        {
            SceneKit.Color("#40c8ff"),
            EffectSupport.Background("#000814", "Color behind the water."),
            EffectSupport.Speed(1.0, "How fast the drops swell and fall."),
            ParamSpec.Number("count", "Taps", 4, 1, 8, 1, "", "How many taps drip.").InGroup("Shape").OnRow(),
            ParamSpec.Number("splash", "Splash", 1, 0.2, 2, 0.1, "×", "How far a splash reaches.").InGroup("Shape")
        };
        class Cfg : SceneConfig { public int[] Color; public int Count; public double Splash; public double[] X, Age, Swell; }
        public override string Id { get { return "drip"; } }
        public override string Name { get { return "Dripping tap"; } }
        public override string Description { get { return "A drop swells, lets go and falls, and its splash runs out over the water."; } }
        public override ParamSpec[] Params { get { return _params; } }
        protected override SceneConfig New() { return new Cfg(); }
        const double Fall = 0.45, Run = 1.3;   // seconds a drop falls and its splash runs, at speed 1

        protected override void Start(RenderContext ctx, SceneConfig scene, EffectParams p)
        {
            var c = (Cfg)scene;
            Random rnd = ctx.State.Rnd;
            c.Color = Color(p, "color"); c.Count = c.Single ? 1 : Int(p, "count"); c.Splash = Num(p, "splash");
            c.X = new double[c.Count]; c.Age = new double[c.Count]; c.Swell = new double[c.Count];
            for (int k = 0; k < c.Count; k++) { c.X[k] = (k + 0.5) / c.Count; c.Swell[k] = 0.9 + 1.6 * rnd.NextDouble(); c.Age[k] = rnd.NextDouble() * (c.Swell[k] + Fall + Run); }
        }

        protected override void Move(RenderContext ctx, SceneConfig scene, double seconds)
        {
            var c = (Cfg)scene; double dt = seconds * c.Speed;
            for (int k = 0; k < c.Count; k++)
            {
                c.Age[k] += dt;
                if (c.Age[k] <= c.Swell[k] + Fall + Run) continue;
                c.Age[k] -= c.Swell[k] + Fall + Run; c.Swell[k] = 0.9 + 1.6 * ctx.State.Rnd.NextDouble();
                if (c.Strip) c.X[k] = (k + 0.15 + 0.7 * ctx.State.Rnd.NextDouble()) / c.Count;
            }
        }

        protected override void Paint(RenderContext ctx, SceneConfig scene, LedPoint[] leds)
        {
            var c = (Cfg)scene;
            double key = SceneKit.KeyHeight(ctx.Zone);
            for (int i = 0; i < leds.Length; i++)
            {
                double light = 0;
                if (ctx.Zone.Is2D && leds[i].Y > 0.86) light = 0.22 + 0.08 * SceneKit.Noise(leds[i].X * 8 + ctx.T, 5);   // the water the drops fall into
                for (int k = 0; k < c.Count; k++) light = Math.Max(light, c.Single ? OneLight(c) : Drop(c, k, leds[i], key));
                SceneKit.Put(ctx.Rgb, i, c.Bg[0] + (c.Color[0] - c.Bg[0]) * light, c.Bg[1] + (c.Color[1] - c.Bg[1]) * light, c.Bg[2] + (c.Color[2] - c.Bg[2]) * light);
            }
        }

        /// <summary>A single light: it grows with the drop, goes out as the drop falls and flashes up with the splash.</summary>
        static double OneLight(Cfg c)
        {
            double age = c.Age[0] - c.Swell[0];
            if (age < 0) return 0.55 * c.Age[0] / c.Swell[0];
            if (age < Fall) return 0.55 * (1 - age / Fall);
            double f = (age - Fall) / Run;
            return (1 - f) * (1 - f) * Math.Min(1, f * 12) * (0.4 + 0.3 * c.Splash);
        }

        /// <summary>How brightly a drop lights a LED: hanging, falling, or run out as a splash.</summary>
        static double Drop(Cfg c, int k, LedPoint led, double key)
        {
            double off = Math.Abs(led.X - c.X[k]) * c.Aspect, age = c.Age[k] - c.Swell[k];
            if (age < 0)
            {
                double grown = c.Age[k] / c.Swell[k], d = c.Strip ? off / (key * (0.5 + 0.7 * grown)) : Math.Sqrt(off * off + led.Y * led.Y) / (key * (0.45 + 0.75 * grown));
                return ColorMath.SmoothStep(1.35 - d) * (0.45 + 0.55 * grown);
            }
            if (age < Fall)
            {
                double f = age / Fall, dy = led.Y - f * f * 0.95;   // it falls faster and faster, with a tail above it
                if (c.Strip) return ColorMath.SmoothStep(1.2 - off / (key * 0.6)) * (0.9 - 0.5 * f);
                return ColorMath.SmoothStep(1.3 - Math.Sqrt(off * off + dy * dy * (dy < 0 ? 0.35 : 1)) / (key * 0.75));
            }
            double run = (age - Fall) / Run, ring = run * c.Splash * (c.Strip ? 0.9 : 0.75), left = (1 - run) * (1 - run);
            double up = c.Strip ? 1 : ColorMath.SmoothStep(1 - Math.Max(0, (1 - led.Y) * 1.4 - 0.25 * Math.Sin(Math.PI * Math.Min(1, run * 2)) * Math.Min(1.5, c.Splash)) / (key * 1.6));   // on a keyboard it stands up out of the water
            if (run < 0.12 && off < key && (c.Strip || led.Y > 0.7)) return 1;
            return ColorMath.SmoothStep(1.1 - Math.Abs(off - ring) / (key * 0.9)) * left * up;
        }
    }
}
