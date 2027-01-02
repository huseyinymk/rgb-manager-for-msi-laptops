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
    /// Editor of the Shortcut guide's own lists: one row per list - its color, the keys that are held, how many keys
    /// light and for which program, a button that opens its dialog (ShortcutDialog) and one that removes it - and a button
    /// that adds one. Every change hands out a fresh JSON-shaped list. Sets its own height. UI thread only.
    /// </summary>
    public class ShortcutListEditor : Panel
    {
        class Row { public ShortcutList List; public ColorSwatch Color; public DarkLabel Text; public DarkButton Edit; public IconButton Remove; }

        readonly ZoneInfo _zone;
        readonly List<Row> _rows = new List<Row>();
        readonly DarkButton _add;
        bool _layouting, _binding;

        public event EventHandler ListsChanged;      // live (color drag)
        public event EventHandler ListsCommitted;    // final

        public ShortcutListEditor(ZoneInfo zone)
        {
            _zone = zone;
            BackColor = Theme.Panel;
            _add = new DarkButton(L.T("Add list")); _add.Small = true; _add.AutoSizeToText = true;
            _add.Click += delegate { Open(null); };
            Controls.Add(_add);
        }

        /// <summary>Loads the lists of a layer (null = none).</summary>
        public void SetLists(List<object> lists)
        {
            _binding = true;
            try
            {
                foreach (Row r in _rows) RemoveControls(r);
                _rows.Clear();
                if (lists != null) foreach (object o in lists) { ShortcutList l = ShortcutList.From(o); if (l != null) AddRow(l); }
            }
            finally { _binding = false; }
            Relayout();
        }

        public List<object> GetLists()
        {
            var lists = new List<object>();
            foreach (Row r in _rows) lists.Add(r.List.ToObject());
            return lists;
        }

        void RemoveControls(Row r) { foreach (Control c in new Control[] { r.Color, r.Text, r.Edit, r.Remove }) { Controls.Remove(c); c.Dispose(); } }

        void AddRow(ShortcutList list)
        {
            var r = new Row(); r.List = list;
            r.Color = new ColorSwatch(); r.Color.Size = Theme.SZ(44, 28); r.Color.SetColorSilent(Theme.FromHex(list.Color, Color.White));
            r.Color.ColorChanged += delegate { if (_binding) return; r.List.Color = Theme.ToHex(r.Color.Color); Raise(false); };
            r.Color.ColorCommitted += delegate { if (_binding) return; r.List.Color = Theme.ToHex(r.Color.Color); Raise(true); };
            r.Text = new DarkLabel(); r.Text.AutoSize = false; r.Text.TextAlign = ContentAlignment.MiddleLeft;
            r.Edit = new DarkButton(L.T("Edit")); r.Edit.Small = true; r.Edit.AutoSizeToText = true;
            r.Edit.Click += delegate { Open(r); };
            r.Remove = new IconButton(ButtonGlyph.Trash, L.T("Remove this list"));
            r.Remove.Click += delegate { _rows.Remove(r); RemoveControls(r); Relayout(); Raise(true); };
            Say(r);
            Controls.Add(r.Color); Controls.Add(r.Text); Controls.Add(r.Edit); Controls.Add(r.Remove);
            _rows.Add(r);
        }

        /// <summary>"Ctrl + Shift" of a combination.</summary>
        static string Held(int held)
        {
            var names = new List<string>();
            for (int n = 0; n < Names.Length; n++) if ((held & 1 << n) != 0) names.Add(Names[n]);
            return string.Join(" + ", names.ToArray());
        }
        internal static readonly string[] Names = { "Ctrl", "Shift", "Alt", "AltGr", "Win" };   // as ShortcutList.HeldNames

        static void Say(Row r)
        {
            string keys = L.Count(r.List.Keys.Count, "1 key", "{0} keys");
            r.Text.Text = Held(r.List.Held) + ": " + (r.List.Program.Length > 0 ? keys + ", " + r.List.Program : keys);
            r.Text.HelpText = r.Text.Text;
        }

        /// <summary>The dialog of one list: a row's, or a new one (null).</summary>
        void Open(Row r)
        {
            ShortcutList made = ShortcutDialog.Show(this, _zone, r != null ? r.List : new ShortcutList());
            // the panel was bound anew while the dialog was open (a profile the schedule switched on), as in ColorSwatch.OpenPicker:
            // its answer went into the settings of the layer that is shown now, whatever effect that one has
            if (made == null || IsDisposed) return;
            if (r == null) AddRow(made);
            else { r.List = made; r.Color.SetColorSilent(Theme.FromHex(made.Color, Color.White)); Say(r); }
            Relayout(); Raise(true);
        }

        void Raise(bool commit)
        {
            if (ListsChanged != null) ListsChanged(this, EventArgs.Empty);
            if (commit && ListsCommitted != null) ListsCommitted(this, EventArgs.Empty);
        }

        public override Size GetPreferredSize(Size proposedSize) { return new Size(proposedSize.Width > 0 ? proposedSize.Width : Width, _rows.Count * Theme.S(34) + Theme.S(38)); }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Relayout(); }

        void Relayout()
        {
            if (_layouting) return;
            _layouting = true;
            try
            {
                int rowH = Theme.S(34), gap = Theme.S(6), w = ClientSize.Width, y = 0;
                foreach (Row r in _rows)
                {
                    r.Color.Location = new Point(0, y + (rowH - r.Color.Height) / 2);
                    r.Remove.Location = new Point(w - r.Remove.Width, y + (rowH - r.Remove.Height) / 2);
                    r.Edit.Location = new Point(r.Remove.Left - gap - r.Edit.Width, y + (rowH - r.Edit.Height) / 2);
                    r.Text.SetBounds(r.Color.Right + gap, y, Math.Max(Theme.S(20), r.Edit.Left - gap - r.Color.Right - gap), rowH);
                    y += rowH;
                }
                _add.Location = new Point(0, y + Theme.S(4));
                _add.Enabled = _rows.Count < ShortcutList.MostLists;
                int h = y + Theme.S(38);
                if (Height != h) Height = h;
            }
            finally { _layouting = false; }
        }
    }
}
