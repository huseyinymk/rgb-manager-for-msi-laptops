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
using RgbManagerForMsiLaptops.Engine;
using RgbManagerForMsiLaptops.Ui;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>What is on this computer already, against the file that was opened (the registry's entries; the pictures and the self-test make their own).</summary>
    internal sealed class SetupState
    {
        /// <summary>The installed copy: none, or older, the same or newer than this file.</summary>
        public enum Copy { None, Older, Same, Newer }

        public Copy Installed;
        public string Version = "", Folder = "";
        /// <summary>Profiles and settings of the app are there - an installed copy's, or left by one that was removed.</summary>
        public bool HasData;
        /// <summary>This file is a build of the source code: it is updated from its folder, not from the internet.</summary>
        public bool IsBuild;

        public static SetupState Read()
        {
            var s = new SetupState { HasData = Installer.HasUserData, IsBuild = Installer.IsBuild(RgbAppContext.ExePath) };
            s.Installed = CopyOf(Installer.IsInstalled, Installer.CompareWithInstalled());
            if (s.Installed == Copy.None) return s;
            s.Version = Installer.InstalledVersion ?? "?";
            s.Folder = Installer.InstallDir;
            return s;
        }

        /// <summary>compare: this file's version against the installed one's
        /// (Installer.CompareWithInstalled).</summary>
        static Copy CopyOf(bool installed, int compare)
        {
            if (!installed) return Copy.None;
            return compare > 0 ? Copy.Older : compare < 0 ? Copy.Newer : Copy.Same;
        }
    }

    /// <summary>
    /// The setup window: what an exe shows that is not the installed copy (there are no portable
    /// copies; a development run, --dev, and the pictures, --ui-shots, go past it: Program). Nothing installed: a wizard -
    /// welcome, the terms, the folder and the switches, the install; the app then opens on its own first screens (WelcomePage).
    /// A copy installed already: what it is and where, and what fits - update, install again, or put this older version in
    /// its place -, with opening, resetting and uninstalling it beside. The work is done by a copy of this exe that this
    /// window starts and waits for (--install-to, --reset, --uninstall: Program), which asks for administrator rights itself
    /// where the folder needs them.
    /// It explains nothing: a screen has its name, its choices and its buttons, and a line of text only where
    /// something stands in the way.
    /// </summary>
    public sealed class InstallerForm : Form
    {
        internal enum Step { Welcome, Terms, Options, Installed, Working, Failed }

        readonly ScrollHost _page;     // content taller than the screen scrolls, the buttons at its end
        AppIcon _icon;
        DarkLabel _title, _text, _small, _folderLabel, _folderNote;
        DarkTextBox _terms, _folder;
        ToggleSwitch _read, _updates, _autostart, _desktop;
        DarkButton _browse, _reset, _uninstall, _left, _next;
        DropDown _language;
        Control[] _all;
        string _chosen;                // the language the user took from the list; null: none - the app goes with Windows'
        readonly Dictionary<DarkButton, Action> _does = new Dictionary<DarkButton, Action>();
        readonly HashSet<Control> _shown = new HashSet<Control>();   // what the step shows (Visible reads false before the window is)

        SetupState _state;
        Step _step;
        string _doing = L.T("Installing…");   // what Working says is being done

        public InstallerForm() : this(SetupState.Read()) { }

        internal InstallerForm(SetupState state)
        {
            _state = state;
            // the looks fade here too, as the settings of an installed copy have it (read from the file alone: no data folder is made)
            AppSettings saved = AppStore.PeekSettings();
            Motion.Configure(saved != null ? saved.UiMotion : null);
            BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.Body;
            Resizable = false;
            ClientSize = new Size(Theme.S(WidthPx), Theme.S(HeightPx));
            _page = new ScrollHost(); _page.Dock = DockStyle.Fill; Controls.Add(_page);
            Build();
            Show(FirstStep);
        }

        /// <summary>Every control of the window, with its texts in the language now; made anew when another one is chosen.</summary>
        void Build()
        {
            if (_all != null) foreach (Control c in _all) { _page.Content.Controls.Remove(c); c.Dispose(); }
            _does.Clear();
            Text = L.F("{0} Setup", Installer.AppName);
            _icon = new AppIcon(false);
            _title = Centered(26); _title.Bold = true;
            _text = Centered(15); _text.Dim = true;
            _small = Centered(12); _small.Muted = true;
            _small.Text = L.T("Version:") + " " + Installer.Version;
            List<L.LanguageInfo> languages = L.Available();
            _language = new DropDown(); _language.Size = Theme.SZ(220, 32);
            _language.Items = languages.ConvertAll(l => l.Name).ToArray();
            _language.SetSelectedIndexSilent(Math.Max(0, languages.FindIndex(l => l.Code == (L.Code.Length > 0 ? L.Code : "en"))));
            _language.SelectedIndexChanged += delegate
            {
                _chosen = languages[_language.SelectedIndex].Code;
                L.Use(_chosen);
                BeginInvoke((Action)delegate   // (not inside the list's own click: it goes too)
                {
                    string folder = _folder.Text;
                    bool read = _read.Checked, updates = _updates.Checked, autostart = _autostart.Checked, desktop = _desktop.Checked;
                    Build();
                    _folder.Text = folder; _read.Checked = read; _updates.Checked = updates; _autostart.Checked = autostart; _desktop.Checked = desktop;
                    Show(Step.Welcome);
                });
            };

            _terms = new DarkTextBox(); _terms.Multiline = true; _terms.ReadOnly = true;
            _terms.Text = TextDialog.Flowing(Assets.License); _terms.Centered = TextDialog.Headings(Assets.License);
            _read = Choice(L.T("I have read the terms"), false);
            _read.CheckedChanged += delegate { _next.Enabled = _read.Checked; };

            _folderLabel = new DarkLabel(); _folderLabel.Text = L.T("Install to");
            _folder = new DarkTextBox(); _folder.Text = Installer.DefaultInstallDir;
            _folder.TextChanged += delegate { LookAtFolder(); };
            _browse = Button(L.T("Browse"), Browse);
            _folderNote = new DarkLabel(); _folderNote.AutoSize = false; _folderNote.Wrap = true; _folderNote.TextColor = Theme.Warn;
            _updates = Choice(L.T("Check for updates automatically"), true);
            _autostart = Choice(L.T("Start with Windows"), true);
            _desktop = Choice(L.T("Create a desktop shortcut"), false);
            _reset = Button(L.T("Reset profiles and settings"), Reset);
            _uninstall = Button(L.T("Uninstall"), Uninstall);
            _left = Button("", null); _next = Button("", null); _next.Primary = true;

            _all = new Control[] { _icon, _title, _text, _language, _small, _terms, _read, _folderLabel, _folder, _browse, _folderNote, _updates, _autostart, _desktop, _reset, _uninstall, _left, _next };
            foreach (Control c in _all) _page.Content.Controls.Add(c);
        }

        const int WidthPx = 720, HeightPx = 560;

        static DarkLabel Centered(double px) { var l = new DarkLabel(); l.FontPx = px; l.AutoSize = false; l.Wrap = true; l.TextAlign = ContentAlignment.TopCenter; return l; }
        static ToggleSwitch Choice(string label, bool on) { var s = new ToggleSwitch(label); s.Box = true; s.SetCheckedSilent(on); return s; }
        DarkButton Button(string text, Action does)
        {
            var b = new DarkButton(text); b.AutoSizeToText = true;
            _does[b] = does;
            b.Click += delegate { _does[b](); };
            return b;
        }

        // ------------------------------------------------------------------ the steps

        Step FirstStep { get { return _state.Installed == SetupState.Copy.None ? Step.Welcome : Step.Installed; } }

        internal void Show(Step step)
        {
            _step = step;
            _shown.Clear();
            _shown.Add(_title); _shown.Add(_next);
            _next.Enabled = true;
            switch (step)
            {
                case Step.Welcome:
                    _shown.Add(_icon); _shown.Add(_text); _shown.Add(_language); _shown.Add(_small);
                    _title.Text = Installer.AppName;
                    _text.Text = L.T("Setup Wizard");
                    Buttons(null, null, L.T("Continue"), delegate { Show(Step.Terms); });
                    break;
                case Step.Terms:
                    _shown.Add(_terms); _shown.Add(_read);
                    _title.Text = L.T("Terms of use");
                    _next.Enabled = _read.Checked;
                    Buttons(L.T("Back"), delegate { Show(Step.Welcome); }, L.T("Continue"), delegate { Show(Step.Options); });
                    break;
                case Step.Options:
                    foreach (Control c in new Control[] { _folderLabel, _folder, _browse, _folderNote, _autostart, _desktop }) _shown.Add(c);
                    if (!_state.IsBuild) _shown.Add(_updates);
                    if (_state.HasData) _shown.Add(_reset);
                    _title.Text = L.T("Installation options");
                    Buttons(L.T("Back"), delegate { Show(Step.Terms); }, L.T("Install"), InstallNew);
                    LookAtFolder();
                    break;
                case Step.Installed: ShowInstalled(); break;
                case Step.Working:
                    _shown.Remove(_next);
                    _shown.Add(_icon);
                    _title.Text = _doing;
                    break;
                default:
                    _shown.Add(_icon);
                    _title.Text = L.T("The app could not be installed");
                    Buttons(L.T("Close"), Close, L.T("Try again"), delegate { Show(_state.Installed == SetupState.Copy.None ? Step.Options : Step.Installed); });
                    break;
            }
            foreach (Control c in _all) c.Visible = _shown.Contains(c);
            DoLayout();
            SetFocus(step == Step.Terms && !_read.Checked ? _read : _next.Enabled ? _next : (Control)_left);
        }

        void Buttons(string left, Action onLeft, string next, Action onNext)
        {
            if (left != null) { _left.Text = left; _does[_left] = onLeft; _shown.Add(_left); }
            _next.Text = next; _does[_next] = onNext;
        }

        /// <summary>A copy is installed. The highlighted button - the one Enter presses - never puts an older version in a newer one's place.</summary>
        void ShowInstalled()
        {
            _shown.Add(_icon); _shown.Add(_text); _shown.Add(_uninstall);
            if (_state.HasData) _shown.Add(_reset);
            Action put = delegate { Run(new[] { "--install-to", Installer.UpdateTargetFor(_state.Folder) }, L.T("Installing…"), true); };
            string where = L.F("Version {0} is installed in\r\n{1}", _state.Version, _state.Folder);
            switch (_state.Installed)
            {
                case SetupState.Copy.Older:
                    _title.Text = L.F("Update to version {0}", Installer.Version);
                    _text.Text = where;
                    Buttons(L.T("Open the installed copy"), Open, L.T("Update"), put);
                    break;
                case SetupState.Copy.Same:
                    _title.Text = L.T("This version is already installed");
                    _text.Text = where;
                    Buttons(L.T("Install again"), put, L.T("Open the installed copy"), Open);
                    break;
                default:
                    _title.Text = L.T("A newer version is already installed");
                    _text.Text = where + "\r\n\r\n" + L.F("This file is version {0}.", Installer.Version);
                    Buttons(L.T("Install this older version"), put, L.T("Open the installed copy"), Open);
                    break;
            }
        }

        // ------------------------------------------------------------------ the folder

        void Browse()
        {
            string dir = Application.Platform.OpenFolder(this, L.T("Install to"));
            if (dir != null) _folder.Text = OwnFolderIn(dir);
        }

        /// <summary>The folder for a place the user chose: one of the app's name in it - or the place itself when it has that name already.</summary>
        static string OwnFolderIn(string dir)
        {
            return string.Equals(Path.GetFileName(dir.TrimEnd('\\')), Installer.AppName, StringComparison.OrdinalIgnoreCase) ? dir : Path.Combine(dir, Installer.AppName);
        }

        /// <summary>Says what is wrong with the folder in the box; Install waits for one that can be used.</summary>
        void LookAtFolder()
        {
            string target, error;
            bool ok = Installer.MayInstallInto(_folder.Text, out target, out error);
            _folderNote.Text = ok ? "" : error;
            if (_step == Step.Options) { _next.Enabled = ok; DoLayout(); }
        }

        // ------------------------------------------------------------------ the work

        void InstallNew()
        {
            string target, error;
            if (Installer.MayInstallInto(_folder.Text, out target, out error)) Run(FirstInstall(target), L.T("Installing…"), true);
        }

        /// <summary>The switches of a first install: the folder, and what was chosen on the screens.</summary>
        string[] FirstInstall(string target)
        {
            var a = new List<string> { "--install-to", target, "--first-install" };
            if (!_updates.Checked) a.Add("--no-updates");
            if (!_autostart.Checked) a.Add("--no-autostart");
            if (_desktop.Checked) a.Add("--desktop-shortcut");
            if (_chosen != null) { a.Add("--language"); a.Add(_chosen); }
            return a.ToArray();
        }

        void Open()
        {
            if (!Installer.StartInstalled("")) Dialogs.Message(this, Installer.AppName, L.T("The installed copy could not be started."));
            else Close();
        }

        void Reset()
        {
            if (Dialogs.Confirm(this, L.T("Reset profiles and settings"), L.T("Your profiles and settings will be deleted. This cannot be undone."), L.T("Delete"), L.T("Cancel"), true))
                Run(new[] { "--reset" }, L.T("Resetting…"), false);
        }

        void Uninstall()
        {
            bool dataToo;
            if (Dialogs.ConfirmUninstall(this, out dataToo)) Run(Installer.UninstallSwitches(dataToo), L.T("Uninstalling…"), false);
        }

        /// <summary>
        /// Starts this exe with the switches and waits for it, the window still there. It tells its failures itself. An install
        /// that went well has started the app, and an uninstall has said so: the window closes. After anything else the window
        /// shows what there is now.
        /// </summary>
        void Run(string[] switches, string doing, bool install)
        {
            Step back = _step;
            _doing = doing;
            Show(Step.Working);
            ThreadPool.QueueUserWorkItem(delegate
            {
                int code; string error;
                bool ran = Installer.RunAndWait(switches, out code, out error);
                BeginInvoke((Action)delegate
                {
                    if (!ran) Dialogs.Message(this, Installer.AppName, L.T("It could not be started:") + " " + error);
                    bool was = _state.Installed != SetupState.Copy.None;
                    _state = SetupState.Read();
                    if (!install && was && _state.Installed == SetupState.Copy.None) { _step = back; Close(); return; }
                    if (install) { if (ran && code == 0) { _step = back; Close(); } else Show(Step.Failed); }
                    else Show(back == Step.Options && _state.Installed == SetupState.Copy.None ? Step.Options : FirstStep);
                });
            });
        }

        /// <summary>Esc closes the window, as it closes any dialog of Windows - not while the work is being done.</summary>
        protected override bool ProcessDialogKey(Keys keyData)
        {
            if (keyData == Keys.Escape) { Close(); return true; }
            return base.ProcessDialogKey(keyData);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (_step == Step.Working && e.CloseReason == CloseReason.UserClosing) e.Cancel = true;
            base.OnFormClosing(e);
        }

        // ------------------------------------------------------------------ layout

        /// <summary>
        /// Before the window is first seen it has the scale of the screen it opens on and fits its work
        /// area, as the main window does (MainForm.OnLoad); a window cut shorter scrolls.
        /// </summary>
        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            if (Math.Abs(Host.Scale - Theme.Scale) > 0.001) { Theme.Scale = Host.Scale; Rescale(); }
            DoLayout();
        }

        /// <summary>Moved to a screen of another scale: the window takes it.</summary>
        protected override void OnScaleChanged(double scale)
        {
            base.OnScaleChanged(scale);
            Theme.Scale = scale;
            Rescale();
            DoLayout();
        }

        /// <summary>The sizes made at the old scale made again at Theme.Scale.</summary>
        void Rescale()
        {
            Font = Theme.Body;
            _terms.Font = Theme.Body;
            foreach (Control c in _all)
            {
                if (c is DarkLabel l) l.FontPx = l.FontPx;   // (an auto-sized label fits its text again)
                else if (c is ToggleSwitch s) s.Size = s.GetPreferredSize(Size.Empty);
                else if (c is DarkButton b) b.AutoSizeToText = true;
                else if (c is DropDown d) d.Size = Theme.SZ(220, 32);
            }
        }

        static int Wrapped(DarkLabel l, int w) { return UiUtil.MeasureWrap(l.Text, l.TextFont, w).Height + Theme.S(4); }

        void DoLayout()
        {
            if (_next == null || _all == null) return;
            int pad = Theme.S(32), gap = Theme.S(12), width = Theme.S(WidthPx), height = Theme.S(HeightPx);
            int w = width - pad * 2, y = pad;
            if (_shown.Contains(_icon))
            {
                // in the middle of the room above the buttons
                int block = Theme.S(96) + Theme.S(20) + Wrapped(_title, w) + gap + (_shown.Contains(_text) ? Wrapped(_text, w) + gap : 0) + (_shown.Contains(_language) ? Theme.S(8) + _language.Height : 0)
                            + (_shown.Contains(_uninstall) ? Theme.S(8) + _uninstall.Height + gap : 0);
                int room = height - pad - (_shown.Contains(_next) ? _next.Height + pad : 0);
                y = Math.Max(pad, (room - block) / 2);
            }
            if (_shown.Contains(_icon)) { int side = Theme.S(96); _icon.SetBounds((width - side) / 2, y, side, side); y = _icon.Bottom + Theme.S(20); }
            foreach (DarkLabel l in new[] { _title, _text }) if (_shown.Contains(l)) { l.SetBounds(pad, y, w, Wrapped(l, w)); y = l.Bottom + gap; }
            y += Theme.S(8);
            if (_shown.Contains(_language)) { _language.Location = new Point((width - _language.Width) / 2, y); y = _language.Bottom + gap; }

            int buttons = _next.Height + Theme.S(12) + pad, small = Wrapped(_small, w);   // the rows at the window's end
            switch (_step)
            {
                case Step.Terms:
                    _read.Location = new Point(pad, height - buttons - _read.Height - gap);
                    _terms.SetBounds(pad, y, w, Math.Max(Theme.S(120), _read.Top - gap - y));
                    y = _read.Bottom + gap;
                    break;
                case Step.Options:
                    _folderLabel.Location = new Point(pad, y); y = _folderLabel.Bottom + Theme.S(4);
                    _folder.SetBounds(pad, y, w - _browse.Width - gap, _browse.Height);
                    _browse.Location = new Point(pad + w - _browse.Width, y + (_folder.Height - _browse.Height) / 2); y = _browse.Bottom + Theme.S(6);
                    if (_folderNote.Text.Length > 0) Place(_folderNote, pad, ref y, w); else _folderNote.SetBounds(pad, y, w, 0);
                    y += Theme.S(18);
                    if (_shown.Contains(_updates)) Place(_updates, pad, ref y, w);
                    Place(_autostart, pad, ref y, w); Place(_desktop, pad, ref y, w);
                    if (_shown.Contains(_reset)) { y += Theme.S(14); Place(_reset, pad, ref y, w); }
                    break;
                case Step.Installed:
                    int row = _uninstall.Width + (_shown.Contains(_reset) ? _reset.Width + gap : 0), x = (width - row) / 2;
                    if (_shown.Contains(_reset)) { _reset.Location = new Point(x, y); x = _reset.Right + gap; }
                    _uninstall.Location = new Point(x, y); y = _uninstall.Bottom + gap;
                    break;
            }

            // what needs more than the window's height scrolls, and so does a window cut to a small screen
            height = Math.Max(height, y + (_shown.Contains(_small) ? small + gap : 0) + buttons);
            int by = height - pad - _next.Height;
            bool two = _shown.Contains(_left);
            int bx = (width - _next.Width - (two ? _left.Width + gap : 0)) / 2;
            if (two) { _left.Location = new Point(bx, by); bx = _left.Right + gap; }
            _next.Location = new Point(bx, by);
            _small.SetBounds(pad, by - gap - small, w, small);

            _page.Content.Height = height;
            int most = Host != null ? Host.WorkingArea.Height - Math.Max(0, Host.OuterSize.Height - ClientSize.Height) : height;
            ClientSize = new Size(width, Math.Min(height, most));
            _page.UpdateScroll();
        }

        static void Place(Control c, int x, ref int y, int w)
        {
            if (c is DarkLabel l) c.SetBounds(x, y, w, Wrapped(l, w)); else c.Location = new Point(x, y);
            y = c.Bottom + Theme.S(10);
        }

        /// <summary>The window as a bitmap (--ui-shots).</summary>
        public Bitmap Snapshot()
        {
            var bmp = new Bitmap(Width, Height);
            DrawToBitmap(bmp, new Rectangle(0, 0, Width, Height));
            return bmp;
        }
    }
}
