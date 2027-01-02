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
    // Things that move: particles with a little physics (their state lives in the effect's own Cfg object and
    // starts afresh when a setting changes) and mechanical toys whose positions are plain functions of time. The ones
    // made of things that move about measure with SceneKit.Dist: round on a keyboard or a matrix, seen from the side on
    // a strip, "anything alive" on a single light - except where that added a crowd up to one color for good:
    // a single light looks through a window in the middle of Fountain's, Flock's, Embers'
    // and Bubbles' scene (SceneKit.Window) and of Lissajous' screen, and sees Orbits from the side; a strip's LEDs show
    // the mean color of the drops and sparks before them (SceneKit.PutSeen) and Orbits' nearest planet, and a thing
    // reaches about a key across a strip as across the reference keyboard (SceneKit.Reach) -
    // and a spark, a drop or a bubble comes up into a strip's sight out of the scene's bottom edge, and a drop goes back
    // into it, over a stretch of its way, as a keyboard's bottom row sees them come and go. Newton's cradle swings its
    // balls within every zone's width, and a single light pulses with its clack. Pendulum wave gives each pendulum its
    // stretch of a strip and a single light their mean; Waterfall, Liquid and Melting color a LED by its place alone.

    /// <summary>Bubbles: hollow bubbles rise from the bottom, wobbling, the small ones faster than the large ones, and pop at the top.</summary>
    public class BubblesEffect : EffectBase, IOverKeys
    {
        static readonly ParamSpec[] _params =
        {
            SceneKit.Colors(new[] { "#9be8ff", "#d0f4ff", "#70b8ff" }),
            EffectSupport.Background("#001a3a", "Color of the water."),
            EffectSupport.Speed(1.0, "How fast the bubbles rise."),
            SceneKit.Count(10, 1, 30),
            SceneKit.Size(0.11, 0.04, 0.3)
        };
        class Cfg : EffectConfig
        {
            public List<int[]> Colors; public int[] Bg; public double Speed, Size, Aspect; public int Count; public double[] X, Y, R, Ph, Pop, Bx;
            public double[] Seen;   // how much of each bubble a strip sees as it comes up out of the water's bottom edge (1 elsewhere), once a frame
        }
        public override string Id { get { return "bubbles"; } }
        public override string Name { get { return "Bubbles"; } }
        public override string Description { get { return "Hollow bubbles rise through the water, wobbling on their way, and pop at the top."; } }
        public override ParamSpec[] Params { get { return _params; } }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            Random rnd = ctx.State.Rnd;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg(); EffectParams p = ctx.Params;
                c.Colors = EffectSupport.Take(p.Colors("colors", new[] { "#9be8ff", "#d0f4ff", "#70b8ff" }), ParamSpec.MaxColors);
                c.Bg = p.Color("bg", "#001a3a"); c.Speed = p.Num("speed", 1.0);
                c.Count = p.Int("count", 10); c.Size = p.Num("size", 0.11); c.Aspect = EffectSupport.AspectX(ctx.Zone);
                c.X = new double[c.Count]; c.Y = new double[c.Count]; c.R = new double[c.Count]; c.Ph = new double[c.Count]; c.Pop = new double[c.Count]; c.Bx = new double[c.Count];
                c.Seen = new double[c.Count];
                for (int k = 0; k < c.Count; k++) { c.X[k] = rnd.NextDouble(); c.Y[k] = rnd.NextDouble() * 1.2; c.R[k] = c.Size * (0.5 + rnd.NextDouble()); c.Ph[k] = rnd.NextDouble() * 6.28; }
                c.Stamp(ctx); ctx.State.Extra = c;
            }
            double dt = SceneKit.Dt(ctx) * c.Speed;
            for (int k = 0; k < c.Count; k++)
            {
                if (c.Pop[k] > 0) { c.Pop[k] -= dt * 4; if (c.Pop[k] <= 0) { c.Pop[k] = 0; c.X[k] = rnd.NextDouble(); c.Y[k] = 1.15 + rnd.NextDouble() * 0.3; c.R[k] = c.Size * (0.5 + rnd.NextDouble()); } continue; }
                c.Y[k] -= dt * 0.22 * (0.6 + c.Size / c.R[k] * 0.5);
                c.Ph[k] += dt * 2.2;
                if (c.Y[k] < 0.02) c.Pop[k] = 1;
            }
            for (int k = 0; k < c.Count; k++) c.Bx[k] = c.X[k] + 0.025 * Math.Sin(c.Ph[k]);   // the wobble once a frame, not for every LED
            LedPoint[] leds = SceneKit.SceneLeds(ctx);   // a strip's LEDs by their place along it
            // a single light is a spot in the middle of the water (SceneKit.Window, in the bubble's
            // radii): it shows the water and every bubble that rises over it - its bright skin, its dimmer inside, its skin
            // again. SceneKit.Dist put every bubble on it at once, each its inside's quarter of a color, and the ten of them
            // held it at one pale color (its luma 177 to 197 over 40 s, measured)
            bool single = leds.Length == 1;
            // a strip sees the water from the side, every bubble whatever its height: one born
            // below the bottom edge (BornBelow) comes up into its sight over the last stretch of its way there (SeenBand),
            // as a keyboard's bottom row sees it rise in - it was there at once, at its full light, where it was born
            bool strip = !ctx.Zone.Is2D && !single;
            for (int k = 0; k < c.Count; k++) c.Seen[k] = strip ? ColorMath.SmoothStep((BornBelow - c.Y[k]) / SeenBand) : 1.0;
            for (int i = 0; i < leds.Length; i++)
            {
                double r = c.Bg[0], g = c.Bg[1], b = c.Bg[2];
                for (int k = 0; k < c.Count; k++)
                {
                    double d = single ? SceneKit.Window(c.Bx[k], c.Y[k], c.R[k]) : SceneKit.Dist(ctx, leds[i], c.Bx[k], c.Y[k], c.Aspect) / c.R[k];
                    double lvl;
                    if (c.Pop[k] > 0) { double ring = 1 + (1 - c.Pop[k]) * 0.8; lvl = Math.Max(0, 1 - Math.Abs(d - ring) * 4) * c.Pop[k]; }   // the pop: a ring that flies apart
                    else lvl = d >= 1 ? 0 : 0.25 + 0.75 * d * d * ColorMath.Clamp01((1 - d) * 7);                                                   // a skin brighter than the inside
                    lvl *= c.Seen[k];
                    if (lvl <= 0) continue;
                    int[] col = c.Colors[k % c.Colors.Count];
                    r += (col[0] - r) * lvl; g += (col[1] - g) * lvl; b += (col[2] - b) * lvl;
                }
                SceneKit.Put(ctx.Rgb, i, r, g, b);
            }
        }

        /// <summary>
        /// The highest place a new bubble is born, below the water's bottom edge (Render: 1.15
        /// to 1.45 of the height), and the stretch of its way up from there over which a strip comes to see all of it.
        /// </summary>
        const double BornBelow = 1.15, SeenBand = 0.15;
    }

    /// <summary>Embers: sparks rise from a fire out of sight, drift in the draught, flicker, and cool from yellow through red to nothing.</summary>
    public class EmbersEffect : EffectBase, IOverKeys
    {
        static readonly ParamSpec[] _params =
        {
            SceneKit.Colors(new[] { "#fff0a0", "#ff9a00", "#ff2a00", "#400800" }),
            EffectSupport.Background("#050100", "Color of the night behind the sparks."),
            EffectSupport.Speed(1.0, "How fast the sparks rise."),
            SceneKit.Count(26, 2, 80),
            ParamSpec.Number("drift", "Draft", 0.5, 0, 1, 0.01, "", "How much the sparks are carried sideways on their way up.").InGroup("Motion")
        };
        class Cfg : EffectConfig
        {
            public List<int[]> Colors; public int[] Bg; public double Speed, Drift, Aspect; public int Count; public double[] X, Y, Age, Life, Seed;
            public double[] Cr, Cg, Cb, Cool, Flicker;   // every spark's color, how far it has cooled and its flicker, once a frame (Render)
            public double[] Seen;                         // how much of each spark a strip sees as it rises out of the fire below (1 elsewhere), once a frame
        }
        public override string Id { get { return "embers"; } }
        public override string Name { get { return "Embers"; } }
        public override string Description { get { return "Sparks rise from a fire below, drift in the draft, flicker and cool from yellow to red to nothing."; } }
        public override ParamSpec[] Params { get { return _params; } }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            Random rnd = ctx.State.Rnd;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg(); EffectParams p = ctx.Params;
                c.Colors = EffectSupport.Take(p.Colors("colors", new[] { "#fff0a0", "#ff9a00", "#ff2a00", "#400800" }), ParamSpec.MaxColors);
                c.Bg = p.Color("bg", "#050100"); c.Speed = p.Num("speed", 1.0); c.Drift = EffectSupport.Clamp(p.Num("drift", 0.5), 0, 1);
                c.Count = p.Int("count", 26); c.Aspect = EffectSupport.AspectX(ctx.Zone);
                c.X = new double[c.Count]; c.Y = new double[c.Count]; c.Age = new double[c.Count]; c.Life = new double[c.Count]; c.Seed = new double[c.Count];
                c.Cr = new double[c.Count]; c.Cg = new double[c.Count]; c.Cb = new double[c.Count]; c.Cool = new double[c.Count]; c.Flicker = new double[c.Count];
                c.Seen = new double[c.Count];
                for (int k = 0; k < c.Count; k++) { c.Life[k] = 1.5 + rnd.NextDouble() * 2.5; c.Age[k] = rnd.NextDouble() * c.Life[k]; c.X[k] = rnd.NextDouble(); c.Y[k] = Born - c.Age[k] * 0.3; c.Seed[k] = rnd.NextDouble() * 100; }
                c.Stamp(ctx); ctx.State.Extra = c;
            }
            double dt = SceneKit.Dt(ctx) * c.Speed;
            for (int k = 0; k < c.Count; k++)
            {
                c.Age[k] += dt;
                if (c.Age[k] >= c.Life[k]) { c.Age[k] = 0; c.Life[k] = 1.5 + rnd.NextDouble() * 2.5; c.X[k] = rnd.NextDouble(); c.Y[k] = Born; c.Seed[k] = rnd.NextDouble() * 100; continue; }
                double f = c.Age[k] / c.Life[k];
                c.Y[k] -= dt * 0.42 * (1 - f * 0.6);                                                       // they slow down as they cool
                c.X[k] += dt * c.Drift * 0.22 * (SceneKit.Noise(c.Seed[k], c.Age[k] * 0.9) - 0.5) * 2;
            }
            double reach = SceneKit.Reach(ctx, 0.9);
            // a strip sees the fire from the side, every spark whatever its height: one born
            // out of the fire below (Born, at its full heat) comes up into its sight over the first stretch of its way
            // (SeenBand), as a keyboard's bottom row sees it rise in - it flared up at once at its full heat, and the
            // reference bar had a few such pops a second
            bool strip = !ctx.Zone.Is2D && ctx.Leds.Length > 1;
            // every spark's color and flicker once a frame, not once for every LED it is near
            for (int k = 0; k < c.Count; k++)
            {
                double f = c.Age[k] / c.Life[k];
                SceneKit.FromList(c.Colors, f * 0.999 * (c.Colors.Count - 1) / c.Colors.Count, out c.Cr[k], out c.Cg[k], out c.Cb[k]);
                c.Cool[k] = 1 - f; c.Flicker[k] = 0.7 + 0.3 * Math.Sin(c.Seed[k] + c.Age[k] * 23);
                c.Seen[k] = strip ? ColorMath.SmoothStep((Born - c.Y[k]) / SeenBand) : 1.0;
            }
            LedPoint[] leds = SceneKit.SceneLeds(ctx);   // a strip's LEDs by their place along it
            // a strip sees the fire from the side and a single light through a window in the middle of
            // the draught (SceneKit.Window): each shows the mean color of the sparks it sees, weighted by how hot and how near
            // each is, the brighter the more there are (SceneKit.PutSeen) - hot sparks flare up in it yellow and cool to red
            // and nothing. They added up every spark in reach, and a strip's reach was a fifth of its length either way, a
            // single light's everything: measured, the reference logo near white in about nine of ten of its frames
            // and the bar's mean level at 183 (the keyboard's: 10)
            bool side = !ctx.Zone.Is2D, single = leds.Length == 1;
            for (int i = 0; i < leds.Length; i++)
            {
                // on a keyboard or a matrix the sparks are laid over the night
                // (ColorMath.Light, their levels what they cover) as Fireworks lays its own: added to it, they vanished on a
                // light background. A strip's or a single light's PutSeen lays their mean color over it already.
                double r = 0, g = 0, b = 0, w = 0;
                for (int k = 0; k < c.Count; k++)
                {
                    double d = single ? SceneKit.Window(c.X[k], c.Y[k], SingleWindow) : SceneKit.Dist(ctx, leds[i], c.X[k], c.Y[k], c.Aspect) / reach;
                    if (d >= 1) continue;
                    double lvl = (1 - d) * c.Cool[k] * c.Flicker[k] * c.Seen[k];
                    r += c.Cr[k] * lvl; g += c.Cg[k] * lvl; b += c.Cb[k] * lvl; w += lvl;
                }
                if (side) SceneKit.PutSeen(ctx.Rgb, i, c.Bg, r, g, b, w, SideGain);
                else ColorMath.Light(ctx.Rgb, i * 3, c.Bg, r, g, b, w);
            }
        }

        /// <summary>The radius of a single light's window on the fire (SceneKit.Window): sized for about three of the default twenty-six sparks in it at a time (worked out from their paths, not measured).</summary>
        const double SingleWindow = 0.2;

        /// <summary>How fast a strip's LED or a single light comes to the sparks' color as more of them pass (SceneKit.PutSeen): a fresh spark right on it shows at 64 %.</summary>
        const double SideGain = 1.2;

        /// <summary>
        /// Where a spark is born, in the fire below the bottom edge (Render), and the stretch of
        /// its way up over which a strip comes to see all of it - about a third of a second at speed 1.
        /// </summary>
        const double Born = 1.05, SeenBand = 0.15;
    }

    /// <summary>Fountain: a jet of drops shoots up from the middle of the bottom edge, spreads, slows, and falls back in arcs.</summary>
    public class FountainEffect : EffectBase, IOverKeys
    {
        static readonly ParamSpec[] _params =
        {
            SceneKit.Colors(new[] { "#ffffff", "#60d0ff", "#2060ff" }),
            EffectSupport.Background("#00040f", "Color behind the water."),
            EffectSupport.Speed(1.0, "How fast the water moves."),
            SceneKit.Count(40, 4, 120),
            ParamSpec.Number("height", "Height", 0.85, 0.3, 1.2, 0.01, "", "How high the jet shoots (1 = to the top edge).").InGroup("Shape"),
            ParamSpec.Number("spread", "Spread", 0.35, 0.05, 1, 0.01, "", "How far the falling water spreads to the sides.").InGroup("Shape")
        };
        class Cfg : EffectConfig
        {
            public List<int[]> Colors; public int[] Bg; public double Speed, Height, Spread, Aspect; public int Count; public double[] X, Y, Vx, Vy;
            public double[] Cr, Cg, Cb;   // every drop's color (by its speed), once a frame (Render)
            public double[] Seen;         // how much of each drop a strip sees above the basin's edge, once a frame (Render)
        }
        public override string Id { get { return "fountain"; } }
        public override string Name { get { return "Fountain"; } }
        public override string Description { get { return "A jet of drops shoots up from below, slows at the top and falls back to both sides in arcs."; } }
        public override ParamSpec[] Params { get { return _params; } }

        const double Gravity = 1.6;

        static void Launch(Cfg c, int k, Random rnd)
        {
            c.X[k] = 0.5 + (rnd.NextDouble() - 0.5) * 0.03; c.Y[k] = 1.02;
            c.Vy[k] = -Math.Sqrt(2 * Gravity * c.Height) * (0.82 + 0.18 * rnd.NextDouble());
            c.Vx[k] = (rnd.NextDouble() - 0.5) * c.Spread * 0.9;
        }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            Random rnd = ctx.State.Rnd;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg(); EffectParams p = ctx.Params;
                c.Colors = EffectSupport.Take(p.Colors("colors", new[] { "#ffffff", "#60d0ff", "#2060ff" }), ParamSpec.MaxColors);
                c.Bg = p.Color("bg", "#00040f"); c.Speed = p.Num("speed", 1.0);
                c.Count = p.Int("count", 40); c.Height = p.Num("height", 0.85); c.Spread = p.Num("spread", 0.35);
                c.Aspect = EffectSupport.AspectX(ctx.Zone);
                c.X = new double[c.Count]; c.Y = new double[c.Count]; c.Vx = new double[c.Count]; c.Vy = new double[c.Count];
                c.Cr = new double[c.Count]; c.Cg = new double[c.Count]; c.Cb = new double[c.Count]; c.Seen = new double[c.Count];
                for (int k = 0; k < c.Count; k++)
                {
                    Launch(c, k, rnd);
                    double age = rnd.NextDouble() * 2 * -c.Vy[k] / Gravity;                                 // already somewhere along its arc
                    c.X[k] += c.Vx[k] * age; c.Y[k] += c.Vy[k] * age + 0.5 * Gravity * age * age; c.Vy[k] += Gravity * age;
                }
                c.Stamp(ctx); ctx.State.Extra = c;
            }
            double dt = SceneKit.Dt(ctx) * c.Speed;
            for (int k = 0; k < c.Count; k++)
            {
                c.Vy[k] += Gravity * dt; c.X[k] += c.Vx[k] * dt; c.Y[k] += c.Vy[k] * dt;
                if (c.Y[k] > 1.04) Launch(c, k, rnd);
            }
            double reach = SceneKit.Reach(ctx, 0.8), top = Math.Sqrt(2 * Gravity * c.Height);
            // every drop's color once a frame, not once for every LED it is near: fast = the first
            // color, slow at the top = the last
            for (int k = 0; k < c.Count; k++)
                SceneKit.FromList(c.Colors, (1 - ColorMath.Clamp01(Math.Abs(c.Vy[k]) / top)) * 0.999 * (c.Colors.Count - 1) / c.Colors.Count, out c.Cr[k], out c.Cg[k], out c.Cb[k]);
            LedPoint[] leds = SceneKit.SceneLeds(ctx);   // a strip's LEDs by their place along it
            if (leds.Length == 1) { SingleLight(ctx, c); return; }
            // seen from the side (a strip) the drops lie over each other: a LED shows the mean color
            // of the drops before it, the brighter the more there are (SceneKit.PutSeen). Each drop counted 0.3 of its color
            // and they were added up, each reaching a fifth of the strip's length either way (SceneKit.Reach): a measurement
            // found 41.6 % of the reference bar's LEDs near white, frame after frame
            bool side = !ctx.Zone.Is2D;
            // and a strip sees every drop whatever its height: one that shoots up out of the
            // basin below the bottom edge comes into its sight over the last stretch of the way there (SeenBand), and one that
            // falls back into the basin goes out over it, as a keyboard's bottom row sees them come and go - a drop that fell
            // past the edge went out in one frame where it was and a new one shot up at once in the middle, at its full light
            // (542 drops of more than 100 levels in a minute on the reference bar)
            if (side) for (int k = 0; k < c.Count; k++) c.Seen[k] = ColorMath.SmoothStep((Basin - c.Y[k]) / SeenBand);
            for (int i = 0; i < leds.Length; i++)
            {
                // on a keyboard or a matrix the drops are laid over the background
                // (ColorMath.Light, their levels what they cover) as Fireworks lays its sparks: added to it, they vanished on
                // a light background. A strip's PutSeen lays their mean color over it already.
                double r = 0, g = 0, b = 0, w = 0;
                for (int k = 0; k < c.Count; k++)
                {
                    double d = SceneKit.Dist(ctx, leds[i], c.X[k], c.Y[k], c.Aspect) / reach;
                    if (d >= 1) continue;
                    double lvl = side ? (1 - d) * c.Seen[k] : (1 - d) * 0.8;
                    r += c.Cr[k] * lvl; g += c.Cg[k] * lvl; b += c.Cb[k] * lvl; w += lvl;
                }
                if (side) SceneKit.PutSeen(ctx.Rgb, i, c.Bg, r, g, b, w, SideGain);
                else ColorMath.Light(ctx.Rgb, i * 3, c.Bg, r, g, b, w);
            }
        }

        /// <summary>How fast a strip's LED comes to the drops' color as more of them pass it (SceneKit.PutSeen): a drop right on it shows at 70 %.</summary>
        const double SideGain = 1.2;

        /// <summary>
        /// The basin's edge, the bottom of the scene (a drop shoots up from just below it,
        /// Launch, and is launched again once it has fallen past it), and the stretch above it over which a strip comes to
        /// see all of a drop: a fifth of the height, which a drop crosses in about eight frames at 60 a second (about 1.5
        /// heights a second there).
        /// </summary>
        const double Basin = 1.0, SeenBand = 0.2;

        /// <summary>
        /// A single light is a window in the middle of the jet's height (SceneKit.Window): every drop
        /// counted at its full strength there (SceneKit.Dist: 0), and forty drops added up to white for good. Now it shows
        /// the drops passing the window, in their mean color - the fast ones rising in the first color, the slow ones in
        /// the last - and the more water passes, the brighter, without ever quite reaching the full color of one drop.
        /// </summary>
        static void SingleLight(RenderContext ctx, Cfg c)
        {
            double w = 0, r = 0, g = 0, b = 0;
            for (int k = 0; k < c.Count; k++)
            {
                double d = SceneKit.Window(c.X[k], c.Y[k], 0.08);
                if (d >= 1) continue;
                double lvl = 1 - d;
                w += lvl; r += c.Cr[k] * lvl; g += c.Cg[k] * lvl; b += c.Cb[k] * lvl;
            }
            SceneKit.PutSeen(ctx.Rgb, 0, c.Bg, r, g, b, w, 0.45);   // (the crowd's mean color, the kit's since)
        }
    }

    /// <summary>Flock: a swarm of lights that fly the way birds do - each one steers by its neighbours, and the flock turns and streams as one.</summary>
    public class FlockEffect : EffectBase, IOverKeys
    {
        static readonly ParamSpec[] _params =
        {
            SceneKit.Colors(new[] { "#ffd500", "#ff7a00", "#ffffff" }),
            EffectSupport.Background("#02030a", "Color of the sky."),
            EffectSupport.Speed(1.0, "How fast the flock flies."),
            SceneKit.Count(18, 3, 40),
            SceneKit.Trail(0.55)
        };
        class Cfg : EffectConfig { public List<int[]> Colors; public int[] Bg; public double Speed, Trail, Aspect; public int Count; public double[] X, Y, Vx, Vy; public double[] Glow; }   // Glow: per LED the trail's light (r, g, b) and how much of the LED it covers
        public override string Id { get { return "flock"; } }
        public override string Name { get { return "Flock"; } }
        public override string Description { get { return "A swarm of lights flying like birds: each steers by its neighbors, and the flock wheels and streams as one."; } }
        public override ParamSpec[] Params { get { return _params; } }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            Random rnd = ctx.State.Rnd;
            LedPoint[] leds = SceneKit.SceneLeds(ctx);   // a strip's LEDs by their place along it
            if (c == null || !c.IsCurrent(ctx) || c.Glow.Length != leds.Length * 4)
            {
                c = new Cfg(); EffectParams p = ctx.Params;
                c.Colors = EffectSupport.Take(p.Colors("colors", new[] { "#ffd500", "#ff7a00", "#ffffff" }), ParamSpec.MaxColors);
                c.Bg = p.Color("bg", "#02030a"); c.Speed = p.Num("speed", 1.0); c.Trail = EffectSupport.Clamp(p.Num("trail", 0.55), 0, 1);
                c.Count = p.Int("count", 18); c.Aspect = EffectSupport.AspectX(ctx.Zone);
                c.X = new double[c.Count]; c.Y = new double[c.Count]; c.Vx = new double[c.Count]; c.Vy = new double[c.Count];
                for (int k = 0; k < c.Count; k++) { c.X[k] = 0.3 + rnd.NextDouble() * 0.4; c.Y[k] = 0.3 + rnd.NextDouble() * 0.4; double a = rnd.NextDouble() * 6.28; c.Vx[k] = Math.Cos(a) * 0.2; c.Vy[k] = Math.Sin(a) * 0.2; }
                c.Glow = new double[leds.Length * 4];
                c.Stamp(ctx); ctx.State.Extra = c;
            }
            double dt = SceneKit.Dt(ctx) * c.Speed;
            for (int k = 0; k < c.Count; k++)
            {
                double cx = 0, cy = 0, ax = 0, ay = 0, sx = 0, sy = 0; int n = 0;
                for (int j = 0; j < c.Count; j++)
                {
                    if (j == k) continue;
                    double dx = (c.X[j] - c.X[k]) * c.Aspect, dy = c.Y[j] - c.Y[k], d2 = dx * dx + dy * dy;
                    if (d2 > 0.2) continue;
                    cx += c.X[j]; cy += c.Y[j]; ax += c.Vx[j]; ay += c.Vy[j]; n++;
                    if (d2 < 0.012) { sx -= dx / c.Aspect / (d2 + 0.002); sy -= dy / (d2 + 0.002); }
                }
                if (n > 0) { c.Vx[k] += ((cx / n - c.X[k]) * 0.9 + (ax / n - c.Vx[k]) * 1.4 + sx * 0.004) * dt; c.Vy[k] += ((cy / n - c.Y[k]) * 0.9 + (ay / n - c.Vy[k]) * 1.4 + sy * 0.004) * dt; }
                c.Vx[k] += (0.5 - c.X[k]) * 0.35 * dt; c.Vy[k] += (0.5 - c.Y[k]) * 0.9 * dt;                 // the middle of the zone draws them back
                double sp = Math.Sqrt(c.Vx[k] * c.Vx[k] + c.Vy[k] * c.Vy[k]);
                if (sp < 1e-6) { c.Vx[k] = 0.2; sp = 0.2; }
                // each bird eases back to its cruising speed - by time, the same share over the same
                // time at every frame rate: min(1, dt × 3) a frame took 0.15 of the way in a frame of 20 a second, where the
                // three frames of 60 in that time took 0.14
                double want = 0.24, ease = EffectSupport.EaseShare(3, dt); c.Vx[k] *= 1 + (want - sp) / sp * ease; c.Vy[k] *= 1 + (want - sp) / sp * ease;
                c.X[k] += c.Vx[k] * dt; c.Y[k] += c.Vy[k] * dt;
            }
            double keep = c.Trail <= 0 ? 0 : Math.Pow(0.02 + 0.9 * c.Trail, Math.Max(dt, 0) * 6), reach = SceneKit.Reach(ctx, 0.85);
            // a single light is a window in the middle of the sky: every bird was in it at full
            // strength (SceneKit.Dist: 0) - the brightest color for good; now it glows up in a bird's color as the flock
            // wheels past the middle, and its trail fades behind
            bool single = leds.Length == 1;
            for (int i = 0; i < leds.Length; i++)
            {
                int o = i * 4;
                c.Glow[o] *= keep; c.Glow[o + 1] *= keep; c.Glow[o + 2] *= keep; c.Glow[o + 3] *= keep;
                for (int k = 0; k < c.Count; k++)
                {
                    double d = single ? SceneKit.Window(c.X[k], c.Y[k], 0.3) : SceneKit.Dist(ctx, leds[i], c.X[k], c.Y[k], c.Aspect) / reach;
                    if (d >= 1) continue;
                    int[] col = c.Colors[k % c.Colors.Count]; double lvl = 1 - d;
                    c.Glow[o] = Math.Max(c.Glow[o], col[0] * lvl); c.Glow[o + 1] = Math.Max(c.Glow[o + 1], col[1] * lvl); c.Glow[o + 2] = Math.Max(c.Glow[o + 2], col[2] * lvl);
                    c.Glow[o + 3] = Math.Max(c.Glow[o + 3], lvl);
                }
                // the birds and their trails laid over the sky (ColorMath.Light: the
                // trail's level is what it covers) as Fireworks lays its sparks: added to it, they vanished on a light sky
                ColorMath.Light(ctx.Rgb, i * 3, c.Bg, c.Glow[o], c.Glow[o + 1], c.Glow[o + 2], c.Glow[o + 3]);
            }
        }
    }

    /// <summary>Orbits: planets circle a sun, the near ones fast and the far ones slowly, each drawing a fading arc behind it.</summary>
    public class OrbitsEffect : EffectBase, IOverKeys
    {
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Color("sun", "Sun color", "#ffc040", "Color of the sun in the middle.").InGroup("Colors"),
            SceneKit.Colors(new[] { "#60a0ff", "#ff6040", "#80ffb0", "#d0a0ff" }),
            EffectSupport.Background("#01020a", "Color of space."),
            EffectSupport.Speed(1.0, "How fast the planets move."),
            SceneKit.Count(4, 1, 8),
            SceneKit.Trail(0.5)
        };
        class Cfg : EffectConfig
        {
            public List<int[]> Colors; public int[] Sun, Bg; public double Speed, Trail, Aspect; public int Count;
            public double[] Px, Py;   // every planet's and its ghosts' places, worked out once a frame (Render)
        }
        const int Ghosts = 7;
        public override string Id { get { return "orbits"; } }
        public override string Name { get { return "Orbits"; } }
        public override string Description { get { return "Planets circle a sun - the near ones fast, the far ones slowly - each with a fading arc behind it."; } }
        public override ParamSpec[] Params { get { return _params; } }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg(); EffectParams p = ctx.Params;
                c.Sun = p.Color("sun", "#ffc040"); c.Colors = EffectSupport.Take(p.Colors("colors", new[] { "#60a0ff", "#ff6040", "#80ffb0", "#d0a0ff" }), ParamSpec.MaxColors);
                c.Bg = p.Color("bg", "#01020a"); c.Speed = p.Num("speed", 1.0); c.Trail = EffectSupport.Clamp(p.Num("trail", 0.5), 0, 1);
                c.Count = p.Int("count", 4); c.Aspect = EffectSupport.AspectX(ctx.Zone);
                c.Px = new double[c.Count * Ghosts]; c.Py = new double[c.Count * Ghosts];
                c.Stamp(ctx); ctx.State.Extra = c;
            }
            double t = ctx.T * c.Speed, reach = SceneKit.Reach(ctx, 0.75);
            // the planets' and their ghosts' places once a frame, not once for every LED: sixty powers,
            // sines and cosines for every LED took 7 ms a frame on the 4096 LEDs the package rules allow. Without a trail
            // only the planet itself is there.
            int ghosts = c.Trail <= 0 ? 1 : Ghosts;
            for (int k = 0; k < c.Count; k++)
            {
                double rad = 0.16 + 0.34 * (k + 1.0) / c.Count, w = 1.9 / Math.Pow(rad * 4, 1.5);        // Kepler: the outer ones are slower
                for (int gh = 0; gh < ghosts; gh++)
                {
                    // a ghost trails its planet by 0.09 × Trail of the planet's own time, t: the
                    // same stretch of its orbit at every speed. It was written "/ Math.Max(0.05, speed) × speed", which
                    // cancels (the speed is at least its setting's 0.1, EffectParams.WithDefaults) and read as if it did not
                    double a = (t - gh * 0.09 * c.Trail) * w + k * 2.4;
                    // the orbits span the zone's width as they span the reference keyboard's (0.07 to
                    // 0.93 at the outermost) on every zone: their width was worked out with the zone's own aspect, which
                    // is the reference keyboard's 3 only there - on a strip or a square matrix (aspect 1) the outer planets
                    // swung to -0.8 and 1.8 and spent most of their round off the zone (one planet lit an 8 x 8 grid in 27 %
                    // of the frames, a 52-LED strip in 36 %). The reference keyboard keeps its very orbits.
                    c.Px[k * Ghosts + gh] = 0.5 + Math.Cos(a) * rad * 1.9 / EffectSupport.TunedAspect * 1.35; c.Py[k * Ghosts + gh] = 0.5 + Math.Sin(a) * rad * 0.95;
                }
            }
            LedPoint[] leds = SceneKit.SceneLeds(ctx);   // a strip's LEDs by their place along it
            // a single light sees the system from the side, as a strip does, standing in front of the
            // sun: every planet was on it at full strength (SceneKit.Dist: 0) - white for good; now the planet nearest to
            // it covers the sun's glow in its color, the more the nearer, whenever it passes in front of the sun or behind
            // it - the inner ones often, the outer ones seldom -, its arc fading after it. A strip as
            // well: each LED sees the system from the side, the planet or arc nearest to it covering the sun's glow there in
            // its color. Its LEDs added up every planet and every ghost of the arcs in reach - a fifth of the strip's length
            // either way until then (SceneKit.Reach) -, and 55 % of the reference bar's LEDs near white
            bool single = leds.Length == 1, side = !ctx.Zone.Is2D;
            for (int i = 0; i < leds.Length; i++)
            {
                double ds = SceneKit.Dist(ctx, leds[i], 0.5, 0.5, c.Aspect) / (reach * 1.5);
                double sun = single ? 0.6 : (ds >= 1 ? 0 : (1 - ds * ds));
                // the sun's and the planets' light and how much of the LED it
                // covers, laid over space below (as ColorMath.Light lays Fireworks' sparks): added to it, they vanished on a
                // light background and were brighter than their colors on a colored one
                double r = c.Sun[0] * sun, g = c.Sun[1] * sun, b = c.Sun[2] * sun, cover = sun;
                double nearest = 0; int[] nearCol = null;
                for (int k = 0; k < c.Count; k++)
                {
                    int[] col = c.Colors[k % c.Colors.Count];
                    for (int gh = 0; gh < ghosts; gh++)
                    {
                        double px = c.Px[k * Ghosts + gh], py = c.Py[k * Ghosts + gh];
                        double d = (single ? Math.Abs(px - 0.5) : SceneKit.Dist(ctx, leds[i], px, py, c.Aspect)) / reach;
                        if (d >= 1) continue;
                        double lvl = (1 - d) * (gh == 0 ? 1.0 : 0.5 * (1 - gh / (double)Ghosts));
                        if (side) { if (lvl > nearest) { nearest = lvl; nearCol = col; } }
                        else { r += col[0] * lvl; g += col[1] * lvl; b += col[2] * lvl; cover += lvl; }
                    }
                }
                double keep = 1 - ColorMath.Clamp01(cover);
                r += c.Bg[0] * keep; g += c.Bg[1] * keep; b += c.Bg[2] * keep;
                if (nearCol != null) { r += (nearCol[0] - r) * nearest; g += (nearCol[1] - g) * nearest; b += (nearCol[2] - b) * nearest; }
                SceneKit.Put(ctx.Rgb, i, r, g, b);
            }
        }
    }

    /// <summary>Lissajous: a point of light swings across and up and down at two different rates and draws the looping figure of an old oscilloscope.</summary>
    public class LissajousEffect : EffectBase, IOverKeys
    {
        static readonly ParamSpec[] _params =
        {
            SceneKit.Colors(new[] { "#40ff80", "#00e5ff" }),
            EffectSupport.Background("#000a04", "Color of the screen."),
            EffectSupport.Speed(1.0, "How fast the point runs."),
            ParamSpec.Number("a", "Swings across", 3, 1, 7, 1, "", "How many times the point swings across while the figure is drawn once.").InGroup("Shape"),
            ParamSpec.Number("b", "Swings up and down", 2, 1, 7, 1, "", "How many times it swings up and down in the same time.").InGroup("Shape").OnArea(),
            SceneKit.Trail(0.7)
        };
        class Cfg : EffectConfig
        {
            public List<int[]> Colors; public int[] Bg; public double Speed, A, B, Trail, Aspect;
            public double Gap;   // the figure's time between two points of the trail: about SampleGap, a whole share of the loop (Render)
            // the trail's points and how far along the trail each one is (0 = the head .. 1 = the end), worked out once a frame (Render)
            public readonly double[] Px = new double[MaxSamples], Py = new double[MaxSamples], Along = new double[MaxSamples];
        }
        const int MaxSamples = 48;   // the trail's points at the longest trail (4 + 44)
        /// <summary>About the time of the figure between two points of the trail (Cfg.Gap is the exact one).</summary>
        const double SampleGap = 0.035;
        /// <summary>How far the point gets from the middle of the screen (its swings of 0.46 across and 0.42 down at once): where a single light's glow ends.</summary>
        const double FigureReach = 0.623;
        public override string Id { get { return "lissajous"; } }
        public override string Name { get { return "Lissajous"; } }
        public override string Description { get { return "A point of light swinging at two rates at once draws the looping figures of an old oscilloscope."; } }
        public override ParamSpec[] Params { get { return _params; } }

        /// <summary>
        /// On a strip only the point's swing along it counts (SceneKit.Dist), and that comes
        /// back every 2π / (0.9 × a + 0.07) of the effect's time (Render: the swing and the figure's slow drift): a pass.
        /// On a keyboard or a matrix the up-and-down swing (0.9 × b) has to come round with it, which it does only after
        /// 90 figures at the defaults (628 s): there, and on a single light (which shows the point wherever it is: a still
        /// light), the effect counts as endless.
        /// </summary>
        public override double CycleSeconds(EffectParams p, ZoneInfo zone)
        {
            if (zone == null || zone.Is2D || zone.Leds == null || zone.Leds.Length < 2) return 0;
            return 2 * Math.PI / ((0.9 * Math.Round(p.Num("a", 3)) + 0.07) * p.Num("speed", 1.0));
        }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg(); EffectParams p = ctx.Params;
                c.Colors = EffectSupport.Take(p.Colors("colors", new[] { "#40ff80", "#00e5ff" }), ParamSpec.MaxColors);
                c.Bg = p.Color("bg", "#000a04"); c.Speed = p.Num("speed", 1.0);
                c.A = Math.Round(p.Num("a", 3)); c.B = Math.Round(p.Num("b", 2));
                c.Trail = EffectSupport.Clamp(p.Num("trail", 0.7), 0, 1); c.Aspect = EffectSupport.AspectX(ctx.Zone);
                // the loop along a strip (CycleSeconds) in the figure's time t below, 2π / (a + 0.07 / 0.9), cut into whole
                // gaps: the trail's points then stand at the same moments of the figure in every pass.
                // With a gap of 0.035 flat they stood elsewhere in each pass, and the loop a trigger
                // plays was 4 to 26 levels off one pass later on every strip.
                double loop = 2 * Math.PI / (c.A + 0.07 / 0.9);
                c.Gap = loop / Math.Max(1, Math.Round(loop / SampleGap));
                c.Stamp(ctx); ctx.State.Extra = c;
            }
            double t = ctx.T * c.Speed * 0.9, reach = SceneKit.Reach(ctx, 0.8), drift = ctx.T * c.Speed * 0.07;
            int samples = 4 + (int)(c.Trail * 44);
            // the trail's points once a frame, not once for every LED (up to ninety-six sines for every
            // LED took 8 ms a frame on the 4096 LEDs the package rules allow). The head is where the point is now, the other
            // points stand at fixed moments of the figure, Gap apart, and fade with their age.
            // They were at fixed distances BEHIND the head and slid along the figure with it: every LED near the
            // trail brightened and dimmed as the points slid past it, 1 / 0.035 = 29 times a second at the default speed -
            // more than half of any frame rate below 58 can show, so it shimmered at a slower false rhythm at 20 frames a
            // second (twice the change a second at 60 as at 20)
            double first = Math.Floor(t / c.Gap) * c.Gap, span = samples * c.Gap;
            for (int s = 0; s < samples; s++)
            {
                double ts = s == 0 ? t : first - (s - 1) * c.Gap;
                c.Px[s] = 0.5 + 0.46 * Math.Sin(c.A * ts + drift); c.Py[s] = 0.5 + 0.42 * Math.Sin(c.B * ts);   // at t = 0 the point is in the middle
                c.Along[s] = (t - ts) / span;
            }
            LedPoint[] leds = SceneKit.SceneLeds(ctx);   // a strip's LEDs by their place along it
            // a single light is the middle of the screen, seeing all of it: the point was on it at every
            // moment (SceneKit.Dist: 0) and it showed one color for good; now it glows as the point swings through the
            // middle and dims as it runs out to the rim (FigureReach), in the rhythm of the figure, its trail after it
            bool single = leds.Length == 1;
            for (int i = 0; i < leds.Length; i++)
            {
                double best = 0, bestAlong = 0;
                for (int s = 0; s < samples; s++)
                {
                    double px = c.Px[s], py = c.Py[s];
                    double d = single ? SceneKit.Window(px, py, FigureReach) : SceneKit.Dist(ctx, leds[i], px, py, c.Aspect) / reach;
                    if (d >= 1) continue;
                    double lvl = (single ? 1 - d : Math.Min(1.0, (1 - d) * 1.7)) * (1 - c.Along[s]);
                    if (lvl > best) { best = lvl; bestAlong = c.Along[s]; }
                }
                double cr, cg, cb; SceneKit.FromList(c.Colors, bestAlong * 0.999 * (c.Colors.Count - 1) / c.Colors.Count, out cr, out cg, out cb);
                SceneKit.Put(ctx.Rgb, i, c.Bg[0] + (cr - c.Bg[0]) * best, c.Bg[1] + (cg - c.Bg[1]) * best, c.Bg[2] + (cb - c.Bg[2]) * best);
            }
        }
    }

    /// <summary>Pendulum wave: a row of pendulums, each a little faster than the one beside it - they drift apart into travelling waves and chaos and find each other again.</summary>
    public class PendulumWaveEffect : EffectBase, IOverKeys
    {
        static readonly ParamSpec[] _params =
        {
            SceneKit.Colors(new[] { "#ff2d95", "#ffd500", "#00e5ff" }),
            EffectSupport.Background("#030208", "Color behind the pendulums."),
            EffectSupport.Speed(1.0, "How fast the pendulums swing."),
            ParamSpec.Number("pendulums", "Pendulums", 15, 5, MaxPendulums, 1, "", "How many pendulums hang in the row.").InGroup("Shape"),
            ParamSpec.Number("cycle", "Seconds until in step again", 40, 10, 120, 1, "s", "After this long all the pendulums swing together again for a moment.").InGroup("Motion")
        };
        const int MaxPendulums = 26;
        class Cfg : EffectConfig
        {
            public List<int[]> Colors; public int[] Bg; public double Speed, Cycle, Aspect; public int N;
            public double[] ColR, ColG, ColB, Swing;   // every pendulum's color (by its place) and its swing, worked out once a frame
        }
        public override string Id { get { return "pendulum"; } }
        public override string Name { get { return "Pendulum wave"; } }
        public override string Description { get { return "A row of pendulums, each a little faster than its neighbor: they fall into traveling waves, into chaos, and into step again."; } }
        public override ParamSpec[] Params { get { return _params; } }
        public override double CycleSeconds(EffectParams p, ZoneInfo zone) { return p.Num("cycle", 40) / p.Num("speed", 1.0); }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg(); EffectParams p = ctx.Params;
                c.Colors = EffectSupport.Take(p.Colors("colors", new[] { "#ff2d95", "#ffd500", "#00e5ff" }), ParamSpec.MaxColors);
                c.Bg = p.Color("bg", "#030208"); c.Speed = p.Num("speed", 1.0);
                // the pendulums within the slider's range and the zone's LEDs - on a line of LEDs a pendulum
                // between two of them is never seen - instead of 2..52, one light bar's LED count. A single light shows all
                // the pendulums at once, as their mean: the slider's range alone. EffectParams.WithDefaults
                // keeps the setting in that range, so the zone's LEDs are the only bound left here.
                int most = ctx.Leds.Length > 1 ? Math.Max(2, Math.Min(MaxPendulums, ctx.Leds.Length)) : MaxPendulums;
                c.N = Math.Min(p.Int("pendulums", 15), most);
                c.Cycle = p.Num("cycle", 40); c.Aspect = EffectSupport.AspectX(ctx.Zone);
                c.ColR = new double[c.N]; c.ColG = new double[c.N]; c.ColB = new double[c.N]; c.Swing = new double[c.N];
                for (int k = 0; k < c.N; k++) SceneKit.FromList(c.Colors, (k + 0.5) / c.N * 0.999 * (c.Colors.Count - 1) / c.Colors.Count, out c.ColR[k], out c.ColG[k], out c.ColB[k]);
                c.Stamp(ctx); ctx.State.Extra = c;
            }
            double t = ctx.T * c.Speed, reach = SceneKit.Reach(ctx, 0.8);
            // the swings once a frame and the colors once, not once for every LED
            for (int k = 0; k < c.N; k++) c.Swing[k] = Math.Cos(2 * Math.PI * (24 + k) * t / c.Cycle);   // pendulum k swings 24 + k times per cycle; all start at the top of a swing
            bool flat = !ctx.Zone.Is2D;
            LedPoint[] leds = SceneKit.SceneLeds(ctx);   // a strip's LEDs by their place along it
            // a single light shows all the pendulums at once, as their mean: it swells and fades with the
            // swing while they swing in step, and only shimmers while they are out of step. They were added up, and
            // fifteen pendulums at 0.15 at least made it white for good.
            double share = leds.Length == 1 ? 1.0 / c.N : 1.0;
            for (int i = 0; i < leds.Length; i++)
            {
                // the pendulums laid over the background (ColorMath.Light, their
                // levels what they cover) as Fireworks lays its sparks: added to it, they vanished on a light background
                double r = 0, g = 0, b = 0, cover = 0;
                for (int k = 0; k < c.N; k++)
                {
                    double px = (k + 0.5) / c.N, swing = c.Swing[k];
                    double cr = c.ColR[k], cg = c.ColG[k], cb = c.ColB[k];
                    double lvl;
                    if (flat) { double dx = Math.Abs(leds[i].X - px) * c.N * (leds.Length == 1 ? 0 : 1); lvl = dx >= 0.5 ? 0 : (0.15 + 0.85 * (0.5 + 0.5 * swing)) * share; }   // one row: the swing shows as brightness
                    else { double d = SceneKit.Dist(ctx, leds[i], px, 0.5 + 0.42 * swing, c.Aspect) / reach; lvl = d >= 1 ? 0 : 1 - d; }
                    if (lvl <= 0) continue;
                    r += cr * lvl; g += cg * lvl; b += cb * lvl; cover += lvl;
                    if (flat && leds.Length > 1) break;
                }
                ColorMath.Light(ctx.Rgb, i * 3, c.Bg, r, g, b, cover);
            }
        }
    }

    /// <summary>Newton's cradle: a row of steel balls - the one at the end swings out, falls back, clacks, and the ball at the other end flies off.</summary>
    public class CradleEffect : EffectBase, IOverKeys
    {
        static readonly ParamSpec[] _params =
        {
            SceneKit.Color("#d8e4ff"),
            ParamSpec.Color("flash", "Clack flash", "#ffffff", "Color of the spark when the balls meet.").InGroup("Colors"),
            EffectSupport.Background("#02030a", "Color behind the balls."),
            EffectSupport.Speed(1.0, "How fast the balls swing."),
            ParamSpec.Number("balls", "Balls", 5, 3, 9, 1, "", "How many balls hang in the row.").InGroup("Shape").OnRow(),
            ParamSpec.Number("swing", "Swing", 0.22, 0.05, 0.4, 0.01, "", "How far the end balls swing out.").InGroup("Motion")
        };
        class Cfg : EffectConfig
        {
            public int[] Ball, Flash, Bg; public double Speed, Swing; public int N;
            public bool Single, Side;            // one light; a row seen along its length (a strip, a matrix of one or two rows)
            public double Size, Gap, Out, Ax;    // the row on this zone (Fit): a ball's radius, the step from ball to ball, the swing out, the x stretch
            public double[] Px, Py, Hit;   // every ball's place and how much of the clack it takes, once a frame (Render)
            // the row hung on the zone's own keys or cells (OnCells): where each ball rests, a cell's width and
            // height, a ball's radius and the end ball's way out and up in cells, and the angle it swings to; Rest null = laid
            // out freely (Fit)
            public double[] RestX, RestY; public double CellX, CellY, Radius, Wide, High, Angle;
        }
        public override string Id { get { return "cradle"; } }
        public override string Name { get { return "Newton's cradle"; } }
        public override string Description { get { return "A row of steel balls: one swings out at the end, falls back with a clack, and the ball at the other end flies off."; } }
        public override ParamSpec[] Params { get { return _params; } }
        public override double CycleSeconds(EffectParams p, ZoneInfo zone) { return 2.0 / p.Num("speed", 1.0); }

        /// <summary>
        /// The row of balls laid out on a zone. A ball's radius is tuned on the reference keyboard
        /// (0.45 of a key unit with five balls, less with more), and the row with the swing of its end balls must fit the
        /// zone's width with 3 % to spare each side: where it does not, the balls, their spacing and the swing shrink
        /// together. They were laid out by the zone's aspect alone, which is 1 on a strip and on a square grid: there the
        /// row stood about three times as wide as on the keyboard - five balls from 0.15 to 0.85 of the width, nine from
        /// -0.19 to 1.19: the swinging balls off the zone, the reference bar full of balls that stood still. And a ball
        /// reaches the LEDs about it, across and down: at least three quarters of the spacing of a strip's or a matrix's
        /// LEDs - a ball between two of them still lights them -, 0.44 of a keyboard's key unit (its keys are staggered,
        /// and its balls stay as they were tuned). A row seen along its length (a strip, a matrix of fewer than three rows)
        /// is measured by the distance along it alone, the balls' height left out. A ball of a wide matrix (78 × 3) was a
        /// few thousandths of its height, hung between its rows and never lit a LED: nothing showed but the background.
        /// And the end ball swings out at least the spacing of the zone's LEDs, whatever the setting asks: a smaller swing
        /// is not seen there. Balls raised to their least size, or a swing raised to its least, are laid out anew: the balls
        /// stand a ball apart (touching) where the width holds that, closer where it does not (half a ball apart at first),
        /// then the swing gives way, down to half of it but not under the LEDs' spacing, and last the row closes up further
        /// (the balls overlapping, a quarter of a ball apart at the least) - the end ball's swing is the motion, and the
        /// resting row is one block of light on such a zone anyway. The swing gave way first,
        /// down to half, and kept the setting's least: nine balls on a grid of eight columns swung less than half a column
        /// out - the pictures with the left and the right ball out differed by 61 levels at the most, by 27 on six columns
        /// and by 0 on five, and seven balls on a strip of eight LEDs by 36. On the reference keyboard the row with its
        /// default five balls is the very one of before.
        /// </summary>
        static void Fit(Cfg c, ZoneInfo zone, LedPoint[] leds)
        {
            c.Side = !zone.Is2D || zone.Rows < 3;
            double aspect = c.Side ? 1.0 : EffectSupport.AspectX(zone);
            double size = Math.Min(0.085, 0.5 / c.N / aspect * 2.4), gap = size * 2 / aspect * 1.02, swing = c.Swing;
            double reach = (c.N - 1) * 0.5 * gap + size / aspect + swing;   // from the middle to the outer edge of a swung-out end ball, in the width
            if (reach > 0.47) { double k = 0.47 / reach; size *= k; gap *= k; swing *= k; }
            double share = zone.Type == ZoneType.Keyboard ? 0.44 : 0.75;
            // the spacing of the zone's LEDs across, in the width: a strip's from LED to LED, a grid's from column to column
            // (a keyboard's key unit)
            double step = 1.0 / (c.Side ? Math.Max(1, zone.Is2D ? zone.Columns : leds.Length - 1) : EffectSupport.CellsAcross(zone));
            double leastX = share * step;
            double leastY = c.Side ? 0 : share * EffectSupport.KeyPitch(zone);
            double ax = aspect, rx = size / aspect;   // ax: the x stretch of the distance (Render), round balls in the zone's own units
            if (rx < leastX || size < leastY || swing < step)
            {
                rx = Math.Max(rx, leastX);
                size = c.Side ? rx : Math.Max(size, leastY);
                ax = size / rx;
                double half = (c.N - 1) * 0.5;   // ball spacings from the middle of the row to an end ball
                swing = Math.Max(swing, step);
                gap = Math.Max(rx, Math.Min(2.04 * rx, (0.47 - rx - swing) / half));
                double over = half * gap + rx + swing - 0.47;
                if (over > 0) swing = Math.Max(Math.Max(swing * 0.5, step), swing - over);
                over = half * gap + rx + swing - 0.47;
                if (over > 0) gap = Math.Max(rx * 0.25, gap - over / half);
            }
            c.Size = size; c.Gap = gap; c.Out = swing; c.Ax = ax;
        }

        /// <summary>
        /// On a keyboard every ball hangs on a key of its own, neighbors in one row, and on a
        /// grid on cells of its own: a ball that stands still is as bright as it can be, and none is missing. The row was laid
        /// out by the width alone, its balls 0.9 of a key apart: they stood between the keys, so that one key in the row
        /// stayed dark and the others were dim. The end ball swings on a pendulum's arc - its way up and its way out belong to
        /// one circle -, about three quarters as high as it is wide where the rows above allow it; it went four keys out and
        /// one up. False where the row and a swing of one cell do not fit: Fit's free row then.
        /// </summary>
        static bool OnCells(Cfg c, ZoneInfo zone, LedPoint[] leds)
        {
            if (c.Side || c.Single) return false;
            double[] x = new double[c.N], y = new double[c.N];
            double top = 1;
            foreach (LedPoint l in leds) top = Math.Min(top, l.Y);
            c.CellX = 1.0 / EffectSupport.CellsAcross(zone); c.CellY = EffectSupport.KeyPitch(zone);
            if (zone.Type == ZoneType.Keyboard)
            {
                // the keys of each row, a letter wide or a little more, side by side; the run whose middle is nearest the
                // middle of the zone, in the row nearest the height the balls hang at
                double best = double.MaxValue;
                var rows = new Dictionary<int, List<LedPoint>>();
                foreach (LedPoint l in leds)
                {
                    if (l.Left + l.Right > 1.4 * c.CellX) continue;
                    List<LedPoint> row;
                    if (!rows.TryGetValue(l.Row, out row)) { row = new List<LedPoint>(); rows[l.Row] = row; }
                    row.Add(l);
                }
                foreach (List<LedPoint> row in rows.Values)
                {
                    row.Sort(delegate(LedPoint a, LedPoint b) { return a.X.CompareTo(b.X); });
                    for (int i = 0; i + c.N <= row.Count; i++)
                    {
                        bool side = true;
                        for (int k = 1; k < c.N && side; k++) { double gap = (row[i + k].X - row[i + k - 1].X) / c.CellX; side = gap > 0.8 && gap < 1.25; }
                        if (!side) continue;
                        double off = 3 * Math.Abs(row[i].Y - 0.56) + Math.Abs(0.5 * (row[i].X + row[i + c.N - 1].X) - 0.5);
                        if (off >= best) continue;
                        best = off;
                        for (int k = 0; k < c.N; k++) { x[k] = row[i + k].X; y[k] = row[i + k].Y; }
                    }
                }
                if (best == double.MaxValue) return false;
                c.Radius = 0.5;
            }
            else
            {
                int apart = Math.Max(1, (int)Math.Round(c.Gap / c.CellX)), first = (int)Math.Round((zone.Columns - 1 - (c.N - 1) * apart) / 2.0);
                int line = Math.Min(zone.Rows - 1, (int)Math.Round(0.56 * zone.Rows - 0.5));
                if (first < 1) return false;
                for (int k = 0; k < c.N; k++) { x[k] = (first + k * apart + 0.5) * c.CellX; y[k] = (line + 0.5) * c.CellY; }
                c.Radius = 0.5 * apart;
            }
            double room = Math.Min(x[0], 1 - x[c.N - 1]) / c.CellX - c.Radius;   // cells between an end ball and the zone's end
            if (room < 1) return false;
            c.Wide = Math.Max(1, Math.Min(room, c.Swing / c.CellX));
            c.High = Math.Min(0.75 * c.Wide, (y[0] - top) / c.CellY);
            c.Angle = 2 * Math.Atan2(c.High, c.Wide);
            c.RestX = x; c.RestY = y;
            c.Size = c.Radius * c.CellY; c.Ax = c.CellY / c.CellX;
            return true;
        }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg(); EffectParams p = ctx.Params;
                c.Ball = p.Color("color", "#d8e4ff"); c.Flash = p.Color("flash", "#ffffff"); c.Bg = p.Color("bg", "#02030a");
                c.Speed = p.Num("speed", 1.0); c.N = p.Int("balls", 5); c.Swing = p.Num("swing", 0.22);
                c.Single = ctx.Leds.Length == 1;
                Fit(c, ctx.Zone, ctx.Leds);
                OnCells(c, ctx.Zone, ctx.Leds);
                c.Px = new double[c.N]; c.Py = new double[c.N]; c.Hit = new double[c.N];
                c.Stamp(ctx); ctx.State.Extra = c;
            }
            double s = Math.Sin(ctx.T * c.Speed * Math.PI);                                                   // below 0: the left ball is out; above 0: the right one
            double clack = Math.Pow(1 - Math.Abs(s), 14);                                                    // a short spark around the moment they meet
            if (c.Single) { SingleLight(ctx, c, s, clack); return; }
            // the balls' places once a frame, not once for every LED
            for (int k = 0; k < c.N; k++)
            {
                double px = 0.5 + (k - (c.N - 1) * 0.5) * c.Gap, py = 0.56, out_ = 0;
                if (k == 0 && s < 0) out_ = -s; else if (k == c.N - 1 && s > 0) out_ = s;
                if (c.RestX != null)
                {
                    px = c.RestX[k]; py = c.RestY[k];
                    if (out_ > 0 && c.Angle > 0)
                    {
                        double a = c.Angle * out_;
                        px += (k == 0 ? -1 : 1) * c.Wide * Math.Sin(a) / Math.Sin(c.Angle) * c.CellX;
                        py -= c.High * (1 - Math.Cos(a)) / (1 - Math.Cos(c.Angle)) * c.CellY;
                    }
                }
                else if (out_ > 0) { px += (k == 0 ? -1 : 1) * c.Out * Math.Sin(out_ * 1.2) / Math.Sin(1.2); py -= 0.30 * (1 - Math.Cos(out_ * 1.2)) / (1 - Math.Cos(1.2)) * c.Out / 0.22 * 0.6; }
                c.Px[k] = px; c.Py[k] = py;
                c.Hit[k] = (s < 0 && k <= 1) || (s >= 0 && k >= c.N - 2) ? 1 : 0.35;   // the balls that meet spark, the others glint
            }
            LedPoint[] leds = SceneKit.SceneLeds(ctx);   // a strip's LEDs by their place along it
            for (int i = 0; i < leds.Length; i++)
            {
                double r = c.Bg[0], g = c.Bg[1], b = c.Bg[2];
                for (int k = 0; k < c.N; k++)
                {
                    double d, lvl;
                    if (c.RestX != null)
                    {
                        // in cells, to the key's own area: what a ball covers of it, full at its middle, over the half of a way
                        // to the next key still seven tenths
                        double wide = Math.Max(0, (leds[i].X < c.Px[k] ? leds[i].Right : leds[i].Left) / c.CellX - 0.5);
                        double dx = Math.Max(0, Math.Abs(leds[i].X - c.Px[k]) / c.CellX - wide), dy = (leds[i].Y - c.Py[k]) / c.CellY;
                        d = Math.Sqrt(dx * dx + dy * dy);
                        lvl = ColorMath.Clamp01((c.Radius + 0.5 - d) * (c.Radius > 0.5 ? 1 : 1.4));
                        if (lvl <= 0) continue;
                        if (c.Radius > 0.5) lvl *= 0.75 + 0.25 * ColorMath.Clamp01(1 - d / c.Radius);
                    }
                    else
                    {
                        if (c.Side) d = Math.Abs(leds[i].X - c.Px[k]) / c.Size;
                        else { double dx = (leds[i].X - c.Px[k]) * c.Ax, dy = leds[i].Y - c.Py[k]; d = Math.Sqrt(dx * dx + dy * dy) / c.Size; }
                        if (d >= 1) continue;
                        lvl = ColorMath.Clamp01((1 - d) * 3) * (0.8 + 0.2 * (1 - d));
                    }
                    r += (c.Ball[0] - r) * lvl; g += (c.Ball[1] - g) * lvl; b += (c.Ball[2] - b) * lvl;
                    double hit = clack * lvl * c.Hit[k];
                    r += (c.Flash[0] - r) * hit; g += (c.Flash[1] - g) * hit; b += (c.Flash[2] - b) * hit;
                }
                SceneKit.Put(ctx.Rgb, i, r, g, b);
            }
        }

        /// <summary>
        /// A single light pulses with the cradle: in the balls' full color as they meet, with the
        /// clack's flash, and dimmer as an end ball swings out - the farther the swing (its setting, 0.05 to 0.4), the
        /// deeper the dip, from a third down to more than four fifths. It showed every ball at once (SceneKit.Dist: 0),
        /// the balls' color for good but for the flash.
        /// </summary>
        static void SingleLight(RenderContext ctx, Cfg c, double s, double clack)
        {
            double dip = (0.35 + 0.5 * (c.Swing - 0.05) / (0.4 - 0.05)) * Math.Abs(s), lvl = 1 - dip;
            double r = c.Bg[0] + (c.Ball[0] - c.Bg[0]) * lvl, g = c.Bg[1] + (c.Ball[1] - c.Bg[1]) * lvl, b = c.Bg[2] + (c.Ball[2] - c.Bg[2]) * lvl;
            r += (c.Flash[0] - r) * clack; g += (c.Flash[1] - g) * clack; b += (c.Flash[2] - b) * clack;
            SceneKit.Put(ctx.Rgb, 0, r, g, b);
        }
    }

    /// <summary>Waterfall: water streams down in bright and dark strands and breaks into white foam and mist at the bottom.</summary>
    public class WaterfallEffect : EffectBase
    {
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Color("color", "Water", "#2a8cff", "Color of the falling water.").InGroup("Colors"),
            ParamSpec.Color("foam", "Foam", "#eaffff", "Color of the foam where the water lands, and of the brightest strands.").InGroup("Colors"),
            EffectSupport.Background("#00122e", "Color of the rock behind the water."),
            EffectSupport.Speed(1.0, "How fast the water falls."),
            ParamSpec.Number("strands", "Strands", 9, 3, 26, 1, "", "How many strands of water fall side by side.").InGroup("Shape")
        };
        class Cfg : EffectConfig { public int[] Water, Foam, Bg; public double Speed, Strands; }
        public override string Id { get { return "waterfall"; } }
        public override string Name { get { return "Waterfall"; } }
        public override string Description { get { return "Water streams down in bright and dark strands and breaks into white foam and mist at the bottom."; } }
        public override ParamSpec[] Params { get { return _params; } }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg(); EffectParams p = ctx.Params;
                c.Water = p.Color("color", "#2a8cff"); c.Foam = p.Color("foam", "#eaffff"); c.Bg = p.Color("bg", "#00122e");
                c.Speed = p.Num("speed", 1.0); c.Strands = p.Num("strands", 9);
                c.Stamp(ctx); ctx.State.Extra = c;
            }
            double t = ctx.T * c.Speed;
            bool flat = !ctx.Zone.Is2D;
            LedPoint[] leds = SceneKit.SceneLeds(ctx);   // a strip's LEDs by their place along it
            for (int i = 0; i < leds.Length; i++)
            {
                double x = leds[i].X * c.Strands, y = flat ? 0.55 : leds[i].Y;
                double fall = SceneKit.Noise(x, y * 2.2 - t * (2.6 + 1.2 * SceneKit.Hash((int)Math.Floor(x), 3)));       // each strand falls at a pace of its own
                double strand = 0.35 + 0.65 * SceneKit.Noise(x * 1.0 + 40, t * 0.15);                                     // ...and is thicker here, thinner there
                double lvl = ColorMath.Clamp01(fall * 1.25 * strand + 0.1);
                double white = ColorMath.Clamp01((fall - 0.62) * 3.2);
                double foam = ColorMath.SmoothStep((y - 0.72) / 0.28) * (0.55 + 0.45 * SceneKit.Noise(x * 2.5, t * 5.0));   // the churn at the foot
                double r = c.Bg[0] + (c.Water[0] - c.Bg[0]) * lvl, g = c.Bg[1] + (c.Water[1] - c.Bg[1]) * lvl, b = c.Bg[2] + (c.Water[2] - c.Bg[2]) * lvl;
                double w = Math.Max(white * 0.7, foam);
                SceneKit.Put(ctx.Rgb, i, r + (c.Foam[0] - r) * w, g + (c.Foam[1] - g) * w, b + (c.Foam[2] - b) * w);
            }
        }
    }

    /// <summary>Liquid: the zone is a tank half full of glowing liquid that sloshes from side to side as if the laptop were being tilted.</summary>
    public class LiquidEffect : EffectBase
    {
        static readonly ParamSpec[] _params =
        {
            SceneKit.Color("#00d0ff"),
            ParamSpec.Color("surface", "Surface", "#c8fbff", "Color of the bright line along the surface.").InGroup("Colors").OnArea(),
            EffectSupport.Background("#02040c", "Color of the empty part of the tank."),
            EffectSupport.Speed(1.0, "How fast the liquid sloshes."),
            ParamSpec.Number("level", "Fill level", 0.5, 0.1, 0.9, 0.01, "", "How full the tank is.").InGroup("Shape"),
            ParamSpec.Number("slosh", "Slosh", 0.5, 0, 1, 0.01, "", "How far the liquid tips from side to side.").InGroup("Motion")
        };
        class Cfg : EffectConfig { public int[] Liquid, Surface, Bg; public double Speed, Level, Slosh; }
        public override string Id { get { return "liquid"; } }
        public override string Name { get { return "Liquid"; } }
        public override string Description { get { return "A tank of glowing liquid that sloshes from side to side, as if the laptop were being tilted to and fro."; } }
        public override ParamSpec[] Params { get { return _params; } }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg(); EffectParams p = ctx.Params;
                c.Liquid = p.Color("color", "#00d0ff"); c.Surface = p.Color("surface", "#c8fbff"); c.Bg = p.Color("bg", "#02040c");
                c.Speed = p.Num("speed", 1.0); c.Level = p.Num("level", 0.5); c.Slosh = EffectSupport.Clamp(p.Num("slosh", 0.5), 0, 1);
                c.Stamp(ctx); ctx.State.Extra = c;
            }
            double t = ctx.T * c.Speed;
            double tilt = c.Slosh * 0.55 * Math.Sin(t * 1.15) * (0.75 + 0.25 * Math.Sin(t * 0.31));
            bool flat = !ctx.Zone.Is2D;
            LedPoint[] leds = SceneKit.SceneLeds(ctx);   // a strip's LEDs by their place along it
            for (int i = 0; i < leds.Length; i++)
            {
                double x = leds[i].X;
                double level = c.Level + tilt * (x - 0.5) + 0.025 * Math.Sin(x * 9 + t * 3.1) * (0.3 + c.Slosh) + 0.015 * Math.Sin(x * 17 - t * 4.3);
                double lvl, line;
                if (flat) { lvl = ColorMath.Clamp01(level); line = 0; }                                    // one row: how full the column above it is shows as brightness
                else
                {
                    double depth = level - (1 - leds[i].Y);                                                 // above 0 = under the surface
                    lvl = ColorMath.Clamp01(depth * 9 + 0.5) * (0.55 + 0.45 * ColorMath.Clamp01(1 - depth * 1.2));
                    line = ColorMath.Clamp01(1 - Math.Abs(depth) * 9);
                }
                double r = c.Bg[0] + (c.Liquid[0] - c.Bg[0]) * lvl, g = c.Bg[1] + (c.Liquid[1] - c.Bg[1]) * lvl, b = c.Bg[2] + (c.Liquid[2] - c.Bg[2]) * lvl;
                SceneKit.Put(ctx.Rgb, i, r + (c.Surface[0] - r) * line * 0.8, g + (c.Surface[1] - g) * line * 0.8, b + (c.Surface[2] - b) * line * 0.8);
            }
        }
    }

    /// <summary>Melting: thick paint runs down from the top edge, column by column at its own pace, each run in the next color covering the last.</summary>
    public class MeltingEffect : EffectBase
    {
        static readonly string[] Palette = { "#ff2d95", "#ffd500", "#00e5ff", "#7a3cff" };   // the spec's default colors, and the fallback when a layer has none
        static readonly ParamSpec[] _params =
        {
            SceneKit.Colors(Palette),
            EffectSupport.Speed(1.0, "How fast the paint runs."),
            // the slider went to 52 - one light bar's LED count; it is a bound of the panel now (the ceiling
            // Render clamped to at first: EffectParams.WithDefaults keeps a layer's value in the range),
            // and Render keeps the columns within the LEDs of the zone
            ParamSpec.Number("columns", "Columns", 14, 4, MaxColumns, 1, "", "How many runs of paint there are side by side.").InGroup("Shape")
        };
        const int MaxColumns = 104;
        class Cfg : EffectConfig { public List<int[]> Colors; public double Speed, Columns; }
        public override string Id { get { return "melting"; } }
        public override string Name { get { return "Melting"; } }
        public override string Description { get { return "Thick paint runs down from the top, every column at its own pace, each run covering the last in the next color."; } }
        public override ParamSpec[] Params { get { return _params; } }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg(); EffectParams p = ctx.Params;
                c.Colors = EffectSupport.Take(p.Colors("colors", Palette), ParamSpec.MaxColors);
                c.Speed = p.Num("speed", 1.0); c.Columns = p.Num("columns", 14);
                // no more runs than the zone has LEDs: a run that no LED falls in is never seen. That gives
                // every run a LED of its own only on a strip: a matrix's LEDs stand in its columns, so on an 8 x 8 grid 8
                // of up to 64 runs have LEDs, and a keyboard's staggered keys fall in more of them but not in all (the
                // reference keyboard's 98 keys in 61 of 98 runs, counted from its package's key places). A single
                // light keeps the count: it shows the run it sits in, whose number the count sets, as it always did.
                if (ctx.Leds.Length > 1) c.Columns = Math.Min(c.Columns, ctx.Leds.Length);
                c.Stamp(ctx); ctx.State.Extra = c;
            }
            double t = ctx.T * c.Speed;
            int n = c.Colors.Count;
            bool flat = !ctx.Zone.Is2D;
            LedPoint[] leds = SceneKit.SceneLeds(ctx);   // a strip's LEDs by their place along it
            for (int i = 0; i < leds.Length; i++)
            {
                int col = (int)(leds[i].X * c.Columns); if (col >= (int)c.Columns) col = (int)c.Columns - 1; if (col < 0) col = 0;
                double run = t * (0.10 + 0.12 * SceneKit.Hash(col, 1)) + SceneKit.Hash(col, 2) * 5;          // how many runs this column has seen, and how far the current one is
                int k = (int)Math.Floor(run);
                double head = SceneKit.Fract(run) * 1.25 - 0.1, y = flat ? 0.5 : leds[i].Y;                  // the drip's head, from above the top edge to below the bottom one
                int[] over = c.Colors[((k % n) + n) % n], under = c.Colors[(((k - 1) % n) + n) % n];
                double cover = ColorMath.Clamp01((head - y) * 14 + 0.5);                                   // above the head: the new paint
                double bulb = ColorMath.Clamp01(1 - Math.Abs(head - 0.04 - y) * 9) * 0.35;                  // the head is a fat, glossy drop
                double r = under[0] + (over[0] - under[0]) * cover, g = under[1] + (over[1] - under[1]) * cover, b = under[2] + (over[2] - under[2]) * cover;
                SceneKit.Put(ctx.Rgb, i, r + (255 - r) * bulb, g + (255 - g) * bulb, b + (255 - b) * bulb);
            }
        }
    }
}
