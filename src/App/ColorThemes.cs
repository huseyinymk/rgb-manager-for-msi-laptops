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
using RgbManagerForMsiLaptops.Engine;
using RgbManagerForMsiLaptops.Ui;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// The color themes a color list offers (ColorListEditor's "Themes"): ready ones, and the ones the
    /// user saved from an effect's colors, kept in the settings. A theme changes the colors of the list and nothing else.
    /// </summary>
    public sealed class ColorThemes
    {
        /// <summary>The ready themes' names (English: the language pack has them) and their colors, as LEDs show them well.</summary>
        static readonly string[] Names = { "Sunset", "Ocean", "Forest", "Neon", "Lava", "Ice", "Autumn", "Candy", "Rainbow" };
        static readonly string[][] Ready =
        {
            new[] { "#6a00ff", "#ff2d95", "#ff6a00", "#ffc800" },
            new[] { "#001e8c", "#0064ff", "#00dcc8", "#ffffff" },
            new[] { "#005a1e", "#00b43c", "#8cff50", "#ffe600" },
            new[] { "#ff1493", "#9600ff", "#00ffff" },
            new[] { "#8c0000", "#ff0000", "#ff6400", "#ffd200" },
            new[] { "#ffffff", "#a0e6ff", "#32a0ff", "#0050ff" },
            new[] { "#b41e00", "#ff6400", "#ffaa00", "#786400" },
            new[] { "#ff5ab4", "#c88cff", "#78dcff", "#ffffff" },
            new[] { "#ff0000", "#ff8000", "#ffff00", "#00ff00", "#0080ff", "#8000ff" }
        };

        /// <summary>The ready themes and the user's own ones after them (the terminal's "themes" too); a name is the English one, or the user's.</summary>
        public static List<ColorTheme> All(AppSettings s)
        {
            var all = new List<ColorTheme>();
            for (int i = 0; i < Names.Length; i++) all.Add(new ColorTheme { Name = Names[i], Colors = new List<string>(Ready[i]) });
            all.AddRange(s.ColorThemes);
            return all;
        }
        /// <summary>A ready theme's name, in English or in the app's language, as a command takes it (CommandValues): no new theme of the user's can have it.</summary>
        public static bool IsReady(string name) { return Array.Exists(Names, n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase) || L.Compare(L.T(n), name) == 0); }

        readonly RgbAppContext _app;
        public ColorThemes(RgbAppContext app) { _app = app; }

        /// <summary>The themes the user saved.</summary>
        List<ColorTheme> Own { get { return _app.Settings.ColorThemes; } }

        /// <summary>Asks for a name and keeps the colors under it; a theme of that name is asked about first, a ready one's is refused.</summary>
        void Save(Control owner, List<string> colors)
        {
            string name = Dialogs.Prompt(owner, L.T("Save as a theme"), L.T("Name of the theme:"), "");
            if (name == null) return;
            ColorTheme there = Own.Find(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase));
            if (there == null && IsReady(name)) { Dialogs.Message(owner, L.T("Save as a theme"), L.F("\"{0}\" is one of the app's own themes.", name)); return; }
            if (there != null && !Dialogs.Confirm(owner, L.T("Save as a theme"), L.F("A theme named \"{0}\" exists. Overwrite it?", there.Name), L.T("Overwrite"), false)) return;
            if (there == null) { there = new ColorTheme(); Own.Add(there); }
            there.Name = name; there.Colors = new List<string>(colors);
            _app.Store.SaveSettings();
        }

        /// <summary>Deletes a theme the user saved, after a question. The effects that took its colors keep them.</summary>
        void Delete(Control owner, ColorTheme theme)
        {
            if (!Dialogs.Confirm(owner, L.T("Delete the theme"), L.F("Delete the theme \"{0}\"?", theme.Name), L.T("Delete"), true)) return;
            Own.Remove(theme);
            _app.Store.SaveSettings();
        }

        /// <summary>
        /// Opens the list of the themes under a rectangle of a control: picked takes the colors of the one clicked; the last row
        /// saves the colors now (colorsNow) as a theme, the bin of an own theme deletes it.
        /// </summary>
        internal PopupWindow Open(Control anchor, Rectangle at, List<string> colorsNow, Action<List<Color>> picked)
        {
            var items = new List<ListItem>();
            foreach (string name in Names)
            {
                var ready = new ColorTheme { Name = name, Colors = new List<string>(Ready[items.Count]) };
                items.Add(new ListItem(L.T(name), ready) { Group = L.T("Ready"), Colors = ColorsOf(ready), NoEye = true });
            }
            foreach (ColorTheme t in Own) items.Add(new ListItem(t.Name, t) { Group = L.T("Your themes"), Colors = ColorsOf(t) });
            items.Add(new ListItem(L.T("Save these colors as a theme…"), null) { Group = L.T("Your themes"), NoEye = true });
            var list = new DarkListView();
            list.ShowGroups = true; list.ShowEye = true; list.RowGlyph = ButtonGlyph.Trash;
            list.SetItems(items);
            list.Dock = DockStyle.Fill;
            int text = 0;
            foreach (ListItem it in items) text = Math.Max(text, UiUtil.Measure(it.Text, Theme.Body).Width + (it.Colors != null ? DarkListView.StripRoom : 0));
            var popup = new PopupWindow(true);
            Form window = anchor.FindForm();
            int widest = window != null ? window.Width - Theme.S(16) : Theme.S(420);
            popup.Size = new Size(Math.Min(widest, Math.Min(Theme.S(420), text + Theme.S(62))), Math.Min(Theme.S(420), list.HeightForRows(int.MaxValue) + 2));
            popup.Padding = new Padding(1);
            popup.Controls.Add(list);
            popup.WheelTarget = list;
            Action choose = delegate
            {
                ListItem it = list.SelectedItem;
                if (it == null) return;
                var theme = it.Tag as ColorTheme;
                popup.Dismiss(PopupCloseReason.Programmatic);
                if (theme != null) picked(new List<Color>(ColorsOf(theme)));
                else Save(anchor, colorsNow);
            };
            list.ItemClicked += delegate { choose(); };
            list.ItemActivated += delegate { if (!popup.IsClosed) choose(); };   // Enter (a double-click has chosen with its first click)
            list.ItemEyeClicked += delegate(object s, ListItemEventArgs e)
            {
                popup.Dismiss(PopupCloseReason.Programmatic);
                Delete(anchor, (ColorTheme)e.Item.Tag);
            };
            popup.ShowAt(anchor, at);
            return popup;
        }

        static Color[] ColorsOf(ColorTheme t) { return t.Colors.ConvertAll(c => Theme.FromHex(c, Color.White)).ToArray(); }
    }
}
