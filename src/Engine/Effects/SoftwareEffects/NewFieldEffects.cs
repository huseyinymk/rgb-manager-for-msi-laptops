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
    // The "field" effects: the color of a LED is a function of where it is and what time it is - no state,
    // so they look the same at any frame rate and after any pause. One file for the family (eleven small classes).

    /// <summary>Kaleidoscope: a drifting pattern seen through mirrors - every wedge around the centre shows the same picture, mirrored.</summary>
    public class KaleidoscopeEffect : EffectBase
    {
        static readonly string[] Palette = { "#ff2d95", "#ffd500", "#00e5ff", "#7a3cff" };   // the spec's default colors, and the fallback when a layer has none
        static readonly ParamSpec[] _params =
        {
            SceneKit.Colors(Palette),
            EffectSupport.Speed(1.0, "How fast the pattern drifts and turns."),
            // "Wedges", as its help says: "Segments" is Car welcome lights' chunks of light, one key and one
            // translation for both
            ParamSpec.Number("segments", "Wedges", 6, 2, 12, 1, "", "How many mirrored wedges there are around the center.").InGroup("Shape").OnRow(),
            ParamSpec.Number("scale", "Scale", 1.0, 0.3, 3, 0.05, "×", "How fine the pattern is.").InGroup("Shape").OnRow()
        };
        class Cfg : EffectConfig { public List<int[]> Colors; public double Speed, Seg, Scale, Aspect; }
        public override string Id { get { return "kaleidoscope"; } }
        public override string Name { get { return "Kaleidoscope"; } }
        public override string Description { get { return "A drifting pattern mirrored in wedges around the center, like looking into a kaleidoscope."; } }
        public override ParamSpec[] Params { get { return _params; } }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg(); EffectParams p = ctx.Params;
                c.Colors = EffectSupport.Take(p.Colors("colors", Palette), ParamSpec.MaxColors);
                c.Speed = p.Num("speed", 1.0); c.Seg = p.Num("segments", 6); c.Scale = p.Num("scale", 1.0);
                c.Aspect = EffectSupport.AspectX(ctx.Zone);
                // the pattern's smallest pieces four keys or cells across at least (12.6 x the scale waves over the
                // zone's height): they were under three on a keyboard, and the mirrored wedges could not be told from chance
                if (ctx.Zone != null && ctx.Zone.Is2D) c.Scale = EffectSupport.InRoom(c.Scale, EffectSupport.CellsDown(ctx.Zone) * 2 * Math.PI / 12.6 / 4);
                c.Stamp(ctx); ctx.State.Extra = c;
            }
            double t = ctx.T * c.Speed, wedge = 2 * Math.PI / c.Seg;
            LedPoint[] leds = ctx.Leds;
            for (int i = 0; i < leds.Length; i++)
            {
                double dx = (leds[i].X - 0.5) * c.Aspect, dy = leds[i].Y - 0.5;
                double r = Math.Sqrt(dx * dx + dy * dy), a = Math.Atan2(dy, dx) + t * 0.15;
                a -= Math.Floor(a / wedge) * wedge;
                a = Math.Abs(a - wedge * 0.5);                                   // the mirror in the middle of the wedge
                double u = r * Math.Cos(a) * 6 * c.Scale, w = r * Math.Sin(a) * 6 * c.Scale;
                double v = Math.Sin(u * 1.3 + t * 0.9) + Math.Sin(w * 2.1 - t * 0.6) + Math.Sin((u + w) * 0.9 + t * 0.4);
                double cr, cg, cb; SceneKit.FromList(c.Colors, v / 6.0 + 0.5 + t * 0.03, out cr, out cg, out cb);
                double k = 0.55 + 0.45 * Math.Sin(u - w + t);
                SceneKit.Put(ctx.Rgb, i, cr * k, cg * k, cb * k);
            }
        }
    }

    /// <summary>Vortex: colors swirl around a dark core, turning faster the closer they are to it and sinking into it.</summary>
    public class VortexEffect : EffectBase
    {
        static readonly string[] Palette = { "#7a3cff", "#00c8ff", "#ff2d95" };   // the spec's default colors, and the fallback when a layer has none
        static readonly ParamSpec[] _params =
        {
            SceneKit.Colors(Palette),
            EffectSupport.Speed(1.0, "How fast the swirl turns."),
            ParamSpec.Number("twist", "Twist", 1.2, 0, 4, 0.05, "", "How much faster the swirl turns near the core than at the rim.").InGroup("Shape"),
            ParamSpec.Number("core", "Core size", 0.12, 0, 0.5, 0.01, "", "Size of the dark core in the middle.").InGroup("Shape").OnRow(),
            ParamSpec.Number("centerX", "Center X", 0.5, 0, 1, 0.01, "", "Where the core is, across the width.").InGroup("Shape"),
            ParamSpec.Number("centerY", "Center Y", 0.5, 0, 1, 0.01, "", "Where the core is, down the height.").InGroup("Shape"),
            ParamSpec.Bool("reverse", "Reverse", false, "Turn the other way.").InGroup("Motion")
        };
        class Cfg : EffectConfig { public List<int[]> Colors; public double Speed, Twist, Core, Cx, Cy, Aspect; public bool Reverse; }
        public override string Id { get { return "vortex"; } }
        public override string Name { get { return "Vortex"; } }
        public override string Description { get { return "Arms of color spiral into a dark core, faster and faster the closer they get."; } }
        public override ParamSpec[] Params { get { return _params; } }
        /// <summary>The colors have turned once round every LED: the list's position grows by 0.35 a second × speed.</summary>
        public override double CycleSeconds(EffectParams p, ZoneInfo zone) { return 1.0 / (0.35 * p.Num("speed", 1.0)); }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg(); EffectParams p = ctx.Params;
                c.Colors = EffectSupport.Take(p.Colors("colors", Palette), ParamSpec.MaxColors);
                c.Speed = p.Num("speed", 1.0); c.Reverse = p.Bool("reverse", false); c.Twist = p.Num("twist", 1.2); c.Core = p.Num("core", 0.12);
                c.Cx = EffectSupport.Clamp(p.Num("centerX", 0.5), 0, 1); c.Cy = EffectSupport.Clamp(p.Num("centerY", 0.5), 0, 1);
                c.Aspect = EffectSupport.AspectX(ctx.Zone);
                c.Stamp(ctx); ctx.State.Extra = c;
            }
            double t = c.Reverse ? -ctx.T * c.Speed : ctx.T * c.Speed;
            LedPoint[] leds = ctx.Leds;
            for (int i = 0; i < leds.Length; i++)
            {
                double dx = (leds[i].X - c.Cx) * c.Aspect, dy = leds[i].Y - c.Cy;
                double r = Math.Sqrt(dx * dx + dy * dy), a = Math.Atan2(dy, dx);
                double pos = a / (2 * Math.PI) * 2 + c.Twist * 0.35 / (r + 0.18) + Math.Log(r + 0.06) * 0.6 + t * 0.35;
                double cr, cg, cb; SceneKit.FromList(c.Colors, pos, out cr, out cg, out cb);
                // a single light sits in the core: it shows the rim's color instead of staying dark
                double k = leds.Length == 1 ? 1.0 : ColorMath.SmoothStep((r - c.Core * 0.5) / (c.Core * 1.2 + 0.02));
                SceneKit.Put(ctx.Rgb, i, cr * k, cg * k, cb * k);
            }
        }
    }

    /// <summary>Moiré: two gratings of fine lines turn over each other and large, slow interference bands appear between them.</summary>
    public class MoireEffect : EffectBase
    {
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Color("colorA", "Color A", "#00e5ff", "Color where the two gratings let light through.").InGroup("Colors"),
            ParamSpec.Color("colorB", "Color B", "#12003a", "Color where they block each other.").InGroup("Colors"),
            EffectSupport.Speed(1.0, "How fast the gratings turn."),
            ParamSpec.Number("lines", "Lines", 9, 3, 24, 0.5, "", "How many lines each grating has across the device.").InGroup("Shape")
        };
        class Cfg : EffectConfig { public int[] A, B; public double Speed, Lines, Aspect; }
        const double SingleX = 0.25, SingleY = 0.1;   // where a single light looks at the gratings, from the middle (Render)
        public override string Id { get { return "moire"; } }
        public override string Name { get { return "Moiré"; } }
        public override string Description { get { return "Two gratings of fine lines turn over each other; broad bands of light wander where they interfere."; } }
        public override ParamSpec[] Params { get { return _params; } }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg(); EffectParams p = ctx.Params;
                c.A = p.Color("colorA", "#00e5ff"); c.B = p.Color("colorB", "#12003a");
                c.Speed = p.Num("speed", 1.0); c.Lines = p.Num("lines", 9); c.Aspect = EffectSupport.AspectX(ctx.Zone);
                // a line and its gap take ten keys at least: nine of them were a scatter of lit keys on a keyboard
                if (ctx.Zone != null && ctx.Zone.Is2D) c.Lines = EffectSupport.InRoom(c.Lines, EffectSupport.CellsAcross(ctx.Zone) / 10.0);
                c.Stamp(ctx); ctx.State.Extra = c;
            }
            double t = ctx.T * c.Speed, a1 = t * 0.21, a2 = -t * 0.13 + 0.4, f = c.Lines * 2 * Math.PI / c.Aspect;
            double c1 = Math.Cos(a1), s1 = Math.Sin(a1), c2 = Math.Cos(a2), s2 = Math.Sin(a2);
            LedPoint[] leds = ctx.Leds;
            bool single = leds.Length == 1;
            for (int i = 0; i < leds.Length; i++)
            {
                // a single light looks at the gratings a quarter of the way out from the middle: at the
                // middle both gratings stand still (0 whatever their angle) and it showed one color for good; out there
                // the bands wander over it as the gratings turn
                double x = single ? SingleX : (leds[i].X - 0.5) * c.Aspect, y = single ? SingleY : leds[i].Y - 0.5;
                double m = Math.Sin((x * c1 + y * s1) * f) * Math.Sin((x * c2 + y * s2) * f * 1.08 + t * 0.5);
                ColorMath.Mix(ctx.Rgb, i * 3, c.B, c.A, ColorMath.SmoothStep((m + 1) * 0.5));
            }
        }
    }

    /// <summary>Pool caustics: the shimmering net of bright lines that sunlight draws on the floor of a swimming pool.</summary>
    public class CausticsEffect : EffectBase
    {
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Color("color", "Light color", "#b8f4ff", "Color of the bright lines.").InGroup("Colors"),
            EffectSupport.Background("#004a8f", "Color of the water between the lines."),
            EffectSupport.Speed(1.0, "How fast the net of light shifts."),
            ParamSpec.Number("scale", "Scale", 1.0, 0.4, 3, 0.05, "×", "How fine the net is.").InGroup("Shape"),
            ParamSpec.Number("sharpness", "Sharpness", 0.6, 0, 1, 0.01, "", "How thin and bright the lines are.").InGroup("Shape")
        };
        class Cfg : EffectConfig { public int[] Light, Bg; public double Speed, Scale, Sharp, Aspect; }
        public override string Id { get { return "caustics"; } }
        public override string Name { get { return "Pool caustics"; } }
        public override string Description { get { return "The shimmering net of light that the sun draws on the floor of a pool."; } }
        public override ParamSpec[] Params { get { return _params; } }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg(); EffectParams p = ctx.Params;
                c.Light = p.Color("color", "#b8f4ff"); c.Bg = p.Color("bg", "#004a8f");
                c.Speed = p.Num("speed", 1.0); c.Scale = p.Num("scale", 1.0); c.Sharp = EffectSupport.Clamp(p.Num("sharpness", 0.6), 0, 1);
                c.Aspect = EffectSupport.AspectX(ctx.Zone);
                c.Stamp(ctx); ctx.State.Extra = c;
            }
            double t = ctx.T * c.Speed, power = 1.5 + c.Sharp * 6;
            LedPoint[] leds = ctx.Leds;
            for (int i = 0; i < leds.Length; i++)
            {
                double x = leds[i].X * c.Aspect * 4.2 * c.Scale, y = leds[i].Y * 4.2 * c.Scale;
                for (int k = 1; k <= 3; k++)
                {
                    double nx = x + 0.45 * Math.Sin(y * 1.7 + t * 0.9 + k * 1.3), ny = y + 0.45 * Math.Cos(x * 1.3 - t * 0.7 + k * 2.1);
                    x = nx; y = ny;
                }
                double v = 1.0 - Math.Abs(Math.Sin(x) * Math.Sin(y));
                ColorMath.Mix(ctx.Rgb, i * 3, c.Bg, c.Light, Math.Pow(v, power));
            }
        }
    }

    /// <summary>Waving flag: bands of color - a flag of your own - with the ripple of cloth in the wind running through them.</summary>
    public class FlagEffect : EffectBase
    {
        static readonly string[] Dirs = { "horizontal", "vertical" };
        // a band per color, at most this many: the list editor stops here - it took 16, and the ninth and
        // later colors were dropped without a word
        const int MostColors = 8;
        static readonly ParamSpec[] _params =
        {
            SceneKit.Colors(new[] { "#e30a17", "#ffffff", "#e30a17" }).UpTo(MostColors),
            ParamSpec.Enum("bands", "Bands", "horizontal", Dirs, EffectSupport.AxisLabels, "Whether the bands lie across or stand upright.").InGroup("Shape").OnArea(),
            EffectSupport.Speed(1.0, "How fast the wind moves the cloth."),
            ParamSpec.Number("waves", "Wave count", 2.0, 0.5, 6, 0.1, "", "How many ripples run through the cloth at once.").InGroup("Motion"),
            ParamSpec.Number("depth", "Depth", 0.45, 0, 1, 0.01, "", "How deep the folds are: how much darker the cloth is in them.").InGroup("Motion"),
            ParamSpec.Bool("reverse", "Reverse", false, "Let the wind blow from the other side.").InGroup("Motion").OnRow()
        };
        class Cfg : EffectConfig { public List<int[]> Colors; public bool Upright, Reverse; public double Speed, Waves, Depth; }
        public override string Id { get { return "flag"; } }
        public override string Name { get { return "Waving flag"; } }
        public override string Description { get { return "Bands of color like a flag, with the ripples of cloth in the wind running through them."; } }
        public override ParamSpec[] Params { get { return _params; } }

        /// <summary>
        /// The cloth is the same again when the ripples (3.2 a second of the effect's time)
        /// and the slow wave down the cloth that bends them have both come round: after 10π of it, sixteen ripples
        /// and five slow waves - 31.4 s at speed 1.
        /// </summary>
        public override double CycleSeconds(EffectParams p, ZoneInfo zone) { return 10 * Math.PI / p.Num("speed", 1.0); }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg(); EffectParams p = ctx.Params;
                c.Colors = EffectSupport.Take(p.Colors("colors", new[] { "#e30a17", "#ffffff", "#e30a17" }), MostColors);   // (a longer stored list still stops here)
                c.Upright = p.Enum("bands", "horizontal", Dirs) == "vertical"; c.Reverse = p.Bool("reverse", false);
                c.Speed = p.Num("speed", 1.0); c.Waves = p.Num("waves", 2.0); c.Depth = EffectSupport.Clamp(p.Num("depth", 0.45), 0, 1);
                c.Stamp(ctx); ctx.State.Extra = c;
            }
            double t = ctx.T * c.Speed;
            int n = c.Colors.Count;
            // a strip lays the bands along its length, whichever way they lie on the flag, and a
            // single light shows them one after another (all of them every 10π / 4 of the effect's time, a quarter of its
            // pass): their LEDs lie at the middle height, and the bands across - the default - put them all in the middle
            // band, the white of the default flag on every frame
            bool side = !ctx.Zone.Is2D, single = ctx.Leds.Length == 1;
            LedPoint[] leds = SceneKit.SceneLeds(ctx);   // (a strip's LEDs by their place along it)
            for (int i = 0; i < leds.Length; i++)
            {
                double x = leds[i].X, y = leds[i].Y, off = c.Reverse ? 1 - x : x;   // off: from the mast, where the wind comes from
                double phase = off * c.Waves * 2 * Math.PI - t * 3.2 + Math.Sin(y * 2.5 + t) * 0.6;
                double lift = 0.07 * Math.Sin(phase) * (0.3 + off);                 // the free end moves more than the hoist
                double along = single ? SceneKit.Fract(t * 4 / (10 * Math.PI)) : (c.Upright || side ? x : y + lift);
                int band = (int)(EffectSupport.Clamp(along, 0, 0.9999) * n);
                double shade = 1.0 - c.Depth * (0.5 - 0.5 * Math.Sin(phase + 0.9));
                int[] col = c.Colors[band];
                SceneKit.Put(ctx.Rgb, i, col[0] * shade, col[1] * shade, col[2] * shade);
            }
        }
    }

    /// <summary>Four corners: a color in each corner melting into the others across the zone, while the colors slowly change places (a single light shows the top-left corner's).</summary>
    public class CornersEffect : EffectBase
    {
        static readonly string[] Palette = { "#ff2d95", "#ffd500", "#00e5ff", "#7a3cff" };   // the spec's default colors, and the fallback when a layer has none
        // the colors that go round the corners, at most this many: the list editor stops here - it took
        // 16, and the ninth and later colors were dropped without a word
        const int MostColors = 8;
        static readonly ParamSpec[] _params =
        {
            SceneKit.Colors(Palette).UpTo(MostColors),
            EffectSupport.Speed(1.0, "How fast the colors move from corner to corner.")
        };
        class Cfg : EffectConfig { public List<int[]> Colors; public double Speed; public readonly int[] Tl = new int[3], Tr = new int[3], Br = new int[3], Bl = new int[3]; }
        public override string Id { get { return "corners"; } }
        public override string Name { get { return "Four corners"; } }
        public override string Description { get { return "A color in each corner, blending into the others across the device while they slowly change places."; } }
        public override ParamSpec[] Params { get { return _params; } }
        public override double CycleSeconds(EffectParams p, ZoneInfo zone) { return 16.0 / p.Num("speed", 1.0); }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg(); EffectParams p = ctx.Params;
                c.Colors = EffectSupport.Take(p.Colors("colors", Palette), MostColors);   // (a longer stored list still stops here)
                c.Speed = p.Num("speed", 1.0);
                c.Stamp(ctx); ctx.State.Extra = c;
            }
            double turn = ctx.T * c.Speed / 16.0;
            // the corners' colors into the cache's arrays (four new arrays every frame)
            int[] tl = SceneKit.FromList(c.Colors, turn, c.Tl), tr = SceneKit.FromList(c.Colors, turn + 0.25, c.Tr), br = SceneKit.FromList(c.Colors, turn + 0.5, c.Br), bl = SceneKit.FromList(c.Colors, turn + 0.75, c.Bl);
            LedPoint[] leds = ctx.Leds;
            if (leds.Length == 1)
            {
                // A single light: at the middle it showed the four corners mixed - the same grey-ish
                // color whatever the corners held. It shows the color of the top-left corner now, which walks through
                // the list as the colors change places.
                SceneKit.Put(ctx.Rgb, 0, tl[0], tl[1], tl[2]);
                return;
            }
            for (int i = 0; i < leds.Length; i++)
            {
                double x = ColorMath.SmoothStep(leds[i].X), y = ColorMath.SmoothStep(leds[i].Y);
                double r = (tl[0] * (1 - x) + tr[0] * x) * (1 - y) + (bl[0] * (1 - x) + br[0] * x) * y;
                double g = (tl[1] * (1 - x) + tr[1] * x) * (1 - y) + (bl[1] * (1 - x) + br[1] * x) * y;
                double b = (tl[2] * (1 - x) + tr[2] * x) * (1 - y) + (bl[2] * (1 - x) + br[2] * x) * y;
                SceneKit.Put(ctx.Rgb, i, r, g, b);
            }
        }
    }

    /// <summary>Turning gradient: a gradient through the colors lies across the zone and turns round its middle like a compass needle.</summary>
    public class RotGradientEffect : EffectBase
    {
        static readonly string[] Palette = { "#ff3b00", "#ffd500", "#00c8ff" };   // the spec's default colors, and the fallback when a layer has none
        static readonly ParamSpec[] _params =
        {
            SceneKit.Colors(Palette),
            EffectSupport.Speed(1.0, "How fast the gradient turns."),
            ParamSpec.Number("spread", "Spread", 1.0, 0.3, 3, 0.05, "×", "How much of the color list fits across the device.").InGroup("Shape"),
            ParamSpec.Bool("reverse", "Reverse", false, "Turn the other way.").InGroup("Motion").OnArea()
        };
        class Cfg : EffectConfig { public List<int[]> Colors; public double Speed, Spread, Aspect; public bool Reverse; }
        public override string Id { get { return "rotGradient"; } }
        public override string Name { get { return "Turning gradient"; } }
        public override string Description { get { return "A gradient through the colors that turns round the middle of the device like a compass needle."; } }
        public override ParamSpec[] Params { get { return _params; } }
        public override double CycleSeconds(EffectParams p, ZoneInfo zone) { return 2 * Math.PI / (0.5 * p.Num("speed", 1.0)); }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg(); EffectParams p = ctx.Params;
                c.Colors = EffectSupport.Take(p.Colors("colors", Palette), ParamSpec.MaxColors);
                c.Speed = p.Num("speed", 1.0); c.Reverse = p.Bool("reverse", false); c.Spread = p.Num("spread", 1.0); c.Aspect = EffectSupport.AspectX(ctx.Zone);
                c.Stamp(ctx); ctx.State.Extra = c;
            }
            double a = ctx.T * c.Speed * (c.Reverse ? -0.5 : 0.5), ca = Math.Cos(a), sa = Math.Sin(a);
            // the gradient runs there and back again (a triangle wave), so its two ends meet without a seam
            LedPoint[] leds = ctx.Leds;
            int n = c.Colors.Count;
            // a single light sits at the right-hand edge of the gradient: at the middle, where the
            // gradient turns round, it showed the one color of the middle for good; at the edge the colors pass over it,
            // there and back, as the gradient turns
            bool single = leds.Length == 1;
            for (int i = 0; i < leds.Length; i++)
            {
                double lx = single ? 1.0 : leds[i].X, ly = single ? 0.5 : leds[i].Y;
                double d = ((lx - 0.5) * c.Aspect * ca + (ly - 0.5) * sa) / c.Aspect * c.Spread + 0.5;
                double tri = Math.Abs(SceneKit.Fract(d * 0.5) * 2 - 1);             // 0..1..0
                double pos = tri * (n - 1);
                int k = (int)pos; if (k >= n - 1) k = Math.Max(0, n - 2);
                double f = n == 1 ? 0 : pos - k;
                int[] c0 = c.Colors[k], c1 = c.Colors[Math.Min(n - 1, k + 1)];
                SceneKit.Put(ctx.Rgb, i, c0[0] + (c1[0] - c0[0]) * f, c0[1] + (c1[1] - c0[1]) * f, c0[2] + (c1[2] - c0[2]) * f);
            }
        }
    }

    /// <summary>
    /// Tunnel: frames of light rush out of the distance toward you, one color after another. Each frame has the zone's own
    /// shape and grows from the middle past the rim, every one the same number of times the next one's size.
    /// On a keyboard it was a scatter of lit keys: its frames lay so close together that from
    /// one key row to the next one or two of them were skipped, and a row showed another frame than the row beside it. A
    /// frame is at least a key thick now and so is the dark between two of them (Cfg.Step), both measured in the zone's own
    /// keys or cells, and a key takes as much of a frame as it covers.
    /// </summary>
    public class TunnelEffect : EffectBase, IOverKeys
    {
        static readonly ParamSpec[] _params =
        {
            SceneKit.Colors(new[] { "#00e5ff", "#ff2d95" }),
            EffectSupport.Background("#000000", "Color between the frames."),
            EffectSupport.Speed(1.0, "How fast you fly through the tunnel."),
            // how close together the frames are (Render: 1.47 x this many from the middle to the rim,
            // the middle dark) - a label of its own: the frame animation's "Frames" are pictures. No closer than
            // the zone can show them apart (Cfg.Step), so a keyboard's three rows from the middle to the rim hold one or two
            ParamSpec.Number("rings", "Frames in sight", 5, 2, 12, 1, "", "How close together the frames are.").InGroup("Shape").OnRow(),
            ParamSpec.Number("width", "Frame width", 0.45, 0.1, 0.9, 0.01, "", "How much of the way from one frame to the next is lit, one LED at least.").InGroup("Shape"),
            ParamSpec.Bool("reverse", "Reverse", false, "Fly backward: the frames sink away into the distance.").InGroup("Motion")
        };
        class Cfg : EffectConfig
        {
            public List<int[]> Colors; public int[] Bg; public double Speed; public bool Reverse;
            public double Across, Down;   // half the zone in its cells (keys, LEDs); Down 0 = a strip
            public double Step, Width;    // ln of one frame's size to the next one's; the lit share of it
        }
        public override string Id { get { return "tunnel"; } }
        public override string Name { get { return "Tunnel"; } }
        public override string Description { get { return "Square frames of light rush out of the distance toward you as if you flew through a tunnel."; } }
        public override ParamSpec[] Params { get { return _params; } }
        /// <summary>One frame per color has come out of the distance: the frames move 0.6 of one a second × speed, and frame k wears color k.</summary>
        public override double CycleSeconds(EffectParams p, ZoneInfo zone) { return EffectSupport.Take(p.Colors("colors", new[] { "#00e5ff", "#ff2d95" }), ParamSpec.MaxColors).Count / (0.6 * p.Num("speed", 1.0)); }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg(); EffectParams p = ctx.Params;
                c.Colors = EffectSupport.Take(p.Colors("colors", new[] { "#00e5ff", "#ff2d95" }), ParamSpec.MaxColors);
                c.Bg = p.Color("bg", "#000000"); c.Speed = p.Num("speed", 1.0); c.Reverse = p.Bool("reverse", false); c.Width = p.Num("width", 0.45);
                bool flat = ctx.Zone != null && ctx.Zone.Is2D;
                c.Across = 0.5 * (flat ? EffectSupport.CellsAcross(ctx.Zone) : ctx.Leds.Length);
                c.Down = flat ? 0.5 * EffectSupport.CellsDown(ctx.Zone) : 0;
                // no closer than they can be told apart at the rim: a lit cell and a dark one from one frame to the next
                double room = flat ? c.Down : c.Across, least = -Math.Log(1 - Math.Min(0.8, 2.0 / Math.Max(0.5, room)));
                c.Step = 1.0 / EffectSupport.InRoom(p.Num("rings", 5) * 0.45, 1.0 / least);
                c.Stamp(ctx); ctx.State.Extra = c;
            }
            double t = ctx.T * c.Speed * (c.Reverse ? -0.6 : 0.6);
            int n = c.Colors.Count;
            LedPoint[] leds = SceneKit.SceneLeds(ctx);
            byte[] rgb = ctx.Rgb;
            for (int i = 0; i < leds.Length; i++) ColorMath.Set(rgb, i * 3, c.Bg, 1.0);
            if (leds.Length == 1 && leds[0].Parts == null)
            {
                // a single light: the frames pass it one after another
                double f = SceneKit.Fract(t);
                ColorMath.Mix(rgb, 0, c.Bg, c.Colors[((int)Math.Floor(t) % n + n) % n], ColorMath.Clamp01(f / 0.12) * ColorMath.Clamp01(1 - (f - c.Width) / 0.12));
                return;
            }
            // frame k is e^((t - k) x step) of the zone's size. From the smallest to be seen to the one that just leaves past the
            // rim: a nearer frame covers a farther one
            double reach = c.Down > 0 ? c.Down : c.Across, lit = 1 - Math.Exp(-c.Width * c.Step);
            int near = (int)Math.Ceiling(t - Math.Log(1 + (Math.Max(1, lit * reach * 2) + 1) / reach) / c.Step), far = (int)Math.Floor(t + Math.Log(25) / c.Step);
            for (int k = far; k >= near; k--)
            {
                double size = Math.Exp((t - k) * c.Step), w = size * c.Across, h = size * c.Down;
                double thick = Math.Max(1, lit * size * reach);
                double level = ColorMath.SmoothStep(size * 4);   // out of the dark at the far end
                int[] col = c.Colors[((k % n) + n) % n];
                for (int i = 0; i < leds.Length; i++)
                {
                    double x = Math.Abs(leds[i].X - 0.5) * 2 * c.Across, cover;
                    if (c.Down > 0)
                    {
                        double y = Math.Abs(leds[i].Y - 0.5) * 2 * c.Down;
                        cover = Math.Max(Band(x, w, thick) * Inside(y, h), Band(y, h, thick) * Inside(x, w));
                    }
                    else cover = Band(x, w, thick);
                    cover = ColorMath.SmoothStep(cover) * level;
                    if (cover > 0) for (int ch = 0, o = i * 3; ch < 3; ch++) rgb[o + ch] = (byte)Math.Round(rgb[o + ch] + (col[ch] - rgb[o + ch]) * cover);
                }
            }
        }

        /// <summary>How much of a frame's side - thick cells inward from its outer edge - lies over the cell around at (cells from the middle): 1 = all the cell can show of it.</summary>
        static double Band(double at, double edge, double thick)
        {
            double lo = Math.Max(0, at - 0.5), hi = at + 0.5;
            return ColorMath.Clamp01((Math.Min(hi, edge) - Math.Max(lo, edge - thick)) / Math.Min(hi - lo, thick));
        }

        /// <summary>How much of the cell around at lies within a frame that reaches to edge.</summary>
        static double Inside(double at, double edge) { return ColorMath.Clamp01(edge - at + 0.5); }
    }

    /// <summary>Synthwave: a glowing sun sinks behind a neon grid that rolls toward you - the picture of eighties album covers.</summary>
    public class SynthwaveEffect : EffectBase
    {
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Color("grid", "Grid color", "#00e5ff", "Color of the grid lines on the ground.").InGroup("Colors"),
            ParamSpec.Color("sun", "Sun color", "#ff7a00", "Color of the sun (its upper part; it turns to the sky's color toward the horizon).").InGroup("Colors").OnArea(),
            ParamSpec.Color("sky", "Sky", "#ff2d95", "Color of the sky at the horizon; it darkens toward the top.").InGroup("Colors"),
            EffectSupport.Speed(1.0, "How fast the grid rolls toward you."),
            ParamSpec.Number("horizon", "Horizon", 0.45, 0.2, 0.7, 0.01, "", "How far down the horizon lies.").InGroup("Shape").OnRow()
        };
        class Cfg : EffectConfig { public int[] Grid, Sun, Sky; public double Speed, Horizon, Aspect; }
        public override string Id { get { return "synthwave"; } }
        public override string Name { get { return "Synthwave"; } }
        public override string Description { get { return "A striped sun over a neon grid that rolls toward you, as on the cover of an eighties record."; } }
        public override ParamSpec[] Params { get { return _params; } }

        /// <summary>
        /// The grid has rolled on by whole lines (one every 1 / (0.9 × speed) s) and, where a LED lies
        /// above the horizon, the sun's bars by whole bars too (one every 1 / (0.12 × speed) s): both together after
        /// 50 / (3 × speed) s. A zone all below the horizon (a strip, as a rule) shows the grid only - and so does a single
        /// light, which Render puts on the ground whatever its place (its LED's place counted here,
        /// and with the horizon below the middle a trigger's "once" played 16.7 s on the reference logo where the picture
        /// came round in 1.1).
        /// </summary>
        public override double CycleSeconds(EffectParams p, ZoneInfo zone)
        {
            double speed = p.Num("speed", 1.0), horizon = p.Num("horizon", 0.45);
            bool sky = false;
            if (zone != null && zone.Leds.Length > 1) foreach (LedPoint l in zone.Leds) if (l.Y < horizon) { sky = true; break; }
            return (sky ? 50.0 / 3.0 : 10.0 / 9.0) / speed;
        }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg(); EffectParams p = ctx.Params;
                c.Grid = p.Color("grid", "#00e5ff"); c.Sun = p.Color("sun", "#ff7a00"); c.Sky = p.Color("sky", "#ff2d95");
                c.Speed = p.Num("speed", 1.0); c.Horizon = p.Num("horizon", 0.45); c.Aspect = EffectSupport.AspectX(ctx.Zone);
                c.Stamp(ctx); ctx.State.Extra = c;
            }
            double t = ctx.T * c.Speed;
            LedPoint[] leds = ctx.Leds;
            // a single light lies on the ground half way to the front, between the grid's upright
            // lines: at the middle of the zone it sat on the upright line in the middle and showed the grid's color for
            // good; there it lights up with every line that rolls toward you
            bool single = leds.Length == 1;
            for (int i = 0; i < leds.Length; i++)
            {
                double x = leds[i].X, y = single ? c.Horizon + (1 - c.Horizon) * 0.5 : leds[i].Y, r, g, b;
                if (y < c.Horizon)
                {
                    double up = (c.Horizon - y) / c.Horizon;                      // 0 at the horizon .. 1 at the top
                    r = c.Sky[0] * (1 - up) * 0.55; g = c.Sky[1] * (1 - up) * 0.55; b = c.Sky[2] * (1 - up) * 0.55 + 40 * up;
                    double dx = (x - 0.5) * c.Aspect, dy = (y - c.Horizon) * 1.15, d = Math.Sqrt(dx * dx + dy * dy) / (c.Horizon * 0.95);
                    if (d < 1)
                    {
                        // the dark bars across the sun, wider toward the horizon - with soft edges, so that a row of keys melts into a bar and out of it
                        double sf = SceneKit.Fract(up * 3.2 + t * 0.12), sw = 0.22 * (1 - up) + 0.04;
                        double into = sf < sw ? Math.Min(sf, sw - sf) : -Math.Min(sf - sw, 1 - sf);              // how deep inside the bar (above 0) or how far from it (below 0)
                        double slit = 1 - 0.75 * ColorMath.SmoothStep(into / 0.05 * 0.5 + 0.5);
                        double s = ColorMath.Clamp01((1 - d) * 5) * slit;
                        r += (c.Sun[0] * up + c.Sky[0] * (1 - up) - r) * s; g += (c.Sun[1] * up + c.Sky[1] * (1 - up) - g) * s; b += (c.Sun[2] * up + c.Sky[2] * (1 - up) - b) * s;
                    }
                }
                else
                {
                    double z = (y - c.Horizon) / (1 - c.Horizon) + 0.06, depth = 1.0 / z;
                    double gx = Math.Abs(SceneKit.Fract((x - 0.5) * depth * 1.6 + 0.5) - 0.5), gy = SceneKit.Fract(depth * 0.55 + t * 0.9);
                    double across = ColorMath.Clamp01(1 - Math.Min(gy, 1 - gy) / 0.16);
                    double line = single ? across : Math.Max(ColorMath.Clamp01(1 - gx / (0.10 + 0.05 * depth)), across);
                    double glow = ColorMath.Clamp01(1.2 - z) * 0.35;
                    r = c.Grid[0] * line + c.Sky[0] * glow * 0.4; g = c.Grid[1] * line + c.Sky[1] * glow * 0.4; b = c.Grid[2] * line + c.Sky[2] * glow * 0.4 + 18;
                }
                SceneKit.Put(ctx.Rgb, i, r, g, b);
            }
        }
    }

    /// <summary>Candy stripes: slanted stripes in the colors run along the zone without end, like a barber's pole or a candy cane.</summary>
    public class CandyStripesEffect : EffectBase
    {
        static readonly ParamSpec[] _params =
        {
            SceneKit.Colors(new[] { "#ff1030", "#ffffff" }),
            EffectSupport.Speed(1.0, "How fast the stripes run."),
            ParamSpec.Number("stripes", "Stripes", 6, 2, 20, 1, "", "How many stripes fit across the device.").InGroup("Shape"),
            ParamSpec.Number("slant", "Slant", 0.6, -1.5, 1.5, 0.05, "", "How much the stripes lean (0 = upright).").InGroup("Shape").OnArea(),
            SceneKit.Softness(0.15),
            ParamSpec.Bool("reverse", "Reverse", false, "Run the other way.").InGroup("Motion")
        };
        class Cfg : EffectConfig { public List<int[]> Colors; public double Speed, Stripes, Slant, Soft, Aspect; public bool Reverse; }
        public override string Id { get { return "candyStripes"; } }
        public override string Name { get { return "Candy stripes"; } }
        public override string Description { get { return "Slanted stripes run along the device without end, like a barber's pole."; } }
        public override ParamSpec[] Params { get { return _params; } }

        /// <summary>One stripe per color has passed every LED: the stripes move stripes × 0.0875 of one a second × speed, and stripe k wears color k.</summary>
        public override double CycleSeconds(EffectParams p, ZoneInfo zone)
        {
            int colors = EffectSupport.Take(p.Colors("colors", new[] { "#ff1030", "#ffffff" }), ParamSpec.MaxColors).Count;
            return colors / (p.Num("stripes", 6) * 0.25 * 0.35 * p.Num("speed", 1.0));
        }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg(); EffectParams p = ctx.Params;
                c.Colors = EffectSupport.Take(p.Colors("colors", new[] { "#ff1030", "#ffffff" }), ParamSpec.MaxColors);
                c.Speed = p.Num("speed", 1.0); c.Reverse = p.Bool("reverse", false); c.Stripes = p.Num("stripes", 6); c.Slant = p.Num("slant", 0.6);
                c.Soft = EffectSupport.Clamp(p.Num("softness", 0.15), 0, 1); c.Aspect = EffectSupport.AspectX(ctx.Zone);
                c.Stamp(ctx); ctx.State.Extra = c;
            }
            double t = ctx.T * c.Speed * (c.Reverse ? -0.35 : 0.35);
            int n = c.Colors.Count;
            LedPoint[] leds = SceneKit.SceneLeds(ctx);   // along a strip, however it stands: an upright one showed the slant alone, not the stripes
            for (int i = 0; i < leds.Length; i++)
            {
                double v = (leds[i].X + (leds[i].Y - 0.5) * c.Slant / c.Aspect) * c.Stripes - t * c.Stripes * 0.25;
                double f = SceneKit.Fract(v);
                int k = (int)Math.Floor(v);
                int[] a = c.Colors[((k % n) + n) % n], b = c.Colors[(((k + 1) % n) + n) % n];
                double edge = c.Soft * 0.5;
                double mix = edge <= 0 ? 0 : ColorMath.SmoothStep((f - (1 - edge)) / edge);   // melts into the next stripe at its end
                ColorMath.Mix(ctx.Rgb, i * 3, a, b, mix);
            }
        }
    }

    /// <summary>Stadium wave: the columns rise and sit down one after another, and the wave runs round the zone like a crowd's.</summary>
    public class StadiumWaveEffect : EffectBase, IOverKeys
    {
        static readonly string[] Palette = { "#ffd500", "#ff7a00", "#ff2d95" };   // the spec's default colors, and the fallback when a layer has none
        static readonly ParamSpec[] _params =
        {
            SceneKit.Colors(Palette),
            EffectSupport.Background("#05020a", "Color of the seats nobody stands up from."),
            EffectSupport.Speed(1.0, "How fast the wave runs."),
            ParamSpec.Number("width", "Wave width", 0.16, 0.04, 0.5, 0.01, "", "How wide the part of the crowd is that stands at once.").InGroup("Shape"),
            ParamSpec.Number("rest", "Seated level", 0.18, 0, 0.6, 0.01, "", "How high the columns are while they sit.").InGroup("Shape"),
            ParamSpec.Bool("reverse", "Reverse", false, "Run the other way.").InGroup("Motion").OnRow()
        };
        class Cfg : EffectConfig { public List<int[]> Colors; public int[] Bg; public double Speed, Width, Rest; public bool Reverse; }
        public override string Id { get { return "stadium"; } }
        public override string Name { get { return "Stadium wave"; } }
        public override string Description { get { return "Column after column stands up and sits down again: a crowd's wave running round the device."; } }
        public override ParamSpec[] Params { get { return _params; } }
        public override double CycleSeconds(EffectParams p, ZoneInfo zone) { return 4.0 / p.Num("speed", 1.0); }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg(); EffectParams p = ctx.Params;
                c.Colors = EffectSupport.Take(p.Colors("colors", Palette), ParamSpec.MaxColors);
                c.Bg = p.Color("bg", "#05020a"); c.Speed = p.Num("speed", 1.0);
                c.Width = p.Num("width", 0.16); c.Rest = p.Num("rest", 0.18); c.Reverse = p.Bool("reverse", false);
                c.Stamp(ctx); ctx.State.Extra = c;
            }
            // the wave starts in the middle (every zone shows it from the first moment) and runs off one side to come in at the other
            double pos = SceneKit.Fract(0.5 + ctx.T * c.Speed * 0.25) * (1 + 4 * c.Width) - 2 * c.Width;
            if (c.Reverse) pos = 1 - pos;
            LedPoint[] leds = ctx.Leds;
            for (int i = 0; i < leds.Length; i++)
            {
                double d = (leds[i].X - pos) / c.Width;
                double height = c.Rest + (1 - c.Rest) * Math.Exp(-d * d);
                double k = ColorMath.Clamp01((height - (1 - leds[i].Y)) * 6 + 0.5);      // lit from the bottom up to the column's height, with a soft top
                double cr, cg, cb; SceneKit.FromList(c.Colors, leds[i].X * 0.999, out cr, out cg, out cb);
                double lift = 0.45 + 0.55 * Math.Exp(-d * d);                          // the standing part glows
                int o = i * 3;
                ctx.Rgb[o] = (byte)(c.Bg[0] + (cr * lift - c.Bg[0]) * k); ctx.Rgb[o + 1] = (byte)(c.Bg[1] + (cg * lift - c.Bg[1]) * k); ctx.Rgb[o + 2] = (byte)(c.Bg[2] + (cb * lift - c.Bg[2]) * k);
            }
        }
    }
}
