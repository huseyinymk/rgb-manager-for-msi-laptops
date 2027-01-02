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
    /// <summary>
    /// Conway's Game of Life on the LEDs: on a keyboard or a matrix every LED shows a cell; a live cell with two or
    /// three live neighbours stays, a dead cell with exactly three is born, everything else dies. New cells light in
    /// the birth color and settle into the old-age color; when the world dies out or freezes it is reseeded.
    /// Distinct from Mosaic and the random flickers: the pattern follows rules, so gliders, blinkers and still lifes
    /// come and go. A strip shows one row of a taller world (as wide as the strip, six rows high: BuildWorld), a single
    /// light the fraction of the world that is alive
    /// (PointMode: also any zone of two LEDs or fewer).
    /// </summary>
    public class LifeEffect : EffectBase, IHardwareApproximation
    {
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Color("birthColor", "Newborn color", "#40ff80", "Color of a cell that has just been born.").InGroup("Colors").OnRow(),
            ParamSpec.Color("oldColor", "Old color", "#1060ff", "Color a cell settles into after a few generations.").InGroup("Colors"),
            EffectSupport.Background("#000000", "Color of the dead cells."),
            ParamSpec.Number("step", "Seconds per generation", 0.35, 0.08, 2, 0.01, "s", "Time between two generations.").InGroup("Motion"),
            ParamSpec.Number("density", "Seed density", 0.35, 0.1, 0.6, 0.01, "", "Share of live cells in a fresh world.").InGroup("Shape"),
            ParamSpec.Number("ageing", "Aging", 5, 1, 20, 1, "", "Generations a cell takes to turn from the newborn to the old color.").InGroup("Colors").OnRow(),
            ParamSpec.Bool("wrap", "Wrap around", true, "The edges join up (a cell on the right edge neighbors the left edge).").InGroup("Shape"),
            ParamSpec.Bool("fade", "Soft changes", true, "Cells fade in and out instead of switching hard.").InGroup("Shape")
        };

        class Cfg : EffectConfig
        {
            public int[] Birth, Old, Bg; public double Step, Density, Ageing; public bool Wrap, Fade;
            // the world (built once per LED set): W × H cells, LED → cell, plus the generation machinery
            public LedPoint[] Leds; public int W, H; public int[] LedCell; public bool PointMode;
            public bool[] Cells, Next; public int[] Age;
            public double NextGen; public int Gen; public bool Dying;
            public readonly long[] Hashes = new long[4];
            // soft changes (Soften): the LEDs' colors of the world before a generation, and the moment the shown colors
            // (EffectState.Slew) have moved up to
            public byte[] Before; public double SoftAt = double.NaN;
        }

        public override string Id { get { return "life"; } }
        public override string Name { get { return "Game of Life"; } }
        // the grid of LEDs, and what a strip and a single light show (Render): not "the key grid" on every zone.
        // A strip's world is as wide as the strip and six rows high: taller, not wider
        public override string Description { get { return "Conway's Game of Life: cells are born, age and die."; } }
        public override ParamSpec[] Params { get { return _params; } }

        /// <summary>In-device stand-in: the birth and old colors blink through the wave at the generation pace.</summary>
        public DeviceProgram Approximate(EffectParams p, LedPoint[] leds, ZoneInfo zone, ProgramLimits limits)
        {
            int[] birth = p.Color("birthColor", "#40ff80"), old = p.Color("oldColor", "#1060ff"), bg = p.Color("bg", "#000000");
            double step = EffectSupport.Clamp(p.Num("step", 0.35), 0.08, 2);
            var prog = new DeviceProgram();
            prog.Steps.Add(new ProgramStep(birth[0], birth[1], birth[2], EffectSupport.Units(step)));
            prog.Steps.Add(new ProgramStep(old[0], old[1], old[2], EffectSupport.Units(step * 2)));
            prog.Steps.Add(new ProgramStep(bg[0], bg[1], bg[2], EffectSupport.Units(step)));
            prog.Steps.Add(new ProgramStep(old[0], old[1], old[2], EffectSupport.Units(step * 1.5)));
            prog.Steps.Add(new ProgramStep(bg[0], bg[1], bg[2], EffectSupport.Units(step * 2)));
            EffectSupport.StartFromLastStep(prog);
            EffectSupport.WaveToward(prog.Wave, 1, zone.Is2D ? 1 : 0, 3.0);
            EffectSupport.FitProgram(prog);
            return prog;
        }

        void BuildWorld(Cfg c, LedPoint[] leds, ZoneInfo zone)
        {
            c.Leds = leds;
            c.PointMode = zone.Type == ZoneType.Point || leds.Length <= 2;
            // a matrix's world is its grid (columns x rows, what each LED's place and row count in) and
            // a keyboard's height its key rows (each LED's row): the world was the zone's size, which a matrix may give in
            // any units - a 30 x 2 grid of size 300 x 20 put neighbouring LEDs ten cells apart, an 8 x 8 grid of size 1 x 1
            // crowded 64 LEDs into 9 cells - and a keyboard whose height in key units is not its row count shared rows
            if (zone.Type == ZoneType.Matrix) { c.W = zone.Columns; c.H = zone.Rows; }
            else if (zone.Is2D) { c.W = (int)Math.Round(zone.Width); c.H = zone.Rows; }
            else if (c.PointMode) { c.W = 8; c.H = 8; }
            else { c.W = leds.Length; c.H = 6; }
            if (c.W < 3) c.W = 3;
            if (c.H < 3) c.H = 3;
            int n = c.W * c.H;
            c.Cells = new bool[n]; c.Next = new bool[n]; c.Age = new int[n];
            c.LedCell = new int[leds.Length]; c.Before = new byte[leds.Length * 3];
            for (int i = 0; i < leds.Length; i++)
            {
                int col, row;
                if (zone.Is2D)
                {
                    col = (int)(leds[i].X * c.W); row = leds[i].Row;
                }
                else if (c.PointMode) { col = 0; row = 0; }
                else { col = i; row = c.H / 2; }
                if (col < 0) col = 0; if (col >= c.W) col = c.W - 1;
                if (row < 0) row = 0; if (row >= c.H) row = c.H - 1;
                c.LedCell[i] = row * c.W + col;
            }
            c.Gen = 0; c.NextGen = 0; c.Dying = false;
            for (int i = 0; i < c.Hashes.Length; i++) c.Hashes[i] = 0;
        }

        static void Seed(Cfg c, Random rnd)
        {
            for (int i = 0; i < c.Cells.Length; i++)
            {
                c.Cells[i] = rnd.NextDouble() < c.Density; c.Age[i] = 0;
            }
            c.Gen = 0;
            for (int i = 0; i < c.Hashes.Length; i++) c.Hashes[i] = 0;
        }

        static long Hash(bool[] cells)
        {
            long h = 1469598103934665603L;
            for (int i = 0; i < cells.Length; i++) { h ^= cells[i] ? unchecked((long)0x9E3779B97F4A7C15UL) + i : i; h = unchecked(h * 1099511628211L); }
            return h;
        }

        /// <summary>One generation; returns the number of live cells afterwards.</summary>
        static int Generation(Cfg c)
        {
            int w = c.W, h = c.H, alive = 0;
            bool[] cur = c.Cells, next = c.Next;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int count = 0;
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        int ny = y + dy;
                        if (ny < 0 || ny >= h) { if (!c.Wrap) continue; ny = (ny + h) % h; }
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            if (dx == 0 && dy == 0) continue;
                            int nx = x + dx;
                            if (nx < 0 || nx >= w) { if (!c.Wrap) continue; nx = (nx + w) % w; }
                            if (cur[ny * w + nx]) count++;
                        }
                    }
                    int idx = y * w + x;
                    bool was = cur[idx];
                    bool now2 = was ? (count == 2 || count == 3) : count == 3;
                    next[idx] = now2;
                    if (now2) alive++;
                    if (now2 != was) c.Age[idx] = 0;
                    else if (now2) c.Age[idx]++;
                }
            }
            c.Cells = next; c.Next = cur;
            c.Gen++;
            return alive;
        }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg();
                EffectParams p = ctx.Params;
                c.Birth = p.Color("birthColor", "#40ff80");
                c.Old = p.Color("oldColor", "#1060ff");
                c.Bg = p.Color("bg", "#000000");
                c.Step = p.Num("step", 0.35);
                c.Density = p.Num("density", 0.35);
                c.Ageing = p.Num("ageing", 5);
                c.Wrap = p.Bool("wrap", true);
                c.Fade = p.Bool("fade", true);
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            LedPoint[] leds = ctx.Leds;
            byte[] rgb = ctx.Rgb;
            double now = ctx.T;
            Random rnd = ctx.State.Rnd;
            if (!object.ReferenceEquals(c.Leds, leds)) { BuildWorld(c, leds, ctx.Zone); Seed(c, rnd); c.NextGen = now + c.Step; }
            if (c.NextGen > now + 2 * c.Step) c.NextGen = now + c.Step;   // the clock went back (a preview timed from the last commit): the next generation is one step away, not where the old clock left it
            double fadeLen = Math.Max(0.02, c.Step * 0.7);
            int n3 = leds.Length * 3;
            bool soft = c.Fade && ctx.State.Slew != null && ctx.State.Slew.Length == n3;   // (a fresh state starts from its first picture: nothing fades in from black)
            if (soft && double.IsNaN(c.SoftAt)) c.SoftAt = now - Math.Max(0, ctx.Dt);      // (new settings over a live layer: from the frame before)
            while (now >= c.NextGen)
            {
                // soft changes up to the generation's own moment, toward the picture before it
                if (soft) { Paint(c, leds, c.Before); Soften(c, ctx.State.Slew, c.Before, n3, c.NextGen, fadeLen); }
                c.NextGen += c.Step;
                if (c.Dying) { Seed(c, rnd); c.Dying = false; continue; }
                int alive = Generation(c);
                long h = Hash(c.Cells);
                bool stuck = alive == 0 || c.Gen > 400;
                for (int i = 0; i < c.Hashes.Length && !stuck; i++) if (c.Hashes[i] == h) stuck = true;
                for (int i = c.Hashes.Length - 1; i > 0; i--) c.Hashes[i] = c.Hashes[i - 1];
                c.Hashes[0] = h;
                if (stuck)
                {
                    // the world froze or died: everything fades out, the next generation seeds a fresh one
                    for (int i = 0; i < c.Cells.Length; i++) c.Cells[i] = false;
                    c.Dying = true;
                }
                if (now - c.NextGen > 5 * c.Step) c.NextGen = now + c.Step;   // a long stall (the loop slept): do not replay every missed generation
            }
            Paint(c, leds, rgb);
            if (!c.Fade) return;
            // Soft changes: every LED moves to its new color over most of a generation, from whatever it showed. (A fade
            // timed from the last change could not do that: a cell born and dead within one fade jumped from its half-lit
            // newborn color to the full old color.) A single light too: it stepped with
            // every generation, and to dark and back at every reseed.
            double[] shown = ctx.State.Slew;
            if (!soft)
            {
                // the first picture of a fresh state: as it is
                if (shown == null || shown.Length != n3) ctx.State.Slew = shown = new double[n3];
                for (int i = 0; i < n3; i++) shown[i] = rgb[i];
                c.SoftAt = now;
                return;
            }
            Soften(c, shown, rgb, n3, now, fadeLen);
            for (int i = 0; i < n3; i++) rgb[i] = (byte)(shown[i] + 0.5);
        }

        /// <summary>The LEDs' colors of the world as it stands: each LED its cell's (the newborn color ageing into the old one, or the dead color); a single light how much of the world is alive.</summary>
        static void Paint(Cfg c, LedPoint[] leds, byte[] rgb)
        {
            if (c.PointMode)
            {
                int alive = 0;
                for (int i = 0; i < c.Cells.Length; i++) if (c.Cells[i]) alive++;
                double k = Math.Min(1.0, alive / (double)c.Cells.Length * 2.5);
                for (int i = 0; i < leds.Length; i++) ColorMath.Mix(rgb, i * 3, c.Bg, c.Old, k);
                return;
            }
            for (int i = 0; i < leds.Length; i++)
            {
                int cell = c.LedCell[i];
                int o = i * 3;
                if (c.Cells[cell])
                {
                    double age = Math.Min(1.0, c.Age[cell] / c.Ageing);
                    rgb[o] = (byte)(c.Birth[0] + (c.Old[0] - c.Birth[0]) * age);
                    rgb[o + 1] = (byte)(c.Birth[1] + (c.Old[1] - c.Birth[1]) * age);
                    rgb[o + 2] = (byte)(c.Birth[2] + (c.Old[2] - c.Birth[2]) * age);
                }
                else { rgb[o] = (byte)c.Bg[0]; rgb[o + 1] = (byte)c.Bg[1]; rgb[o + 2] = (byte)c.Bg[2]; }
            }
        }

        /// <summary>
        /// The shown colors move on toward a picture from the moment they were last moved up to
        /// (Cfg.SoftAt) to `to`, by time: at most a full swing in fadeLen seconds, each channel. The generations call it
        /// before each one, up to its own moment and toward the picture before it, so that a LED moves toward the old
        /// picture until the generation and toward the new one after it - the same at every frame rate. The frames' slew
        /// (EffectSupport.SlewLimit) gave the whole of a frame's time to the new picture, and a frame at 20 a second holds
        /// three times the time of one at 60: the fading LEDs were up to 35 levels apart at the same moment.
        /// </summary>
        static void Soften(Cfg c, double[] shown, byte[] want, int n3, double to, double fadeLen)
        {
            double span = to - c.SoftAt;
            c.SoftAt = to;
            if (!(span > 0)) return;
            double most = 255.0 * span / fadeLen;
            for (int i = 0; i < n3; i++)
            {
                double d = want[i] - shown[i];
                shown[i] += d > most ? most : (d < -most ? -most : d);
            }
        }
    }
}
