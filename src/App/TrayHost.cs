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

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>The app's icon beside the clock, as the system it runs on has one. UI thread only.</summary>
    public abstract class TrayHost : IDisposable
    {
        /// <summary>The icon was clicked or double-clicked.</summary>
        public event Action Activated;
        protected void RaiseActivated() { Action h = Activated; if (h != null) h(); }

        /// <summary>The rows of its menu, asked for each time they are needed.</summary>
        public Func<List<MenuEntry>> Menu;
        /// <summary>The rows are others now, or one of them says something else: for a menu the system keeps on its own side.</summary>
        public virtual void MenuChanged() { }

        public abstract bool Visible { get; set; }
        /// <summary>A notification of the system's; clicked: what a click on it opens, where the system tells of one (Windows); null = nothing.</summary>
        public abstract void ShowBalloon(string title, string text, Action clicked);
        public abstract void Dispose();

        /// <summary>The running system's: null where there is none (the shots instance).</summary>
        public static TrayHost Create(string text)
        {
            if (UiTest.Enabled) return null;
            if (OperatingSystem.IsWindows()) return new NotificationAreaIcon(text);
            return new DesktopTrayIcon(text);
        }
    }

    /// <summary>The icon on a Linux desktop: the desktop shows it and its menu (StatusNotifierItem, through Avalonia), the app only says what is in it.</summary>
    sealed class DesktopTrayIcon : TrayHost
    {
        readonly Avalonia.Controls.TrayIcon _icon;
        readonly Avalonia.Controls.NativeMenu _menu = new Avalonia.Controls.NativeMenu();

        public DesktopTrayIcon(string text)
        {
            _icon = new Avalonia.Controls.TrayIcon { ToolTipText = text, Menu = _menu, IsVisible = false };
            if (Ui.Form.Icon != null) using (var s = new System.IO.MemoryStream(Ui.Form.Icon)) _icon.Icon = new Avalonia.Controls.WindowIcon(s);
            _icon.Clicked += delegate { RaiseActivated(); };
            Avalonia.Controls.TrayIcon.SetIcons(Avalonia.Application.Current, new Avalonia.Controls.TrayIcons { _icon });   // (one that is not in the application's list is never made)
        }

        public override bool Visible { get { return _icon.IsVisible; } set { if (value) MenuChanged(); _icon.IsVisible = value; } }
        public override void MenuChanged() { _menu.Items.Clear(); if (Menu != null) Fill(_menu, Menu()); }

        static void Fill(Avalonia.Controls.NativeMenu menu, List<MenuEntry> rows)
        {
            foreach (MenuEntry r in rows)
            {
                MenuEntry row = r;
                if (r.Line) { menu.Items.Add(new Avalonia.Controls.NativeMenuItemSeparator()); continue; }
                var item = new Avalonia.Controls.NativeMenuItem(r.Text) { IsEnabled = r.Enabled };
                if (r.Checked) { item.ToggleType = Avalonia.Controls.MenuItemToggleType.CheckBox; item.IsChecked = true; }
                if (r.IsSlider)
                {
                    // the desktop's menu has no slider: its steps
                    var steps = new List<MenuEntry>();
                    double now = r.Value();
                    foreach (int p in new[] { 100, 75, 50, 25, 10, 0 }) { double v = p / 100.0; steps.Add(new MenuEntry(L.Num(p, "0", "%"), delegate { row.SetValue(v, true); }) { Checked = Math.Abs(now - v) < 0.005 }); }
                    item.Menu = new Avalonia.Controls.NativeMenu();
                    Fill(item.Menu, steps);
                }
                else if (r.Children != null) { item.Menu = new Avalonia.Controls.NativeMenu(); Fill(item.Menu, r.Children); }
                else item.Click += delegate { if (row.Click != null) row.Click(); };
                menu.Items.Add(item);
            }
        }

        public override void ShowBalloon(string title, string text, Action clicked) { Ui.LinuxDesktop.Notify(title, text); }
        public override void Dispose() { _icon.IsVisible = false; _icon.Dispose(); }
    }
}
