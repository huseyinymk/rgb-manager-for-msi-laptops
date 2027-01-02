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
    // Surfaces: cloud, film, paint, facets and lines of height. The ones made of noise (SceneKit.Noise) drift through a
    // field that never comes back, so they have no pass; a strip looks at a line through the same picture, a single light at a
    // point that wanders over it.

    /// <summary>Color clouds: soft clouds of color drift into each other, with dark gaps between them, like a nebula.</summary>
    public class CloudsEffect : SceneEffect
    {
        static readonly ParamSpec[] _params =
        {
            SceneKit.Colors(new[] { "#3a10c0", "#c020a0", "#ff6a40", "#1060d0", "#10b0a0" }),
            EffectSupport.Background("#02010a", "Color of the gaps between the clouds."),
            EffectSupport.Speed(1.0, "How fast the clouds drift."),
            SceneKit.Size(0.6, 0.2, 2),
            ParamSpec.Number("gaps", "Gaps", 0.45, 0, 1, 0.01, "", "How much dark lies between the clouds (0 = none).").InGroup("Shape")
        };
        class Cfg : SceneConfig { public double Size, Gaps; }
        public override string Id { get { return "clouds"; } }
        public override string Name { get { return "Color clouds"; } }
        public override string Description { get { return "Soft clouds of color drift into each other with dark gaps between them, like a nebula."; } }
        public override ParamSpec[] Params { get { return _params; } }
        protected override SceneConfig New() { return new Cfg(); }

        protected override void Start(RenderContext ctx, SceneConfig scene, EffectParams p) { var c = (Cfg)scene; c.Size = Num(p, "size"); c.Gaps = Num(p, "gaps"); }

        protected override void Paint(RenderContext ctx, SceneConfig scene, LedPoint[] leds)
        {
            var c = (Cfg)scene;
            double t = ctx.T * c.Speed * (c.Single ? 0.5 : 0.16);
            for (int i = 0; i < leds.Length; i++)
            {
                double u = leds[i].X * c.Aspect / c.Size, v = (c.Strip ? 0.5 : leds[i].Y) / c.Size;
                double w = SceneKit.Noise(u * 0.9 + 17, v * 0.9 - t * 1.3);   // the field the others are pushed about by
                double hue = SceneKit.Noise(u * 0.7 + w * 1.4 + t, v * 0.7 + 31 + w), light = 0.65 * SceneKit.Noise(u * 1.3 + 53 - t, v * 1.3 + w * 1.6) + 0.35 * SceneKit.Noise(u * 2.9 + t * 2, v * 2.9 + 71);
                double k = ColorMath.SmoothStep((light + 0.05 - 0.6 * c.Gaps) / (0.62 - 0.35 * c.Gaps)), r, g, b;
                SceneKit.FromList(c.Colors, hue * 1.5 + t * 0.13, out r, out g, out b);
                SceneKit.Put(ctx.Rgb, i, c.Bg[0] + (r - c.Bg[0]) * k, c.Bg[1] + (g - c.Bg[1]) * k, c.Bg[2] + (b - c.Bg[2]) * k);
            }
        }
    }

    /// <summary>Soap film: the sliding colors of a soap bubble - narrow bands that follow the thickness of the film as it runs down and is stirred.</summary>
    public class SoapEffect : SceneEffect
    {
        static readonly ParamSpec[] _params =
        {
            SceneKit.Colors(new[] { "#ff70c0", "#ffd860", "#60ffb0", "#50b0ff", "#a070ff" }),
            EffectSupport.Speed(1.0, "How fast the film moves."),
            ParamSpec.Number("bands", "Bands", 2.2, 0.5, 6, 0.1, "", "How many rounds of color lie over the film.").InGroup("Shape"),
            ParamSpec.Number("stir", "Stirring", 0.6, 0, 1.5, 0.05, "", "How much the film is stirred (0 = it only runs).").InGroup("Motion")
        };
        class Cfg : SceneConfig { public double Bands, Stir; }
        public override string Id { get { return "soap"; } }
        public override string Name { get { return "Soap film"; } }
        public override string Description { get { return "The sliding colors of a soap bubble: bands that run and swirl over the device."; } }
        public override ParamSpec[] Params { get { return _params; } }
        protected override SceneConfig New() { return new Cfg(); }

        protected override void Start(RenderContext ctx, SceneConfig scene, EffectParams p) { var c = (Cfg)scene; c.Bands = Num(p, "bands"); c.Stir = Num(p, "stir"); }

        protected override void Paint(RenderContext ctx, SceneConfig scene, LedPoint[] leds)
        {
            var c = (Cfg)scene;
            double t = ctx.T * c.Speed * 0.22;
            for (int i = 0; i < leds.Length; i++)
            {
                double u = leds[i].X * c.Aspect, v = c.Strip ? u * 0.4 : leds[i].Y, a = SceneKit.Noise(u * 1.1 + t * 1.2, v * 1.6 + 11), b0 = SceneKit.Noise(u * 1.9 - t * 1.7 + 5, v * 1.9 + a * 2 + 23);
                double film = 0.35 * v + c.Stir * (a * 0.6 + b0 * 0.4) - t * 0.5, r, g, b;
                SceneKit.FromList(c.Colors, film * c.Bands, out r, out g, out b);
                double sheen = 0.78 + 0.22 * Math.Cos(2 * Math.PI * film * c.Bands * 2);   // the film is brightest where its bands are
                SceneKit.Put(ctx.Rgb, i, r * sheen, g * sheen, b * sheen);
            }
        }
    }

    /// <summary>Watercolor: drops of paint fall on wet paper, spread with a darker rim, run into each other and dry away.</summary>
    public class WatercolorEffect : SceneEffect
    {
        static readonly ParamSpec[] _params =
        {
            SceneKit.Colors(new[] { "#2060ff", "#e02070", "#ffb020", "#10b080", "#8030d0" }),
            ParamSpec.Color("paper", "Paper color", "#30302a", "Color of the paper.").InGroup("Colors"),
            EffectSupport.Speed(1.0, "How fast the paint spreads and dries."),
            ParamSpec.Number("count", "Drops", 8, 1, 14, 1, "", "How many drops are on the paper at once.").InGroup("Shape"),
            SceneKit.Size(0.9, 0.2, 2).OnRow()
        };
        const int Most = 14;
        class Cfg : SceneConfig { public int[] Paper; public int Count, Next; public double Size, Wait; public readonly double[] X = new double[Most], Y = new double[Most], Age = new double[Most], Seed = new double[Most]; public readonly int[][] Col = new int[Most][]; }
        public override string Id { get { return "watercolor"; } }
        public override string Name { get { return "Watercolor"; } }
        public override string Description { get { return "Drops of paint fall on wet paper, spread, run into each other and dry away."; } }
        public override ParamSpec[] Params { get { return _params; } }
        protected override SceneConfig New() { return new Cfg(); }
        const double Life = 9;   // seconds from its fall until a drop has dried away, at speed 1

        protected override void Start(RenderContext ctx, SceneConfig scene, EffectParams p)
        {
            var c = (Cfg)scene;
            c.Paper = Color(p, "paper"); c.Count = Int(p, "count"); c.Size = Num(p, "size");
            for (int k = 0; k < Most; k++) c.Age[k] = Life;
            for (int k = 0; k < c.Count; k++) { Fall(c, ctx.State.Rnd); c.Age[k] = Life * (1 - (k + 1.0) / c.Count) * 0.9; }   // the paper is painted already
            c.Wait = Life / c.Count * 0.5;
        }

        static void Fall(Cfg c, Random rnd)
        {
            int k = c.Next % c.Count;
            c.Col[k] = EffectSupport.InTurn(c.Colors, c.Next); c.Next++;
            c.X[k] = rnd.NextDouble(); c.Y[k] = rnd.NextDouble(); c.Age[k] = 0; c.Seed[k] = rnd.NextDouble() * 50;
        }

        protected override void Move(RenderContext ctx, SceneConfig scene, double seconds)
        {
            var c = (Cfg)scene; double dt = seconds * c.Speed;
            for (int k = 0; k < c.Count; k++) c.Age[k] += dt;
            c.Wait -= dt;
            if (c.Wait <= 0) { Fall(c, ctx.State.Rnd); c.Wait += Life / c.Count; }
        }

        protected override void Paint(RenderContext ctx, SceneConfig scene, LedPoint[] leds)
        {
            var c = (Cfg)scene;
            for (int i = 0; i < leds.Length; i++)
            {
                double r = c.Paper[0], g = c.Paper[1], b = c.Paper[2];
                for (int n = c.Count; n > 0; n--)
                {
                    int k = ((c.Next - n) % c.Count + c.Count) % c.Count;   // the oldest first: wet paint runs over what was there
                    double f = c.Age[k] / Life;
                    if (f >= 1 || c.Col[k] == null) continue;
                    double d = SceneKit.Dist(ctx, leds[i], c.X[k], c.Y[k], c.Aspect) * (c.Strip ? c.Aspect : 1);
                    double reach = c.Size * (0.25 + 0.75 * Math.Sqrt(Math.Min(1, f * 1.8))) * (0.75 + 0.5 * SceneKit.Noise(leds[i].X * c.Aspect * 3 + c.Seed[k], leds[i].Y * 3));
                    double e = d / reach;
                    if (e >= 1) continue;
                    double wet = Math.Min(1, c.Age[k] / 0.35) * (1 - ColorMath.SmoothStep((f - 0.55) / 0.45)), cover = wet * ColorMath.SmoothStep((1 - e) * 5) * (0.6 + 0.4 * e * e);   // the pigment gathers at the rim
                    int[] col = c.Col[k];
                    r += (col[0] - r) * cover; g += (col[1] - g) * cover; b += (col[2] - b) * cover;
                }
                SceneKit.Put(ctx.Rgb, i, r, g, b);
            }
        }
    }

    /// <summary>Fractal: a Julia set whose shape keeps changing, colored by how soon its points fly away.</summary>
    public class FractalEffect : SceneEffect
    {
        static readonly ParamSpec[] _params =
        {
            SceneKit.Colors(new[] { "#1000a0", "#0090ff", "#40ffd0", "#ffe040", "#ff3080" }),
            EffectSupport.Background("#000004", "Color of the points that never fly away."),
            EffectSupport.Speed(1.0, "How fast the shape changes."),
            ParamSpec.Number("zoom", "Zoom", 1, 0.4, 4, 0.1, "×", "How close the picture is looked at.").InGroup("Shape")
        };
        class Cfg : SceneConfig { public double Zoom; }
        public override string Id { get { return "fractal"; } }
        public override string Name { get { return "Fractal"; } }
        public override string Description { get { return "A fractal - a Julia set - whose shape keeps changing while its colors run through it."; } }
        public override ParamSpec[] Params { get { return _params; } }
        protected override SceneConfig New() { return new Cfg(); }
        const int Steps = 24;

        protected override void Start(RenderContext ctx, SceneConfig scene, EffectParams p) { var c = (Cfg)scene; c.Zoom = Num(p, "zoom"); }

        protected override void Paint(RenderContext ctx, SceneConfig scene, LedPoint[] leds)
        {
            var c = (Cfg)scene;
            double t = ctx.T * c.Speed * 0.22;
            double cx = 0.7885 * Math.Cos(t) * (0.96 + 0.06 * Math.Sin(t * 0.41)), cy = 0.7885 * Math.Sin(t * 1.0173);   // round the edge of the set: the shapes are richest there
            double scale = 1.75 / c.Zoom, ox = c.Single ? 0.45 * Math.Cos(t * 1.7) : 0, oy = c.Single || c.Strip ? 0.4 * Math.Sin(t * 1.31) : 0;
            for (int i = 0; i < leds.Length; i++)
            {
                double x = ((leds[i].X - 0.5) * c.Aspect * 0.62 + ox) * scale, y = ((c.Strip ? 0 : leds[i].Y - 0.5) + oy) * scale;
                int n = 0; double q = 0;
                while (n < Steps && (q = x * x + y * y) < 16) { double nx = x * x - y * y + cx; y = 2 * x * y + cy; x = nx; n++; }
                if (n >= Steps) { ColorMath.Set(ctx.Rgb, i * 3, c.Bg, 1); continue; }
                double soon = n + 1 - Math.Log(Math.Log(Math.Max(q, 2.8)) * 0.5 / Math.Log(2)) / Math.Log(2), r, g, b;
                SceneKit.FromList(c.Colors, soon * 0.06 + t * 0.09, out r, out g, out b);
                double k = ColorMath.Clamp01(0.25 + soon / 9) * (1 - ColorMath.SmoothStep((soon - 10) / (Steps - 10.0)));   // it runs out softly into the points that stay
                SceneKit.Put(ctx.Rgb, i, c.Bg[0] + (r - c.Bg[0]) * k, c.Bg[1] + (g - c.Bg[1]) * k, c.Bg[2] + (b - c.Bg[2]) * k);
            }
        }
    }

    /// <summary>Honeycomb: cells of six sides breathe each in its own time, and a wave runs through them now and then. Along a strip the cells lie side by side.</summary>
    public class HoneycombEffect : SceneEffect
    {
        static readonly ParamSpec[] _params =
        {
            SceneKit.Colors(new[] { "#ffa000", "#ff5a00", "#ffd040" }),
            EffectSupport.Background("#080300", "Color of the walls between the cells."),
            EffectSupport.Speed(1.0, "How fast the cells glow up and fade."),
            ParamSpec.Number("cell", "Cell size", 2.4, 1, 6, 0.1, "keys", "How wide a cell is.").InGroup("Shape").OnRow(),
            ParamSpec.Number("walls", "Walls", 0.5, 0, 1, 0.01, "", "How dark the walls between the cells are.").InGroup("Shape").OnRow()
        };
        class Cfg : SceneConfig { public double Cell, Walls; }
        public override string Id { get { return "honeycomb"; } }
        public override string Name { get { return "Honeycomb"; } }
        public override string Description { get { return "Cells with six sides glow up and fade each in its own time, and a wave runs through them."; } }
        public override ParamSpec[] Params { get { return _params; } }
        protected override SceneConfig New() { return new Cfg(); }

        protected override void Start(RenderContext ctx, SceneConfig scene, EffectParams p) { var c = (Cfg)scene; c.Cell = Num(p, "cell") * SceneKit.KeyHeight(ctx.Zone) / Math.Sqrt(3); c.Walls = Num(p, "walls"); }

        protected override void Paint(RenderContext ctx, SceneConfig scene, LedPoint[] leds)
        {
            var c = (Cfg)scene;
            double t = ctx.T * c.Speed;
            for (int i = 0; i < leds.Length; i++)
            {
                double u = (leds[i].X - 0.5) * c.Aspect, v = c.Strip ? 0 : leds[i].Y - 0.5, edge;
                int q, s;
                if (c.Strip)
                {
                    double at = u / (c.Cell * Math.Sqrt(3)) + 0.5; q = (int)Math.Floor(at); s = 0;
                    edge = Math.Abs(at - q - 0.5) * 2;
                }
                else
                {
                    // the cell whose middle is nearest (axial coordinates, rounded in the three directions of the comb)
                    double fq = (Math.Sqrt(3) / 3 * u - v / 3) / c.Cell, fs = 2.0 / 3 * v / c.Cell, fz = -fq - fs;
                    double rq = Math.Round(fq), rs = Math.Round(fs), rz = Math.Round(fz), dq = Math.Abs(rq - fq), ds = Math.Abs(rs - fs), dz = Math.Abs(rz - fz);
                    if (dq > ds && dq > dz) rq = -rs - rz; else if (ds > dz) rs = -rq - rz;
                    q = (int)rq; s = (int)rs;
                    double mx = c.Cell * Math.Sqrt(3) * (rq + rs / 2), my = c.Cell * 1.5 * rs;
                    edge = Math.Sqrt((u - mx) * (u - mx) + (v - my) * (v - my)) / (c.Cell * 0.95);
                }
                double own = SceneKit.Hash(q + 1000, s + 1000), far = Math.Sqrt(q * q + s * s + (double)q * s) * c.Cell * 1.7;
                double glow = 0.5 + 0.5 * Math.Sin(t * (0.9 + 1.1 * own) + own * 40), wave = Math.Max(0, 1 - Math.Abs(SceneKit.Fract(t * 0.137) * 5 - 1 - far) * 3);
                double k = Math.Min(1, 0.12 + 0.88 * glow * glow + wave) * (1 - c.Walls * ColorMath.SmoothStep((edge - 0.55) / 0.45));
                int[] col = c.Colors[(int)(own * 0.9999 * c.Colors.Count)];
                SceneKit.Put(ctx.Rgb, i, c.Bg[0] + (col[0] - c.Bg[0]) * k, c.Bg[1] + (col[1] - c.Bg[1]) * k, c.Bg[2] + (col[2] - c.Bg[2]) * k);
            }
        }
    }

    /// <summary>Contour map: the lines of equal height of a land that slowly rises and sinks.</summary>
    public class ContourEffect : SceneEffect
    {
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Colors("colors", "Colors", new[] { "#00a060", "#c0d020", "#ff9020", "#ffffff" }, "Color of the lines from the lowest to the highest.").InGroup("Colors"),
            EffectSupport.Background("#001018", "Color of the land between the lines."),
            EffectSupport.Speed(1.0, "How fast the land changes."),
            ParamSpec.Number("lines", "Lines", 4, 2, 12, 1, "", "How many lines there are between the lowest and the highest place.").InGroup("Shape"),
            ParamSpec.Number("width", "Line width", 0.35, 0.1, 0.9, 0.05, "", "How much of the space between two lines a line takes.").InGroup("Shape")
        };
        class Cfg : SceneConfig { public double Lines, Width; }
        public override string Id { get { return "contour"; } }
        public override string Name { get { return "Contour map"; } }
        public override string Description { get { return "The lines of equal height of a map whose hills slowly rise and sink."; } }
        public override ParamSpec[] Params { get { return _params; } }
        protected override SceneConfig New() { return new Cfg(); }

        protected override void Start(RenderContext ctx, SceneConfig scene, EffectParams p) { var c = (Cfg)scene; c.Lines = Int(p, "lines"); c.Width = Num(p, "width"); }

        protected override void Paint(RenderContext ctx, SceneConfig scene, LedPoint[] leds)
        {
            var c = (Cfg)scene;
            double t = ctx.T * c.Speed * (c.Single ? 0.3 : 0.12);
            for (int i = 0; i < leds.Length; i++)
            {
                double u = leds[i].X * c.Aspect * 0.8, v = c.Strip ? 0.5 : leds[i].Y * 0.8;
                double height = 0.72 * SceneKit.Noise(u + t, v + t * 0.6 + 9) + 0.28 * SceneKit.Noise(u * 2.1 - t * 1.4 + 40, v * 2.1 + t);
                height = ColorMath.Clamp01((height - 0.22) / 0.56);
                double at = height * c.Lines, k = ColorMath.SmoothStep((c.Width - Math.Abs(SceneKit.Fract(at) - 0.5) * 2 + 0.25) / 0.35);
                ColorMath.GradientClamped(c.Colors, height, c.Rgb3, 0);
                SceneKit.Put(ctx.Rgb, i, c.Bg[0] + (c.Rgb3[0] - c.Bg[0]) * k, c.Bg[1] + (c.Rgb3[1] - c.Bg[1]) * k, c.Bg[2] + (c.Rgb3[2] - c.Bg[2]) * k);
            }
        }
    }

    /// <summary>Shape shifter: a circle turns into a square, the square into a triangle, and that into a circle again. Along a strip a band grows and shrinks from shape to shape.</summary>
    public class ShapesEffect : SceneEffect, IOverKeys
    {
        static readonly ParamSpec[] _params =
        {
            SceneKit.Colors(new[] { "#ff3060", "#30c0ff", "#ffc020" }),
            EffectSupport.Background("#000000", "Color of the zone around the shape."),
            EffectSupport.Speed(1.0, "How fast the shapes change."),
            SceneKit.Size(0.95, 0.3, 1.4).OnRow(),
            ParamSpec.Number("turns", "Turns", 1, 0, 4, 1, "", "How often the shape turns round while it goes through all its forms.").InGroup("Motion").OnArea(),
            ParamSpec.Bool("outline", "Outline only", false, "On: the edge of the shape alone. Off: the whole shape.").InGroup("Shape").OnRow()
        };
        class Cfg : SceneConfig { public double Size, Turns; public bool Outline; }
        public override string Id { get { return "shapes"; } }
        public override string Name { get { return "Shape shifter"; } }
        public override string Description { get { return "A circle turns into a square, the square into a triangle, and that into a circle again."; } }
        public override ParamSpec[] Params { get { return _params; } }
        protected override SceneConfig New() { return new Cfg(); }
        const double Each = 2.4;   // seconds a form has, its change into the next among them, at speed 1
        const int Forms = 3;

        /// <summary>As many forms as it takes until the first form comes back in the first color.</summary>
        public override double CycleSeconds(EffectParams p, ZoneInfo zone)
        {
            int n = Math.Min(ParamSpec.MaxColors, p.Colors("colors", (string[])_params[0].Default).Count);
            return Forms * EffectSupport.StepsOfColors(n, Forms) * Each / Num(p, "speed");
        }

        protected override void Start(RenderContext ctx, SceneConfig scene, EffectParams p) { var c = (Cfg)scene; c.Size = Num(p, "size"); c.Turns = Int(p, "turns"); c.Outline = Flag(p, "outline"); }

        protected override void Paint(RenderContext ctx, SceneConfig scene, LedPoint[] leds)
        {
            var c = (Cfg)scene;
            double at = ctx.T * c.Speed / Each, f = SceneKit.Fract(at), change = ColorMath.SmoothStep((f - 0.55) / 0.45);
            long n = (long)Math.Floor(at);
            int now = (int)(n % Forms), next = (now + 1) % Forms;
            int[] col = SceneKit.Lerp(EffectSupport.InTurn(c.Colors, n), EffectSupport.InTurn(c.Colors, n + 1), change, c.Int3);
            double turn = 2 * Math.PI * c.Turns * SceneKit.Fract(at / Forms), ca = Math.Cos(turn), sa = Math.Sin(turn), half = 0.5 * c.Size, soft = 0.6 * SceneKit.KeyHeight(ctx.Zone);
            for (int i = 0; i < leds.Length; i++)
            {
                double off;
                if (c.Strip) { double w = Width(now) + (Width(next) - Width(now)) * change; off = Math.Abs(leds[i].X - 0.5) * c.Aspect - half * w; }
                else
                {
                    double u = (leds[i].X - 0.5) * c.Aspect, v = leds[i].Y - 0.5, x = u * ca + v * sa, y = v * ca - u * sa;
                    double a = Off(now, x, y, half); off = a + (Off(next, x, y, half) - a) * change;
                }
                double k = ColorMath.SmoothStep(0.5 - (c.Outline && !c.Single ? Math.Abs(off) - soft * 0.5 : off) / soft);
                if (c.Single) k = 0.35 + 0.65 * (1 - Math.Sin(Math.PI * change));   // one light: it dims while the form changes
                SceneKit.Put(ctx.Rgb, i, c.Bg[0] + (col[0] - c.Bg[0]) * k, c.Bg[1] + (col[1] - c.Bg[1]) * k, c.Bg[2] + (col[2] - c.Bg[2]) * k);
            }
        }

        /// <summary>How wide a form is along a strip, in halves of the size: the circle, the square, the triangle.</summary>
        static double Width(int form) { return form == 0 ? 1.7 : form == 1 ? 2.8 : 0.7; }

        /// <summary>How far a place lies outside a form (below 0: inside): the circle, the square, the triangle.</summary>
        static double Off(int form, double x, double y, double half)
        {
            if (form == 0) return Math.Sqrt(x * x + y * y) - half;
            if (form == 1) return Math.Max(Math.Abs(x), Math.Abs(y)) - half * 0.88;
            return Math.Max(Math.Abs(x) * 0.866 - y * 0.5, y) - half * 0.6;
        }
    }

    /// <summary>Crystal: the facets of a cut stone catch a light that wanders round it and flash up one after another.</summary>
    public class CrystalEffect : SceneEffect
    {
        static readonly ParamSpec[] _params =
        {
            SceneKit.Colors(new[] { "#2080ff", "#7040ff", "#20d0ff" }),
            ParamSpec.Color("flash", "Flash color", "#ffffff", "Color of a facet that catches the light.").InGroup("Colors"),
            EffectSupport.Speed(1.0, "How fast the light wanders round the stone."),
            ParamSpec.Number("count", "Facets", 16, 4, 40, 1, "", "How many facets the stone has.").InGroup("Shape").OnRow(),
            ParamSpec.Number("sharp", "Sharpness", 0.6, 0, 1, 0.01, "", "How suddenly a facet flashes.").InGroup("Shape")
        };
        class Cfg : SceneConfig { public int[] Flash; public int Count; public double Sharp; public int[] Facet; public double[] Angle, Level; public LedPoint[] Of; }
        public override string Id { get { return "crystal"; } }
        public override string Name { get { return "Crystal"; } }
        public override string Description { get { return "The facets of a cut stone flash up one after another as a light wanders round it."; } }
        public override ParamSpec[] Params { get { return _params; } }
        protected override SceneConfig New() { return new Cfg(); }

        protected override void Start(RenderContext ctx, SceneConfig scene, EffectParams p)
        {
            var c = (Cfg)scene;
            c.Flash = Color(p, "flash"); c.Count = Int(p, "count"); c.Sharp = Num(p, "sharp");
            c.Angle = new double[c.Count]; c.Level = new double[c.Count];
            for (int k = 0; k < c.Count; k++) c.Angle[k] = SceneKit.Hash(k, 77) * 2 * Math.PI;
        }

        /// <summary>Every LED's facet - the one whose middle is nearest - once for a set of LEDs. The middles lie one to a part of the zone, so that no facet is left without a LED.</summary>
        static void Cut(Cfg c, LedPoint[] leds)
        {
            c.Of = leds; c.Facet = new int[leds.Length];
            int rows = c.Strip ? 1 : Math.Max(1, (int)Math.Round(Math.Sqrt(c.Count / c.Aspect))), across = (c.Count + rows - 1) / rows;
            for (int i = 0; i < leds.Length; i++)
            {
                double best = double.MaxValue;
                for (int k = 0; k < c.Count; k++)
                {
                    double x = (k % across + 0.15 + 0.7 * SceneKit.Hash(k, 5)) / across, y = c.Strip ? leds[i].Y : (k / across + 0.15 + 0.7 * SceneKit.Hash(k, 9)) / rows;
                    double d = (leds[i].X - x) * (leds[i].X - x) * c.Aspect * c.Aspect + (leds[i].Y - y) * (leds[i].Y - y);
                    if (d < best) { best = d; c.Facet[i] = k; }
                }
            }
        }

        protected override void Paint(RenderContext ctx, SceneConfig scene, LedPoint[] leds)
        {
            var c = (Cfg)scene;
            if (!ReferenceEquals(c.Of, leds)) Cut(c, leds);
            double t = ctx.T * c.Speed, sharp = 2 + 30 * c.Sharp;
            for (int k = 0; k < c.Count; k++)
                c.Level[k] = Math.Max(Math.Pow(0.5 + 0.5 * Math.Cos(t * 1.1 - c.Angle[k]), sharp), 0.8 * Math.Pow(0.5 + 0.5 * Math.Cos(t * 0.6793 + c.Angle[k] * 3), sharp));   // two lights, which never fall into step
            for (int i = 0; i < leds.Length; i++)
            {
                int k = c.Facet[i]; double lit = c.Level[k], body = 0.16 + 0.34 * SceneKit.Hash(k, 31) + 0.3 * Math.Min(1, lit * 2);
                int[] col = c.Colors[k % c.Colors.Count];
                SceneKit.Put(ctx.Rgb, i, col[0] * body + (c.Flash[0] - col[0] * body) * lit, col[1] * body + (c.Flash[1] - col[1] * body) * lit, col[2] * body + (c.Flash[2] - col[2] * body) * lit);
            }
        }
    }
}
