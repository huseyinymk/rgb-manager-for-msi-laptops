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
    /// On/off switch (40 x 22 logical px) with an optional label drawn to its left — or, with SwitchFirst, to its
    /// right, so a column of switches lines up on the left edge whatever their labels say. Click / Space / Enter toggles.
    /// As a Box it is a square to tick: a switch acts at once, a box is a choice that a button beside it carries out.
    /// </summary>
    public class ToggleSwitch : PushControl
    {
        bool _checked, _switchFirst, _unavailable, _box;
        Fade _pos;                 // where the knob is: 0 = off .. 1 = on (it slides)
        string _label = "";

        public event EventHandler CheckedChanged;
        /// <summary>Raised instead of a flip while Unavailable is set (a click, Space or Enter).</summary>
        public event EventHandler UnavailableClick;

        /// <summary>
        /// true: the switch is drawn dimmed, like a disabled one, but stays clickable and never flips - a click raises
        /// UnavailableClick instead, so a feature the app cannot offer right now (administrator rights) explains
        /// itself when it is tried, rather than sitting grey without a word.
        /// </summary>
        public bool Unavailable { get { return _unavailable; } set { if (_unavailable == value) return; _unavailable = value; Invalidate(); } }

        public ToggleSwitch()
        {
            AutoSize = true;
            Size = Theme.SZ(40, 22);
            AccessibleRole = AccessibleRole.CheckButton;   // on or off, for a screen reader
        }

        public ToggleSwitch(string label) : this() { Label = label; }

        // a screen reader names the switch by its label and hears whether it is on
        internal override string AccName { get { return Label; } }
        internal override AccessibleStates AccStates { get { return _checked ? AccessibleStates.Checked : AccessibleStates.None; } }
        internal override string AccAction { get { return L.T("Toggle"); } }

        public bool Checked
        {
            get { return _checked; }
            set
            {
                if (_checked == value) return;
                SlideTo(value);
                if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty);
            }
        }

        /// <summary>Sets Checked without raising CheckedChanged, the knob at its place at once: a page showing its data.</summary>
        public void SetCheckedSilent(bool value) { bool was = _checked; _checked = value; if (_pos != null) _pos.Jump(value ? 1.0 : 0.0); Invalidate(); if (was != value) NotifyAccessibility(AccessibleEvents.StateChange); }

        /// <summary>
        /// Sets Checked without raising CheckedChanged, the knob sliding as after a click: a
        /// switch that the user's click elsewhere turns - one of two that exclude each other ("Follow the main brightness"
        /// and "Follow the screen brightness": switching one on switches the other off), "Lights on" as an effect is
        /// applied, one put back when what it asked for was refused. SetCheckedSilent made the one that went off jump there
        /// while the clicked one slid.
        /// </summary>
        public void SlideTo(bool value)
        {
            if (_checked == value) return;
            _checked = value;
            if (_pos == null) _pos = new Fade(this, value ? 0.0 : 1.0);   // from where it was drawn (no fade yet: at its value)
            _pos.To(value ? 1.0 : 0.0, Motion.Switch);
            Invalidate();
            NotifyAccessibility(AccessibleEvents.StateChange);
        }

        /// <summary>UI shots: where the knob is drawn now, 0 = off .. 1 = on (a slide under way is between the two).</summary>
        internal double TestKnob { get { return _pos != null ? _pos.Value : (_checked ? 1.0 : 0.0); } }

        /// <summary>The text beside the switch; set by the constructor alone (its open setter was the type's own use only).</summary>
        public string Label
        {
            get { return _label ?? ""; }
            private set { _label = value; Fit(); Invalidate(); }
        }

        /// <summary>true: the switch sits at the left edge and the label follows it (a settings list); false (default): the label first, the switch at the right edge.</summary>
        public bool SwitchFirst { get { return _switchFirst; } set { _switchFirst = value; Invalidate(); } }

        /// <summary>true: a square to tick at the left edge, its label after it.</summary>
        public bool Box { set { _box = value; if (value) _switchFirst = true; Fit(); Invalidate(); } }
        int MarkWidth { get { return Theme.S(_box ? 20 : 40); } }

        void Fit() { if (AutoSize) { Size s = GetPreferredSize(Size.Empty); if (Size != s) Size = s; } }

        /// <summary>Sizes an auto-sized switch to its label again - after the scale changed (the page's rescale).</summary>
        public void Refit() { Fit(); Invalidate(); }
        protected override void OnAutoSizeChanged(EventArgs e) { Fit(); base.OnAutoSizeChanged(e); }

        public override Size GetPreferredSize(Size proposedSize)
        {
            int w = MarkWidth;
            if (Label.Length > 0) w += UiUtil.Measure(Label, Theme.Body).Width + Theme.S(10);
            return new Size(w, Theme.S(22));
        }

        public void Toggle()
        {
            if (!Enabled) return;
            if (_unavailable) { EventHandler h = UnavailableClick; if (h != null) h(this, EventArgs.Empty); return; }
            Checked = !Checked;
        }

        protected override void OnClick(EventArgs e) { base.OnClick(e); Toggle(); }

        /// <summary>Space flips the switch; Enter too - but in a dialog with a button Enter presses, Enter is that button's (PushControl).</summary>
        protected override void Push() { Toggle(); }
        protected override bool EnterGoesToTheDialog { get { return true; } }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            bool en = Enabled && !_unavailable;   // unavailable: the disabled look, still clickable
            int sw = MarkWidth, sh = _box ? sw : Theme.S(22);
            int sx = _switchFirst ? 0 : Width - sw;
            int sy = (Height - sh) / 2;
            if (Label.Length > 0)
            {
                Rectangle lr = _switchFirst ? new Rectangle(sw + Theme.S(10), 0, Math.Max(0, Width - sw - Theme.S(10)), Height) : new Rectangle(0, 0, Math.Max(0, sx - Theme.S(6)), Height);
                UiUtil.DrawText(g, Label, Theme.Body, lr, en ? Theme.Text : Theme.TextMuted, UiUtil.TfLeft);
            }

            var track = new RectangleF(sx + 0.5f, sy + 0.5f, sw - 1, sh - 1);
            float rad = (sh - 1) / 2f;
            // k = where the knob is on its way (0 off .. 1 on), h = how much of the hover look shows: the track's
            // color, its outline and the knob follow them instead of jumping
            double k = _pos != null ? _pos.Value : (_checked ? 1.0 : 0.0), h = en ? HoverT : 0;
            Color fill = !en ? Theme.Mix(Theme.Panel2, Theme.AccentDim, k)
                             : Theme.Mix(Theme.Mix(Theme.Panel2, Theme.Panel3, h), Theme.Mix(Theme.Accent, Theme.AccentHover, h), k);
            Theme.FillRoundRect(g, track, rad, fill);
            if (_box)
            {
                Theme.FillRoundRect(g, track, Theme.SF(4), fill);
                Theme.DrawRoundRect(g, track, Theme.SF(4), Theme.Mix(en ? Theme.Mix(Theme.BorderLight, Theme.TextDim, h) : Theme.Border, fill, k), Theme.SF(1));
                if (k > 0.01)
                    using (var pen = new Pen(Theme.WithAlpha(en ? Color.White : Theme.TextMuted, (int)Math.Round(255 * k)), Theme.SF(2)))
                    {
                        var low = new PointF(sx + sw * 0.43f, sy + sh * 0.70f);
                        GraphicsState s = g.Straight(new RectangleF(sx, sy, sw, sh));   // a check mark is the same in every language
                        g.DrawLine(pen, sx + sw * 0.25f, sy + sh * 0.52f, low.X, low.Y);
                        g.DrawLine(pen, low.X, low.Y, sx + sw * 0.76f, sy + sh * 0.32f);
                        g.Restore(s);
                    }
                return;
            }
            int edgeAlpha = en ? (int)Math.Round(255 * (1 - k)) : 255;   // the outline belongs to the "off" look
            if (edgeAlpha > 2) Theme.DrawRoundRect(g, track, rad, Theme.WithAlpha(en ? Theme.Mix(Theme.Border, Theme.BorderLight, h) : Theme.Border, edgeAlpha), Theme.SF(1));

            float d = sh - Theme.SF(6);
            float ty = sy + (sh - d) / 2f;
            float tx = sx + Theme.SF(3) + (float)((sw - d - Theme.SF(6)) * k);
            Color thumb = !en ? Theme.TextMuted : Theme.Mix(Theme.TextDim, Color.White, k);
            using (var b = new SolidBrush(thumb)) g.FillEllipse(b, tx, ty, d, d);
        }
    }
}
