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
using System.Globalization;
using RgbManagerForMsiLaptops.Ui;
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// Editor of the step list of a custom hardware program: one row per step with a color swatch, the seconds
    /// and a remove button, plus an "add step" row. The value is the JSON-shaped list used by HwProgramEffect
    /// ([ { color, seconds }, … ]); every change hands out a fresh list. Sets its own height. UI thread only.
    /// </summary>
    public class StepListEditor : Panel
    {
        class Row { public ColorSwatch Color; public NumberBox Seconds; public IconButton Remove; public DarkLabel Index; }

        readonly List<Row> _rows = new List<Row>();
        readonly DarkButton _add;
        readonly DarkLabel _hint;
        int _max = DeviceProgram.MaxSteps;   // a program's steps until the owner sets its own (MaxSteps)
        bool _layouting, _binding;

        public event EventHandler StepsChanged;      // live (color drag)
        public event EventHandler StepsCommitted;    // final (picker closed, seconds edited, add / remove)

        public StepListEditor()
        {
            BackColor = Theme.Panel;
            _add = new DarkButton(L.T("Add step")); _add.Small = true; _add.AutoSizeToText = true;
            _add.Click += delegate { AddStep(); };
            Controls.Add(_add);
            _hint = new DarkLabel(); _hint.Muted = true; _hint.AutoSize = false;
            Controls.Add(_hint);
        }

        public int MaxSteps { get { return _max; } set { _max = Math.Max(1, value); } }

        /// <summary>Loads a JSON-shaped step list (null / empty → the effect's default steps).</summary>
        public void SetSteps(List<object> steps)
        {
            _binding = true;
            try
            {
                foreach (Row r in _rows) { RemoveControls(r); }
                _rows.Clear();
                List<ProgramStep> parsed = HwProgramEffect.ParseSteps(steps ?? HwProgramEffect.DefaultSteps());
                foreach (ProgramStep s in parsed) AddRow(Color.FromArgb(s.R, s.G, s.B), s.Duration * DeviceProgram.UnitSeconds);
            }
            finally { _binding = false; }
            Relayout();
        }

        /// <summary>The current steps as a fresh JSON-shaped list.</summary>
        public List<object> GetSteps()
        {
            var list = new List<object>();
            foreach (Row r in _rows) list.Add(HwProgramEffect.Step(Theme.ToHex(r.Color.Color), Math.Round(r.Seconds.Value, 2)));
            return list;
        }

        void RemoveControls(Row r)
        {
            foreach (Control c in new Control[] { r.Color, r.Seconds, r.Remove, r.Index }) { Controls.Remove(c); c.Dispose(); }   // (its explanation goes with it: Explain)
        }

        void AddRow(Color color, double seconds)
        {
            var r = new Row();
            r.Index = new DarkLabel(); r.Index.Dim = true; r.Index.AutoSize = false; r.Index.TextAlign = ContentAlignment.MiddleRight;
            r.Color = new ColorSwatch(); r.Color.Size = Theme.SZ(120, 28); r.Color.SetColorSilent(color);
            r.Color.ColorChanged += delegate { if (!_binding) Raise(false); };
            r.Color.ColorCommitted += delegate { if (!_binding) Raise(true); };
            // the arrows go in program ticks: an in-device program counts a fade in ticks of 0.16 s (DeviceProgram.TickSeconds,
            // the engine's one program model), and the program is written in whole ticks. At
            // least one tick, and a value typed is put on the nearest tick when it is final - the box shows what is stored and
            // what plays: it took 0 and showed "1.00" as typed, the program played 0.16 and 0.96, and the list read 0.16 and
            // 0.96 when the layer was chosen again (or when another step's color changed, which wrote every step anew)
            r.Seconds = new NumberBox(); r.Seconds.Minimum = DeviceProgram.TickSeconds; r.Seconds.Maximum = DeviceProgram.MaxStepSeconds; r.Seconds.Step = DeviceProgram.TickSeconds; r.Seconds.Decimals = 2; r.Seconds.Size = Theme.SZ(84, 28);
            r.Seconds.SetValueSilent(seconds);
            // live while typing (the preview follows), final on Enter / leave / arrows — one undo snapshot per edit, not per keystroke
            r.Seconds.ValueChanged += delegate { if (_binding) return; UpdateHint(); Raise(false); };
            r.Seconds.ValueCommitted += delegate
            {
                if (_binding) return;
                double ticked = EffectSupport.Units(r.Seconds.Value) * DeviceProgram.UnitSeconds;   // as HwProgramEffect.ParseSteps reads it
                if (Math.Abs(ticked - r.Seconds.Value) > 1e-9) r.Seconds.SetValueSilent(ticked);
                UpdateHint();
                Raise(true);
            };
            // "a program counts": the tick is the program model's (above), which the text told as a
            // fact of "the device" - of the SteelSeries controllers the model was measured on
            r.Seconds.HelpText = L.T("Seconds of the fade to this color, in steps of 0.16.");
            r.Remove = new IconButton(ButtonGlyph.Trash, L.T("Remove this step"));
            Row rr = r;
            r.Remove.Click += delegate { RemoveRow(rr); };
            Controls.Add(r.Index); Controls.Add(r.Color); Controls.Add(r.Seconds); Controls.Add(r.Remove);
            _rows.Add(r);
        }

        void AddStep()
        {
            if (_rows.Count >= _max) return;
            Row last = _rows.Count > 0 ? _rows[_rows.Count - 1] : null;
            AddRow(last != null ? last.Color.Color : Color.Red, last != null ? last.Seconds.Value : 1.0);
            Relayout();
            Raise(true);
        }

        void RemoveRow(Row r)
        {
            if (_rows.Count <= 1) return;   // a program needs at least one step
            _rows.Remove(r);
            RemoveControls(r);
            Relayout();
            Raise(true);
        }

        void Raise(bool commit)
        {
            if (StepsChanged != null) StepsChanged(this, EventArgs.Empty);
            if (commit && StepsCommitted != null) StepsCommitted(this, EventArgs.Empty);
        }

        /// <summary>
        /// The line beside "Add step": the steps of how many, and how long the program is in all - in
        /// the warning color, with the limit, when that is more than a device program holds (DeviceProgram.MaxTotalUnits, 655
        /// s): the program then plays every step shorter in the same proportion (EffectSupport.FitProgram), which nothing
        /// told - each step took 600 s, 16 steps. One text with its numbers.
        /// </summary>
        void UpdateHint()
        {
            int units = 0;
            foreach (Row r in _rows) units += EffectSupport.Units(r.Seconds.Value);   // as the program reads the steps
            bool over = units > DeviceProgram.MaxTotalUnits;
            string total = TriggerEditor.Duration(units * DeviceProgram.UnitSeconds, "0.##");
            string limit = TriggerEditor.Duration(DeviceProgram.MaxTotalUnits * DeviceProgram.UnitSeconds, "0");
            _hint.Text = over ? L.F("{0} / {1} steps, {2} in all - more than a program holds ({3}): each step plays shorter", _rows.Count, _max, total, limit)
                              : L.F("{0} / {1} steps, {2} in all", _rows.Count, _max, total);
            _hint.TextColor = over ? (Color?)Theme.Warn : null;
            _hint.HelpText = over ? L.F("It lasts {0} at the most; a longer one plays shorter.", limit) : null;
        }

        public override Size GetPreferredSize(Size proposedSize)
        {
            int rowH = Theme.S(34);
            int h = _rows.Count * rowH + Theme.S(34) + Theme.S(4);
            return new Size(proposedSize.Width > 0 ? proposedSize.Width : Width, h);
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Relayout(); }

        void Relayout()
        {
            if (_layouting) return;
            _layouting = true;
            try
            {
                int rowH = Theme.S(34), gap = Theme.S(6);
                int w = ClientSize.Width;
                int y = 0;
                for (int i = 0; i < _rows.Count; i++)
                {
                    Row r = _rows[i];
                    int x = 0;
                    r.Index.Text = (i + 1).ToString(CultureInfo.InvariantCulture) + ".";
                    r.Index.SetBounds(x, y, Theme.S(24), rowH); x += Theme.S(24) + gap;
                    r.Color.Location = new Point(x, y + (rowH - r.Color.Height) / 2); x += r.Color.Width + gap;
                    r.Seconds.Location = new Point(x, y + (rowH - r.Seconds.Height) / 2); x += r.Seconds.Width + gap;
                    r.Remove.Location = new Point(x, y + (rowH - r.Remove.Height) / 2);
                    r.Remove.Enabled = _rows.Count > 1;
                    y += rowH;
                }
                _add.Location = new Point(0, y + Theme.S(4));
                _add.Enabled = _rows.Count < _max;
                UpdateHint();
                _hint.SetBounds(_add.Right + gap, y + Theme.S(4), Math.Max(Theme.S(20), w - _add.Right - gap), _add.Height);
                int h = y + Theme.S(34) + Theme.S(4);
                if (Height != h) Height = h;
            }
            finally { _layouting = false; }
        }
    }
}
