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
using System.IO;
using RgbManagerForMsiLaptops.Ui;
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// Base of every page hosted by MainForm. Pages are created once and cached; MainForm calls the virtual
    /// hooks below. UI thread only.
    /// </summary>
    public abstract class PageBase : Panel
    {
        protected readonly RgbAppContext App;
        bool _shown;

        protected PageBase(RgbAppContext app)
        {
            App = app;
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Font = Theme.Body;
            Dock = DockStyle.Fill;
        }

        /// <summary>true between PageShown() and PageHidden().</summary>
        public bool IsPageVisible { get { return _shown; } }

        /// <summary>Called by MainForm when the page becomes the visible one.</summary>
        public void PageShown() { _shown = true; OnPageShown(); }
        /// <summary>Called by MainForm when another page replaces this one.</summary>
        public void PageHidden() { _shown = false; OnPageHidden(); }

        protected virtual void OnPageShown() { }
        protected virtual void OnPageHidden() { }

        /// <summary>Preview tick (Settings.PreviewFps) while the page is visible: pull frames from the loop into the views.</summary>
        public virtual void UpdatePreview() { }

        /// <summary>Approximately once per second while visible (status / stats refresh).</summary>
        public virtual void SlowTick() { }

        /// <summary>Recompute cached sizes after a DPI change (Theme.Scale already updated).</summary>
        public virtual void Relayout() { PerformLayout(); Invalidate(true); }

        /// <summary>A physical device status changed (UI thread).</summary>
        public virtual void OnDeviceStatusChanged() { }

        /// <summary>The active profile changed (UI thread).</summary>
        public virtual void OnProfileChanged() { }

        /// <summary>A zone's design was replaced through the app context (RgbAppContext.CommitDesign; UI thread); zoneId names the zone.</summary>
        public virtual void OnDesignChanged(string zoneId) { }

        /// <summary>Asked before another page replaces this one; return false to stay (e.g. the user cancelled a save prompt).</summary>
        public virtual bool CanLeave() { return true; }

        /// <summary>The whole window went to the tray while this page stays the current one (UI thread).</summary>
        public virtual void WindowHidden() { }

        /// <summary>The window came back from the tray with this page current (UI thread).</summary>
        public virtual void WindowShown() { }

        protected override void OnPaintBackground(PaintEventArgs e) { e.Graphics.Clear(BackColor); }

        /// <summary>
        /// The brightness a zone's page shows on its Brightness slider: the zone's own, or - while it
        /// follows the main brightness or the screen's - that value itself, as the loop takes it (RenderLoop.Effective): the
        /// screen's while it is known, the zone's own while it is not. The zone page's slider and the start page's card go by
        /// this one rule (the card said the zone's own stored value, which a zone that follows does not use). screen is
        /// asked only for a zone that follows the screen: a reading keeps a sampler thread alive.
        /// </summary>
        internal static double FollowedBrightness(DeviceDesign d, double master, Func<double> screen)
        {
            if (d == null) return 0;
            if (d.FollowMaster) return master;
            if (d.FollowScreen) { double s = screen(); if (s >= 0) return s; }
            return d.Brightness;
        }

        /// <summary>
        /// The "Start with Windows" switches' one way (the setup page's, Settings › General's): the
        /// autostart entries are written as the switch now says; when they cannot be, the switch slides back to what Windows
        /// has, as a click moved it, and a message says so. The setup page's switch slid back without a word. The entries
        /// are the setting (RgbAppContext.AutostartIsOn reads them): nothing of it goes into settings.json.
        /// </summary>
        protected void ApplyAutostart(ToggleSwitch sw)
        {
            if (App.SwitchAutostart(sw.Checked)) return;
            sw.SlideTo(App.AutostartIsOn());
            Dialogs.Message(FindForm(), L.T("Autostart"), L.T("The autostart entries could not be written."));
        }

        /// <summary>The built-in screen's brightness to the whole percent, below 0 while it is not known (FollowedBrightness's screen).</summary>
        protected static readonly Func<double> ScreenLevel = delegate { return SystemLevels.ScreenBrightnessRounded; };

        /// <summary>
        /// Puts a new text into a read-only report box where its reader is: the first line in sight and
        /// the selection stay (nothing is done when the text is the same). A text box given a new text scrolls to its top,
        /// and a selection put back does not scroll it: the Diagnostics report - made again once a second, as its meters
        /// change - threw the reader back to its first line within a second of a scroll down to the HID interfaces at its
        /// end. The setup page's device details and the hardware information are such boxes too.
        /// </summary>
        protected static void ShowReport(TextBox box, string text)
        {
            if (box == null || box.Text == text) return;
            int selStart = box.SelectionStart, selLength = box.SelectionLength;
            int first = box.FirstLine;
            box.Text = text;
            int start = Math.Min(selStart, text.Length);
            box.Select(start, Math.Min(selLength, text.Length - start));   // (a selection does not scroll the box)
            box.FirstLine = first;
        }
    }

    /// <summary>
    /// Vertical scroll container with a slim dark scrollbar (the native one is light themed). Put the content into
    /// Content (its Height defines the scroll range; its Width follows the host). Mouse wheel over any child scrolls
    /// unless the child handles the wheel itself (focused sliders, lists and param panels that scroll); a host with
    /// nothing to scroll passes it on to its own parent.
    /// </summary>
    public class ScrollHost : Panel
    {
        readonly Panel _content;
        int _scroll;
        bool _dragThumb, _hoverBar;
        int _dragOffset;
        readonly WheelGlide _wheel;   // a turn of the wheel glides; every other way of scrolling is immediate
        Fade _barFade;             // the thumb's highlight coming and going

        public ScrollHost()
        {
            BackColor = Theme.Bg;
            _content = new Panel();
            _content.BackColor = Theme.Bg;
            _content.Location = new Point(0, 0);
            Controls.Add(_content);
            _wheel = new WheelGlide(this, delegate { return _scroll; }, delegate { return MaxScroll; }, ScrollBy, Place);
        }

        public Panel Content { get { return _content; } }
        int BarWidth { get { return Theme.S(12); } }
        public int ContentWidth { get { return Math.Max(10, ClientSize.Width - BarWidth); } }

        int MaxScroll { get { return Math.Max(0, _content.Height - ClientSize.Height); } }
        bool HasBar { get { return _content.Height > ClientSize.Height; } }
        Rectangle BarRect { get { return new Rectangle(ClientSize.Width - Theme.S(8), Theme.S(2), Theme.S(6), ClientSize.Height - Theme.S(4)); } }

        Rectangle ThumbRect
        {
            get
            {
                if (!HasBar) return Rectangle.Empty;
                Rectangle bar = BarRect;
                int th = Math.Max(Theme.S(24), (int)((long)bar.Height * ClientSize.Height / Math.Max(1, _content.Height)));
                int ty = bar.Y + (int)((long)(bar.Height - th) * _scroll / Math.Max(1, MaxScroll));
                return new Rectangle(bar.X, ty, bar.Width, th);
            }
        }

        /// <summary>Call after the content height changed.</summary>
        public void UpdateScroll()
        {
            _content.Width = ContentWidth;
            SetScroll(_scroll);
            Invalidate();
        }

        void ScrollBy(int px) { SetScroll(_scroll + px); }
        public void ScrollTo(int px) { SetScroll(px); }

        /// <summary>Scrolls so that a control of the content is in sight (its top first, when it is taller than the room).</summary>
        public void BringIntoSight(Control c)
        {
            int room = ClientSize.Height;
            if (c.Top < _scroll || c.Height > room) ScrollTo(c.Top);
            else if (c.Bottom > _scroll + room) ScrollTo(c.Bottom - room);
        }

        void SetScroll(int v)
        {
            if (v > MaxScroll) v = MaxScroll;
            if (v < 0) v = 0;
            _wheel.Stop(v);   // a glide in progress ends here
            Place(v);
        }

        void Place(int v)
        {
            if (v > MaxScroll) v = MaxScroll;
            if (v < 0) v = 0;
            _scroll = v;
            _content.Top = -v;
            Invalidate();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            UpdateScroll();
        }

        /// <summary>
        /// Takes the wheel only when there is something to scroll: a wheel message marked handled
        /// goes no further, and a host that took it without a bar left the page around it standing still under the
        /// pointer (as DarkListView and ParamPanel did).
        /// </summary>
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (HasBar)
            {
                e.Handled = true;
                _wheel.Wheel(e.Delta, Theme.S(60), Theme.S(60));
            }
            base.OnMouseWheel(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (!HasBar) return;
            Graphics g = e.Graphics;
            Rectangle bar = BarRect, th = ThumbRect;
            Theme.FillRoundRect(g, new RectangleF(bar.X, bar.Y, bar.Width, bar.Height), bar.Width / 2f, Theme.Panel2);
            Theme.FillRoundRect(g, new RectangleF(th.X, th.Y, th.Width, th.Height), th.Width / 2f, Theme.Mix(Theme.Border, Theme.BorderLight, _barFade != null ? _barFade.Value : 0.0));
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || !HasBar) return;
            Rectangle th = ThumbRect;
            if (th.Contains(e.Location)) { _dragThumb = true; _dragOffset = e.Y - th.Y; Capture = true; ShowBar(); }
            else if (BarRect.Contains(e.Location))
            {
                int page = ClientSize.Height;
                ScrollBy(e.Y < th.Y ? -page : page);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            bool hover = BarRect.Contains(e.Location);
            if (hover != _hoverBar) { _hoverBar = hover; ShowBar(); }
            if (!_dragThumb) return;
            Rectangle bar = BarRect, th = ThumbRect;
            int range = bar.Height - th.Height;
            if (range <= 0) return;
            int ty = e.Y - _dragOffset - bar.Y;
            SetScroll((int)((long)ty * MaxScroll / range));
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            // the left button's release ends the thumb drag it began - not another button's
            if (_dragThumb && e.Button == MouseButtons.Left) { _dragThumb = false; Capture = false; ShowBar(); }
        }

        void ShowBar()
        {
            bool on = _dragThumb || _hoverBar;
            if (_barFade == null) { if (!on) return; _barFade = new Fade(this, 0.0); }
            _barFade.To(on ? 1.0 : 0.0, on ? Motion.HoverIn : Motion.HoverOut);
            Invalidate();
        }

        /// <summary>The capture went away in the middle of a thumb drag (Alt+Tab, a dialog): no mouse-up follows, and the page would go on scrolling with every mouse move.</summary>
        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (_dragThumb && !Capture) { _dragThumb = false; ShowBar(); }
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); if (_hoverBar) { _hoverBar = false; ShowBar(); } }
    }

    /// <summary>
    /// Dark themed modal dialogs (message, confirm, text prompt). They are panels shown inside the
    /// main window by ModalHost (a dialog window only while no main window exists). UI thread only.
    /// </summary>
    public static class Dialogs
    {
        static DialogPanel Build(string title, string message, int width, out DarkButton ok, out DarkButton cancel, out int contentBottom)
        {
            var f = new DialogPanel();
            f.Title = title;
            int pad = Theme.S(20);
            int w = Theme.S(width);
            var lbl = new DarkLabel();
            lbl.AutoSize = false; lbl.Wrap = true;
            lbl.Location = new Point(pad, pad);
            lbl.Width = w - pad * 2;
            lbl.Text = message ?? "";
            lbl.Height = UiUtil.MeasureWrap(lbl.Text, Theme.Body, lbl.Width).Height + Theme.S(4);
            f.Controls.Add(lbl);
            contentBottom = lbl.Bottom;
            ok = new DarkButton(L.T("OK")); ok.Primary = true;
            cancel = new DarkButton(L.T("Cancel"));
            f.Size = new Size(w, contentBottom + pad);
            return f;
        }

        /// <summary>
        /// Lays a dialog's row of buttons out along its bottom edge, flush right. The
        /// buttons kept the fixed width of a new DarkButton whatever text they got, and a longer one was cut at both
        /// ends - the driver test bench's "Run them too" is "Onları da çalıştır" in Turkish, 103 px in a 100 px button -
        /// and a row of long texts would run off the left edge of the dialog. Now each button is as wide as its text
        /// needs and never narrower than the standard 100 logical px (a button that sizes itself to its text keeps its
        /// width), and a row that does not fit the dialog's width widens the dialog: the message is wrapped again for
        /// the new width when the row follows it directly. bottom = where the content above the row ends; leftToRight =
        /// the buttons as they stand, the first at the left - added in that order, so that Tab walks them as the eye
        /// reads them; enter = the button Enter presses and the one that has the focus when the question opens (null:
        /// none). The buttons were added from the right: the rightmost - Cancel, Later, No - was the
        /// first tab stop, had the focus when the question came up, and took Enter itself (a focused button presses
        /// itself): Enter answered every question with its non-highlighted button. The questions'
        /// order - the answer first, OK then Cancel, as Windows' dialogs have it - is theirs; the strips of the zone page and
        /// of the frame editor end with their highlighted button at the far right (Cancel, Save / OK) on purpose: the editor
        /// stands in for the page's strip (DevicePage.LayoutBottom, FrameEditor.LayoutBar).
        /// </summary>
        static void PlaceRow(DialogPanel f, int width, int bottom, DarkButton enter, params DarkButton[] leftToRight)
        {
            int pad = Theme.S(20), gap = Theme.S(8);
            int w = Theme.S(width), row = 0;
            foreach (DarkButton b in leftToRight)
            {
                if (!b.AutoSizeToText) b.Width = Math.Max(Theme.S(100), b.GetPreferredSize(Size.Empty).Width);
                row += b.Width;
            }
            row += gap * Math.Max(0, leftToRight.Length - 1);
            if (row > w - pad * 2)
            {
                w = row + pad * 2;
                var message = f.Controls.Count > 0 ? f.Controls[0] as DarkLabel : null;   // Build's
                if (message != null && message.Bottom == bottom)
                {
                    message.Width = w - pad * 2;
                    message.Height = UiUtil.MeasureWrap(message.Text, Theme.Body, message.Width).Height + Theme.S(4);
                    bottom = message.Bottom;
                }
            }
            int y = bottom + Theme.S(16), x = w - pad - row, h = Theme.S(32);
            foreach (DarkButton b in leftToRight)
            {
                b.Location = new Point(x, y);
                x = b.Right + gap;
                h = Math.Max(h, b.Height);
                f.Controls.Add(b);
            }
            f.Size = new Size(w, y + h + pad);
            f.OkButton = enter;
            f.FirstFocus = enter;
        }

        /// <summary>The OK / Cancel row of a message or a prompt: OK is the highlighted button (Enter).</summary>
        static void PlaceButtons(DialogPanel f, int bottom, int width, DarkButton ok, DarkButton cancel)
        {
            if (cancel != null) PlaceRow(f, width, bottom, ok, ok, cancel);
            else PlaceRow(f, width, bottom, ok, ok);
        }

        /// <summary>
        /// Puts a text on the clipboard and says what came of it, under title: done when it worked,
        /// the reason when it did not (another program holding the clipboard, say). The copy buttons of the developer tools
        /// and of the log viewer swallowed a failure and said nothing when it worked either, while Settings' "Copy
        /// diagnostics" said both - one way for all of them now. An empty text goes as one space: the clipboard takes none.
        /// </summary>
        public static bool CopyText(Control owner, string title, string text, string done)
        {
            if (!Copy(owner, title, text)) return false;
            Message(owner, title, done);
            return true;
        }

        /// <summary>...and says only what went wrong: something else shows that it worked.</summary>
        public static bool Copy(Control owner, string title, string text)
        {
            try { _clipboard(string.IsNullOrEmpty(text) ? " " : text); return true; }
            catch (Exception ex) { Message(owner, title, L.T("Nothing was copied - the clipboard could not be written:") + " " + L.Why(ex)); return false; }
        }

        static Action<string> _clipboard = delegate(string text) { Application.SetClipboard(text); };

        /// <summary>What CopyText writes the clipboard with: the loop self-test hands it a clipboard of its own (one that takes the text, one that refuses), so the user's is not touched.</summary>
        internal static Action<string> ClipboardWriter { get { return _clipboard; } set { _clipboard = value; } }

        /// <summary>The system's dialog for a file to open: its path, or null when none was chosen. others: "All files" is a choice there too.</summary>
        public static string OpenFile(Control owner, string title, string kind, bool others, params string[] patterns)
        {
            return Application.Platform.OpenFile(owner != null ? owner.FindForm() : null, title, kind, patterns, others ? L.T("All files") : null);
        }

        /// <summary>
        /// ...for a place to save: the path, the ending added when it was left out; null when none was chosen. The dialog asks
        /// itself before a file there is replaced - by the name as it was typed. With the ending added that is another
        /// file: it was replaced without a word, so it is asked about here.
        /// </summary>
        public static string SaveFile(Control owner, string title, string kind, string ending, string name)
        {
            string path = Application.Platform.SaveFile(owner != null ? owner.FindForm() : null, title, kind, "*" + ending, name);
            if (path == null || path.EndsWith(ending, StringComparison.OrdinalIgnoreCase)) return path;
            path += ending;
            return !File.Exists(path) || Confirm(owner, title, L.F("A file {0} is there already. Replace it?", Path.GetFileName(path)), L.T("Replace"), true) ? path : null;
        }

        public static void Message(Control owner, string title, string message)
        {
            DarkButton ok, cancel; int bottom;
            using (DialogPanel f = Build(title, message, 420, out ok, out cancel, out bottom))
            {
                cancel.Dispose();
                ok.Click += delegate { f.DialogResult = DialogResult.OK; f.Close(); };
                PlaceButtons(f, bottom, 420, ok, null);
                ModalHost.Run(owner, f);
            }
        }

        public static bool Confirm(Control owner, string title, string message, string okText, bool danger)
        {
            return Confirm(owner, title, message, okText, null, danger);
        }

        /// <summary>Two-button question; okText / cancelText replace "OK" / "Cancel" when given.</summary>
        public static bool Confirm(Control owner, string title, string message, string okText, string cancelText, bool danger)
        {
            using (DialogPanel f = ConfirmPanel(title, message, okText, cancelText, danger))
                return ModalHost.Run(owner, f) == DialogResult.OK;
        }

        /// <summary>The panel Confirm runs, laid out but not run (the self-test measures its buttons).</summary>
        static DialogPanel ConfirmPanel(string title, string message, string okText, string cancelText, bool danger)
        {
            DarkButton ok, cancel; int bottom;
            DialogPanel f = Build(title, message, 420, out ok, out cancel, out bottom);
            if (!string.IsNullOrEmpty(okText)) ok.Text = okText;
            if (!string.IsNullOrEmpty(cancelText)) cancel.Text = cancelText;
            ok.Danger = danger; if (danger) ok.Primary = false;
            ok.Click += delegate { f.DialogResult = DialogResult.OK; f.Close(); };
            cancel.Click += delegate { f.DialogResult = DialogResult.Cancel; f.Close(); };
            // a question about something that cannot be undone (delete, clear, overwrite, uninstall) highlights no button,
            // and Enter keeps to Cancel: the red button is pressed only on purpose - with the mouse, or Tab first
            PlaceRow(f, 420, bottom, danger ? cancel : ok, ok, cancel);
            return f;
        }

        /// <summary>The question of an uninstall, from the app, the setup window or Windows' list of apps, with the box for the data - not ticked when it opens. true: uninstall.</summary>
        public static bool ConfirmUninstall(Control owner, out bool deleteData)
        {
            ToggleSwitch data;
            using (DialogPanel f = UninstallPanel(out data))
            {
                bool yes = ModalHost.Run(owner, f) == DialogResult.OK;
                deleteData = yes && data.Checked;
                return yes;
            }
        }

        /// <summary>The panel ConfirmUninstall runs, laid out but not run (the pictures, the self-test).</summary>
        internal static DialogPanel UninstallPanel(out ToggleSwitch data)
        {
            DarkButton ok, cancel; int bottom;
            DialogPanel f = Build(L.F("Uninstall {0}", Installer.AppName), L.F("{0} will be removed from this computer.", Installer.AppName), 480, out ok, out cancel, out bottom);
            data = new ToggleSwitch(L.T("Also delete my profiles and settings")); data.Box = true;
            data.Location = new Point(Theme.S(20), bottom + Theme.S(12));
            f.Controls.Add(data);
            ok.Text = L.T("Uninstall"); ok.Danger = true; ok.Primary = false;
            ok.Click += delegate { f.DialogResult = DialogResult.OK; f.Close(); };
            cancel.Click += delegate { f.DialogResult = DialogResult.Cancel; f.Close(); };
            PlaceRow(f, 480, data.Bottom, cancel, ok, cancel);   // (Enter keeps to Cancel, as Confirm's of what cannot be undone)
            return f;
        }

        /// <summary>Three-way question: Yes (primary) / No / Cancel. Escape = Cancel.</summary>
        public static DialogResult AskYesNoCancel(Control owner, string title, string message, string yesText, string noText)
        {
            using (DialogPanel f = YesNoCancelPanel(title, message, yesText, noText))
            {
                DialogResult r = ModalHost.Run(owner, f);
                return r == DialogResult.Yes || r == DialogResult.No ? r : DialogResult.Cancel;
            }
        }

        /// <summary>The panel AskYesNoCancel runs, laid out but not run (the self-test measures its buttons).</summary>
        static DialogPanel YesNoCancelPanel(string title, string message, string yesText, string noText)
        {
            DarkButton ok, cancel; int bottom;
            DialogPanel f = Build(title, message, 440, out ok, out cancel, out bottom);
            ok.Text = string.IsNullOrEmpty(yesText) ? L.T("Yes") : yesText;
            var no = new DarkButton(string.IsNullOrEmpty(noText) ? L.T("No") : noText);
            ok.Click += delegate { f.DialogResult = DialogResult.Yes; f.Close(); };
            no.Click += delegate { f.DialogResult = DialogResult.No; f.Close(); };
            cancel.Click += delegate { f.DialogResult = DialogResult.Cancel; f.Close(); };
            PlaceRow(f, 440, bottom, ok, ok, no, cancel);
            return f;
        }

        /// <summary>
        /// A list of choices, one full-width button each with an optional explanation underneath. Returns the index
        /// of the chosen option, or -1 when cancelled.
        /// </summary>
        public static int Pick(Control owner, string title, string message, string[] options, string[] details)
        {
            DarkButton ok, cancel; int bottom;
            const int width = 520;
            using (DialogPanel f = Build(title, message, width, out ok, out cancel, out bottom))
            {
                int pad = Theme.S(20), w = Theme.S(width);
                int y = bottom + Theme.S(12);
                int chosen = -1;
                for (int i = 0; i < options.Length; i++)
                {
                    int idx = i;
                    var b = new DarkButton(options[i]);
                    b.SetBounds(pad, y, w - pad * 2, Theme.S(36));
                    b.Click += delegate { chosen = idx; f.DialogResult = DialogResult.OK; f.Close(); };
                    f.Controls.Add(b);
                    y = b.Bottom;
                    if (details != null && i < details.Length && !string.IsNullOrEmpty(details[i]))
                    {
                        var d = new DarkLabel(); d.Muted = true; d.AutoSize = false; d.Wrap = true;
                        d.Text = details[i];
                        int dw = w - pad * 2 - Theme.S(8);
                        d.SetBounds(pad + Theme.S(8), y + Theme.S(2), dw, UiUtil.MeasureWrap(d.Text, Theme.Body, dw).Height + Theme.S(2));
                        f.Controls.Add(d);
                        y = d.Bottom;
                    }
                    y += Theme.S(10);
                }
                cancel.Click += delegate { f.DialogResult = DialogResult.Cancel; f.Close(); };
                cancel.Location = new Point(w - pad - cancel.Width, y + Theme.S(4));
                f.Controls.Add(cancel);
                f.Size = new Size(w, cancel.Bottom + pad);
                // no choice is highlighted, and the first one had the focus: Enter copied a design over another zone's
                // unasked. The list opens on Cancel - Enter leaves; Tab walks to the choices
                f.FirstFocus = cancel;
                ok.Dispose();
                return ModalHost.Run(owner, f) == DialogResult.OK ? chosen : -1;
            }
        }

        /// <summary>UI shots: a question panel laid out like AskYesNoCancel (the first button is the primary one) but not run - the caller opens and closes it.</summary>
        public static DialogPanel TestQuestion(string title, string message, string[] buttons)
        {
            DarkButton ok, cancel; int bottom;
            DialogPanel f = Build(title, message, 440, out ok, out cancel, out bottom);
            ok.Dispose(); cancel.Dispose();
            var row = new DarkButton[buttons.Length];
            for (int i = 0; i < buttons.Length; i++)
            {
                var b = new DarkButton(buttons[i]); b.Primary = i == 0;
                row[i] = b;
            }
            PlaceRow(f, 440, bottom, buttons.Length > 0 ? row[0] : null, row);
            return f;
        }

        /// <summary>Text prompt. Returns the trimmed text or null when cancelled / empty.</summary>
        public static string Prompt(Control owner, string title, string message, string initial)
        {
            DarkButton ok, cancel; int bottom;
            using (DialogPanel f = Build(title, message, 420, out ok, out cancel, out bottom))
            {
                int pad = Theme.S(20);
                var tb = new DarkTextBox();
                tb.Location = new Point(pad, bottom + Theme.S(10));
                tb.Width = Theme.S(420) - pad * 2;
                tb.Text = initial ?? "";
                f.Controls.Add(tb);
                ok.Click += delegate { f.DialogResult = DialogResult.OK; f.Close(); };
                cancel.Click += delegate { f.DialogResult = DialogResult.Cancel; f.Close(); };
                PlaceButtons(f, tb.Bottom, 420, ok, cancel);
                f.FirstFocus = tb;   // the prompt opens in its box (Enter there presses OK)
                f.Shown += delegate { tb.SelectAll(); };
                if (ModalHost.Run(owner, f) != DialogResult.OK) return null;
                string s = tb.Text.Trim();
                return s.Length == 0 ? null : s;
            }
        }
    }
}
