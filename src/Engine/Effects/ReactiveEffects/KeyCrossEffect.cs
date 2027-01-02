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
    /// A press lights the whole row and the whole column of the key for a moment, like cross-hairs snapping to
    /// it, then both fade. State per flash: A = birth time, B = column x, C = row y; Tag = the presses so far (a new
    /// flash takes slot Tag mod 16 and color Tag mod the list); Extra = a Live object with each flash's color and key
    /// half-width, beside the parameter cache.
    /// </summary>
    public class KeyCrossEffect : EffectBase, IInputEffect, IPerKeyEffect, IOverlayEffect, IKeepsStateOnEdit
    {
        const int MaxFlashes = 16;
        static readonly string[] DefaultColors = { "#ff3c00", "#00c8ff" };

        static readonly ParamSpec[] _params =
        {
            ParamSpec.Colors("colors", "Colors", DefaultColors, "Colors the flashes take in turn.").InGroup("Colors"),
            EffectSupport.Background("#000000", "Color of the rest of the keyboard (black = transparent when stacked)."),
            ParamSpec.Number("fade", "Fade-out time", 0.5, 0.1, 3, 0.05, "s", "How long the cross stays visible.").InGroup("Motion"),   // (a fade away, as Key glow's)
            ParamSpec.Number("width", "Line width", 0.9, 0.3, 3, 0.05, "keys", "Thickness of the row and column lines.").InGroup("Shape"),
            ParamSpec.Bool("rows", "Light the row", true, "Light the key's row.").InGroup("Shape"),
            ParamSpec.Bool("columns", "Light the column", true, "Light the key's column.").InGroup("Shape"),
            ParamSpec.Bool("outward", "Run outwards", true, "The lines grow out of the key instead of appearing at once.").InGroup("Motion")
        };

        class Cfg : EffectConfig
        {
            public List<int[]> Colors; public int[] Bg; public double Fade, WidthX, WidthY; public bool Rows, Cols, Outward;
        }

        /// <summary>
        /// What the layer keeps between frames in EffectState.Extra: the parameter cache and, beside it,
        /// the LIVE data of the flashes. The key's half-width used to sit in the Cfg itself, and a Cfg is rebuilt
        /// whenever the parameters are handed over anew (EffectConfig: a new version or a new dictionary) while the
        /// flash times in A/B/C go on: a wide key's running flash narrowed to a single column. Here only the Cfg is
        /// replaced; running flashes keep what they were born with, new ones take the new settings. The color is
        /// resolved at the press as well, so an edited color list does not recolor a flash half-way through. The
        /// compositor keeps the state through an edit (IKeepsStateOnEdit).
        /// </summary>
        sealed class Live
        {
            public Cfg Cfg;   // the parameter cache (derived settings only)
            public readonly double[] HalfW = new double[MaxFlashes];   // half-width of the pressed key: the column band spans a wide key
            public readonly int[][] Col = NewCols();                   // the flash's color, resolved at the press
            static int[][] NewCols() { var a = new int[MaxFlashes][]; for (int i = 0; i < MaxFlashes; i++) a[i] = new int[3]; return a; }
        }

        public override string Id { get { return "keyCross"; } }
        public override string Name { get { return "Key cross"; } }
        public override string Category { get { return "Reactive"; } }
        public override string Description { get { return "A pressed key lights up its whole row and column for a moment."; } }
        public override ParamSpec[] Params { get { return _params; } }

        public override void Render(RenderContext ctx)
        {
            // the live flash data outlasts a rebuilt parameter cache (Live)
            Live live = ctx.State.Extra as Live;
            if (live == null) { live = new Live(); ctx.State.Extra = live; }
            Cfg c = live.Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg();
                EffectParams p = ctx.Params;
                c.Colors = EffectSupport.Take(p.Colors("colors", DefaultColors), ParamSpec.MaxColors);
                c.Bg = p.Color("bg", "#000000");
                c.Fade = p.Num("fade", 0.5);
                double w = p.Num("width", 0.9);
                c.WidthY = w * EffectSupport.KeyPitch(ctx.Zone) * 0.55;
                c.WidthX = c.WidthY / EffectSupport.AspectX(ctx.Zone);
                c.Rows = p.Bool("rows", true); c.Cols = p.Bool("columns", true); c.Outward = p.Bool("outward", true);
                c.Stamp(ctx);
                live.Cfg = c;
            }
            EffectState st = ctx.State;
            LedPoint[] leds = ctx.Leds;
            byte[] rgb = ctx.Rgb;
            if (st.A == null || st.A.Length != MaxFlashes)
            {
                st.A = new double[MaxFlashes]; st.B = new double[MaxFlashes]; st.C = new double[MaxFlashes];
                for (int i = 0; i < MaxFlashes; i++) st.A[i] = double.NegativeInfinity;
                st.Tag = 0;
            }
            double t = ctx.T;
            InputFrame input = ctx.Input;
            int cc = c.Colors.Count;
            if (input != null)
            {
                for (int e = 0; e < input.Count; e++)
                {
                    if (!input.Down[e]) continue;
                    int slot = st.Tag % MaxFlashes;
                    // the press count picks the color, as the colors are "taken in turn": picked by the
                    // slot (slot % count), a list whose length does not divide the 16 slots gave two presses in a row
                    // the same color at every wrap (3 colors: presses 16 and 17). Unchanged for 1, 2, 4, 8 or 16 colors.
                    int[] src = c.Colors[st.Tag % cc];
                    st.Tag++;
                    st.A[slot] = t - input.Age[e];
                    st.B[slot] = input.X[e]; st.C[slot] = input.Y[e];   // the key's position (a LED-less key has one too)
                    live.HalfW[slot] = input.HalfW[e] > 0.05f ? input.HalfW[e] : 0.0;
                    int[] dst = live.Col[slot];
                    dst[0] = src[0]; dst[1] = src[1]; dst[2] = src[2];
                }
            }
            double halfX = EffectSupport.HalfKey(ctx.Zone, false), halfY = EffectSupport.HalfKey(ctx.Zone, true);
            for (int i = 0; i < leds.Length; i++)
            {
                // the lines' light and how much of the LED it covers, laid over
                // the background (ColorMath.Light) as Fireworks lays its sparks: it was added to it, so on a light
                // background no line showed and on a colored one a line was brighter than its color; over black the same
                double r = 0, g = 0, b = 0, cover = 0;
                LedPoint led = leds[i];
                double lx = led.X, ly = led.Y;
                for (int f = 0; f < MaxFlashes; f++)
                {
                    double age = t - st.A[f];
                    if (age < 0 || age > c.Fade) continue;
                    double env = 1.0 - age / c.Fade;
                    // dx counts from the key's edges: a wide key's column band covers everything above and below it.
                    // And from the nearest letter-wide part of the key it falls on: the column of a key under one end of the
                    // Backspace key lights it. (Its edges would not do here: the column of the 5 touches the edges of the 4 and the 6)
                    double side = lx < st.B[f] ? led.Right : led.Left, end = ly < st.C[f] ? led.Bottom : led.Top;
                    double dx = Math.Abs(lx - st.B[f]) - Math.Max(0, side - halfX) - live.HalfW[f], dy = Math.Abs(ly - st.C[f]) - Math.Max(0, end - halfY);
                    if (dx < 0) dx = 0;
                    if (dy < 0) dy = 0;
                    double reach = c.Outward ? age / (c.Fade * 0.45) : 10;   // how far the lines have grown
                    double k = 0;
                    if (c.Rows && dy < c.WidthY && dx < reach) k = Math.Max(k, 1.0 - dy / c.WidthY);
                    if (c.Cols && dx < c.WidthX && dy < reach) k = Math.Max(k, 1.0 - dx / c.WidthX);
                    if (k <= 0) continue;
                    k *= env;
                    int[] col = live.Col[f];
                    r += col[0] * k; g += col[1] * k; b += col[2] * k; cover += k;
                }
                ColorMath.Light(rgb, i * 3, c.Bg, r, g, b, cover);
            }
        }
    }
}
