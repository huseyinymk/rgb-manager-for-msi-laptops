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
using RgbManagerForMsiLaptops.Ui;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// Horizontal slider: [Label] ──●──── [value unit]. Row height 28 logical px.
    /// ValueChanged fires continuously (drag, keys, wheel); ValueCommitted on mouse-up / key-up / wheel / reset - only
    /// when the user changed the value since the last ValueCommitted (as NumberBox does). A press on the knob takes the
    /// knob where it is; a press beside it moves the value there.
    /// UI thread only.
    /// </summary>
    public class SliderControl : DarkControl
    {
        double _min = 0, _max = 100, _step = 1, _value = 0, _default = double.NaN;
        int _fixedLabelW, _fixedValueW;
        string _label = "", _unit = "";
        bool _drag, _keyDirty, _hoverThumb;
        // The user changed the value since the last ValueCommitted. Every mouse-up after a press
        // committed, changed or not: a click on the knob asked the main slider's "Apply the main value to it anyway?"
        // and made an edit of a zone page (Unsaved changes, an undo step, Redo gone) out of nothing.
        bool _edited;
        int _grab;   // the pointer's distance from the knob's centre when the drag took the knob (0: the press moved the value to it)
        int _wheelAcc;
        Fade _grow;
        // The measured widths of the label and value columns. They were measured anew on every access - sixteen
        // TextRenderer.MeasureText calls per mouse move of a drag (the track is asked for by the hit test and three
        // times by the paint), and a gaming mouse reports a thousand moves a second. -1 = measure again.
        int _labelW = -1, _valueW = -1;
        double _metricsScale;

        public event EventHandler ValueChanged;
        public event EventHandler ValueCommitted;

        public SliderControl() : base(true)
        {
            DoubleClicks = true;   // a double-click puts the slider back to its default (DarkControl switches the style off for everything that acts on a click)
            Cursor = CursorShape.Hand;
            Size = Theme.SZ(240, 28);
            AccessibleRole = AccessibleRole.Slider;
        }

        // a screen reader names the slider by its label and reads its value as the slider shows it
        internal override string AccName { get { return Label; } }
        internal override string AccValue { get { return FormatValue(_value); } }

        public double Minimum { get { return _min; } set { _min = value; if (_max < _min) _max = _min; _valueW = -1; SetValueCore(_value, false); Invalidate(); } }
        public double Maximum { get { return _max; } set { _max = value; if (_min > _max) _min = _max; _valueW = -1; SetValueCore(_value, false); Invalidate(); } }
        /// <summary>Snap increment (0 = continuous).</summary>
        public double Step { get { return _step; } set { _step = value < 0 ? 0 : value; _valueW = -1; Invalidate(); } }
        /// <summary>Value restored by double-click. NaN = no reset.</summary>
        public double DefaultValue { get { return _default; } set { _default = value; } }
        public string Label { get { return _label ?? ""; } set { _label = value; _labelW = -1; Invalidate(); } }
        /// <summary>The unit of the value: an id of RgbManagerForMsiLaptops.Engine.ValueUnits ("%", "s", "keys"), shown as the language writes it (FormatValue).</summary>
        public string Unit { get { return _unit ?? ""; } set { _unit = value; _valueW = -1; Invalidate(); } }
        /// <summary>
        /// Width of the label column in logical px (0 = as wide as the label). A group of sliders given the same value
        /// gets tracks of the same length whatever their labels say (Settings › Color correction).
        /// </summary>
        public int FixedLabelWidth { get { return _fixedLabelW; } set { _fixedLabelW = Math.Max(0, value); Invalidate(); } }
        /// <summary>Width of the value column in logical px (0 = as wide as the widest value); see FixedLabelWidth.</summary>
        public int FixedValueWidth { get { return _fixedValueW; } set { _fixedValueW = Math.Max(0, value); Invalidate(); } }

        public double Value { get { return _value; } }

        /// <summary>Sets the value without raising events (binding).</summary>
        public void SetValueSilent(double v) { _value = Snap(v); Invalidate(); }

        /// <summary>
        /// The decimals the value is shown with: as many as the step has (1 → 0, 0.5 → 1, 0.05 → 2), 2 for a continuous
        /// slider. A Decimals property that set them by hand went: nothing set it.
        /// </summary>
        int EffectiveDecimals
        {
            get
            {
                if (_step <= 0) return 2;
                for (int i = 0; i <= 4; i++)
                {
                    double s = _step * Math.Pow(10, i);
                    if (Math.Abs(s - Math.Round(s)) < 1e-6) return i;
                }
                return 4;
            }
        }

        double Snap(double v)
        {
            if (double.IsNaN(v)) v = _min;
            // a half step up, not to the even step (2.5 snapped to 2, 3.5 to 4)
            if (_step > 0) v = _min + Math.Round((v - _min) / _step, MidpointRounding.AwayFromZero) * _step;
            v = Math.Round(v, 6);
            if (v < _min) v = _min;
            if (v > _max) v = _max;
            return v;
        }

        void SetValueCore(double v, bool raise)
        {
            v = Snap(v);
            if (v == _value) return;
            _value = v;
            Invalidate();
            NotifyAccessibility(AccessibleEvents.ValueChange);
            if (raise && ValueChanged != null) ValueChanged(this, EventArgs.Empty);
        }

        /// <summary>A change the user made (mouse, keys, wheel, the double-click reset): raises ValueChanged, and the next Commit commits it.</summary>
        void Edit(double v)
        {
            double before = _value;
            SetValueCore(v, true);
            if (_value != before) _edited = true;
        }

        /// <summary>ValueCommitted - when the user changed the value since the last one (Edit); a gesture that changed nothing commits nothing.</summary>
        void Commit()
        {
            if (!_edited) return;
            _edited = false;
            if (ValueCommitted != null) ValueCommitted(this, EventArgs.Empty);
        }

        /// <summary>
        /// The value as the slider shows it: its decimals, its unit (an id of RgbManagerForMsiLaptops.Engine.ValueUnits) - both as the language
        /// writes them (L.Num: "0,16 sn", "%20" in Turkish). It wrote every value with a dot, "%" and
        /// "°" glued to it and the other units untranslated after a space: "0.16 s" under the Turkish pack's "0,16 sn". The
        /// loop self-test reads it (reflection).
        /// </summary>
        string FormatValue(double v) { return L.Num(v, "F" + EffectiveDecimals, Unit); }

        // ---- layout ----
        int ThumbR { get { return Theme.S(7); } }

        /// <summary>The cached widths belong to one DPI scale (Theme.Body is another font after a change of it).</summary>
        void CheckMetrics()
        {
            if (_metricsScale == Theme.Scale) return;
            _metricsScale = Theme.Scale; _labelW = -1; _valueW = -1;
        }

        int LabelWidth
        {
            get
            {
                if (_fixedLabelW > 0) return Theme.S(_fixedLabelW);
                CheckMetrics();
                if (_labelW < 0) _labelW = Label.Length == 0 ? 0 : UiUtil.Measure(Label, Theme.Body).Width + Theme.S(10);
                return _labelW;
            }
        }

        int ValueWidth
        {
            get
            {
                if (_fixedValueW > 0) return Theme.S(_fixedValueW);
                CheckMetrics();
                if (_valueW < 0)
                {
                    // the widest of the two ends: a value never leaves [min, max] (Snap). "-max" was
                    // measured too - a value the slider never shows, which widened the column by a minus sign for nothing
                    int a = UiUtil.Measure(FormatValue(_max), Theme.Body).Width;
                    int b = UiUtil.Measure(FormatValue(_min), Theme.Body).Width;
                    _valueW = Math.Max(a, b) + Theme.S(8);
                }
                return _valueW;
            }
        }

        Rectangle TrackRect
        {
            get
            {
                int x0 = LabelWidth + ThumbR;
                int x1 = Width - ValueWidth - ThumbR;
                if (x1 < x0 + Theme.S(10)) x1 = x0 + Theme.S(10);
                int h = Theme.S(4);
                return new Rectangle(x0, (Height - h) / 2, x1 - x0, h);
            }
        }

        double Fraction { get { return _max > _min ? (_value - _min) / (_max - _min) : 0; } }

        int ThumbX { get { Rectangle t = TrackRect; return t.X + (int)Math.Round(t.Width * Fraction); } }

        /// <summary>true when x is over the knob (with a little margin): the hover look, and a press that takes the knob.</summary>
        bool OnThumb(int x) { return Math.Abs(x - ThumbX) <= ThumbR + Theme.S(2); }

        double ValueFromX(int x)
        {
            Rectangle t = TrackRect;
            double f = t.Width > 0 ? (x - t.X) / (double)t.Width : 0;
            if (f < 0) f = 0; if (f > 1) f = 1;
            return _min + f * (_max - _min);
        }

        // ---- mouse ----
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || !Enabled) return;
            Focus();
            _drag = true; Capture = true;
            ShowGrow();
            // a press on the knob takes it where it is - the value stays, and a drag moves it by as
            // much as the pointer moves; a press beside it moves the value there. The value went to the pointer on every
            // press: a click on the knob a few pixels off its centre changed it (51 to 63 around a knob at 57, measured on
            // the 190 px main slider), and the first click of the double-click reset was an edit of its own.
            if (OnThumb(e.X)) _grab = e.X - ThumbX;
            else { _grab = 0; Edit(ValueFromX(e.X)); }
        }

        /// <summary>The knob grows a little under the pointer and while it is dragged - over a moment, not at once.</summary>
        void ShowGrow()
        {
            bool on = (_hoverThumb || _drag) && Enabled;
            if (_grow == null) { if (!on) return; _grow = new Fade(this, 0.0); }
            _grow.To(on ? 1.0 : 0.0, on ? Motion.HoverIn : Motion.HoverOut);
        }

        /// <summary>The pointer left over the knob: no mouse-move follows that could take the hover look away (it stayed until the pointer came back).</summary>
        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoverThumb) { _hoverThumb = false; ShowGrow(); Invalidate(); }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_drag) { Edit(ValueFromX(e.X - _grab)); return; }
            bool ht = OnThumb(e.X);
            if (ht != _hoverThumb) { _hoverThumb = ht; ShowGrow(); Invalidate(); }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_drag && e.Button == MouseButtons.Left) { _drag = false; Capture = false; ShowGrow(); Commit(); }
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (_drag && !Capture) { _drag = false; ShowGrow(); Commit(); }
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button != MouseButtons.Left || double.IsNaN(_default)) return;
            _drag = false; Capture = false; ShowGrow();
            Edit(_default);
            Commit();
        }

        /// <summary>The wheel only changes the value while the slider has focus; otherwise the message bubbles to the parent (panel scrolling).</summary>
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (!Enabled || !Focused) { base.OnMouseWheel(e); return; }
            e.Handled = true;
            double step = _step > 0 ? _step : (_max - _min) / 100.0;
            int notches = MouseEventArgs.Notches(ref _wheelAcc, e.Delta);   // a touchpad's small steps add up to a notch first
            if (notches != 0)
            {
                Edit(_value + notches * step);
                Commit();
            }
            base.OnMouseWheel(e);
        }

        // ---- keyboard ----
        /// <summary>The arrows and the paging keys move the value - without Alt: a key with Alt is the window's.</summary>
        protected override bool IsInputKey(Keys keyData)
        {
            if ((keyData & Keys.Alt) != 0) return base.IsInputKey(keyData);
            switch (keyData & Keys.KeyCode)
            {
                case Keys.Left: case Keys.Right: case Keys.Up: case Keys.Down:
                case Keys.Home: case Keys.End: case Keys.PageUp: case Keys.PageDown:
                    return true;
            }
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Alt) return;   // (a key with Alt is the window's: IsInputKey)
            double step = _step > 0 ? _step : (_max - _min) / 100.0;
            double big = Math.Max(step, (_max - _min) / 10.0);
            double v = _value;
            switch (Onward(e.KeyCode))
            {
                case Keys.Left: case Keys.Down: v -= step; break;
                case Keys.Right: case Keys.Up: v += step; break;
                case Keys.PageDown: v -= big; break;
                case Keys.PageUp: v += big; break;
                case Keys.Home: v = _min; break;
                case Keys.End: v = _max; break;
                default: return;
            }
            e.Handled = true;
            _keyDirty = true;
            Edit(v);
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            base.OnKeyUp(e);
            if (_keyDirty) { _keyDirty = false; Commit(); }
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            if (_keyDirty) { _keyDirty = false; Commit(); }
        }

        // ---- paint ----
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            bool en = Enabled;
            int lw = LabelWidth;
            if (lw > 0)
                UiUtil.DrawText(g, Label, Theme.Body, new Rectangle(0, 0, lw - Theme.S(6), Height), en ? Theme.Text : Theme.TextMuted, UiUtil.TfLeft);

            Rectangle t = TrackRect;
            float rad = t.Height / 2f;
            Theme.FillRoundRect(g, new RectangleF(t.X - ThumbR, t.Y, t.Width + 2 * ThumbR, t.Height), rad, en ? Theme.Panel3 : Theme.Panel2);
            int tx = ThumbX;
            float fillW = tx - (t.X - ThumbR);
            if (fillW > 0)
                Theme.FillRoundRect(g, new RectangleF(t.X - ThumbR, t.Y, fillW, t.Height), rad, en ? Theme.Accent : Theme.AccentDim);

            float r = ThumbR;
            if (en && _grow != null) r += Theme.SF(1) * (float)_grow.Value;
            float cy = t.Y + t.Height / 2f;
            using (var b = new SolidBrush(en ? Theme.Text : Theme.TextMuted)) g.FillEllipse(b, tx - r, cy - r, 2 * r, 2 * r);
            using (var p = new Pen(en ? Theme.Mix(Theme.Bg, Theme.Accent, PressT) : Theme.Border, Theme.SF(1.5))) g.DrawEllipse(p, tx - r, cy - r, 2 * r, 2 * r);

            int vw = ValueWidth;
            UiUtil.DrawText(g, FormatValue(_value), Theme.Body, new Rectangle(Width - vw, 0, vw, Height), en ? Theme.Text : Theme.TextMuted, UiUtil.TfRight);
        }
    }
}
