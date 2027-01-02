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

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// A control that paints parts with a meaning of their own (the "H" mark of a list row). The explain mode
    /// asks it for the part under the pointer before it looks up the control's own entry. key = the part's identity
    /// (the panel is filled again when it changes); false = nothing of its own here.
    /// </summary>
    public interface IExplainParts
    {
        bool ExplainAt(Point client, out string key, out string title, out string text);
    }

    /// <summary>
    /// The explanations of the controls and the "explain mode" that shows them. Every control that has
    /// something to say is registered here — with its help text (DarkControl.HelpText) or with a longer text through
    /// Set(); a control without an entry borrows the entry of its nearest parent (a card, a section). While the mode
    /// is on (the question mark in the header, or Esc to leave), the cursor is a question mark, a panel that follows
    /// the pointer shows the description of whatever is under it, a click freezes the panel where it is (a second
    /// click lets it follow again) instead of doing what the control would do, and the hover boxes are silenced.
    /// UI thread only.
    /// </summary>
    public static class Explain
    {
        class Entry { public string Title; public string Text; public bool IsHelp; }

        static readonly Dictionary<Control, Entry> _entries = new Dictionary<Control, Entry>();
        static ExplainMode _mode;

        /// <summary>
        /// A control's help text as its explanation (DarkControl.HelpText; the title comes from the control) - only while the
        /// control has no explanation of its own (Set): an empty text removes a help text's entry, never the control's own.
        /// A help text set after the control's own explanation replaced it - an empty one removed it: the
        /// header's slider, whose help text changes when the main brightness starts or stops following the screen, explained
        /// itself with that from then on.
        /// </summary>
        public static void SetHelp(Control c, string text)
        {
            if (c == null) return;
            Entry e;
            if (_entries.TryGetValue(c, out e) && !e.IsHelp) return;   // its own explanation stays
            if (string.IsNullOrEmpty(text)) { Remove(c); return; }
            if (e == null) { e = new Entry(); _entries[c] = e; c.Disposed += OnDisposed; }
            e.Title = null; e.Text = text; e.IsHelp = true;
        }

        /// <summary>Registers (or replaces) the explanation of a control with a title of its own; an empty text removes it.</summary>
        public static void Set(Control c, string title, string text)
        {
            if (c == null) return;
            if (string.IsNullOrEmpty(text)) { Remove(c); return; }
            Entry e;
            if (!_entries.TryGetValue(c, out e)) { e = new Entry(); _entries[c] = e; c.Disposed += OnDisposed; }
            e.Title = title; e.Text = text; e.IsHelp = false;
        }

        /// <summary>Forgets the explanation of a control (its children keep theirs): an empty text, a disposed control.</summary>
        static void Remove(Control c)
        {
            if (c == null) return;
            if (_entries.Remove(c)) c.Disposed -= OnDisposed;
        }

        static void OnDisposed(object sender, EventArgs e) { Remove(sender as Control); }

        /// <summary>
        /// The explanation shown for a control: its own, else the nearest ancestor's - the one of the control an open
        /// list or picker belongs to beyond the list itself (PopupWindow.Anchor). owner = the control the entry belongs to.
        /// </summary>
        public static bool Find(Control c, out Control owner, out string title, out string text)
        {
            for (Control x = c; x != null; x = x is PopupWindow && ((PopupWindow)x).Anchor != null ? ((PopupWindow)x).Anchor : x.Parent)
            {
                Entry e;
                if (_entries.TryGetValue(x, out e))
                {
                    owner = x;
                    title = e.Title ?? TitleOf(x);
                    text = e.Text;
                    return true;
                }
            }
            owner = null; title = null; text = null;
            return false;
        }

        /// <summary>A name for a control from what it shows: the label of a switch or slider, the caption of a button or card.</summary>
        static string TitleOf(Control c)
        {
            var t = c as ToggleSwitch; if (t != null) return t.Label;
            var s = c as SliderControl; if (s != null) return s.Label;
            var cs = c as ColorSwatch; if (cs != null) return cs.Label;
            var b = c as DarkButton; if (b != null) return b.Text;
            var card = c as Card; if (card != null) return card.Title;
            var h = c as SectionHeader; if (h != null) return h.Text;
            var l = c as DarkLabel; if (l != null && !string.IsNullOrEmpty(l.Text) && l.Text.Length <= 48) return l.Text;
            var d = c as DropDown; if (d != null) return d.SelectedItem;
            return null;
        }

        public static bool IsActive { get { return _mode != null && _mode.Active; } }

        static Control _toggle;
        /// <summary>The question mark of the window: a press on it leaves an open list or picker open (PopupWindow), so that the mode can explain what is in it.</summary>
        public static void SetToggle(Control button) { _toggle = button; if (button != null) button.FocusOnPress = false; }
        /// <summary>A press on c is the question mark's.</summary>
        internal static bool IsToggle(Control c) { return _toggle != null && c != null && (c == _toggle || _toggle.Contains(c)); }

        /// <summary>Switches the mode on or off. host = the window it works in, button = the question mark that toggles it (clicks on it keep working).</summary>
        public static void Toggle(Form host, IconButton button)
        {
            if (host == null) return;
            if (_mode == null || _mode.Host != host) { if (_mode != null) _mode.Deactivate(); _mode = new ExplainMode(host, button); }
            if (_mode.Active) _mode.Deactivate(); else _mode.Activate();
        }

        public static void Deactivate() { if (_mode != null) _mode.Deactivate(); }

        /// <summary>A dialog page was put up: the explanation panel stays above it.</summary>
        public static void KeepOnTop() { if (_mode != null && _mode.Active) _mode.BringPopupToFront(); }

        /// <summary>UI shots mode only (--ui-shots): shows and freezes the explanation of a control next to it.</summary>
        public static void TestPin(Control c) { if (_mode != null && _mode.Active && c != null) _mode.PinForTest(c); }

        /// <summary>UI shots: what the mode would show with the pointer at a client point of a control - the part there (IExplainParts) or the control's entry - frozen next to it. Returns the title shown (null: nothing).</summary>
        public static string TestPinAt(Control c, Point client) { return _mode != null && _mode.Active && c != null ? _mode.PinForTest(c, client) : null; }

    }

    /// <summary>The running explain mode of one window: cursor, input filter, the panel that follows the pointer. See Explain.</summary>
    sealed class ExplainMode : IInputFilter
    {
        const int FollowMs = 16;   // the panel follows the pointer at up to ~60 steps a second

        readonly Form _host;
        readonly IconButton _button;
        ExplainPopup _popup;
        Ui.Timer _timer;
        Control _hover;          // the control under the pointer (the last mouse move)
        Control _shownOwner;     // the control whose explanation the panel shows right now (null: hidden, or the intro)
        string _shownPart;       // ...and the part of it (IExplainParts; null: the control as a whole)
        Point _lastPlace = new Point(int.MinValue, int.MinValue);   // where the panel was last placed (host client coordinates)
        bool _active, _filterOn, _pinned, _intro;
        long _pressedAt;          // the second press of a double-click changes nothing

        public ExplainMode(Form host, IconButton button) { _host = host; _button = button; }

        public Form Host { get { return _host; } }
        public bool Active { get { return _active; } }

        public void Activate()
        {
            if (_active || _host == null || _host.IsDisposed) return;
            _active = true;
            HoverBox.Active = false;
            if (!_filterOn) { Application.AddFilter(this); _filterOn = true; }
            _host.VisibleChanged += OnHostVisibleChanged;
            _host.FormClosing += OnHostClosing;
            if (_button != null) { _button.Active = true; _button.Accent = true; }
            _host.CursorOverride = CursorShape.Help;
            _pinned = false; _intro = true; _hover = null; _shownOwner = null; _shownPart = null;
            _lastPlace = new Point(int.MinValue, int.MinValue);
            if (_popup == null) { _popup = new ExplainPopup(); _host.Controls.Add(_popup); }
            // the intro: under the question mark until the pointer reaches something explained
            _popup.SetContent(_host, L.T("Explain mode"),
                L.T("Point at anything to read what it does. Click it to keep the text open. Esc leaves."), false);
            _popup.PlaceNear(_host, _button);
            _popup.ShowOnTop();
            if (_timer == null) { _timer = new Ui.Timer(); _timer.Interval = FollowMs; _timer.Tick += OnTick; }
            _timer.Start();
        }

        public void Deactivate()
        {
            if (!_active) return;
            _active = false;
            if (_timer != null) _timer.Stop();
            if (_filterOn) { Application.RemoveFilter(this); _filterOn = false; }
            try { _host.VisibleChanged -= OnHostVisibleChanged; _host.FormClosing -= OnHostClosing; } catch { }
            _host.CursorOverride = null;
            _pinned = false; _intro = false; _hover = null; _shownOwner = null; _shownPart = null;
            if (_popup != null) _popup.Hide();
            if (_button != null && !_button.IsDisposed) { _button.Active = false; _button.Accent = false; }
            HoverBox.Active = true;
        }

        void OnHostVisibleChanged(object s, EventArgs e) { if (!_host.Visible) Deactivate(); }
        void OnHostClosing(object s, FormClosingEventArgs e) { Deactivate(); }

        public void BringPopupToFront() { if (_popup != null && _popup.Visible) _popup.BringToFront(); }

        // ---- mouse / keys ----

        static bool Within(Control c, Control ancestor)
        {
            if (ancestor == null) return false;
            for (Control x = c; x != null; x = x.Parent) if (x == ancestor) return true;
            return false;
        }

        bool IInputFilter.Filter(InputEvent e)
        {
            if (!_active || e.Window != _host) return false;
            switch (e.Kind)
            {
                case InputKind.MouseMove:
                    // Nothing but a note of the control under the pointer: the timer does the work (OnTick).
                    if (!Within(e.Target, _popup)) _hover = e.Target;
                    return false;
                case InputKind.MouseDown:
                    {
                        if (Within(e.Target, _button)) return false;   // the question mark keeps working
                        bool second = Ticks.Since(_pressedAt) <= Application.DoubleClickTime;
                        _pressedAt = Ticks.Now;
                        if (second) return true;
                        // a drop-down opens its list, to be read: what a choice is shows while the
                        // pointer is on it, and a click on it keeps that open - nothing is chosen
                        DropDown box = BoxOf(e.Target);
                        if (box != null && !box.IsOpen && box.Enabled)
                        {
                            DropDown.CloseOpen();
                            if (_pinned) TogglePin();
                            box.Open();
                            Application.AddFilter(this);   // the newest filter again: Esc ends the mode first, then the list
                            BringPopupToFront();
                            return true;
                        }
                        TogglePin();
                        return true;   // the control never sees the click
                    }
                case InputKind.MouseUp: return !Within(e.Target, _button);
                case InputKind.KeyDown:
                    if ((e.Key & Keys.KeyCode) != Keys.Escape) return false;
                    Deactivate();
                    return true;
            }
            return false;
        }

        /// <summary>The drop-down a control is, or is part of; null = none.</summary>
        static DropDown BoxOf(Control c)
        {
            for (Control x = c; x != null; x = x.Parent) { var d = x as DropDown; if (d != null) return d; }
            return null;
        }

        /// <summary>A click: freezes the panel where it is so it can be read; the next click lets it follow the pointer again.</summary>
        void TogglePin()
        {
            if (_popup == null) return;
            if (_pinned)
            {
                _pinned = false;
                _popup.SetPinned(_host, false);
                _lastPlace = new Point(int.MinValue, int.MinValue);   // the next tick puts it at the pointer again
                return;
            }
            if (!_popup.Visible || _shownOwner == null) return;   // the intro, or nothing explained here: nothing to freeze
            _pinned = true;
            _popup.SetPinned(_host, true);
        }

        // ~60 times a second while the mode is on: the panel follows the pointer and shows what is under it
        void OnTick(object s, EventArgs e)
        {
            if (!_active || _host.IsDisposed || _popup == null || _pinned) return;
            Point p = _host.PointToClient(Application.MousePosition);
            bool inside = _host.ClientRectangle.Contains(p);
            Control c = _hover;
            if (!inside || c == null || c.IsDisposed)
            {
                if (!inside && !_intro && _popup.Visible) { _popup.Hide(); _shownOwner = null; _shownPart = null; }   // the pointer left the window
                return;
            }
            Control owner; string title, text, part;
            if (!FindAt(c, c.PointToClient(Application.MousePosition), out owner, out part, out title, out text))
            {
                if (!_intro && _popup.Visible) { _popup.Hide(); _shownOwner = null; _shownPart = null; }   // nothing to say here
                return;
            }
            if (_intro && owner == _button) return;   // the intro stays while the pointer rests on the question mark
            if (_intro || owner != _shownOwner || part != _shownPart)
            {
                _intro = false;
                _shownOwner = owner; _shownPart = part;
                _popup.SetContent(_host, title, text, false);
                _lastPlace = new Point(int.MinValue, int.MinValue);
            }
            if (p != _lastPlace) { _popup.PlaceAtCursor(_host, p); _lastPlace = p; }
            if (!_popup.Visible) _popup.ShowOnTop();
        }

        /// <summary>
        /// What there is to say at a point of a control: the part painted there when the control has parts with a
        /// meaning of their own (IExplainParts), else the control's entry or its nearest ancestor's (Explain.Find).
        /// </summary>
        static bool FindAt(Control c, Point client, out Control owner, out string part, out string title, out string text)
        {
            part = null;
            var parts = c as IExplainParts;
            if (parts != null)
            {
                try { if (parts.ExplainAt(client, out part, out title, out text) && !string.IsNullOrEmpty(text)) { owner = c; return true; } }
                catch { }
                part = null;
            }
            return Explain.Find(c, out owner, out title, out text);
        }

        /// <summary>UI shots: shows and freezes the explanation of a control next to it (the pointer is nowhere near the off-screen window).</summary>
        public void PinForTest(Control c) { PinForTest(c, new Point(int.MinValue, int.MinValue)); }

        /// <summary>...or of what is at a client point of it. Returns the title shown (null: nothing to say).</summary>
        public string PinForTest(Control c, Point client)
        {
            Control owner; string title, text, part;
            if (_popup == null || !FindAt(c, client, out owner, out part, out title, out text)) return null;
            _intro = false; _shownOwner = owner; _shownPart = part; _pinned = true;
            _popup.SetContent(_host, title, text, true);
            _popup.PlaceNear(_host, c);
            _popup.ShowOnTop();
            return title ?? "";
        }
    }

    /// <summary>The panel that shows an explanation: title, wrapped text, and a hint line while it is frozen. Placed next to the pointer (or a control).</summary>
    sealed class ExplainPopup : DarkControl
    {
        string _title = "", _text = "";
        bool _pinned;

        public ExplainPopup() : base(false)
        {
            Visible = false;
            TabStop = false;
            Cursor = CursorShape.Default;
            BackColor = Theme.Panel2;
        }

        int PadX { get { return Theme.S(14); } }
        int PadY { get { return Theme.S(10); } }
        Font TitleFont { get { return Theme.Bold(13); } }
        string HintText { get { return L.T("Click to go on · Esc leaves"); } }

        public void ShowOnTop() { Visible = true; BringToFront(); }

        /// <summary>Lays the panel out for a title and a text (plus the hint line when frozen); where it stands is left alone.</summary>
        public void SetContent(Form host, string title, string text, bool pinned)
        {
            _title = title ?? ""; _text = text ?? ""; _pinned = pinned;
            Size = Measure(host);
            Invalidate();
        }

        /// <summary>Freezes / releases the panel: the hint line comes and goes, the panel stays where it is (pulled back inside the window when it grew).</summary>
        public void SetPinned(Form host, bool pinned)
        {
            _pinned = pinned;
            Size = Measure(host);
            KeepInside(host);
            Invalidate();
        }

        Size Measure(Form host)
        {
            int maxW = Math.Max(Theme.S(200), Math.Min(Theme.S(400), host.ClientSize.Width - Theme.S(40)));
            int innerW = maxW - PadX * 2;
            int h = PadY;
            if (_title.Length > 0) h += UiUtil.Measure(_title, TitleFont).Height + Theme.S(4);
            h += UiUtil.MeasureWrap(_text, Theme.Body, innerW).Height + Theme.S(2);
            if (_pinned) h += Theme.S(6) + UiUtil.MeasureWrap(HintText, Theme.Small, innerW).Height;
            h += PadY;
            return new Size(maxW, h);
        }

        /// <summary>Puts the panel next to the pointer: below and to the right of it, flipping to the left / above at the window's edges. p = host client coordinates.</summary>
        public void PlaceAtCursor(Form host, Point p)
        {
            Rectangle client = host.ClientRectangle;
            int dx = Theme.S(18), dy = Theme.S(22), margin = Theme.S(4);
            int x = p.X + dx, y = p.Y + dy;
            if (x + Width > client.Right - margin) x = p.X - dx - Width;
            if (y + Height > client.Bottom - margin) y = p.Y - dy - Height;
            if (x < client.X + margin) x = client.X + margin;
            if (y < client.Y + margin) y = client.Y + margin;
            Location = new Point(x, y);
        }

        /// <summary>Puts the panel below (else above, else beside) a control: the intro under the question mark, the UI shots.</summary>
        public void PlaceNear(Form host, Control anchor)
        {
            Rectangle client = host.ClientRectangle;
            int margin = Theme.S(4), gap = Theme.S(6);
            Rectangle a;
            try { a = host.RectangleToClient(anchor.RectangleToScreen(anchor.ClientRectangle)); }
            catch { a = new Rectangle(Theme.S(24), Theme.S(70), 1, 1); }
            if (a.Height > Theme.S(160) || a.Width > Theme.S(700))
            {
                // a tall or wide control (a list, the live view): inside its top-left corner
                Location = new Point(Math.Max(client.X + margin, Math.Min(a.X + Theme.S(16), client.Right - Width - margin)),
                                     Math.Max(client.Y + margin, Math.Min(a.Y + Theme.S(16), client.Bottom - Height - margin)));
                return;
            }
            int x = a.X, y = a.Bottom + gap;
            if (y + Height > client.Bottom) y = a.Y - gap - Height;                    // above
            if (y < client.Y) { y = Math.Max(client.Y + margin, Math.Min(a.Y, client.Bottom - Height - margin)); x = a.Right + gap; }   // beside
            if (x + Width > client.Right) x = client.Right - Width - margin;
            if (x < client.X) x = client.X + margin;
            Location = new Point(x, y);
        }

        /// <summary>Pulls the panel back inside the window's client area.</summary>
        void KeepInside(Form host)
        {
            Rectangle client = host.ClientRectangle;
            int margin = Theme.S(4);
            int x = Math.Max(client.X + margin, Math.Min(Left, client.Right - Width - margin));
            int y = Math.Max(client.Y + margin, Math.Min(Top, client.Bottom - Height - margin));
            if (x != Left || y != Top) Location = new Point(x, y);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            RectangleF r = Inset(ClientRectangle, 0.5f);
            float rad = Theme.SF(8);
            Theme.FillRoundRect(g, r, rad, Theme.Panel2);
            Theme.DrawRoundRect(g, r, rad, _pinned ? Theme.Accent : Theme.Accent2, Theme.SF(1.5));
            int innerW = Width - PadX * 2;
            int y = PadY;
            if (_title.Length > 0)
            {
                int th = UiUtil.Measure(_title, TitleFont).Height;
                UiUtil.DrawText(g, _title, TitleFont, new Rectangle(PadX, y, innerW, th), Theme.Text, UiUtil.TfLeft);
                y += th + Theme.S(4);
            }
            int bh = UiUtil.MeasureWrap(_text, Theme.Body, innerW).Height + Theme.S(2);
            UiUtil.DrawWrapped(g, _text, Theme.Body, new Rectangle(PadX, y, innerW, bh), Theme.Text);
            y += bh;
            if (_pinned)
            {
                y += Theme.S(6);
                int hh = UiUtil.MeasureWrap(HintText, Theme.Small, innerW).Height;
                UiUtil.DrawWrapped(g, HintText, Theme.Small, new Rectangle(PadX, y, innerW, hh), Theme.TextMuted);
            }
        }
    }
}
