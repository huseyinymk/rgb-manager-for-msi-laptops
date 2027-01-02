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
    public enum PopupCloseReason { OutsideClick = 0, Escape = 1, FocusLost = 2, Programmatic = 3 }

    public class PopupClosedEventArgs : EventArgs
    {
        public readonly PopupCloseReason Reason;
        public PopupClosedEventArgs(PopupCloseReason r) { Reason = r; }
    }

    /// <summary>
    /// A small dark panel over the page, used by DropDown (which keeps the focus while it is open: takesFocus false) and by
    /// ColorPickerPopup (it has text boxes of its own). Closes on a click outside, Escape, the window moved or sized, and when
    /// another window comes to the front; the wheel turned outside it reaches WheelTarget or nothing - never the page under it
    /// (RouteWheel). It sees the window's input first while it is open. UI thread only.
    /// A part of the window it opens in, above everything else there. It was a window of its own, which every system
    /// places, activates and animates in its own way - under Wayland a program does not even say where one goes.
    /// </summary>
    public class PopupWindow : ContainerControl, IInputFilter
    {
        readonly bool _takesFocus;
        bool _closed, _filterOn;
        Form _window;
        Control _anchor;        // the control the popup opened from (ShowAt): a wheel over it is its own
        Control _focusBefore;   // what gets the focus back

        public event EventHandler<PopupClosedEventArgs> Dismissed;

        /// <summary>
        /// Where a turn of the wheel goes while the pointer is neither over the popup nor over the
        /// control it opened from: a drop-down's list scrolls (as a Windows drop-down list, which holds the mouse while it is
        /// open); null = the wheel goes nowhere (the color picker). It went to the page under the pointer, which scrolled
        /// away from under the popup - the list stood where the box had been.
        /// </summary>
        public Control WheelTarget;

        public PopupWindow(bool takesFocus)
        {
            _takesFocus = takesFocus;
            Selectable = takesFocus; TabStop = false;   // a press on it takes the keys from its boxes
            BackColor = Theme.Panel2;
            ForeColor = Theme.Text;
            Font = Theme.Body;
        }

        public bool IsClosed { get { return _closed; } }
        /// <summary>The control the popup opened from: what the explain mode explains beyond what is in the popup.</summary>
        public Control Anchor { get { return _anchor; } }

        /// <summary>Shows the popup below a rectangle of the anchor (above when there is no room), inside the window. Size must be set before.</summary>
        public void ShowAt(Control anchor, Rectangle anchorRect)
        {
            _anchor = anchor;
            _window = anchor.FindForm();
            if (_window == null) { _closed = true; return; }
            var at = anchor.RectangleToWindow(anchorRect);
            Rectangle room = _window.ClientRectangle;
            int x = at.X, y = at.Bottom + Theme.S(2);
            if (y + Height > room.Bottom) { int above = at.Y - Theme.S(2) - Height; y = above >= room.Y ? above : Math.Max(room.Y, room.Bottom - Height); }
            x = Math.Max(room.X, Math.Min(x, room.Right - Width));
            bool opensUp = y < at.Y;
            Location = new Point(x, y);

            _window.LocationChanged += OnWindowMoved;
            _window.SizeChanged += OnWindowMoved;
            _window.Deactivate += OnWindowLeft;
            Application.AddFilter(this); _filterOn = true;
            // The list comes up over a moment: from clear to solid while it moves the last few pixels into
            // its place - away from the box it belongs to, whichever side of it it opened on. It is there and takes clicks
            // from the first moment; only how it looks is on its way.
            if (Motion.Enabled) Opacity = 0;
            _window.Controls.Add(this);
            BringToFront();
            if (_takesFocus) { _focusBefore = _window.FocusedControl; SelectNextControl(null, true); OnTakenFocus(); }
            if (!Motion.Enabled) return;
            float travel = Theme.S(8) * (opensUp ? 1 : -1);
            Tween.Run(this, Motion.Popup, delegate(double p)
            {
                double k = Motion.EaseOut(p);
                Opacity = k; Shift = new PointF(0, (float)(travel * (1 - k)));
            }, delegate { Opacity = 1; Shift = PointF.Empty; });
        }

        /// <summary>The popup has the focus now (only one that takes it).</summary>
        protected virtual void OnTakenFocus() { }

        /// <summary>The window goes on working until the popup is closed.</summary>
        public void RunUntilClosed() { Application.RunUntil(delegate { return _closed || IsDisposed; }); }

        public void Dismiss(PopupCloseReason reason)
        {
            if (_closed) return;
            _closed = true;
            bool hadFocus = ContainsFocus;
            Cleanup();
            try { if (Dismissed != null) Dismissed(this, new PopupClosedEventArgs(reason)); } catch (Exception ex) { UiUtil.WriteLog("Popup: " + ex.Message); }
            if (hadFocus && _focusBefore != null && !_focusBefore.IsDisposed) _focusBefore.Focus();
            Dispose();
        }

        void Cleanup()
        {
            if (_filterOn) { Application.RemoveFilter(this); _filterOn = false; }
            if (_window == null) return;
            _window.LocationChanged -= OnWindowMoved;
            _window.SizeChanged -= OnWindowMoved;
            _window.Deactivate -= OnWindowLeft;
            _window = null;
        }

        void OnWindowMoved(object s, EventArgs e) { Dismiss(PopupCloseReason.FocusLost); }
        void OnWindowLeft(object s, EventArgs e) { Dismiss(PopupCloseReason.FocusLost); }   // another window came to the front

        protected override void Dispose(bool disposing)
        {
            if (disposing && !_closed) { _closed = true; Cleanup(); if (Dismissed != null) Dismissed(this, new PopupClosedEventArgs(PopupCloseReason.Programmatic)); }   // the window closed under it
            base.Dispose(disposing);
        }

        static bool Within(Control c, Control outer) { return c != null && outer != null && (c == outer || outer.Contains(c)); }

        /// <summary>What becomes of a turn of the wheel while the popup is open (RouteWheel).</summary>
        enum WheelRoute { Pass = 0, ToTarget = 1, Drop = 2 }

        /// <summary>
        /// Where a turn of the wheel goes while the popup is open: over the popup or the control it opened
        /// from to what is under the pointer (a drop-down scrolls its list itself); anywhere else to WheelTarget, or nowhere
        /// without one - never to the page under the pointer, which scrolled away from under the popup.
        /// </summary>
        static WheelRoute RouteWheel(bool overPopup, bool overAnchor, bool hasTarget)
        {
            return overPopup || overAnchor ? WheelRoute.Pass : hasTarget ? WheelRoute.ToTarget : WheelRoute.Drop;
        }

        bool IInputFilter.Filter(InputEvent e)
        {
            if (_closed || e.Window != _window) return false;
            switch (e.Kind)
            {
                case InputKind.MouseDown:
                    // a press on the question mark leaves it open: the explain mode explains what is in it
                    if (!Within(e.Target, this) && !Explain.IsToggle(e.Target)) Dismiss(PopupCloseReason.OutsideClick);
                    return false;
                case InputKind.KeyDown:
                    if ((e.Key & Keys.KeyCode) != Keys.Escape) return false;
                    Dismiss(PopupCloseReason.Escape);
                    return true;
                case InputKind.Wheel:
                    switch (RouteWheel(Within(e.Target, this), Within(e.Target, _anchor), WheelTarget != null && !WheelTarget.IsDisposed))
                    {
                        case WheelRoute.ToTarget: Form.WheelTo(WheelTarget, e.At, e.Delta); return true;
                        case WheelRoute.Drop: return true;
                        default: return false;
                    }
            }
            return false;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var pen = new Pen(Theme.BorderLight, 1)) e.Graphics.DrawRectangle(pen, 0.5f, 0.5f, Width - 1, Height - 1);
        }
    }

    /// <summary>
    /// Single-selection combo box with a custom dark popup list. Keyboard: Up/Down change the selection when closed,
    /// Space / F4 / Alt+Down / Alt+Up open the list, Enter too - but in a dialog with a button Enter presses, Enter is that
    /// button's (DialogPanel.EnterIsTheDialogs). While the list is open, Up/Down/Home/End move in it, Enter, Space, F4 or
    /// Alt+Down / Alt+Up picks, Esc closes it (the list's filter takes that Esc, so it does not close the dialog as
    /// well). No other key with Alt is the box's (Alt+F4, Alt+Space: the window's). Enter and
    /// F4 act as they go down and Space as it comes up, once a press - the keyboard's repeat is none (PressKeys).
    /// </summary>
    public class DropDown : DarkControl
    {
        string[] _items = new string[0];
        int _sel = -1;
        string _placeholder = "";
        PopupWindow _popup;
        DarkListView _list;
        bool _closedByOwnPress;   // the list was just closed by a press on this box (see OnPopupDismissed)
        long _closedByOwnPressAt; // Ticks.Now of that moment: the flag only counts for the press that follows at once
        // Enter, F4 and Space as a button reads them: Enter and F4 open or pick on their first
        // key-down, Space as it comes up, once a press (PressKeys). Every key-down did, the keyboard's repeat too: Space held
        // opened and closed the list a dozen times a second
        readonly PressKeys _pressKeys = new PressKeys();

        public event EventHandler SelectedIndexChanged;

        // the open list's rows and how many show at most - its height and the scroll bar's room in its
        // width (PopupWidth) count with the same ones
        const int RowHeight = 28, VisibleRows = 10;

        public DropDown() : base(true)
        {
            Cursor = CursorShape.Hand;
            Size = Theme.SZ(160, 32);
            AccessibleRole = AccessibleRole.ComboBox;
        }

        /// <summary>What a screen reader reads as the box's value: the choice it shows (or its placeholder).</summary>
        internal override string AccValue { get { return SelectedItem ?? _placeholder; } }

        /// <summary>
        /// What each choice is, for the explain mode with the pointer on it in the open list - beside Items, one for each;
        /// null, or a null among them: the box's own explanation under the choice's name.
        /// </summary>
        public string[] ItemHelp;

        public string[] Items
        {
            get { return _items; }
            set
            {
                _items = value ?? new string[0];
                if (_sel >= _items.Length) _sel = _items.Length - 1;
                Close();
                Invalidate();
            }
        }

        public int SelectedIndex
        {
            get { return _sel; }
            set { SetSelected(value, true); }
        }

        public string SelectedItem { get { return _sel >= 0 && _sel < _items.Length ? _items[_sel] : null; } }

        /// <summary>Text shown when nothing is selected.</summary>
        public string Placeholder { get { return _placeholder; } set { _placeholder = value ?? ""; Invalidate(); } }

        public void SetSelectedIndexSilent(int idx) { SetSelected(idx, false); }

        void SetSelected(int idx, bool raise)
        {
            if (idx < -1 || idx >= _items.Length) idx = -1;
            if (idx == _sel) return;
            _sel = idx;
            Invalidate();
            NotifyAccessibility(AccessibleEvents.ValueChange);
            if (raise && SelectedIndexChanged != null) SelectedIndexChanged(this, EventArgs.Empty);
        }

        internal bool IsOpen { get { return _popup != null && !_popup.IsClosed; } }

        /// <summary>The drop-down whose list is open, if one is.</summary>
        static DropDown _open;
        /// <summary>Closes the list that is open, if one is (the explain mode opens one at a time).</summary>
        internal static void CloseOpen() { DropDown d = _open; if (d != null && !d.IsDisposed) d.Close(); }

        public void Open()
        {
            if (IsOpen || !Enabled || _items.Length == 0) return;
            _list = new DarkListView();
            _list.ShowGroups = false;
            _list.ItemHeight = RowHeight;
            _list.TabStop = false;
            _list.FocusOnPress = false;   // the drop-down keeps the focus (and its keyboard handling), and so stays open until the click is done
            var li = new List<ListItem>();
            for (int i = 0; i < _items.Length; i++) li.Add(new ListItem(_items[i], _items[i]) { Help = ItemHelp != null && i < ItemHelp.Length ? ItemHelp[i] : null });
            _list.SetItems(li);
            // a choice without words of its own: the box's explanation under its name (the explain mode)
            Control owner; string title, text;
            if (Explain.Find(this, out owner, out title, out text)) _list.RowsText = text;
            _list.SetSelectedIndexSilent(_sel);
            _list.Dock = DockStyle.Fill;
            _list.ItemClicked += OnListClicked;

            int h = _list.HeightForRows(VisibleRows) + 2;   // VisibleRows at most, and the popup's border (its padding) above and below
            _popup = new PopupWindow(false);
            _popup.Size = new Size(PopupWidth(), h);
            _popup.Padding = new Padding(1);
            _popup.Controls.Add(_list);
            _popup.WheelTarget = _list;   // a wheel turned anywhere scrolls the list, not the page under it
            _popup.Dismissed += OnPopupDismissed;
            _popup.ShowAt(this, ClientRectangle);
            _list.EnsureVisible(_sel);
            _open = this;
            ShowOpen(true);
        }

        /// <summary>
        /// The list's width: as wide as its longest item needs - at least the box, at most the window.
        /// It was the box's width, and items that a long name tells apart only at its end were cut
        /// to one and the same text: e.g. "SteelSeries Per-Key RGB Keyboard (2nd version)" and "(3rd version)" in the
        /// LED mapping tool's Start from box, the packages of the Developers page's boxes. The room around a row's text
        /// is the list's own (DarkListView.OnPaint: 12 px before it, 6 px after it, then 4 px - or the scroll bar's 12
        /// when the list scrolls), and the popup's border takes a pixel on each side.
        /// </summary>
        int PopupWidth()
        {
            int text = 0;
            foreach (string s in _items) text = Math.Max(text, UiUtil.Measure(s ?? "", Theme.Body).Width);
            int need = text + Theme.S(12) + Theme.S(6) + (_items.Length > VisibleRows ? Theme.S(12) : Theme.S(4)) + 2;
            int w = Math.Max(Math.Max(Width, Theme.S(120)), need);
            Form f = FindForm();
            return f != null ? Math.Min(w, f.Width - Theme.S(16)) : w;
        }

        /// <summary>UI shots: the open list (null: closed).</summary>
        internal DarkListView TestOpenList { get { return _list; } }

        /// <summary>UI shots: the width the list opens with (PopupWidth).</summary>
        internal int TestPopupWidth { get { return PopupWidth(); } }

        Fade _openFade;   // the "open" look (blue outline) coming and going

        void ShowOpen(bool open)
        {
            if (_openFade == null) _openFade = new Fade(this, open ? 0.0 : 1.0);
            _openFade.To(open ? 1.0 : 0.0, open ? Motion.HoverIn : Motion.HoverOut);
            Invalidate();
        }

        void Close()
        {
            if (_popup != null && !_popup.IsClosed) _popup.Dismiss(PopupCloseReason.Programmatic);
        }

        void OnPopupDismissed(object s, PopupClosedEventArgs e)
        {
            _popup = null;
            _list = null;
            if (_open == this) _open = null;
            // The popup's filter sees a press on this very box first and takes it for a click outside the
            // list: the list is gone before OnMouseDown runs, which then found the box closed and opened it again -
            // a click on an open box never closed it. The press that closed the list must not open it again.
            _closedByOwnPress = false;
            Form f = FindForm();
            if (e.Reason == PopupCloseReason.OutsideClick && f != null) _closedByOwnPress = RectangleToWindow(ClientRectangle).Contains(f.MousePoint);
            _closedByOwnPressAt = Ticks.Now;
            ShowOpen(false);
        }

        void OnListClicked(object s, EventArgs e)
        {
            DarkListView l = _list;
            if (l != null) PickFrom(l);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            bool justClosed = _closedByOwnPress && Ticks.Since(_closedByOwnPressAt) < 400;
            _closedByOwnPress = false;
            if (e.Button != MouseButtons.Left) return;
            Focus();
            if (IsOpen) Close(); else if (!justClosed) Open();
        }

        protected override void OnLostFocus(EventArgs e) { _pressKeys.Lost(); base.OnLostFocus(e); Close(); }   // (a key held now comes up somewhere else)

        /// <summary>A key that is down as the focus comes is no press until it has come up (PressKeys.Got).</summary>
        protected override void OnGotFocus(EventArgs e) { _pressKeys.Got(); base.OnGotFocus(e); }

        /// <summary>
        /// Esc is no input key of the box: it had been, in every state, and a closed box did nothing
        /// with it - Esc after picking a profile in the per-app rule or the schedule dialog left the dialog open (an input
        /// key never reaches the dialog's ProcessDialogKey). Esc while the list is open is the list's filter's.
        /// With Alt held only Alt+Down and Alt+Up are the box's: Space and F4 were its keys with
        /// any modifier, and the box took Alt+F4 (the window did not close, the list opened) and Alt+Space (the list opened
        /// with the window's menu). Windows closes a window and opens its menu for a key nobody has used: one the control
        /// handled never does it.
        /// </summary>
        protected override bool IsInputKey(Keys keyData)
        {
            if ((keyData & Keys.Alt) != 0)
            {
                Keys code = keyData & Keys.KeyCode;
                return code == Keys.Down || code == Keys.Up;
            }
            switch (keyData & Keys.KeyCode)
            {
                case Keys.Up: case Keys.Down: case Keys.Home: case Keys.End: case Keys.Space: case Keys.F4:
                    return true;
                case Keys.Enter:
                    return IsOpen || !DialogPanel.EnterIsTheDialogs(this);
            }
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (_items.Length == 0) return;
            // with Alt only Alt+Down / Alt+Up are the box's (IsInputKey): they open the list, or pick
            // in it and close it, as F4 does - every other Alt key goes on to the window (Alt+F4, Alt+Space)
            bool altArrow = e.Alt && (e.KeyCode == Keys.Down || e.KeyCode == Keys.Up);
            if (e.Alt && !altArrow) return;
            if (IsOpen)
            {
                DarkListView l = _list;
                if (l == null) return;          // the popup was dismissed between IsOpen and here
                if (altArrow) { PickFrom(l); e.Handled = true; return; }
                switch (e.KeyCode)
                {
                    case Keys.Up: l.SetSelectedIndexSilent(Math.Max(0, l.SelectedIndex - 1)); l.EnsureVisible(l.SelectedIndex); l.Invalidate(); e.Handled = true; break;
                    case Keys.Down: l.SetSelectedIndexSilent(Math.Min(_items.Length - 1, l.SelectedIndex + 1)); l.EnsureVisible(l.SelectedIndex); l.Invalidate(); e.Handled = true; break;
                    case Keys.Home: l.SetSelectedIndexSilent(0); l.EnsureVisible(0); l.Invalidate(); e.Handled = true; break;
                    case Keys.End: l.SetSelectedIndexSilent(_items.Length - 1); l.EnsureVisible(_items.Length - 1); l.Invalidate(); e.Handled = true; break;
                    case Keys.Enter: case Keys.Space: case Keys.F4: if (_pressKeys.Down(e.KeyCode)) PickFrom(l); e.Handled = true; break;   // (Space picks as it comes up: OnKeyUp)
                }
                return;
            }
            if (altArrow) { Open(); e.Handled = true; return; }
            switch (e.KeyCode)
            {
                case Keys.Up: SetSelected(Math.Max(0, _sel - 1), true); e.Handled = true; break;
                case Keys.Down: SetSelected(Math.Min(_items.Length - 1, _sel + 1), true); e.Handled = true; break;
                case Keys.Home: SetSelected(0, true); e.Handled = true; break;
                case Keys.End: SetSelected(_items.Length - 1, true); e.Handled = true; break;
                case Keys.Enter: case Keys.Space: case Keys.F4: if (_pressKeys.Down(e.KeyCode)) Open(); e.Handled = true; break;   // (Space opens as it comes up)
            }
        }

        /// <summary>Space that went down here, coming up: it opens the list, or picks in it and closes it.</summary>
        protected override void OnKeyUp(KeyEventArgs e)
        {
            base.OnKeyUp(e);
            if (!_pressKeys.Up(e.KeyCode)) return;
            e.Handled = true;
            if (_items.Length == 0) return;
            DarkListView l = IsOpen ? _list : null;
            if (l != null) PickFrom(l); else Open();
        }

        /// <summary>The open list's highlighted item becomes the choice, and the list closes.</summary>
        void PickFrom(DarkListView l)
        {
            int idx = l.SelectedIndex;
            Close();
            SetSelected(idx, true);
        }

        // ---- type-ahead ----
        // As a Windows drop-down: a typed letter goes to the next item that begins with it, the same letter again to the
        // one after that, letters typed in quick succession to the first item that begins with all of them - closed, the
        // choice changes (as with the arrows); open, the list's highlight moves. Only the arrows reached an item, and the
        // long lists (the LED mapping tool's packages, the EC tool's signals) took many presses.
        const int TypeAheadMs = 1000;   // letters closer together than this make one word
        string _typed = "";
        long _typedAt;

        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            base.OnKeyPress(e);
            char ch = e.KeyChar;
            if (e.Handled || _items.Length == 0 || !Enabled || char.IsControl(ch) || char.IsWhiteSpace(ch)) return;   // Space opens or picks (OnKeyDown)
            _typed = Ticks.Since(_typedAt) <= TypeAheadMs ? _typed + ch : ch.ToString();
            _typedAt = Ticks.Now;
            int at = FindTyped(_typed, IsOpen && _list != null ? _list.SelectedIndex : _sel);
            if (at < 0) return;
            e.Handled = true;
            DarkListView l = IsOpen ? _list : null;
            if (l != null) { l.SetSelectedIndexSilent(at); l.EnsureVisible(at); l.Invalidate(); }
            else SetSelected(at, true);
        }

        /// <summary>
        /// The item typed letters go to from the item at `from` (-1: none): the same letter again and again walks the items
        /// that begin with it, from the one after `from` on; a word goes to the first item from `from` on that begins with
        /// it - both round past the end. Capitals as the language writes them (L.Upper: Turkish i / İ). -1: none.
        /// </summary>
        int FindTyped(string typed, int from)
        {
            string up = L.Upper(typed);
            bool same = true;
            for (int i = 1; i < up.Length; i++) if (up[i] != up[0]) { same = false; break; }
            string want = same ? up.Substring(0, 1) : up;
            int start = same ? from + 1 : Math.Max(0, from);
            for (int k = 0; k < _items.Length; k++)
            {
                int i = ((start + k) % _items.Length + _items.Length) % _items.Length;
                if (_items[i] != null && L.Upper(_items[i]).StartsWith(want, StringComparison.Ordinal)) return i;
            }
            return -1;
        }

        /// <summary>The room the chosen item's text has in the box: left of the chevron (OnPaint draws it there).</summary>
        Rectangle TextRect { get { return new Rectangle(Theme.S(10), 0, Math.Max(0, Width - Theme.S(10) - Theme.S(24)), Height); } }

        /// <summary>
        /// A choice cut off with "..." in a narrow box says all of it in a hover box - as the layer
        /// list's rows do. At the smallest window an effect panel's box read "Volume and screen brightness (the one th...",
        /// the part that tells the choices apart cut off. That and no more: the box's help text followed it.
        /// </summary>
        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            string item = SelectedItem;
            bool cut = !string.IsNullOrEmpty(item) && UiUtil.Measure(item, Theme.Body).Width > TextRect.Width;
            UiUtil.SetHoverBox(this, cut ? item : null);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (IsOpen && _list != null)
            {
                _list.Wheel(e.Delta, Theme.S(56));
                e.Handled = true;
            }
            base.OnMouseWheel(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            RectangleF r = Inset(ClientRectangle, 0.5f);
            float rad = Theme.SF(6);
            bool en = Enabled, open = IsOpen;
            // h = how much of the hover look shows, o = of the "list is open" look: both come and go over a moment
            double h = HoverT, o = !en ? 0.0 : (_openFade != null ? _openFade.Value : (open ? 1.0 : 0.0));
            Theme.FillRoundRect(g, r, rad, !en ? Theme.Panel : Theme.Mix(Theme.Panel2, Theme.Panel3, Math.Max(h, o)));
            Theme.DrawRoundRect(g, r, rad, Theme.Mix(Theme.Mix(Theme.Border, Theme.BorderLight, h), Theme.Accent2, o), Theme.SF(1));   // blue only while its list is open - not for mere focus (no focus lines)

            int chevW = Theme.S(24);
            string text = SelectedItem;
            Color tc = en ? Theme.Text : Theme.TextMuted;
            if (text == null) { text = _placeholder; tc = Theme.TextMuted; }
            UiUtil.DrawText(g, text, Theme.Body, TextRect, tc, UiUtil.TfLeft);

            float box = Theme.SF(11);
            var gb = new RectangleF(Width - chevW + (chevW - box) / 2f - Theme.SF(2), (Height - box) / 2f, box, box);
            Glyphs.Draw(g, open ? ButtonGlyph.Up : ButtonGlyph.ChevronDown, gb, en ? Theme.Mix(Theme.TextDim, Theme.Text, h) : Theme.TextMuted, Theme.SF(1.6));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) Close();
            base.Dispose(disposing);
        }
    }
}
