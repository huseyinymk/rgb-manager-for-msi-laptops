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
using System.Drawing;
using RgbManagerForMsiLaptops.Ui;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// The lit squares of the strip and matrix views (taken out of BarView, so that the matrix view
    /// draws its cells the same way). Every LED owns a set of small rounded squares - a strip as many stacked ones per
    /// LED as its package's "segments" (the reference machine's bar: three), a matrix one per cell - that fill with the
    /// LED's color like frosted plastic, with a soft highlight band at the top of each square.
    ///
    /// Performance (4K target): the housing with its unlit squares is rendered once per layout into a pixel buffer;
    /// per paint only the LEDs whose color changed are re-blended (pre-computed anti-aliased coverage lists - a square's
    /// measured once for its size and its place inside a pixel and stamped at every square alike)
    /// and the buffer is drawn as one picture, 1:1 (LivePixels). Selection / hover outlines and the rubber band
    /// are drawn over it (LedViewBase). UI thread only.
    /// </summary>
    internal sealed class CellCanvas : IDisposable
    {
        // ---- the look of a strip's and a matrix's housing and squares, which the lamp of LogoView takes too
        // (BarView, MatrixView and LogoView each carried copies of these values) ----
        /// <summary>The housing's fill.</summary>
        internal static readonly Color HousingColor = Color.FromArgb(12, 13, 17);
        /// <summary>The housing's edge.</summary>
        internal static readonly Color HousingEdge = Color.FromArgb(52, 56, 66);
        /// <summary>The faint white line a pixel inside the housing's edge.</summary>
        internal static readonly Color HousingInnerLine = Color.FromArgb(28, 255, 255, 255);
        /// <summary>The color of a square whose LED is dark.</summary>
        internal static readonly Color UnlitSquare = Color.FromArgb(31, 33, 39);
        /// <summary>The alpha of a lit square's frosted highlight, by its brightest channel (0..255).</summary>
        internal static int HighlightAlpha(int level) { return level * 73 / 255; }

        /// <summary>The housing in a w × h box at the origin, its corners of the radius: the fill, the edge and the inner line (the strip's and the matrix's).</summary>
        internal static void DrawHousing(Graphics g, float w, float h, float radius)
        {
            using (GraphicsPath hp = Theme.RoundRect(new RectangleF(0, 0, w, h), radius))
            using (var b = new SolidBrush(HousingColor))
            using (var edge = new Pen(HousingEdge, 1f))
            using (var inner = new Pen(HousingInnerLine, 1f))
            {
                g.FillPath(b, hp);
                g.DrawPath(edge, hp);
                using (GraphicsPath ip = Theme.RoundRect(new RectangleF(1, 1, w - 2, h - 2), Math.Max(1f, radius - 1f))) g.DrawPath(inner, ip);
            }
        }

        sealed class Cell
        {
            public GraphicsPath Outline;                // rounded outline (selection / hover), client px; null = the LED has no squares
            public int[] SqOff = new int[0]; public byte[] SqA = new byte[0];   // all square pixels: composite offsets + coverage (restore the unlit base)
            public int[] SqFull = new int[0];           // fully covered square pixels (written directly, no blend)
            public int[] SqEdge = new int[0]; public byte[] SqEdgeA = new byte[0];   // anti-aliased edge pixels (blended)
            public int[] HlFull = new int[0];           // frosted highlight pixels with (near) full coverage
            public int[] HlEdge = new int[0]; public byte[] HlEdgeA = new byte[0];   // anti-aliased highlight edge (blended, else the band has hard edges)
            public int LastR = -1, LastG = -1, LastB = -1;
        }

        readonly Cell[] _cells;
        LivePixels _comp;
        readonly int[] _basePx, _compPx;

        /// <summary>The composite's place in the view (client px).</summary>
        readonly Rectangle Rect;

        /// <summary>
        /// Renders the housing and the unlit squares and measures every square's pixels. A
        /// square's pixels are measured once for each size and place inside a pixel (to an eighth of a pixel: SubSteps) and
        /// stamped at every square of that size and place (Stamp) - the squares of a layout are all of one size, so a
        /// strip's are a handful of stamps and a matrix's a few dozen -, and the unlit squares go into the base by the same
        /// coverage. Each square was drawn and read back from a picture of the whole view, twice over with its highlight
        /// band (two fills, two LockBits): a 64 x 64 matrix took about 140 ms at every step of a resize, a 4096-LED strip 36 ms.
        /// </summary>
        /// <param name="rect">the composite in client px (whole pixels)</param>
        /// <param name="back">the view's background (what lies outside the housing)</param>
        /// <param name="housing">draws the housing in composite px (the origin is rect's top left), over the background</param>
        /// <param name="squares">per LED (frame index): its squares in client px; null or empty = none</param>
        /// <param name="outlines">per LED: the rectangle its selection outline goes around (client px), before outlinePad</param>
        /// <param name="squareRadius">corner radius of the squares</param>
        /// <param name="outlinePad">how far the selection outline stands off its rectangle</param>
        /// <param name="outlineRadius">corner radius of the selection outline</param>
        public CellCanvas(Rectangle rect, Color back, Action<Graphics> housing, RectangleF[][] squares, RectangleF[] outlines,
                          float squareRadius, float outlinePad, float outlineRadius)
        {
            Rect = rect;
            int cw = Math.Max(1, rect.Width), ch = Math.Max(1, rect.Height);
            float dx = -rect.X, dy = -rect.Y;
            int n = squares.Length;
            _cells = new Cell[n];
            // ---- static base: the background and the housing (rendered once); the unlit squares follow below ----
            using (var baseBmp = new Bitmap(cw, ch))
            {
                using (Graphics g = Graphics.FromImage(baseBmp))
                {
                    g.Clear(back);
                    if (housing != null) housing(g);
                }
                _basePx = baseBmp.GetPixels();
            }

            // ---- per-LED coverage lists: the stamps of its squares and of their highlight bands, put together over its box ----
            var stamps = new Dictionary<long, Stamp>();
            byte[] sqAcc = new byte[0], hlAcc = new byte[0];
            for (int i = 0; i < n; i++)
            {
                var cell = new Cell();
                _cells[i] = cell;
                if (squares[i] == null || squares[i].Length == 0) continue;
                RectangleF box = outlines[i];
                RectangleF o = box; o.Inflate(outlinePad, outlinePad);
                cell.Outline = Theme.RoundRect(o, outlineRadius);
                Rectangle scan = new Rectangle((int)Math.Floor(box.X + dx) - 1, (int)Math.Floor(box.Y + dy) - 1, (int)Math.Ceiling(box.Width) + 3, (int)Math.Ceiling(box.Height) + 3);
                scan.Intersect(new Rectangle(0, 0, cw, ch));
                if (scan.Width <= 0 || scan.Height <= 0) continue;
                int area = scan.Width * scan.Height;
                if (sqAcc.Length < area) { sqAcc = new byte[area]; hlAcc = new byte[area]; }
                else { Array.Clear(sqAcc, 0, area); Array.Clear(hlAcc, 0, area); }
                foreach (RectangleF sqr in squares[i])
                {
                    RectangleF q = Offset(sqr, dx, dy);
                    int ix = (int)Math.Floor(q.X), iy = (int)Math.Floor(q.Y);
                    int fx = (int)Math.Round((q.X - ix) * SubSteps), fy = (int)Math.Round((q.Y - iy) * SubSteps);
                    if (fx == SubSteps) { fx = 0; ix++; }
                    if (fy == SubSteps) { fy = 0; iy++; }
                    Stamp st = StampOf(stamps, q.Width, q.Height, fx, fy, squareRadius);
                    st.Square.Into(sqAcc, scan, ix, iy);
                    st.Band.Into(hlAcc, scan, ix, iy);
                }
                ListCoverage(sqAcc, scan, cw, out cell.SqOff, out cell.SqA);
                SplitCoverage(cell.SqOff, cell.SqA, 250, out cell.SqFull, out cell.SqEdge, out cell.SqEdgeA);
                int[] hlOff; byte[] hlA;
                ListCoverage(hlAcc, scan, cw, out hlOff, out hlA);
                SplitCoverage(hlOff, hlA, 160, out cell.HlFull, out cell.HlEdge, out cell.HlEdgeA);
                // the unlit squares into the base by the same coverage, in the LEDs' order - the mix GDI+ gave each square it
                // filled over the housing (LivePixels.Blend: the base toward the color by the coverage)
                for (int k = 0; k < cell.SqOff.Length; k++)
                    _basePx[cell.SqOff[k]] = LivePixels.Blend(_basePx[cell.SqOff[k]], UnlitSquare.R, UnlitSquare.G, UnlitSquare.B, cell.SqA[k]);
            }
            _comp = new LivePixels(cw, ch);
            _compPx = _comp.Pixels;
            Buffer.BlockCopy(_basePx, 0, _compPx, 0, Math.Min(_basePx.Length, _compPx.Length) * 4);
        }

        static RectangleF Offset(RectangleF r, float dx, float dy) { return new RectangleF(r.X + dx, r.Y + dy, r.Width, r.Height); }

        // ---- the stamps ----

        /// <summary>A square's place inside a pixel is taken to this share of a pixel (an eighth): the stamps of one size are at most SubSteps² - the edges' anti-aliasing a sixteenth of a pixel off at the most.</summary>
        const int SubSteps = 8;
        /// <summary>The room a stamp's picture keeps around its square for the anti-aliased edge.</summary>
        const int StampMargin = 2;

        /// <summary>One shape's coverage: its pixels relative to the whole pixel its square begins in, and how much of each it covers (1..255).</summary>
        sealed class Coverage
        {
            public int[] X, Y;
            public byte[] A;

            /// <summary>Puts this coverage, its square beginning in the pixel (ix, iy), into a LED's coverage over its box (acc: scan's pixels, row by row) - where two of its squares meet, as a second fill over the first.</summary>
            public void Into(byte[] acc, Rectangle scan, int ix, int iy)
            {
                for (int k = 0; k < A.Length; k++)
                {
                    int px = ix + X[k] - scan.X, py = iy + Y[k] - scan.Y;
                    if (px < 0 || py < 0 || px >= scan.Width || py >= scan.Height) continue;
                    int at = py * scan.Width + px, old = acc[at];
                    acc[at] = (byte)(old == 0 ? A[k] : 255 - (255 - old) * (255 - A[k]) / 255);
                }
            }
        }

        /// <summary>A square's coverage and its highlight band's, at one size and one place inside a pixel.</summary>
        sealed class Stamp { public Coverage Square, Band; }

        /// <summary>The stamp of a square of this size, its place inside a pixel (fx, fy) in SubSteps, measured the first time it is asked for.</summary>
        static Stamp StampOf(Dictionary<long, Stamp> stamps, float w, float h, int fx, int fy, float radius)
        {
            // the place's two numbers go in unsigned: an int widened to a long is sign-extended, and
            // csc warned that its high bits would spoil the key for a negative one (fx and fy are 0 .. SubSteps - 1)
            long key = ((long)Math.Round(w * 256) << 40) | ((long)Math.Round(h * 256) << 16) | ((long)(uint)fx << 8) | (uint)fy;
            Stamp st;
            if (stamps.TryGetValue(key, out st)) return st;
            st = new Stamp();
            int bw = (int)Math.Ceiling(w) + 2 * StampMargin + 1, bh = (int)Math.Ceiling(h) + 2 * StampMargin + 1;
            float ox = StampMargin + fx / (float)SubSteps, oy = StampMargin + fy / (float)SubSteps;
            using (var bmp = new Bitmap(Math.Max(1, bw), Math.Max(1, bh)))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Black);
                using (GraphicsPath sq = Theme.RoundRect(new RectangleF(ox, oy, w, h), radius)) g.FillPath(Brushes.White, sq);
                st.Square = CoverageOf(bmp);
                // the frosted highlight band inside the square
                g.Clear(Color.Black);
                using (GraphicsPath hl = Theme.RoundRect(new RectangleF(ox + w * 0.14f, oy + w * 0.10f, w * 0.72f, w * 0.30f), w * 0.12f)) g.FillPath(Brushes.White, hl);
                st.Band = CoverageOf(bmp);
            }
            stamps[key] = st;
            return st;
        }

        /// <summary>The pixels of a stamp's picture its white shape covers (red channel above 0), relative to its square's whole pixel.</summary>
        static Coverage CoverageOf(Bitmap bmp)
        {
            var xs = new List<int>(); var ys = new List<int>(); var a = new List<byte>();
            int w = bmp.Width, h = bmp.Height;
            int[] px = bmp.GetPixels();
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int c = (px[y * w + x] >> 16) & 255;
                    if (c > 0) { xs.Add(x - StampMargin); ys.Add(y - StampMargin); a.Add((byte)c); }
                }
            var cov = new Coverage();
            cov.X = xs.ToArray(); cov.Y = ys.ToArray(); cov.A = a.ToArray();
            return cov;
        }

        /// <summary>A LED's coverage over its box (acc, scan's pixels row by row) as (offset in the composite, coverage) lists: the pixels covered by more than 2 of 255, as the coverage read off a picture was taken.</summary>
        static void ListCoverage(byte[] acc, Rectangle scan, int stride, out int[] offsets, out byte[] coverage)
        {
            var offs = new List<int>();
            var cov = new List<byte>();
            for (int y = 0; y < scan.Height; y++)
            {
                int row = y * scan.Width, off = (scan.Y + y) * stride + scan.X;
                for (int x = 0; x < scan.Width; x++)
                {
                    byte c = acc[row + x];
                    if (c > 2) { offs.Add(off + x); cov.Add(c); }
                }
            }
            offsets = offs.ToArray(); coverage = cov.ToArray();
        }

        /// <summary>
        /// Re-blends the squares of every LED whose color changed since the last call; channel(led, 0..2) gives the
        /// LED's color. true when any LED changed.
        /// </summary>
        public bool Update(Func<int, int, int> channel)
        {
            int[] comp = _compPx, basePx = _basePx;
            bool anyChange = false;
            for (int i = 0; i < _cells.Length; i++)
            {
                Cell c = _cells[i];
                int r = channel(i, 0), gg = channel(i, 1), b = channel(i, 2);
                if (r == c.LastR && gg == c.LastG && b == c.LastB) continue;
                c.LastR = r; c.LastG = gg; c.LastB = b;
                anyChange = true;
                int level = Math.Max(r, Math.Max(gg, b));
                if (level == 0)
                {
                    int[] so = c.SqOff;
                    for (int k = 0; k < so.Length; k++) comp[so[k]] = basePx[so[k]];
                    continue;
                }
                // interior: direct fill; edges: blended against the housing; highlight: pre-blended color.
                // The mix is the views' one, LivePixels.Blend: this class had its own copy of it
                // the color at its full strength, as opaque over the unlit square as the light is strong: a dim one was
                // drawn darker than none at all
                int fr = r * 255 / level, fg = gg * 255 / level, fb = b * 255 / level;
                int packed = LivePixels.Blend((UnlitSquare.R << 16) | (UnlitSquare.G << 8) | UnlitSquare.B, fr, fg, fb, level);
                int[] full = c.SqFull;
                for (int k = 0; k < full.Length; k++) comp[full[k]] = packed;
                int[] eo = c.SqEdge; byte[] ea = c.SqEdgeA;
                for (int k = 0; k < eo.Length; k++) comp[eo[k]] = LivePixels.Blend(basePx[eo[k]], fr, fg, fb, ea[k] * level / 255);
                int hlAlpha = HighlightAlpha(level);               // frosted top highlight
                int hl = LivePixels.Blend(packed, 255, 255, 255, hlAlpha);
                int[] ho = c.HlFull;
                for (int k = 0; k < ho.Length; k++) comp[ho[k]] = hl;
                int[] heo = c.HlEdge; byte[] hea = c.HlEdgeA;
                int hr = (hl >> 16) & 255, hg = (hl >> 8) & 255, hb = hl & 255;
                for (int k = 0; k < heo.Length; k++) comp[heo[k]] = LivePixels.Blend(comp[heo[k]], hr, hg, hb, hea[k]);
            }
            return anyChange;
        }

        public void Rest() { _comp.Rest(); }

        /// <summary>Puts the composite at its place in the view; changed = Update wrote into it.</summary>
        public void Draw(Graphics g, bool changed)
        {
            if (changed) _comp.Changed();
            g.DrawImage(_comp, Rect);
        }

        /// <summary>The outlines of the LEDs that have squares, each with its LED's index.</summary>
        public IEnumerable<KeyValuePair<int, GraphicsPath>> Outlines()
        {
            for (int i = 0; i < _cells.Length; i++) if (_cells[i].Outline != null) yield return new KeyValuePair<int, GraphicsPath>(i, _cells[i].Outline);
        }

        // ---- pixel helpers ----

        /// <summary>Splits a coverage list into fully covered offsets (coverage &gt;= fullFrom) and blended edge pixels.</summary>
        static void SplitCoverage(int[] offs, byte[] cov, int fullFrom, out int[] full, out int[] edge, out byte[] edgeA)
        {
            var f = new List<int>(offs.Length);
            var e = new List<int>();
            var ea = new List<byte>();
            for (int i = 0; i < offs.Length; i++)
            {
                if (cov[i] >= fullFrom) f.Add(offs[i]);
                else { e.Add(offs[i]); ea.Add(cov[i]); }
            }
            full = f.ToArray(); edge = e.ToArray(); edgeA = ea.ToArray();
        }

        public void Dispose()
        {
            foreach (Cell c in _cells) if (c != null && c.Outline != null) c.Outline.Dispose();
            if (_comp != null) { _comp.Dispose(); _comp = null; }
        }
    }
}
