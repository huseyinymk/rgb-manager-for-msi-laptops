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
using System.Drawing;
using System.Globalization;
using RgbManagerForMsiLaptops.Ui;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// The app's text box: dark, with the rounded frame of its other inputs (a box of many lines has a plain one), as high as its
    /// font needs at the current scale. Text, caret and selection are the toolkit's (TextBox); until then Windows' edit
    /// control drew them, and half of this class kept that control's square white frame away.
    /// </summary>
    public class DarkTextBox : TextBox
    {
        readonly bool _ready;   // the constructor has run: until then the base class sizes the box

        public DarkTextBox()
        {
            BackColor = Theme.Panel2; ForeColor = Theme.Text; Font = Theme.Body;
            SelectionColor = Theme.Accent2; PlaceholderColor = Theme.TextMuted; BarColor = Theme.BorderLight;
            _ready = true;
            Fit();
        }

        /// <summary>false: the box stands in a control that draws the frame around it (NumberBox).</summary>
        protected virtual bool Framed { get { return true; } }
        public override bool Multiline { get { return base.Multiline; } set { base.Multiline = value; Fit(); } }
        /// <summary>The text shown in gray while the box is empty (null = none).</summary>
        public string Placeholder { get { return PlaceholderText; } set { PlaceholderText = value; Invalidate(); } }
        /// <summary>The height of a line of text with nothing around it.</summary>
        public int PreferredHeight { get { return Font.Height + 1; } }

        int BoxHeight { get { return Framed ? Math.Max(Theme.S(28), Font.Height + Theme.S(8)) : PreferredHeight; } }

        void Fit()
        {
            if (!_ready) return;
            TextInset = Multiline ? new Padding(Theme.S(4) + 1) : Framed ? new Padding(Theme.S(6), 0, Theme.S(6), 0) : Padding.Empty;
            if (!Multiline && Height != BoxHeight) Height = BoxHeight;
        }

        protected override void SetBoundsCore(int x, int y, int w, int h) { base.SetBoundsCore(x, y, w, _ready && !Multiline ? BoxHeight : h); }
        protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); Fit(); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            if (!Framed) { base.OnPaintBackground(e); return; }
            Color line = Focused ? Theme.BorderLight : Enabled ? Theme.Border : Theme.Panel3;
            var box = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            float rad = Multiline ? 0 : Theme.SF(5);   // a NumberBox's
            Theme.FillRoundRect(e.Graphics, box, rad, BackColor);
            Theme.DrawRoundRect(e.Graphics, box, rad, line, Theme.SF(1));
        }
    }

    /// <summary>
    /// Numeric entry: text box + spinner arrows. Value is clamped to Minimum..Maximum and rounded to Decimals (a half
    /// away from zero: 2.5 is 3, as one expects: .NET's default rounds a half to the even
    /// number, and 2.5 became 2 while 3.5 became 4). ValueChanged fires live while typing (only for parseable, in-range
    /// text) and on arrows/wheel/commit; ValueCommitted once an edit is final (Enter, leaving the box, arrows, wheel,
    /// spinner) and only when a ValueChanged preceded it — owners that snapshot / write on commit do so once per edit,
    /// not per keystroke. Setting Minimum, Maximum or Decimals clamps the value silently and shows it (Reclamp).
    /// </summary>
    public class NumberBox : DarkControl
    {
        readonly DarkTextBox _tb;
        double _value, _min = 0, _max = 100, _step = 1;
        int _decimals;
        bool _updating;
        bool _hoverSpin;
        bool _pendingCommit;   // a ValueChanged was raised since the last ValueCommitted

        public event EventHandler ValueChanged;
        public event EventHandler ValueCommitted;

        /// <summary>The box the number is typed in: the number box draws the frame around it and its arrows.</summary>
        sealed class BareTextBox : DarkTextBox { protected override bool Framed { get { return false; } } }

        public NumberBox() : base(false)
        {
            Size = Theme.SZ(72, 28);
            _tb = new BareTextBox();
            _tb.TextAlign = HorizontalAlignment.Right;
            _tb.Text = "0";
            _tb.TextChanged += OnTbTextChanged;
            _tb.KeyDown += OnTbKeyDown;
            _tb.Leave += delegate { Commit(); };
            _tb.GotFocus += delegate { Invalidate(); };
            _tb.LostFocus += delegate { Invalidate(); };
            _tb.MouseWheel += OnTbWheel;
            Controls.Add(_tb);
            Layout2();
            AccessibleRole = AccessibleRole.SpinButton;   // (the text box inside has a role of its own)
        }

        /// <summary>What a screen reader reads as the box's value: the number as it shows it.</summary>
        internal override string AccValue { get { return _tb.Text; } }

        public double Minimum { get { return _min; } set { _min = value; Reclamp(); } }
        public double Maximum { get { return _max; } set { _max = value; Reclamp(); } }

        /// <summary>
        /// The value within a new range or decimals, shown at once - silently, as the slider's
        /// range does: Minimum and Maximum raised ValueChanged and left an edit "pending", so leaving the box untouched
        /// committed a change nobody made, and the box went on showing the old number (Value 50, Maximum 10: the value 10,
        /// the box "50"). Every owner set Decimals or the value afterwards, which hid it.
        /// </summary>
        void Reclamp()
        {
            _value = Clamp(_value);
            Refresh2();
        }
        /// <summary>Increment used by the arrows / wheel (default 1).</summary>
        public double Step { get { return _step; } set { _step = value; } }
        /// <summary>
        /// true: the arrows and the wheel land on whole multiples of Step - a value between two of them goes to the
        /// next one in that direction (Minimum and Maximum stay reachable). For a minimum that is off the step's grid:
        /// a frame's 17 ms with a step of 50 goes up to 50, not to 67, and 50 goes down to 17.
        /// </summary>
        public bool SnapToStep { get; set; }
        public int Decimals { get { return _decimals; } set { _decimals = Math.Max(0, Math.Min(6, value)); Reclamp(); } }

        public double Value
        {
            get { return _value; }
            set { SetValue(value, true); Refresh2(); }
        }

        /// <summary>Sets the value without raising ValueChanged (and drops any edit waiting for its ValueCommitted).</summary>
        public void SetValueSilent(double v)
        {
            v = Clamp(v);
            _value = v;
            _pendingCommit = false;
            Refresh2();
        }

        double Clamp(double v)
        {
            if (double.IsNaN(v)) v = _min;
            v = Math.Round(v, _decimals, MidpointRounding.AwayFromZero);   // (a half up, not to the even number)
            if (v < _min) v = _min;
            if (v > _max) v = _max;
            return v;
        }

        void SetValue(double v, bool raise)
        {
            v = Clamp(v);
            if (v == _value) return;
            _value = v;
            if (!raise) return;
            _pendingCommit = true;
            if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
        }

        void RaiseCommitted()
        {
            if (!_pendingCommit) return;
            _pendingCommit = false;
            if (ValueCommitted != null) ValueCommitted(this, EventArgs.Empty);
        }

        /// <summary>
        /// At least this many digits before the point, with leading zeros (0 = as many as the number has).
        /// The minute of a time of day: the schedule dialog showed 22:00 as "22 : 0".
        /// </summary>
        public int IntegerDigits { get { return _integerDigits; } set { _integerDigits = Math.Max(0, Math.Min(9, value)); Refresh2(); } }
        int _integerDigits;

        /// <summary>
        /// The value as the box shows it, with the language's decimal mark (L.Num: "0,50" in Turkish).
        /// It was written with a dot in every language: a Turkish "0,5" typed into the box came back as "0.50", and the
        /// program step boxes showed "0.16" right under their help text's "0,16 sn".
        /// </summary>
        string Format(double v)
        {
            if (_integerDigits <= 0) return L.Num(v, "F" + _decimals);
            return L.Num(v, new string('0', _integerDigits) + (_decimals > 0 ? "." + new string('0', _decimals) : ""));
        }

        void Refresh2()
        {
            if (_updating) return;
            _updating = true;
            try { string s = Format(_value); if (_tb.Text != s) _tb.Text = s; }
            finally { _updating = false; }
            Invalidate();
        }

        /// <summary>
        /// The text as a number. A comma and a point both count as the decimal mark, whatever the language shows (Format):
        /// the numeric keypad of a Turkish (German, French...) keyboard types "," and an English one "." - "0,5" used to be
        /// thrown away without a word when the box was left. No thousands separator is read ("1.000" is one; the boxes
        /// show none either). (the same class as the brightness command's) "NaN" is no number either:
        /// it was read, and the clamp made it the minimum - where any other text that is no number leaves the value as it was.
        /// </summary>
        bool TryParseText(out double d)
        {
            string t = (_tb.Text ?? "").Trim().Replace(',', '.');
            return double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out d) && !double.IsInfinity(d) && !double.IsNaN(d);
        }

        /// <summary>The number box a control is or sits in (its own text box has the focus while one types), else null.</summary>
        internal static NumberBox Of(Control c) { return c == null ? null : (c as NumberBox ?? c.Parent as NumberBox); }

        /// <summary>Parses the current text, clamps and rewrites it; raises ValueCommitted when an edit is pending.</summary>
        public void Commit()
        {
            double d;
            if (TryParseText(out d)) SetValue(d, true);
            Refresh2();
            RaiseCommitted();
        }

        void OnTbTextChanged(object sender, EventArgs e)
        {
            if (_updating) return;
            double d;
            if (TryParseText(out d))
            {
                double c = Clamp(d);
                if (c == d) SetValue(d, true);
            }
        }

        void OnTbKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Up) { Nudge(1); e.Handled = true; e.SuppressKeyPress = true; }
            else if (e.KeyCode == Keys.Down) { Nudge(-1); e.Handled = true; e.SuppressKeyPress = true; }
            else if (e.KeyCode == Keys.Enter) { Commit(); _tb.SelectAll(); e.Handled = true; e.SuppressKeyPress = true; }
        }

        int _wheelAcc;   // wheel units not yet turned into a step (MouseEventArgs.Notches)

        void OnTbWheel(object sender, MouseEventArgs e)
        {
            if (!_tb.Focused) return;
            int steps = MouseEventArgs.Notches(ref _wheelAcc, e.Delta);
            if (steps != 0) Nudge(steps);
            e.Handled = true;
        }

        /// <summary>
        /// Moves the value by a number of steps (negative: down) and commits it once. A wheel message can carry several
        /// notches (a fast wheel sends 240 or 360 at once): each is a step, as on a slider (the box
        /// moved one step for all of them).
        /// </summary>
        void Nudge(int steps)
        {
            double step = _step > 0 ? _step : Math.Pow(10, -_decimals);
            int dir = steps > 0 ? 1 : -1;
            double next = _value;
            for (int i = 0; i < Math.Abs(steps); i++)
            {
                if (SnapToStep)
                {
                    // the next multiple of the step in that direction (a value on the grid moves one whole step; the small
                    // margin keeps a value that is on it but for rounding from stepping twice)
                    double cells = next / step, eps = 1e-9;
                    next = (dir > 0 ? Math.Floor(cells + eps) + 1 : Math.Ceiling(cells - eps) - 1) * step;
                }
                else next += dir * step;
                next = Clamp(next);   // each step from the value it lands on: past an end the rest are lost, as the arrows lose them
            }
            SetValue(next, true);
            Refresh2();
            _tb.SelectAll();
            RaiseCommitted();
        }

        int SpinWidth { get { return Theme.S(16); } }

        void Layout2()
        {
            if (_tb == null) return;
            int pad = Theme.S(6);
            int h = _tb.PreferredHeight;
            _tb.SetBounds(pad, Math.Max(1, (Height - h) / 2), Math.Max(10, Width - pad - SpinWidth - Theme.S(2)), h);
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Layout2(); }
        /// <summary>
        /// The text inside takes the box's font: an owner that follows a change of scale gives the
        /// box Theme.Body of the new scale. The inner box had its own font, set once (a TextBox takes no font from its
        /// parent once it has one of its own), and the number stayed at the old size.
        /// </summary>
        protected override void OnFontChanged(EventArgs e)
        {
            base.OnFontChanged(e);
            if (_tb == null) return;   // the base constructor sets the font before the inner box exists
            _tb.Font = Font;
            Layout2();
        }
        protected override void OnEnabledChanged(EventArgs e) { _tb.Enabled = Enabled; base.OnEnabledChanged(e); }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            bool hs = e.X >= Width - SpinWidth;
            if (hs != _hoverSpin) { _hoverSpin = hs; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e) { _hoverSpin = false; base.OnMouseLeave(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            if (e.X >= Width - SpinWidth) { Nudge(e.Y < Height / 2 ? 1 : -1); }
            else _tb.Focus();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (!_tb.Focused) { base.OnMouseWheel(e); return; }
            int steps = MouseEventArgs.Notches(ref _wheelAcc, e.Delta);
            if (steps != 0) Nudge(steps);
            e.Handled = true;
            base.OnMouseWheel(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            RectangleF r = Inset(ClientRectangle, 0.5f);
            float rad = Theme.SF(5);
            Theme.FillRoundRect(g, r, rad, Enabled ? Theme.Panel2 : Theme.Panel);
            Theme.DrawRoundRect(g, r, rad, _tb.Focused ? Theme.BorderLight : Theme.Mix(Theme.Border, Theme.BorderLight, HoverT), Theme.SF(1));
            // spinner
            float sx = Width - SpinWidth;
            Color glyph = Enabled ? (_hoverSpin ? Theme.Text : Theme.TextDim) : Theme.TextMuted;
            float box = Theme.SF(7);
            var up = new RectangleF(sx + (SpinWidth - box) / 2f - Theme.SF(1), Height / 2f - box - Theme.SF(1), box, box);
            var dn = new RectangleF(up.X, Height / 2f + Theme.SF(1), box, box);
            Glyphs.Draw(g, ButtonGlyph.Up, up, glyph, Theme.SF(1.2));
            Glyphs.Draw(g, ButtonGlyph.Down, dn, glyph, Theme.SF(1.2));
        }
    }
}
