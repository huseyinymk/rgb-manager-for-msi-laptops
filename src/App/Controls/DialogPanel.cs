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

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// Base of every dialog of the app. A dialog is a panel, not a window: ModalHost shows it as a PAGE in
    /// the main window's middle area - the current page makes way, the bars stay, a heading with the title
    /// and a close button sits above the panel - and runs a nested message loop until Close(), so the dialog
    /// behaves like a modal window (Esc cancels, Enter presses OkButton - a focused button presses itself -, Tab
    /// stays inside) while remaining part of the one window. Without a window to live in (the questions asked before the main window exists) ModalHost
    /// wraps it in a real dialog window. Subclasses lay their controls out in the panel's client area; Size is the
    /// wanted content size (a Resizable panel gets the whole page area instead). UI thread only.
    /// </summary>
    public class DialogPanel : ContainerControl
    {
        string _title = "";
        bool _closed;

        /// <summary>Result set by the dialog's own buttons before Close(); None until then (Cancel after Esc / the close button).</summary>
        public DialogResult DialogResult = DialogResult.None;
        /// <summary>
        /// The button Enter presses - unless the focus is on a button, which presses itself, or in a multi-line text box.
        /// A control that takes Enter only as a second Space (a color swatch, a closed drop-down, a switch) leaves it to
        /// this button while there is one (EnterIsTheDialogs).
        /// </summary>
        public DarkButton OkButton;
        /// <summary>
        /// The control that has the focus when the dialog opens; null = the first one in the tab order.
        /// A question opens on its highlighted button, so that Enter gives the answer the eye takes for the default one:
        /// the buttons were added from the right, the rightmost - Cancel, Later, No - came first in the tab order and had
        /// the focus, and Enter answered with it.
        /// </summary>
        public Control FirstFocus;
        /// <summary>Raised once the dialog is on screen (focus, selection).</summary>
        public event EventHandler Shown;
        /// <summary>Raised by Close() after OnClosing agreed; the host removes the panel then.</summary>
        public event EventHandler Closed;

        /// <summary>
        /// The interface is started first. A question or a message without
        /// the app's window - an uninstall's, an install's - is the first thing of it: laid out before, it took the scale 1 for its
        /// places and its window, and the letters came in the screen's 250 %, most of them cut off.
        /// </summary>
        public DialogPanel()
        {
            _ = Application.Platform;
            BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.Body;
        }

        /// <summary>Caption of the heading the host draws above the panel.</summary>
        public string Title { get { return _title; } set { _title = value ?? ""; } }

        /// <summary>true: the panel lays itself out for any size and fills the whole page area (an editor); false: it keeps its Size and stands centred as a card (a question).</summary>
        public bool Resizable;

        /// <summary>
        /// Set by the dialog page for a centred question: the panel paints itself as the app's card (a rounded
        /// Theme.Panel surface with a Theme.Border outline, like the home page cards) on the page's background. It
        /// has to be the panel's own paint: an outline drawn by the page around a square panel lost its corners
        /// under the panel ("open corners").
        /// </summary>
        internal bool DrawAsCard;

        public bool IsClosed { get { return _closed; } }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            if (!DrawAsCard) { base.OnPaintBackground(e); return; }
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            var r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
            Theme.FillRoundRect(g, r, Theme.SF(8), BackColor);
            Theme.DrawRoundRect(g, r, Theme.SF(8), Theme.Border, Theme.SF(1));
        }

        /// <summary>Closes the dialog (a Cancel when no result was set) unless OnClosing objects.</summary>
        public void Close()
        {
            if (_closed) return;
            if (!OnClosing()) return;
            if (DialogResult == DialogResult.None) DialogResult = DialogResult.Cancel;
            _closed = true;
            EventHandler h = Closed;
            if (h != null) h(this, EventArgs.Empty);
        }

        /// <summary>Last word before the dialog goes: stop workers, refuse when something is unfinished. Default: agree.</summary>
        protected virtual bool OnClosing() { return true; }

        /// <summary>Called by the host once the panel is on screen.</summary>
        protected virtual void OnShownDialog() { }

        internal void RaiseShown()
        {
            OnShownDialog();
            EventHandler h = Shown;
            if (h != null) h(this, EventArgs.Empty);
        }

        /// <summary>The host puts the focus where the dialog opens (FirstFocus, else the first control in the tab order).</summary>
        internal void FocusFirst()
        {
            if (FirstFocus != null && !FirstFocus.IsDisposed && FirstFocus.CanFocus) FirstFocus.Select();
            else SelectNextControl(null, true);
        }

        /// <summary>
        /// true when Enter pressed on c belongs to the dialog c sits in: a dialog whose OkButton can be pressed.
        /// A control that uses Enter only as a second Space - a color swatch opening its picker,
        /// a closed drop-down opening its list, a switch - asks here and leaves the key to the dialog then, as a Windows
        /// dialog does: in the Gradient dialog Enter opened the "From" color picker (the first field has the focus when
        /// it opens) instead of pressing Apply. On a page, with no default button around, Enter still works them.
        /// </summary>
        internal static bool EnterIsTheDialogs(Control c)
        {
            for (Control p = c != null ? c.Parent : null; p != null; p = p.Parent)
            {
                var d = p as DialogPanel;
                if (d != null) return d.OkButton != null && d.OkButton.Enabled && d.OkButton.Visible;
            }
            return false;
        }

        protected override bool ProcessDialogKey(Keys keyData)
        {
            if (keyData == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); return true; }
            if (keyData == Keys.Enter && OkButton != null && OkButton.Enabled && OkButton.Visible)
            {
                // the keyboard's repeat of a held Enter is no press of OK, as it
                // is none of a button (PressKeys): a dialog opened by an Enter on a button, or with Enter picking in its open
                // drop-down, was pressed OK by the first repeat when the key was held a moment longer - a new profile made
                // under the name offered, a rule or a timed action saved without a look
                Form window = FindForm();
                if (window != null && window.KeyRepeats) return true;
                Control focused = UiUtil.FocusedLeaf(this);
                var tb = focused as TextBox;
                if (tb == null || !tb.Multiline)
                {
                    // a number typed into a box is made final first: the box commits - and clamps - on
                    // its own Enter only, which never came here, and the button read a value that had followed the last
                    // keystroke that parsed ("24" in an hour box of 0-23 saved 2, "221" the value before)
                    NumberBox nb = NumberBox.Of(focused);
                    if (nb != null) nb.Commit();
                    OkButton.PerformClick();
                    return true;
                }
            }
            return base.ProcessDialogKey(keyData);
        }

        /// <summary>Tab wraps inside the dialog instead of wandering into the bars around the page.</summary>
        protected override bool ProcessTabKey(bool forward)
        {
            return SelectNextControl(ActiveControl, forward);
        }
    }

    /// <summary>
    /// A window whose middle area - the part between its bars, where the pages live - can show a dialog as a page:
    /// MainForm. ModalHost hides the current page and puts a DialogPage in its place; the bars stay in use.
    /// </summary>
    public interface IDialogPageHost
    {
        /// <summary>The container the pages live in.</summary>
        Control DialogArea { get; }
        /// <summary>The page shown there right now, or null.</summary>
        Control CurrentPage { get; }
    }

    /// <summary>
    /// Shows a DialogPanel modally inside a window (Run): as a PAGE in the window's middle area - the current page
    /// makes way, the bars stay, a heading with the title and a close button sits above the panel, which fills the
    /// area (Resizable) or stands centred in it as a card - with a nested message loop until the dialog closes.
    /// Without a usable window it becomes a dialog window of its own. Open() is the non-blocking half (the UI
    /// shots). Dialogs stack: a question asked from an open dialog page covers that page the same way. The
    /// navigation buttons cancel the open dialog pages (CancelAll) before they switch the page, in one move (Leave).
    /// UI thread only.
    /// </summary>
    public sealed class ModalHost : IDisposable
    {

        static readonly List<ModalHost> _open = new List<ModalHost>();

        readonly Form _host;
        readonly DialogPanel _dlg;
        DialogPage _page;
        Control _below;            // what the dialog page took the place of: the current page, or the dialog page below it
        bool _belowWasVisible;
        Control _focusBefore;
        bool _disposed;

        ModalHost(Form host, DialogPanel dlg) { _host = host; _dlg = dlg; }

        /// <summary>
        /// Runs a after what the interface does now, unless a dialog of the window is open by then: a question that opened
        /// meanwhile is answered first, and nothing comes over it.
        /// </summary>
        public static void WhenFree(Form host, Action a) { host.BeginInvoke(delegate { if (!IsModal(host)) a(); }); }

        /// <summary>true while a dialog page is open in this window (its shortcuts should stand back).</summary>
        public static bool IsModal(Form host)
        {
            foreach (ModalHost m in _open) if (m._host == host) return true;
            return false;
        }

        /// <summary>Closes every dialog page of a window with Cancel, the newest first; stops when one refuses (unfinished work).</summary>
        public static void CancelAll(Form host)
        {
            // no transition for these: whoever cancels them leaves the window, or moves to another page in one move (Leave)
            _quiet++;
            try
            {
                for (int guard = 0; guard < 16; guard++)
                {
                    ModalHost top = null;
                    for (int i = _open.Count - 1; i >= 0; i--) if (_open[i]._host == host) { top = _open[i]; break; }
                    if (top == null) return;
                    DialogPanel d = top._dlg;
                    d.DialogResult = DialogResult.Cancel;
                    d.Close();
                    if (!d.IsClosed) return;
                }
            }
            finally { _quiet--; }
        }

        static int _quiet;
        static Leaving _leaving;   // the move to another page that is being made right now, or null

        /// <summary>
        /// A move to another
        /// page, from its click to the moment the new page comes: dialog pages may have to close for it (CancelAll), and the page
        /// may ask about unsaved edits. Each of them melted back into the page under it first, or let it show unpainted, and only
        /// then the new page came in. While one of these is open a dialog page that closes leaves its picture standing over the
        /// window instead: the next question melts out of that picture, and so does the new page (Go). When the move is
        /// not made (a question answered with Cancel), the picture melts into the page that stays (Dispose). The page under the
        /// dialog page stays hidden until then: showing it only to hide it again took 150 ms between the click and the first
        /// frame.
        /// </summary>
        internal sealed class Leaving : IDisposable
        {
            internal readonly Form Host;
            readonly Leaving _outer;   // a click on another navigation button while the question of the first one is open
            PageTransition _picture;
            Action _back;
            Control _hidden;           // the page that would show again

            internal Leaving(Form host) { Host = host; _outer = _leaving; _leaving = this; }

            /// <summary>The move is made: the standing picture for it, or null when none is there (no dialog page was open, or the picture came off by itself).</summary>
            public PageTransition Go() { _hidden = null; return Take(); }

            /// <summary>The standing picture, for whatever comes out of it.</summary>
            internal PageTransition Take()
            {
                PageTransition p = _picture;
                _picture = null; _back = null;
                return p != null && !p.Ended ? p : null;
            }

            /// <summary>This page would show by now, had the dialog page over it closed in the usual way.</summary>
            internal bool Holds(Control page) { return page != null && page == _hidden; }

            /// <summary>A dialog page closes over this page: a picture that stands already stays (another dialog page closed just before); else its own. back: how it goes to the page when nobody moves on.</summary>
            internal void Keep(Control page, Func<PageTransition> picture, Action<PageTransition> back)
            {
                PageTransition p = Take() ?? picture();
                _picture = p; _hidden = page;
                _back = p != null ? delegate { back(p); } : (Action)null;
            }

            public void Dispose()
            {
                if (_leaving == this) _leaving = _outer;
                Action back = _back;
                Control page = _hidden;
                _picture = null; _back = null; _hidden = null;
                try { if (page != null && !page.IsDisposed) page.Visible = true; } catch { }
                if (back != null) back();
            }
        }

        /// <summary>Begins a move to another page of this window (Leaving).</summary>
        internal static Leaving Leave(Form host) { return new Leaving(host); }

        /// <summary>The window an owner stands for, when it can host a dialog right now; else null.</summary>
        static Form ResolveHost(Control owner)
        {
            Form f = owner as Form;
            if (f == null) { var c = owner as Control; if (c != null) f = c.FindForm(); }
            if (f == null || f.IsDisposed || !f.IsHandleCreated || !f.Visible) return null;
            return f;
        }

        /// <summary>Shows the dialog and waits for it to close. Returns the dialog's result (Cancel when it was closed by other means).</summary>
        public static DialogResult Run(Control owner, DialogPanel dlg)
        {
            if (dlg == null) return DialogResult.Cancel;
            Form host = ResolveHost(owner);
            if (host == null) return RunAsWindow(dlg);
            ModalHost m = Open(host, dlg);
            try
            {
                Application.RunUntil(() => dlg.IsClosed || host.IsDisposed || dlg.IsDisposed);
            }
            finally { m.Dispose(); }
            return dlg.DialogResult == DialogResult.None ? DialogResult.Cancel : dlg.DialogResult;
        }

        /// <summary>
        /// Puts the dialog page up without waiting (the UI shots); Dispose() (or the dialog's Close) takes it down. A dialog
        /// that throws while it is put up (its OnShownDialog or a Shown handler) is taken down again and the exception goes
        /// on to the caller: its page stayed on the screen and in the open dialogs - the window's
        /// shortcuts stood back for good - while Run's caller had the dialog disposed under it.
        /// </summary>
        public static ModalHost Open(Form host, DialogPanel dlg)
        {
            var m = new ModalHost(host, dlg);
            try { m.Show(); }
            catch { m.Dispose(); throw; }
            return m;
        }

        void Show()
        {
            // A dialog is usually opened from a button's click, i.e. inside that button's mouse-up, while the window
            // still holds the mouse capture for it (Form.MouseReleased lets go only after the handler returns - after this whole
            // modal run). With the capture held, every mouse message went to the hidden button: its hand cursor
            // showed everywhere and the first click on the new page only served to release it.
            if (_host.FocusedControl != null) _host.FocusedControl.Capture = false;
            // the control the user was on - not the form's ActiveControl, which stops at the nearest container: on a zone
            // page the focus came back to its split container, where Enter and typing went nowhere and every arrow key
            // moved the page's divider
            _focusBefore = UiUtil.FocusedLeaf(_host);
            var ph = _host as IDialogPageHost;
            Control area = ph != null ? ph.DialogArea : null;
            if (area == null || area.IsDisposed) area = _host;
            // the new dialog page takes the place of the newest open dialog page of this window, else of the current page
            for (int i = _open.Count - 1; i >= 0; i--) if (_open[i]._host == _host && _open[i]._page != null) { _below = _open[i]._page; break; }
            if (_below == null && ph != null) _below = ph.CurrentPage;
            // the page underneath stays on screen as a picture until the dialog page is complete, then melts into it
            PageTransition tr = null;
            if (_below != null && !_below.IsDisposed && _below.Parent == area)
            {
                if (_leaving != null && _leaving.Host == _host) tr = _leaving.Take() ?? PageTransition.Begin(area, _below);
                else if (_quiet == 0) tr = PageTransition.Begin(area, _below);
            }
            // the dialog page comes up UNDER the transition's layer: added and ordered while hidden, shown only when
            // the layer is in front of it again (what is shown in front of the layer is erased on the screen at once)
            _page = new DialogPage(_dlg);
            _page.Visible = false;
            if (_below != null && !_below.IsDisposed && _below.Parent == area) _page.Bounds = _below.Bounds;   // a hidden control is not docked: it would show up with the size it was born with, over the warning strip
            area.Controls.Add(_page);
            _page.BringToFront();   // in front of the pages, docked last: it gets the room below a visible banner
            if (tr != null) tr.Cover();
            _page.Visible = true;
            if (_below != null && !_below.IsDisposed && _below.Visible) { _belowWasVisible = true; _below.Visible = false; }
            else if (_leaving != null && _leaving.Holds(_below)) _belowWasVisible = true;   // hidden by the dialog page that closed just before
            _open.Add(this);
            _dlg.Closed += OnDialogClosed;
            Explain.KeepOnTop();
            try { _dlg.FocusFirst(); } catch { }
            try { _dlg.RaiseShown(); }
            catch { if (tr != null) tr.Finish(); throw; }   // (the opening picture comes off: Open takes the page down)
            // an editor fills the page and lines its picture up with the page it came from: a plain melt keeps that
            // picture where it is; a question card rises a little into its place
            if (tr != null) tr.Play(_page, _dlg.Resizable ? PageMove.Fade : PageMove.FadeRise, null, Rectangle.Empty, null, null);
        }

        void OnDialogClosed(object s, EventArgs e) { Dispose(); }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _open.Remove(this);
            try { _dlg.Closed -= OnDialogClosed; } catch { }
            Leaving leaving = _leaving != null && _leaving.Host == _host ? _leaving : null;
            PageTransition tr = null;
            bool kept = false;
            Control below = _below;
            PageMove move = _dlg.Resizable ? PageMove.Fade : PageMove.FadeSink;
            Action<PageTransition> back = delegate(PageTransition t) { try { t.Play(below, move, null, Rectangle.Empty, null, null); } catch { t.Finish(); } };
            try
            {
                if (_page != null && !_page.IsDisposed && _page.Parent != null && (_quiet == 0 || leaving != null) && _below != null && !_below.IsDisposed && _belowWasVisible && _below.Parent == _page.Parent)
                {
                    if (leaving != null) { leaving.Keep(below, delegate { return PageTransition.Begin(_page.Parent, _page); }, back); kept = true; }
                    else tr = PageTransition.Begin(_page.Parent, _page);
                }
            }
            catch { tr = null; }
            try
            {
                if (_page != null)
                {
                    _page.Controls.Remove(_dlg);   // the caller owns the dialog
                    Control parent = _page.Parent;
                    if (parent != null) parent.Controls.Remove(_page);
                    _page.Dispose();
                }
            }
            catch { }
            _page = null;
            try { if (_below != null && !_below.IsDisposed && _belowWasVisible && !kept) _below.Visible = true; } catch { }
            if (tr != null) back(tr);
            _below = null;
            try { if (_focusBefore != null && !_focusBefore.IsDisposed && _focusBefore.CanFocus) _focusBefore.Focus(); } catch { }
        }

        /// <summary>The fallback: a real dialog window around the panel.</summary>
        static DialogResult RunAsWindow(DialogPanel dlg)
        {
            using (var f = new Form())
            {
                f.Text = dlg.Title;
                f.Resizable = dlg.Resizable;
                f.BackColor = Theme.Bg; f.ForeColor = Theme.Text; f.Font = Theme.Body;
                f.ClientSize = dlg.Size;
                dlg.Dock = DockStyle.Fill;
                f.Controls.Add(dlg);
                f.Shown += delegate { try { dlg.FocusFirst(); } catch { } dlg.RaiseShown(); };
                EventHandler closed = delegate { try { if (!f.IsDisposed) f.Close(); } catch { } };
                dlg.Closed += closed;
                f.FormClosing += delegate(object s, FormClosingEventArgs e) { WindowClosing(dlg, e); };
                try { f.ShowDialog(); }
                finally
                {
                    dlg.Closed -= closed;
                    try { f.Controls.Remove(dlg); } catch { }
                    dlg.Dock = DockStyle.None;
                }
            }
            return dlg.DialogResult == DialogResult.None ? DialogResult.Cancel : dlg.DialogResult;
        }

        /// <summary>
        /// The window of RunAsWindow is closed (its X, Alt+F4, or its own Close after the dialog closed): the dialog closes
        /// with it - and when the dialog refuses (DialogPanel.OnClosing: something unfinished), the window stays, as a dialog
        /// page stays (CancelAll). The window closed whatever the dialog said, and the dialog was left
        /// not closed, its Closed never raised.
        /// </summary>
        static void WindowClosing(DialogPanel dlg, FormClosingEventArgs e)
        {
            dlg.Close();
            if (!dlg.IsClosed) e.Cancel = true;
        }

        /// <summary>
        /// The page a dialog is shown on: a section header with the title and, as its child above the rule, the same
        /// bordered close button the effect list's header has (one design for every close button); under it the
        /// panel - filling the page when it is Resizable (the editors: no padding, so an editor can line its picture
        /// up with the page it came from), else centred a little above the middle as a card (the questions; the
        /// panel paints the card itself, see DialogPanel.DrawAsCard).
        /// </summary>
        sealed class DialogPage : Panel
        {
            readonly DialogPanel _dlg;
            readonly SectionHeader _head;
            readonly IconButton _close;
            readonly Size _wanted;
            readonly bool _fill;

            public DialogPage(DialogPanel dlg)
            {
                _dlg = dlg;
                _wanted = dlg.Size;
                _fill = dlg.Resizable;
                BackColor = Theme.Bg;
                Dock = DockStyle.Fill;
                _head = new SectionHeader(dlg.Title);
                Controls.Add(_head);
                _close = new IconButton(ButtonGlyph.Close, L.T("Close")); _close.Flat = false; _close.TabStop = false;
                _close.Click += delegate { _dlg.DialogResult = DialogResult.Cancel; _dlg.Close(); };
                Explain.Set(_close, L.T("Close"), L.T("Leaves this page without applying anything, like the Cancel button or Esc."));
                _head.Controls.Add(_close);   // inside the header, above its rule - as in the effect list
                dlg.Dock = DockStyle.None;
                if (!_fill) { dlg.DrawAsCard = true; dlg.BackColor = Theme.Panel; }   // a question is a card; an editor is the page itself
                Controls.Add(dlg);
            }

            int SidePad { get { return Theme.S(16); } }
            int TopPad { get { return Theme.S(12 - SectionHeader.Rise); } }
            int HeadH { get { return Theme.S(SectionHeader.Tall); } }
            int ContentTop { get { return TopPad + HeadH + Theme.S(10); } }

            protected override void OnResize(EventArgs e) { base.OnResize(e); Arrange(); }

            void Arrange()
            {
                if (_head == null || _close == null || Width < 40 || Height < 40) return;
                int hw = Math.Max(40, Width - SidePad * 2);
                _head.SetBounds(SidePad, TopPad, hw, HeadH);
                _head.PlaceButton(_close);   // the effect list's close button exactly
                if (_fill)
                {
                    var area = new Rectangle(0, ContentTop, Width, Math.Max(40, Height - ContentTop));
                    if (_dlg.Bounds != area) _dlg.Bounds = area;
                    return;
                }
                var room = new Rectangle(SidePad, ContentTop, Math.Max(60, Width - SidePad * 2), Math.Max(40, Height - ContentTop - SidePad));
                int w = Math.Min(_wanted.Width, room.Width), h = Math.Min(_wanted.Height, room.Height);
                var r = new Rectangle(room.X + (room.Width - w) / 2, room.Y + (room.Height - h) * 2 / 5, w, h);   // a little above the middle
                if (_dlg.Bounds != r) _dlg.Bounds = r;
            }
        }
    }
}
