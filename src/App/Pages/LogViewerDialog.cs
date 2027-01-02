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
using System.Text;
using RgbManagerForMsiLaptops.Ui;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>Settings › Developers › Diagnostics › View log: the tail of log.txt in a monospaced box with Refresh / Copy. A dialog panel (ModalHost). UI thread only.</summary>
    public class LogViewerDialog : DialogPanel
    {
        const int TailBytes = 96 * 1024;

        readonly RgbAppContext _app;
        readonly DarkTextBox _text;
        readonly DarkButton _refresh, _copy, _openFolder, _close;
        readonly DarkLabel _info;

        public LogViewerDialog(RgbAppContext app)
        {
            _app = app;
            Title = L.T("Log");
            KeyPreview = true;
            Resizable = true;
            Size = Theme.SZ(960, 640);

            _text = new DarkTextBox();
            _text.Multiline = true; _text.ReadOnly = true; _text.WordWrap = false; _text.Font = Theme.Mono(12);
            Controls.Add(_text);
            _info = new DarkLabel(); _info.Muted = true; _info.AutoSize = false; Controls.Add(_info);
            _refresh = new DarkButton(L.T("Refresh")); _refresh.AutoSizeToText = true; _refresh.Click += delegate { LoadLog(); }; Controls.Add(_refresh);
            _copy = new DarkButton(L.T("Copy all")); _copy.AutoSizeToText = true; _copy.Click += delegate { Dialogs.CopyText(this, Title, _text.Text, L.T("The log shown was copied to the clipboard.")); }; Controls.Add(_copy);
            _openFolder = new DarkButton(L.T("Open data folder")); _openFolder.AutoSizeToText = true;
            _openFolder.Click += delegate { SettingsPage.OpenPath(_app.Store.DataDir); };   // the Diagnostics card's button of the same name does it so
            Controls.Add(_openFolder);
            _close = new DarkButton(L.T("Close")); _close.AutoSizeToText = true; _close.Click += delegate { Close(); }; Controls.Add(_close);
            // the viewer said nothing in the explain mode: no control of it - nor the dialog - had an entry
            Explain.Set(_text, L.T("Log"), L.F("The end of the app's log ({0} KB). F5 reads it again.", TailBytes / 1024));
            Explain.Set(_refresh, L.T("Refresh"), L.T("Reads the log file again (also F5)."));
            Explain.Set(_copy, L.T("Copy all"), L.T("Copies the log shown here to the clipboard, ready to paste into a message."));
            Explain.Set(_openFolder, L.T("Open data folder"), L.T("Opens the folder of your profiles, settings and the log."));
            Explain.Set(_close, L.T("Close"), L.T("Closes the log viewer."));
            LoadLog();
            LayoutControls();
        }

        /// <summary>F5 reads the log again. (Esc closes the viewer as it closes every dialog, in DialogPanel.ProcessDialogKey: the Esc case this handler had was never reached.)</summary>
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.F5) { e.Handled = true; LoadLog(); }
        }

        void LoadLog()
        {
            try
            {
                string path = _app.Store.LogPath;
                if (!File.Exists(path)) { _text.Text = L.T("(no log yet)"); _info.Text = path; return; }
                string content;
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    long len = fs.Length;
                    long from = Math.Max(0, len - TailBytes);
                    fs.Seek(from, SeekOrigin.Begin);
                    var buf = new byte[len - from];
                    int n = fs.Read(buf, 0, buf.Length);
                    content = Encoding.UTF8.GetString(buf, 0, n);
                    if (from > 0) { int nl = content.IndexOf('\n'); if (nl >= 0) content = content.Substring(nl + 1); }
                }
                _text.Text = content.Replace("\r\n", "\n").Replace("\n", "\r\n");
                ScrollToEnd();
                _info.Text = path + "  ·  " + L.F("{0} KB", (new FileInfo(path).Length / 1024));
            }
            catch (Exception ex) { _text.Text = L.T("The log could not be read:") + " " + L.Why(ex); }
        }

        /// <summary>
        /// The newest lines in sight: the caret at the end and the box scrolled to it. A text box scrolls only once it has
        /// its window (ScrollToCaret needs the handle), so the first reading - in the constructor - is scrolled again when
        /// the viewer is on screen (OnShownDialog).
        /// </summary>
        void ScrollToEnd()
        {
            _text.SelectionStart = _text.Text.Length;
            _text.ScrollToCaret();
        }

        /// <summary>
        /// On screen at last: the box goes to the newest lines - now, and once more after the layout
        /// of the first showing (BeginInvoke), which may still change the box's height. The viewer opened on the oldest of
        /// its 96 KB (the first reading's scroll came before the box had a window), so the latest entries - what one opens a
        /// log for - needed a scroll by hand every time; Refresh and F5 scrolled.
        /// </summary>
        protected override void OnShownDialog()
        {
            ScrollToEnd();
            try { BeginInvoke((Action)delegate { if (!IsDisposed && !_text.IsDisposed) ScrollToEnd(); }); } catch (InvalidOperationException) { }
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); LayoutControls(); }

        void LayoutControls()
        {
            if (_text == null || _close == null) return;
            int pad = Theme.S(12), gap = Theme.S(8);
            int w = ClientSize.Width, h = ClientSize.Height;
            if (w < 100 || h < 100) return;
            int by = h - pad - _close.Height;
            _refresh.Location = new Point(pad, by);
            _copy.Location = new Point(_refresh.Right + gap, by);
            _openFolder.Location = new Point(_copy.Right + gap, by);
            _close.Location = new Point(w - pad - _close.Width, by);
            _info.SetBounds(pad, pad, w - pad * 2, Theme.S(18));
            _text.SetBounds(pad, _info.Bottom + Theme.S(4), w - pad * 2, by - gap - _info.Bottom - Theme.S(4));
        }
    }
}
