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
    // Typing. What the typing has built - the ice that has melted, a charge, a fire - stands through an edit of the
    // settings (IKeepsStateOnEdit): SceneEffect.Keep hands it from the old settings to the new ones.

    /// <summary>Key charge: a key that is held gathers light, more and more of it, and throws it out in a ring when it is let go.</summary>
    public class KeyChargeEffect : SceneEffect, IInputEffect, IPerKeyEffect, IOverlayEffect, IKeepsStateOnEdit, IOverKeys
    {
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Colors("colors", "Colors", new[] { "#0060ff", "#00ffd0", "#ffff60", "#ffffff" }, "Color of the charge from its beginning until it is full.").InGroup("Colors"),
            EffectSupport.Background("#000000", "Color of the rest of the keyboard (black = transparent when stacked)."),
            ParamSpec.Number("time", "Charging time", 1.5, 0.2, 10, 0.1, "s", "How long a key has to be held until it is fully charged.").InGroup("Motion"),
            ParamSpec.Number("reach", "Reach", 6, 1, 20, 0.5, "keys", "How far the ring of a full charge flies.").InGroup("Shape"),
            ParamSpec.Bool("tremble", "Trembles when full", true, "A fully charged key trembles until it is let go.").InGroup("Motion")
        };
        const int Slots = 16;
        sealed class Live { public int Next; public readonly double[] X = new double[Slots], Y = new double[Slots], Half = new double[Slots], Down = new double[Slots], Up = new double[Slots], Charge = new double[Slots]; public readonly int[] Led = new int[Slots]; }
        class Cfg : SceneConfig { public double Time, Reach; public bool Tremble; public Live Live; }
        public override string Id { get { return "keyCharge"; } }
        public override string Name { get { return "Key charge"; } }
        public override string Category { get { return "Reactive"; } }
        public override string Description { get { return "A key you hold gathers more and more light, and throws it out in a ring when you let it go."; } }
        public override ParamSpec[] Params { get { return _params; } }
        protected override SceneConfig New() { return new Cfg(); }
        const double Flight = 0.7;   // seconds a ring flies

        protected override void Start(RenderContext ctx, SceneConfig scene, EffectParams p)
        {
            var c = (Cfg)scene;
            c.Time = Num(p, "time"); c.Reach = Num(p, "reach") * EffectSupport.KeyPitch(ctx.Zone); c.Tremble = Flag(p, "tremble");
            c.Live = new Live();
            for (int k = 0; k < Slots; k++) c.Live.Down[k] = c.Live.Up[k] = double.NegativeInfinity;
        }

        protected override void Keep(SceneConfig scene, SceneConfig before) { ((Cfg)scene).Live = ((Cfg)before).Live; }

        protected override void Paint(RenderContext ctx, SceneConfig scene, LedPoint[] leds)
        {
            var c = (Cfg)scene;
            Live l = c.Live; InputFrame f = ctx.Input; double t = ctx.T, key = EffectSupport.KeyPitch(ctx.Zone);
            for (int e = 0; f != null && e < f.Count; e++)
            {
                double at = t - f.Age[e];
                if (f.Down[e])
                {
                    int k = l.Next++ % Slots;
                    l.X[k] = f.X[e]; l.Y[k] = f.Y[e]; l.Half[k] = f.HalfW[e]; l.Led[k] = f.Led[e]; l.Down[k] = at; l.Up[k] = double.PositiveInfinity;
                }
                else
                    for (int k = 0; k < Slots; k++) if (double.IsPositiveInfinity(l.Up[k]) && l.Led[k] == f.Led[e] && l.X[k] == f.X[e] && l.Y[k] == f.Y[e]) LetGo(c, k, at);
            }
            // a key whose release nobody told - the session was locked while it was down - is let go as soon as it is seen up
            for (int k = 0; k < Slots; k++)
                if (double.IsPositiveInfinity(l.Up[k]) && t - l.Down[k] > 0.1 && SeenUp(f, l.Led[k])) LetGo(c, k, t);
            for (int i = 0; i < leds.Length; i++)
            {
                double r = 0, g = 0, b = 0, w = 0;
                for (int k = 0; k < Slots; k++)
                {
                    bool held = double.IsPositiveInfinity(l.Up[k]); double since = held ? t - l.Down[k] : t - l.Up[k];
                    if (double.IsNaN(since) || !held && since > Flight) continue;
                    double charge = held ? ColorMath.Clamp01(since / c.Time) : l.Charge[k], lvl;
                    double dx = Math.Max(0, Math.Abs(leds[i].X - l.X[k]) - l.Half[k]) * c.Aspect, dy = leds[i].Y - l.Y[k];
                    double d = Math.Sqrt(dx * dx + dy * dy);
                    if (held)
                    {
                        double size = key * (0.7 + 1.7 * charge) * (c.Tremble && charge >= 1 ? 0.86 + 0.14 * Math.Sin(t * 47) : 1);
                        lvl = ColorMath.SmoothStep(1.25 - d / size) * (0.35 + 0.65 * charge);
                    }
                    else
                    {
                        double flown = since / Flight, ring = c.Reach * charge * ColorMath.SmoothStep(Math.Min(1, flown * 1.2)), left = 1 - flown * flown;
                        lvl = Math.Max(ColorMath.SmoothStep(1.35 - Math.Abs(d - ring) / (key * (0.8 + 0.8 * charge))) * left, ColorMath.SmoothStep(1.2 - d / (key * 0.9)) * left * (1 - charge)) * (0.35 + 0.65 * charge);
                    }
                    if (lvl <= 0) continue;
                    ColorMath.GradientClamped(c.Colors, charge, c.Rgb3, 0);
                    r += c.Rgb3[0] * lvl; g += c.Rgb3[1] * lvl; b += c.Rgb3[2] * lvl; w += lvl;
                }
                ColorMath.Light(ctx.Rgb, i * 3, c.Bg, r, g, b, w);
            }
        }

        /// <summary>
        /// Whether a key is seen to be up: its own state, or for a key without a LED (the space bar of a keyboard that has none
        /// under it) that no such key is down - an event does not say which of them it is. Such a key was not looked at:
        /// held while the session was locked, it stayed lit until sixteen more presses had taken its place.
        /// </summary>
        static bool SeenUp(InputFrame f, int led)
        {
            if (f == null) return false;
            if (led < 0) return f.VirtualHeld != null && Array.IndexOf(f.VirtualHeld, true) < 0;
            return f.Held != null && led < f.Held.Length && !f.Held[led];
        }

        static void LetGo(Cfg c, int k, double at) { c.Live.Charge[k] = ColorMath.Clamp01((at - c.Live.Down[k]) / c.Time); c.Live.Up[k] = at; }
    }

    /// <summary>Thin ice: the keyboard is frozen over; a pressed key melts a hole, whose rim cracks white, and the ice closes again.</summary>
    public class KeyIceEffect : SceneEffect, IInputEffect, IPerKeyEffect, IOverlayEffect, IKeepsStateOnEdit
    {
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Color("ice", "Ice color", "#60b8ff", "Color of the ice.").InGroup("Colors"),
            ParamSpec.Color("crack", "Crack color", "#ffffff", "Color of the rim of a hole.").InGroup("Colors"),
            EffectSupport.Background("#000814", "Color under the ice (black = the layers under it show through a hole)."),
            ParamSpec.Number("size", "Hole size", 1.8, 0.5, 6, 0.1, "keys", "How far around a pressed key the ice melts.").InGroup("Shape"),
            ParamSpec.Number("freeze", "Freezing time", 5, 0.5, 30, 0.5, "s", "How long it takes until a hole has frozen over again.").InGroup("Motion"),
            ParamSpec.Number("grain", "Crystals", 0.5, 0, 1, 0.01, "", "How uneven the ice is.").InGroup("Shape")
        };
        sealed class Live { public double[] Melt; }   // per LED: 0 = frozen, 1 = open water
        class Cfg : SceneConfig { public int[] Ice, Crack; public double Size, Freeze, Grain; public Live Live; }
        public override string Id { get { return "keyIce"; } }
        public override string Name { get { return "Thin ice"; } }
        public override string Category { get { return "Reactive"; } }
        public override string Description { get { return "The keyboard is frozen over: a key you press melts a hole that cracks at its rim and slowly freezes over again."; } }
        public override ParamSpec[] Params { get { return _params; } }
        protected override SceneConfig New() { return new Cfg(); }

        protected override void Start(RenderContext ctx, SceneConfig scene, EffectParams p)
        {
            var c = (Cfg)scene;
            c.Ice = Color(p, "ice"); c.Crack = Color(p, "crack"); c.Size = Num(p, "size") * EffectSupport.KeyPitch(ctx.Zone); c.Freeze = Num(p, "freeze"); c.Grain = Num(p, "grain");
            c.Live = new Live { Melt = new double[ctx.Leds.Length] };
        }

        protected override void Keep(SceneConfig scene, SceneConfig before) { Cfg c = (Cfg)scene, was = (Cfg)before; if (was.Live.Melt.Length == c.Live.Melt.Length) c.Live = was.Live; }

        protected override void Paint(RenderContext ctx, SceneConfig scene, LedPoint[] leds)
        {
            var c = (Cfg)scene;
            double[] melt = c.Live.Melt; InputFrame f = ctx.Input; double cool = ctx.Dt / c.Freeze, t = ctx.T;
            for (int i = 0; i < melt.Length; i++) melt[i] = Math.Max(0, melt[i] - cool);
            for (int e = 0; f != null && e < f.Count; e++) if (f.Down[e]) Melt(c, leds, f.X[e], f.Y[e], f.HalfW[e]);
            if (f != null && f.Held != null) for (int n = 0; n < leds.Length && n < f.Held.Length; n++) if (f.Held[n]) Melt(c, leds, leds[n].X, leds[n].Y, 0);   // it stays open while the key is down
            for (int i = 0; i < leds.Length; i++)
            {
                double u = leds[i].X * c.Aspect, v = leds[i].Y, open = ColorMath.SmoothStep((melt[i] - 0.35) / 0.35), rim = melt[i] > 0.02 ? ColorMath.SmoothStep(1 - Math.Abs(melt[i] - 0.36) / 0.2) : 0;
                double ice = 1 - c.Grain * (0.55 * SceneKit.Noise(u * 5.3, v * 5.3) + 0.15 * SceneKit.Noise(u * 11 + t * 0.15, v * 11)), water = 0.8 + 0.2 * Math.Sin(t * 2.6 + u * 5 + v * 7);
                SceneKit.Put(ctx.Rgb, i, Mix(c, 0, ice, water, open, rim), Mix(c, 1, ice, water, open, rim), Mix(c, 2, ice, water, open, rim));
            }
        }

        static void Melt(Cfg c, LedPoint[] leds, double x, double y, double half)
        {
            for (int i = 0; i < leds.Length; i++)
            {
                double dx = Math.Max(0, Math.Abs(leds[i].X - x) - half) * c.Aspect, dy = leds[i].Y - y, d = Math.Sqrt(dx * dx + dy * dy) / c.Size;
                if (d < 1.3) c.Live.Melt[i] = Math.Max(c.Live.Melt[i], Math.Min(1, (1.3 - d) * 1.5));
            }
        }

        static double Mix(Cfg c, int ch, double ice, double water, double open, double rim)
        {
            double solid = c.Ice[ch] * ice + (c.Crack[ch] - c.Ice[ch] * ice) * rim;
            return solid + (c.Bg[ch] * water - solid) * open;
        }
    }

    /// <summary>Wildfire: a pressed key catches fire; the fire leaps to the keys around it, burns them to ash, and the grass grows back.</summary>
    public class WildfireEffect : SceneEffect, IInputEffect, IPerKeyEffect, IKeepsStateOnEdit
    {
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Colors("colors", "Flame colors", new[] { "#fff0a0", "#ffa000", "#ff3000", "#600800" }, "Color of a burning key from the first flame to the last glow.").InGroup("Colors"),
            ParamSpec.Color("grass", "Grass color", "#0a3008", "Color of the keys that can burn.").InGroup("Colors"),
            EffectSupport.Background("#040203", "Color of the ash."),
            ParamSpec.Number("spread", "Spread", 0.5, 0, 1, 0.01, "", "How easily the fire leaps to the next key (0 = only the pressed key burns).").InGroup("Motion"),
            ParamSpec.Number("burn", "Burning time", 1.4, 0.3, 6, 0.1, "s", "How long a key burns.").InGroup("Motion"),
            ParamSpec.Number("regrow", "Growing back", 4, 0.5, 30, 0.5, "s", "How long it takes until burned keys are green again.").InGroup("Motion")
        };
        sealed class Live { public double[] Burn, Grown; public int[][] Near; public LedPoint[] Of; public double Due; }   // per LED: how much it still has to burn (1 .. 0), and how far it has grown back
        class Cfg : SceneConfig { public int[] Grass; public double Spread, Burn, Regrow; public Live Live; }
        public override string Id { get { return "wildfire"; } }
        public override string Name { get { return "Wildfire"; } }
        public override string Category { get { return "Reactive"; } }
        public override string Description { get { return "A key you press catches fire; the fire leaps to the keys around it, leaves ash, and the grass grows back."; } }
        public override ParamSpec[] Params { get { return _params; } }
        protected override SceneConfig New() { return new Cfg(); }
        const double Tick = 1 / 30.0;   // the fire leaps in steps of its own, so that it spreads as far at every frame rate

        protected override void Start(RenderContext ctx, SceneConfig scene, EffectParams p)
        {
            var c = (Cfg)scene;
            c.Grass = Color(p, "grass"); c.Spread = Num(p, "spread"); c.Burn = Num(p, "burn"); c.Regrow = Num(p, "regrow");
            LedPoint[] leds = ctx.Leds; double near = 1.45 * EffectSupport.KeyPitch(ctx.Zone);
            var l = c.Live = new Live { Burn = new double[leds.Length], Grown = new double[leds.Length], Near = new int[leds.Length][], Of = leds };
            var around = new System.Collections.Generic.List<int>();
            for (int i = 0; i < leds.Length; i++)
            {
                around.Clear(); l.Grown[i] = 1;
                for (int k = 0; k < leds.Length; k++)
                {
                    double dx = (leds[i].X - leds[k].X) * c.Aspect, dy = leds[i].Y - leds[k].Y;
                    if (k != i && dx * dx + dy * dy < near * near * 1.2) around.Add(k);
                }
                l.Near[i] = around.ToArray();
            }
        }

        protected override void Keep(SceneConfig scene, SceneConfig before) { Cfg c = (Cfg)scene, was = (Cfg)before; if (ReferenceEquals(was.Live.Of, c.Live.Of)) c.Live = was.Live; }

        protected override void Paint(RenderContext ctx, SceneConfig scene, LedPoint[] leds)
        {
            var c = (Cfg)scene;
            Live l = c.Live; InputFrame f = ctx.Input; Random rnd = ctx.State.Rnd;
            for (int e = 0; f != null && e < f.Count; e++)
            {
                if (!f.Down[e]) continue;
                if (f.Led[e] >= 0 && f.Led[e] < leds.Length) l.Burn[f.Led[e]] = Math.Max(l.Burn[f.Led[e]], 1);
                else
                    // a key without a light of its own sets the ones above it on fire
                    for (int i = 0; i < leds.Length; i++) if (Math.Abs(leds[i].X - f.X[e]) <= f.HalfW[e] && Math.Abs(leds[i].Y - f.Y[e]) < 1.3 * EffectSupport.KeyPitch(ctx.Zone)) l.Burn[i] = Math.Max(l.Burn[i], 1);
            }
            for (l.Due += SceneKit.Dt(ctx); l.Due >= Tick; l.Due -= Tick)
                for (int i = 0; i < leds.Length; i++)
                {
                    if (l.Burn[i] > 0)
                    {
                        // while it burns hottest it tries its neighbors: over its whole fire each of them once in a while
                        if (l.Burn[i] < 0.85 && l.Burn[i] > 0.35)
                            for (int n = 0; n < l.Near[i].Length; n++) { int k = l.Near[i][n]; if (l.Burn[k] <= 0 && l.Grown[k] > 0.75 && rnd.NextDouble() < c.Spread * Tick / (c.Burn * 0.5) * 0.7) l.Burn[k] = 1; }
                        l.Burn[i] -= Tick / c.Burn; l.Grown[i] = 0;
                        if (l.Burn[i] <= 0) l.Burn[i] = 0;
                    }
                    else if (l.Grown[i] < 1) l.Grown[i] = Math.Min(1, l.Grown[i] + Tick / c.Regrow);
                }
            for (int i = 0; i < leds.Length; i++)
            {
                double green = ColorMath.SmoothStep(l.Grown[i]) * (0.8 + 0.2 * SceneKit.Noise(leds[i].X * 9 + ctx.T * 0.4, leds[i].Y * 5)), r = c.Bg[0] + (c.Grass[0] - c.Bg[0]) * green, g = c.Bg[1] + (c.Grass[1] - c.Bg[1]) * green, b = c.Bg[2] + (c.Grass[2] - c.Bg[2]) * green;
                if (l.Burn[i] > 0)
                {
                    double lick = SceneKit.Noise(i * 3.7, ctx.T * 9), hot = ColorMath.Clamp01(1.15 - l.Burn[i] + (lick - 0.5) * 0.5), k = Math.Min(1, l.Burn[i] * 5) * (0.75 + 0.25 * lick);
                    ColorMath.GradientClamped(c.Colors, hot, c.Rgb3, 0);
                    r += (c.Rgb3[0] - r) * k; g += (c.Rgb3[1] - g) * k; b += (c.Rgb3[2] - b) * k;
                }
                SceneKit.Put(ctx.Rgb, i, r, g, b);
            }
        }
    }

    /// <summary>Shy swarm: a swarm of lights wanders over the keyboard and darts away from every key that is pressed.</summary>
    public class ShySwarmEffect : SceneEffect, IInputEffect, IPerKeyEffect, IOverlayEffect, IKeepsStateOnEdit, IOverKeys
    {
        static readonly ParamSpec[] _params =
        {
            SceneKit.Colors(new[] { "#40ffb0", "#40c0ff", "#c080ff" }),
            EffectSupport.Background("#000000", "Color of the rest of the keyboard (black = transparent when stacked)."),
            ParamSpec.Number("count", "Count", 14, 1, MostLights, 1, "", "How many of them there are at once.").InGroup("Shape"),
            ParamSpec.Number("fear", "Fear", 1, 0.2, 3, 0.1, "×", "How far they flee from a pressed key.").InGroup("Motion"),
            EffectSupport.Speed(1.0, "How fast they wander.")
        };
        const int MostLights = 40, Scares = 8;
        const double Fright = 0.6;   // seconds a pressed key frightens them
        sealed class Live { public bool Born; public int Next; public double Way; public readonly double[] X = new double[MostLights], Y = new double[MostLights], Vx = new double[MostLights], Vy = new double[MostLights], Seed = new double[MostLights], Alarm = new double[MostLights], Sx = new double[Scares], Sy = new double[Scares], Left = new double[Scares]; }
        class Cfg : SceneConfig { public int Count; public double Fear; public Live Live; }
        public override string Id { get { return "shySwarm"; } }
        public override string Name { get { return "Shy swarm"; } }
        public override string Category { get { return "Reactive"; } }
        public override string Description { get { return "A swarm of lights wanders over the keyboard and darts away from every key you press."; } }
        public override ParamSpec[] Params { get { return _params; } }
        protected override SceneConfig New() { return new Cfg(); }

        protected override void Start(RenderContext ctx, SceneConfig scene, EffectParams p) { var c = (Cfg)scene; c.Count = Int(p, "count"); c.Fear = Num(p, "fear"); c.Live = new Live(); }
        protected override void Keep(SceneConfig scene, SceneConfig before) { ((Cfg)scene).Live = ((Cfg)before).Live; }

        protected override void Paint(RenderContext ctx, SceneConfig scene, LedPoint[] leds)
        {
            var c = (Cfg)scene;
            Live l = c.Live; InputFrame f = ctx.Input; double key = EffectSupport.KeyPitch(ctx.Zone);
            if (!l.Born)
            {
                l.Born = true; Random rnd = ctx.State.Rnd;
                for (int k = 0; k < MostLights; k++) { l.X[k] = rnd.NextDouble() * c.Aspect; l.Y[k] = rnd.NextDouble(); l.Seed[k] = rnd.NextDouble() * 100; }
            }
            for (int e = 0; f != null && e < f.Count; e++) if (f.Down[e]) { int n = l.Next++ % Scares; l.Sx[n] = f.X[e] * c.Aspect; l.Sy[n] = f.Y[e]; l.Left[n] = Fright; }
            for (int i = 0; i < leds.Length; i++)
            {
                double r = 0, g = 0, b = 0, w = 0, u = leds[i].X * c.Aspect;
                for (int k = 0; k < c.Count; k++)
                {
                    double d = Math.Sqrt((u - l.X[k]) * (u - l.X[k]) + (leds[i].Y - l.Y[k]) * (leds[i].Y - l.Y[k])) / (key * 0.95);
                    if (d >= 1) continue;
                    double lvl = ColorMath.SmoothStep((1 - d) * 1.7) * (0.62 + 0.38 * l.Alarm[k]);   // a frightened one shines up
                    int[] col = c.Colors[k % c.Colors.Count];
                    r += col[0] * lvl; g += col[1] * lvl; b += col[2] * lvl; w += lvl;
                }
                ColorMath.Light(ctx.Rgb, i * 3, c.Bg, r, g, b, w);
            }
        }

        protected override void Move(RenderContext ctx, SceneConfig scene, double dt)
        {
            var c = (Cfg)scene; Live l = c.Live;
            if (!l.Born) return;
            l.Way += dt;
            for (int n = 0; n < Scares; n++) if (l.Left[n] > 0) l.Left[n] -= dt;
            for (int k = 0; k < MostLights; k++)
            {
                // each wanders along a way of its own, a little toward the middle of them all, and off the edges
                double a = 12.6 * SceneKit.Noise(l.Seed[k], l.Way * 0.35 * c.Speed), ax = Math.Cos(a) * 0.5, ay = Math.Sin(a) * 0.5, calm = 0.28 * c.Speed;
                if (l.X[k] < 0.12) ax += 1.5; if (l.X[k] > c.Aspect - 0.12) ax -= 1.5; if (l.Y[k] < 0.12) ay += 1.5; if (l.Y[k] > 0.88) ay -= 1.5;
                ax += (l.X[(k + 1) % c.Count] - l.X[k]) * 0.12; ay += (l.Y[(k + 1) % c.Count] - l.Y[k]) * 0.12;
                l.Alarm[k] = Math.Max(0, l.Alarm[k] - dt * 1.6);
                for (int n = 0; n < Scares; n++)
                {
                    if (l.Left[n] <= 0) continue;
                    double dx = l.X[k] - l.Sx[n], dy = l.Y[k] - l.Sy[n], d = Math.Sqrt(dx * dx + dy * dy) + 0.02, reach = 0.55 * c.Fear;
                    if (d > reach) continue;
                    double push = 22 * (1 - d / reach) * l.Left[n] / Fright;
                    ax += dx / d * push; ay += dy / d * push; l.Alarm[k] = 1;
                }
                l.Vx[k] += ax * dt; l.Vy[k] += ay * dt;
                double v = Math.Sqrt(l.Vx[k] * l.Vx[k] + l.Vy[k] * l.Vy[k]), most = calm + 2.2 * l.Alarm[k];
                if (v > most) { l.Vx[k] *= most / v; l.Vy[k] *= most / v; }
                l.X[k] = Math.Max(-0.05, Math.Min(c.Aspect + 0.05, l.X[k] + l.Vx[k] * dt)); l.Y[k] = Math.Max(-0.05, Math.Min(1.05, l.Y[k] + l.Vy[k] * dt));
            }
        }
    }

    /// <summary>Arrow wind: an arrow key - or W, A, S, D - sends a band of light from itself to the edge it points at.</summary>
    public class ArrowWindEffect : SceneEffect, IInputEffect, IPerKeyEffect, IOverlayEffect, IKeepsStateOnEdit, IOverKeys
    {
        static readonly string[] Keys = { "both", "arrows", "wasd" }, KeyLabels = { "The arrow keys and W A S D", "The arrow keys", "W A S D" };
        static readonly string[] Froms = { "key", "edge" }, FromLabels = { "The pressed key", "The edge behind it" };
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Colors("colors", "Colors", new[] { "#40c8ff", "#ffa030", "#ff3060", "#40ff80" }, "Colors upward, to the right, downward and to the left.").InGroup("Colors"),
            EffectSupport.Background("#000000", "Color of the rest of the keyboard (black = transparent when stacked)."),
            ParamSpec.Enum("keys", "Keys", "both", Keys, KeyLabels, "Which keys send the wind.").InGroup("Shape"),
            ParamSpec.Enum("from", "Starts at", "key", Froms, FromLabels, "Where a band sets out: at the key, or at the edge behind it.").InGroup("Shape"),
            ParamSpec.Number("width", "Band width", 1, 1, 18, 0.5, "keys", "How wide the band is, from a single row or column of keys to the whole keyboard.").InGroup("Shape"),
            ParamSpec.Number("trail", "Trail", 4, 0.5, 18, 0.5, "keys", "How long the tail is that the band draws after it.").InGroup("Shape"),
            ParamSpec.Number("pace", "Pace", 28, 4, 80, 1, "keys/s", "How fast the band runs.").InGroup("Motion"),
            ParamSpec.Bool("repeat", "Again while held", true, "A key that stays down sends one band after another.").InGroup("Motion")
        };
        const int Slots = 16;
        const double Again = 0.3;   // seconds between two bands of a key that stays down
        sealed class Live { public int Next; public readonly double[] X = new double[Slots], Y = new double[Slots], Born = new double[Slots]; public readonly int[] Way = new int[Slots]; public double[] Sent; }   // Sent: per LED, when its key sent its last band
        class Cfg : SceneConfig { public bool Arrows, Letters, FromEdge, Repeat; public double Width, Trail, Pace; public int[] WayOf; public Live Live; }
        public override string Id { get { return "arrowWind"; } }
        public override string Name { get { return "Arrow wind"; } }
        public override string Category { get { return "Reactive"; } }
        public override string Description { get { return "An arrow key sends a band of light from itself to the edge it points at; W, A, S and D can do the same."; } }
        public override ParamSpec[] Params { get { return _params; } }
        protected override SceneConfig New() { return new Cfg(); }

        protected override void Start(RenderContext ctx, SceneConfig scene, EffectParams p)
        {
            var c = (Cfg)scene;
            double key = EffectSupport.KeyPitch(ctx.Zone); string keys = Choice(p, "keys");
            c.Arrows = keys != "wasd"; c.Letters = keys != "arrows"; c.FromEdge = Choice(p, "from") == "edge"; c.Repeat = Flag(p, "repeat");
            c.Width = Num(p, "width") * key; c.Trail = Num(p, "trail") * key; c.Pace = Num(p, "pace") * key;
            c.WayOf = EffectSupport.KeyUsages(ctx);
            for (int i = 0; i < c.WayOf.Length; i++) c.WayOf[i] = WayOfKey(c, c.WayOf[i]);
            c.Live = new Live { Sent = new double[ctx.Leds.Length] };
            for (int k = 0; k < Slots; k++) c.Live.Born[k] = double.NegativeInfinity;
        }

        protected override void Keep(SceneConfig scene, SceneConfig before) { Cfg c = (Cfg)scene, was = (Cfg)before; if (was.Live.Sent.Length == c.Live.Sent.Length) c.Live = was.Live; }

        /// <summary>Which way a key's wind blows - 0 up, 1 right, 2 down, 3 left -, by its HID usage; -1: it sends none.</summary>
        static int WayOfKey(Cfg c, int usage)
        {
            if (c.Arrows) switch (usage) { case 0x52: return 0; case 0x4F: return 1; case 0x51: return 2; case 0x50: return 3; }
            if (c.Letters) switch (usage) { case 0x1A: return 0; case 0x07: return 1; case 0x16: return 2; case 0x04: return 3; }
            return -1;
        }

        protected override void Paint(RenderContext ctx, SceneConfig scene, LedPoint[] leds)
        {
            var c = (Cfg)scene;
            Live l = c.Live; InputFrame f = ctx.Input; double t = ctx.T, key = EffectSupport.KeyPitch(ctx.Zone);
            for (int e = 0; f != null && e < f.Count; e++) if (f.Down[e] && f.Led[e] >= 0 && f.Led[e] < l.Sent.Length && c.WayOf[f.Led[e]] >= 0) Send(c, leds, f.Led[e], t - f.Age[e]);
            if (c.Repeat && f != null && f.Held != null)
                for (int i = 0; i < l.Sent.Length && i < f.Held.Length; i++) if (f.Held[i] && c.WayOf[i] >= 0 && t - l.Sent[i] >= Again) Send(c, leds, i, t);
            for (int i = 0; i < leds.Length; i++)
            {
                double r = 0, g = 0, b = 0, w = 0;
                for (int k = 0; k < Slots; k++)
                {
                    double age = t - l.Born[k];
                    if (age < 0 || age > 30 / c.Pace) continue;
                    int way = l.Way[k]; bool upright = way == 0 || way == 2;
                    double dx = (leds[i].X - l.X[k]) * c.Aspect, dy = leds[i].Y - l.Y[k], along = way == 0 ? -dy : way == 1 ? dx : way == 2 ? dy : -dx, off = Math.Abs(upright ? dx : dy);
                    double start = c.FromEdge ? -(way == 0 ? 1 - l.Y[k] : way == 1 ? l.X[k] * c.Aspect : way == 2 ? l.Y[k] : (1 - l.X[k]) * c.Aspect) - key : -0.5 * key;
                    if (along < start) continue;
                    double behind = start + age * c.Pace - along;   // how far the head of the band is past this LED
                    if (behind < -0.4 * key || behind > c.Trail) continue;
                    double lvl = (behind < 0 ? 1 + behind / (0.4 * key) : 1 - behind / c.Trail) * ColorMath.SmoothStep((c.Width / 2 + 0.3 * key - off) / (0.45 * key));
                    if (lvl <= 0) continue;
                    int[] col = c.Colors[way % c.Colors.Count];
                    r += col[0] * lvl; g += col[1] * lvl; b += col[2] * lvl; w += lvl;
                }
                ColorMath.Light(ctx.Rgb, i * 3, c.Bg, r, g, b, w);
            }
        }

        static void Send(Cfg c, LedPoint[] leds, int led, double at)
        {
            Live l = c.Live; int k = l.Next++ % Slots;
            l.X[k] = leds[led].X; l.Y[k] = leds[led].Y; l.Way[k] = c.WayOf[led]; l.Born[k] = at; l.Sent[led] = at;
        }
    }
}
