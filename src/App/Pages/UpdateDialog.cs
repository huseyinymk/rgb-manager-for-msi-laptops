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
using System.IO;
using System.Threading;
using RgbManagerForMsiLaptops.Ui;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// A newer version: what changed since this one, and the way to it - a button that downloads it (Updates.Installs), else the
    /// command to type and the download page. A dialog panel (ModalHost). UI thread only.
    /// </summary>
    public class UpdateDialog : DialogPanel
    {
        readonly Updates.Release _release;
        readonly DarkTextBox _notes;
        readonly DarkLabel _say;   // the command, how far the download is, or why it failed
        readonly DarkButton _install, _page, _copy, _later;
        readonly CancellationTokenSource _stop = new CancellationTokenSource();
        DarkButton[] _row = new DarkButton[0];   // the buttons shown, from the left

        /// <summary>The downloaded file when the dialog ended with OK, open (Updates.Download): whoever runs the dialog starts it and lets go of it.</summary>
        public FileStream File;

        public UpdateDialog(RgbAppContext app, Updates.Release release, Updates.From origin)
        {
            _release = release;
            Title = L.F("Update to {0}", release.Version);
            Resizable = true;
            Size = Theme.SZ(960, 640);
            var heads = new HashSet<string>(StringComparer.Ordinal);
            _notes = new DarkTextBox { Multiline = true, ReadOnly = true, Text = Updates.Readable(release.Notes, heads), Strong = heads, StrongFont = Theme.Bold(13) };
            Controls.Add(_notes);
            _say = new DarkLabel { AutoSize = false, Wrap = true };
            Controls.Add(_say);
            _install = Add(L.T("Download and install"), Fetch, L.T("Installs the newer version. Your profiles and settings stay."));
            _page = Add(L.T("Open the download page"), delegate { Link.Releases.Open(this, app, L.T("Open the download page")); }, L.T("Opens the page of all versions in your browser."));
            _copy = Add(L.T("Copy"), delegate { Dialogs.CopyText(this, Title, Updates.Command(origin), L.T("The command was copied to the clipboard.")); }, L.T("Copies the command to the clipboard."));
            _later = Add(L.T("Later"), Close, L.T("Closes this window."));
            Explain.Set(_notes, Title, L.T("The text as its authors wrote it, in English."));
            if (Updates.Installs(release, origin)) Offer("", _install, _later);
            else if (origin == Updates.From.Download) Offer("", _page, _later);
            else if (origin == Updates.From.Winget) Offer(Updates.HowText(origin), _copy, _later);
            else Offer(Updates.HowText(origin), _page, _copy, _later);   // the file first, then the command that installs it
        }

        DarkButton Add(string text, Action click, string help)
        {
            var b = new DarkButton(text) { AutoSizeToText = true };
            b.Click += delegate { click(); };
            Explain.Set(b, text, help);
            Controls.Add(b);
            return b;
        }

        /// <summary>The line above the buttons, and the buttons there are now; the first one is the highlighted one, and Enter's.</summary>
        void Offer(string say, params DarkButton[] row)
        {
            _say.Text = say;
            _row = row;
            foreach (DarkButton b in new[] { _install, _page, _copy, _later }) { b.Visible = Array.IndexOf(row, b) >= 0; b.Primary = b == row[0] && b != _later; }
            OkButton = row[0]; FirstFocus = row[0];
            LayoutControls();
        }

        /// <summary>The download, on a thread of its own; the dialog ends with it. Closed before that, it stops.</summary>
        void Fetch()
        {
            CancellationToken stop = _stop.Token;
            _later.Text = L.T("Cancel");
            Offer(Progress(0), _later);
            _later.Select();
            ThreadPool.QueueUserWorkItem(delegate
            {
                string why;
                FileStream file = Updates.Download(_release, Updates.DownloadFolder, delegate(int p) { Application.Post(delegate { if (!IsClosed) _say.Text = Progress(p); }); }, stop, out why);
                Application.Post(delegate
                {
                    if (IsClosed) { if (file != null) file.Dispose(); return; }
                    if (file != null) { File = file; DialogResult = DialogResult.OK; Close(); return; }
                    _later.Text = L.T("Later");
                    Offer(why, _install, _page, _later);
                    _install.Select();
                });
            });
        }

        static string Progress(int percent) { return L.F("Downloading… {0}", L.Num(percent, "0", "%")); }

        protected override bool OnClosing() { _stop.Cancel(); return true; }

        protected override void OnResize(EventArgs e) { base.OnResize(e); LayoutControls(); }

        void LayoutControls()
        {
            int pad = Theme.S(12), gap = Theme.S(8);
            int w = ClientSize.Width, h = ClientSize.Height;
            if (_row.Length == 0 || w < 100 || h < 100) return;
            int x = w - pad, y = h - pad - _later.Height;
            for (int i = _row.Length - 1; i >= 0; i--) { _row[i].Location = new Point(x - _row[i].Width, y); x -= _row[i].Width + gap; }
            int text = _say.Text.Length == 0 ? 0 : UiUtil.MeasureWrap(_say.Text, _say.Font, w - pad * 2).Height + Theme.S(4);
            _say.SetBounds(pad, y - gap - text, w - pad * 2, text);
            _notes.SetBounds(pad, pad, w - pad * 2, (text == 0 ? y : _say.Top) - gap - pad);
        }
    }
}
