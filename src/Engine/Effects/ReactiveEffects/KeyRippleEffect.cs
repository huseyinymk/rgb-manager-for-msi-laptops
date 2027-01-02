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
    /// A ring spreads out from every key you press and fades as it grows — the reactive effect one step up: it
    /// is not the pressed key that lights, it is the wave leaving it. Up to 24 rings live at once (oldest
    /// recycled); on a black background it stacks on top of any other layer (overlay, additive).
    /// State per ring: A = birth time, B = centre x, C = centre y (physically square units); Tag = the rings born so far
    /// (a new ring takes slot Tag mod 24, and in "Colors in turn" the list's color Tag mod its length); Extra = a Live
    /// object with each ring's color (resolved once when the ring is born, nothing per LED) and half-width, beside the
    /// parameter cache.
    /// </summary>
    public class KeyRippleEffect : EffectBase, IInputEffect, IPerKeyEffect, IOverlayEffect, IKeepsStateOnEdit, IOverKeys
    {
        const int MaxRings = 24;
        /// <summary>
        /// Seconds the pressed key itself goes on glowing with "Flash the key". It was 0.15, as long as the new
        /// ring takes to leave the key: the switch changed nothing.
        /// </summary>
        const double KeyFlash = 0.45;
        static readonly string[] DefaultColors = { "#00e0ff", "#ff2fd0", "#ffd000" };
        static readonly string[] ColorModes = { "list", "random", "position" };
        // "by key position" spreads the list's colors along the keyboard (PickColor: the hue circle
        // only for a list of one color) - it said "Rainbow", which Key glow's and Reactive typing's are
        static readonly string[] ColorModeLabels = { "Colors in turn", "Random from the list", "Colors by key position" };

        static readonly ParamSpec[] _params =
        {
            ParamSpec.Colors("colors", "Ring colors", DefaultColors, "Colors of the rings.").InGroup("Colors"),
            // "as a loop": the list's colors go round as the hue circle of a single color does
            // (PickColor), so the right edge runs back into the first color - the look an earlier change kept
            ParamSpec.Enum("colorMode", "Color choice", "list", ColorModes, ColorModeLabels, "How a new ring picks its color.").InGroup("Colors"),
            EffectSupport.Background("#000000", "Color under the rings (black = transparent when stacked on another layer)."),
            // Render grows a ring 0.9 of the zone's height a second at speed 1: about five key units on
            // a laptop keyboard (the reference one's 5.6 high) - it said "across the keyboard in about a second", a third of it
            ParamSpec.Number("speed", "Spread speed", 1.0, 0.2, 4, 0.05, "×", "How fast a ring grows.").InGroup("Motion"),
            ParamSpec.Number("life", "Ring life", 1.2, 0.3, 4, 0.05, "s", "How long a ring stays visible while it fades.").InGroup("Motion"),
            ParamSpec.Number("width", "Ring width", 0.8, 0.3, 3, 0.05, "keys", "Thickness of the ring.").InGroup("Shape"),
            ParamSpec.Number("maxRadius", "Reach", 6, 1, 20, 0.5, "keys", "How far a ring travels before it is gone.").InGroup("Shape"),
            ParamSpec.Bool("keyFlash", "Flash the key", true, "Light the pressed key itself for a moment as well.").InGroup("Shape")
        };

        class Cfg : EffectConfig
        {
            public List<int[]> Colors; public int[] Bg; public double Speed, Life, Width, Reach, Aspect, HalfKey; public bool Flash; public int Mode;
            public readonly byte[] Tmp = new byte[3];
        }

        /// <summary>
        /// What the layer keeps between frames in EffectState.Extra: the parameter cache and, beside it,
        /// the LIVE data of the rings - set when a ring is born, needed until it has faded. The rings' colors and
        /// widths used to sit in the Cfg itself, and a Cfg is rebuilt whenever the parameters are handed over anew
        /// (EffectConfig: a new version or a new dictionary) while the ring times in A/B/C go on: every running ring
        /// turned black and a wide key's ring shrank to a point. Here only the Cfg is replaced; running rings keep
        /// what they were born with, new rings take the new settings. The compositor keeps the state through an edit
        /// (IKeepsStateOnEdit).
        /// </summary>
        sealed class Live
        {
            public Cfg Cfg;   // the parameter cache (derived settings only)
            public readonly int[][] RingCol = NewRingCols();
            public readonly double[] RingHalfW = new double[MaxRings];   // half-width of the pressed key (aspect units): a wide key rings along its length
            static int[][] NewRingCols() { var a = new int[MaxRings][]; for (int i = 0; i < MaxRings; i++) a[i] = new int[3]; return a; }
        }

        public override string Id { get { return "keyRipple"; } }
        public override string Name { get { return "Key ripple"; } }
        public override string Category { get { return "Reactive"; } }
        public override string Description { get { return "Every key you press sends a ring rippling outwards across the keyboard."; } }
        public override ParamSpec[] Params { get { return _params; } }

        public override void Render(RenderContext ctx)
        {
            // the live ring data outlasts a rebuilt parameter cache (Live)
            Live live = ctx.State.Extra as Live;
            if (live == null) { live = new Live(); ctx.State.Extra = live; }
            Cfg c = live.Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg();
                EffectParams p = ctx.Params;
                c.Colors = EffectSupport.Take(p.Colors("colors", DefaultColors), ParamSpec.MaxColors);
                c.Bg = p.Color("bg", "#000000");
                c.Speed = p.Num("speed", 1.0);
                c.Life = p.Num("life", 1.2);
                c.Width = p.Num("width", 0.8) * EffectSupport.KeyPitch(ctx.Zone);
                c.Reach = p.Num("maxRadius", 6) * EffectSupport.KeyPitch(ctx.Zone);
                c.Flash = p.Bool("keyFlash", true);
                c.Mode = Array.IndexOf(ColorModes, p.Enum("colorMode", "list", ColorModes)); if (c.Mode < 0) c.Mode = 0;
                c.Aspect = EffectSupport.AspectX(ctx.Zone);
                c.HalfKey = 0.5 * EffectSupport.KeyPitch(ctx.Zone);
                c.Stamp(ctx);
                live.Cfg = c;
            }
            EffectState st = ctx.State;
            LedPoint[] leds = ctx.Leds;
            byte[] rgb = ctx.Rgb;
            if (st.A == null || st.A.Length != MaxRings)
            {
                st.A = new double[MaxRings]; st.B = new double[MaxRings]; st.C = new double[MaxRings];
                for (int i = 0; i < MaxRings; i++) st.A[i] = double.NegativeInfinity;
                st.Tag = 0;
            }
            double t = ctx.T;
            InputFrame input = ctx.Input;
            if (input != null)
            {
                for (int e = 0; e < input.Count; e++)
                {
                    if (!input.Down[e]) continue;
                    // the event carries the key's position, so a LED-less key ripples too (e.g. the reference
                    // keyboard's space bar)
                    int slot = st.Tag % MaxRings; st.Tag++;
                    st.A[slot] = t - input.Age[e];
                    st.B[slot] = input.X[e] * c.Aspect;
                    st.C[slot] = input.Y[e];
                    // a normal key rings from its centre; a wide key (a space bar, a Shift) from its whole length (a
                    // stadium shape)
                    live.RingHalfW[slot] = input.HalfW[e] > 0.05f ? input.HalfW[e] * c.Aspect : 0.0;
                    PickColor(c, live, st, slot, input.X[e]);
                }
            }
            double grow = c.Speed * 0.9;   // zone heights per second (square units)
            for (int i = 0; i < leds.Length; i++)
            {
                // the rings' light and how much of the LED it covers, laid over
                // the background (ColorMath.Light) as Fireworks lays its sparks: it was added to it, so on a light
                // background no ring showed and on a colored one a ring was brighter than its color; over black the same
                double r = 0, g = 0, b = 0, cover = 0;
                double lx = leds[i].X * c.Aspect, ly = leds[i].Y;
                for (int w = 0; w < MaxRings; w++)
                {
                    double age = t - st.A[w];
                    if (age < 0 || age > c.Life) continue;
                    double radius = age * grow;
                    if (radius > c.Reach + c.Width) continue;
                    double dist = InputFrame.SegmentDistance(lx, ly, st.B[w], st.C[w], live.RingHalfW[w]);
                    double k = Math.Max(0, 1.0 - Math.Abs(dist - radius) / c.Width);
                    if (c.Flash && dist < c.HalfKey && age < KeyFlash) k = Math.Max(k, 1.0 - age / KeyFlash);
                    if (k <= 0) continue;
                    k *= 1.0 - age / c.Life;
                    int[] col = live.RingCol[w];
                    r += col[0] * k; g += col[1] * k; b += col[2] * k; cover += k;
                }
                ColorMath.Light(rgb, i * 3, c.Bg, r, g, b, cover);
            }
        }

        /// <summary>Resolves the color of a new ring into the slot's color buffer (no allocation per LED later).</summary>
        static void PickColor(Cfg c, Live live, EffectState st, int slot, double x01)
        {
            int[] dst = live.RingCol[slot];
            int cc = c.Colors.Count;
            int[] src;
            switch (c.Mode)
            {
                case 1: src = c.Colors[st.Rnd.Next(cc)]; break;
                case 2:
                    if (cc >= 2) ColorMath.Gradient(c.Colors, x01, c.Tmp, 0);
                    else ColorMath.HsvToRgb(x01 * 360.0, 1, 1, c.Tmp, 0);
                    dst[0] = c.Tmp[0]; dst[1] = c.Tmp[1]; dst[2] = c.Tmp[2];
                    return;
                default: src = c.Colors[(st.Tag - 1) % cc]; break;
            }
            dst[0] = src[0]; dst[1] = src[1]; dst[2] = src[2];
        }
    }
}
