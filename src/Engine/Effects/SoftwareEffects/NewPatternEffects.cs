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
    // Patterns: what keyboards and other lighting programs are known for and the app did not have. Every one is a plain
    // function of the time, so it looks the same at every frame rate; the ones that come back to where they began say after how
    // long (CycleSeconds). On a strip each has a form of its own, written beside its picture on a keyboard.

    /// <summary>Flower: rings with the outline of petals open out of the middle, one over the next. Along a strip the petals open to both sides.</summary>
    public class FlowerEffect : SceneEffect
    {
        static readonly ParamSpec[] _params =
        {
            SceneKit.Colors(new[] { "#ff2d78", "#ff8a3c", "#ffd23c", "#b03cff" }),
            EffectSupport.Speed(1.0, "How fast the flower opens."),
            ParamSpec.Number("petals", "Petals", 6, 3, 12, 1, "", "How many petals the flower has.").InGroup("Shape").OnArea(),
            ParamSpec.Number("depth", "Petal depth", 0.5, 0, 1, 0.01, "", "How deep the petals are cut (0 = round rings).").InGroup("Shape").OnArea(),
            ParamSpec.Number("rings", "Layers", 2.5, 1, 6, 0.1, "", "How many layers of petals lie over each other at once.").InGroup("Shape").OnRow()
        };
        class Cfg : SceneConfig { public double Petals, Depth, Rings, Reach; }
        public override string Id { get { return "flower"; } }
        public override string Name { get { return "Flower"; } }
        public override string Description { get { return "Petals of color open out of the middle, one layer over the next."; } }
        public override ParamSpec[] Params { get { return _params; } }
        const double Pace = 0.45;   // layers a second, at speed 1
        /// <summary>Along a strip and on a single light, where there is no outline that turns, it starts over when every color has been in the middle once.</summary>
        public override double CycleSeconds(EffectParams p, ZoneInfo zone)
        {
            return zone == null || zone.Is2D ? 0 : Math.Min(ParamSpec.MaxColors, p.Colors("colors", (string[])_params[0].Default).Count) / (Pace * Num(p, "speed"));
        }

        protected override SceneConfig New() { return new Cfg(); }

        protected override void Start(RenderContext ctx, SceneConfig scene, EffectParams p)
        {
            var c = (Cfg)scene;
            c.Petals = Int(p, "petals"); c.Depth = Num(p, "depth"); c.Rings = Num(p, "rings");
            c.Reach = 0.5 * Math.Sqrt(c.Aspect * c.Aspect + (c.Strip ? 0 : 1));   // from the middle to the corner
        }

        protected override void Paint(RenderContext ctx, SceneConfig scene, LedPoint[] leds)
        {
            var c = (Cfg)scene;
            double t = ctx.T * c.Speed * Pace, turn = ctx.T * c.Speed * 0.2371;
            for (int i = 0; i < leds.Length; i++)
            {
                double u = (leds[i].X - 0.5) * c.Aspect, v = c.Strip ? 0 : leds[i].Y - 0.5;
                double r = Math.Sqrt(u * u + v * v) / c.Reach;
                double s = r * c.Rings - t;
                if (!c.Strip && !c.Single) s -= 0.55 * c.Depth * Math.Cos(Math.Atan2(v, u) * c.Petals + turn) * Math.Min(1, r * 3);
                double layer = Math.Floor(s), f = s - layer;
                int[] col = EffectSupport.InTurn(c.Colors, -(long)layer);
                ColorMath.Set(ctx.Rgb, i * 3, col, 0.3 + 0.7 * ColorMath.SmoothStep(f * 2.5) * (1 - 0.45 * f));   // a shadow under the layer above
            }
        }
    }

    /// <summary>Twin pinwheels: two wheels side by side turn against each other and meet in the middle. Along a strip two streams of color run into each other there.</summary>
    public class TwinWheelsEffect : SceneEffect
    {
        static readonly ParamSpec[] _params =
        {
            SceneKit.Colors(EffectSupport.RainbowSix),
            EffectSupport.Speed(1.0, "How fast the wheels turn."),
            ParamSpec.Number("arms", "Rounds of color", 1, 1, 6, 1, "", "How often the colors repeat around a wheel (along a strip: on each half).").InGroup("Shape").OnRow(),
            ParamSpec.Number("twist", "Twist", 0.35, 0, 2, 0.05, "", "How far the colors wind around the middle of a wheel (0 = straight spokes).").InGroup("Shape").OnArea()
        };
        class Cfg : SceneConfig { public double Arms, Twist; }
        public override string Id { get { return "twinWheels"; } }
        public override string Name { get { return "Twin pinwheels"; } }
        public override string Description { get { return "Two wheels of color side by side turn against each other and run together in the middle."; } }
        public override ParamSpec[] Params { get { return _params; } }
        protected override SceneConfig New() { return new Cfg(); }
        const double Turns = 0.2;   // a second, at speed 1
        public override double CycleSeconds(EffectParams p, ZoneInfo zone) { return 1 / (Turns * Num(p, "speed")); }

        protected override void Start(RenderContext ctx, SceneConfig scene, EffectParams p) { var c = (Cfg)scene; c.Arms = Int(p, "arms"); c.Twist = Num(p, "twist"); }

        protected override void Paint(RenderContext ctx, SceneConfig scene, LedPoint[] leds)
        {
            var c = (Cfg)scene;
            double t = SceneKit.Fract(ctx.T * c.Speed * Turns);
            for (int i = 0; i < leds.Length; i++)
            {
                double x = leds[i].X, r, g, b;
                if (c.Strip || c.Single) SceneKit.FromList(c.Colors, (x < 0.5 ? x : 1 - x) * 2 * c.Arms - t, out r, out g, out b);
                else
                {
                    double r1, g1, b1, r2, g2, b2, v = leds[i].Y - 0.5, k = ColorMath.SmoothStep((x - 0.38) / 0.24);
                    double u1 = (x - 0.25) * c.Aspect, u2 = (0.75 - x) * c.Aspect;   // the right wheel is the left one's mirror image
                    SceneKit.FromList(c.Colors, Math.Atan2(v, u1) / (2 * Math.PI) * c.Arms + Math.Sqrt(u1 * u1 + v * v) * c.Twist - t, out r1, out g1, out b1);
                    SceneKit.FromList(c.Colors, Math.Atan2(v, u2) / (2 * Math.PI) * c.Arms + Math.Sqrt(u2 * u2 + v * v) * c.Twist - t, out r2, out g2, out b2);
                    r = r1 + (r2 - r1) * k; g = g1 + (g2 - g1) * k; b = b1 + (b2 - b1) * k;
                }
                SceneKit.Put(ctx.Rgb, i, r, g, b);
            }
        }
    }

    /// <summary>Hue swing: one color swings to its neighbors on the color wheel and back, like a pendulum.</summary>
    public class HueSwingEffect : SceneEffect
    {
        static readonly ParamSpec[] _params =
        {
            SceneKit.Color("#0078ff"),
            ParamSpec.Number("range", "Swing", 45, 5, 180, 1, "°", "How far the color goes to either side on the color wheel.").InGroup("Colors"),
            ParamSpec.Number("period", "Period", 6, 1, 60, 0.5, "s", "How long a swing there and back takes.").InGroup("Motion"),
            ParamSpec.Number("spread", "Spread", 0.35, 0, 2, 0.05, "", "How far the zone's other end lags behind (0 = all of it swings as one).").InGroup("Motion").OnRow()
        };
        class Cfg : SceneConfig { public double Hue, Sat, Val, Range, Period, Spread; }
        public override string Id { get { return "hueSwing"; } }
        public override string Name { get { return "Hue swing"; } }
        public override string Description { get { return "One color swings to its neighbors on the color wheel and back, like a pendulum."; } }
        public override ParamSpec[] Params { get { return _params; } }
        protected override SceneConfig New() { return new Cfg(); }
        public override double CycleSeconds(EffectParams p, ZoneInfo zone) { return Num(p, "period"); }

        protected override void Start(RenderContext ctx, SceneConfig scene, EffectParams p)
        {
            var c = (Cfg)scene;
            int[] col = Color(p, "color");
            ColorMath.RgbToHsv(col[0], col[1], col[2], out c.Hue, out c.Sat, out c.Val);
            c.Range = Num(p, "range"); c.Period = Num(p, "period"); c.Spread = Num(p, "spread");
        }

        protected override void Paint(RenderContext ctx, SceneConfig scene, LedPoint[] leds)
        {
            var c = (Cfg)scene;
            double t = SceneKit.Fract(ctx.T / c.Period);
            for (int i = 0; i < leds.Length; i++)
                ColorMath.HsvToRgb(c.Hue + c.Range * Math.Sin(2 * Math.PI * (t - c.Spread * leds[i].X)), c.Sat, c.Val, ctx.Rgb, i * 3);
        }
    }

    /// <summary>Crossing beams: one beam goes up and down, one to and fro; where they cross, their colors add up. Along a strip two beams pass through each other.</summary>
    public class CrossBeamsEffect : SceneEffect, IOverKeys
    {
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Color("first", "First beam", "#ff0060", "Color of the beam that goes to and fro.").InGroup("Colors"),
            ParamSpec.Color("second", "Second beam", "#0090ff", "Color of the other beam.").InGroup("Colors"),
            EffectSupport.Background("#000000", "Color of the zone outside the beams."),
            EffectSupport.Speed(1.0, "How fast the beams move."),
            ParamSpec.Number("width", "Beam width", 1.6, 0.5, 6, 0.1, "keys", "How wide a beam is.").InGroup("Shape").OnRow()
        };
        class Cfg : SceneConfig { public int[] First, Second; public double Width; }
        public override string Id { get { return "crossBeams"; } }
        public override string Name { get { return "Crossing beams"; } }
        public override string Description { get { return "Two beams sweep over the device, one across and one up and down; where they cross, their colors add up."; } }
        public override ParamSpec[] Params { get { return _params; } }
        protected override SceneConfig New() { return new Cfg(); }

        protected override void Start(RenderContext ctx, SceneConfig scene, EffectParams p)
        {
            var c = (Cfg)scene;
            c.First = Color(p, "first"); c.Second = Color(p, "second");
            c.Width = Num(p, "width") * SceneKit.KeyHeight(ctx.Zone);
        }

        protected override void Paint(RenderContext ctx, SceneConfig scene, LedPoint[] leds)
        {
            var c = (Cfg)scene;
            double a = 0.5 + 0.5 * Math.Sin(ctx.T * c.Speed * 1.1), b = 0.5 + 0.5 * Math.Sin(ctx.T * c.Speed * 1.1 * 1.6180 + 2);   // (a ratio that never falls into step)
            for (int i = 0; i < leds.Length; i++)
            {
                double first, second;
                if (c.Single) { first = a; second = b; }
                else
                {
                    first = Level(Math.Abs(leds[i].X - a) * c.Aspect, c.Width);
                    second = Level(c.Strip ? Math.Abs(leds[i].X - b) * c.Aspect : Math.Abs(leds[i].Y - b), c.Width);
                }
                ColorMath.Light(ctx.Rgb, i * 3, c.Bg, c.First[0] * first + c.Second[0] * second, c.First[1] * first + c.Second[1] * second, c.First[2] * first + c.Second[2] * second, first + second);
            }
        }

        static double Level(double off, double width) { return ColorMath.SmoothStep(1.35 - off / width); }
    }

    /// <summary>Sliding panes: bands of color lie under each other and slide past one another, every other one the other way. A strip is cut into panes side by side.</summary>
    public class PanesEffect : SceneEffect
    {
        static readonly ParamSpec[] _params =
        {
            SceneKit.Colors(new[] { "#00c8ff", "#0030ff", "#b000ff", "#ff2080" }),
            EffectSupport.Speed(1.0, "How fast the panes slide."),
            ParamSpec.Number("panes", "Panes", 6, 2, 12, 1, "", "How many panes there are.").InGroup("Shape").OnRow(),
            ParamSpec.Number("repeat", "Repeats", 1, 1, 6, 1, "", "How often the colors repeat along a pane.").InGroup("Shape").OnRow(),
            ParamSpec.Bool("blocks", "Blocks", false, "On: each color is a block with edges. Off: the colors run into each other.").InGroup("Shape")
        };
        class Cfg : SceneConfig { public int Panes; public double Repeat; public bool Blocks; }
        public override string Id { get { return "panes"; } }
        public override string Name { get { return "Sliding panes"; } }
        public override string Description { get { return "Panes of color slide past one another, every other one the other way."; } }
        public override ParamSpec[] Params { get { return _params; } }
        protected override SceneConfig New() { return new Cfg(); }
        const double Rounds = 0.12;   // a second, at speed 1
        public override double CycleSeconds(EffectParams p, ZoneInfo zone) { return 1 / (Rounds * Num(p, "speed")); }

        protected override void Start(RenderContext ctx, SceneConfig scene, EffectParams p) { var c = (Cfg)scene; c.Panes = Int(p, "panes"); c.Repeat = Int(p, "repeat"); c.Blocks = Flag(p, "blocks"); }

        protected override void Paint(RenderContext ctx, SceneConfig scene, LedPoint[] leds)
        {
            var c = (Cfg)scene;
            double t = SceneKit.Fract(ctx.T * c.Speed * Rounds);
            for (int i = 0; i < leds.Length; i++)
            {
                double along = c.Strip ? SceneKit.Fract(leds[i].X * 0.9999 * c.Panes) : leds[i].X;
                int pane = Math.Min(c.Panes - 1, (int)((c.Strip ? leds[i].X : leds[i].Y) * c.Panes));
                double pos = along * c.Repeat * (c.Strip ? 0.5 : 1) + (pane % 2 == 0 ? -t : t) + pane * 0.37;
                double r, g, b;
                if (c.Blocks) pos = (Math.Floor(SceneKit.Fract(pos) * c.Colors.Count) + 1e-6) / c.Colors.Count;
                SceneKit.FromList(c.Colors, pos, out r, out g, out b);
                SceneKit.Put(ctx.Rgb, i, r, g, b);
            }
        }
    }

    /// <summary>Zigzag: a light winds its way through the rows, there and back, and leaves everything behind it in its color. Along a strip it goes to and fro.</summary>
    public class ZigzagEffect : SceneEffect
    {
        static readonly ParamSpec[] _params =
        {
            SceneKit.Colors(new[] { "#00ff90", "#0060ff", "#c000ff", "#ff3000" }),
            ParamSpec.Color("head", "Head color", "#ffffff", "Color of the light that runs ahead.").InGroup("Colors").OnRow(),
            EffectSupport.Speed(1.0, "How fast the light runs."),
            ParamSpec.Number("glow", "Head length", 2, 0, 8, 0.5, "keys", "How long the bright head is (0 = none).").InGroup("Shape").OnRow()
        };
        class Cfg : SceneConfig { public int[] Head; public double Glow; public int Rows; }
        public override string Id { get { return "zigzag"; } }
        public override string Name { get { return "Zigzag"; } }
        public override string Description { get { return "A light winds through the rows there and back and leaves everything behind it in its color."; } }
        public override ParamSpec[] Params { get { return _params; } }
        protected override SceneConfig New() { return new Cfg(); }

        /// <summary>Ways through the whole zone a second, at speed 1: a row takes about 0.7 s; a strip and a single light take two.</summary>
        static double Pace(ZoneInfo zone) { return 1.0 / (zone.Is2D ? Math.Max(1, zone.Rows) * 0.7 : 2.0); }

        /// <summary>The light is back where it began, in the first color, after as many ways as there are colors - an even number of them: it goes there and back.</summary>
        public override double CycleSeconds(EffectParams p, ZoneInfo zone)
        {
            int n = Math.Min(ParamSpec.MaxColors, p.Colors("colors", (string[])_params[0].Default).Count);
            return (n % 2 == 0 ? n : 2 * n) / (Pace(zone) * Num(p, "speed"));
        }

        protected override void Start(RenderContext ctx, SceneConfig scene, EffectParams p)
        {
            var c = (Cfg)scene;
            c.Head = Color(p, "head"); c.Rows = ctx.Zone.Is2D ? Math.Max(1, ctx.Zone.Rows) : 1;
            c.Glow = Num(p, "glow") / (c.Aspect / SceneKit.KeyHeight(ctx.Zone)) / c.Rows;   // in shares of the way
        }

        protected override void Paint(RenderContext ctx, SceneConfig scene, LedPoint[] leds)
        {
            var c = (Cfg)scene;
            double way = ctx.T * c.Speed * Pace(ctx.Zone), f = SceneKit.Fract(way);
            long round = (long)Math.Floor(way);
            int[] now = EffectSupport.InTurn(c.Colors, round), before = EffectSupport.InTurn(c.Colors, round + c.Colors.Count - 1);
            for (int i = 0; i < leds.Length; i++)
            {
                int row = c.Rows > 1 ? Math.Max(0, Math.Min(c.Rows - 1, leds[i].Row)) : 0;
                double at = (row + (row % 2 == 0 ? leds[i].X : 1 - leds[i].X)) / c.Rows;
                if (round % 2 != 0) at = 1 - at;
                double behind = f - at;
                int[] col = behind >= 0 ? now : before;
                ColorMath.Set(ctx.Rgb, i * 3, col, 1);
                if (c.Glow > 0 && !c.Single && behind >= 0 && behind < c.Glow) SceneKit.Put(ctx.Rgb, i, Mix(c.Head[0], col[0], behind / c.Glow), Mix(c.Head[1], col[1], behind / c.Glow), Mix(c.Head[2], col[2], behind / c.Glow));
            }
        }

        static double Mix(int a, int b, double k) { return a + (b - a) * k; }
    }

    /// <summary>Washing machine: a drum of colors spins up, slows down and turns the other way, with foam on it. Along a strip the colors rush to one side and back.</summary>
    public class WasherEffect : SceneEffect
    {
        static readonly ParamSpec[] _params =
        {
            SceneKit.Colors(new[] { "#0050ff", "#00b4ff", "#7040ff", "#00e0c0" }),
            ParamSpec.Color("foam", "Foam color", "#ffffff", "Color of the foam in the drum.").InGroup("Colors"),
            ParamSpec.Number("foaming", "Foam", 0.4, 0, 1, 0.01, "", "How much foam there is (0 = none).").InGroup("Shape"),
            ParamSpec.Number("turns", "Turns", 3, 1, 10, 1, "", "How many turns the drum makes before it goes the other way.").InGroup("Motion"),
            ParamSpec.Number("period", "Period", 12, 2, 60, 1, "s", "How long the drum takes there and back.").InGroup("Motion")
        };
        class Cfg : SceneConfig { public int[] Foam; public double Foaming, Turns, Period; }
        public override string Id { get { return "washer"; } }
        public override string Name { get { return "Washing machine"; } }
        public override string Description { get { return "A drum of colors spins up, slows down and turns the other way, with foam on it."; } }
        public override ParamSpec[] Params { get { return _params; } }
        protected override SceneConfig New() { return new Cfg(); }
        public override double CycleSeconds(EffectParams p, ZoneInfo zone) { return Num(p, "period"); }

        protected override void Start(RenderContext ctx, SceneConfig scene, EffectParams p) { var c = (Cfg)scene; c.Foam = Color(p, "foam"); c.Foaming = Num(p, "foaming"); c.Turns = Int(p, "turns"); c.Period = Num(p, "period"); }

        protected override void Paint(RenderContext ctx, SceneConfig scene, LedPoint[] leds)
        {
            var c = (Cfg)scene;
            double turn = c.Turns * 0.5 * (1 - Math.Cos(2 * Math.PI * SceneKit.Fract(ctx.T / c.Period)));   // in turns: slow at both ends, fast between them
            double ca = Math.Cos(2 * Math.PI * turn), sa = Math.Sin(2 * Math.PI * turn);
            for (int i = 0; i < leds.Length; i++)
            {
                double u = (leds[i].X - 0.5) * c.Aspect, v = c.Strip ? 0 : leds[i].Y - 0.5, pos, foam;
                if (c.Strip || c.Single) { pos = leds[i].X - turn; foam = SceneKit.Noise(leds[i].X * 9 - turn * 9, 3.7); }
                else
                {
                    pos = Math.Atan2(v, u) / (2 * Math.PI) - turn + 0.25 * Math.Sqrt(u * u + v * v);
                    foam = SceneKit.Noise((u * ca + v * sa) * 5 + 40, (v * ca - u * sa) * 5 + 40);   // it lies in the drum and turns with it
                }
                double r, g, b, k = ColorMath.SmoothStep((foam - 1 + c.Foaming) / 0.18) * (c.Foaming > 0 ? 0.85 : 0);
                SceneKit.FromList(c.Colors, pos, out r, out g, out b);
                SceneKit.Put(ctx.Rgb, i, r + (c.Foam[0] - r) * k, g + (c.Foam[1] - g) * k, b + (c.Foam[2] - b) * k);
            }
        }
    }

    /// <summary>Shimmer: a still color of brushed metal, and now and then a gleam that runs over it.</summary>
    public class ShimmerEffect : SceneEffect
    {
        static readonly ParamSpec[] _params =
        {
            SceneKit.Color("#b06a10"),
            ParamSpec.Color("gleam", "Gleam color", "#fff0c8", "Color of the light that runs over the metal.").InGroup("Colors"),
            EffectSupport.Speed(1.0, "How fast the gleam runs."),
            ParamSpec.Number("pause", "Pause", 1.5, 0, 20, 0.1, "s", "How long the metal rests between two gleams.").InGroup("Motion"),
            ParamSpec.Number("width", "Gleam width", 3, 0.5, 10, 0.5, "keys", "How wide the gleam is.").InGroup("Shape"),
            ParamSpec.Number("grain", "Grain", 0.35, 0, 1, 0.01, "", "How uneven the metal is (0 = one even color).").InGroup("Shape").OnRow()
        };
        class Cfg : SceneConfig { public int[] Color, Gleam; public double Pause, Width, Grain; }
        public override string Id { get { return "shimmer"; } }
        public override string Name { get { return "Shimmer"; } }
        public override string Description { get { return "A still color of brushed metal, and now and then a gleam that runs over it."; } }
        public override ParamSpec[] Params { get { return _params; } }
        protected override SceneConfig New() { return new Cfg(); }
        const double Pass = 1.6;   // seconds over the zone, at speed 1
        public override double CycleSeconds(EffectParams p, ZoneInfo zone) { return Pass / Num(p, "speed") + Num(p, "pause"); }

        protected override void Start(RenderContext ctx, SceneConfig scene, EffectParams p)
        {
            var c = (Cfg)scene;
            c.Color = Color(p, "color"); c.Gleam = Color(p, "gleam"); c.Pause = Num(p, "pause"); c.Grain = Num(p, "grain");
            c.Width = Num(p, "width") * SceneKit.KeyHeight(ctx.Zone) / c.Aspect;
        }

        protected override void Paint(RenderContext ctx, SceneConfig scene, LedPoint[] leds)
        {
            var c = (Cfg)scene;
            double pass = Pass / c.Speed, t = ctx.T % (pass + c.Pause);
            double tilt = c.Strip || c.Single ? 0 : 0.5 / c.Aspect, from = -c.Width, to = 1 + tilt + c.Width;   // it leans, and comes and goes outside the zone
            double at = from + (to - from) * t / pass;
            for (int i = 0; i < leds.Length; i++)
            {
                double k = t < pass ? ColorMath.SmoothStep(1 - Math.Abs(leds[i].X + (1 - leds[i].Y) * tilt - at) / c.Width) : 0;
                double metal = 1 - c.Grain * 0.6 * SceneKit.Noise(leds[i].X * 23, leds[i].Y * 2.3 + 7);
                SceneKit.Put(ctx.Rgb, i, c.Color[0] * metal + (c.Gleam[0] - c.Color[0] * metal) * k, c.Color[1] * metal + (c.Gleam[1] - c.Color[1] * metal) * k, c.Color[2] * metal + (c.Gleam[2] - c.Color[2] * metal) * k);
            }
        }
    }
}
