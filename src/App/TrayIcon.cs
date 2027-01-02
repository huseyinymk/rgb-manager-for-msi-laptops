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
    /// The app's icon beside the clock and what is in its menu: Open · the active profile and triggers · Profiles · a
    /// brightness slider · Exit ("Lights off" and "Per-app profiles" left the menu; both
    /// remain in the window and as hotkeys). UI thread only; the owner subscribes to OpenRequested, ExitRequested and
    /// ProfileRequested (the owner applies a chosen profile, so that it can ask about unsaved edits first).
    /// </summary>
    public class TrayIcon : IDisposable
    {
        readonly RgbAppContext _app;
        readonly TrayHost _icon;      // null: the shots instance has none
        bool _balloonShown, _disposed;

        public event Action OpenRequested;
        public event Action ExitRequested;
        /// <summary>
        /// A profile of the menu was chosen; the owner applies it. Until then the menu applied it itself -
        /// the one way to switch profiles that did not ask about the unsaved edits of an open page: they were gone
        /// without a word (every other way - hotkeys, commands, rules, the schedule - stands back or asks).
        /// </summary>
        public event Action<string> ProfileRequested;

        public TrayIcon(RgbAppContext app)
        {
            _app = app;
            _icon = TrayHost.Create(DevRun.Title(Installer.AppName));
            if (_icon == null) return;
            _icon.Activated += RaiseOpen;
            _icon.Menu = Entries;
            _icon.Visible = true;
            Listen(true);
        }

        /// <summary>What the menu's rows tell of: the profile, the brightness, the triggers that play, whether the brightness follows the screen (the last two).</summary>
        void Listen(bool on)
        {
            if (on)
            {
                _app.ProfileChanged += MenuChanged; _app.BrightnessChanged += MenuChanged; _app.TriggersChanged += MenuChanged; _app.SettingsChanged += MenuChanged;
            }
            else
            {
                _app.ProfileChanged -= MenuChanged; _app.BrightnessChanged -= MenuChanged; _app.TriggersChanged -= MenuChanged; _app.SettingsChanged -= MenuChanged;
            }
        }

        volatile bool _menuAsked;

        /// <summary>Any thread: the menu the desktop keeps is made anew on the interface's - once for the changes that came until then.</summary>
        void MenuChanged()
        {
            if (_menuAsked) return;
            _menuAsked = true;
            Ui.Application.Post(delegate { _menuAsked = false; if (!_disposed) _icon.MenuChanged(); });
        }

        /// <summary>The menu as it is now (the profiles are read from their folder).</summary>
        List<MenuEntry> Entries()
        {
            var menu = new List<MenuEntry>();
            menu.Add(new MenuEntry(L.T("Open"), RaiseOpen) { Bold = true });
            string active = _app.CurrentProfileName;
            menu.Add(new MenuEntry(active + (_app.IsAutoProfile ? " (" + L.T("app rule") + ")" : "") + "  ·  " + TriggerText(_app), null) { Enabled = false });
            menu.Add(MenuEntry.Separator());
            menu.Add(new MenuEntry(L.T("Profiles"), null) { Children = ProfileEntries(active) });
            // it sets the main brightness, and is named so - the header's name; "Brightness" is
            // a zone's own. While the main brightness follows the screen it is shown and not movable, as the header's
            menu.Add(new MenuEntry(L.T("Main brightness"), null) { Enabled = !_app.Settings.MasterFollowsScreen, Value = delegate { return _app.MasterBrightness; }, SetValue = (v, commit) => _app.SetMasterBrightness(v, commit) });
            menu.Add(MenuEntry.Separator());
            menu.Add(new MenuEntry(L.T("Exit"), delegate { Action h = ExitRequested; if (h != null) h(); }));
            return menu;
        }

        List<MenuEntry> ProfileEntries(string active)
        {
            return _app.Store.ListProfiles().ConvertAll(n => new MenuEntry(n, delegate { Choose(n); }) { Checked = string.Equals(n, active, StringComparison.OrdinalIgnoreCase) });
        }

        void Choose(string profile)
        {
            Action<string> h = ProfileRequested;
            if (h != null) h(profile); else _app.ApplyProfile(profile);
        }

        /// <summary>UI shots: the menu and its profiles side by side.</summary>
        public Bitmap TestMenuSnapshot()
        {
            var menu = new MenuWindow(Entries());
            menu.ShowAt(new Point(800, 1200));
            int row = 0; while (Entries()[row].Children == null) row++;
            MenuWindow sub = menu.TestOpenRow(row);
            Application.DoEvents();
            int gap = Theme.S(8);
            var bmp = new Bitmap(menu.Width + gap + sub.Width, Math.Max(menu.Height, sub.Height));
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Theme.Bg);
                using (Frame f = Frame.Of(menu)) g.DrawFrame(f, 0, 0, 1);
                using (Frame f = Frame.Of(sub)) g.DrawFrame(f, menu.Width + gap, 0, 1);
            }
            menu.Close();
            return bmp;
        }

        void RaiseOpen() { Action h = OpenRequested; if (h != null) h(); }

        /// <summary>
        /// Translated labels of the active triggers, "Normal lighting" when none is active. Each
        /// trigger looked up under the app's lock, its label's parts alone (RgbAppContext.TriggerOf): every zone's whole design
        /// was cloned for each entry of the active set - a sequence's step entries too, which name no trigger -, at every
        /// refresh of a zone page's list, with each live event of a color dragged.
        /// </summary>
        public static string TriggerText(RgbAppContext app)
        {
            var parts = new List<string>();
            foreach (string id in app.ActiveGroups)
            {
                Layer t = app.TriggerOf(id);
                if (t == null) continue;
                string n = HomePage.TriggerText(t);
                if (!parts.Contains(n)) parts.Add(n);
            }
            if (parts.Count == 0) return L.T("Normal lighting");
            return string.Join(" · ", parts.ToArray());
        }

        /// <summary>One-time balloon ("still running in the tray").</summary>
        public void ShowHiddenHint()
        {
            if (_balloonShown || _disposed || _icon == null) return;
            _balloonShown = true;
            // a Linux desktop's icon opens the window with one click (DesktopTrayIcon)
            _icon.ShowBalloon(DevRun.Title(Installer.AppName), OperatingSystem.IsWindows() ? L.T("The app is still running in the tray. Double-click the icon to open it.")
                                                                                             : L.T("The app is still running in the tray. Click the icon to open it."), null);
        }

        /// <summary>A notification of the system's: a newer version is out. A click on it opens it, on Windows.</summary>
        public void TellNewVersion(string version, Action open)
        {
            if (_disposed || _icon == null) return;
            _icon.ShowBalloon(DevRun.Title(Installer.AppName), OperatingSystem.IsWindows() ? L.F("Version {0} is out. Click here to see what changed.", version)
                                                                                             : L.F("Version {0} is out. Settings › About says how to update.", version), open);
        }

        /// <summary>...or the address to ask for new versions moved: the window that opens asks about it.</summary>
        public void TellMovedLink(Action open)
        {
            if (!_disposed && _icon != null) _icon.ShowBalloon(DevRun.Title(Installer.AppName), L.T("Link change detected"), open);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_icon == null) return;
            Listen(false);
            _icon.Dispose();
        }
    }
}
