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
    // The "lights": lamps, beams and reflections. Positions are functions of time (no state). Most of them put
    // a light over the middle of the zone at the start, so that a zone with a single LED (at the middle) shows one at
    // once: Spotlights' first light, Bokeh's first disc (a quarter into its life: 0.84 of its brightest), Laser fan's
    // first beam, Night highway's first car of every lane. Mirror ball's spots are not - its rows start turned by 0.4 a
    // row, and a single light shows the dark room until the first spot reaches it, about a tenth of a second at speed 1
    // (measured) -; Plasma globe's single light looks a little way out from the core, and Fairy lights' is a
    // bulb of its own.

    /// <summary>Spotlights: three soft lights in the primary colors wander about; where they overlap the colors add up - yellow, cyan, magenta, white.</summary>
    public class SpotlightsEffect : EffectBase, IOverKeys
    {
        // a light per color, at most this many: the list editor stops here - it took 16, and the seventh
        // and later colors were dropped without a word. The description says that a color is a light.
        const int MostColors = 6;
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Colors("colors", "Colors", new[] { "#ff0000", "#00ff00", "#0000ff" }, "The colors of the lights, one light per color (at most six).").InGroup("Colors").UpTo(MostColors),
            EffectSupport.Background("#000000", "Color where no light falls."),
            EffectSupport.Speed(1.0, "How fast the lights wander."),
            SceneKit.Size(0.34, 0.08, 0.8),
            SceneKit.Softness(0.5)
        };
        class Cfg : EffectConfig
        {
            public List<int[]> Colors; public int[] Bg; public double Speed, Size, Soft, Aspect;
            public readonly double[] Cx = new double[MostColors], Cy = new double[MostColors];   // the lights' places, worked out once a frame (Render)
        }
        public override string Id { get { return "spotlights"; } }
        public override string Name { get { return "Spotlights"; } }
        public override string Description { get { return "Soft colored lights wander over the device; where they meet, their colors add up to new ones and to white."; } }
        public override ParamSpec[] Params { get { return _params; } }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg(); EffectParams p = ctx.Params;
                c.Colors = EffectSupport.Take(p.Colors("colors", new[] { "#ff0000", "#00ff00", "#0000ff" }), MostColors);   // (a longer stored list still stops here)
                c.Bg = p.Color("bg", "#000000"); c.Speed = p.Num("speed", 1.0);
                // along a strip the reference keyboard's aspect (SceneKit.AspectOf): the strip a row
                // of that keyboard, a light as long along it as across the keyboard - it still shows the lights that cross its
                // line. With a strip's aspect of 1 its LEDs were lit 47 % of the time against the
                // keyboard's 18 %
                c.Size = p.Num("size", 0.34); c.Soft = EffectSupport.Clamp(p.Num("softness", 0.5), 0, 1); c.Aspect = SceneKit.AspectOf(ctx.Zone);
                c.Stamp(ctx); ctx.State.Extra = c;
            }
            double t = ctx.T * c.Speed;
            int n = c.Colors.Count;
            // the lights' places once a frame, not once for every LED
            for (int k = 0; k < n; k++) { c.Cx[k] = 0.5 + 0.40 * Math.Sin(t * (0.31 + 0.07 * k) + k * 2.1); c.Cy[k] = 0.5 + 0.36 * Math.Sin(t * (0.23 + 0.05 * k) + k * 1.3); }
            LedPoint[] leds = ctx.Leds;
            for (int i = 0; i < leds.Length; i++)
            {
                // the lights laid over the background (ColorMath.Light, their
                // levels what they cover) as Fireworks lays its sparks: added to it, they vanished on a light background
                double r = 0, g = 0, b = 0, cover = 0;
                for (int k = 0; k < n; k++)
                {
                    double dx = (leds[i].X - c.Cx[k]) * c.Aspect, dy = leds[i].Y - c.Cy[k], d = Math.Sqrt(dx * dx + dy * dy) / c.Size;
                    double edge = 0.05 + c.Soft * 0.9;
                    double lvl = ColorMath.SmoothStep((1 - d) / edge);
                    r += c.Colors[k][0] * lvl; g += c.Colors[k][1] * lvl; b += c.Colors[k][2] * lvl; cover += lvl;
                }
                ColorMath.Light(ctx.Rgb, i * 3, c.Bg, r, g, b, cover);
            }
        }
    }

    /// <summary>Bokeh: the soft discs that lights turn into when a camera is out of focus - they drift, glow up and fade away.</summary>
    public class BokehEffect : EffectBase, IOverKeys
    {
        static readonly ParamSpec[] _params =
        {
            SceneKit.Colors(new[] { "#ffb060", "#ff5fa0", "#70c8ff", "#fff0c0" }),
            EffectSupport.Background("#05030a", "Color of the dark behind the lights."),
            EffectSupport.Speed(1.0, "How fast the discs drift and come and go."),
            SceneKit.Count(9, 1, 24),
            SceneKit.Size(0.2, 0.06, 0.5)
        };
        class Cfg : EffectConfig
        {
            public List<int[]> Colors; public int[] Bg; public double Speed, Size, Aspect; public int Count;
            public double[] Cx, Cy, Radius, Glow;   // every disc's place, size and glow, worked out once a frame (Render)
        }
        public override string Id { get { return "bokeh"; } }
        public override string Name { get { return "Bokeh"; } }
        public override string Description { get { return "Out-of-focus lights: soft discs of different sizes drift slowly, glow up and fade away."; } }
        public override ParamSpec[] Params { get { return _params; } }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg(); EffectParams p = ctx.Params;
                c.Colors = EffectSupport.Take(p.Colors("colors", new[] { "#ffb060", "#ff5fa0", "#70c8ff", "#fff0c0" }), ParamSpec.MaxColors);
                c.Bg = p.Color("bg", "#05030a"); c.Speed = p.Num("speed", 1.0);
                // along a strip the reference keyboard's aspect (SceneKit.AspectOf): the strip a row
                // of that keyboard, a disc as long along it as across the keyboard. With a strip's aspect of 1 its LEDs were lit
                // 36 % of the time against the keyboard's 11 %
                c.Count = p.Int("count", 9); c.Size = p.Num("size", 0.2); c.Aspect = SceneKit.AspectOf(ctx.Zone);
                c.Cx = new double[c.Count]; c.Cy = new double[c.Count]; c.Radius = new double[c.Count]; c.Glow = new double[c.Count];
                c.Stamp(ctx); ctx.State.Extra = c;
            }
            double t = ctx.T * c.Speed;
            // the discs once a frame, not once for every LED: five hashes, three sines and a cosine per
            // disc for every LED took 5 ms a frame on the 4096 LEDs the package rules allow
            for (int k = 0; k < c.Count; k++)
            {
                // disc 0 starts in the middle, a quarter into its life - 0.84 of its brightest, which it reaches half-way
                // through; the others are scattered by their number
                double hx = k == 0 ? 0.5 : SceneKit.Hash(k, 1), hy = k == 0 ? 0.5 : SceneKit.Hash(k, 2);
                double life = t / (9 + 8 * SceneKit.Hash(k, 3)) + (k == 0 ? 0.25 : SceneKit.Hash(k, 4));
                c.Glow[k] = Math.Sqrt(Math.Max(0, Math.Sin(SceneKit.Fract(life) * Math.PI)));          // up quickly, a long time bright, down quickly
                int turn = (int)Math.Floor(life);                              // a disc that has faded comes back somewhere else
                c.Cx[k] = SceneKit.Fract(hx + turn * 0.37) + 0.06 * Math.Sin(t * 0.2 + k); c.Cy[k] = SceneKit.Fract(hy + turn * 0.61) + 0.08 * Math.Cos(t * 0.17 + k * 2);
                c.Radius[k] = c.Size * (0.6 + 0.8 * SceneKit.Hash(k, 5));
            }
            LedPoint[] leds = ctx.Leds;
            for (int i = 0; i < leds.Length; i++)
            {
                // the discs laid over the background (ColorMath.Light, their
                // levels what they cover) as Fireworks lays its sparks: added to it, they vanished on a light background
                double r = 0, g = 0, b = 0, cover = 0;
                for (int k = 0; k < c.Count; k++)
                {
                    double dx = (leds[i].X - c.Cx[k]) * c.Aspect, dy = leds[i].Y - c.Cy[k], d = Math.Sqrt(dx * dx + dy * dy) / c.Radius[k];
                    if (d >= 1) continue;
                    double lvl = (0.55 + 0.45 * d * d) * ColorMath.Clamp01((1 - d) * 6) * c.Glow[k] * 0.8;   // a flat disc with a slightly brighter rim
                    int[] col = c.Colors[k % c.Colors.Count];
                    r += col[0] * lvl; g += col[1] * lvl; b += col[2] * lvl; cover += lvl;
                }
                ColorMath.Light(ctx.Rgb, i * 3, c.Bg, r, g, b, cover);
            }
        }
    }

    /// <summary>Mirror ball: rows of small light spots sweep over the zone in arcs, thrown by a mirror ball turning above it.</summary>
    public class MirrorBallEffect : EffectBase, IOverKeys
    {
        static readonly string[] DefaultColors = { "#ffffff", "#ff5fd0", "#60d0ff", "#ffe060" };
        const int Rows = 5;   // rows of mirrors on the ball
        static readonly ParamSpec[] _params =
        {
            SceneKit.Colors(DefaultColors),
            EffectSupport.Background("#06040c", "Color of the dark room."),
            EffectSupport.Speed(1.0, "How fast the ball turns."),
            ParamSpec.Number("spots", "Spots per row", 12, 4, 24, 1, "", "How many mirrors each row of the ball has.").InGroup("Shape"),
            SceneKit.Size(0.12, 0.06, 0.3)
        };
        class Cfg : EffectConfig
        {
            public List<int[]> Colors; public int[] Bg; public double Speed, Size, Aspect; public int Spots;
            public double[] Cx, Cy, Front;   // every spot's place and how far its mirror faces the zone, worked out once a frame (Render)
        }
        public override string Id { get { return "mirrorBall"; } }
        public override string Name { get { return "Mirror ball"; } }
        public override string Description { get { return "Rows of small light spots sweep across the device in arcs, as thrown by a turning mirror ball."; } }
        public override ParamSpec[] Params { get { return _params; } }

        /// <summary>
        /// The picture is the same again when every row of spots that can reach a LED of the
        /// zone has turned on by whole spots onto spots of the same colors: an even row turns at 1, an odd one at -0.8
        /// (Render), and a row's colors repeat every m spots (with colors that all differ: the length of the list where
        /// the row's spots share it out evenly, else the whole row). A row reaches the zone when a LED lies within a spot's size of the heights its
        /// spots pass (Render moves a spot up to a third further out towards the ball's edge). On the reference keyboard
        /// every row does (19.04 s at the defaults); on a strip or a single light at the default size only the middle one
        /// (3.81 s). A zone no spot reaches shows the dark room only: no pass.
        /// </summary>
        public override double CycleSeconds(EffectParams p, ZoneInfo zone)
        {
            if (zone == null || zone.Leds == null) return 0;
            List<int[]> colors = EffectSupport.Take(p.Colors("colors", DefaultColors), ParamSpec.MaxColors);
            int spots = p.Int("spots", 12);
            double size = p.Num("size", 0.12);
            if (colors.Count == 0 || spots < 1) return 0;
            long units = 0;   // the loop, in quarters of the time a row at 1 takes to turn by one spot
            for (int row = 0; row < Rows; row++)
            {
                double lat = (row - (Rows - 1) * 0.5) / Rows;
                double near = 0.5 + lat, far = 0.5 + lat * (1.0 + 0.35 * 0.95);   // cy in Render, front from 1 down to 0.05
                double lo = Math.Min(near, far), hi = Math.Max(near, far);
                bool reaches = false;
                foreach (LedPoint led in zone.Leds)
                {
                    double y = led.Y, dy = y < lo ? lo - y : y > hi ? y - hi : 0;
                    if (dy < size) { reaches = true; break; }
                }
                if (!reaches) continue;
                int m = 1;
                while (m < spots && !ColorsRepeat(colors, spots, row, m)) m++;
                long rowUnits = (row % 2 == 0 ? 4 : 5) * (long)m;   // m spots at 1 take 4m quarters, at 0.8 they take 5m
                units = units == 0 ? rowUnits : units / Gcd(units, rowUnits) * rowUnits;
            }
            if (units == 0) return 0;
            return units * 2 * Math.PI / (4.0 * spots) / (0.55 * p.Num("speed", 1.0));
        }

        /// <summary>Whether a row's spot colors (Render: spot s wears color (s + row) mod the list) come back after m spots.</summary>
        static bool ColorsRepeat(List<int[]> colors, int spots, int row, int m)
        {
            int n = colors.Count;
            for (int s = 0; s < spots; s++)
            {
                int[] a = colors[(s + row) % n], b = colors[((s + m) % spots + row) % n];
                if (a[0] != b[0] || a[1] != b[1] || a[2] != b[2]) return false;
            }
            return true;
        }

        static long Gcd(long a, long b) { while (b != 0) { long r = a % b; a = b; b = r; } return a; }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg(); EffectParams p = ctx.Params;
                c.Colors = EffectSupport.Take(p.Colors("colors", DefaultColors), ParamSpec.MaxColors);
                c.Bg = p.Color("bg", "#06040c"); c.Speed = p.Num("speed", 1.0);
                // along a strip the reference keyboard's
                // aspect (SceneKit.AspectOf), as the six effects: the strip a row of that keyboard, a spot as many of its
                // key units across along the strip as on the keyboard - the spots pass where they did. With a strip's aspect
                // of 1 a spot lit 0.12 of the strip's LENGTH either way of its middle: six LEDs of the reference bar's 52,
                // where it lights two thirds of a key either way on the keyboard. A single light keeps 1 (AspectOf)
                c.Spots = p.Int("spots", 12); c.Size = p.Num("size", 0.12); c.Aspect = SceneKit.AspectOf(ctx.Zone);
                c.Cx = new double[Rows * c.Spots]; c.Cy = new double[Rows * c.Spots]; c.Front = new double[Rows * c.Spots];
                c.Stamp(ctx); ctx.State.Extra = c;
            }
            double t = ctx.T * c.Speed * 0.55;
            // the spots' places once a frame, not once for every LED: 120 sines and cosines for every
            // LED of a zone took 10 ms a frame on the 4096 LEDs the package rules allow
            for (int row = 0; row < Rows; row++)
            {
                double lat = (row - (Rows - 1) * 0.5) / Rows;                        // -0.4 .. 0.4, the middle row runs through the centre of the zone
                for (int s = 0; s < c.Spots; s++)
                {
                    int k = row * c.Spots + s;
                    double lon = s * 2 * Math.PI / c.Spots + t * (row % 2 == 0 ? 1 : -0.8) + row * 0.4;
                    double front = Math.Cos(lon);
                    c.Front[k] = front;
                    if (front <= 0.05) continue;                                     // on the far side of the ball
                    c.Cx[k] = 0.5 + 0.62 * Math.Sin(lon); c.Cy[k] = 0.5 + lat * (1.0 + 0.35 * (1 - front));
                }
            }
            LedPoint[] leds = ctx.Leds;
            for (int i = 0; i < leds.Length; i++)
            {
                // the spots laid over the room (ColorMath.Light, their levels what
                // they cover) as Fireworks lays its sparks: added to it, they vanished on a light background
                double r = 0, g = 0, b = 0, cover = 0;
                for (int row = 0; row < Rows; row++)
                    for (int s = 0; s < c.Spots; s++)
                    {
                        int k = row * c.Spots + s;
                        double front = c.Front[k];
                        if (front <= 0.05) continue;
                        double dx = (leds[i].X - c.Cx[k]) * c.Aspect, dy = leds[i].Y - c.Cy[k], d = Math.Sqrt(dx * dx + dy * dy) / c.Size;
                        if (d >= 1) continue;
                        double lvl = (1 - d * d) * front;                                     // a spot is about a key wide: smaller ones fell between the keys
                        int[] col = c.Colors[(s + row) % c.Colors.Count];
                        r += col[0] * lvl; g += col[1] * lvl; b += col[2] * lvl; cover += lvl;
                    }
                ColorMath.Light(ctx.Rgb, i * 3, c.Bg, r, g, b, cover);
            }
        }
    }

    /// <summary>Laser fan: thin beams fan out from a point above the zone and swing to and fro, each in its own color and rhythm.</summary>
    public class LaserFanEffect : EffectBase, IOverKeys
    {
        /// <summary>The most beams (the slider's end): a beam takes the color of its number (Colors[beam % count]), so a color list stops there too.</summary>
        const int MostBeams = 12;

        static readonly ParamSpec[] _params =
        {
            ParamSpec.Colors("colors", "Colors", new[] { "#00ff40", "#ff0030", "#2060ff" }, "The colors of the beams, one per beam in turn (at most twelve).").InGroup("Colors").UpTo(MostBeams),
            EffectSupport.Background("#000000", "Color of the dark between the beams."),
            EffectSupport.Speed(1.0, "How fast the beams swing."),
            ParamSpec.Number("beams", "Beams", 5, 1, MostBeams, 1, "", "How many beams there are.").InGroup("Shape"),
            ParamSpec.Number("width", "Beam width", 0.07, 0.02, 0.2, 0.005, "", "How thick a beam is.").InGroup("Shape"),
            ParamSpec.Number("spread", "Spread", 0.9, 0.2, 1.5, 0.05, "", "How far the beams swing to either side.").InGroup("Motion")
        };
        class Cfg : EffectConfig
        {
            public List<int[]> Colors; public int[] Bg; public double Speed, Width, Spread, Aspect, Half; public int Beams;
            public readonly double[] DirX = new double[MostBeams], DirY = new double[MostBeams], Shimmer = new double[MostBeams];   // every beam, once a frame (Render)
        }
        public override string Id { get { return "laserFan"; } }
        public override string Name { get { return "Laser fan"; } }
        public override string Description { get { return "Thin laser beams fan out from above and swing to and fro, each in its own rhythm."; } }
        public override ParamSpec[] Params { get { return _params; } }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg(); EffectParams p = ctx.Params;
                c.Colors = EffectSupport.Take(p.Colors("colors", new[] { "#00ff40", "#ff0030", "#2060ff" }), MostBeams);   // (a longer stored list still stops here)
                c.Bg = p.Color("bg", "#000000"); c.Speed = p.Num("speed", 1.0);
                c.Beams = (int)EffectSupport.Clamp(p.Int("beams", 5), 1, MostBeams); c.Width = p.Num("width", 0.07);
                // along a strip the reference keyboard's
                // aspect (SceneKit.AspectOf), as the six effects: the strip a row of that keyboard, a beam as thin along
                // it as across the keyboard. A beam crosses the strip's line where it did: the aspect of its direction and the
                // one of the LEDs' places cancel out there (below). With a strip's aspect of 1 a beam lit 0.14 to 0.165 of the
                // reference bar's length (seven or eight of its 52 LEDs), where it lights 0.8 to 1.7 keys of the keyboard. A
                // single light keeps 1 (AspectOf)
                c.Spread = p.Num("spread", 0.9); c.Aspect = SceneKit.AspectOf(ctx.Zone);
                // half a key or cell: a beam lights what it covers of it. It lit a key by the place of the key's
                // middle alone, and ran down a keyboard as a row of dim dots
                c.Half = ctx.Zone != null && ctx.Zone.Is2D ? 0.5 * EffectSupport.KeyPitch(ctx.Zone) : 0;
                c.Stamp(ctx); ctx.State.Extra = c;
            }
            double t = ctx.T * c.Speed, oy = -0.35;                                   // the source sits above the middle of the top edge
            // every beam's direction and shimmer once a frame, not once for every LED
            for (int k = 0; k < c.Beams; k++)
            {
                // beam 0 starts straight down through the middle of the zone
                double a = c.Spread * Math.Sin(t * (0.7 + 0.23 * k) + k * 1.7) * (k % 2 == 0 ? 1 : -1);
                double dirx = Math.Sin(a) * c.Aspect * 0.5, diry = Math.Cos(a);
                double len = Math.Sqrt(dirx * dirx + diry * diry); c.DirX[k] = dirx / len; c.DirY[k] = diry / len;
                c.Shimmer[k] = 0.75 + 0.25 * Math.Sin(t * 9 + k);                     // a slight shimmer, as of haze in the beam
            }
            LedPoint[] leds = ctx.Leds;
            for (int i = 0; i < leds.Length; i++)
            {
                double px = (leds[i].X - 0.5) * c.Aspect, py = leds[i].Y - oy;
                // the beams laid over the dark (ColorMath.Light, their levels what
                // they cover) as Fireworks lays its sparks: added to it, they vanished on a light background
                double r = 0, g = 0, b = 0, cover = 0;
                for (int k = 0; k < c.Beams; k++)
                {
                    double d = Math.Abs(px * c.DirY[k] - py * c.DirX[k]);
                    if (d >= c.Width + c.Half) continue;
                    double lvl = (c.Half > 0 ? Math.Min(1, (c.Width + c.Half - d) / (2 * Math.Min(c.Width, c.Half))) : 1 - d / c.Width) * c.Shimmer[k];
                    int[] col = c.Colors[k % c.Colors.Count];
                    r += col[0] * lvl; g += col[1] * lvl; b += col[2] * lvl; cover += lvl;
                }
                ColorMath.Light(ctx.Rgb, i * 3, c.Bg, r, g, b, cover);
            }
        }
    }

    /// <summary>Plasma globe: restless arcs reach from a glowing core to the rim, wandering and flickering like the filaments of a plasma lamp.</summary>
    public class PlasmaGlobeEffect : EffectBase, IOverKeys
    {
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Color("color", "Arc color", "#b060ff", "Color of the arcs.").InGroup("Colors"),
            ParamSpec.Color("core", "Core color", "#ffd0ff", "Color of the glowing core in the middle.").InGroup("Colors"),
            EffectSupport.Background("#08021a", "Color of the glass between the arcs."),
            EffectSupport.Speed(1.0, "How restless the arcs are."),
            ParamSpec.Number("arcs", "Arcs", 5, 1, MostArcs, 1, "", "How many arcs there are.").InGroup("Shape"),
            ParamSpec.Number("width", "Arc width", 0.09, 0.03, 0.25, 0.005, "", "How thick an arc is.").InGroup("Shape")
        };
        class Cfg : EffectConfig
        {
            public int[] Arc, Core, Bg; public double Speed, Width, Aspect; public int Arcs;
            public readonly double[] Ux = new double[MostArcs], Uy = new double[MostArcs], El = new double[MostArcs];   // every arc's direction and length, once a frame (Render)
        }
        const int MostArcs = 10;   // the setting's end: WithDefaults keeps the count within it, so the per-frame arrays hold every arc
        const double SingleOut = 0.15;   // how far out from the core a single light looks at the glass (Render)
        public override string Id { get { return "plasmaGlobe"; } }
        public override string Name { get { return "Plasma globe"; } }
        public override string Description { get { return "Restless arcs reach from a glowing core to the rim and wander about, like the filaments of a plasma lamp."; } }
        public override ParamSpec[] Params { get { return _params; } }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg(); EffectParams p = ctx.Params;
                c.Arc = p.Color("color", "#b060ff"); c.Core = p.Color("core", "#ffd0ff"); c.Bg = p.Color("bg", "#08021a");
                c.Speed = p.Num("speed", 1.0); c.Arcs = p.Int("arcs", 5); c.Width = p.Num("width", 0.09);
                // along a strip the reference keyboard's
                // aspect (SceneKit.AspectOf), as the six effects: the strip a row of that keyboard, the core as wide and
                // the arcs as thick along it as across the keyboard. The arcs reach where they did: the aspect of an arc's end
                // and the one of the LEDs' places cancel out (below). With a strip's aspect of 1 the core glowed over 0.11 of
                // the reference bar's length either way of its middle (some six of its 52 LEDs, 0.62 of a key on the keyboard)
                // and an arc was three times as thick as there. A single light keeps 1 (AspectOf): it looks a little way out
                // from the core (SingleOut)
                c.Aspect = SceneKit.AspectOf(ctx.Zone);
                c.Stamp(ctx); ctx.State.Extra = c;
            }
            double t = ctx.T * c.Speed;
            LedPoint[] leds = ctx.Leds;
            // a single light looks at the glass a little way out from the core: at the middle it sat in
            // the core and showed the core's color for good; there the core only tints it, and it flickers up in the arc
            // color whenever a wandering arc sweeps over it
            bool single = leds.Length == 1;
            // where each arc reaches the rim once a frame, not once for every LED: it wanders with a
            // slow noise (the arc itself wobbles along its length, per LED below)
            for (int k = 0; k < c.Arcs; k++)
            {
                double a = k * 2 * Math.PI / c.Arcs + (SceneKit.Noise(t * 0.35 + k * 7.1, k) - 0.5) * 2.4;
                double ex = Math.Cos(a) * c.Aspect * 0.55, ey = Math.Sin(a) * 0.62, el = Math.Sqrt(ex * ex + ey * ey);
                c.Ux[k] = ex / el; c.Uy[k] = ey / el; c.El[k] = el;
            }
            for (int i = 0; i < leds.Length; i++)
            {
                double px = single ? SingleOut : (leds[i].X - 0.5) * c.Aspect, py = single ? 0 : leds[i].Y - 0.5;
                double rr = Math.Sqrt(px * px + py * py);
                double glow = Math.Exp(-rr * rr / 0.012);                               // the core
                double arcs = 0;
                for (int k = 0; k < c.Arcs; k++)
                {
                    double ux = c.Ux[k], uy = c.Uy[k];
                    double s = (px * ux + py * uy) / c.El[k];                         // 0 at the core .. 1 at the rim
                    if (s < 0 || s > 1) continue;
                    double perp = px * -uy + py * ux;
                    double bend = (SceneKit.Noise(s * 3.5 + k * 3.3, t * 1.8 + k) - 0.5) * 0.35 * Math.Sin(s * Math.PI);
                    double d = Math.Abs(perp - bend) / c.Width;
                    if (d >= 1) continue;
                    double flicker = 0.65 + 0.35 * SceneKit.Noise(t * 7 + k * 5, s * 2);
                    arcs += (1 - d * d) * flicker * (1 - 0.4 * s);
                }
                if (arcs > 1) arcs = 1;
                double r = c.Bg[0] + (c.Arc[0] - c.Bg[0]) * arcs, g = c.Bg[1] + (c.Arc[1] - c.Bg[1]) * arcs, b = c.Bg[2] + (c.Arc[2] - c.Bg[2]) * arcs;
                SceneKit.Put(ctx.Rgb, i, r + (c.Core[0] - r) * glow, g + (c.Core[1] - g) * glow, b + (c.Core[2] - b) * glow);
            }
        }
    }

    /// <summary>Fairy lights: every LED is a little bulb of a string of lights that plays the classic programs - twinkle, alternate, chase, fade.</summary>
    public class FairyLightsEffect : EffectBase
    {
        static readonly string[] Modes = { "cycle", "twinkle", "alternate", "chase", "fade" };
        static readonly string[] ModeLabels = { "All, one after another", "Twinkle", "Alternate", "Chase", "Fade" };
        // the bulbs go round at most this many colors: the list editor stops here - it took 16, and the
        // ninth and later colors were dropped without a word
        const int MostColors = 8;
        static readonly ParamSpec[] _params =
        {
            SceneKit.Colors(new[] { "#ff2020", "#20c040", "#2060ff", "#ffc020" }).UpTo(MostColors),
            ParamSpec.Enum("mode", "Program", "cycle", Modes, ModeLabels, "Which program the string of lights plays.").InGroup("Motion")
                .Explains("Each program for eight seconds, melting into the next one over its last second, and round again.",
                          "Every bulb brightens and dims at a pace of its own.",
                          "Every second bulb is lit, then the ones between them, back and forth.",
                          "The colors light one after another along the string, as if they ran down it.",
                          "The bulbs of each color brighten and fade in turn, one color after the other."),
            EffectSupport.Speed(1.0, "How fast the program runs."),
            ParamSpec.Number("dim", "Dim level", 0.12, 0, 0.6, 0.01, "", "How bright a bulb stays while it is \"off\".").InGroup("Shape")
        };
        class Cfg : EffectConfig { public List<int[]> Colors; public string Mode; public double Speed, Dim; }
        public override string Id { get { return "fairyLights"; } }
        public override string Name { get { return "Fairy lights"; } }
        public override string Description { get { return "Every LED is a bulb of a string of lights playing its programs: twinkle, alternate, chase and fade."; } }
        public override ParamSpec[] Params { get { return _params; } }

        static double Level(int mode, int bulb, int colors, double t)
        {
            switch (mode)
            {
                case 0: { double ph = SceneKit.Hash(bulb, 9) * 6.28; double v = Math.Sin(t * (1.5 + 2 * SceneKit.Hash(bulb, 3)) + ph); return 0.55 + 0.45 * v; }         // twinkle
                case 1: { double v = Math.Sin(t * 2.2 + (bulb % 2) * Math.PI); return ColorMath.SmoothStep(v * 2 + 0.5); }                                               // alternate
                case 2: { double v = SceneKit.Fract(t * 0.9 - (bulb % colors) / (double)colors); return v < 0.5 ? ColorMath.SmoothStep(1 - v * 2) : ColorMath.SmoothStep((v - 0.75) * 4); } // chase: one color after the other
                default: return 0.5 - 0.5 * Math.Cos(t * 0.9 + (bulb % colors) * 2 * Math.PI / colors);                                                               // fade, color by color
            }
        }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg(); EffectParams p = ctx.Params;
                c.Colors = EffectSupport.Take(p.Colors("colors", new[] { "#ff2020", "#20c040", "#2060ff", "#ffc020" }), MostColors);   // (a longer stored list still stops here)
                c.Mode = p.Enum("mode", "cycle", Modes); c.Speed = p.Num("speed", 1.0); c.Dim = p.Num("dim", 0.12);
                c.Stamp(ctx); ctx.State.Extra = c;
            }
            double t = ctx.T * c.Speed;
            int n = c.Colors.Count, fixedMode = Array.IndexOf(Modes, c.Mode) - 1;
            // "cycle": eight seconds of each program, melting into the next over the last second
            double slot = t / 8.0; int cur = fixedMode >= 0 ? fixedMode : ((int)Math.Floor(slot)) % 4;   // (t is never below 0: the layer clock starts at 0)
            double blend = fixedMode >= 0 ? 0 : ColorMath.SmoothStep((SceneKit.Fract(slot) - 0.875) * 8);
            LedPoint[] leds = ctx.Leds;
            for (int i = 0; i < leds.Length; i++)
            {
                double lvl = Level(cur, i, n, t);
                if (blend > 0) lvl += (Level((cur + 1) % 4, i, n, t) - lvl) * blend;
                lvl = c.Dim + (1 - c.Dim) * ColorMath.Clamp01(lvl);
                int[] col = c.Colors[i % n];
                SceneKit.Put(ctx.Rgb, i, col[0] * lvl, col[1] * lvl, col[2] * lvl);
            }
        }
    }

    /// <summary>Night highway: white headlights stream one way on the upper lanes and red tail lights the other way on the lower ones.</summary>
    public class HighwayEffect : EffectBase, IOverKeys
    {
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Color("head", "Headlights", "#fff4d0", "Color of the oncoming cars' headlights (upper lanes).").InGroup("Colors"),
            ParamSpec.Color("tail", "Tail lights", "#ff1010", "Color of the tail lights of the cars driving away (lower lanes).").InGroup("Colors"),
            EffectSupport.Background("#020308", "Color of the road at night."),
            EffectSupport.Speed(1.0, "How fast the traffic flows."),
            ParamSpec.Number("traffic", "Traffic", 0.5, 0.1, 1, 0.01, "", "How dense the traffic is.").InGroup("Shape")
        };
        class Cfg : EffectConfig { public int[] Head, Tail, Bg; public double Speed, Traffic; }
        public override string Id { get { return "highway"; } }
        public override string Name { get { return "Night highway"; } }
        public override string Description { get { return "A highway at night: white headlights stream one way on the upper lanes, red tail lights the other way below."; } }
        public override ParamSpec[] Params { get { return _params; } }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg(); EffectParams p = ctx.Params;
                c.Head = p.Color("head", "#fff4d0"); c.Tail = p.Color("tail", "#ff1010"); c.Bg = p.Color("bg", "#020308");
                c.Speed = p.Num("speed", 1.0); c.Traffic = p.Num("traffic", 0.5);
                c.Stamp(ctx); ctx.State.Extra = c;
            }
            double t = ctx.T * c.Speed;
            // a strip and a single light are one line across the road: the lanes are told apart by
            // a LED's height, and their LEDs all lie at the middle - the first lane of the traffic driving away, red tail
            // lights only, never a headlight. They show the two lanes beside the middle line together: the oncoming
            // headlights and the tail lights pass over them each their own way (on a strip, its LEDs by their place along it)
            if (!ctx.Zone.Is2D)
            {
                LedPoint[] line = SceneKit.SceneLeds(ctx);
                for (int i = 0; i < line.Length; i++)
                {
                    double on = Lamp(Lanes / 2 - 1, line[i].X, t, c.Traffic), off = Lamp(Lanes / 2, line[i].X, t, c.Traffic);
                    SceneKit.Put(ctx.Rgb, i, c.Bg[0] + (c.Head[0] - c.Bg[0]) * on + (c.Tail[0] - c.Bg[0]) * off,
                                 c.Bg[1] + (c.Head[1] - c.Bg[1]) * on + (c.Tail[1] - c.Bg[1]) * off,
                                 c.Bg[2] + (c.Head[2] - c.Bg[2]) * on + (c.Tail[2] - c.Bg[2]) * off);
                }
                return;
            }
            LedPoint[] leds = ctx.Leds;
            for (int i = 0; i < leds.Length; i++)
            {
                int lane = (int)(leds[i].Y * Lanes); if (lane >= Lanes) lane = Lanes - 1; if (lane < 0) lane = 0;
                ColorMath.Mix(ctx.Rgb, i * 3, c.Bg, lane >= Lanes / 2 ? c.Tail : c.Head, Lamp(lane, leds[i].X, t, c.Traffic));
            }
        }

        // a lane is a row of places, Slots / 1.4 = five across the zone's width, each taken by a car or not: a fixed draw
        // per lane and place (Traffic its share) that repeats every 97 places, but for place 0, which always holds one
        // (the lamp in the middle at the start, see Lamp) and passes once
        const int Lanes = 6, Slots = 7;

        /// <summary>
        /// How bright a lamp of lane `lane` is at the place x (0..1 across the zone) at the effect's time t: the lanes from
        /// Lanes / 2 down drive away (tail lights), the others come closer (headlights); 0 where no car's light falls.
        /// </summary>
        static double Lamp(int lane, double x, double t, double traffic)
        {
            bool away = lane >= Lanes / 2;
            double v = (0.10 + 0.05 * SceneKit.Hash(lane, 1)) * (away ? 1 : -1.35);   // oncoming traffic closes in faster
            double pos = x - 0.5 + 0.1 - t * v;                                         // the lamp of place 0 of every lane is in the middle of the zone at the start (0.1 = half a place)
            double cell = pos * Slots / 1.4, f = SceneKit.Fract(cell);
            int slot = (int)Math.Floor(cell);
            bool car = slot == 0 || SceneKit.Hash(lane * 31 + ((slot % 97) + 97) % 97, 7) < traffic;
            double lvl = 0;
            if (car)
            {
                double d = Math.Abs(f - 0.5) / 0.16;                                    // the lamp itself...
                lvl = d < 1 ? (1 - d * d) : 0;
                double beam = away ? 0.5 - f : f - 0.5;                                 // ...and what it lights in front of (head) or leaves behind (tail)
                if (beam > 0) lvl = Math.Max(lvl, 0.35 * ColorMath.Clamp01(1 - beam / 0.45));
            }
            return lvl;
        }
    }
}
