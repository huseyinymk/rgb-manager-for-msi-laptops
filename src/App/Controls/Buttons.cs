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
    /// A control that acts on a left click, Space or Enter - the three buttons below, the sun of the
    /// header, the switch and the color swatch: a left press takes the focus, Space and Enter do what the control does
    /// (Push; a button's: PerformClick). A button's Enter is always its own; a control whose EnterGoesToTheDialog says so
    /// leaves Enter to the dialog when the dialog has a button Enter presses (DialogPanel.EnterIsTheDialogs). Each of the
    /// six carried these pieces itself, and a fix to one (a button's Enter) had to be made in every copy.
    /// As a Windows button: Space acts when it comes up and Enter when it goes down, each once a
    /// press - the keyboard's repeat is not a press; neither acts with Alt or Ctrl held (Alt+Space is the window's menu).
    /// </summary>
    public abstract class PushControl : DarkControl
    {
        // Space or Enter is held down: its repeats are no presses. Both acted on every key-down,
        // the keyboard's repeat too - Space held on a focused switch ("Start with Windows", "Run as administrator") flipped
        // it a dozen times a second, each flip saving, writing the startup entry or the task; an arrow button clicked as
        // often. Space acts on its release, as a Windows button does. The flags are the
        // press keys' (PressKeys), which the color list, the drop-down and the color picker read too.
        readonly PressKeys _keys = new PressKeys();

        protected PushControl() : base(true) { Cursor = CursorShape.Hand; AccessibleRole = AccessibleRole.PushButton; }   // (a switch says otherwise)

        /// <summary>A click from code: raises Click when the control is enabled.</summary>
        public void PerformClick() { if (Enabled) OnClick(EventArgs.Empty); }

        /// <summary>A screen reader's default action: what Space does (Push).</summary>
        internal override string AccAction { get { return L.T("Press"); } }
        internal override void AccDo() { Push(); }

        /// <summary>What Space and Enter do: a click (PerformClick) unless the control says otherwise.</summary>
        protected virtual void Push() { PerformClick(); }

        /// <summary>true: in a dialog with a button Enter presses, Enter is that button's (a switch's, a swatch's); false: always this control's (a button's).</summary>
        protected virtual bool EnterGoesToTheDialog { get { return false; } }

        protected override bool IsInputKey(Keys keyData)
        {
            if (keyData == Keys.Space) return true;
            if (keyData == Keys.Enter) return !EnterGoesToTheDialog || !DialogPanel.EnterIsTheDialogs(this);
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Alt || e.Control) return;   // (Alt+Space opens the window's menu: the key is not this control's)
            if (e.KeyCode == Keys.Space) { e.Handled = true; _keys.Down(Keys.Space); }   // acts when it comes up (OnKeyUp)
            else if (e.KeyCode == Keys.Enter)
            {
                e.Handled = true;
                if (_keys.Down(Keys.Enter)) Push();   // the first key-down of a press: not the keyboard's repeat
            }
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            base.OnKeyUp(e);
            if (_keys.Up(e.KeyCode)) { e.Handled = true; Push(); }   // Space that went down here
        }

        /// <summary>A key that is down as the focus comes - the press that closed a dialog this control opened - is no press here until it has come up (PressKeys.Got).</summary>
        protected override void OnGotFocus(EventArgs e)
        {
            _keys.Got();
            base.OnGotFocus(e);
        }

        /// <summary>A key held while the focus goes elsewhere (a dialog its press opened) comes up somewhere else: it is no longer held here.</summary>
        protected override void OnLostFocus(EventArgs e)
        {
            _keys.Lost();
            base.OnLostFocus(e);
        }
    }

    /// <summary>
    /// The press keys of a control - Space, Enter and F4 - read as a Windows button reads them:
    /// Enter and F4 act when they go down and Space when it comes up, once a press - the keyboard's repeat is no
    /// press -; a key held while the focus goes comes up somewhere else (Lost), and one that is down as the focus comes - the
    /// press that closed a picker or a dialog this control had opened, its repeats arriving here now - is no press of this
    /// control until it has come up (Got). The one reading of these keys: PushControl, the color list, the drop-down and the
    /// color picker ask it - and the lists' Enter (DarkListView). PushControl alone had such
    /// flags: Enter held on a color list opened its picker, the picker took the next repeat for its own Enter and closed,
    /// and the repeat after it opened the picker again; Space held on a drop-down opened and closed its list a dozen times
    /// a second. (A dialog's own Enter tells a repeat by its message instead: DialogPanel.ProcessCmdKey.) UI thread only.
    /// </summary>
    internal sealed class PressKeys
    {
        bool _spaceDown, _spaceArmed, _enterDown, _f4Down;   // the key is down; Space went down here (it acts when it comes up)

        /// <summary>A key went down: true when it acts now - Enter's or F4's first key-down of a press. Space never acts as it goes down (Up).</summary>
        public bool Down(Keys code)
        {
            bool first;
            switch (code)
            {
                case Keys.Space:
                    if (!_spaceDown) { _spaceDown = true; _spaceArmed = true; }
                    return false;
                case Keys.Enter: first = !_enterDown; _enterDown = true; return first;
                case Keys.F4: first = !_f4Down; _f4Down = true; return first;
            }
            return false;
        }

        /// <summary>A key came up: true when it acts now - Space that went down while the control had the focus.</summary>
        public bool Up(Keys code)
        {
            switch (code)
            {
                case Keys.Space:
                    bool act = _spaceArmed;
                    _spaceDown = false; _spaceArmed = false;
                    return act;
                case Keys.Enter: _enterDown = false; break;
                case Keys.F4: _f4Down = false; break;
            }
            return false;
        }

        /// <summary>The focus went: a key held now comes up somewhere else.</summary>
        public void Lost() { _spaceDown = false; _spaceArmed = false; _enterDown = false; _f4Down = false; }

        /// <summary>The focus came: a key that is down now is no press here until it has come up.</summary>
        public void Got()
        {
            _spaceDown = Held(Keys.Space); _spaceArmed = false;
            _enterDown = Held(Keys.Enter);
            _f4Down = Held(Keys.F4);
        }

        /// <summary>The key is down as the thread's messages read so far say (GetKeyState: in step with the key-downs and key-ups this control gets).</summary>
        static bool Held(Keys key) { return Application.IsKeyDown(key); }
    }

    /// <summary>Text push button. Primary = accent fill, Danger = red outline (red fill on hover), Small = 26 px high.</summary>
    public class DarkButton : PushControl
    {
        bool _primary, _danger, _small, _autoSizeToText;
        Action<Graphics, RectangleF> _picture;

        public DarkButton(string text) { Size = Theme.SZ(100, 32); Text = text; }

        public bool Primary { get { return _primary; } set { _primary = value; Invalidate(); } }
        public bool Danger { get { return _danger; } set { _danger = value; Invalidate(); } }
        public bool Small { get { return _small; } set { _small = value; Fit(); Invalidate(); } }

        /// <summary>Draws a picture into the square it is given, before the text; null: the text alone.</summary>
        public Action<Graphics, RectangleF> Picture { get { return _picture; } set { _picture = value; Fit(); Invalidate(); } }

        /// <summary>Width follows the text (height stays 32 / 26 logical px).</summary>
        public bool AutoSizeToText
        {
            get { return _autoSizeToText; }
            set { _autoSizeToText = value; AutoSize = value; Fit(); }
        }

        Font CurrentFont { get { return _small ? Theme.Small : Theme.Body; } }
        int LogicalHeight { get { return _small ? 26 : 32; } }
        /// <summary>The picture's side, and what it takes of the width with the gap after it.</summary>
        int PictureSide { get { return Theme.S(LogicalHeight - 10); } }
        int PictureRoom { get { return _picture == null ? 0 : PictureSide + Theme.S(8); } }

        void Fit()
        {
            if (!_autoSizeToText) { if (Height != Theme.S(LogicalHeight)) Height = Theme.S(LogicalHeight); return; }
            Size s = GetPreferredSize(Size.Empty);
            if (Size != s) Size = s;
        }

        protected override void OnTextChanged(EventArgs e) { Fit(); base.OnTextChanged(e); }

        public override Size GetPreferredSize(Size proposedSize)
        {
            Size ms = UiUtil.Measure(Text, CurrentFont);
            int padX = Theme.S(_small ? 12 : 16);
            return new Size(Math.Max(Theme.S(_small ? 40 : 64), PictureRoom + ms.Width + padX * 2), Theme.S(LogicalHeight));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            RectangleF r = Inset(ClientRectangle, 0.5f);
            float rad = Theme.SF(6);
            Color fill, border, text;
            bool en = Enabled;
            bool pressed = IsPressed && en;
            // the looks melt into each other: h = how much of the hover look shows, p = of the pressed look
            double h = en ? HoverT : 0, p = en ? PressT : 0;

            if (_primary)
            {
                fill = !en ? Theme.AccentDim : Theme.Mix(Theme.Mix(Theme.Accent, Theme.AccentHover, h), Theme.Mix(Theme.Accent, Color.Black, 0.25), p);
                border = Color.Empty;
                text = en ? Color.White : Theme.Mix(Color.White, Theme.AccentDim, 0.4);
            }
            else if (_danger)
            {
                fill = !en ? Theme.Panel2 : Theme.Mix(Theme.Mix(Theme.Panel2, Theme.Danger, h), Theme.Mix(Theme.Danger, Color.Black, 0.3), p);
                border = en ? Theme.Mix(Theme.Mix(Theme.Danger, Theme.Panel2, 0.4), fill, h) : Theme.Border;
                text = !en ? Theme.TextMuted : Theme.Mix(Theme.Danger, Color.White, h);
            }
            else
            {
                fill = !en ? Theme.Panel : Theme.Mix(Theme.Mix(Theme.Panel2, Theme.Panel3, h), Theme.Panel, p);
                border = !en ? Theme.Border : Theme.Mix(Theme.Border, Theme.BorderLight, h);
                text = en ? Theme.Text : Theme.TextMuted;
            }

            Theme.FillRoundRect(g, r, rad, fill);
            if (border != Color.Empty) Theme.DrawRoundRect(g, r, rad, border, Theme.SF(1));

            Rectangle tr = ClientRectangle;
            if (pressed) tr.Offset(0, Theme.S(1));
            if (_picture != null)
            {
                int all = PictureRoom + UiUtil.Measure(Text, CurrentFont).Width;
                var at = new RectangleF((Width - all) / 2, tr.Y + (Height - PictureSide) / 2, PictureSide, PictureSide);
                GraphicsState s = g.Straight(at); _picture(g, at); g.Restore(s);
                tr = new Rectangle((int)at.X + PictureRoom, tr.Y, all - PictureRoom, tr.Height);
            }
            UiUtil.DrawText(g, Text, CurrentFont, tr, text, UiUtil.TfCenter);
        }
    }

    public enum ButtonGlyph
    {
        Close, Plus, Up, Down, Trash, Check, ChevronDown, ChevronRight, Eye, EyeOff, Copy, Home, Gear, Undo, Redo, Help
    }

    /// <summary>Small square button with a vector glyph (28 x 28 logical px by default).</summary>
    public class IconButton : PushControl
    {
        readonly ButtonGlyph _glyph = ButtonGlyph.Close;   // the constructor's: a button keeps its glyph
        bool _accent, _flat = true, _active, _marker;
        Fade _markerFade, _activeFade;
        int _logicalSize = 28;
        double _glyphFraction = 0.5;

        IconButton()
        {
            Size = Theme.SZ(_logicalSize, _logicalSize);
        }

        public IconButton(ButtonGlyph glyph, string helpText) : this() { _glyph = glyph; HelpText = helpText; }

        /// <summary>Glyph drawn in the accent color.</summary>
        public bool Accent { get { return _accent; } set { _accent = value; Invalidate(); } }
        /// <summary>Flat = no border/background until hovered (default true).</summary>
        public bool Flat { get { return _flat; } set { _flat = value; Invalidate(); } }
        /// <summary>Toggle look - the explain mode's "?" while it is on, the add-layer button while the effect list is open, a hidden layer's eye: filled background.</summary>
        public bool Active
        {
            get { return _active; }
            set
            {
                if (_active == value) return;
                _active = value;
                if (_activeFade == null) _activeFade = new Fade(this, value ? 0.0 : 1.0);
                _activeFade.To(value ? 1.0 : 0.0, Motion.Switch);
                Invalidate();
            }
        }
        /// <summary>Square side in logical px (default 28).</summary>
        public int LogicalSize { get { return _logicalSize; } set { _logicalSize = value; Size = Theme.SZ(value, value); } }
        /// <summary>Accent bar under the glyph (navigation: the current page).</summary>
        public bool Marker
        {
            get { return _marker; }
            set
            {
                if (_marker == value) return;
                _marker = value;
                if (_markerFade == null) _markerFade = new Fade(this, value ? 0.0 : 1.0);
                _markerFade.To(value ? 1.0 : 0.0, Motion.Switch);
                Invalidate();
            }
        }
        /// <summary>Glyph box as a fraction of the button side (default 0.5).</summary>
        public double GlyphFraction { get { return _glyphFraction; } set { _glyphFraction = Math.Max(0.2, Math.Min(0.9, value)); Invalidate(); } }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            RectangleF r = Inset(ClientRectangle, 0.5f);
            float rad = Theme.SF(5);
            bool pressed = IsPressed && Enabled;
            // h, p, a: how much of the hover, the pressed and the "active" look shows (they fade). A flat
            // button has no box of its own: its box comes up out of nothing, so it is drawn with that much alpha
            double h = HoverT, p = PressT, a = _activeFade != null ? _activeFade.Value : (_active ? 1.0 : 0.0);
            double shown = _flat ? Math.Max(a, Math.Max(h, p)) : 1.0;
            if (shown > 0.004)
            {
                Color fill = Theme.Mix(Theme.Mix(_flat ? Theme.Panel3 : Theme.Panel2, Theme.Panel3, Math.Max(h, a)), Theme.Panel, p);
                Color edge = Theme.Mix(Theme.Border, Theme.BorderLight, h);
                int alpha = (int)Math.Round(255 * shown);
                Theme.FillRoundRect(g, r, rad, Theme.WithAlpha(fill, alpha));
                Theme.DrawRoundRect(g, r, rad, Theme.WithAlpha(edge, alpha), Theme.SF(1));
            }

            Color c;
            if (!Enabled) c = Theme.TextMuted;
            else if (_accent) c = Theme.Mix(Theme.Accent, Theme.AccentHover, h);
            else c = Theme.Mix(Theme.TextDim, Theme.Text, Math.Max(h, a));
            float box = (float)(Math.Min(Width, Height) * _glyphFraction);
            var gb = new RectangleF((Width - box) / 2f, (Height - box) / 2f, box, box);
            if (pressed) gb.Offset(0, Theme.SF(1));
            Glyphs.Draw(g, _glyph, gb, c, Theme.SF(1.6));
            // the bar under the current page's button grows out of its middle and shrinks back into it
            double m = _markerFade != null ? _markerFade.Value : (_marker ? 1.0 : 0.0);
            if (m > 0.01)
            {
                float mw = Width * 0.5f * (float)m, mh = Theme.SF(2.5);
                Theme.FillRoundRect(g, new RectangleF((Width - mw) / 2f, Height - mh - Theme.SF(2), mw, mh), mh / 2f, Theme.WithAlpha(Enabled ? Theme.Accent : Theme.AccentDim, (int)Math.Round(255 * Math.Min(1.0, m * 1.5))));
            }
        }
    }

    /// <summary>Vector glyphs used by IconButton and other controls. Box = square area the glyph fills.</summary>
    public static class Glyphs
    {
        static PointF P(RectangleF b, double x, double y) { return new PointF((float)(b.X + b.Width * x), (float)(b.Y + b.Height * y)); }

        /// <summary>In a window from right to left the glyphs are turned around with it, the question mark into the one of Arabic letters - not a check mark, and not Hebrew's question mark.</summary>
        public static void Draw(Graphics g, ButtonGlyph glyph, RectangleF b, Color color, float stroke)
        {
            if (!g.Mirrored || !(glyph == ButtonGlyph.Check || glyph == ButtonGlyph.Help && L.Code == "he")) { DrawAsIs(g, glyph, b, color, stroke); return; }
            GraphicsState s = g.Straight(b); DrawAsIs(g, glyph, b, color, stroke); g.Restore(s);
        }

        static void DrawAsIs(Graphics g, ButtonGlyph glyph, RectangleF b, Color color, float stroke)
        {
            using (var pen = new Pen(color, stroke))
            using (var brush = new SolidBrush(color))
            {
                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
                switch (glyph)
                {
                    case ButtonGlyph.Close:
                        g.DrawLine(pen, P(b, 0.15, 0.15), P(b, 0.85, 0.85));
                        g.DrawLine(pen, P(b, 0.85, 0.15), P(b, 0.15, 0.85));
                        break;
                    case ButtonGlyph.Plus:
                        g.DrawLine(pen, P(b, 0.1, 0.5), P(b, 0.9, 0.5));
                        g.DrawLine(pen, P(b, 0.5, 0.1), P(b, 0.5, 0.9));
                        break;
                    case ButtonGlyph.Up:
                        g.DrawLines(pen, new PointF[] { P(b, 0.15, 0.65), P(b, 0.5, 0.3), P(b, 0.85, 0.65) });
                        break;
                    case ButtonGlyph.Down:
                    case ButtonGlyph.ChevronDown:
                        g.DrawLines(pen, new PointF[] { P(b, 0.15, 0.35), P(b, 0.5, 0.7), P(b, 0.85, 0.35) });
                        break;
                    case ButtonGlyph.ChevronRight:
                        g.DrawLines(pen, new PointF[] { P(b, 0.35, 0.15), P(b, 0.7, 0.5), P(b, 0.35, 0.85) });
                        break;
                    case ButtonGlyph.Trash:
                        g.DrawLine(pen, P(b, 0.1, 0.25), P(b, 0.9, 0.25));
                        g.DrawLines(pen, new PointF[] { P(b, 0.38, 0.25), P(b, 0.38, 0.1), P(b, 0.62, 0.1), P(b, 0.62, 0.25) });
                        g.DrawLines(pen, new PointF[] { P(b, 0.2, 0.25), P(b, 0.26, 0.92), P(b, 0.74, 0.92), P(b, 0.8, 0.25) });
                        g.DrawLine(pen, P(b, 0.42, 0.4), P(b, 0.43, 0.78));
                        g.DrawLine(pen, P(b, 0.58, 0.4), P(b, 0.57, 0.78));
                        break;
                    case ButtonGlyph.Check:
                        g.DrawLines(pen, new PointF[] { P(b, 0.12, 0.55), P(b, 0.4, 0.82), P(b, 0.88, 0.25) });
                        break;
                    case ButtonGlyph.Eye:
                    case ButtonGlyph.EyeOff:
                        {
                            using (var path = new GraphicsPath())
                            {
                                path.AddBezier(P(b, 0.05, 0.5), P(b, 0.3, 0.12), P(b, 0.7, 0.12), P(b, 0.95, 0.5));
                                path.AddBezier(P(b, 0.95, 0.5), P(b, 0.7, 0.88), P(b, 0.3, 0.88), P(b, 0.05, 0.5));
                                g.DrawPath(pen, path);
                            }
                            float d = b.Width * 0.26f;
                            g.FillEllipse(brush, b.X + (b.Width - d) / 2, b.Y + (b.Height - d) / 2, d, d);
                            // the slash of the "hidden" eye: drawn over everything with a thicker stroke so it reads at 28 px
                            if (glyph == ButtonGlyph.EyeOff)
                                using (var thick = new Pen(color, stroke * 1.35f))
                                {
                                    thick.StartCap = LineCap.Round; thick.EndCap = LineCap.Round;
                                    g.DrawLine(thick, P(b, 0.12, 0.92), P(b, 0.88, 0.08));
                                }
                        }
                        break;
                    case ButtonGlyph.Help:
                        {
                            // a question mark: the hook as an arc, a short stem, a dot
                            RectangleF a = new RectangleF(b.X + b.Width * 0.22f, b.Y + b.Height * 0.06f, b.Width * 0.56f, b.Height * 0.5f);
                            g.DrawArc(pen, a, 200, 250);
                            g.DrawLine(pen, P(b, 0.5, 0.56), P(b, 0.5, 0.7));
                            float d = Math.Max(2f, stroke * 1.4f);
                            g.FillEllipse(brush, b.X + b.Width * 0.5f - d / 2, b.Y + b.Height * 0.86f - d / 2, d, d);
                        }
                        break;
                    case ButtonGlyph.Copy:
                        g.DrawRectangle(pen, b.X + b.Width * 0.36f, b.Y + b.Height * 0.36f, b.Width * 0.52f, b.Height * 0.52f);
                        g.DrawLines(pen, new PointF[] { P(b, 0.2, 0.62), P(b, 0.12, 0.62), P(b, 0.12, 0.12), P(b, 0.62, 0.12), P(b, 0.62, 0.2) });
                        break;
                    case ButtonGlyph.Home:
                        // roof, walls, door
                        g.DrawLines(pen, new PointF[] { P(b, 0.06, 0.52), P(b, 0.5, 0.1), P(b, 0.94, 0.52) });
                        g.DrawLines(pen, new PointF[] { P(b, 0.2, 0.44), P(b, 0.2, 0.9), P(b, 0.8, 0.9), P(b, 0.8, 0.44) });
                        g.DrawLines(pen, new PointF[] { P(b, 0.42, 0.9), P(b, 0.42, 0.62), P(b, 0.58, 0.62), P(b, 0.58, 0.9) });
                        break;
                    case ButtonGlyph.Undo:
                    case ButtonGlyph.Redo:
                        {
                            // a curved arrow: arc from the bottom around to an arrow head at the left (undo) or right (redo).
                            // Redo is Undo mirrored - 180° minus its angles: its arc started at 300°
                            // instead of 120°, ran under the bottom and had the head at its start (a hanging J with a fork)
                            bool redo = glyph == ButtonGlyph.Redo;
                            RectangleF a = new RectangleF(b.X + b.Width * 0.15f, b.Y + b.Height * 0.2f, b.Width * 0.7f, b.Height * 0.7f);
                            g.DrawArc(pen, a, redo ? 120 : 60, redo ? 200 : -200);
                            double ang = (redo ? 300 : 240) * Math.PI / 180;
                            float cx = a.X + a.Width / 2, cy = a.Y + a.Height / 2, rr = a.Width / 2;
                            var end = new PointF(cx + (float)(rr * Math.Cos(ang)), cy + (float)(rr * Math.Sin(ang)));
                            float hl = b.Width * 0.22f;
                            g.DrawLine(pen, end, new PointF(end.X + (redo ? -hl : hl), end.Y - hl * 0.1f));
                            g.DrawLine(pen, end, new PointF(end.X + (redo ? -hl : hl) * 0.1f, end.Y - hl));
                        }
                        break;
                    case ButtonGlyph.Gear:
                        {
                            float cx = b.X + b.Width / 2f, cy = b.Y + b.Height / 2f;
                            float ri = b.Width * 0.3f, ro = b.Width * 0.46f;
                            using (var thick = new Pen(color, stroke * 1.9f))
                            {
                                thick.StartCap = LineCap.Flat; thick.EndCap = LineCap.Flat;
                                for (int i = 0; i < 8; i++)
                                {
                                    double a = i * Math.PI / 4;
                                    g.DrawLine(thick, cx + (float)(ri * Math.Cos(a)), cy + (float)(ri * Math.Sin(a)), cx + (float)(ro * Math.Cos(a)), cy + (float)(ro * Math.Sin(a)));
                                }
                            }
                            float rm = b.Width * 0.31f;
                            g.DrawEllipse(pen, cx - rm, cy - rm, 2 * rm, 2 * rm);
                            float rc = b.Width * 0.12f;
                            g.DrawEllipse(pen, cx - rc, cy - rc, 2 * rc, 2 * rc);
                        }
                        break;
                }
            }
        }
    }
}
