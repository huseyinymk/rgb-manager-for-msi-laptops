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
using RgbManagerForMsiLaptops.Core;
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// Live view of a matrix zone: a dark housing in the zone's proportions with one rounded square per LED at the
    /// LED's place - the grid's columns × rows cells, a cell without a LED left empty. The squares light like the strip
    /// view's (CellCanvas: frosted fill and highlight band, the composite re-blended only where a color changed, the
    /// outlines drawn over it). UI thread only.
    /// </summary>
    public class MatrixView : LedViewBase
    {
        const float GapRatio = 0.28f;          // gap between cells, in square sizes (as on the strip)
        const float Pad = 0.6f;                // housing padding around the grid, in square sizes

        // (the housing's look: CellCanvas.DrawHousing)

        readonly int _columns, _rows;
        readonly double _aspect;               // the grid's width / height (the zone's size: cells, or wider cells)
        RectangleF _housing, _grid;
        Rectangle _compRect;
        CellCanvas _cells;
        RectangleF[] _box = new RectangleF[0]; // per LED: its square (client px)
        RectangleF[] _hit = new RectangleF[0]; // per LED: its cell (square + half the gap all round)
        readonly Func<int, int, int> _channel;

        public MatrixView(ZoneInfo zone)
        {
            _columns = Math.Max(1, zone.Columns);
            _rows = Math.Max(1, zone.Rows);
            _aspect = zone.Width / zone.Height;   // ZoneInfo keeps both above 0 (a package without a size gives 1 × 1)
            _channel = LedChannel;
            Leds = zone.CopyLeds();
        }

        protected override bool OwnsBackground { get { return true; } }
        public override Rectangle HeroRect { get { return _cells != null && _compRect.Width > 0 ? _compRect : ClientRectangle; } }

        protected override void ComputeLayout(Rectangle content)
        {
            DisposeGeometry();
            if (_columns <= 0 || _rows <= 0) return;
            // the grid in the zone's proportions, as large as the content allows with the padding around it
            double cellW = 1.0 / _columns, cellH = 1.0 / _rows;   // of the grid
            // the square's size relative to the grid: the smaller of a cell's width and height, less the gap
            double gridW = content.Width, gridH = gridW / _aspect;
            double padFrac = Pad / (1 + GapRatio);                 // the padding in cell pitches
            double pitch = Math.Min(gridW * cellW, gridH * cellH);
            double housingW = gridW + 2 * padFrac * pitch, housingH = gridH + 2 * padFrac * pitch;
            double fit = Math.Min(content.Width / housingW, content.Height / housingH);
            gridW *= fit; gridH *= fit; pitch *= fit; housingW *= fit; housingH *= fit;
            if (gridW < 4 || gridH < 4) return;
            float x = (float)Math.Floor(content.X + (content.Width - housingW) / 2.0);
            float top = (float)Math.Floor(content.Y + (content.Height - housingH) / 2.0);
            _housing = new RectangleF(x, top, (float)housingW, (float)housingH);
            _compRect = new Rectangle((int)x, (int)top, Math.Max(1, (int)Math.Ceiling(housingW)), Math.Max(1, (int)Math.Ceiling(housingH)));
            _grid = new RectangleF((float)(x + padFrac * pitch), (float)(top + padFrac * pitch), (float)gridW, (float)gridH);

            float s = (float)(pitch / (1 + GapRatio)), gap = s * GapRatio;
            float sr = s * 0.18f, radius = (float)(pitch * 0.55);
            int n = LedCount;
            var squares = new RectangleF[n][];
            _box = new RectangleF[n];
            _hit = new RectangleF[n];
            for (int i = 0; i < n; i++)
            {
                LedPoint p = Led(i);
                float cx = _grid.X + p.X * _grid.Width, cy = _grid.Y + p.PY * _grid.Height;
                var r = new RectangleF(cx - s / 2f, cy - s / 2f, s, s);
                squares[i] = new[] { r };
                _box[i] = r;
                RectangleF h = r; h.Inflate(gap / 2f, gap / 2f);
                _hit[i] = h;
            }
            float hw = (float)housingW, hh = (float)housingH;
            _cells = new CellCanvas(_compRect, BackColor, delegate(Graphics g) { CellCanvas.DrawHousing(g, hw, hh, radius); }, squares, _box, sr, gap * 0.45f, sr + gap * 0.45f);
        }

        void DisposeGeometry()
        {
            if (_cells != null) { _cells.Dispose(); _cells = null; }
            _box = new RectangleF[0]; _hit = new RectangleF[0];
        }

        protected override int LedAt(Point p)
        {
            if (!_housing.Contains(p.X, p.Y)) return -1;
            for (int i = 0; i < _hit.Length; i++) if (_hit[i].Contains(p.X, p.Y)) return i;
            return -1;
        }

        protected override RectangleF LedRect(int index) { return index >= 0 && index < _box.Length ? _box[index] : RectangleF.Empty; }

        protected override IEnumerable<KeyValuePair<int, GraphicsPath>> Outlines() { return _cells != null ? _cells.Outlines() : base.Outlines(); }

        protected override void PaintLeds(Graphics g)
        {
            FillBrush.Color = BackColor;
            g.FillRectangle(FillBrush, ClientRectangle);
            if (_cells == null) return;
            _cells.Draw(g, _cells.Update(_channel));
            DrawOutlines(g, _compRect);
        }

        protected override void OnRest() { base.OnRest(); if (_cells != null) _cells.Rest(); }

        protected override void Dispose(bool disposing)
        {
            if (disposing) DisposeGeometry();
            base.Dispose(disposing);
        }
    }
}
