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
    /// An effect that draws a picture made of rows and columns (a game, an icon, a trace): a keyboard or a matrix is its
    /// stage - a strip has one row and a point one light (EffectRegistry.For and Capabilities leave it out there). It
    /// still runs anywhere without failing: the picture is projected onto whatever LEDs there are (SceneKit.Present).
    /// </summary>
    public interface IRowsEffect : IEffect { }

    /// <summary>
    /// A small picture of cells that the scene effects draw into (SceneKit.CanvasFor): a cell per key column
    /// and key row on a keyboard (17 x 6 on the reference keyboard), the grid of a matrix, three cells per LED on a
    /// strip (52 x 3 on the reference machine's bar), 9 x 3 for a single light. Colors are doubles so that fades and
    /// sub-cell positions stay smooth; SceneKit.Present puts the picture on the LEDs.
    /// </summary>
    public sealed class Canvas
    {
        public readonly int W, H;
        public readonly double[] R, G, B;

        public Canvas(int w, int h)
        {
            W = Math.Max(1, w); H = Math.Max(1, h);
            R = new double[W * H]; G = new double[W * H]; B = new double[W * H];
        }

        public void Clear(int[] c)
        {
            for (int i = 0; i < R.Length; i++) { R[i] = c[0]; G[i] = c[1]; B[i] = c[2]; }
        }

        /// <summary>Takes over another picture of the same size, cell for cell.</summary>
        public void CopyFrom(Canvas other)
        {
            if (other == null || other.R.Length != R.Length) return;
            Array.Copy(other.R, R, R.Length); Array.Copy(other.G, G, G.Length); Array.Copy(other.B, B, B.Length);
        }

        /// <summary>Every cell moves toward a color: keep = the share of its own color a cell keeps (0..1).</summary>
        public void FadeTo(int[] c, double keep)
        {
            if (keep < 0) keep = 0; if (keep > 1) keep = 1;
            for (int i = 0; i < R.Length; i++) { R[i] = c[0] + (R[i] - c[0]) * keep; G[i] = c[1] + (G[i] - c[1]) * keep; B[i] = c[2] + (B[i] - c[2]) * keep; }
        }

        /// <summary>
        /// Moves every cell a share k (0..1) of the way to the same cell of another picture of the same size: what is
        /// computed in steps (a cell automaton, a game board) is shown melting from one step into the next.
        /// </summary>
        public void Toward(Canvas target, double k)
        {
            if (target == null || target.R.Length != R.Length) return;
            if (k < 0) k = 0; if (k > 1) k = 1;
            for (int i = 0; i < R.Length; i++) { R[i] += (target.R[i] - R[i]) * k; G[i] += (target.G[i] - G[i]) * k; B[i] += (target.B[i] - B[i]) * k; }
        }

        /// <summary>Lays a color over a cell with weight k (0 = nothing, 1 = the color).</summary>
        public void Set(int x, int y, int[] c, double k)
        {
            if (x < 0 || y < 0 || x >= W || y >= H || k <= 0) return;
            if (k > 1) k = 1;
            int i = y * W + x;
            R[i] += (c[0] - R[i]) * k; G[i] += (c[1] - G[i]) * k; B[i] += (c[2] - B[i]) * k;
        }

        /// <summary>
        /// Light laid over a cell of a picture drawn on the effect's background
        /// `bg`: the light is added and the share of the background it covers is taken away - on a cell that shows the
        /// background, bg × (1 - k) + c × k, ColorMath.Light's rule (Fireworks' sparks), and over a black background the
        /// light added as it is, so the picture there stays the very same. It was added alone (Add), and on a light
        /// background the light did not show (Sorting's sweep, Thunderstorm's flicker). Present clips what goes past 0..255.
        /// </summary>
        public void Light(int x, int y, int[] c, double k, int[] bg)
        {
            if (x < 0 || y < 0 || x >= W || y >= H || k <= 0) return;
            int i = y * W + x;
            R[i] += (c[0] - bg[0]) * k; G[i] += (c[1] - bg[1]) * k; B[i] += (c[2] - bg[2]) * k;
        }

        /// <summary>
        /// A point of light at a position between cells (cell units, the centre of cell 0 is 0.0): its light is shared
        /// among the up to four cells around it, so that something that moves glides from cell to cell instead of hopping.
        /// Always laid over the cells (Set): its choice to add instead went with Add (see Light),
        /// no effect took it.
        /// </summary>
        public void Dot(double x, double y, int[] c, double k)
        {
            int x0 = (int)Math.Floor(x), y0 = (int)Math.Floor(y);
            double fx = x - x0, fy = y - y0;
            if (H == 1) { fy = 0; y0 = 0; }
            Put(x0, y0, c, k * (1 - fx) * (1 - fy));
            Put(x0 + 1, y0, c, k * fx * (1 - fy));
            if (H > 1) { Put(x0, y0 + 1, c, k * (1 - fx) * fy); Put(x0 + 1, y0 + 1, c, k * fx * fy); }
        }

        void Put(int x, int y, int[] c, double k) { Set(x, y, c, Math.Min(1.0, k * 1.6)); }
    }

    /// <summary>
    /// Shared tools of the effects: made for the scenes, the games and the fields, and used by
    /// older ones since - the flashes that are the same at every frame rate (FrameFlash: Strobe, Police, Neon), the
    /// fixed random numbers and the noise (Hash, Noise: Glitch, TV glow, Neon) and the color mix (Lerp: Cascade).
    /// </summary>
    public static class SceneKit
    {
        // ---- parameters used by many of them (one wording, one translation) ----
        public static ParamSpec Colors(string[] def) { return ParamSpec.Colors("colors", "Colors", def, "The colors the effect uses, in this order.").InGroup("Colors"); }
        public static ParamSpec Color(string def) { return ParamSpec.Color("color", "Color", def, "The main color of the effect.").InGroup("Colors"); }
        public static ParamSpec Count(double def, double min, double max) { return ParamSpec.Number("count", "Count", def, min, max, 1, "", "How many of them there are at once.").InGroup("Shape"); }
        public static ParamSpec Size(double def, double min, double max) { return ParamSpec.Number("size", "Size", def, min, max, 0.01, "", "How large they are.").InGroup("Shape"); }
        public static ParamSpec Softness(double def) { return ParamSpec.Number("softness", "Softness", def, 0, 1, 0.01, "", "How soft the edges are.").InGroup("Shape"); }
        public static ParamSpec Trail(double def) { return ParamSpec.Number("trail", "Trail", def, 0, 1, 0.01, "", "How long the light stays behind what moves (0 = none).").InGroup("Motion"); }

        /// <summary>The frame's time step, never more than a tenth of a second: a simulation must not leap when the laptop slept or the app stalled.</summary>
        public static double Dt(RenderContext ctx) { double d = ctx.Dt; return d < 0 ? 0 : (d > 0.1 ? 0.1 : d); }

        public static Canvas CanvasFor(RenderContext ctx, Canvas old)
        {
            int w, h;
            // a cell per key column and key row on a keyboard (the reference 16-inch one's: 17 × 6), a cell per cell of a
            // grid (its columns × rows), a column of three per LED on a strip (the reference bar's: 52 × 3), a small
            // stage for one light. A keyboard's rows are its key rows (its package's "rows"), not its
            // height rounded: the rules let the two differ - a keyboard of six rows 5.45 key units high (a function row of
            // 0.45) had a canvas of five rows, and its function row and number row showed the same one (Present)
            switch (ctx.Zone.Type)
            {
                case ZoneType.Keyboard: w = (int)Math.Round(ctx.Zone.Width); h = ctx.Zone.Rows; break;
                case ZoneType.Matrix: w = ctx.Zone.Columns; h = ctx.Zone.Rows; break;
                case ZoneType.Strip: w = ctx.Zone.Leds.Length; h = 3; break;
                default: w = 9; h = 3; break;
            }
            // at least a cell, and no more than the package rules let a zone have (a strip of
            // 4096 LEDs, a grid of 4096 cells, a keyboard of 64 × 16): a zone's size comes from its package, and a zone
            // made in code passes no rules - a keyboard of 0.4 key units made a canvas without a cell, one of 1e9 ran
            // the memory out
            w = Math.Max(1, Math.Min(PackageValidator.MaxZoneLeds, w)); h = Math.Max(1, Math.Min(PackageValidator.MaxGridSide, h));
            if (w * h > 65536) h = Math.Max(1, 65536 / w);
            return old != null && old.W == w && old.H == h ? old : new Canvas(w, h);
        }

        /// <summary>
        /// The LEDs as a scene lays its row along them. On a keyboard, a matrix, a single light and
        /// a strip that runs along one line across (its LEDs at one height: the reference bar, every strip of plain ids,
        /// or a hair off it: AlongOneLine) they are the zone's own: its row runs from left to
        /// right, whatever end its LEDs are listed from. A strip placed otherwise - upright, slanted, in a ring or a
        /// zigzag, as the devices guide lets a package place a strip's LEDs - is a row in the order its LEDs run: a LED's x
        /// is how far along the strip it lies, from its first LED (0) to its last (1) - or from its last to its first where
        /// the strip leads across from right to left (RunsLeft), so that it too runs from left to right -, measured from LED
        /// to LED in the zone's own units, and its y is the middle. Read by their x alone, an upright strip showed one color
        /// in every frame (Binary counter, Fountain, Morse code, Waterfall ... - 40 of the 100 effects that move on a strip,
        /// counted) and a ring of twelve the same picture on both of its halves, mirrored. The scene effects that
        /// lay a row along a strip read their LEDs through this (Present, and the effects that measure with Dist or read a
        /// strip's x); the ones that read a LED's place in the plane keep the zone's own places.
        /// So does every other effect that draws along a line - Marquee chase, Comet, Scanner, Color wipe, Snake, Equalizer,
        /// the gauges' fills (GaugeSteps), Music spectrum ... -, which read x alone and showed one color on an upright strip;
        /// and Ocean and Glitch, whose upright strip only a term of the LEDs' height shaded
        /// (the crests' slant, the scan line). An in-device program plays on the places, as the device does
        /// (HardwareEffectBase, the compositor's Hardware mode). Worked out once for each LED array, kept while the array
        /// lives.
        /// </summary>
        public static LedPoint[] SceneLeds(RenderContext ctx) { return SceneLeds(ctx.Zone, ctx.Leds); }

        /// <summary>
        /// SceneLeds of a zone's LED array where no frame is rendered: the strip view lays its
        /// columns in this order (BarView), so that its picture runs as the effects run along the strip.
        /// </summary>
        public static LedPoint[] SceneLeds(ZoneInfo zone, LedPoint[] leds)
        {
            if (zone == null || leds == null || zone.Type != ZoneType.Strip || leds.Length < 2) return leds;
            LedPoint[] row;
            if (_rows.TryGetValue(leds, out row)) return row;
            row = RowOf(leds, zone.Width, zone.Height);
            lock (_rows)
            {
                LedPoint[] other;
                if (_rows.TryGetValue(leds, out other)) return other;
                _rows.Add(leds, row);
            }
            return row;
        }

        /// <summary>SceneLeds' rows, by the zone's LED array (a strip along one line across: the array itself).</summary>
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<LedPoint[], LedPoint[]> _rows = new System.Runtime.CompilerServices.ConditionalWeakTable<LedPoint[], LedPoint[]>();

        /// <summary>
        /// A strip's LEDs as a row (SceneLeds): the array itself when they lie along one line across (AlongOneLine), else new
        /// LEDs at their distance along the strip - from its first LED, or from its last where it leads across from right to
        /// left (RunsLeft).
        /// </summary>
        static LedPoint[] RowOf(LedPoint[] leds, double width, double height)
        {
            if (AlongOneLine(leds, width, height)) return leds;
            var along = new double[leds.Length];
            for (int i = 1; i < leds.Length; i++)
            {
                double dx = (leds[i].X - leds[i - 1].X) * width, dy = (leds[i].PY - leds[i - 1].PY) * height;
                along[i] = along[i - 1] + Math.Sqrt(dx * dx + dy * dy);
            }
            double total = along[leds.Length - 1];
            bool back = RunsLeft(leds, width, height, total);
            var row = new LedPoint[leds.Length];
            for (int i = 0; i < leds.Length; i++)
            {
                var p = new LedPoint();
                p.Id = leds[i].Id; p.Y = 0.5f; p.PY = 0.5f;
                double x = total > 0 ? along[i] / total : i / (double)(leds.Length - 1);   // (every LED at one place: by their order)
                p.X = (float)(back ? 1 - x : x);
                row[i] = p;
            }
            return row;
        }

        /// <summary>
        /// Whether a strip's LEDs lie along one line across: every LED's height within a tenth of
        /// the gap between two neighboring LEDs of the first LED's (the gap: their span across over the gaps between them),
        /// so that a place measured by hand a hair off the line is on it. It took the heights' exact equality: a straight bar
        /// placed at y 0.5 and 0.501 by a rounding of its measurement was laid out along its list instead, and one listed from
        /// its right end (as it is wired) had every effect that draws along it run from right to left - the very bar placed at
        /// 0.5 exactly ran from left to right, its x spanning its LEDs' places rather than 0 to 1.
        /// </summary>
        static bool AlongOneLine(LedPoint[] leds, double width, double height)
        {
            double lo = leds[0].X, hi = leds[0].X, off = 0;
            for (int i = 1; i < leds.Length; i++)
            {
                if (leds[i].X < lo) lo = leds[i].X;
                if (leds[i].X > hi) hi = leds[i].X;
                off = Math.Max(off, Math.Abs(leds[i].PY - leds[0].PY));
            }
            if (off == 0) return true;   // every LED at one height: the reference bar, every strip of plain ids
            return off * height <= 0.1 * (hi - lo) * width / (leds.Length - 1);
        }

        /// <summary>
        /// Whether a strip laid out along its LEDs leads across from right to left: its last LED
        /// lies to the left of its first - further across than up or down, and at least half the strip's length (total) away
        /// from it: a ring's two ends lie side by side, and it runs round as it is listed. Its row is then measured from its
        /// last LED, so that it runs from left to right, as a strip along one line across does whatever end it is listed
        /// from; an upright strip runs from its first LED to its last.
        /// </summary>
        static bool RunsLeft(LedPoint[] leds, double width, double height, double total)
        {
            int last = leds.Length - 1;
            double dx = (leds[last].X - leds[0].X) * width, dy = (leds[last].PY - leds[0].PY) * height;
            return dx < 0 && -dx > Math.Abs(dy) && Math.Sqrt(dx * dx + dy * dy) >= 0.5 * total;
        }

        /// <summary>
        /// Puts the picture on the LEDs. A keyboard or a matrix: the cell of each LED's column and of its row -
        /// its key row or grid row as its package gives it (LedPoint.Row), which CanvasFor makes the canvas's
        /// rows of; the row its height fell in put two key rows on one canvas row where a keyboard's height in key units is
        /// not its count of rows. A strip (one row of LEDs): each
        /// LED shows its column - the brightest cell of it (sprites) or the mean of it (fill: how full a column is shows
        /// as how bright it is) -, the column of its place along the strip (SceneLeds). A single light: the brightest cell
        /// of the whole picture, so it is lit whenever anything is.
        /// </summary>
        public static void Present(Canvas c, RenderContext ctx, bool mean)
        {
            LedPoint[] leds = ctx.Leds; byte[] rgb = ctx.Rgb;
            if (ctx.Zone.Is2D)
            {
                for (int i = 0; i < leds.Length; i++)
                {
                    int x = (int)(leds[i].X * c.W); if (x < 0) x = 0; if (x >= c.W) x = c.W - 1;
                    int y = leds[i].Row; if (y < 0) y = 0; if (y >= c.H) y = c.H - 1;
                    int k = y * c.W + x;
                    Put(rgb, i, c.R[k], c.G[k], c.B[k]);
                }
                return;
            }
            if (leds.Length == 1)
            {
                int best = 0; double bl = -1;
                for (int k = 0; k < c.R.Length; k++) { double l = 0.30 * c.R[k] + 0.59 * c.G[k] + 0.11 * c.B[k]; if (l > bl) { bl = l; best = k; } }
                Put(rgb, 0, c.R[best], c.G[best], c.B[best]);
                return;
            }
            LedPoint[] along = SceneLeds(ctx);
            for (int i = 0; i < leds.Length; i++)
            {
                int x = (int)Math.Round(along[i].X * (c.W - 1)); if (x < 0) x = 0; if (x >= c.W) x = c.W - 1;
                double r = 0, g = 0, b = 0, bl = -1;
                for (int y = 0; y < c.H; y++)
                {
                    int k = y * c.W + x;
                    if (mean) { r += c.R[k] / c.H; g += c.G[k] / c.H; b += c.B[k] / c.H; }
                    else { double l = 0.30 * c.R[k] + 0.59 * c.G[k] + 0.11 * c.B[k]; if (l > bl) { bl = l; r = c.R[k]; g = c.G[k]; b = c.B[k]; } }
                }
                Put(rgb, i, r, g, b);
            }
        }

        /// <summary>
        /// The box of a picture's cells that the LEDs a layer covers
        /// (ctx.Mask) show, as Present puts the picture on them: the first and the last column (x0 .. x1) and row (y0 .. y1).
        /// A keyboard's or a matrix's LED shows the cell of its column and its row, a strip's LED the column of its place
        /// along the strip and every row of it; a single light, a layer without a mask and a mask that covers none of the
        /// LEDs have the whole picture. Screensaver and Paddle ball play inside it, the bouncing games: their walls are the
        /// edges the layer shows - the other pictures go on over the whole zone, the mask a window on them.
        /// </summary>
        public static void MaskBox(Canvas c, RenderContext ctx, out int x0, out int y0, out int x1, out int y1)
        {
            x0 = 0; y0 = 0; x1 = c.W - 1; y1 = c.H - 1;
            int[] mask = ctx.Mask;
            LedPoint[] leds = ctx.Leds;
            if (mask == null || leds.Length < 2) return;
            bool cells = ctx.Zone.Is2D;
            LedPoint[] along = cells ? leds : SceneLeds(ctx);
            int left = int.MaxValue, top = int.MaxValue, right = -1, bottom = -1;
            for (int k = 0; k < mask.Length; k++)
            {
                int i = mask[k];
                if (i < 0 || i >= leds.Length) continue;
                int x, up = 0, down = c.H - 1;
                if (cells)
                {
                    x = (int)(leds[i].X * c.W);
                    up = down = Math.Max(0, Math.Min(c.H - 1, leds[i].Row));
                }
                else x = (int)Math.Round(along[i].X * (c.W - 1));
                x = Math.Max(0, Math.Min(c.W - 1, x));
                left = Math.Min(left, x); right = Math.Max(right, x);
                top = Math.Min(top, up); bottom = Math.Max(bottom, down);
            }
            if (right < 0) return;   // (none of the LEDs: the whole picture)
            x0 = left; y0 = top; x1 = right; y1 = bottom;
        }

        public static void Put(byte[] rgb, int led, double r, double g, double b)
        {
            int o = led * 3;
            rgb[o] = (byte)(r < 0 ? 0 : (r > 255 ? 255 : r)); rgb[o + 1] = (byte)(g < 0 ? 0 : (g > 255 ? 255 : g)); rgb[o + 2] = (byte)(b < 0 ? 0 : (b > 255 ? 255 : b));
        }

        /// <summary>
        /// How far a LED is from a point of a scene, for effects made of things that move in two dimensions. A keyboard or
        /// a matrix: the distance on its surface (x stretched by the aspect, so that round things are round). A strip:
        /// only the distance along it counts - the scene is looked at from the side, everything falls onto the one row
        /// (the caller hands a strip's LEDs from SceneLeds: their place along it). A single light: 0 - it shows whatever is
        /// alive anywhere in the scene.
        /// </summary>
        public static double Dist(RenderContext ctx, LedPoint led, double px, double py, double aspect)
        {
            if (ctx.Zone.Is2D) { double dx = (led.X - px) * aspect, dy = led.Y - py; return Math.Sqrt(dx * dx + dy * dy); }
            if (ctx.Leds.Length == 1) return 0;
            return Math.Abs(led.X - px);
        }

        /// <summary>
        /// How far a point of a scene is from a single light that looks at the middle of the scene
        /// through a round window of this radius (in the scene's 0..1 units: a single light has no shape of its own), in
        /// radii - 1 and more is outside it. Dist gives a single light 0 for everything, which suits a sparse scene; in a
        /// crowded one (a flock, a fountain's forty drops, Embers' sparks, Bubbles) everything added up to one color for good.
        /// </summary>
        public static double Window(double px, double py, double radius)
        {
            double dx = px - 0.5, dy = py - 0.5;
            return Math.Sqrt(dx * dx + dy * dy) / radius;
        }

        /// <summary>
        /// How far a thing of a scene reaches from where it is (for Dist), `keys` key units: on a
        /// keyboard or a matrix that many of its key units (EffectSupport.KeyPitch); along a strip that many of the
        /// reference keyboard's key units across its width (KeyAcross: the scene effects lay their things across a strip
        /// as across the keyboard they were tuned on), or that many of the strip's LED spacings where those are longer -
        /// nothing falls between two LEDs. KeyPitch is a quarter of a strip's height, which became a quarter of its
        /// LENGTH along it, where Dist measures: a spark of Embers lit eleven LEDs either way of the reference bar's 52,
        /// and its twenty-six sparks added up to white (as Fountain's drops and Orbits' planets did there). A single
        /// light keeps KeyPitch: it measures by a window (Window) or by its own rule.
        /// </summary>
        public static double Reach(RenderContext ctx, double keys)
        {
            if (ctx.Zone.Is2D || ctx.Leds.Length < 2) return keys * EffectSupport.KeyPitch(ctx.Zone);
            return keys * Math.Max(KeyAcross, 1.0 / (ctx.Leds.Length - 1));
        }

        /// <summary>The reference keyboard's key unit as a share of its width: 17 key units across (EffectSupport.TunedAspect × its 5.6 high; 16.892 × 5.608 at first).</summary>
        const double KeyAcross = 1 / 17.0;

        /// <summary>The reference keyboard's height in its key units (KeyAcross: 17 of them across).</summary>
        const double KeysDown = 5.6;

        /// <summary>
        /// How much wider than high the picture of a plane a scene draws is on a zone, as its
        /// distances across are stretched (a distance across × this is a distance in heights): a keyboard's or a matrix's own
        /// (EffectSupport.AspectX), and along a strip the reference keyboard's (EffectSupport.TunedAspect) - the strip as a
        /// row of that keyboard, which its things cross as they cross a row of it: a thing of a share of the height is that
        /// many of the keyboard's key units long along the strip, as across the keyboard (KeyAcross; a strip of so few LEDs
        /// that such a key would fall between two of them takes a LED gap for a key, as Reach does). A single light keeps 1:
        /// it sees the picture at its one place. A strip's aspect is 1, so a thing measured in the height was as long as
        /// that share of the strip's LENGTH: Snowfall's flakes lit some 17 of the reference bar's 52 LEDs, and the bar's
        /// LEDs were lit 35 % of the time against the keyboard's 11 % (Lava lamp 70 % against 16 %), as Embers'
        /// sparks had been before that change.
        /// </summary>
        public static double AspectOf(ZoneInfo zone)
        {
            if (!AlongStrip(zone)) return EffectSupport.AspectX(zone);
            return 1.0 / (KeysDown * Math.Max(KeyAcross, 1.0 / (zone.Leds.Length - 1)));
        }

        /// <summary>
        /// A key unit in a scene's heights: a keyboard's or a matrix's own (EffectSupport.
        /// KeyPitch), along a strip the reference keyboard's (a 5.6th of its height: KeysDown) - with AspectOf, a key of it
        /// across the strip too. KeyPitch is a quarter of a strip's height, and with the strip's aspect of 1 a quarter of its
        /// LENGTH as well: Fireworks' spark ring 0.275 of the reference bar either way, Hyperspace's streak 0.26. A single
        /// light keeps KeyPitch.
        /// </summary>
        public static double KeyHeight(ZoneInfo zone)
        {
            return AlongStrip(zone) ? 1.0 / KeysDown : EffectSupport.KeyPitch(zone);
        }

        /// <summary>A strip of two LEDs or more (AspectOf, KeyHeight: what lies along a line).</summary>
        static bool AlongStrip(ZoneInfo zone) { return zone != null && !zone.Is2D && zone.Leds.Length >= 2; }

        /// <summary>
        /// A light that sees a crowd at once - a strip looks at a scene from the side (Dist), a
        /// single light through a window (Window): the mean color of what it sees, each thing weighted by how much of it
        /// the light sees (r, g, b: the weighted sums of their colors, w: the sum of the weights), over the background as
        /// far as 1 - e^(-w × gain) - a thing right on it shows in nearly its own color, a crowd in the full mean color,
        /// never past the brightest of them. Added up, a crowd turned such a light white for good (Embers on the reference
        /// bar and logo, Fountain's single light before that change).
        /// </summary>
        public static void PutSeen(byte[] rgb, int led, int[] bg, double r, double g, double b, double w, double gain)
        {
            double k = w > 0 ? 1 - Math.Exp(-w * gain) : 0;
            if (w > 0) { r /= w; g /= w; b /= w; }
            Put(rgb, led, bg[0] + (r - bg[0]) * k, bg[1] + (g - bg[1]) * k, bg[2] + (b - bg[2]) * k);
        }

        // ---- time ----
        /// <summary>
        /// A flash that repeats - cycle after cycle, on for a part of each - as the frames
        /// show it, the same at every frame rate: level = the flash's level at this frame's moment (0 = off), cycle = the
        /// number of this frame's cycle, flashes = whether this cycle has a flash at all (a burst's rest has none), pastOn =
        /// the frame lies after this cycle's on-part, missed = the level a flash no frame fell into shows with. Such a flash
        /// shows on the first frame of its cycle after it, and two flashes never touch: a frame right after a lit frame of
        /// an EARLIER flash is dark. So a flash shorter than a frame is never lost, a short dark gap is never lost, and a
        /// flash faster than half the frame rate flashes at half the frame rate (measured on Strobe before, at 20 frames a
        /// second: 7 flashes a second showed as 4, 15 as 3, and 4 a second on for 90 % never went dark). state[at] = the
        /// cycle whose flash showed last, state[at + 1] = 1 while the frame before was lit; a new state starts with
        /// state[at] = -1.
        /// </summary>
        public static double FrameFlash(double[] state, int at, long cycle, bool flashes, bool pastOn, double level, double missed)
        {
            if (state[at] > cycle) { state[at] = -1; state[at + 1] = 0; }   // the layer clock went back: a new start
            bool litBefore = state[at + 1] > 0.5;
            double k = 0;
            if (level > 0) { if (!litBefore || state[at] == cycle) { k = level; state[at] = cycle; } }
            else if (flashes && pastOn && state[at] < cycle && !litBefore) { k = missed; state[at] = cycle; }
            state[at + 1] = k > 0 ? 1 : 0;
            return k;
        }

        // ---- numbers ----
        /// <summary>A fixed pseudo-random number 0..1 for a pair of whole numbers (the same every time).</summary>
        public static double Hash(int a, int b)
        {
            unchecked
            {
                uint h = (uint)a * 374761393u + (uint)b * 668265263u;
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / (double)0x1000000;
            }
        }

        /// <summary>Smooth noise 0..1 over the plane (value noise, one octave).</summary>
        public static double Noise(double x, double y)
        {
            int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y);
            double fx = x - xi, fy = y - yi;
            fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
            double a = Hash(xi, yi), b = Hash(xi + 1, yi), c = Hash(xi, yi + 1), d = Hash(xi + 1, yi + 1);
            return a + (b - a) * fx + (c - a) * fy + (a - b - c + d) * fx * fy;
        }

        public static double Fract(double v) { return v - Math.Floor(v); }

        // ---- colors ----
        // These stay beside ColorMath (Mix, Gradient) on purpose: they hand the
        // canvas its numbers - doubles (FromList), whole numbers not yet bytes (Lerp) - where ColorMath writes bytes into a
        // frame; a color cut to bytes before the canvas mixes it moves pixels by one and changes the golden traces.
        public static int[] Lerp(int[] a, int[] b, double k) { return Lerp(a, b, k, new int[3]); }

        /// <summary>The same into a caller's array, for a color worked out every frame: nothing is allocated then.</summary>
        public static int[] Lerp(int[] a, int[] b, double k, int[] into)
        {
            if (k < 0) k = 0; if (k > 1) k = 1;
            into[0] = (int)(a[0] + (b[0] - a[0]) * k); into[1] = (int)(a[1] + (b[1] - a[1]) * k); into[2] = (int)(a[2] + (b[2] - a[2]) * k);
            return into;
        }

        /// <summary>A color from a list at position pos (any number: 0..1 runs once through the list and wraps round to its start), blended between neighbours.</summary>
        public static void FromList(List<int[]> colors, double pos, out double r, out double g, out double b)
        {
            int n = colors.Count;
            if (n == 1) { r = colors[0][0]; g = colors[0][1]; b = colors[0][2]; return; }
            if (double.IsNaN(pos) || double.IsInfinity(pos)) pos = 0;   // as ColorMath.Gradient: (int)NaN is int.MinValue - an index that throws
            double p = Fract(pos) * n;
            int i = (int)p; if (i >= n) i = n - 1; if (i < 0) i = 0;
            double f = p - i;
            int[] a = colors[i], c = colors[(i + 1) % n];
            r = a[0] + (c[0] - a[0]) * f; g = a[1] + (c[1] - a[1]) * f; b = a[2] + (c[2] - a[2]) * f;
        }

        /// <summary>
        /// The same as whole numbers, into a caller's array (the (int) cut of before). It returned a
        /// new array, and four effects asked for one per row or column in every frame - 160 KB a frame on a strip of 4096.
        /// </summary>
        public static int[] FromList(List<int[]> colors, double pos, int[] into)
        {
            double r, g, b; FromList(colors, pos, out r, out g, out b);
            into[0] = (int)r; into[1] = (int)g; into[2] = (int)b;
            return into;
        }
    }
}
