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
    /// The classic reactive glow, done in software so it can stack on any animation: a pressed key lights up in
    /// the press color and fades back (or stays lit while held), with a soft spill onto its neighbours if wanted.
    /// State per LED: A = glow level; Tag = the presses that took a color of the list in turn ("Colors in turn");
    /// Extra = a Live object with the press color of every LED (resolved at the press, nothing allocated per frame) and
    /// the LEDs a pressed LED-less wide key lights (e.g. the reference keyboard's space bar), beside the parameter cache.
    /// </summary>
    public class KeyGlowEffect : EffectBase, IInputEffect, IPerKeyEffect, IOverlayEffect, IKeepsStateOnEdit
    {
        static readonly string[] DefaultColors = { "#ffffff" };
        static readonly string[] ColorModes = { "list", "random", "position" };
        static readonly string[] ColorModeLabels = { "Colors in turn", "Random from the list", "Rainbow by key position" };

        static readonly ParamSpec[] _params =
        {
            ParamSpec.Colors("colors", "Press colors", DefaultColors, "Color a pressed key lights in.").InGroup("Colors").When("colorMode", "list", "random"),
            ParamSpec.Enum("colorMode", "Color choice", "list", ColorModes, ColorModeLabels, "How a press picks its color.").InGroup("Colors"),
            EffectSupport.Background("#000000", "Color of the keys at rest (black = transparent when stacked on another layer)."),
            // "Fade-out time": a fade away, where Breathing's, Color cycle's and Wave's "Fade time" is a
            // fade from one color to another (one key, one translation: "Geçiş süresi")
            ParamSpec.Number("fade", "Fade-out time", 0.8, 0.1, 5, 0.05, "s", "How long a key takes to fade back after the press.").InGroup("Motion"),
            ParamSpec.Bool("hold", "Stay lit while held", true, "A key keeps its color as long as it is held down.").InGroup("Motion"),
            ParamSpec.Number("spill", "Spill", 0.0, 0, 1, 0.05, "", "How much of the glow spills onto the neighboring keys.").InGroup("Shape")
        };

        class Cfg : EffectConfig
        {
            public List<int[]> Colors; public int[] Bg; public double Fade, Spill, Aspect, Pitch, Reach; public bool Hold; public int Mode;
            public readonly byte[] Tmp = new byte[3];
        }

        /// <summary>
        /// What the layer keeps between frames in EffectState.Extra: the parameter cache and, beside it,
        /// the LIVE data of the presses. The press colors and a LED-less key's neighbours used to sit in the Cfg
        /// itself, and a Cfg is rebuilt whenever the parameters are handed over anew (EffectConfig: a new version or
        /// a new dictionary) while the glow levels in A go on: every glowing key switched to the first color, and a
        /// held LED-less key stopped holding its neighbours lit. Here only the Cfg is replaced; a glowing key keeps the
        /// color its press gave it, new presses take the new settings. The compositor keeps the state through an edit
        /// (IKeepsStateOnEdit).
        /// </summary>
        sealed class Live
        {
            public Cfg Cfg;         // the parameter cache (derived settings only)
            public byte[] LedCol;   // press color per LED (r, g, b)
            public readonly List<int> VNeigh = new List<int>();   // LEDs around the last pressed LED-less wide key: they glow in its place
        }

        public override string Id { get { return "keyGlow"; } }
        public override string Name { get { return "Key glow"; } }
        public override string Category { get { return "Reactive"; } }
        public override string Description { get { return "Pressed keys light up and fade back; stacks on top of any other animation."; } }
        public override ParamSpec[] Params { get { return _params; } }

        /// <summary>
        /// The color one press takes, picked once for the press: the list's next color in "Colors in
        /// turn" (Tag goes up by one), one of the list at random, or null for "Rainbow by key position" - each LED its own
        /// (Light). A LED-less wide key lights several LEDs in its place, and each of them picked a color of its own: the
        /// reference keyboard's space bar lit C, V, B, N, M, Alt and AltGr in three colors of a three-color list and moved
        /// the turn on by seven presses.
        /// </summary>
        static int[] PressColor(Cfg c, EffectState st)
        {
            int cc = c.Colors.Count;
            switch (c.Mode)
            {
                case 1: return c.Colors[st.Rnd.Next(cc)];
                case 2: return null;
                default: { int[] src = c.Colors[st.Tag % cc]; st.Tag++; return src; }
            }
        }

        /// <summary>Lights one LED at full glow in the press's color (PressColor) - by the LED's position when that is null.</summary>
        static void Light(Cfg c, Live live, EffectState st, LedPoint[] leds, int li, int[] src)
        {
            st.A[li] = 1.0;
            byte[] lc = live.LedCol;
            if (src == null)
            {
                ColorMath.HsvToRgb(leds[li].X * 360.0, 1, 1, c.Tmp, 0);
                lc[li * 3] = c.Tmp[0]; lc[li * 3 + 1] = c.Tmp[1]; lc[li * 3 + 2] = c.Tmp[2];
                return;
            }
            lc[li * 3] = (byte)src[0]; lc[li * 3 + 1] = (byte)src[1]; lc[li * 3 + 2] = (byte)src[2];
        }

        public override void Render(RenderContext ctx)
        {
            LedPoint[] leds = ctx.Leds;
            int n = leds.Length;
            EffectState st = ctx.State;
            // the press colors outlast a rebuilt parameter cache (Live)
            Live live = st.Extra as Live;
            if (live == null) { live = new Live(); st.Extra = live; }
            Cfg c = live.Cfg;
            bool reseed = false;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg();
                EffectParams p = ctx.Params;
                c.Colors = EffectSupport.Take(p.Colors("colors", DefaultColors), ParamSpec.MaxColors);
                c.Bg = p.Color("bg", "#000000");
                c.Fade = p.Num("fade", 0.8);
                c.Hold = p.Bool("hold", true);
                c.Spill = EffectSupport.Clamp(p.Num("spill", 0), 0, 1);
                c.Mode = Array.IndexOf(ColorModes, p.Enum("colorMode", "list", ColorModes)); if (c.Mode < 0) c.Mode = 0;
                c.Aspect = EffectSupport.AspectX(ctx.Zone);
                c.Pitch = EffectSupport.KeyPitch(ctx.Zone);
                // a LED-less wide key's neighbours: a key unit to its ends (the reference
                // keyboard's space bar: Alt, AltGr) and a whole row up (C…M) - EffectSupport.RowPitch. It was the key
                // unit both ways, a row only while rows are 1 high: on a keyboard whose rows are further apart than its
                // keys are wide, the row above the space bar was out of reach and only Alt and AltGr glowed in its place
                c.Reach = Math.Max(c.Pitch, EffectSupport.RowPitch(ctx.Zone)) * 1.03;
                c.Stamp(ctx);
                live.Cfg = c;
                reseed = true;
            }
            byte[] rgb = ctx.Rgb;
            if (st.A == null || st.A.Length != n) st.A = new double[n];
            if (live.LedCol == null || live.LedCol.Length != n * 3)
            {
                // follows the LED set it colors, as A does (made with the parameters, it kept its old size
                // when a host handed over other LEDs with the same parameters); the neighbour list holds indices into
                // the old set, so it goes too
                live.LedCol = new byte[n * 3];
                live.VNeigh.Clear();
                reseed = true;
            }
            if (reseed)
            {
                // Keys at rest at this moment take the first color - after a parameter change the NEW first color -,
                // so a key that later lights without a press of its own (held since before the layer began) has one. A
                // key glowing now keeps its color, a key held since before the layer began included. On
                // the first frame every key is at rest: all take the first.
                int[] first = c.Colors[0];
                byte[] lc0 = live.LedCol;
                for (int i = 0; i < n; i++)
                    if (st.A[i] <= 0) { lc0[i * 3] = (byte)first[0]; lc0[i * 3 + 1] = (byte)first[1]; lc0[i * 3 + 2] = (byte)first[2]; }
            }
            InputFrame input = ctx.Input;
            if (input != null)
            {
                for (int e = 0; e < input.Count; e++)
                {
                    if (!input.Down[e]) continue;
                    int li = input.Led[e];
                    if (li < 0)
                    {
                        // a LED-less wide key (such as a space bar): the keys along its edges glow in its place - on
                        // the reference keyboard Alt, C…M and AltGr (X…M in an earlier drawing: the real keyboard's
                        // bar starts under C) -, all of them in the one color of this press
                        if (input.HalfW[e] <= 0.05f) continue;
                        live.VNeigh.Clear();
                        double cx = input.X[e] * c.Aspect, hw = input.HalfW[e] * c.Aspect;
                        for (int i = 0; i < n; i++)
                            if (InputFrame.SegmentDistance(leds[i].X * c.Aspect, leds[i].Y, cx, input.Y[e], hw) <= c.Reach) live.VNeigh.Add(i);
                        int[] wide = PressColor(c, st);
                        for (int q = 0; q < live.VNeigh.Count; q++) Light(c, live, st, leds, live.VNeigh[q], wide);
                        continue;
                    }
                    if (li >= n) continue;
                    Light(c, live, st, leds, li, PressColor(c, st));
                }
            }
            double decay = ctx.Dt / c.Fade;
            bool[] held = input != null ? input.Held : null;
            for (int i = 0; i < n; i++)
            {
                if (c.Hold && held != null && i < held.Length && held[i]) st.A[i] = 1.0;
                else if (st.A[i] > 0) { st.A[i] -= decay; if (st.A[i] < 0) st.A[i] = 0; }
            }
            // the wide key is held: its neighbours stay lit. Any LED-less key counts: the
            // first one was asked for - e.g. the reference keyboard's space bar, its only one -, and on a keyboard with
            // several the one pressed last (whose neighbours VNeigh holds) may be another
            if (c.Hold && input != null && input.VirtualHeld != null && Array.IndexOf(input.VirtualHeld, true) >= 0)
                for (int q = 0; q < live.VNeigh.Count; q++) st.A[live.VNeigh[q]] = 1.0;
            byte[] lc = live.LedCol;
            for (int i = 0; i < n; i++)
            {
                double k = st.A[i];
                // the glow and how much of the LED it covers, laid over the
                // background (ColorMath.Light) as Fireworks lays its sparks: it was added to it, so on a light background no
                // key showed its glow and on a colored one a key was brighter than its color; over black the same
                double r = 0, g = 0, b = 0, cover = 0;
                if (k > 0) { r += lc[i * 3] * k; g += lc[i * 3 + 1] * k; b += lc[i * 3 + 2] * k; cover += k; }
                if (c.Spill > 0)
                {
                    // neighbours within about a key pitch add a fraction of their glow
                    double lx = leds[i].X * c.Aspect, ly = leds[i].Y;
                    for (int j = 0; j < n; j++)
                    {
                        if (j == i || st.A[j] <= 0) continue;
                        double dx = leds[j].X * c.Aspect - lx, dy = leds[j].Y - ly;
                        double d = Math.Sqrt(dx * dx + dy * dy) / (c.Pitch * 1.6);
                        if (d >= 1) continue;
                        double kk = st.A[j] * c.Spill * (1 - d);
                        r += lc[j * 3] * kk; g += lc[j * 3 + 1] * kk; b += lc[j * 3 + 2] * kk; cover += kk;
                    }
                }
                ColorMath.Light(rgb, i * 3, c.Bg, r, g, b, cover);
            }
        }
    }
}
