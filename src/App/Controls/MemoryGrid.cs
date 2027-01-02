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
    /// The EC dump tool's picture of a memory: its bytes in hex, 16 a row, with the rows' addresses on the left and the
    /// columns' on top. A byte that differs between the two dumps compared is filled red - fully when the change is
    /// steady (both states read twice and the byte held in each), paler when it was seen once -, a byte that changes by
    /// itself is written in amber, and one that could not be read shows "--". A click or the arrow keys select a byte
    /// (SelectedChanged); the selected one has a white frame. UI thread only.
    /// </summary>
    public sealed class MemoryGrid : DarkControl
    {
        // the natural cell, in logical pixels: two hex digits in the monospaced font with room around them
        const int CellW = 30, CellH = 19;

        MemoryDump _dump;
        readonly Dictionary<int, MemoryChange> _changes = new Dictionary<int, MemoryChange>();
        HashSet<int> _restless = new HashSet<int>();
        int _selected = -1, _hover = -1;

        /// <summary>A byte was selected by a click or an arrow key.</summary>
        public event EventHandler SelectedChanged;

        /// <summary>What the grid says while it has no dump.</summary>
        public string EmptyText = "";

        public MemoryGrid() : base(true)
        {
            BackColor = Theme.Bg;
            Cursor = CursorShape.Default; Straight = true;
            AccessibleRole = AccessibleRole.Table;
        }

        /// <summary>What a screen reader reads as the grid's value: the selected byte - its address and value in hex ("--" not read).</summary>
        internal override string AccValue
        {
            get
            {
                if (_selected < 0) return "";
                int b = _dump != null ? _dump.At(_selected) : -1;
                return "0x" + _selected.ToString("X2", System.Globalization.CultureInfo.InvariantCulture) + ": " + (b >= 0 ? b.ToString("X2", System.Globalization.CultureInfo.InvariantCulture) : "--");
            }
        }

        /// <summary>The size that shows every cell of a 256-byte memory at its natural size (a header row and column included).</summary>
        public static Size NaturalSize { get { return new Size(Theme.S(CellW * 17), Theme.S(CellH * 17)); } }

        /// <summary>Shows a dump, the changes to mark in it and the addresses that change by themselves (null: none).</summary>
        public void ShowDump(MemoryDump dump, IList<MemoryChange> changes, HashSet<int> restless)
        {
            _dump = dump;
            _changes.Clear();
            if (changes != null) foreach (MemoryChange c in changes) _changes[c.Address] = c;
            _restless = restless ?? new HashSet<int>();
            if (_dump == null || _selected >= _dump.Bytes.Length) _selected = -1;
            Invalidate();
        }

        /// <summary>The selected address, -1 for none. Setting it raises no event.</summary>
        public int Selected
        {
            get { return _selected; }
            set { if (value == _selected) return; _selected = value; Invalidate(); }
        }

        /// <summary>How many bytes the grid shows (16 to a row): the dump's, or 256 empty cells before the first read. (It was called Size16.)</summary>
        int ByteCount { get { return _dump != null ? _dump.Bytes.Length : 256; } }
        int Rows { get { return Math.Max(1, (ByteCount + 15) / 16); } }

        /// <summary>A cell's rectangle: column 0 and row 0 are the headers, so byte a sits in column a % 16 + 1, row a / 16 + 1.</summary>
        RectangleF CellOf(int column, int row)
        {
            float cw = Width / 17f, ch = Height / (float)(Rows + 1);
            return new RectangleF(column * cw, row * ch, cw, ch);
        }

        RectangleF RectOf(int address) { return CellOf(address % 16 + 1, address / 16 + 1); }

        int CellAt(Point p)
        {
            if (_dump == null) return -1;
            float cw = Width / 17f, ch = Height / (float)(Rows + 1);
            int col = (int)(p.X / cw) - 1, row = (int)(p.Y / ch) - 1;
            if (col < 0 || col > 15 || row < 0) return -1;
            int a = row * 16 + col;
            return a < ByteCount ? a : -1;
        }

        void Select(int address)
        {
            if (address < 0 || address >= ByteCount || address == _selected) return;
            _selected = address;
            Invalidate();
            NotifyAccessibility(AccessibleEvents.ValueChange);
            if (SelectedChanged != null) SelectedChanged(this, EventArgs.Empty);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = CellAt(e.Location);
            if (h != _hover) { _hover = h; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hover >= 0) { _hover = -1; Invalidate(); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            Focus();
            Select(CellAt(e.Location));
        }

        /// <summary>The arrows move the selection - without Alt: a key with Alt is the window's.</summary>
        protected override bool IsInputKey(Keys keyData)
        {
            if ((keyData & Keys.Alt) != 0) return base.IsInputKey(keyData);
            switch (keyData & Keys.KeyCode)
            {
                case Keys.Left: case Keys.Right: case Keys.Up: case Keys.Down: return true;
            }
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (_dump == null || e.Alt) return;
            int a = _selected;   // nothing selected: the first cell, whichever key (below)
            switch (e.KeyCode)
            {
                case Keys.Left: a -= 1; break;
                case Keys.Right: a += 1; break;
                case Keys.Up: a -= 16; break;
                case Keys.Down: a += 16; break;
                default: return;
            }
            if (_selected < 0) a = 0;
            if (a >= 0 && a < ByteCount) Select(a);
            e.Handled = true;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            if (_dump == null)
            {
                if (!string.IsNullOrEmpty(EmptyText)) UiUtil.DrawPlaceholder(g, EmptyText, Theme.Body, ClientRectangle, Theme.TextDim);   // wrapped and centred: a narrow grid cut it on one line
                return;
            }
            float ch = Height / (float)(Rows + 1);
            Font mono = Theme.Mono(Math.Max(8.0, Math.Min(12.0, ch / Theme.Scale * 0.62)));
            // the headers: the column's low digit on top, the row's address on the left
            for (int c = 0; c < 16; c++)
                UiUtil.DrawText(g, c.ToString("X"), mono, Rectangle.Round(CellOf(c + 1, 0)), Theme.TextMuted, UiUtil.TfCenter);
            for (int r = 0; r < Rows; r++)
                UiUtil.DrawText(g, (r * 16).ToString("X2"), mono, Rectangle.Round(CellOf(0, r + 1)), Theme.TextMuted, UiUtil.TfCenter);
            for (int a = 0; a < ByteCount; a++) DrawCell(g, a, mono);
        }

        void DrawCell(Graphics g, int a, Font mono)
        {
            RectangleF r = RectOf(a);
            RectangleF box = RectangleF.Inflate(r, -Theme.SF(1.5), -Theme.SF(1.5));
            int b = _dump.At(a);
            MemoryChange c;
            bool changed = _changes.TryGetValue(a, out c);
            bool restless = _restless.Contains(a);
            Color fill = Color.Empty, text = b < 0 ? Theme.TextMuted : Theme.TextDim;
            if (changed && !c.Restless)
            {
                // a change that followed the user's switch: full red when steady, paler when it was seen once
                fill = c.Steady ? Theme.Accent : Theme.Mix(Theme.Panel2, Theme.Accent, 0.55);
                text = Color.White;
            }
            else if (changed)
            {
                fill = Theme.Mix(Theme.Panel2, Theme.Warn, 0.22);
                text = Theme.Warn;
            }
            else if (restless) text = Theme.Mix(Theme.TextDim, Theme.Warn, 0.7);
            if (a == _hover && fill.IsEmpty) fill = Theme.Panel3;
            if (!fill.IsEmpty) Theme.FillRoundRect(g, box, Theme.SF(3), fill);
            if (a == _selected) Theme.DrawRoundRect(g, box, Theme.SF(3), Theme.Selection, Theme.SF(1.5));
            UiUtil.DrawText(g, MemoryDump.Hex2(b), mono, Rectangle.Round(r), text, UiUtil.TfCenter);
        }
    }
}
