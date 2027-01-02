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
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// The setup page: shown while the first zone's controller has not come yet, and when a
    /// controller wants the user's word (the first start is the welcome's: WelcomePage) - found for the first time on this laptop, its remembered package gone, or
    /// several packages fitting it (RgbAppContext.ControllersToAsk). It lists the lighting controllers recognition
    /// found or expects, each with the device package that describes it (the Hardware tab's panels: "Check" turns the
    /// LEDs the package names for its test green and asks, "Choose another" shows the others, and "Make
    /// its package…" opens the LED mapping tool for a controller none describes), says so plainly when
    /// there is no controller the app knows (with the way to ask for support, and the HID interfaces there are),
    /// and offers a restart when a controller shows up that this session has no zones for. Continue opens the app once
    /// a controller answers. Nothing is installed; the app uses the drivers Windows has.
    /// </summary>
    public class SetupPage : PageBase
    {
        readonly ScrollHost _host;
        readonly DarkLabel _heading, _ask;
        readonly Card _controllersCard, _noneCard, _newCard;
        readonly DarkLabel _controllersHead, _noneHead, _noneText, _newText;
        readonly DarkButton _newRestart, _support;
        readonly List<ControllerPanel> _panels = new List<ControllerPanel>();
        readonly DarkLabel _diagHead;
        readonly DarkTextBox _diag;
        readonly DarkButton _copy, _recheck, _again, _continue;
        readonly ToggleSwitch _autostart;
        bool _checking;
        // what RunCheck decided to show: own flags, since a control inside a hidden page always reads Visible = false
        // and the layout of a page that shows later would leave its cards out
        bool _askShown, _newShown, _controllersShown, _noneShown;

        public event Action Continued;

        public SetupPage(RgbAppContext app) : base(app)
        {
            _host = new ScrollHost();
            _host.Dock = DockStyle.Fill;
            Controls.Add(_host);
            Panel c = _host.Content;

            _heading = new DarkLabel(); _heading.Text = L.T("Setup"); _heading.Bold = true; _heading.FontPx = 20; c.Controls.Add(_heading);
            Explain.Set(this, L.T("Setup"), L.T("The controllers of this laptop and what is used for each."));
            _ask = new DarkLabel(); _ask.AutoSize = false; _ask.Wrap = true; _ask.TextColor = Theme.Warn; c.Controls.Add(_ask);

            // the controllers: the Hardware tab's panels
            _controllersCard = new Card(); _controllersCard.Padding = Theme.PD(14); c.Controls.Add(_controllersCard);
            _controllersHead = new DarkLabel(); _controllersHead.Bold = true; _controllersHead.Text = L.T("Lighting controllers"); _controllersCard.Controls.Add(_controllersHead);
            List<PackageChoice> choices = App.ControllersInZoneOrder();
            for (int i = 0; i < choices.Count; i++)
            {
                var cp = new ControllerPanel(App, choices[i], i == 0);
                ControllerPanel panel = cp;
                cp.CheckButton.Click += delegate { HardwareFlows.Check(this, App, panel.Choice); RunCheck(); };
                cp.ChangeButton.Click += delegate { HardwareFlows.Change(this, App, panel.Choice); RunCheck(); };
                cp.MakeButton.Click += delegate { HardwareFlows.MakePackage(this, App, panel.Choice); RunCheck(); };
                _panels.Add(cp);
                _controllersCard.Controls.Add(cp);
            }

            // no controller the app knows
            _noneCard = new Card(); _noneCard.Padding = Theme.PD(14); c.Controls.Add(_noneCard);
            _noneHead = new DarkLabel(); _noneHead.Bold = true; _noneHead.Text = L.T("No compatible lighting controller was found"); _noneCard.Controls.Add(_noneHead);
            _noneText = new DarkLabel(); _noneText.AutoSize = false; _noneText.Wrap = true;
            _noneText.Text = !OperatingSystem.IsWindows() ? L.T("The app knows none of this laptop's controllers, or may not use them: run \"rmfml udev\" in a terminal.")
                                                          : L.T("The app knows none of this laptop's controllers, or they are switched off in Device Manager.");
            _noneCard.Controls.Add(_noneText);
            _support = new DarkButton(L.T("Ask for support")); _support.Primary = true; _support.AutoSizeToText = true;
            _support.Click += delegate { (FindForm() as MainForm)?.OpenReport(this, null); };
            Explain.Set(_support, L.T("Ask for support"), L.T("Shows what the app knows about this laptop, to ask for support with it."));
            _noneCard.Controls.Add(_support);

            // a controller that came after the start: its zones come with a restart
            _newCard = new Card(); _newCard.Padding = Theme.PD(14); c.Controls.Add(_newCard);
            _newText = new DarkLabel(); _newText.AutoSize = false; _newText.Wrap = true; _newCard.Controls.Add(_newText);
            _newRestart = new DarkButton(L.T("Restart")); _newRestart.Primary = true; _newRestart.AutoSizeToText = true;
            _newRestart.Click += delegate { MainForm mf = FindForm() as MainForm; if (mf != null) mf.RestartApplication(); };
            Explain.Set(_newRestart, L.T("Restart"), L.T("Starts the app again: the controller found now gets its pages then."));
            _newCard.Controls.Add(_newRestart);

            _diagHead = new DarkLabel(); _diagHead.Bold = true; _diagHead.Text = L.T("Device details"); c.Controls.Add(_diagHead);
            _diag = new DarkTextBox();
            _diag.Multiline = true; _diag.ReadOnly = true; _diag.WordWrap = false;
            _diag.Font = Theme.Mono(12);
            c.Controls.Add(_diag);
            Explain.Set(_diag, L.T("Device details"), L.T("What the app found, as a list to send when you ask for help."));

            _copy = new DarkButton(L.T("Copy")); _copy.AutoSizeToText = true;
            _copy.Click += delegate { Dialogs.CopyText(FindForm(), L.T("Device details"), _diag.Text, L.T("The device details were copied to the clipboard.")); };
            Explain.Set(_copy, L.T("Copy"), L.T("Copies the device details to the clipboard, ready to paste into a message."));
            c.Controls.Add(_copy);
            _recheck = new DarkButton(L.T("Check again")); _recheck.AutoSizeToText = true; _recheck.Click += delegate { App.ScheduleRescan(false); RunCheck(); };
            Explain.Set(_recheck, L.T("Check again"), L.T("Looks for the controllers again."));
            c.Controls.Add(_recheck);
            _again = new DarkButton(L.T("Setup again")); _again.AutoSizeToText = true; _again.Click += delegate { (FindForm() as MainForm)?.OpenWelcome(); };
            Explain.Set(_again, L.T("Setup again"), L.T("Asks again for the keyboard and checks every light."));
            c.Controls.Add(_again);
            _continue = new DarkButton(L.T("Continue")); _continue.Primary = true; _continue.AutoSizeToText = true; _continue.Enabled = false;
            _continue.Click += delegate { OnContinue(); };
            Explain.Set(_continue, L.T("Continue"), L.T("Goes on to the app. It becomes available once a lighting controller answers."));
            c.Controls.Add(_continue);
            _autostart = new ToggleSwitch(OperatingSystem.IsWindows() ? L.T("Start with Windows") : L.T("Start with the session"));
            _autostart.SwitchFirst = true;
            if (OperatingSystem.IsWindows()) Explain.Set(_autostart, L.T("Start with Windows"), L.T("The app starts with Windows and waits in the tray."));
            else Explain.Set(_autostart, L.T("Start with the session"), L.T("The app starts with the session and waits in the tray."));
            _autostart.SetCheckedSilent(App.AutostartIsOn());
            _autostart.Visible = App.KnowsAutostart && !DevRun.Enabled;   // hidden for a development / test copy (a copy that is not installed only shows the installer window otherwise; --dev leaves the installed copy's autostart alone). The app is asked, not Windows' entries: Linux never saw the switch
            _autostart.CheckedChanged += delegate { ApplyAutostart(_autostart); };   // a failure is said, as on Settings › General
            c.Controls.Add(_autostart);
        }

        /// <summary>A controller of this laptop answers (the app has something to light).</summary>
        bool RequirementsMet
        {
            get
            {
                foreach (ILightingDevice d in App.ZoneDevices()) if (RgbAppContext.StatusOf(d) == DeviceStatus.Connected) return true;
                return false;
            }
        }

        /// <summary>Re-reads what the page shows: the controllers' state, what wants the user's word, a controller that came after the start. UI thread.</summary>
        void RunCheck()
        {
            if (_checking) return;
            _checking = true;
            try
            {
                foreach (ControllerPanel p in _panels) p.RefreshTexts();
                List<PackageChoice> ask = App.ControllersToAsk();
                // a controller no package describes has none to check or choose: its package is made
                bool makeOne = ask.Count == 1 && ask[0].Package == null && ask[0].Candidates.Count == 0;
                _ask.Text = ask.Count == 0 ? "" : makeOne
                    ? L.T("The lights of this controller are not known yet. You can map them.")
                    : L.T("Check that the pictures below are your laptop's, or choose others.");
                _askShown = ask.Count > 0; _ask.Visible = _askShown;
                // a controller that came after the start (plugged in, switched on): a read-only look at the HID interfaces
                List<FoundController> fresh = App.NewControllers();
                var names = new List<string>();
                foreach (FoundController f in fresh) { string n = f.Driver.DisplayName(L.Code); if (!names.Contains(n)) names.Add(n); }
                _newText.Text = names.Count == 0 ? "" : L.F("New: {0}. Restart the app to use it.", HardwareText.Join(names));
                bool controllers, none, found;
                CardsShown(_panels.Count, names.Count, out controllers, out none, out found);
                _controllersShown = controllers; _controllersCard.Visible = _controllersShown;
                _noneShown = none; _noneCard.Visible = _noneShown;
                _diagHead.Visible = _diag.Visible = _copy.Visible = _noneShown;   // (who has a controller has no use for them)
                _newShown = found; _newCard.Visible = _newShown;
                string text = App.DevicesText() + "\r\n\r\n" + App.HidReport();
                ShowReport(_diag, text.Replace("\r\n", "\n").Replace("\n", "\r\n"));   // a device coming or going does not throw its reader back to the top
                _continue.Enabled = RequirementsMet;
                _continue.Visible = _controllersShown;   // (a button that can never be pressed) without a controller there is nothing to go on to
                LayoutContent();
            }
            finally { _checking = false; }
        }

        /// <summary>
        /// Which cards the page shows for the controllers it had at the start (panels) and the ones found since (foundNow):
        /// the controllers, "no compatible controller" when there are none of either, "found now" when there are new ones.
        /// "None was found" only when none was found now either: it stood next to "Found now: X" on a
        /// laptop whose controller came after the start.
        /// </summary>
        static void CardsShown(int panels, int foundNow, out bool controllers, out bool none, out bool found)
        {
            controllers = panels > 0;
            found = foundNow > 0;
            none = panels == 0 && foundNow == 0;
        }

        /// <summary>UI shots: the page read again, as a laptop without one of its controllers shows it (the shots pretend it is gone: RgbAppContext.TestSetPresent).</summary>
        public void TestRecheck() { RunCheck(); }

        void OnContinue()
        {
            if (!RequirementsMet) return;
            App.Settings.SetupDone = true;
            App.Store.SaveSettings();
            Action h = Continued;
            if (h != null) h();
        }

        protected override void OnPageShown()
        {
            _autostart.SetCheckedSilent(App.AutostartIsOn());
            // the constructor's rule: a development run leaves the installed copy's autostart alone -
            // this line showed the switch again in --dev, and a click on it rewrote the installed copy's entries
            _autostart.Visible = App.KnowsAutostart && !DevRun.Enabled;
            RunCheck();
        }

        public override void OnDeviceStatusChanged() { if (IsPageVisible) RunCheck(); }

        /// <summary>The controllers' pictures follow the lights (with every preview the loop publishes).</summary>
        public override void UpdatePreview() { foreach (ControllerPanel p in _panels) p.UpdateViews(); }

        public override void SlowTick() { foreach (ControllerPanel p in _panels) p.RefreshTexts(); }

        // ------------------------------------------------------------------ layout

        protected override void OnResize(EventArgs e) { base.OnResize(e); LayoutContent(); }

        public override void Relayout()
        {
            _controllersCard.Padding = Theme.PD(14); _noneCard.Padding = Theme.PD(14); _newCard.Padding = Theme.PD(14);
            _diag.Font = Theme.Mono(12);
            LayoutContent();
            base.Relayout();
        }

        static int Wrapped(DarkLabel l, int w) { return UiUtil.MeasureWrap(l.Text, Theme.Font(l.FontPx), Math.Max(1, w)).Height + Theme.S(2); }

        void LayoutContent()
        {
            Panel c = _host.Content;
            int pad = Theme.S(24), gap = Theme.S(12);
            int w = Math.Min(_host.ContentWidth - pad * 2, Theme.S(900));
            if (w < 200) return;
            int x = Math.Max(pad, (_host.ContentWidth - w) / 2), y = pad;
            _heading.Location = new Point(x, y); y = _heading.Bottom + Theme.S(10);
            if (_askShown) { _ask.SetBounds(x, y, w, Wrapped(_ask, w)); y = _ask.Bottom + gap; }
            if (_newShown)
            {
                Padding p = _newCard.Padding;
                int iw = w - p.Horizontal;
                _newCard.SetBounds(x, y, w, 10);
                _newText.SetBounds(p.Left, p.Top, iw, Wrapped(_newText, iw));
                _newRestart.Location = new Point(p.Left, _newText.Bottom + Theme.S(8));
                _newCard.Height = _newRestart.Bottom + p.Bottom;
                y = _newCard.Bottom + gap;
            }
            if (_controllersShown)
            {
                Padding p = _controllersCard.Padding;
                int iw = w - p.Horizontal;
                _controllersCard.SetBounds(x, y, w, 10);
                _controllersHead.Location = new Point(p.Left, p.Top);
                int cy = _controllersHead.Bottom + Theme.S(14);
                foreach (ControllerPanel cp in _panels)
                {
                    cp.Width = iw;   // a controller takes the height it needs for the width
                    cp.Location = new Point(p.Left, cy);
                    cy = cp.Bottom + Theme.S(8);
                }
                _controllersCard.Height = cy - Theme.S(8) + p.Bottom;
                y = _controllersCard.Bottom + gap;
            }
            if (_noneShown)
            {
                Padding p = _noneCard.Padding;
                int iw = w - p.Horizontal;
                _noneCard.SetBounds(x, y, w, 10);
                _noneHead.Location = new Point(p.Left, p.Top);
                _noneText.SetBounds(p.Left, _noneHead.Bottom + Theme.S(6), iw, Wrapped(_noneText, iw));
                _support.Location = new Point(p.Left, _noneText.Bottom + Theme.S(8));
                _noneCard.Height = _support.Bottom + p.Bottom;
                y = _noneCard.Bottom + gap;
            }
            if (_noneShown)
            {
                _diagHead.Location = new Point(x, y); y = _diagHead.Bottom + Theme.S(6);
                _diag.SetBounds(x, y, w, Theme.S(200)); y = _diag.Bottom + gap;
            }
            _recheck.Location = new Point(x, y);
            _copy.Location = new Point(_recheck.Right + Theme.S(8), y);
            _again.Location = new Point((_noneShown ? _copy.Right : _recheck.Right) + Theme.S(8), y);
            _continue.Location = new Point(_again.Right + Theme.S(8), y);
            _autostart.Location = new Point(x + w - _autostart.Width, y + (_recheck.Height - _autostart.Height) / 2);
            y = _recheck.Bottom + pad;
            c.Height = y;
            _host.UpdateScroll();
        }
    }
}
