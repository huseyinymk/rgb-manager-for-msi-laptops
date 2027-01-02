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
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// Color swatch button: [Label] [color box] [#hex]. Click opens ColorPickerPopup below it.
    /// ColorChanged fires live while picking; ColorCommitted once when the popup closes (also after cancel,
    /// with the restored initial color).
    /// </summary>
    public class ColorSwatch : PushControl
    {
        Color _color = Color.Red;
        string _label = "";
        bool _picking, _externalSet;

        public event EventHandler ColorChanged;
        public event EventHandler ColorCommitted;

        public ColorSwatch()
        {
            Size = Theme.SZ(120, 28);
        }

        public Color Color
        {
            get { return _color; }
            set
            {
                if (_color.ToArgb() == value.ToArgb()) return;
                _color = value;
                Invalidate();
                if (ColorChanged != null) ColorChanged(this, EventArgs.Empty);
            }
        }

        public void SetColorSilent(Color c) { _color = c; if (_picking) _externalSet = true; Invalidate(); }
        /// <summary>A swatch with a label is as wide as its three parts: in 200 px, French "Couleur de peinture" left the color's code "#FF…".</summary>
        public string Label
        {
            get { return _label ?? ""; }
            set { _label = value; if (Label.Length > 0) Width = SwatchRect.Right + Theme.S(8) + UiUtil.Measure("#DDDDDD", Theme.Mono(12)).Width + Theme.S(4); Invalidate(); }
        }

        // a screen reader names the swatch by its label and reads its color
        internal override string AccName { get { return Label; } }
        internal override string AccValue { get { return Theme.ToHex(_color); } }

        /// <summary>The room the label takes before the color box (0 without a label).</summary>
        int LabelWidth { get { return Label.Length == 0 ? 0 : UiUtil.Measure(Label, Theme.Body).Width + Theme.S(10); } }

        Rectangle SwatchRect
        {
            get
            {
                int h = Math.Min(Height, Theme.S(24));
                int w = Theme.S(40);
                return new Rectangle(LabelWidth, (Height - h) / 2, w, h);
            }
        }

        void OpenPicker()
        {
            if (_picking || !Enabled) return;
            _picking = true;
            _externalSet = false;
            Color initial = _color;
            Invalidate();
            // OpenPicker runs from OnMouseUp, i.e. before the window releases the mouse capture of this control. The
            // picker pumps a nested message loop, so without this the first click inside the popup would be
            // delivered to the swatch and the popup's filter would take it for an outside click and close.
            Capture = false;
            Color? result = null;
            try
            {
                result = ColorPickerPopup.Pick(this, SwatchRect, initial, delegate(Color c)
                {
                    if (c.ToArgb() != _color.ToArgb()) { _color = c; Invalidate(); if (ColorChanged != null) ColorChanged(this, EventArgs.Empty); }
                });
            }
            finally { _picking = false; }
            // A disposed swatch belongs to a binding that was replaced while the picker was open (nested message loop);
            // an externally set color means the owner reloaded. In both cases the picker's result is stale: do not commit it.
            if (IsDisposed || _externalSet) { _externalSet = false; if (!IsDisposed) Invalidate(); return; }
            if (result.HasValue)
            {
                if (result.Value.ToArgb() != _color.ToArgb()) { _color = result.Value; if (ColorChanged != null) ColorChanged(this, EventArgs.Empty); }
            }
            else if (_color.ToArgb() != initial.ToArgb())
            {
                _color = initial;
                if (ColorChanged != null) ColorChanged(this, EventArgs.Empty);
            }
            Invalidate();
            if (ColorCommitted != null) ColorCommitted(this, EventArgs.Empty);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Left && ClientRectangle.Contains(e.Location)) OpenPicker();
        }

        /// <summary>Space opens the picker; Enter too - but in a dialog with a button Enter presses, Enter is that button's (PushControl).</summary>
        protected override void Push() { OpenPicker(); }
        protected override bool EnterGoesToTheDialog { get { return true; } }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            bool en = Enabled;
            int lw = LabelWidth;
            if (lw > 0) UiUtil.DrawText(g, Label, Theme.Body, new Rectangle(0, 0, lw - Theme.S(6), Height), en ? Theme.Text : Theme.TextMuted, UiUtil.TfLeft);
            Rectangle sr = SwatchRect;
            var rf = new RectangleF(sr.X + 0.5f, sr.Y + 0.5f, sr.Width - 1, sr.Height - 1);
            float rad = Theme.SF(5);
            Theme.FillRoundRect(g, rf, rad, en ? _color : Theme.Mix(_color, Theme.Panel, 0.6));
            Color border = _picking ? Theme.Accent2 : Theme.Mix(Theme.Border, Theme.BorderLight, HoverT);
            Theme.DrawRoundRect(g, rf, rad, border, Theme.SF(1));
            int tx = sr.Right + Theme.S(8);   // the hex value beside the swatch
            UiUtil.DrawText(g, Theme.ToHex(_color).ToUpperInvariant(), Theme.Mono(12), new Rectangle(tx, 0, Math.Max(0, Width - tx), Height), en ? Theme.TextDim : Theme.TextMuted, UiUtil.TfLeft);
        }
    }

    /// <summary>
    /// Non-modal color picker popup. Use the static Pick(): it shows the popup below the anchor, pumps messages until it
    /// closes and returns the chosen color, or null when cancelled (Escape / Cancel). Clicking outside or losing focus
    /// accepts the current color. The live callback is invoked on every change (and with the initial color on cancel).
    /// </summary>
    public class ColorPickerPopup : PopupWindow
    {
        // logical layout
        const int Pad = 12, SvW = 224, SvH = 150, HueH = 14, RowGap = 8, PresetSize = 16, W = 248;

        static readonly Color[] Presets = new Color[]
        {
            Color.FromArgb(255, 0, 0), Color.FromArgb(255, 128, 0), Color.FromArgb(255, 255, 0), Color.FromArgb(0, 255, 0),
            Color.FromArgb(0, 255, 255), Color.FromArgb(0, 128, 255), Color.FromArgb(0, 0, 255), Color.FromArgb(128, 0, 255),
            Color.FromArgb(255, 0, 255), Color.FromArgb(255, 0, 128), Color.FromArgb(255, 255, 255), Color.FromArgb(0, 0, 0)
        };

        readonly Action<Color> _live;
        readonly Color _initial;
        Color _current;
        double _h, _s, _v;
        Bitmap _svBmp, _hueBmp;
        int[] _buf;
        double _svBmpHue = -1;
        bool _dragSv, _dragHue, _syncing, _accepted;
        int _hoverPreset = -1;
        // Enter as a button reads it (PressKeys): the Enter that opened the picker - on a color
        // list, on a swatch -, still held as the picker comes, is no acceptance until it has come up. Its first repeat
        // accepted the color and closed the picker, and on a color list the next repeat opened it again
        readonly PressKeys _pressKeys = new PressKeys();

        readonly DarkTextBox _hex;
        readonly NumberBox _r, _g, _b;
        readonly DarkButton _ok, _cancel;

        Rectangle SvRect { get { return new Rectangle(Theme.S(Pad), Theme.S(Pad), Theme.S(SvW), Theme.S(SvH)); } }
        Rectangle HueRect { get { return new Rectangle(Theme.S(Pad), Theme.S(Pad + SvH + RowGap), Theme.S(SvW), Theme.S(HueH)); } }
        int Row1Y { get { return Theme.S(Pad + SvH + RowGap + HueH + RowGap); } }          // swatches + hex
        int Row2Y { get { return Row1Y + Theme.S(28 + RowGap); } }                          // R G B
        int Row3Y { get { return Row2Y + Theme.S(28 + RowGap); } }                          // presets
        int Row4Y { get { return Row3Y + Theme.S(PresetSize + RowGap + 2); } }              // buttons
        Rectangle OldSwatch { get { return new Rectangle(Theme.S(Pad), Row1Y, Theme.S(34), Theme.S(28)); } }
        Rectangle NewSwatch { get { return new Rectangle(Theme.S(Pad + 34), Row1Y, Theme.S(34), Theme.S(28)); } }

        ColorPickerPopup(Color initial, Action<Color> live) : base(true)
        {
            _live = live;
            _initial = initial;
            _current = initial;
            KeyPreview = true;
            ColorMath.RgbToHsv(initial.R, initial.G, initial.B, out _h, out _s, out _v);
            Size = new Size(Theme.S(W), Row4Y + Theme.S(28 + Pad));

            _hex = new DarkTextBox();
            _hex.Font = Theme.Mono(12.5);
            _hex.UpperCase = true;
            _hex.MaxLength = 7;
            int hexX = Theme.S(Pad + 34 + 34 + 10);
            // centred in its row at the height it sizes itself to (the inputs' 28 px; PreferredHeight is still the font's)
            _hex.SetBounds(hexX, Row1Y + (Theme.S(28) - _hex.Height) / 2, Theme.S(W - Pad) - hexX, _hex.Height);
            _hex.TextChanged += OnHexChanged;
            Controls.Add(_hex);

            _r = MakeNumber(0); _g = MakeNumber(1); _b = MakeNumber(2);

            _cancel = new DarkButton(L.T("Cancel")); _cancel.Small = true;
            _cancel.SetBounds(Theme.S(W - Pad - 70), Row4Y, Theme.S(70), Theme.S(28));
            _cancel.Click += delegate { _accepted = false; Dismiss(PopupCloseReason.Programmatic); };
            _ok = new DarkButton(L.T("OK")); _ok.Primary = true; _ok.Small = true;
            _ok.SetBounds(Theme.S(W - Pad - 70 - 6 - 64), Row4Y, Theme.S(64), Theme.S(28));
            _ok.Click += delegate { _accepted = true; Dismiss(PopupCloseReason.Programmatic); };
            Controls.Add(_ok); Controls.Add(_cancel);   // as they stand, left to right: Tab walks them as the eye reads them

            Dismissed += OnDismissedInternal;
            SyncControls();
        }

        NumberBox MakeNumber(int idx)
        {
            int colW = Theme.S(SvW) / 3;
            int x = Theme.S(Pad) + idx * colW;
            var lbl = new DarkLabel();
            lbl.Text = idx == 0 ? "R" : idx == 1 ? "G" : "B";
            lbl.Dim = true; lbl.AutoSize = false;
            lbl.SetBounds(x, Row2Y, Theme.S(14), Theme.S(28));
            Controls.Add(lbl);
            var nb = new NumberBox();
            nb.Minimum = 0; nb.Maximum = 255; nb.Decimals = 0;
            nb.SetBounds(x + Theme.S(14), Row2Y, colW - Theme.S(20), Theme.S(28));
            nb.ValueChanged += OnRgbChanged;
            Controls.Add(nb);
            return nb;
        }

        /// <summary>Shows the picker below anchorClientRect (in anchor client coordinates) and returns the final color, or null when cancelled.</summary>
        public static Color? Pick(Control anchor, Rectangle anchorClientRect, Color initial, Action<Color> live)
        {
            ColorPickerPopup p = null;
            try
            {
                p = new ColorPickerPopup(initial, live);
                p.ShowAt(anchor, anchorClientRect);
                p.RunUntilClosed();
                return p._accepted ? (Color?)p._current : null;
            }
            catch
            {
                if (p != null) p.Dismiss(PopupCloseReason.Programmatic);
                return null;
            }
        }

        void OnDismissedInternal(object s, PopupClosedEventArgs e)
        {
            if (e.Reason == PopupCloseReason.Escape) _accepted = false;
            else if (e.Reason != PopupCloseReason.Programmatic) _accepted = true;
            if (!_accepted && _current.ToArgb() != _initial.ToArgb()) FireLive(_initial);
        }

        /// <summary>
        /// Enter accepts the color - from the color field, the hex box, the R G B boxes and OK.
        /// The picker sees every key first (KeyPreview): a focused button is left its own Enter now - it accepted the
        /// color on a focused Cancel too, the opposite of what the button says -, and a number typed into R, G or B is
        /// made final first (clamped: "300" is 255), as its own Enter would have done: the color went out without it.
        /// </summary>
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode != Keys.Enter || e.Handled) return;
            if (!_pressKeys.Down(Keys.Enter)) { e.Handled = true; e.SuppressKeyPress = true; return; }   // a held Enter's repeat, or the one that opened the picker
            Control focused = UiUtil.FocusedLeaf(this);
            if (focused is DarkButton) return;   // it presses itself
            NumberBox nb = NumberBox.Of(focused);
            if (nb != null) nb.Commit();
            e.Handled = true; e.SuppressKeyPress = true; _accepted = true; Dismiss(PopupCloseReason.Programmatic);
        }

        /// <summary>Enter coming up: the next Enter is a press (KeyPreview: the picker sees it first).</summary>
        protected override void OnKeyUp(KeyEventArgs e)
        {
            base.OnKeyUp(e);
            _pressKeys.Up(e.KeyCode);
        }

        /// <summary>The picker has the focus: an Enter that is down now - the one that opened it - is no press until it has come up.</summary>
        protected override void OnTakenFocus() { _pressKeys.Got(); }

        // ---- color state ----
        void FireLive(Color c)
        {
            if (_live == null) return;
            try { _live(c); } catch { }
        }

        void ApplyHsv(bool fromRgb)
        {
            if (!fromRgb)   // from R G B / hex the color is already exact: a round trip through HSV could move it by one step
            {
                byte[] rgb = new byte[3];
                ColorMath.HsvToRgb(_h, _s, _v, rgb, 0);
                _current = Color.FromArgb(rgb[0], rgb[1], rgb[2]);
            }
            SyncControls();
            Invalidate(false);
            FireLive(_current);
        }

        void SetFromRgb(Color c)
        {
            if (c.ToArgb() == _current.ToArgb()) return;
            _current = c;
            double h, s, v;
            ColorMath.RgbToHsv(c.R, c.G, c.B, out h, out s, out v);
            if (s > 0 && v > 0) _h = h;     // keep the hue for greys
            _s = s; _v = v;
            ApplyHsv(true);
        }

        void SyncControls()
        {
            if (_syncing) return;
            _syncing = true;
            try
            {
                string hex = Theme.ToHex(_current).ToUpperInvariant();
                if (_hex.Text != hex && !(_hex.Focused && Theme.FromHex(_hex.Text, Color.Empty).ToArgb() == _current.ToArgb())) _hex.Text = hex;
                _r.SetValueSilent(_current.R); _g.SetValueSilent(_current.G); _b.SetValueSilent(_current.B);
            }
            finally { _syncing = false; }
        }

        void OnHexChanged(object s, EventArgs e)
        {
            if (_syncing) return;
            string t = _hex.Text.Trim();
            if (t.Length == 6 && t[0] != '#') t = "#" + t;
            if (t.Length != 7) return;
            Color c = Theme.FromHex(t, Color.Empty);
            if (c.IsEmpty) return;
            SetFromRgb(Color.FromArgb(c.R, c.G, c.B));
        }

        void OnRgbChanged(object s, EventArgs e)
        {
            if (_syncing) return;
            SetFromRgb(Color.FromArgb((int)_r.Value, (int)_g.Value, (int)_b.Value));
        }

        // ---- bitmaps ----
        void EnsureBitmaps()
        {
            Rectangle sv = SvRect;
            if (_svBmp == null || _svBmp.Width != sv.Width || _svBmp.Height != sv.Height) { if (_svBmp != null) _svBmp.Dispose(); _svBmp = new Bitmap(sv.Width, sv.Height); _svBmpHue = -1; }
            if (_svBmpHue != _h) { RenderSv(); _svBmpHue = _h; }
            Rectangle hr = HueRect;
            if (_hueBmp == null || _hueBmp.Width != hr.Width || _hueBmp.Height != hr.Height) { if (_hueBmp != null) _hueBmp.Dispose(); _hueBmp = new Bitmap(hr.Width, hr.Height); RenderHue(); }
        }

        void RenderSv()
        {
            int w = _svBmp.Width, h = _svBmp.Height;
            if (_buf == null || _buf.Length < w * h) _buf = new int[w * h];
            byte[] pure = new byte[3];
            ColorMath.HsvToRgb(_h, 1, 1, pure, 0);
            double pr = pure[0] / 255.0, pg = pure[1] / 255.0, pb = pure[2] / 255.0;
            double dw = w > 1 ? 1.0 / (w - 1) : 0, dh = h > 1 ? 1.0 / (h - 1) : 0;
            for (int y = 0; y < h; y++)
            {
                double v = 1.0 - y * dh;
                int row = y * w;
                for (int x = 0; x < w; x++)
                {
                    double s = x * dw;
                    int r = (int)(255 * v * (1 - s * (1 - pr)) + 0.5);
                    int g = (int)(255 * v * (1 - s * (1 - pg)) + 0.5);
                    int b = (int)(255 * v * (1 - s * (1 - pb)) + 0.5);
                    _buf[row + x] = (255 << 24) | (r << 16) | (g << 8) | b;
                }
            }
            _svBmp.SetPixels(_buf);
        }

        void RenderHue()
        {
            int w = _hueBmp.Width, h = _hueBmp.Height;
            int[] buf = new int[w * h];
            byte[] rgb = new byte[3];
            for (int x = 0; x < w; x++)
            {
                ColorMath.HsvToRgb(360.0 * x / Math.Max(1, w - 1), 1, 1, rgb, 0);
                int px = (255 << 24) | (rgb[0] << 16) | (rgb[1] << 8) | rgb[2];
                for (int y = 0; y < h; y++) buf[y * w + x] = px;
            }
            _hueBmp.SetPixels(buf);
        }

        // ---- mouse ----
        Rectangle PresetRect(int i)
        {
            int size = Theme.S(PresetSize);
            int gap = (Theme.S(SvW) - Presets.Length * size) / (Presets.Length - 1);
            return new Rectangle(Theme.S(Pad) + i * (size + gap), Row3Y, size, size);
        }

        int PresetAt(Point p)
        {
            for (int i = 0; i < Presets.Length; i++) if (PresetRect(i).Contains(p)) return i;
            return -1;
        }

        void SvFromPoint(Point p)
        {
            Rectangle sv = SvRect;
            double s = (p.X - sv.X) / (double)Math.Max(1, sv.Width - 1);
            double v = 1.0 - (p.Y - sv.Y) / (double)Math.Max(1, sv.Height - 1);
            _s = ColorMath.Clamp01(s); _v = ColorMath.Clamp01(v);
            ApplyHsv(false);
        }

        void HueFromPoint(Point p)
        {
            Rectangle hr = HueRect;
            double h = 360.0 * (p.X - hr.X) / Math.Max(1, hr.Width - 1);
            _h = Math.Max(0, Math.Min(359.999, h));
            ApplyHsv(false);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            if (SvRect.Contains(e.Location)) { _dragSv = true; Capture = true; SvFromPoint(e.Location); }
            else if (HueRect.Contains(e.Location)) { _dragHue = true; Capture = true; HueFromPoint(e.Location); }
            else if (OldSwatch.Contains(e.Location)) { SetFromRgb(_initial); }
            else
            {
                int i = PresetAt(e.Location);
                if (i >= 0) SetFromRgb(Presets[i]);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_dragSv) { SvFromPoint(e.Location); return; }
            if (_dragHue) { HueFromPoint(e.Location); return; }
            int hp = PresetAt(e.Location);
            if (hp != _hoverPreset) { _hoverPreset = hp; Invalidate(false); }
            Cursor = (SvRect.Contains(e.Location) || HueRect.Contains(e.Location) || hp >= 0 || OldSwatch.Contains(e.Location)) ? CursorShape.Hand : CursorShape.Default;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            // the left button's release ends the drag it began - not another button's
            if ((_dragSv || _dragHue) && e.Button == MouseButtons.Left) { _dragSv = _dragHue = false; Capture = false; }
        }

        /// <summary>The capture went away in the middle of a drag: without this the color went on following the mouse with no button held.</summary>
        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture) _dragSv = _dragHue = false;
        }

        // ---- paint ----
        protected override void OnPaintBackground(PaintEventArgs e) { e.Graphics.Clear(Theme.Panel); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            EnsureBitmaps();
            Rectangle sv = SvRect, hr = HueRect;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            // where the window runs from right to left the two fields run with it, as the marks on them do: turned once more
            GraphicsState s = g.Straight(sv); g.DrawImageUnscaled(_svBmp, sv.X, sv.Y); g.Restore(s);
            s = g.Straight(hr); g.DrawImageUnscaled(_hueBmp, hr.X, hr.Y); g.Restore(s);

            using (var dark = new Pen(Color.FromArgb(160, 0, 0, 0), Theme.SF(1)))
            using (var light = new Pen(Color.White, Theme.SF(1.5)))
            {
                g.DrawRectangle(dark, sv.X - 1, sv.Y - 1, sv.Width + 1, sv.Height + 1);
                g.DrawRectangle(dark, hr.X - 1, hr.Y - 1, hr.Width + 1, hr.Height + 1);
                // SV marker
                float mx = sv.X + (float)(_s * (sv.Width - 1)), my = sv.Y + (float)((1 - _v) * (sv.Height - 1));
                float mr = Theme.SF(6);
                g.DrawEllipse(dark, mx - mr - 1, my - mr - 1, 2 * mr + 2, 2 * mr + 2);
                g.DrawEllipse(light, mx - mr, my - mr, 2 * mr, 2 * mr);
                // hue marker
                float hx = hr.X + (float)(_h / 360.0 * (hr.Width - 1));
                g.DrawRectangle(dark, hx - Theme.SF(3), hr.Y - Theme.SF(2), Theme.SF(6), hr.Height + Theme.SF(4));
                g.DrawRectangle(light, hx - Theme.SF(2), hr.Y - Theme.SF(1), Theme.SF(4), hr.Height + Theme.SF(2));
            }

            // old / new swatches
            Rectangle os = OldSwatch, ns = NewSwatch;
            float rad = Theme.SF(5);
            using (var p = Theme.RoundRect(new RectangleF(os.X + 0.5f, os.Y + 0.5f, os.Width + ns.Width - 1, os.Height - 1), rad))
            {
                GraphicsState was = g.Save();
                g.SetClip(p, CombineMode.Intersect);
                using (var b = new SolidBrush(_initial)) g.FillRectangle(b, os);
                using (var b = new SolidBrush(_current)) g.FillRectangle(b, ns);
                g.Restore(was);
                using (var pen = new Pen(Theme.BorderLight, Theme.SF(1))) g.DrawPath(pen, p);
            }

            // presets
            for (int i = 0; i < Presets.Length; i++)
            {
                Rectangle pr = PresetRect(i);
                var rf = new RectangleF(pr.X + 0.5f, pr.Y + 0.5f, pr.Width - 1, pr.Height - 1);
                Theme.FillRoundRect(g, rf, Theme.SF(3), Presets[i]);
                Theme.DrawRoundRect(g, rf, Theme.SF(3), i == _hoverPreset ? Color.White : Theme.BorderLight, Theme.SF(1));
            }

            using (var pen = new Pen(Theme.BorderLight, 1)) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_svBmp != null) { _svBmp.Dispose(); _svBmp = null; }
                if (_hueBmp != null) { _hueBmp.Dispose(); _hueBmp = null; }
            }
            base.Dispose(disposing);
        }
    }
}
