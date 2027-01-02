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
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// Live view of a strip zone (e.g. the reference machine's Matrix light bar along the front edge). Model chosen
    /// with the user: one column per LED, each column made of small squares stacked vertically (the zone's "segments"
    /// in its device package, 1 by default; 3 on the reference machine's bar); the gap between the squares equals the
    /// gap between neighbouring columns, and the zone's "squareSize" says how much of the step from one to the next is square. The columns stand in the order of the LEDs' places, left → right (on the
    /// reference machine's bar column i = frame index i = its ALC record i + 1) - a strip not placed along one line across
    /// in the order its LEDs run along it (SceneKit.SceneLeds). A column is filled with its LED color
    /// like frosted plastic (CellCanvas); a soft reflection of the strip is drawn on the "desk" below it.
    /// The columns are the LEDs, not the real bar's glass: its 78 columns of 3 squares stand in
    /// front of the 52 LEDs, and a view of those 78 columns (the package's "cells", each LED lighting one or two of them)
    /// was taken back at the user's word - the view shows as many columns as there are LEDs.
    ///
    /// Performance (4K target): the housing with its unlit squares is rendered once per layout (CellCanvas); per
    /// paint only the columns whose color changed are re-blended and the buffer is drawn as one picture (LivePixels). The reflection
    /// is composed at quarter resolution and stretched. UI thread only.
    /// </summary>
    public class BarView : LedViewBase
    {
        // The housing is measured in units: a square and the gap to the next one are Step of them, whatever share of it is
        // square (the reference bar's squares became smaller in the same places, its housing as it was)
        const float Step = 1.28f;
        const float PadX = 0.7f, PadY = 0.55f; // housing padding around squares of one unit, the usual size
        const int ReflScale = 4;               // reflection scene resolution divisor

        // (the housing's look: CellCanvas.DrawHousing)

        readonly int _rows;                    // squares per column (the zone's "segments", DevicePackages.Segments)
        readonly float _share;                 // a square's side, of the step from one to the next ("squareSize", DevicePackages.SquareSize)
        readonly ZoneInfo _zone;               // the strip: its LEDs' places along it give the columns' order
        RectangleF _housing, _grid;
        Rectangle _compRect, _reflRect;
        CellCanvas _cells;
        RectangleF[] _colRect = new RectangleF[0];   // per column: its squares' box (client px)
        int[] _ledAt = new int[0];             // per column: the LED (frame index) standing there
        int[] _colOf = new int[0];             // per LED (frame index): its column - LedRect's look-up
        LivePixels _refl;
        int[] _reflFade = new int[0];          // 0..256 vertical fade per reflection scene row
        bool _reflDirty = true;
        float _s, _g;                          // a square's side and the gap to the next (client px)
        bool _drawLabels = true, _drawReflect = true;   // dropped automatically in short controls (compact layouts)
        double _labelPx;
        float _labelY, _tickY;
        Font _labelFont;                                // Theme.Mono's lookup takes the font cache's lock: not per paint
        string[] _labelText = new string[0];            // per column; null where the column carries no label
        int _bgPacked;
        readonly Func<int, int, int> _channel;          // LedChannel, bound once (no delegate per paint)

        public BarView(ZoneInfo zone)
        {
            _zone = zone;
            _rows = DevicePackages.Segments(zone);
            _share = (float)DevicePackages.SquareSize(zone);
            _channel = LedChannel;
            Leds = zone.CopyLeds();
        }

        protected override bool OwnsBackground { get { return true; } }

        /// <summary>The housing alone: the reflection and the labels are there or not with the height of the view.</summary>
        public override Rectangle HeroRect { get { return _cells != null && _compRect.Width > 0 ? _compRect : ClientRectangle; } }

        protected override void ComputeLayout(Rectangle content)
        {
            DisposeGeometry();
            int n = Math.Max(1, LedCount);
            int rows = _rows;
            float unitsW = 1 + (n - 1) * Step + 2 * PadX;        // the housing's width in units
            float unitsH = 1 + (rows - 1) * Step + 2 * PadY;     // its height

            // Vertical budget in housing heights: full = housing 1 + reflection 0.75 + labels 0.65 → 2.4;
            // compact (no labels) = 1.85; minimal (housing only) = 1.1. The strip stays as wide as the control allows.
            float sByWidth = content.Width / unitsW;
            float housingByWidth = sByWidth * unitsH;
            float budget = 2.4f;
            _drawLabels = ShowLabels; _drawReflect = true;
            if (content.Height / 2.4f < housingByWidth * 0.85f)
            {
                _drawLabels = false;
                if (content.Height / 1.85f >= housingByWidth * 0.75f) budget = 1.85f;
                else { budget = 1.1f; _drawReflect = false; }
            }
            float housingH = Math.Min(housingByWidth, content.Height / budget);
            if (housingH < 4) housingH = 4;
            float unit = housingH / unitsH, step = unit * Step;
            _s = step * _share;
            _g = step - _s;
            float housingW = unit * unitsW;
            float x = (float)Math.Floor(content.X + (content.Width - housingW) / 2f);
            float top = (float)Math.Floor(content.Y + (content.Height - housingH * budget) / 2f);
            _housing = new RectangleF(x, top, housingW, housingH);
            _compRect = new Rectangle((int)x, (int)top, Math.Max(1, (int)Math.Ceiling(housingW)), Math.Max(1, (int)Math.Ceiling(housingH)));
            float inset = (unit - _s) / 2;   // a square stands in the middle of its unit's place
            _grid = new RectangleF(x + unit * PadX + inset, top + unit * PadY + inset, (n - 1) * step + _s, (rows - 1) * step + _s);
            _bgPacked = Pack(BackColor);

            // ---- the columns: in the order of the LEDs' places, left to right (a stable sort: equal places keep the list order) ----
            // the place along the strip, as the effects lay their rows on it (SceneKit.SceneLeds):
            // on a strip along one line across it is the LED's x, the order as before; on one placed otherwise - upright, in a
            // ring, a U, a zigzag - it is how far along the strip the LED lies, from its first LED to its last. By x alone the
            // two halves of a ring stood interleaved in the view, and a Comet going round it jumped back and forth across it
            int count = LedCount;
            _ledAt = new int[count];
            for (int i = 0; i < count; i++) _ledAt[i] = i;
            var keys = new float[count];
            RgbManagerForMsiLaptops.Core.LedPoint[] along = SceneKit.SceneLeds(_zone, Leds);
            Unrolled = !ReferenceEquals(along, Leds);   // (SceneLeds: the LEDs themselves along one line across)
            for (int i = 0; i < count; i++) keys[i] = along[i].X;
            StableSortByKey(_ledAt, keys);
            _colOf = new int[count];
            for (int c = 0; c < count; c++) _colOf[_ledAt[c]] = c;

            // ---- the squares of every LED, the housing, the lit-square canvas ----
            float radius = unit * 0.7f, sr = _s * 0.18f;
            var squares = new RectangleF[count][];
            var boxes = new RectangleF[count];
            _colRect = new RectangleF[count];
            for (int c = 0; c < count; c++)
            {
                int led = _ledAt[c];
                float cx = _grid.X + c * step;
                var sq = new RectangleF[rows];
                for (int r = 0; r < rows; r++) sq[r] = SquareRect(c, r);
                squares[led] = sq;
                boxes[led] = new RectangleF(cx, _grid.Y, _s, _grid.Height);
                _colRect[c] = boxes[led];
            }
            float hw = housingW, hh = housingH;
            _cells = new CellCanvas(_compRect, BackColor, delegate(Graphics g) { CellCanvas.DrawHousing(g, hw, hh, radius); }, squares, boxes, sr, _g * 0.45f, sr + _g * 0.45f);

            // ---- desk reflection below the housing (quarter resolution) ----
            if (_drawReflect)
            {
                float gap = housingH * 0.10f, rh = housingH * 0.65f;
                _reflRect = new Rectangle((int)_grid.X, (int)(_housing.Bottom + gap), Math.Max(1, (int)_grid.Width), Math.Max(1, (int)rh));
                int rw = Math.Max(1, _reflRect.Width / ReflScale), rhh = Math.Max(1, _reflRect.Height / ReflScale);
                _refl = new LivePixels(rw, rhh);
                _reflFade = new int[rhh];
                for (int j = 0; j < rhh; j++)
                {
                    double t = (j + 0.5) / rhh;               // 0 at the housing, 1 at the far end
                    _reflFade[j] = (int)(256 * 0.55 * (1 - t) * (1 - t));
                }
                _tickY = _reflRect.Bottom + housingH * 0.08f;
            }
            else
            {
                _reflRect = Rectangle.Empty;
                _tickY = _housing.Bottom + housingH * 0.08f;
            }
            _reflDirty = true;
            _labelY = _tickY + housingH * 0.06f;
            _labelPx = Math.Max(6.0, Math.Min(12.0 * Theme.Scale, housingH * 0.24));

            // Which columns carry a label, and their text, are fixed by the layout: resolve them here so a paint neither
            // takes the font-cache lock nor builds ~12 strings per frame. The text is the column's number
            // (1st, 5th, 10th … and the last, unless it stands right after a multiple of 5, whose label it would
            // crowd), a ruler along the strip: it showed the LED's id, the same on the reference bar (ids 1..52 in
            // order) but "4" or "104" at the 5th column of a strip whose ids start at 0 or at 100.
            int nc = count;
            _labelFont = nc > 0 ? Theme.Mono(_labelPx / Theme.Scale) : null;
            _labelText = RulerLabels(nc);
        }

        /// <summary>
        /// The ruler's text per column of a strip of count LEDs, null where a column has none: the 1st, 5th, 10th … and the
        /// last, unless it stands right after a multiple of 5, whose label it would crowd. The 1st is
        /// never left out: on a one-LED strip it is also the last, and the crowding rule took the strip's only label.
        /// </summary>
        static string[] RulerLabels(int count)
        {
            var text = new string[Math.Max(0, count)];
            for (int i = 0; i < text.Length; i++)
            {
                int num = i + 1;
                if (num != 1 && num % 5 != 0 && num != count) continue;
                if (num != 1 && num == count && num % 5 != 0 && count % 5 < 2) continue;
                text[i] = num.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
            return text;
        }

        /// <summary>Insertion sort of items by keys (stable; the strips are short).</summary>
        static void StableSortByKey(int[] items, float[] keys)
        {
            for (int i = 1; i < items.Length; i++)
            {
                int it = items[i]; float k = keys[it];
                int j = i - 1;
                while (j >= 0 && keys[items[j]] > k) { items[j + 1] = items[j]; j--; }
                items[j + 1] = it;
            }
        }

        RectangleF SquareRect(int column, int row)
        {
            return new RectangleF(_grid.X + column * (_s + _g), _grid.Y + row * (_s + _g), _s, _s);
        }

        void DisposeGeometry()
        {
            if (_cells != null) { _cells.Dispose(); _cells = null; }
            if (_refl != null) { _refl.Dispose(); _refl = null; }
            _colRect = new RectangleF[0]; _ledAt = new int[0]; _colOf = new int[0]; _reflFade = new int[0];
        }

        protected override int LedAt(Point p)
        {
            if (_ledAt.Length == 0 || !_housing.Contains(p.X, p.Y)) return -1;
            // The housing is wider than the LED grid: a click in its padding is not the first or the last column, it is a miss.
            if (_grid.Width <= 0 || p.X < _grid.X || p.X >= _grid.X + _grid.Width) return -1;
            int i = (int)Math.Floor((p.X - _grid.X + _g / 2) / (_s + _g));   // the column whose half of the gap the pointer is in
            if (i < 0) i = 0;
            if (i >= _ledAt.Length) i = _ledAt.Length - 1;
            int led = _ledAt[i];
            return led < LedCount ? led : -1;
        }

        /// <summary>
        /// The box of a LED's column. Looked up (_colOf), as the matrix and keyboard views do:
        /// it searched the columns, and a box selection asks for every LED at each move of the pointer, the arrow keys for
        /// every LED twice - n² steps, some 8 million at each move on a strip of 4096 LEDs.
        /// </summary>
        protected override RectangleF LedRect(int index)
        {
            if (index < 0 || index >= _colOf.Length) return RectangleF.Empty;
            int c = _colOf[index];
            return c < _colRect.Length ? _colRect[c] : RectangleF.Empty;
        }

        protected override IEnumerable<KeyValuePair<int, GraphicsPath>> Outlines() { return _cells != null ? _cells.Outlines() : base.Outlines(); }

        protected override void PaintLeds(Graphics g)
        {
            FillBrush.Color = BackColor;
            g.FillRectangle(FillBrush, ClientRectangle);
            if (_cells == null) return;
            int n = _ledAt.Length;

            // ---- re-blend the columns whose color changed, then the composite ----
            bool anyChange = _cells.Update(_channel);
            _cells.Draw(g, anyChange);

            // ---- reflection on the desk (quarter resolution, smooth horizontally): each column's LED under its column ----
            if (_drawReflect && _refl != null && n > 0)
            {
                if (anyChange || _reflDirty)
                {
                    _reflDirty = false;
                    int rw = _refl.Width, rh = _refl.Height;
                    int[] px = _refl.Pixels;
                    int bgR = (_bgPacked >> 16) & 255, bgG = (_bgPacked >> 8) & 255, bgB = _bgPacked & 255;
                    for (int x = 0; x < rw; x++)
                    {
                        double pos = ((x + 0.5) / rw * _grid.Width - _s / 2) / (_s + _g);   // column-space position: a column's middle is whole
                        int i0 = (int)Math.Floor(pos); double f = pos - i0;
                        int i1 = i0 + 1;
                        if (i0 < 0) { i0 = 0; f = 0; } if (i1 >= n) i1 = n - 1; if (i0 >= n) i0 = n - 1;
                        int a0 = _ledAt[i0], a1 = _ledAt[i1];
                        int r = (int)(LedChannel(a0, 0) * (1 - f) + LedChannel(a1, 0) * f);
                        int gg = (int)(LedChannel(a0, 1) * (1 - f) + LedChannel(a1, 1) * f);
                        int b = (int)(LedChannel(a0, 2) * (1 - f) + LedChannel(a1, 2) * f);
                        int level = Math.Max(r, Math.Max(gg, b));
                        for (int y = 0; y < rh; y++)
                        {
                            int a = _reflFade[y] * level / 255;     // 0..256
                            int pr = bgR + ((r - bgR) * a >> 8), pg = bgG + ((gg - bgG) * a >> 8), pb = bgB + ((b - bgB) * a >> 8);
                            px[y * rw + x] = (pr << 16) | (pg << 8) | pb;
                        }
                    }
                    _refl.Changed();
                }
                g.DrawImage(_refl, _reflRect);
            }

            // ---- the ruler's labels: column numbers (1, 5, 10, … and the last where it has room: ComputeLayout) ----
            if (_drawLabels && n > 0 && _labelFont != null)
            {
                FillBrush.Color = Theme.TextMuted;
                LinePen.Color = Theme.Border; LinePen.Width = 1f;
                float lh = (float)_labelPx * 1.4f;
                int m = Math.Min(n, _labelText.Length);
                for (int i = 0; i < m; i++)
                {
                    if (_labelText[i] == null) continue;
                    float cx = _colRect[i].X + _colRect[i].Width / 2f;
                    g.DrawLine(LinePen, cx, _tickY - 1, cx, _tickY + 2);
                    g.DrawString(_labelText[i], _labelFont, FillBrush, new RectangleF(cx - 40, _labelY, 80, lh), StringAlignment.Center, StringAlignment.Center);
                }
            }

            DrawOutlines(g, _compRect);
        }

        protected override void OnRest() { base.OnRest(); if (_cells != null) _cells.Rest(); if (_refl != null) _refl.Rest(); }

        protected override void Dispose(bool disposing)
        {
            if (disposing) DisposeGeometry();
            base.Dispose(disposing);
        }
    }
}
