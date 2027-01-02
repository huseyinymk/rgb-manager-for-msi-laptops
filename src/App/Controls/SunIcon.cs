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
    /// Brightness symbol next to the main slider: a sun whose disc, ray length and color follow Level (0..1), or, while the main
    /// brightness follows the screen's (Follows), a small screen with that sun in it. At 0 it is struck through by a diagonal line
    /// (lights off). A click raises Toggled (the owner switches between 0 and the previous brightness); held for HoldMs it raises
    /// Held instead - as soon as the time is over, with the button still down, so that the eye sees what it did. UI thread only.
    /// </summary>
    public class SunIcon : PushControl
    {
        const int HoldMs = 600;
        static readonly Color SunColor = Color.FromArgb(255, 192, 48);
        double _level = 1.0;
        bool _follows, _wasHeld;
        readonly Timer _hold = new Timer { Interval = HoldMs };
        Fade _screen;      // 0 = the sun, 1 = the screen

        public event EventHandler Toggled;
        /// <summary>The symbol was held down for a moment.</summary>
        public event EventHandler Held;

        public SunIcon()
        {
            Size = Theme.SZ(30, 30);
            _hold.Tick += delegate
            {
                _hold.Stop();
                _wasHeld = true;   // the click that ends this press is none
                EventHandler h = Held; if (h != null) h(this, EventArgs.Empty);
            };
        }

        protected override void Dispose(bool disposing) { if (disposing) _hold.Dispose(); base.Dispose(disposing); }

        /// <summary>0..1 brightness shown by the symbol.</summary>
        public double Level
        {
            get { return _level; }
            set
            {
                double v = double.IsNaN(value) ? 0 : (value < 0 ? 0 : (value > 1 ? 1 : value));
                if (Math.Abs(v - _level) < 0.001) return;
                _level = v;
                Invalidate();
            }
        }

        /// <summary>The main brightness follows the screen's: the symbol is a screen.</summary>
        public bool Follows
        {
            get { return _follows; }
            set
            {
                if (_follows == value) return;
                _follows = value;
                if (_screen == null) _screen = new Fade(this, value ? 0 : 1);
                _screen.To(value ? 1 : 0, Motion.Switch);
                Invalidate();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            _wasHeld = false;
            if (e.Button == MouseButtons.Left) { _hold.Stop(); _hold.Start(); }
        }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _hold.Stop(); }
        protected override void OnMouseCaptureChanged(EventArgs e) { base.OnMouseCaptureChanged(e); if (!Capture) _hold.Stop(); }

        protected override void OnClick(EventArgs e)
        {
            _hold.Stop();
            base.OnClick(e);
            if (_wasHeld) { _wasHeld = false; return; }
            RaiseToggled();
        }

        /// <summary>Space / Enter: Toggled, as a click (PushControl) - without a Click.</summary>
        protected override void Push() { RaiseToggled(); }

        void RaiseToggled()
        {
            EventHandler h = Toggled;
            if (h != null) h(this, EventArgs.Empty);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            float cx = Width / 2f, cy = Height / 2f;
            double screen = _screen != null ? _screen.Value : _follows ? 1 : 0;
            bool on = _level > 0.005;
            if (screen < 1) DrawSun(g, cx, cy, 1 - screen, on);
            if (screen > 0) DrawScreen(g, cx, cy, screen, on);
        }

        Color At(Color c, double shown) { return Theme.WithAlpha(Theme.Mix(c, Color.White, 0.2 * HoverT), (int)Math.Round(255 * shown)); }   // the hover look comes and goes over a moment

        void DrawSun(Graphics g, float cx, float cy, double shown, bool on)
        {
            double lv = _level;
            if (on) { Sun(g, cx, cy, At(Theme.Mix(Theme.TextDim, SunColor, 0.35 + 0.65 * lv), shown), Theme.SF(3.6 + 2.6 * lv), Theme.SF(2.2), Theme.SF(1.2 + 3.6 * lv), Theme.SF(1.6)); return; }
            float r = Theme.SF(5.5);
            using (var pen = new Pen(At(Theme.TextMuted, shown), Theme.SF(1.5))) g.DrawEllipse(pen, cx - r, cy - r, 2 * r, 2 * r);
            Strike(g, cx, cy, At(Theme.TextMuted, shown));
        }

        /// <summary>The screen keeps its color whatever the brightness: it says where the brightness comes from; the sun in it says how much.</summary>
        void DrawScreen(Graphics g, float cx, float cy, double shown, bool on)
        {
            Color line = At(on ? Theme.TextDim : Theme.TextMuted, shown);
            float w = Theme.SF(25), h = Theme.SF(17), x = cx - w / 2, y = cy - Theme.SF(10.5);
            using (var pen = new Pen(line, Theme.SF(1.6)))
            using (GraphicsPath frame = Theme.RoundRect(new RectangleF(x, y, w, h), Theme.SF(3)))
            {
                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                g.DrawPath(pen, frame);
                g.DrawLine(pen, cx, y + h, cx, y + h + Theme.SF(3));
                g.DrawLine(pen, cx - Theme.SF(5), y + h + Theme.SF(3.4), cx + Theme.SF(5), y + h + Theme.SF(3.4));
            }
            if (on) Sun(g, cx, y + h / 2, At(SunColor, shown), Theme.SF(1.8 + 1.4 * _level), Theme.SF(1.2), Theme.SF(0.4 + 1.5 * _level), Theme.SF(1.2));
            else Strike(g, cx, cy, line);
        }

        static void Sun(Graphics g, float cx, float cy, Color c, float disc, float gap, float ray, float width)
        {
            using (var b = new SolidBrush(c)) g.FillEllipse(b, cx - disc, cy - disc, 2 * disc, 2 * disc);
            float inner = disc + gap, outer = inner + ray;
            using (var pen = new Pen(c, width))
            {
                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                for (int i = 0; i < 8; i++)
                {
                    double a = i * Math.PI / 4;
                    g.DrawLine(pen, cx + (float)(inner * Math.Cos(a)), cy + (float)(inner * Math.Sin(a)), cx + (float)(outer * Math.Cos(a)), cy + (float)(outer * Math.Sin(a)));
                }
            }
        }

        static void Strike(Graphics g, float cx, float cy, Color c)
        {
            float r = Theme.SF(8);
            using (var pen = new Pen(c, Theme.SF(1.5))) { pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round; g.DrawLine(pen, cx - r, cy + r, cx + r, cy - r); }
        }
    }
}
