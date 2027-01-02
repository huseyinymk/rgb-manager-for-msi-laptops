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
    /// <summary>
    /// Particles from every key press: sparks flying out in all directions, rain falling down from the key, or a
    /// single drop that falls from the key, faster and faster (every particle keeps its size: nothing splashes). Up to
    /// 48 particles live at once. State per particle: A = birth time, B = start x (square units), C = start y; the
    /// flight direction and speed derive from the particle's slot and a hash; its color is kept from its birth (Live).
    /// Tag = the particles thrown so far (the next one takes slot Tag mod 48).
    /// </summary>
    public class KeyBurstEffect : EffectBase, IInputEffect, IPerKeyEffect, IOverlayEffect, IKeepsStateOnEdit, IOverKeys
    {
        const int MaxParticles = 48;
        static readonly string[] DefaultColors = { "#ffb400", "#ff4000", "#ffffff" };
        static readonly string[] Styles = { "sparks", "rain", "drop" };
        static readonly string[] StyleLabels = { "Sparks in all directions", "Rain falling from the key", "One drop dripping down" };

        static readonly ParamSpec[] _params =
        {
            ParamSpec.Enum("style", "Style", "sparks", Styles, StyleLabels, "What a press throws off.").InGroup("Shape"),
            ParamSpec.Colors("colors", "Colors", DefaultColors, "Particle colors (picked at random).").InGroup("Colors"),
            EffectSupport.Background("#000000", "Color of the rest of the keyboard (black = transparent when stacked)."),
            ParamSpec.Number("count", "Particles per press", 6, 1, 12, 1, "", "How many particles a press creates (sparks / rain).").InGroup("Shape").When("style", "sparks", "rain"),
            ParamSpec.Number("speed", "Speed", 1.0, 0.2, 4, 0.05, "×", "How fast the particles travel.").InGroup("Motion"),
            ParamSpec.Number("life", "Life", 0.9, 0.2, 3, 0.05, "s", "How long a particle lives.").InGroup("Motion"),
            ParamSpec.Number("gravity", "Gravity", 1.0, 0, 3, 0.05, "×", "How strongly the particles are pulled down.").InGroup("Motion"),
            ParamSpec.Number("size", "Particle size", 0.7, 0.3, 2, 0.05, "keys", "Soft radius of a particle.").InGroup("Shape")
        };

        class Cfg : EffectConfig
        {
            public List<int[]> Colors; public int[] Bg; public int Style, Count; public double Speed, Life, Gravity, Size, Aspect;
            // per-frame particle scratch (position, envelope, alive list): filled once per frame, read per LED
            public readonly double[] Px = new double[MaxParticles], Py = new double[MaxParticles], Env = new double[MaxParticles];
            public readonly int[] Alive = new int[MaxParticles];
            public readonly double[] H1 = new double[MaxParticles], H2 = new double[MaxParticles], H3 = new double[MaxParticles];
        }

        /// <summary>
        /// What the layer keeps beside the parameter cache in EffectState.Extra: every particle's
        /// color, picked when it is thrown off. The particles' times and places are in A / B / C, and the compositor keeps
        /// the state through a parameter edit (IKeepsStateOnEdit): the particles in the air fly on - in their own colors,
        /// as a ring of Key ripple keeps its own - where every edit wiped them.
        /// </summary>
        sealed class Live
        {
            public Cfg Cfg;
            public readonly int[][] Col = NewCols();
            static int[][] NewCols() { var a = new int[MaxParticles][]; for (int i = 0; i < MaxParticles; i++) a[i] = new int[3]; return a; }
        }

        public override string Id { get { return "keyBurst"; } }
        public override string Name { get { return "Key burst"; } }
        public override string Category { get { return "Reactive"; } }
        public override string Description { get { return "Sparks, rain or a drop fly off every key you press."; } }
        public override ParamSpec[] Params { get { return _params; } }

        static double Hash(int i, int salt)
        {
            double v = Math.Sin(i * 12.9898 + salt * 78.233) * 43758.5453;
            return v - Math.Floor(v);
        }

        public override void Render(RenderContext ctx)
        {
            Live live = ctx.State.Extra as Live;
            if (live == null) { live = new Live(); ctx.State.Extra = live; }
            Cfg c = live.Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg();
                EffectParams p = ctx.Params;
                c.Style = Array.IndexOf(Styles, p.Enum("style", "sparks", Styles)); if (c.Style < 0) c.Style = 0;
                c.Colors = EffectSupport.Take(p.Colors("colors", DefaultColors), ParamSpec.MaxColors);
                c.Bg = p.Color("bg", "#000000");
                c.Count = p.Int("count", 6);
                c.Speed = p.Num("speed", 1.0);
                c.Life = p.Num("life", 0.9);
                c.Gravity = Math.Max(0, p.Num("gravity", 1.0));
                c.Size = p.Num("size", 0.7) * EffectSupport.KeyPitch(ctx.Zone) * 0.8;
                c.Aspect = EffectSupport.AspectX(ctx.Zone);
                for (int q = 0; q < MaxParticles; q++) { c.H1[q] = Hash(q, 1); c.H2[q] = Hash(q, 2); c.H3[q] = Hash(q, 3); }
                c.Stamp(ctx);
                live.Cfg = c;
            }
            EffectState st = ctx.State;
            LedPoint[] leds = ctx.Leds;
            byte[] rgb = ctx.Rgb;
            if (st.A == null || st.A.Length != MaxParticles)
            {
                st.A = new double[MaxParticles]; st.B = new double[MaxParticles]; st.C = new double[MaxParticles];
                for (int i = 0; i < MaxParticles; i++) st.A[i] = double.NegativeInfinity;
                st.Tag = 0;
            }
            double t = ctx.T;
            InputFrame input = ctx.Input;
            if (input != null)
            {
                int per = c.Style == 2 ? 1 : c.Count;
                for (int e = 0; e < input.Count; e++)
                {
                    if (!input.Down[e]) continue;
                    double hw = input.HalfW[e] > 0.05f ? input.HalfW[e] : 0.0;   // a wide key throws its particles from all along its length
                    for (int k = 0; k < per; k++)
                    {
                        int slot = st.Tag % MaxParticles; st.Tag++;
                        st.A[slot] = t - input.Age[e];
                        double x = input.X[e] + (hw > 0 ? (st.Rnd.NextDouble() * 2.0 - 1.0) * hw : 0.0);
                        st.B[slot] = x * c.Aspect; st.C[slot] = input.Y[e];   // the key's position (a LED-less key has one too)
                        int[] pick = c.Colors[(int)(c.H3[slot] * c.Colors.Count) % c.Colors.Count], mine = live.Col[slot];
                        mine[0] = pick[0]; mine[1] = pick[1]; mine[2] = pick[2];
                    }
                }
            }
            double invSize = 1.0 / c.Size;
            // particle positions once per frame (trig per particle, not per particle × LED)
            int alive = 0;
            for (int q = 0; q < MaxParticles; q++)
            {
                double age = t - st.A[q];
                if (age < 0 || age > c.Life) continue;
                double px, py;
                double h1 = c.H1[q], v = c.Speed * (0.5 + c.H2[q]) * 0.9;
                switch (c.Style)
                {
                    case 1:   // rain: falls from the key, slightly scattered sideways
                        px = st.B[q] + (h1 - 0.5) * 0.12 * c.Aspect * 0.3;
                        py = st.C[q] + age * v * (0.6 + c.Gravity);
                        break;
                    case 2:   // one drop: falls straight down from the key, faster and faster (the age squared)
                        px = st.B[q];
                        py = st.C[q] + age * age * v * (1.0 + c.Gravity) * 1.5;
                        break;
                    default:  // sparks: radial burst with gravity
                        {
                            double ang = h1 * Math.PI * 2;
                            px = st.B[q] + Math.Cos(ang) * age * v;
                            py = st.C[q] + Math.Sin(ang) * age * v + c.Gravity * age * age * 0.8;
                            break;
                        }
                }
                c.Px[alive] = px; c.Py[alive] = py; c.Env[alive] = 1.0 - age / c.Life;
                c.Alive[alive] = q;
                alive++;
            }
            if (alive == 0)
            {
                for (int i = 0; i < leds.Length; i++) ColorMath.Set(rgb, i * 3, c.Bg, 1.0);
                return;
            }
            for (int i = 0; i < leds.Length; i++)
            {
                // the bursts' light and how much of the LED it covers, laid over
                // the background (ColorMath.Light) as Fireworks lays its sparks: it was added to it, so on a light
                // background no burst showed and on a colored one a burst was brighter than its color; over black the same
                double r = 0, g = 0, b = 0, cover = 0;
                double lx = leds[i].X * c.Aspect, ly = leds[i].Y;
                for (int a = 0; a < alive; a++)
                {
                    double dx = lx - c.Px[a], dy = ly - c.Py[a];
                    double d = Math.Sqrt(dx * dx + dy * dy) * invSize;
                    if (d >= 1) continue;
                    double k = (1 - d) * c.Env[a];
                    int[] col = live.Col[c.Alive[a]];
                    r += col[0] * k; g += col[1] * k; b += col[2] * k; cover += k;
                }
                ColorMath.Light(rgb, i * 3, c.Bg, r, g, b, cover);
            }
        }
    }
}
