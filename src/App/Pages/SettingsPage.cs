// RGB Manager for MSI Laptops - lighting for the keyboards, light bars and lid logos of MSI laptops
// Copyright (C) 2026 Hüseyin Yamakoğlu <huseyin@yamakoglu.com>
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
using System.Globalization;
using System.IO;
using System.Text;
using RgbManagerForMsiLaptops.Ui;
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// Settings in six pages (the selector on the left, TabTitles): General (the everyday options in four cards - general,
    /// lighting, startup and window, system - and the hotkeys) · Advanced (performance and the window's animations, color
    /// correction) · Profiles & Schedule (profiles, per-app profiles, the schedule and the profile shuffle) · Hardware (the
    /// lighting controllers) · Developers (the diagnostics, the packages, the tools for packages and drivers, the
    /// raw command console) · About (with the installation and the data: backup / restore). Every change is saved
    /// immediately (Store.SaveSettings) and applied live where possible. A page shows names, values and
    /// states, and a sentence only where something stands in the way; what a setting does is told by the explain mode (the "?").
    /// UI thread only (the raw command console sends on a worker thread and marshals the result back).
    /// </summary>
    public partial class SettingsPage : PageBase
    {
        /// <summary>A card whose children are stacked vertically by Layout().</summary>
        class Section
        {
            public Card Card;
            public int Tab;                                    // the page of the selector that shows this card
            public bool OfLights;                              // shown on a laptop with lights alone (HasLights)
            readonly List<Control> Rows = new List<Control>();
            readonly List<int> Heights = new List<int>();   // 0 = use the control's own height (auto)
            readonly List<bool> Wrap = new List<bool>();
            /// <summary>From the top of the heading to the first row: the heading's line, and more room than two rows have between them (together at 26, too far apart at 38).</summary>
            const int HeadRoom = 32;

            public void Add(Control c) { Add(c, 0, false); }
            public void Add(Control c, int logicalHeight, bool wrap)
            {
                Card.Controls.Add(c);
                Rows.Add(c); Heights.Add(logicalHeight); Wrap.Add(wrap);
            }

            public void Layout(int x, int y, int width)
            {
                Card.Location = new Point(x, y);
                Card.Width = width;
                Padding p = Card.Padding;
                int innerW = width - p.Horizontal;
                int cy = p.Top + Theme.S(HeadRoom);
                int column = LabelColumn(innerW);
                for (int i = 0; i < Rows.Count; i++)
                {
                    Control c = Rows[i];
                    if (!c.Visible) continue;
                    if (Wrap[i] && c is DarkLabel && c.Text.Length == 0) { c.Height = 0; continue; }   // a note with nothing to say takes no room
                    // the card's one label column, and a labelled row as high as its control at
                    // the scale now
                    var row = c as LabelledRow;
                    if (row != null) { row.Column = column; row.Refit(); }
                    var slider = c as SliderControl;
                    if (slider != null) slider.FixedLabelWidth = column;
                    if (Wrap[i])
                    {
                        var dl = c as DarkLabel;
                        c.Width = innerW;
                        c.Height = dl != null ? UiUtil.MeasureWrap(dl.Text, Theme.Font(dl.FontPx), innerW).Height + Theme.S(4) : c.Height;
                    }
                    else if (Heights[i] > 0) { c.Width = innerW; c.Height = Theme.S(Heights[i]); }
                    else if (c is DarkTextBox || c is DarkListView || c is ParamPanel || c is LabelledRow || c is ControllerPanel) c.Width = innerW;   // (a controller takes the height it needs for the width)
                    else if (c is Toolbar)
                    {
                        // a toolbar wider than the card wraps onto further rows instead of being cut off at the edge
                        ((Toolbar)c).WrapWidth = innerW;
                    }
                    c.Location = new Point(p.Left, cy);
                    cy = c.Bottom + Theme.S(8);
                }
                Card.Height = cy - Theme.S(8) + p.Bottom;
            }

            /// <summary>
            /// The card's label column in logical px: where the controls of its labelled rows and the
            /// tracks of its sliders start - LabelledRow.LabelWidth, or the widest of those labels and a gap when one is
            /// wider, at most half the card's inner width. The labelled rows had a column of 250 and the sliders one of
            /// their group's widest label (Equalise, now ValueColumn): the Advanced tab had three left edges, the Performance card's
            /// sliders, its "Interface animations" box and the Color correction sliders.
            /// </summary>
            int LabelColumn(int innerW)
            {
                int widest = 0;
                foreach (Control c in Rows)
                {
                    if (!c.Visible) continue;
                    var row = c as LabelledRow; var slider = c as SliderControl;
                    string label = row != null ? row.Label.Text : slider != null ? slider.Label : null;
                    if (!string.IsNullOrEmpty(label)) widest = Math.Max(widest, UiUtil.Measure(label, Theme.Body).Width);
                }
                int logical = Math.Max(LabelledRow.LabelWidth, (int)Math.Ceiling(widest / Theme.Scale) + 14);
                return Math.Max(1, Math.Min(logical, (int)(innerW / 2 / Theme.Scale)));
            }
        }

        /// <summary>A label in the card's label column followed by one control (the language / power-on rows line up).</summary>
        class LabelledRow : Panel
        {
            readonly DarkLabel _label;
            readonly Control _control;
            /// <summary>The label column in logical px, when no label of the card is wider (Section.LabelColumn).</summary>
            public const int LabelWidth = 250;
            int _column = LabelWidth;   // logical px: the card's label column (Section.Layout gives it)

            public LabelledRow(string label, Control control)
            {
                BackColor = Theme.Panel;
                _label = new DarkLabel(); _label.Text = label; _label.AutoSize = false;
                _control = control;
                Controls.Add(_label); Controls.Add(_control);
                Refit();
            }

            public DarkLabel Label { get { return _label; } }

            /// <summary>The card's label column in logical px (Section.Layout): the control starts there.</summary>
            public int Column { set { if (_column == value) return; _column = value; Place(); } }

            /// <summary>
            /// As high as its control at the scale now. The height was given once, in the constructor:
            /// after a change of scale (another screen, Windows' scale changed) the control - made larger by Relayout - stood
            /// out of the row, over the row below it.
            /// </summary>
            public void Refit()
            {
                Height = Math.Max(_control.Height, Theme.S(22));
                Place();
            }

            protected override void OnResize(EventArgs e)
            {
                base.OnResize(e);
                // as tall as its control at the scale of now, whatever changed the control's
                // height (Refit does it as the cards are laid out): the height was set once, and after a change of
                // DPI the row cut the control it was made for (or left a gap under it)
                int h = Math.Max(_control.Height, Theme.S(22));
                if (Height != h) { Height = h; return; }   // (the resize this causes lays the row out)
                Place();
            }

            void Place()
            {
                int lw = Math.Min(Theme.S(_column), Width / 2);
                _label.SetBounds(0, 0, Math.Max(1, lw - Theme.S(8)), Height);
                _control.Location = new Point(lw, (Height - _control.Height) / 2);
            }
        }

        readonly ScrollHost _host;
        readonly List<Section> _sections = new List<Section>();
        // the page selector on the left: every card belongs to one of its pages. Hardware (the controllers
        // and their device packages) and Developers came later; the diagnostics,
        // once a page of their own, are the first card of Developers. Hardware stands right above Developers, after the
        // pages of everyday use (it was the second). The pages are named by these constants - the shots and the tours
        // select them by name, not by a number that moves
        static readonly string[] TabTitles = { "General", "Advanced", "Profiles & Schedule", "Hardware", "Developers", "About" };
        public const int TabGeneral = 0, TabAdvanced = 1, TabProfiles = 2, TabHardware = 3, TabDevelopers = 4, TabAbout = 5;
        readonly Panel _navPanel;
        readonly SectionHeader _navHeader;
        readonly DarkListView _nav;
        int _tab;
        readonly int _buildingTab;   // the tab the sections the constructor builds go to (Section.Tab)

        // general
        ToggleSwitch _autostart, _startMin, _closeTray, _minTray, _developer, _cmdServer, _runAsAdmin, _highPriority, _masterScreen, _lightKey;
        DropDown _language, _powerOn, _motion, _keyLegends;
        static readonly string[] MotionCodes = { "off", "fast", "normal", "slow" };
        static int MotionIndex(string code) { int i = Array.IndexOf(MotionCodes, code ?? ""); return i < 0 ? 2 : i; }   // unknown = Normal
        /// <summary>The rows of the "Key legends" box: the keyboard's print, Windows' layout, then the built-in layouts.</summary>
        static string[] LegendCodes() { var l = new List<string> { KeyLayouts.Print, KeyLayouts.Windows }; l.AddRange(KeyLayouts.Ids); return l.ToArray(); }
        /// <summary>A built-in keyboard layout's name in the UI language (each text written out, so the language check sees it).</summary>
        internal static string LayoutName(string id)
        {
            switch (id)
            {
                case "en-US": return L.T("English (US)");
                case "en-GB": return L.T("English (UK)");
                case "tr-Q": return L.T("Turkish Q");
                case "tr-F": return L.T("Turkish F");
                case "de-DE": return L.T("German");
                case "fr-FR": return L.T("French");
                default: return id;
            }
        }

        /// <summary>
        /// The row of a stored "Key legends" id: the source the pictures take it for (KeyLabels.Effective) -
        /// an id the app does not know is Windows' layout there, and the box showed "The keyboard's print" for it.
        /// </summary>
        static int LegendIndex(string code) { int i = Array.IndexOf(LegendCodes(), KeyLabels.Effective(code)); return i < 0 ? 0 : i; }
        string[] _languageCodes;   // the settings' codes of the rows of the language box (LanguageRows)

        /// <summary>
        /// The rows of the language box: first "Windows' language (…)" - the setting "", which follows
        /// Windows at every start, named after the pack that is (English when the app has none for it) -, then English
        /// ("en") and every language pack the app finds (L.Available). English was "" and the first row: the installer
        /// saves "", so a Turkish Windows got an English app, and the box said "English".
        /// </summary>
        static void LanguageRows(out string[] codes, out string[] names)
        {
            List<L.LanguageInfo> packs = L.Available();
            string win = L.WindowsCode(), winName = "English";
            foreach (L.LanguageInfo li in packs) if (win.Length > 0 && string.Equals(li.Code, win, StringComparison.OrdinalIgnoreCase)) winName = li.Name;
            codes = new string[packs.Count + 1];
            names = new string[packs.Count + 1];
            codes[0] = ""; names[0] = OperatingSystem.IsWindows() ? L.F("Windows' language ({0})", winName) : L.F("The system's language ({0})", winName);
            for (int i = 0; i < packs.Count; i++) { codes[i + 1] = packs[i].Code; names[i + 1] = packs[i].Name; }
        }

        /// <summary>The row of a setting's code in the language box; a code whose pack is gone shows English, as the app does then (L.Use).</summary>
        static int LanguageRow(string[] codes, string setting)
        {
            string s = (setting ?? "").Trim();
            for (int i = 0; i < codes.Length; i++) if (string.Equals(codes[i], s, StringComparison.OrdinalIgnoreCase)) return i;
            return Array.IndexOf(codes, "en");
        }
        // installation
        DarkLabel _installStatus;
        Toolbar _installBar;
        DarkButton _uninstallBtn, _updateBtn;
        ToggleSwitch _lookForUpdates;
        string _updateVersion;           // the newer build the installed copy currently sees at UpdateSource, or null
        readonly Ui.Timer _updateTimer;   // while the page shows: notices a new build in the source folder
        // performance
        SliderControl _fps, _previewFps, _transition;
        ToggleSwitch _reapply, _followLedKeeper;
        // color correction
        SliderControl[] _gains = new SliderControl[0];   // red, green and blue of the zone chosen above them (it was three for every zone, nine on the reference machine)
        List<ZoneInfo> _gainZones = new List<ZoneInfo>();   // the zones to choose from: the loop's that are there
        DropDown _gainZone; LabelledRow _gainRow; Section _correction;
        DropDown _testColor;   // Color correction: one color on every zone while the sliders are moved
        static readonly string[] TestColorHex = { null, "#ffffff", "#ff50a0", "#ff8000", "#ffff00", "#00ffff", "#a000ff" };
        string _zoneRowsShown;                 // which zones' color correction rows are shown (SyncZoneRows)
        // profiles
        DarkListView _profiles;
        DarkButton _pApply, _pSaveAs, _pRename, _pDelete, _pExport, _pImport;
        // automation
        ToggleSwitch _rulesOn;
        DarkListView _rules;
        DarkButton _ruleAdd, _ruleRemove, _ruleCurrent;
        ToggleSwitch _scheduleOn, _scheduleCatchUp;
        DarkListView _schedule;
        DarkButton _schedAdd, _schedRemove;
        SliderControl _shuffle;
        ToggleSwitch _shuffleRandom;
        // hotkeys
        readonly HotkeyBox[] _hotkeys = new HotkeyBox[6];
        DarkLabel _hotkeyNote;
        // data
        DarkButton _backup, _restore;
        // diagnostics
        DarkTextBox _diag;
        DarkLabel _logPath;
        DarkButton _rescan, _openLog, _viewLog, _copyDiag, _openData;
        string _deviceReport = "";   // App.HidReport() cache: the HID interfaces the start looked at, with the drivers' notes (no enumeration here; made again on show / status change / rescan)

        public SettingsPage(RgbAppContext app) : base(app)
        {
            _host = new ScrollHost();
            _host.Dock = DockStyle.Fill;
            Controls.Add(_host);
            // the page selector: the Fill host first, the Left panel after it (the same docking order as the device pages)
            _navPanel = new Panel(); _navPanel.BackColor = Theme.Bg; _navPanel.Dock = DockStyle.Left; _navPanel.Width = Theme.S(210);
            _navHeader = new SectionHeader(L.T("Settings")); _navPanel.Controls.Add(_navHeader);
            _nav = new DarkListView(); _nav.ShowGroups = false; _nav.ItemHeight = 36;
            Explain.Set(_nav, L.T("Settings pages"), L.T("Click a name to open its page."));
            _nav.SelectedChanged += delegate { int tab = _nav.SelectedItem != null ? Array.IndexOf(TabTitles, (string)_nav.SelectedItem.Tag) : -1; if (tab >= 0 && tab != _tab) ShowTab(tab, true); };
            _navPanel.Controls.Add(_nav);
            _navPanel.Resize += delegate { LayoutNav(); };
            Controls.Add(_navPanel);
            _updateTimer = new Ui.Timer();
            _updateTimer.Interval = 15000;
            _updateTimer.Tick += delegate { if (IsPageVisible) CheckForUpdate(); };

            // the cards, page by page, in the order they appear
            _buildingTab = TabGeneral; BuildGeneral(); if (OperatingSystem.IsWindows()) BuildHotkeys();   // (on Linux the desktop gives keys to commands)
            _buildingTab = TabAdvanced; BuildPerformance(); BuildColorCorrection();
            _buildingTab = TabProfiles; BuildProfiles(); BuildAutomation(); BuildSchedule();
            _buildingTab = TabHardware; BuildHardware();
            _buildingTab = TabDevelopers; BuildDiagnostics(); BuildPackages(); BuildDevelopers();
            _buildingTab = TabAbout; BuildAbout(); BuildInstallation(); BuildData();

            _host.Resize += delegate { LayoutSections(); };
            FillNav();
            SyncZoneRows();
            ShowTab(0, false);
            RefreshProfiles();
        }

        /// <summary>Shows one page of the selector: its cards are laid out from the top, the others hidden.</summary>
        void ShowTab(int tab, bool byUser)
        {
            if (tab < 0 || tab >= TabTitles.Length) tab = 0;
            // the cards of the page being left stay as a picture while the new ones are laid out, then the new page
            // comes in from the side of the list its name is on: from below for a later one, from above for an earlier one
            // (only when the user picked the page: the settings open on General without a movement of their own)
            PageTransition tr = byUser && IsPageVisible && tab != _tab ? PageTransition.Begin(this, _host) : null;
            bool later = tab > _tab;
            _tab = tab;
            StopTestColor();   // its card is no longer in view
            if (tab == TabDevelopers) { RefreshHardwareInfo(); RefreshDiagnostics(); }   // a read-only look at the HID interfaces as the page opens, and the report (made on this tab alone)
            _host.ScrollTo(0);
            LayoutSections();
            if (tr != null) tr.Play(_host, later ? PageMove.FromBottom : PageMove.FromTop, null, Rectangle.Empty, null, null);
        }

        /// <summary>UI shots mode only: flips "Start in the tray when opened by hand" the way a click does (its knob slides); nothing is saved in that instance's data that matters.</summary>
        public void TestFlipSwitch() { _startMin.Checked = !_startMin.Checked; }
        /// <summary>UI record: the page's scrolling area (the scroll check works on it).</summary>
        public ScrollHost TestScrollHost { get { return _host; } }

        /// <summary>UI shots: chooses "Pink" as the test color the way a click does and brings its card into view.</summary>
        public void TestStartTestColor()
        {
            if (_testColor == null) return;
            _testColor.SelectedIndex = 2;
            Control card = _testColor;
            while (card != null && card.Parent != _host.Content) card = card.Parent;
            if (card != null) _host.ScrollTo(Math.Max(0, card.Top - Theme.S(8)));
        }

        /// <summary>
        /// UI shots: whether the test color is on and what every zone's picture shows (the first LED of each, after the
        /// zone's id). The loop's zones, by id: until then the three standard zones by the enum that
        /// went (a machine without one of them showed "?" for it, and a zone of another id was not looked at).
        /// </summary>
        public string TestTestColorState()
        {
            var sb = new System.Text.StringBuilder(App.Loop.TestColorActive ? "on" : "NOT ON");
            foreach (ZoneInfo z in App.Loop.Zones)
            {
                PreviewFrame f = App.Loop.GetPreview(z.Id);
                sb.Append(", ").Append(z.Id).Append(' ').Append(f != null && f.Rgb != null && f.Rgb.Length >= 3 ? EffectParams.ToHex(f.Rgb[0], f.Rgb[1], f.Rgb[2]) : "?");
            }
            return sb.ToString();
        }

        /// <summary>UI shots mode only: selects a page of the selector the way a click does (with the transition).</summary>
        public void TestClickTab(int tab) { _nav.SelectedIndex = NavRow(tab); }

        /// <summary>Selects a page of the selector without a movement of its own (the page opening on General, OnPageShown).</summary>
        void SelectTab(int tab)
        {
            _nav.SetSelectedIndexSilent(NavRow(tab));
            ShowTab(tab, false);
        }

        /// <summary>UI shots and the loop self-test: selects a page of the selector (SelectTab).</summary>
        public string TestTab { get { return TabTitles[_tab]; } }
        public void TestSelectTab(int tab) { SelectTab(tab); }

        /// <summary>The selector's rows: every page, the Developers one only in developer mode (it was always there).</summary>
        void FillNav()
        {
            var rows = new List<ListItem>();
            for (int tab = 0; tab < TabTitles.Length; tab++) if (tab == TabDevelopers ? App.Settings.DeveloperMode : HasLights || tab != TabAdvanced && tab != TabProfiles) rows.Add(new ListItem(L.T(TabTitles[tab]), TabTitles[tab]));
            _nav.SetItems(rows);
            _nav.SetSelectedIndexSilent(NavRow(_tab));
            LayoutNav();
        }

        /// <summary>The selector's row of a page, -1 for one that is not in it.</summary>
        int NavRow(int tab) { return _nav.Items.FindIndex(i => (string)i.Tag == TabTitles[tab]); }

        void LayoutNav()
        {
            int pad = Theme.S(16);
            int w = _navPanel.ClientSize.Width - pad * 2;
            if (w < 40) return;
            _navHeader.SetBounds(pad, Theme.S(24), w, Theme.S(28));
            _nav.SetBounds(pad, _navHeader.Bottom + Theme.S(6), w, _nav.Items.Count * Theme.S(36) + Theme.S(10));
        }

        MainForm Main { get { return FindForm() as MainForm; } }

        Section NewSection(string title)
        {
            var s = new Section();
            s.Tab = _buildingTab;
            s.Card = new Card();
            s.Card.Title = title;
            s.Card.Padding = Theme.PD(14);
            _host.Content.Controls.Add(s.Card);
            _sections.Add(s);
            return s;
        }

        /// <summary>The laptop has lights the app can light. Without them the settings that are about lights are not shown: they did nothing.</summary>
        bool HasLights { get { return App.Loop.Zones.Count > 0; } }

        static DarkLabel Note(string text)
        {
            var l = new DarkLabel(); l.Muted = true; l.AutoSize = false; l.Wrap = true; l.Text = text; return l;
        }

        /// <summary>A switch at the left edge with its label after it: every switch of a card sits in one column.</summary>
        ToggleSwitch Toggle(Section s, string label, bool value, EventHandler onChanged)
        {
            var t = new ToggleSwitch(label);
            t.SwitchFirst = true;
            t.SetCheckedSilent(value);
            t.CheckedChanged += onChanged;
            s.Add(t);
            return t;
        }

        /// <summary>
        /// A slider of a card: range (SliderRange, GainRange) = minimum, maximum, step and the default a double-click on it
        /// brings back. The default is the setting's own; it was the value the page was built with, so a
        /// Streaming FPS of 30 went "back" to 30. (Static: the loop self-test builds its sliders with it and double-clicks them.)
        /// </summary>
        static SliderControl Slider(Section s, string label, double[] range, double value, string unit)
        {
            var sl = new SliderControl();
            sl.Label = label; sl.Minimum = range[0]; sl.Maximum = range[1]; sl.Step = range[2]; sl.Unit = unit; sl.DefaultValue = range[3];
            sl.SetValueSilent(value);
            s.Add(sl, 28, false);
            return sl;
        }

        /// <summary>
        /// Minimum, maximum, step and default of the slider of a setting (by its property's name): the
        /// bounds AppStore.SanitizeSettings holds a file to (AppSettings.*Min / *Max / *Step) and the default a new
        /// AppSettings has. The self-test sweeps each against the store's sanitising. null for a setting without a slider.
        /// </summary>
        static double[] SliderRange(string setting)
        {
            var def = new AppSettings();
            switch (setting)
            {
                case "Fps": return new double[] { AppSettings.FpsMin, AppSettings.FpsMax, 1, def.Fps };
                case "PreviewFps": return new double[] { AppSettings.PreviewFpsMin, AppSettings.PreviewFpsMax, 1, def.PreviewFps };
                case "TransitionMs": return new double[] { 0, AppSettings.TransitionMsMax, AppSettings.TransitionMsStep, def.TransitionMs };
                case "ShuffleMinutes": return new double[] { 0, AppSettings.ShuffleMinutesMax, AppSettings.ShuffleMinutesStep, def.ShuffleMinutes };
                default: return null;
            }
        }

        /// <summary>
        /// The same for a color gain slider of a zone, in percent (channel 0 red, 1 green, 2 blue): the
        /// store's gain range and step, and as the default the zone's first correction - its package's, else 100 %
        /// (AppSettings.SeeZone).
        /// </summary>
        static double[] GainRange(ZoneInfo zone, int channel)
        {
            ZoneGain pg = DevicePackages.DefaultGain(zone) ?? new ZoneGain();
            double dv = channel == 0 ? pg.R : (channel == 1 ? pg.G : pg.B);
            return new double[] { AppSettings.GainMin * 100, 100, AppSettings.GainStep * 100, Math.Round(dv * 100) };
        }

        /// <summary>
        /// Gives a group of sliders one value width (logical px), so that their tracks end together; they start at the card's
        /// label column (Section.LabelColumn), so their tracks are of one length. It was Equalise and
        /// gave the group a label width of its own too, which put its tracks elsewhere than the card's other controls.
        /// </summary>
        static void ValueColumn(SliderControl[] sliders, int valueWidth)
        {
            foreach (SliderControl sl in sliders) sl.FixedValueWidth = valueWidth;
        }

        /// <summary>A control after a label of the shared width (the rows of a card line up).</summary>
        LabelledRow Row(Section s, string label, Control control, string explanation)
        {
            var row = new LabelledRow(label, control);
            s.Add(row);
            if (!string.IsNullOrEmpty(explanation)) { Explain.Set(control, label, explanation); Explain.Set(row.Label, label, explanation); }
            return row;
        }

        void Save() { App.Store.SaveSettings(); }

        // ------------------------------------------------------------------ sections

        void BuildGeneral()
        {
            Section s = NewSection(L.T("General"));
            Explain.Set(s.Card, L.T("General"), L.T("The language, the keyboard pictures and the app's pages."));
            AppSettings st = App.Settings;
            // language first (language packs - every <code>.json the app finds, English built in)
            string[] langNames;
            LanguageRows(out _languageCodes, out langNames);
            _language = new DropDown(); _language.Size = Theme.SZ(300, 30);
            _language.Items = langNames;
            _language.SetSelectedIndexSilent(LanguageRow(_languageCodes, st.Language));
            _language.SelectedIndexChanged += delegate
            {
                int idx = _language.SelectedIndex;
                string code = idx >= 0 && idx < _languageCodes.Length ? _languageCodes[idx] : "";
                if (code == (App.Settings.Language ?? "")) return;
                App.Settings.Language = code; Save();
                if (L.Resolve(code) == L.Code) return;   // the language shown stays the same (e.g. Windows' language, now named): nothing to restart for
                if (Dialogs.Confirm(FindForm(), L.T("Language"), L.T("Restart the app now to use the new language?"), L.T("Restart"), L.T("Later"), false))
                {
                    MainForm mf = Main;
                    if (mf != null) mf.RestartApplication();
                }
            };
            // the user's languages folder wins over the app's (Lang.Load): a copy of tr.json kept there
            // to edit takes the built-in pack's place at every start, updates included - the text says so
            Row(s, L.T("Language"), _language, L.T("The language of the app. It changes after a restart."));
            // what the keyboard pictures print on the keys: a laptop printed in one layout may type in another
            _keyLegends = new DropDown(); _keyLegends.Size = Theme.SZ(300, 30);
            var legendNames = new List<string> { L.T("The keyboard's print"), (OperatingSystem.IsWindows() ? L.T("Windows' keyboard layout") : L.T("The desktop's keyboard layout")) };
            foreach (string id in KeyLayouts.Ids) legendNames.Add(LayoutName(id));
            _keyLegends.Items = legendNames.ToArray();
            _keyLegends.SetSelectedIndexSilent(LegendIndex(st.KeyLegends));
            _keyLegends.SelectedIndexChanged += delegate
            {
                string[] codes = LegendCodes();
                int idx = _keyLegends.SelectedIndex;
                string code = idx >= 0 && idx < codes.Length ? codes[idx] : KeyLayouts.Print;
                if (code == App.Settings.KeyLegends) return;
                App.Settings.KeyLegends = code; Save();
                MainForm.ApplyLook(FindForm(), App.Settings);
            };
            if (HasLights) Row(s, L.T("Key legends"), _keyLegends, L.T("What the keyboard pictures print on the keys."));
            _developer = Toggle(s, L.T("Developer mode"), st.DeveloperMode, delegate { App.Settings.DeveloperMode = _developer.Checked; Save(); FillNav(); });
            Explain.Set(_developer, L.T("Developer mode"), L.T("Shows the Developers page."));

            // the lights
            s = NewSection(L.T("Lighting")); s.OfLights = true;
            Explain.Set(s.Card, L.T("Lighting"), L.T("What the lights do by themselves."));
            // what the controllers keep while the app is not running: written at Windows shutdown / log-off.
            // The text names the controllers it concerns - the ones that keep their memory
            // while the app is not running (LightCaps.PersistentTable, the device contract's "also while the app is not
            // running") -; it said that "the controllers" play it by themselves, which a laptop whose devices keep nothing
            // (one that only takes frames) cannot do. The row itself still shows on every laptop.
            _powerOn = new DropDown(); _powerOn.Size = Theme.SZ(300, 30);
            // the middle choice by what it is, the profile's start-up animation (the layers of its "App start"
            // triggers): its name had kept a word of before the triggers
            _powerOn.Items = new string[] { L.T("Dark"), L.T("Start-up animation (in-device version)"), L.T("Normal lighting (in-device version)") };
            _powerOn.ItemHelp = new string[]
            {
                L.T("Nothing: the lights stay dark until the app runs again."),
                L.T("What the current profile plays when the app starts, in the version the controllers can play by themselves."),
                L.T("The normal lighting of the current profile, in the version the controllers can play by themselves.")
            };
            _powerOn.SetSelectedIndexSilent(Math.Max(0, Math.Min(2, st.PowerOnLighting)));
            _powerOn.SelectedIndexChanged += delegate { App.Settings.PowerOnLighting = Math.Max(0, Math.Min(2, _powerOn.SelectedIndex)); Save(); };
            Row(s, L.T("Lights before the app runs"), _powerOn, !OperatingSystem.IsWindows() ? L.T("What the lights show from power-on until the app runs. On Linux it is not written at a shutdown yet.") : L.T("What the lights show from power-on until the app runs."));
            // the main brightness bound to the screen's (RgbAppContext.ConfigureScreenFollow)
            _masterScreen = Toggle(s, L.T("The main brightness follows the screen brightness"), st.MasterFollowsScreen, delegate
            {
                App.SetScreenFollow(_masterScreen.Checked);
            });
            Explain.Set(_masterScreen, L.T("The main brightness follows the screen brightness"), L.T("The main brightness follows the laptop's screen."));
            // the keyboard's own light key (RgbAppContext.ConfigureLightKey), where a driver can take it
            if (App.HasLightKey)
            {
                _lightKey = Toggle(s, L.T("The keyboard's light key changes the main brightness"), st.LightKeyIsMain, delegate
                {
                    App.Settings.LightKeyIsMain = _lightKey.Checked; Save();
                    App.ConfigureLightKey();
                });
                Explain.Set(_lightKey, L.T("The keyboard's light key changes the main brightness"), App.LightKeySetsLevels ? L.T("The main brightness follows the light key.") : L.T("The light key steps the main brightness: 100%, 75%, 50%, 25%, off."));
            }
            _reapply = Toggle(s, L.T("Re-apply lighting after sleep"), st.ReapplyOnResume, delegate { App.Settings.ReapplyOnResume = _reapply.Checked; Save(); });
            // the app does what this says: a rescan, then one re-write of each device's last state - none for a device written since the wake-up (RgbAppContext.AfterResume)
            Explain.Set(_reapply, L.T("Re-apply lighting after sleep"), L.T("Sends the lighting again when the laptop wakes up."));
            // (off by default: LEDKeeper was measured to send the lights nothing any more; on General, with the app's other everyday switches) MSI's LEDKeeper followed: RgbAppContext.ConfigureLedKeeper, LedKeeperWatch
            if (OperatingSystem.IsWindows())   // (MSI's LEDKeeper is a Windows program)
            {
                _followLedKeeper = Toggle(s, L.T("Follow the LEDKeeper app"), st.FollowLedKeeper, delegate { App.Settings.FollowLedKeeper = _followLedKeeper.Checked; Save(); App.ConfigureLedKeeper(); });
                Explain.Set(_followLedKeeper, L.T("Follow the LEDKeeper app"), L.T("For lights that stay dark after MSI's LEDKeeper has run: sends the lighting again."));
            }

            // start-up and the window
            s = NewSection(L.T("Startup and window"));
            Explain.Set(s.Card, L.T("Startup and window"), L.T("How the app starts, and where its window goes when you close or minimize it."));
            bool windows = OperatingSystem.IsWindows();
            _autostart = Toggle(s, windows ? L.T("Start with Windows (in the tray)") : L.T("Start with the session (in the tray)"), App.AutostartIsOn(), delegate { ApplyAutostart(_autostart); });   // (the setup page's switch goes the same way: PageBase.ApplyAutostart)
            if (windows) Explain.Set(_autostart, L.T("Start with Windows"), L.T("The app starts with Windows and waits in the tray."));
            else Explain.Set(_autostart, L.T("Start with the session"), L.T("The app starts with the session and waits in the tray."));
            // "in the tray", where it starts: "minimised" ("simge durumunda") is the taskbar
            _startMin = Toggle(s, L.T("Start in the tray when opened by hand"), st.StartMinimized, delegate { App.Settings.StartMinimized = _startMin.Checked; Save(); });
            // the tray's words of each system: a Linux desktop's icon opens with one click, and the
            // app starts there with the session (LinuxAutostart: "rmfml start", into the tray)
            Explain.Set(_startMin, L.T("Start in the tray"), L.T("The app opens in the tray, without its window."));
            // the window
            _closeTray = Toggle(s, L.T("Close to tray"), st.CloseToTray, delegate { App.Settings.CloseToTray = _closeTray.Checked; Save(); });
            Explain.Set(_closeTray, L.T("Close to tray"), L.T("The × hides the window; the app keeps running in the tray."));
            _minTray = Toggle(s, L.T("Minimize to tray"), st.MinimizeToTray, delegate { App.Settings.MinimizeToTray = _minTray.Checked; Save(); });
            Explain.Set(_minTray, L.T("Minimize to tray"), windows ? L.T("Minimizing puts the window into the tray.")
                                                                   : L.T("On: minimizing the window puts it into the tray instead of the taskbar. Click the tray icon to get it back."));

            // the app in the system
            s = NewSection(L.T("System"));
            Explain.Set(s.Card, L.T("System"), L.T("The app's rights and priority, and whether other programs may steer it."));
            // rights: Windows' alone (on Linux a udev rule gives the controllers to the user)
            if (windows)
            {
                _runAsAdmin = Toggle(s, L.T("Run with administrator rights"), st.RunAsAdmin, delegate
                {
                    bool on = _runAsAdmin.Checked;
                    App.Settings.RunAsAdmin = on; Installer.RunAsAdminMode = on; Save();
                    MainForm mf = Main;
                    if (on && !Installer.IsElevated)
                    {
                        // the one UAC prompt: the elevated instance then registers the launch task every later start goes through
                        if (Dialogs.Confirm(FindForm(), L.T("Run with administrator rights"), L.T("Restart the app now with administrator rights? Windows asks for permission once."), L.T("Restart"), L.T("Later"), false))
                        {
                            if (mf != null && !mf.RestartApplication(true))
                            {
                                // the elevated copy did not start - the prompt was declined, or the start failed (the log's
                                // "Restart:" line says which): back to normal mode, or the next start (with Windows, in the
                                // tray) would ask for the rights out of the blue - the same answer as
                                // MainForm.OfferAdministratorMode gives
                                App.Settings.RunAsAdmin = false; Installer.RunAsAdminMode = false; Save();
                                _runAsAdmin.SlideTo(false);   // back, as the click moved it
                                App.Store.Log("Run as administrator: the elevated copy did not start (the prompt declined or the start failed); the option is off again");
                                Dialogs.Message(FindForm(), L.T("Administrator rights needed"), L.T("Windows did not grant the rights, so the option stays off."));
                            }
                        }
                    }
                    else if (!on && Installer.IsElevated)
                    {
                        App.SyncAutostartMode();   // drops the launch tasks and puts the autostart entries back into normal mode (this process is still elevated: allowed)
                        if (Dialogs.Confirm(FindForm(), L.T("Run with administrator rights"), L.T("Restart the app now with normal rights?"), L.T("Restart"), L.T("Later"), false))
                        {
                            if (mf != null) mf.RestartApplication(false);
                        }
                    }
                    else App.SyncAutostartMode();
                    RefreshInstallation();
                });
                // what needs the rights is said generally: Settings › Developers › Hardware information lists every
                // source of readings and whether it needs them now
                Explain.Set(_runAsAdmin, L.T("Run with administrator rights"), L.T("Needed for the temperatures and the fans. Windows asks once."));
            }
            // Windows' alone: on Linux a higher priority is the administrator's (a negative nice value),
            // and the switch was on while nothing had changed
            if (OperatingSystem.IsWindows())
            {
                _highPriority = Toggle(s, L.T("High process priority"), st.HighPriority, delegate { App.Settings.HighPriority = _highPriority.Checked; Save(); App.ApplyProcessPriority(); });
                Explain.Set(_highPriority, L.T("High process priority"), L.T("Keeps the animations smooth while a game uses the whole processor."));
            }
            // other programs steering the app: the last switch of General (it sat on the About page's Data card)
            // at once, both ways (MainForm.SyncCommandServer): switched off, the pipe went on taking commands until a restart
            _cmdServer = Toggle(s, L.T("Accept commands from the command line and scripts"), App.Settings.CommandServer, delegate { App.Settings.CommandServer = _cmdServer.Checked; Save(); MainForm mf = Main; if (mf != null) mf.SyncCommandServer(); });
            Explain.Set(_cmdServer, L.T("Accept commands"), L.T("Other programs and shortcuts can steer the app, for example: rgb-manager-for-msi-laptops.exe --profile \"Fire\""));
        }

        void BuildInstallation()
        {
            Section s = NewSection(L.T("Installation"));
            Explain.Set(s.Card, L.T("Installation"), L.F("Your profiles and settings are in {0}.", App.Store.DataDir));
            _installStatus = Note("");
            s.Add(_installStatus, 0, true);
            var tb = new Toolbar();
            // one button: it asks for a newer version, and leads to the one that is known - a build of the folder this copy was
            // installed from (MainForm.UpdateInstalledCopy), or a release (UpdateDialog)
            _updateBtn = Btn(L.T("Check for updates"), delegate
            {
                MainForm mf = Main;
                if (mf == null) return;
                if (ReleaseVersion() != null) mf.ShowNewVersion();
                else if (_updateVersion != null) mf.UpdateInstalledCopy();
                else LookForRelease();
            });
            _updateBtn.Visible = false;
            _uninstallBtn = Btn(L.T("Uninstall"), delegate { var mf = Main; if (mf != null) mf.UninstallFromWindows(); });
            _uninstallBtn.Danger = true;
            Explain.Set(_uninstallBtn, L.T("Uninstall"), L.T("Removes the app; it asks first."));
            tb.Add(_updateBtn); tb.Add(_uninstallBtn);
            s.Add(tb);
            _installBar = tb;
            if (Updates.Looks(Updates.Origin))
            {
                _lookForUpdates = Toggle(s, L.T("Check for updates automatically"), App.Settings.LookForUpdates, delegate { App.Settings.LookForUpdates = _lookForUpdates.Checked; Save(); });
                Explain.Set(_lookForUpdates, L.T("Check for updates automatically"), L.T("Asks yamakoglu.com and GitHub once a day for a newer version. Nothing of yours is sent."));
            }
            RefreshInstallation();
        }

        /// <summary>Re-reads "Run with administrator rights" after it was changed elsewhere (the offer behind a dimmed feature, MainForm.OfferAdministratorMode).</summary>
        public void RefreshRights() { if (_runAsAdmin != null) _runAsAdmin.SetCheckedSilent(App.Settings.RunAsAdmin); }

        /// <summary>The version of the release that was found, unless the build beside it (_updateVersion) is newer; null: none.</summary>
        string ReleaseVersion()
        {
            string found = Updates.Found != null ? Updates.Found.Version : null;
            return found == null || _updateVersion != null && Installer.NewerVersion(found, _updateVersion) != null ? null : found;
        }

        /// <summary>"Check for updates": asked now, whatever the switch below says, and the answer is shown.</summary>
        void LookForRelease()
        {
            _updateBtn.Enabled = false; _updateBtn.Text = L.T("Checking…");
            LayoutSections();
            Link.NewVersions.With(FindForm(), App, delegate(string at)
            {
                at = at ?? Link.NewVersions.Known(App.Settings);   // a new address that is not confirmed: the known one is asked
                System.Threading.ThreadPool.QueueUserWorkItem(delegate
                {
                    string why;
                    Updates.Release r = Updates.Latest(at, out why);
                    UiUtil.Invoke(this, delegate
                    {
                        _updateBtn.Enabled = true;
                        Updates.Found = Updates.IfNewer(r) ?? Updates.Found;
                        RefreshInstallation();
                        if (!IsPageVisible || ModalHost.IsModal(FindForm())) return;   // the user went on: the button says it when they come back
                        MainForm mf = Main;
                        if (Updates.Found != null && mf != null) mf.ShowNewVersion();
                        else Dialogs.Message(FindForm(), L.T("Check for updates"), r != null ? L.T("This is the newest version.") : why);
                    });
                });
            });
        }

        volatile bool _updateAsking;   // a look at the update source runs (CheckForUpdate; set on the UI thread, cleared on the pool thread)

        /// <summary>
        /// A look for a newer build at the update source (Installer.AvailableUpdateVersion) on a pool
        /// thread, its answer back on the UI thread: "Update to X" shows or goes when it changed. The look ran on the UI
        /// thread when the page showed and every 15 s while it showed - a file read, cheap on a local disk, but the source
        /// is wherever the installing exe was, and an unreachable network share holds a file read until the network gives
        /// up (not measured). One at a time.
        /// </summary>
        void CheckForUpdate()
        {
            if (_updateAsking || !Installer.RunningInstalled) return;
            _updateAsking = true;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                string seen = Installer.AvailableUpdateVersion();
                _updateAsking = false;   // here: a page whose window is gone takes no answer, and the next look must not wait for one
                UiUtil.Invoke(this, delegate
                {
                    if (seen == _updateVersion) return;
                    _updateVersion = seen;
                    RefreshInstallation();
                });
            });
        }

        /// <summary>Updates the installation status text, the buttons and the installed-only toggles - "Update to X" by the last look for a newer build (CheckForUpdate).</summary>
        public void RefreshInstallation()
        {
            bool installed = Installer.IsInstalled, running = Installer.RunningInstalled;
            string exeDir = "";
            try { exeDir = System.IO.Path.GetDirectoryName(RgbAppContext.ExePath); } catch { }
            string data = App.Store.DataDir;
            if (!running) _updateVersion = null;   // else the last look's (CheckForUpdate)
            // two lines: where the program is and where its data is; the
            // buttons below say the rest (an update shows as "Update to X")
            _installStatus.Text = L.T("EXE Folder:") + " " + exeDir + "\r\n" + L.T("DATA Folder:") + " " + data;
            // a development run (--dev) leaves the installed copy alone: no install, update or uninstall from it,
            // and the autostart switch is the installed copy's
            bool dev = DevRun.Enabled;
            if (dev) _installStatus.Text += "\r\n" + L.T("Development run (--dev): its own data folder; the installed copy, its autostart and its tasks are not touched.");
            string known = ReleaseVersion() ?? _updateVersion;
            // (the booleans, not Visible read back: a control on a hidden page reads Visible = false whatever it was set to)
            // no "Install to Windows" button: only the installed copy, a development run and the UI shots
            // reach this page (any other exe gets the installer window, Program.Main), and the button showed in the shots alone
            bool showUpdate = (known != null || Updates.Looks(Updates.Origin)) && !dev, showUninstall = installed && !dev;
            _updateBtn.Visible = showUpdate;
            // a version inside the button's phrase ("1.0.1 sürümüne güncelle"): the words were put before
            // it by hand, and Turkish had to read "Şu sürüme güncelle: 1.0.1"
            if (_updateBtn.Enabled) _updateBtn.Text = known != null ? L.F("Update to {0}", known) : L.T("Check for updates");   // (else it is asking)
            _updateBtn.Primary = known != null;
            Explain.Set(_updateBtn, _updateBtn.Text, ReleaseVersion() != null ? L.T("Shows what changed and how to update.") : known != null ? L.T("Installs the newer version. Your profiles and settings stay.") : L.T("Asks yamakoglu.com and GitHub now for a newer version. Nothing of yours is sent."));
            _uninstallBtn.Visible = showUninstall;
            if (_installBar != null) _installBar.Visible = showUpdate || showUninstall;   // no empty row under the folders
            _autostart.Enabled = (installed || !OperatingSystem.IsWindows()) && !dev;   // (Linux: the package installed it)
            _autostart.SetCheckedSilent(App.AutostartIsOn());
            LayoutSections();
        }

        void BuildPerformance()
        {
            Section s = NewSection(L.T("Performance"));
            Explain.Set(s.Card, L.T("Performance"), L.T("How smoothly the lights, the pictures and the window move."));
            AppSettings st = App.Settings;
            _fps = Slider(s, L.T("Streaming FPS"), SliderRange("Fps"), st.Fps, "fps");
            _fps.ValueCommitted += delegate { App.Settings.Fps = (int)_fps.Value; Save(); };
            // 60 is the top: the reference machine's keyboard controller, for example, was seen to
            // skip pictures above it (seen in a slow-motion recording of the frame rate test).
            // The text says what holds for every device: 60 is the most the app sends, and a device that takes fewer a second
            // gets fewer (its DeviceTiming.MaxFps, which the render loop keeps to); "USB traffic" and "as many as the
            // controllers show" were the reference machine's
            Explain.Set(_fps, L.T("Streaming FPS"), L.T("Pictures a second sent to the lights."));
            _previewFps = Slider(s, L.T("Preview FPS"), SliderRange("PreviewFps"), st.PreviewFps, "fps");
            _previewFps.ValueCommitted += delegate { App.Settings.PreviewFps = (int)_previewFps.Value; Save(); };
            Explain.Set(_previewFps, L.T("Preview FPS"), L.T("Pictures a second in this window; the lights are not affected."));
            _transition = Slider(s, L.T("Cross-fade between designs"), SliderRange("TransitionMs"), st.TransitionMs, "ms");
            _transition.ValueCommitted += delegate { App.Settings.TransitionMs = (int)_transition.Value; Save(); };
            Explain.Set(_transition, L.T("Cross-fade"), L.T("How long one lighting melts into the next. 0 = at once."));
            ValueColumn(new SliderControl[] { _fps, _previewFps, _transition }, 70);
            // how the window itself moves. Here, under the cross-fade - one movement
            // under the other -, where it stood on General among the switches of the everyday options
            _motion = new DropDown(); _motion.Size = Theme.SZ(200, 30);
            _motion.Items = new string[] { L.T("Off"), L.T("Fast"), L.T("Normal"), L.T("Slow") };
            _motion.ItemHelp = new string[]
            {
                L.T("Nothing moves: a page, a picture or a highlight is simply there."),
                L.T("Every movement in 60% of the time Normal takes."),
                L.T("The movements at their usual pace."),
                L.T("Every movement takes 1.6 times as long as at Normal.")
            };
            _motion.SetSelectedIndexSilent(MotionIndex(st.UiMotion));
            _motion.SelectedIndexChanged += delegate
            {
                int idx = _motion.SelectedIndex;
                App.Settings.UiMotion = idx >= 0 && idx < MotionCodes.Length ? MotionCodes[idx] : "normal";
                Save();
                MainForm.ApplyLook(FindForm(), App.Settings);
            };
            Row(s, L.T("Interface animations"), _motion, L.T("How fast the window's own movements are."));
        }

        void BuildColorCorrection()
        {
            Section s = _correction = NewSection(L.T("Color correction"));
            // "one zone ... another", "every zone": the card has the sliders of whatever zones this laptop's
            // packages give - "the keyboard ... the bar ... the logo" were the reference machine's three
            Explain.Set(s.Card, L.T("Color correction"), L.T("Makes the zones show the same color alike."));
            string[] chan = { L.T("Red"), L.T("Green"), L.T("Blue") };
            _gains = new SliderControl[3];
            // the zones are matched by eye: one color on all of them at once, streamed - a slider then shows
            // at once what it does (a zone playing from its memory shows it only after a write to that memory), and
            // nothing is written while one tries. The reference machine's keyboard shows pink more purple
            // than its bar and logo: its LEDs give more blue for the same number. The numbers are the same for every
            // zone; the LEDs are not.
            _testColor = new DropDown(); _testColor.Size = Theme.SZ(300, 30);
            _testColor.Items = new string[] { L.T("Off"), L.T("White"), L.T("Pink"), L.T("Orange"), L.T("Yellow"), L.T("Cyan"), L.T("Purple") };
            _testColor.SetSelectedIndexSilent(0);
            _testColor.SelectedIndexChanged += delegate
            {
                int i = Math.Max(0, Math.Min(TestColorHex.Length - 1, _testColor.SelectedIndex));
                App.SetTestColor(TestColorHex[i] == null ? null : EffectParams.ParseHex(TestColorHex[i]));
            };
            Row(s, L.T("Test color on all zones"), _testColor, L.T("Shows one color on every zone while you move the sliders."));
            _gainZone = new DropDown(); _gainZone.Size = Theme.SZ(300, 30);
            _gainZone.SelectedIndexChanged += delegate { ShowGains(); };
            _gainRow = Row(s, L.T("Zone"), _gainZone, L.T("The zone the three sliders below are for."));
            for (int i = 0; i < _gains.Length; i++)
            {
                int channel = i;
                SliderControl sl = Slider(s, chan[i], new double[] { AppSettings.GainMin * 100, 100, AppSettings.GainStep * 100, 100 }, 100, "%");
                sl.ValueCommitted += delegate { SetGain(channel, _gains[channel].Value / 100.0, true); };
                // while the test color streams, the drag itself shows (frames); a zone that plays from its memory
                // gets the value when the slider is let go, as before - every change there is a write to that memory
                sl.ValueChanged += delegate { if (App.Loop.TestColorActive) SetGain(channel, _gains[channel].Value / 100.0, false); };
                Explain.Set(sl, chan[i], L.T("How much of this color the zone lets through."));
                _gains[i] = sl;
            }
            ValueColumn(_gains, 60);
            var tb = new Toolbar();
            // back to each zone's default - the correction its device package gives, which a
            // double-click on one slider brings back (GainRange) and a zone gets the first time it is shown (AppSettings.SeeZone).
            // It set 100% everywhere: the reference machine's keyboard lost its measured blue of 50% and its white turned
            // purple again, and only one slider at a time went back to the default.
            // "Restore original": a package's correction is now its keyboard maker's own values (the
            // color scale of MSI's table of SteelSeries keyboards - the reference keyboard's red 40%, green 63%, blue 100%):
            // the controller lets every channel through (driverOptions.colorScale) and the app applies the maker's balance,
            // so that a user who moved the sliders gets the maker's white back here
            DarkButton reset = Btn(L.T("Restore original"), delegate
            {
                ZoneInfo z = GainZone;
                if (z == null) return;
                ZoneGain d = DevicePackages.DefaultGain(z) ?? new ZoneGain(), g = App.Settings.GainOf(z.Id);
                g.R = d.R; g.G = d.G; g.B = d.B;
                ShowGains();
                Save(); App.ApplyColorCorrection();
            });
            Explain.Set(reset, L.T("Restore original"), L.T("Puts this zone's three sliders back to its maker's values."));
            tb.Add(reset);
            s.Add(tb);
        }

        /// <summary>Ends the test color of the Color correction card (the page or its tab is left, the window hidden).</summary>
        void StopTestColor()
        {
            if (_testColor == null || _testColor.SelectedIndex <= 0) return;
            _testColor.SetSelectedIndexSilent(0);
            App.SetTestColor(null);
        }

        /// <summary>The zone the three sliders are for, null where the laptop has none.</summary>
        ZoneInfo GainZone { get { int i = _gainZone.SelectedIndex; return i >= 0 && i < _gainZones.Count ? _gainZones[i] : null; } }

        /// <summary>The three sliders show the chosen zone's correction; a double-click on one brings its package's back (GainRange).</summary>
        void ShowGains()
        {
            ZoneInfo z = GainZone;
            if (z == null) return;
            ZoneGain g = App.Settings.GainOr(z.Id);
            for (int c = 0; c < 3; c++)
            {
                _gains[c].DefaultValue = GainRange(z, c)[3];
                _gains[c].SetValueSilent(Math.Round((c == 0 ? g.R : c == 1 ? g.G : g.B) * 100));
            }
        }

        void SetGain(int channel, double v, bool save)
        {
            ZoneInfo z = GainZone;
            if (z == null) return;
            ZoneGain g = App.Settings.GainOf(z.Id);
            switch (channel) { case 0: g.R = v; break; case 1: g.G = v; break; default: g.B = v; break; }
            if (save) Save();
            App.ApplyColorCorrection();
        }

        void BuildProfiles()
        {
            Section s = NewSection(L.T("Profiles"));
            Explain.Set(s.Card, L.T("Profiles"), L.T("A profile is the lighting of every zone under one name."));
            _profiles = new DarkListView(); _profiles.ShowGroups = false;
            _profiles.ItemActivated += delegate { ApplySelectedProfile(); };
            _profiles.SelectedChanged += delegate { UpdateProfileButtons(); };
            Explain.Set(_profiles, L.T("Profile list"), L.T("Click a profile to select it for the buttons below; double-click to switch to it."));
            s.Add(_profiles, 150, false);
            var tb = new Toolbar();
            _pApply = Btn(L.T("Apply"), delegate { ApplySelectedProfile(); });
            Explain.Set(_pApply, L.T("Apply"), L.T("Switches the lighting to the selected profile."));
            _pSaveAs = Btn(L.T("New profile"), delegate
            {
                string n = Dialogs.Prompt(FindForm(), L.T("New profile"), L.T("Name of the new profile (it starts as a copy of the lighting shown now):"), App.Store.UniqueProfileName(App.CurrentProfileName));
                if (n == null) return;
                bool exists = false;
                foreach (string existing in App.Store.ListProfiles()) if (string.Equals(existing, n, StringComparison.OrdinalIgnoreCase)) { exists = true; break; }
                if (exists && !Dialogs.Confirm(FindForm(), L.T("Save profile as"), L.F("A profile named \"{0}\" exists. Overwrite it?", n), L.T("Overwrite"), true)) return;
                // A different name can still map to the same file once characters are sanitised out of it.
                string clash = exists ? null : App.Store.ProfileFileOwner(n);
                if (clash != null && !Dialogs.Confirm(FindForm(), L.T("Save profile as"),
                        L.F("\"{0}\" is stored in the same file as the profile \"{1}\", which would be replaced. Continue?", n, clash), L.T("Replace"), true)) return;
                // …or the file of that name holds a profile that cannot be read (not listed): it was
                // replaced without a question
                string unreadable = exists || clash != null ? null : App.Store.UnreadableProfileFile(n);
                if (unreadable != null && !Dialogs.Confirm(FindForm(), L.T("Save profile as"),
                        L.F("The profile file \"{0}\" of this name cannot be read, so it is not listed. Saving under this name replaces it. Continue?", unreadable), L.T("Replace"), true)) return;
                // a save that did not happen is said, and the active profile stays what it was
                string error;
                if (!App.SaveProfileAs(n, out error)) Dialogs.Message(FindForm(), L.T("New profile"), StoreNoticeText.ProfileNotSaved(n.Trim(), error));
            });
            Explain.Set(_pSaveAs, L.T("New profile"), L.T("Makes a new profile from what the zones show now."));
            _pRename = Btn(L.T("Rename"), delegate
            {
                string old = SelectedProfileName(); if (old == null) return;
                string n = Dialogs.Prompt(FindForm(), L.T("Rename profile"), L.F("New name for \"{0}\":", old), old);
                if (n == null || n == old) return;
                if (!App.RenameProfile(old, n)) Dialogs.Message(FindForm(), L.T("Rename profile"), L.T("The profile could not be renamed (the name is in use, or the file is locked)."));
            });
            Explain.Set(_pRename, L.T("Rename"), L.T("Gives the selected profile another name."));
            _pDelete = Btn(L.T("Delete"), delegate
            {
                string n = SelectedProfileName(); if (n == null) return;
                // the rules and timed actions that name it are kept - a rename takes them along, a delete
                // cannot -: the question says how many, and their rows say it afterwards (RefreshRules, RefreshSchedule)
                int users = 0;
                foreach (AppRule r in App.Settings.AppRules) if (r != null && string.Equals(r.Profile, n, StringComparison.OrdinalIgnoreCase)) users++;
                foreach (ScheduleEntry e in App.Settings.Schedule) if (e != null && e.Action == ScheduleEntry.ActionProfile && string.Equals(e.Value, n, StringComparison.OrdinalIgnoreCase)) users++;
                string ask = users == 0 ? L.F("Delete profile \"{0}\"?", n)
                    : L.F("Delete profile \"{0}\"?\r\n{1}", n, L.Count(users, "A per-app rule or a timed action uses it: it is kept, and does nothing until you give it another profile.",
                                                                       "{0} per-app rules and timed actions use it: they are kept, and do nothing until you give them another profile."));
                if (!Dialogs.Confirm(FindForm(), L.T("Delete profile"), ask, L.T("Delete"), true)) return;
                // a delete that did not happen is said (the file is locked or read-only) -
                // and the active profile's while Windows is ending the session, with that reason (the app
                // context writes English only: the words are the page's)
                string error;
                if (!App.DeleteProfile(n, out error))
                {
                    if (error == null && App.SessionEnding) error = L.T("Windows is ending the session.");
                    Dialogs.Message(FindForm(), L.T("Delete profile"), error != null ? L.F("\"{0}\" could not be deleted: {1}", n, error) : L.F("\"{0}\" could not be deleted.", n));
                }
            });
            _pDelete.Danger = true;
            Explain.Set(_pDelete, L.T("Delete"), L.T("Removes the selected profile for good (after a question)."));
            _pExport = Btn(L.T("Export"), delegate { ExportProfile(); });
            Explain.Set(_pExport, L.T("Export"), L.T("Saves the selected profile as a file you can keep or give to someone else."));
            _pImport = Btn(L.T("Import"), delegate { ImportProfile(); });
            Explain.Set(_pImport, L.T("Import"), L.T("Adds a profile from a file that was exported before."));
            foreach (DarkButton b in new DarkButton[] { _pApply, _pSaveAs, _pRename, _pDelete, _pExport, _pImport }) tb.Add(b);
            s.Add(tb);
        }

        static DarkButton Btn(string text, EventHandler onClick)
        {
            var b = new DarkButton(text); b.Small = true; b.AutoSizeToText = true; b.Click += onClick; return b;
        }

        // ---- automation: per-app profiles ----

        void BuildAutomation()
        {
            Section s = NewSection(L.T("Per-app profiles"));
            // the Store's apps are named by their own programs now (ForegroundWatcher.ExeNameOf)
            Explain.Set(s.Card, L.T("Per-app profiles"), L.T("The profile changes with the program in front; when you leave the program, yours comes back."));
            AppSettings st = App.Settings;
            _rulesOn = Toggle(s, L.T("Switch the profile by the program in the foreground"), st.AppRulesEnabled, delegate
            {
                App.Settings.AppRulesEnabled = _rulesOn.Checked; App.AppRulesChanged();
                MainForm mf = Main; if (mf != null) mf.Watch.Follow();
            });
            Explain.Set(_rulesOn, L.T("Switch the profile by the program"), L.T("Switches the rules on and off."));
            _rules = new DarkListView(); _rules.ShowGroups = false;
            _rules.EmptyText = L.T("No rules yet: Add rule makes one.");   // an empty list says so
            _rules.SelectedChanged += delegate { _ruleRemove.Enabled = _rules.SelectedItem != null; };
            _rules.ItemActivated += delegate { ListItem it = _rules.SelectedItem; if (it != null) EditRule((AppRule)it.Tag, null); };   // as the schedule's list does
            Explain.Set(_rules, L.T("Rules"), L.T("A program and the profile it switches on. Double-click to change it."));
            s.Add(_rules, 140, false);
            var tb = new Toolbar();
            _ruleAdd = Btn(L.T("Add rule"), delegate { EditRule(null, null); });
            Explain.Set(_ruleAdd, L.T("Add rule"), L.T("Makes a new rule: you type or pick a program and choose the profile for it."));
            _ruleCurrent = Btn(L.T("Rule for the current app"), delegate { EditRule(null, App.LastForegroundApp); });
            _ruleCurrent.HelpText = L.T("A rule for the program you came from.");
            Explain.Set(_ruleCurrent, L.T("Rule for the current app"), L.T("A rule for the program you came from."));
            _ruleRemove = Btn(L.T("Remove"), delegate
            {
                ListItem it = _rules.SelectedItem; if (it == null) return;
                App.Settings.AppRules.Remove((AppRule)it.Tag);
                App.AppRulesChanged(); RefreshRules();
                MainForm mf = Main; if (mf != null) mf.Watch.Follow();
            });
            _ruleRemove.Danger = true; _ruleRemove.Enabled = false;
            Explain.Set(_ruleRemove, L.T("Remove"), L.T("Deletes the selected rule."));
            tb.Add(_ruleAdd); tb.Add(_ruleCurrent); tb.Add(_ruleRemove);
            s.Add(tb);
            RefreshRules();
        }

        void RefreshRules()
        {
            var items = new List<ListItem>();
            // a rule whose profile was deleted says so: it is kept, and does nothing until it gets another
            foreach (AppRule r in App.Settings.AppRules)
                items.Add(new ListItem(r.Process + "   →   " + (App.ProfileExists(r.Profile) ? r.Profile : L.F("{0} (no such profile)", r.Profile)), r));
            _rules.SetItems(items);
            _ruleRemove.Enabled = _rules.SelectedItem != null;
            _ruleCurrent.Enabled = !string.IsNullOrEmpty(App.LastForegroundApp);
        }

        /// <summary>
        /// Adds a rule (rule null; process: the program to start with, or null) or changes one (rule: the dialog opens on its
        /// program and its profile). A rule could not be changed - the list took no double-click, the
        /// dialog opened on the active profile -, and a rule added for a program that had one replaced that rule's profile
        /// without a word. A program keeps one rule: one added or changed onto a program that has another asks before it
        /// replaces it.
        /// </summary>
        void EditRule(AppRule rule, string process)
        {
            string proc; string profile = rule != null ? rule.Profile : null;
            if (!RuleDialog.Show(FindForm(), App, rule != null ? rule.Process : process, out proc, ref profile)) return;
            // the program's rule by its bare name, as the rules are matched (TriggerKinds.BareProcess):
            // "DİSCORD.EXE" and "discord" are one program, and a second rule for it was added beside the first
            AppRule other = null;
            foreach (AppRule r in App.Settings.AppRules) if (!ReferenceEquals(r, rule) && TriggerKinds.BareProcess(r.Process) == TriggerKinds.BareProcess(proc)) { other = r; break; }
            if (other != null && !Dialogs.Confirm(FindForm(), L.T("Per-app rule"), L.F("{0} has a rule already: it switches on \"{1}\". Replace that rule?", other.Process, other.Profile), L.T("Replace"), true)) return;
            AppRule kept = rule ?? other;   // the rule changed, or the one of the program a new rule is for
            if (rule != null && other != null) App.Settings.AppRules.Remove(other);   // the changed rule took the other's program: one rule per program
            if (kept == null) kept = new AppRule();
            // a new one - or one the terminal's "rules remove" took out while the dialog was open: the edit was lost with it
            if (!App.Settings.AppRules.Contains(kept)) App.Settings.AppRules.Add(kept);
            kept.Process = proc;
            kept.Profile = profile;
            App.AppRulesChanged();
            RefreshRules();
            MainForm mf = Main; if (mf != null) mf.Watch.Follow();
        }

        // ---- automation: schedule + shuffle ----

        void BuildSchedule()
        {
            Section s = NewSection(L.T("Schedule"));
            Explain.Set(s.Card, L.T("Schedule"), L.T("A profile, a brightness or lights off at the times you set."));
            AppSettings st = App.Settings;
            _scheduleOn = Toggle(s, L.T("Run the timed actions"), st.ScheduleEnabled, delegate { App.Settings.ScheduleEnabled = _scheduleOn.Checked; App.ScheduleChanged(); RefreshSchedule(); });
            Explain.Set(_scheduleOn, L.T("Run the timed actions"), L.T("Switches the timed actions on and off."));
            _schedule = new DarkListView(); _schedule.ShowGroups = false;
            _schedule.EmptyText = L.T("No timed actions yet: Add makes one.");
            _schedule.SelectedChanged += delegate { _schedRemove.Enabled = _schedule.SelectedItem != null; };
            _schedule.ItemActivated += delegate { ListItem it = _schedule.SelectedItem; if (it != null) EditSchedule((ScheduleEntry)it.Tag); };
            Explain.Set(_schedule, L.T("Timed actions"), L.T("The time, the action and the days. Double-click to change it."));
            s.Add(_schedule, 140, false);
            var tb = new Toolbar();
            _schedAdd = Btn(L.T("Add"), delegate { EditSchedule(null); });
            Explain.Set(_schedAdd, L.T("Add"), L.T("Makes a new timed action: you choose the time, the days and what should happen."));
            _schedRemove = Btn(L.T("Remove"), delegate
            {
                ListItem it = _schedule.SelectedItem; if (it == null) return;
                App.Settings.Schedule.Remove((ScheduleEntry)it.Tag);
                App.ScheduleChanged(); RefreshSchedule();
            });
            _schedRemove.Danger = true; _schedRemove.Enabled = false;
            Explain.Set(_schedRemove, L.T("Remove"), L.T("Deletes the selected timed action."));
            tb.Add(_schedAdd); tb.Add(_schedRemove);
            s.Add(tb);
            // one switch, two moments (Scheduler.CatchUp and OnResume): its label named only the start,
            // and a laptop woken at 08:00 with it off never ran the 07:00 "lights on" - nothing on the page said why
            _scheduleCatchUp = Toggle(s, L.T("After a start or a wake from sleep, apply the last action that was missed"), st.ScheduleCatchUp, delegate { App.Settings.ScheduleCatchUp = _scheduleCatchUp.Checked; Save(); });
            // what the start catches up is what has not run - not an action the app ran before a
            // restart of its own (Scheduler.CatchUp) -, and a change of Windows' time is caught up as well.
            // Nor one whose time had passed when the schedule was last changed (Scheduler.MarkSeen: any change - an
            // action added, changed or removed, the timed actions switched on - counts everything due up to it as seen): the
            // text said "the last action of that day it has not carried out yet", which such an action was.
            // It named the added or changed action alone, while every action due before the change is left
            Explain.Set(_scheduleCatchUp, L.T("Catch up missed actions"), L.T("After a start, carries out the last action that fell due while the app was closed."));
            _shuffle = Slider(s, L.T("Change the profile every"), SliderRange("ShuffleMinutes"), st.ShuffleMinutes, "min");
            _shuffle.ValueCommitted += delegate { App.Settings.ShuffleMinutes = (int)_shuffle.Value; Save(); App.RearmShuffle(); };
            Explain.Set(_shuffle, L.T("Change the profile every"), L.T("Another profile after this many minutes; 0 = never."));
            ValueColumn(new SliderControl[] { _shuffle }, 70);
            _shuffleRandom = Toggle(s, L.T("Pick the next profile at random (off: in list order)"), st.ShuffleRandom, delegate { App.Settings.ShuffleRandom = _shuffleRandom.Checked; Save(); });
            Explain.Set(_shuffleRandom, L.T("Pick the next profile at random"), L.T("On: at random. Off: in the list's order."));
            RefreshSchedule();
        }

        static string DaysText(int days)
        {
            if (days == 127) return L.T("every day");
            if (days == 31) return L.T("weekdays");
            if (days == 96) return L.T("weekend");
            string[] names = { L.T("Mon"), L.T("Tue"), L.T("Wed"), L.T("Thu"), L.T("Fri"), L.T("Sat"), L.T("Sun") };
            var sb = new StringBuilder();
            for (int i = 0; i < 7; i++) if ((days & (1 << i)) != 0) { if (sb.Length > 0) sb.Append(' '); sb.Append(names[i]); }
            return sb.ToString();
        }

        /// <summary>
        /// What a schedule entry does, for its row ("brightness 30%", "profile Gaming"): each a phrase of the pack with its
        /// value in it. The brightness as the language writes a percentage ("parlaklık %30"): it was the
        /// saved number with " %" after it in every language. missing: the entry's profile does not
        /// exist (it was deleted) - the row says so; the entry is kept, and is skipped until it gets another profile.
        /// </summary>
        static string ActionText(ScheduleEntry e, bool missing)
        {
            double level;
            switch (e.Action)
            {
                case ScheduleEntry.ActionProfile: return missing ? L.F("profile {0} (no such profile)", e.Value) : L.F("profile {0}", e.Value);
                case ScheduleEntry.ActionBrightness:
                    return L.F("brightness {0}", double.TryParse(e.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out level) ? L.Num(level, "0.#", "%") : e.Value);
                case ScheduleEntry.ActionLightsOff: return L.T("lights off");
                case ScheduleEntry.ActionLightsOn: return L.T("lights on");
                default: return e.Action;
            }
        }

        void RefreshSchedule()
        {
            var items = new List<ListItem>();
            foreach (ScheduleEntry e in App.Settings.Schedule)
                items.Add(new ListItem(e.Time + "   " + ActionText(e, e.Action == ScheduleEntry.ActionProfile && !App.ProfileExists(e.Value)), DaysText(e.Days), e, null));
            _schedule.SetItems(items);
            _schedRemove.Enabled = _schedule.SelectedItem != null;
        }

        void EditSchedule(ScheduleEntry entry)
        {
            ScheduleEntry result = ScheduleDialog.Show(FindForm(), App, entry);
            if (result == null) return;
            // a changed entry is replaced by the dialog's new one, not written field by field: the
            // scheduler's copy of the list (Scheduler.Take) holds the entries themselves, and its timer's thread could read
            // one half changed. (An entry no longer in the list - removed meanwhile - is added as a new one.)
            List<ScheduleEntry> list = App.Settings.Schedule;
            int at = entry != null ? list.IndexOf(entry) : -1;
            if (at >= 0) list[at] = result;
            else list.Add(result);
            App.ScheduleChanged();
            RefreshSchedule();
            // the changed action's row stays selected: the list finds its selection again by the
            // row's tag, the entry - a new object since the replace above -, so the row lost it and Remove went dim after every
            // edit (it stayed selected while the entry was written field by field)
            if (at >= 0) _schedule.SelectByTag(result, true);
        }

        // ---- hotkeys ----

        void BuildHotkeys()
        {
            Section s = NewSection(L.T("Hotkeys")); s.OfLights = true;
            // (29) what a box takes and what it refuses, and where a refusal is said: the text
            // offered Shift plus a key, and said a combination another program uses is refused and named - one another
            // program has registered never reaches the box (Windows hands it to that program), only one that could not be
            // registered later is named. All of what the box takes, asks
            // about and refuses (HotkeyBox.Recorded, HotkeyManager.StandardUse, TypesWhy, Note): it left out Shift with a key
            // that types nothing, Delete and the space bar, and the refusals and questions that came with the decisions
            string how = L.T("Shortcuts that work in every program. Click a box and press the keys; Backspace clears it.");
            Explain.Set(s.Card, L.T("Hotkeys"), how);
            string[] labels = { L.T("Next profile"), L.T("Previous profile"), L.T("Lights off / on"), L.T("Brightness up"), L.T("Brightness down"), L.T("Per-app profiles on / off") };
            string[] what =
            {
                L.T("Switches to the next profile in the list."), L.T("Switches to the previous profile in the list."),
                L.T("Switches every light off, or back on."), L.T("Raises the main brightness by ten percent."), L.T("Lowers the main brightness by ten percent."),
                L.T("Switches the per-app profile rules on or off.")
            };
            string[] values = Hotkeys(App.Settings);
            for (int i = 0; i < 6; i++)
            {
                int idx = i;
                var box = new HotkeyBox(); box.Size = Theme.SZ(200, 28); box.SetSilent(values[i]);
                box.HotkeyChanged += delegate { SetHotkey(idx, _hotkeys[idx].Text2); };
                // the window's hotkeys stand back while a box has the focus: Windows hands a
                // registered combination to the window, never to the box (SystemWatch.HoldHotkeys)
                box.GotFocus += delegate { MainForm mf = Main; if (mf != null) mf.Watch.HoldHotkeys(true); };
                box.LostFocus += delegate { MainForm mf = Main; if (mf != null) mf.Watch.HoldHotkeys(false); };
                box.RefusalChanged += delegate { ShowHotkeyNote(); LayoutSections(); };   // why a press recorded nothing
                _hotkeys[i] = box;
                Row(s, labels[i], box, what[i] + " " + how);
            }
            _hotkeyNote = Note("");
            s.Add(_hotkeyNote, 0, true);
        }

        void SetHotkey(int idx, string text)
        {
            AppSettings a = App.Settings;
            switch (idx)
            {
                case 0: a.HotkeyNextProfile = text; break;
                case 1: a.HotkeyPrevProfile = text; break;
                case 2: a.HotkeyToggleLights = text; break;
                case 3: a.HotkeyBrightnessUp = text; break;
                case 4: a.HotkeyBrightnessDown = text; break;
                case 5: a.HotkeyToggleAutomation = text; break;
            }
            Save();
            MainForm mf = Main;
            if (mf == null) return;
            mf.Watch.ApplyHotkeys();
            ShowHotkeyNote();
            LayoutSections();
        }

        /// <summary>
        /// The note under the hotkey boxes, from the window's hotkeys as they stand (SystemWatch.HotkeyNote):
        /// at every showing of the page too - it was written when a box was changed alone, and a hotkey another program
        /// held at the start stood in its box as if it worked. Why a box's last press recorded
        /// nothing comes first (HotkeyBox.Refusal).
        /// </summary>
        void ShowHotkeyNote()
        {
            if (_hotkeyNote == null) return;   // (no hotkeys on this system)
            MainForm mf = Main;
            string note = mf != null ? mf.Watch.HotkeyNote : "";
            foreach (HotkeyBox hb in _hotkeys)
                if (hb != null && hb.Refusal.Length > 0) { note = note.Length > 0 ? hb.Refusal + "\r\n" + note : hb.Refusal; break; }
            _hotkeyNote.Text = note;
            _hotkeyNote.TextColor = note.Length == 0 ? (Color?)null : Theme.Warn;
        }

        // ---- data ----

        void BuildData()
        {
            Section s = NewSection(L.T("Data"));
            Explain.Set(s.Card, L.T("Data"), L.T("Your profiles, animations and settings in one file."));
            var tb = new Toolbar();
            _backup = Btn(L.T("Back up"), delegate { Backup(); });
            Explain.Set(_backup, L.T("Back up"), L.T("Writes them into a zip file."));
            _restore = Btn(L.T("Restore"), delegate { Restore(); });
            Explain.Set(_restore, L.T("Restore"), L.T("Replaces everything with a backup. What is there now is saved first."));
            tb.Add(_backup); tb.Add(_restore);
            s.Add(tb);
        }

        /// <summary>The data folder as it is now in a zip file (the terminal's "backup" too). Throws on a real failure.</summary>
        internal static void BackupTo(RgbAppContext app, string file)
        {
            app.FlushPendingSave();
            app.Store.SaveSettings();
            ZipDataFolder(app.Store.DataDir, file);
        }

        void Backup()
        {
            string file = Dialogs.SaveFile(FindForm(), L.T("Back up the data folder"), L.T("Zip archive"), ".zip", Installer.FileName + "-backup-" + DateTime.Now.ToString("yyyyMMdd-HHmm", CultureInfo.InvariantCulture) + ".zip");
            if (file == null) return;
            try
            {
                BackupTo(App, file);
                Dialogs.Message(FindForm(), L.T("Back up"), L.T("The data folder was saved to") + "\r\n" + file);
            }
            catch (Exception ex) { Dialogs.Message(FindForm(), L.T("Back up"), L.T("The backup failed:") + " " + L.Why(ex)); }
        }

        /// <summary>
        /// Writes every file of the data folder into a zip at zipPath. ZipFile.CreateFromDirectory
        /// did it before and failed twice over: a backup saved INTO the data folder - the folder "Open data folder" shows -
        /// was among the files it read while it was being written ("used by another process", every time), and it opened
        /// the files allowing others to read only, so a line the app appended to its log at that moment made it fail as
        /// well. Now the zip being replaced is left out - and every other zip at the top of the folder, an older backup
        /// - and every file is read while others may go on writing it (the log).
        /// The zip is written beside the target (".part", left out of itself) and swapped in with
        /// AppStore.SwapIntoPlace - the file it replaces stays until then. It was made in the temporary folder, and the file
        /// it replaced was deleted before the move: a move that failed left neither (and from the temporary folder, on
        /// another drive, the move was a copy whose bytes were never flushed). Throws on a real failure.
        /// </summary>
        static void ZipDataFolder(string dataDir, string zipPath)
        {
            string root = Path.GetFullPath(dataDir).TrimEnd('\\', '/');
            string target = Path.GetFullPath(zipPath);
            string part = target + ".part";
            bool swapping = false;   // the swap has begun: it may have taken the old zip away
            try
            {
                using (var fs = new FileStream(part, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
                {
                    using (var zip = new System.IO.Compression.ZipArchive(fs, System.IO.Compression.ZipArchiveMode.Create, true))
                    {
                        foreach (string f in Directory.GetFiles(root, "*", SearchOption.AllDirectories))
                        {
                            string full = Path.GetFullPath(f);
                            // the backup holds neither the file it replaces nor itself (a backup saved into the data folder)
                            if (string.Equals(full, target, StringComparison.OrdinalIgnoreCase) || string.Equals(full, part, StringComparison.OrdinalIgnoreCase)) continue;
                            // nor the older backups saved there: a zip at the top of the data folder is one
                            // (the app keeps none of its own there; the safety backup of a restore goes beside the folder for this
                            // reason) - each backup held every one before it, grew every time, and a restore copied them all back
                            if (string.Equals(Path.GetDirectoryName(full), root, StringComparison.OrdinalIgnoreCase) && full.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) continue;
                            string name = f.Substring(root.Length).TrimStart('\\', '/').Replace('\\', '/');
                            System.IO.Compression.ZipArchiveEntry e = zip.CreateEntry(name, System.IO.Compression.CompressionLevel.Optimal);
                            try { e.LastWriteTime = File.GetLastWriteTime(f); } catch { }
                            using (var src = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                            using (Stream dst = e.Open())
                                src.CopyTo(dst);
                        }
                    }
                    fs.Flush(true);   // on the disk before it takes an old backup's place
                }
                swapping = true;
                AppStore.SwapIntoPlace(part, target);
            }
            finally
            {
                // the ".part" goes unless it is the one backup left: a swap that failed
                // after the old zip was gone (AppStore.WriteAtomic says how) took the new one with it, and neither was left
                try { if ((!swapping || File.Exists(target)) && File.Exists(part)) File.Delete(part); } catch { }
            }
        }

        /// <summary>
        /// The rights the copy after a restore starts with, as the option's own
        /// switch gives them: "Run with administrator rights" as the settings now in the data folder have it (dataDir; read
        /// from the file alone, AppStore.PeekSettings) - an elevated copy (elevated) whose restored settings ask for the
        /// rights starts the elevated copy straight away (MainForm.RestartApplication(true)), any other copy the normal level.
        /// The restore restarted at the normal level always, and the new copy handed over to the elevated one again - two
        /// starts, two waits for the lock, the normal-level task registered again -, which a change had taken out of every
        /// other restart. Static: the loop self-test asks it of a folder of its own.
        /// </summary>
        static bool RestartsElevated(bool elevated, string dataDir)
        {
            if (!elevated) return false;
            AppSettings restored = AppStore.PeekSettings(dataDir);
            return restored != null && restored.RunAsAdmin;
        }

        /// <summary>
        /// Settings > Data > Restore. It REALLY replaces now: the profiles, animations and settings of
        /// the data folder give way to the backup's (AppStore.ReplaceWith) - until then the backup was only copied over them,
        /// and a profile made after the backup stayed although the page said the folder was replaced. Before anything is
        /// changed, what is there is saved as a zip beside the data folder (SafetyBackupPath), named in the question and in
        /// the result: restoring that file goes back. A restore that fails part way puts the folder back from it.
        /// </summary>
        void Restore()
        {
            string file = Dialogs.OpenFile(FindForm(), L.T("Restore the data folder"), L.T("Zip archive"), false, "*.zip");
            if (file == null) return;
            string safety = SafetyBackupPath(App.Store.DataDir, DateTime.Now);
            if (!Dialogs.Confirm(FindForm(), L.T("Restore"), L.F("Replace the profiles, animations and settings of this copy with the ones in the zip file? Profiles and animations made since that backup are removed. What is there now is saved first, as:\r\n{0}\r\nThe app restarts afterwards.", safety), L.T("Restore"), true)) return;
            try
            {
                bool asItWas;
                string failed = RestoreFrom(App, file, safety, out asItWas);
                if (failed != null)
                {
                    if (asItWas) { Dialogs.Message(FindForm(), L.T("Restore"), failed); return; }
                    // not put back either: the store stays frozen, the text says no change is saved
                    // until the app starts again, and the restart is offered - it reads what the folder holds, and the
                    // safety backup the text names brings back what was there. With the rights
                    // the folder's settings ask for (RestartsElevated)
                    MainForm owner = Main;
                    if (Dialogs.Confirm(FindForm(), L.T("Restore"), failed, L.T("Restart"), false) && owner != null) owner.RestartApplication(RestartsElevated(Installer.IsElevated, App.Store.DataDir));
                    return;
                }
                Dialogs.Message(FindForm(), L.T("Restore"), L.F("The data was restored. What was there before is saved in:\r\n{0}\r\nThe app restarts now.", safety));
                MainForm mf = Main;
                // no restart after all: the folder holds the backup's data, and this copy's memory stays out of it (frozen).
                // The restart with the rights the restored settings ask for (RestartsElevated)
                if (mf == null || !mf.RestartApplication(RestartsElevated(Installer.IsElevated, App.Store.DataDir)))
                    Dialogs.Message(FindForm(), L.T("Restore"), L.T("The app did not restart: the restored data is used from the next start. Close the app and start it again; until then no change is saved."));
            }
            catch (Exception ex) { Dialogs.Message(FindForm(), L.T("Restore"), L.T("The restore failed:") + " " + L.Why(ex)); }
        }

        /// <summary>
        /// The restore itself (the terminal's "restore" too): the backup's data in place of the app's, what was there saved in the zip
        /// file safety before. null: done, and the store is frozen - the app has to start again. Else why not, for the user: asItWas says
        /// that nothing is changed and the app can go on; without it the folder is in an unknown state and the store stays frozen.
        /// </summary>
        internal static string RestoreFrom(RgbAppContext app, string file, string safety, out bool asItWas)
        {
            string temp = Path.Combine(Path.GetTempPath(), "rgb-manager-for-msi-laptops-restore-" + Guid.NewGuid().ToString("N"));
            asItWas = true;
            try
            {
                System.IO.Compression.ZipFile.ExtractToDirectory(file, temp);
                string notBackup = BackupProblem(temp);
                if (notBackup != null) return notBackup;
                // the safety backup holds what the app has now, the edits waiting for their save included (as Back up does)
                try { BackupTo(app, safety); }
                catch (Exception ex) { return L.F("The data folder could not be saved before the restore, so nothing was changed: {0}", L.Why(ex)); }
                // from here on nothing of this process's memory goes over the folder (AppStore.Freeze): an automatic save
                // in the middle would bring a profile back, the restart saves the window size and the exit the settings
                app.Store.Freeze(true);
                string failed = ReplaceData(app.Store, temp, safety, out asItWas);
                if (failed == null) app.Store.Log("Data restored from " + file + "; the data before it is saved in " + safety);
                else if (asItWas) app.Store.Freeze(false);   // the folder is as it was: the app goes on as it was
                return failed;
            }
            finally { try { if (Directory.Exists(temp)) Directory.Delete(temp, true); } catch { } }
        }

        /// <summary>
        /// Where a restore saves what the data folder holds before it: a zip beside the folder, named
        /// after it and the moment ("RGB Manager for MSI Laptops - before restore 2026-09-25 14.32.05.zip"); a name that is
        /// taken gets " 2", " 3"… Inside the folder it would go into every later backup.
        /// </summary>
        internal static string SafetyBackupPath(string dataDir, DateTime now)
        {
            string dir = Path.GetFullPath(dataDir).TrimEnd('\\', '/');
            string parent = Path.GetDirectoryName(dir);
            if (string.IsNullOrEmpty(parent)) parent = dir;   // a data folder at a drive's root: the zip goes into it
            string stem = Path.Combine(parent, Path.GetFileName(dir) + " - before restore " + now.ToString("yyyy-MM-dd HH.mm.ss", CultureInfo.InvariantCulture));
            string path = stem + ".zip";
            for (int i = 2; File.Exists(path); i++) path = stem + " " + i + ".zip";
            return path;
        }

        /// <summary>
        /// Why an extracted zip is not a backup the restore takes, or null: it must hold a settings.json,
        /// as every backup the app makes does (Back up saves the settings first). A zip of profiles alone was taken, and the
        /// restore - which gives the folder the backup's settings (AppStore.ReplaceWith) - left it without any: the next start
        /// was a fresh installation's, the setup, the rules, the schedule and the hotkeys gone.
        /// </summary>
        static string BackupProblem(string extractedDir)
        {
            return File.Exists(Path.Combine(extractedDir, "settings.json")) ? null : L.T("This zip file does not look like a backup of this app (it holds no settings.json).");
        }

        /// <summary>
        /// The data of the extracted backup in place of the store's (AppStore.ReplaceWith). A failure part
        /// way puts the folder back from the safety backup the same way (putBack says whether that worked) and removes what
        /// the half-done restore added (AddedBy), so the folder is as it was. null when the backup is in place, else the text
        /// for the user.
        /// </summary>
        static string ReplaceData(AppStore store, string backupDir, string safetyZip, out bool putBack)
        {
            putBack = false;
            // listed before anything changes: a put-back brings back the settings, profiles and animations and every file
            // the restore went over (the safety backup holds them all), but it left the files the restore ADDED - a package
            // or a language pack of the backup - in a folder the message called "put back as it was"
            List<string> added = AddedBy(backupDir, store.DataDir);
            try { store.ReplaceWith(backupDir); return null; }
            catch (Exception ex)
            {
                string back = Path.Combine(Path.GetTempPath(), "rgb-manager-for-msi-laptops-putback-" + Guid.NewGuid().ToString("N"));
                try
                {
                    System.IO.Compression.ZipFile.ExtractToDirectory(safetyZip, back);
                    store.ReplaceWith(back);
                    RemoveAdded(added, back, store.DataDir);
                    putBack = true;
                    store.Log("Restore failed (" + ex.Message + "); the data folder was put back from " + safetyZip);
                    return L.F("The restore failed: {0}\r\nThe data folder was put back as it was.", L.Why(ex));
                }
                catch (Exception ex2)
                {
                    store.Log("Restore failed (" + ex.Message + "), and putting the data folder back failed too (" + ex2.Message + "); the data before the restore is in " + safetyZip);
                    // the store stays frozen (Restore): nothing of this session goes over a folder in an
                    // unknown state - which the text did not say, and every change after it was dropped without a word
                    return L.F("The restore failed: {0}\r\nPutting the data folder back failed too ({1}). What was there before the restore is saved in:\r\n{2}\r\nRestore that file to go back. Until the app starts again, no change is saved.", L.Why(ex), L.Why(ex2), safetyZip);
                }
                finally { try { if (Directory.Exists(back)) Directory.Delete(back, true); } catch { } }
            }
        }

        /// <summary>
        /// The files and folders of a backup (extracted) that the data folder does not have yet - what copying it in adds -,
        /// as paths relative to both: the files first, then the folders, each with a separator at its end.
        /// </summary>
        static List<string> AddedBy(string backupDir, string dataDir)
        {
            var list = new List<string>();
            string root = Path.GetFullPath(backupDir).TrimEnd('\\', '/');
            foreach (string f in Directory.GetFiles(root, "*", SearchOption.AllDirectories))
            {
                string rel = f.Substring(root.Length + 1);
                if (!File.Exists(Path.Combine(dataDir, rel))) list.Add(rel);
            }
            foreach (string d in Directory.GetDirectories(root, "*", SearchOption.AllDirectories))
            {
                string rel = d.Substring(root.Length + 1);
                if (!Directory.Exists(Path.Combine(dataDir, rel))) list.Add(rel + Path.DirectorySeparatorChar);
            }
            return list;
        }

        /// <summary>
        /// Removes from the data folder what a restore added (AddedBy) and the folder that is put back (backDir: the safety
        /// backup, extracted) does not hold - the files, then the folders that are left empty, the deepest first (a folder
        /// that holds anything else stays). A file that cannot be removed throws: the put-back then says it failed, and
        /// names the safety backup.
        /// </summary>
        static void RemoveAdded(List<string> added, string backDir, string dataDir)
        {
            var folders = new List<string>();
            foreach (string rel in added)
            {
                if (rel.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal)) { folders.Add(rel.TrimEnd(Path.DirectorySeparatorChar)); continue; }
                string path = Path.Combine(dataDir, rel);
                if (!File.Exists(Path.Combine(backDir, rel)) && File.Exists(path)) File.Delete(path);
            }
            folders.Sort(delegate(string a, string b) { return b.Length.CompareTo(a.Length); });   // a folder's own folders are longer paths: they go first
            foreach (string rel in folders)
            {
                string path = Path.Combine(dataDir, rel);
                if (!Directory.Exists(Path.Combine(backDir, rel)) && Directory.Exists(path) && Directory.GetFileSystemEntries(path).Length == 0) Directory.Delete(path);
            }
        }

        // ---- diagnostics ----

        void BuildDiagnostics()
        {
            Section s = NewSection(L.T("Diagnostics"));
            Explain.Set(s.Card, L.T("Diagnostics"), L.T("The state of the controllers and of the app, for finding problems."));
            _diag = new DarkTextBox(); _diag.Multiline = true; _diag.ReadOnly = true; _diag.WordWrap = false; _diag.Font = Theme.Mono(12);
            Explain.Set(_diag, L.T("Diagnostics report"), L.T("The state of the controllers, the readings and the triggers, as it is now."));
            s.Add(_diag, 190, false);
            var tb = new Toolbar();
            _rescan = Btn(L.T("Rescan devices"), delegate { App.ScheduleRescan(true); RefreshDeviceReport(); });
            Explain.Set(_rescan, L.T("Rescan devices"), L.T("Looks for the controllers again and sends the lighting once more."));
            _viewLog = Btn(L.T("View log"), delegate { using (var d = new LogViewerDialog(App)) ModalHost.Run(FindForm(), d); });
            Explain.Set(_viewLog, L.T("View log"), L.T("Shows the last part of the app's log file: what it did and when, and any errors."));
            _copyDiag = Btn(L.T("Copy diagnostics"), delegate
            {
                string report;
                try { report = App.DiagnosticsText(); }
                catch (Exception ex) { Dialogs.Message(FindForm(), L.T("Diagnostics"), L.Why(ex)); return; }
                // the copy buttons' one way: it said done or why not, the others said nothing
                Dialogs.CopyText(FindForm(), L.T("Diagnostics"), report, L.T("A diagnostics report (version, devices, settings, the last log lines) was copied to the clipboard."));
            });
            Explain.Set(_copyDiag, L.T("Copy diagnostics"), L.T("Copies a report to paste into a message when you ask for help."));
            _openLog = Btn(L.T("Open log"), delegate { OpenPath(App.Store.LogPath); });
            Explain.Set(_openLog, L.T("Open log"), L.T("Opens the log file in the program the system uses for text files."));
            _openData = Btn(L.T("Open data folder"), delegate { OpenPath(App.Store.DataDir); });
            Explain.Set(_openData, L.T("Open data folder"), L.T("Opens the folder of your profiles, settings and the log."));
            tb.Add(_rescan); tb.Add(_viewLog); tb.Add(_copyDiag); tb.Add(_openLog); tb.Add(_openData);
            s.Add(tb);
            _logPath = Note(L.T("Log:") + " " + App.Store.LogPath);
            s.Add(_logPath, 0, true);
        }

        void BuildAbout()
        {
            Section s = NewSection(L.T("About"));
            Explain.Set(s.Card, L.T("About"), L.T("The version, its maker and the license."));
            // the name, "Version: X -- Build Date: dd.MM.yyyy"; whose it is stands in the copyright line alone
            string build = Installer.BuildDate;   // one date for the About card and the installer window
            s.Add(new AboutHead(L.T("Version:") + " " + Installer.Version + (build.Length > 0 ? " -- " + L.T("Build Date:") + " " + build : "")), AboutHead.Tall, false);
            DarkButton site = new SiteButton(L.T("My Projects")) { AutoSizeToText = true };
            site.Click += delegate { if (!UiUtil.OpenUrl(Installer.SitePage)) Dialogs.Message(FindForm(), L.T("My Projects"), L.T("The page could not be opened:") + " " + Installer.SitePage); };
            Explain.Set(site, L.T("My Projects"), L.T("Opens the page with the developer's projects in your browser:") + " " + Installer.SitePage);
            DarkButton source = Btn(Installer.AppName, delegate { Link.Source.Open(this, App, Installer.AppName); });
            Explain.Set(source, Installer.AppName, L.T("Opens the page with the app's source code in your browser:") + " " + Link.Source.Known(App.Settings));
            DarkButton developer = Btn(Installer.DeveloperNick, delegate { Link.Developer.Open(this, App, Installer.DeveloperNick); });
            Explain.Set(developer, Installer.DeveloperNick, L.T("Opens the developer's GitHub page in your browser:") + " " + Link.Developer.Known(App.Settings));
            // GitHub's mark on the two buttons that open a page of GitHub: unchanged, as GitHub gives it out (TRADEMARKS.md)
            Bitmap mark = UiUtil.LoadEmbeddedImage("RgbManagerForMsiLaptops.App.github-icon.png");
            foreach (DarkButton b in new[] { source, developer })
            {
                b.Small = false;
                b.Picture = delegate(Graphics g, RectangleF square) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.DrawImage(mark, square); };
            }
            foreach (DarkButton b in new[] { site, source, developer }) { var row = new Toolbar(); row.Add(b); s.Add(row); }
            s.Add(Note(Installer.Copyright), 0, true);
            s.Add(Note(Installer.Licensed), 0, true);
            var tb = new Toolbar();
            DarkButton license = Btn(L.T("License"), delegate { using (var d = new TextDialog(L.T("License"), Assets.License)) ModalHost.Run(FindForm(), d); });
            Explain.Set(license, L.T("License"), L.T("The GNU General Public License, version 3."));
            DarkButton others = Btn(L.T("Third-party licenses"), delegate { using (var d = new TextDialog(L.T("Third-party licenses"), TextDialog.Plain(Assets.ThirdParty))) ModalHost.Run(FindForm(), d); });
            Explain.Set(others, L.T("Third-party licenses"), L.T("Lists the libraries the app has in it, who made them, and their licenses."));
            tb.Add(license); tb.Add(others);
            s.Add(tb);
        }

        /// <summary>The head of the About card: the app's icon in motion, its name and version beside it.</summary>
        sealed class AboutHead : Panel
        {
            public const int Tall = 72;
            readonly AppIcon _icon = new AppIcon(true);
            readonly DarkLabel _name = new DarkLabel(), _version = new DarkLabel();

            public AboutHead(string version)
            {
                BackColor = Theme.Panel;
                _name.Bold = true; _name.AutoSize = false; _name.FontPx = 18; _name.Text = Installer.AppName;
                _version.Muted = true; _version.AutoSize = false; _version.Text = version;
                foreach (Control c in new Control[] { _icon, _name, _version }) Controls.Add(c);
            }

            protected override void OnResize(EventArgs e)
            {
                base.OnResize(e);
                int h = Height, x = h + Theme.S(16), name = Theme.S(28), line = Theme.S(22), y = (h - name - line) / 2;
                _icon.SetBounds(0, 0, h, h);
                _name.SetBounds(x, y, Math.Max(1, Width - x), name);
                _version.SetBounds(x, y + name, Math.Max(1, Width - x), line);
            }
        }

        // ------------------------------------------------------------------ profiles

        string SelectedProfileName() { ListItem it = _profiles.SelectedItem; return it != null ? it.Tag as string : null; }

        void RefreshProfiles()
        {
            var items = new List<ListItem>();
            string active = App.CurrentProfileName;
            foreach (string n in App.Store.ListProfiles())
            {
                bool isActive = string.Equals(n, active, StringComparison.OrdinalIgnoreCase);
                items.Add(new ListItem(n + (isActive ? "   ● " + L.T("active") + (App.IsAutoProfile ? " (" + L.T("app rule") + ")" : "") : ""), n));
            }
            _profiles.SetItems(items);
            if (_profiles.SelectedItem == null) _profiles.SelectByTag(active, false);
            UpdateProfileButtons();
        }

        void UpdateProfileButtons()
        {
            _pApply.Enabled = _pRename.Enabled = _pDelete.Enabled = _pExport.Enabled = SelectedProfileName() != null;
        }

        void ApplySelectedProfile()
        {
            string n = SelectedProfileName();
            if (n != null) App.ApplyProfile(n);
        }

        void ExportProfile()
        {
            string n = SelectedProfileName(); if (n == null) return;
            string file = Dialogs.SaveFile(FindForm(), L.T("Export profile"), L.T("Profile JSON"), ".json", AppStore.SanitizeFileName(n) + ".json");
            if (file == null) return;
            // an export that did not happen is said: the dialog closed as if the file were there
            // (a folder that cannot be written, Windows' Controlled folder access); the import beside it said its failures
            string error;
            if (!App.ExportProfile(n, file, out error))
                Dialogs.Message(FindForm(), L.T("Export profile"), error != null ? L.F("The profile could not be exported: {0}", error)
                                                                                 : L.F("The profile \"{0}\" could not be read, so nothing was exported.", n));
        }

        void ImportProfile()
        {
            string file = Dialogs.OpenFile(FindForm(), L.T("Import profile"), L.T("Profile JSON"), true, "*.json");
            if (file == null) return;
            string error;
            string name = App.ImportProfile(file, out error);
            // a profile read but not saved is said as such: the page said "Imported" and it was nowhere
            if (name == null && error != null)
            {
                Dialogs.Message(FindForm(), L.T("Import profile"), error.Length > 0 ? L.F("The imported profile could not be saved: {0}", error) : L.T("The imported profile could not be saved."));
                return;
            }
            if (name == null) { Dialogs.Message(FindForm(), L.T("Import profile"), L.T("The file is not a valid profile.")); return; }
            if (Dialogs.Confirm(FindForm(), L.T("Import profile"), L.F("Imported \"{0}\". Apply it now?", name), L.T("Apply"), false)) App.ApplyProfile(name);
        }

        /// <summary>Every keyboard view under a control builds its picture again (the key legends changed).</summary>
        internal static void ReloadKeyboards(Control c)
        {
            var kv = c as KeyboardView;
            if (kv != null) { try { kv.ReloadArt(); } catch { } }
            foreach (Control child in c.Controls) ReloadKeyboards(child);
        }

        /// <summary>
        /// Re-reads every setting: other parts of the app change them (hotkeys, the tray menu, the terminal), and the page may
        /// be open meanwhile. Every one - six were, and the others kept what they had shown.
        /// </summary>
        public void RefreshFromSettings()
        {
            if (IsDisposed) return;
            AppSettings st = App.Settings;
            // General
            _language.SetSelectedIndexSilent(LanguageRow(_languageCodes, st.Language));
            _keyLegends.SetSelectedIndexSilent(LegendIndex(st.KeyLegends));
            if (_developer.Checked != st.DeveloperMode)
            {
                _developer.SetCheckedSilent(st.DeveloperMode);
                FillNav();
                if (_tab == TabDevelopers && !st.DeveloperMode) SelectTab(TabGeneral);
            }
            _powerOn.SetSelectedIndexSilent(Math.Max(0, Math.Min(2, st.PowerOnLighting)));
            _masterScreen.SetCheckedSilent(st.MasterFollowsScreen);
            if (_lightKey != null) _lightKey.SetCheckedSilent(st.LightKeyIsMain);
            _reapply.SetCheckedSilent(st.ReapplyOnResume);
            if (_followLedKeeper != null) _followLedKeeper.SetCheckedSilent(st.FollowLedKeeper);
            _autostart.SetCheckedSilent(App.AutostartIsOn());
            _startMin.SetCheckedSilent(st.StartMinimized);
            _closeTray.SetCheckedSilent(st.CloseToTray);
            _minTray.SetCheckedSilent(st.MinimizeToTray);
            RefreshRights();
            if (_highPriority != null) _highPriority.SetCheckedSilent(st.HighPriority);
            _cmdServer.SetCheckedSilent(st.CommandServer);
            if (_lookForUpdates != null) _lookForUpdates.SetCheckedSilent(st.LookForUpdates);
            // Advanced
            _fps.SetValueSilent(st.Fps);
            _previewFps.SetValueSilent(st.PreviewFps);
            _transition.SetValueSilent(st.TransitionMs);
            _motion.SetSelectedIndexSilent(MotionIndex(st.UiMotion));
            ShowGains();
            string[] keys = Hotkeys(st);
            for (int i = 0; i < _hotkeys.Length; i++) if (_hotkeys[i] != null) _hotkeys[i].SetSilent(keys[i]);
            // Profiles
            _rulesOn.SetCheckedSilent(st.AppRulesEnabled);
            _scheduleOn.SetCheckedSilent(st.ScheduleEnabled);
            _scheduleCatchUp.SetCheckedSilent(st.ScheduleCatchUp);
            _shuffle.SetValueSilent(st.ShuffleMinutes);
            _shuffleRandom.SetCheckedSilent(st.ShuffleRandom);
            RefreshRules();
            RefreshSchedule();
        }

        /// <summary>The settings' six hotkeys, in the order of their boxes.</summary>
        static string[] Hotkeys(AppSettings s)
        {
            return new[] { s.HotkeyNextProfile, s.HotkeyPrevProfile, s.HotkeyToggleLights, s.HotkeyBrightnessUp, s.HotkeyBrightnessDown, s.HotkeyToggleAutomation };
        }

        // ------------------------------------------------------------------ diagnostics

        /// <summary>Makes the HID device report again (RgbAppContext.HidReport: the start's list of interfaces and the drivers' notes; nothing is enumerated) and rebuilds the text.</summary>
        void RefreshDeviceReport()
        {
            // the HID interfaces recognition looked at, whatever their maker
            try { _deviceReport = App.HidReport(); }
            catch (Exception ex) { _deviceReport = "Diagnostics failed: " + ex.Message; }
            RefreshDiagnostics();
        }

        /// <summary>
        /// Cheap stats (the devices, the loop, the readings, the triggers) plus the cached device report.
        /// Only while the Developers tab - the report's card - is in view: the once-a-second tick made it on every tab,
        /// and its readings (the GPU's performance counters, the network and disk samplers, the camera and microphone's
        /// registry, the power status) ran the whole time the Settings page was open; ShowTab makes it when the tab opens.
        /// </summary>
        void RefreshDiagnostics()
        {
            if (_tab != TabDevelopers) return;
            try
            {
                var sb = new StringBuilder();
                // every controller and the loop device by device - once the SteelSeries controllers' lines
                sb.AppendLine(App.DevicesText());
                sb.AppendLine(App.SamplersText());   // the copied report's line too: one wording
                // the gauges the new effects and triggers read (asked only while this page is open: the
                // samplers park otherwise). A driver's line may carry raw values to check its data by (e.g. msi-ec's
                // scenario bytes: its EC map is checked against MSI Center by switching the scenario).
                sb.AppendLine(SignalBus.Diagnostics());   // every signal driver's line (e.g. msi-ec: the embedded controller's readings and the Fn lock)
                {
                    double gpu = SystemStats.GpuLoad, down = SystemStats.NetworkDown, up = SystemStats.NetworkUp, disk = SystemStats.DiskActivity;
                    sb.AppendLine("Meters: GPU " + (gpu < 0 ? "unavailable" : (gpu * 100).ToString("0", CultureInfo.InvariantCulture) + "%")
                                + ", network " + (down < 0 ? "unavailable" : (down * 8 / 1e6).ToString("0.00", CultureInfo.InvariantCulture) + " / " + (up * 8 / 1e6).ToString("0.00", CultureInfo.InvariantCulture) + " Mbit/s down / up")
                                + ", disk " + (disk < 0 ? "unavailable" : (disk * 100).ToString("0", CultureInfo.InvariantCulture) + "% busy")
                                + ", microphone " + (SystemPort.Current.MicrophoneInUse() ? "in use" : "free") + ", camera " + (SystemPort.Current.CameraInUse() ? "in use" : "free"));
                    // what the volume and brightness meter reads, the battery as the charge conditions see it, and the programs that wait for attention
                    // the battery through the engine's one reader (SystemStats.ReadPower), read once for the line
                    // a refused reading says so: its answer (no charge known) read as "no battery"
                    // (one statement with the AppendLine: the report stays English, and the number rules leave a report line alone)
                    bool onAc, charging; int pct;
                    bool read = SystemStats.ReadPower(out onAc, out pct, out charging);
                    sb.AppendLine("Levels: " + SystemLevels.Describe() + "; battery "
                                  + (!read ? "unknown (the system did not report the power status)"
                                     : pct < 0 ? "none" : pct + "%" + (charging ? ", charging" : onAc ? ", plugged in, not charging" : ", on battery"))
                                  + "; attention: " + App.AttentionText);
                }
                sb.AppendLine("Triggers: " + App.ActiveTriggersText + ", profile " + App.ReportedProfile);   // the report's words, from the app context
                sb.AppendLine(RgbAppContext.EffectsText());   // the copied report's line too: one wording
                sb.AppendLine("Data: " + App.Store.DataDir);
                sb.AppendLine();
                sb.Append(_deviceReport ?? "");
                ShowReport(_diag, sb.ToString().Replace("\r\n", "\n").Replace("\n", "\r\n"));   // where its reader is
            }
            catch (Exception ex) { _diag.Text = "Diagnostics failed: " + ex.Message; }
        }

        /// <summary>
        /// Opens a file or a folder through Explorer - a folder in Explorer, a file in the program Windows uses for it -
        /// when it is there. The one way the app's pages open their paths: the log viewer's "Open
        /// data folder" started Explorer itself, without asking whether the folder is there.
        /// </summary>
        internal static void OpenPath(string path)
        {
            try
            {
                if (!File.Exists(path) && !Directory.Exists(path)) return;
                // the desktop's opener there: explorer.exe is Windows' alone, and the log's and
                // the data folder's buttons did nothing
                if (OperatingSystem.IsWindows()) System.Diagnostics.Process.Start("explorer.exe", "\"" + path + "\"");
                else { var psi = new System.Diagnostics.ProcessStartInfo("xdg-open") { UseShellExecute = false }; psi.ArgumentList.Add(path); System.Diagnostics.Process.Start(psi); }
            }
            catch { }
        }

        /// <summary>
        /// Opens a folder of the app's own that may not be there yet (the packages the user added):
        /// it is made first, and one that cannot be made - no right to write there, a file of that name in the way, a drive
        /// gone - is said with its reason under the button's title. The making stood outside every guard: its exception
        /// left the click handler and showed the app's general "An unexpected error occurred" box.
        /// </summary>
        void OpenOwnFolder(string path, string title)
        {
            try { Directory.CreateDirectory(path); }
            catch (Exception ex) { Dialogs.Message(FindForm(), title, L.T("The folder could not be created:") + " " + L.Why(ex)); return; }
            OpenPath(path);
        }

        // ------------------------------------------------------------------ page hooks

        protected override void OnPageHidden()
        {
            _updateTimer.Stop(); StopTestColor();
            // a hotkey box that kept the focus as its page went (a hidden control may keep it)
            // holds the window's hotkeys back no more
            MainForm mf = Main;
            if (mf != null) mf.Watch.HoldHotkeys(false);
        }

        public override void WindowHidden() { base.WindowHidden(); StopTestColor(); }

        /// <summary>The cards are laid out by which of their rows are shown, and inside a hidden page every row reads as not shown: a layout that ran while the page was away is put right when it shows.</summary>
        protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); if (Visible && _sections != null && _host != null) LayoutSections(); }

        protected override void OnPageShown()
        {
            SyncZoneRows();
            if (_tab != TabGeneral) SelectTab(TabGeneral);   // the page always opens on General
            RefreshInstallation();
            if (Installer.RunningInstalled) { _updateTimer.Start(); CheckForUpdate(); }   // at once too, off the UI thread
            RefreshProfiles();
            RefreshFromSettings();
            RefreshDeviceReport();
            ShowHotkeyNote();   // what the start could not register too
            LayoutSections();
        }

        public override void SlowTick() { RefreshDiagnostics(); RefreshHardware(); }
        public override void OnDeviceStatusChanged() { SyncZoneRows(); if (IsPageVisible) RefreshDeviceReport(); }

        /// <summary>
        /// The rows of a zone exist only while the zone is there (e.g. the reference machine's bar and logo,
        /// with their controller): its three color-correction sliders, and the raw console's devices. A
        /// controller may show up after the start (boot), so this runs again whenever the device status changes.
        /// </summary>
        void SyncZoneRows()
        {
            SyncRawDevices();
            List<ZoneInfo> there = App.Loop.Zones.FindAll(z => App.ZonePresent(z.Id) && DevicePackages.FixedColor(z) == null);   // (a light with a color of its own has none to correct)
            string shown = string.Join("|", there.ConvertAll(z => z.Id).ToArray());
            if (shown == _zoneRowsShown) return;
            _zoneRowsShown = shown;
            ZoneInfo was = GainZone;
            _gainZones = there;
            _gainZone.Items = there.ConvertAll(z => ZoneText.Label(z)).ToArray();
            _gainZone.SetSelectedIndexSilent(there.Count == 0 ? -1 : Math.Max(0, was == null ? 0 : there.FindIndex(z => z.Id == was.Id)));
            _gainRow.Visible = there.Count > 1;   // (one zone: nothing to choose)
            foreach (SliderControl g in _gains) g.Visible = there.Count > 0;
            ShowGains();
            LayoutSections();
        }
        /// <summary>The one way the profile list follows a change of the profile: MainForm calls it on every page. The page subscribed to App.ProfileChanged as well, and every change listed the profile folder and built the list twice.</summary>
        public override void OnProfileChanged() { RefreshProfiles(); }

        // ------------------------------------------------------------------ layout

        public override void Relayout()
        {
            foreach (Section s in _sections) s.Card.Padding = Theme.PD(14);
            _diag.Font = Theme.Mono(12);
            RelayoutDevelopers();
            _language.Size = Theme.SZ(300, 30); _powerOn.Size = Theme.SZ(300, 30); _keyLegends.Size = Theme.SZ(300, 30);
            // the other boxes of labelled rows: they kept the size of the scale they were made at
            _motion.Size = Theme.SZ(200, 30);
            if (_testColor != null) { _testColor.Size = Theme.SZ(300, 30); _gainZone.Size = Theme.SZ(300, 30); }
            // (the labelled rows take their controls' new heights as the cards are laid out: LabelledRow.Refit)
            foreach (HotkeyBox hb in _hotkeys) if (hb != null) hb.Size = Theme.SZ(200, 28);
            RelayoutHardware();
            _navPanel.Width = Theme.S(210);
            LayoutNav();
            LayoutSections();
            base.Relayout();
        }

        void LayoutSections()
        {
            int pad = Theme.S(24), gap = Theme.S(14);
            int w = Math.Min(_host.ContentWidth - pad * 2, Theme.S(900));
            if (w < 200) return;
            int x = Math.Max(pad, (_host.ContentWidth - w) / 2);   // centred column, like the device pages
            int y = pad;
            foreach (Section s in _sections)
            {
                bool shown = s.Tab == _tab && (!s.OfLights || HasLights) && (s != _correction || _gainZones.Count > 0);   // (no zone whose color could be corrected)
                if (s.Card.Visible != shown) s.Card.Visible = shown;
                if (!shown) continue;
                s.Layout(x, y, w);
                y = s.Card.Bottom + gap;
            }
            _host.Content.Height = y + pad - gap;
            _host.UpdateScroll();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { try { _updateTimer.Dispose(); } catch { } }
            base.Dispose(disposing);
        }
    }

    /// <summary>Editor of one per-app rule: exe name (with a picker of the running windows) + profile.</summary>
    static class RuleDialog
    {
        /// <summary>
        /// The dialog: process = the program it opens with; profile = in, the profile it opens on (null: the active one -
        /// a rule being changed opens on its own), out, the one chosen. false when cancelled.
        /// </summary>
        public static bool Show(Control owner, RgbAppContext app, string process, out string proc, ref string profile)
        {
            string opensOn = profile;
            proc = null; profile = null;
            using (var f = new DialogPanel())
            {
                f.Title = L.T("Per-app rule");
                int pad = Theme.S(20), w = Theme.S(440);
                var l1 = new DarkLabel(); l1.Text = L.T("Program (exe file name, e.g. cs2.exe)"); l1.Dim = true; l1.Location = new Point(pad, pad); f.Controls.Add(l1);
                var tb = new DarkTextBox(); tb.SetBounds(pad, l1.Bottom + Theme.S(4), w - pad * 2, Theme.S(28)); tb.Text = process ?? ""; f.Controls.Add(tb);
                var pick = new DropDown(); pick.Size = new Size(w - pad * 2, Theme.S(30)); pick.Placeholder = L.T("…or pick a running program");
                var names = RunningPrograms();
                pick.Items = names.ToArray();
                pick.SelectedIndexChanged += delegate { if (pick.SelectedIndex >= 0) tb.Text = names[pick.SelectedIndex]; };
                pick.Location = new Point(pad, tb.Bottom + Theme.S(6)); f.Controls.Add(pick);
                var l2 = new DarkLabel(); l2.Text = L.T("Profile"); l2.Dim = true; l2.Location = new Point(pad, pick.Bottom + Theme.S(12)); f.Controls.Add(l2);
                var dd = new DropDown(); dd.Size = new Size(w - pad * 2, Theme.S(32));
                List<string> profiles = app.Store.ListProfiles();
                dd.Items = profiles.ToArray();
                int cur = opensOn != null ? profiles.FindIndex(delegate(string n) { return string.Equals(n, opensOn, StringComparison.OrdinalIgnoreCase); }) : -1;
                if (cur < 0) cur = profiles.IndexOf(app.CurrentProfileName);   // (a rule's profile that is gone: the active one, as for a new rule)
                dd.SetSelectedIndexSilent(cur >= 0 ? cur : 0);
                dd.Location = new Point(pad, l2.Bottom + Theme.S(4)); f.Controls.Add(dd);
                var ok = new DarkButton(L.T("Save")); ok.Primary = true;
                var cancel = new DarkButton(L.T("Cancel"));
                int y = dd.Bottom + Theme.S(18);
                cancel.Location = new Point(w - pad - cancel.Width, y);
                ok.Location = new Point(cancel.Left - Theme.S(8) - ok.Width, y);
                f.Controls.Add(ok); f.Controls.Add(cancel);   // as they stand, left to right: the tab order
                f.Size = new Size(w, y + ok.Height + pad);
                f.OkButton = ok;
                ok.Click += delegate
                {
                    if (tb.Text.Trim().Length == 0 || dd.SelectedIndex < 0) return;
                    f.DialogResult = DialogResult.OK; f.Close();
                };
                cancel.Click += delegate { f.DialogResult = DialogResult.Cancel; f.Close(); };
                Explain.Set(tb, L.T("Program"), L.T("The program's file name, for example cs2.exe."));
                Explain.Set(pick, L.T("Pick a running program"), L.T("The programs with a window open now."));
                Explain.Set(dd, L.T("Profile"), L.T("The lighting profile to use while that program is in front."));
                f.FirstFocus = tb;   // it opens in the program box (Enter there saves), as a prompt does
                f.Shown += delegate { tb.SelectAll(); };
                DialogResult r = ModalHost.Run(owner, f);
                if (r != DialogResult.OK) return false;
                proc = tb.Text.Trim(); profile = profiles[dd.SelectedIndex];
                return true;
            }
        }

        /// <summary>
        /// Exe names of the programs that own a visible top-level window (ours excluded), sorted.
        /// Named as the program in front is named for the rules (ForegroundWatcher.ProgramsWithWindows):
        /// a Microsoft Store app by its own program. The processes' main windows were asked, and a Store app's window is the
        /// child of ApplicationFrameHost.exe's frame: the list offered ApplicationFrameHost.exe for every Store app, and a
        /// rule picked by that name never held for an app the watcher tells by its own program.
        /// </summary>
        internal static List<string> RunningPrograms()
        {
            string own = "";
            try { own = Path.GetFileName(RgbAppContext.ExePath); } catch { }
            var list = new List<string>();
            foreach (string exe in ForegroundWatcher.ProgramsWithWindows())
                if (!string.Equals(exe, own, StringComparison.OrdinalIgnoreCase)) list.Add(exe);
            list.Sort(StringComparer.OrdinalIgnoreCase);
            return list;
        }
    }

    /// <summary>Editor of one schedule entry: time, days, action and its value. Returns a new entry or null.</summary>
    static class ScheduleDialog
    {
        static readonly string[] Actions = { ScheduleEntry.ActionProfile, ScheduleEntry.ActionBrightness, ScheduleEntry.ActionLightsOff, ScheduleEntry.ActionLightsOn };

        /// <summary>
        /// The hour (max 23) or minute (max 59) box of the dialog: it shows the time as the list writes it, two digits
        /// ("07 : 05"; it showed "22 : 0"). The loop self-test reads the text of the boxes it makes.
        /// </summary>
        static NumberBox TimeBox(int max, int value)
        {
            var b = new NumberBox(); b.Minimum = 0; b.Maximum = max; b.Decimals = 0; b.IntegerDigits = 2; b.Size = Theme.SZ(64, 28);
            b.SetValueSilent(value);
            return b;
        }

        public static ScheduleEntry Show(Control owner, RgbAppContext app, ScheduleEntry existing)
        {
            using (var f = new DialogPanel())
            {
                f.Title = L.T("Timed action");
                int pad = Theme.S(20), w = Theme.S(460), gap = Theme.S(8);
                // a new entry starts at 22:00 (the settings keep only entries whose time is one: AppStore.SanitizeSettings)
                int hour, minute;
                if (existing == null || !ScheduleEntry.TryParseTime(existing.Time, out hour, out minute)) { hour = 22; minute = 0; }
                var lt = new DarkLabel(); lt.Text = L.T("Time"); lt.Dim = true; lt.Location = new Point(pad, pad + Theme.S(4)); f.Controls.Add(lt);
                NumberBox nh = TimeBox(23, hour); nh.Location = new Point(lt.Right + gap, pad); f.Controls.Add(nh);
                var colon = new DarkLabel(); colon.Text = ":"; colon.Location = new Point(nh.Right + Theme.S(4), pad + Theme.S(4)); f.Controls.Add(colon);
                NumberBox nm = TimeBox(59, minute); nm.Location = new Point(colon.Right + Theme.S(4), pad); f.Controls.Add(nm);
                // days
                var ld = new DarkLabel(); ld.Text = L.T("Days"); ld.Dim = true; ld.Location = new Point(pad, nh.Bottom + Theme.S(12)); f.Controls.Add(ld);
                string[] dayNames = { L.T("Mon"), L.T("Tue"), L.T("Wed"), L.T("Thu"), L.T("Fri"), L.T("Sat"), L.T("Sun") };
                var days = new DarkButton[7];
                int days0 = existing != null ? existing.Days : 127;
                int dx = pad;
                for (int i = 0; i < 7; i++)
                {
                    int bit = i;
                    var b = new DarkButton(dayNames[i]); b.Small = true; b.Size = Theme.SZ(52, 26);
                    b.Primary = (days0 & (1 << bit)) != 0;
                    b.Location = new Point(dx, ld.Bottom + Theme.S(4));
                    b.Click += delegate { b.Primary = !b.Primary; };
                    f.Controls.Add(b); days[i] = b;
                    dx += b.Width + Theme.S(4);
                }
                // action
                var la = new DarkLabel(); la.Text = L.T("Action"); la.Dim = true; la.Location = new Point(pad, days[0].Bottom + Theme.S(12)); f.Controls.Add(la);
                var act = new DropDown(); act.Size = new Size(w - pad * 2, Theme.S(32));
                act.Items = new string[] { L.T("Apply a profile"), L.T("Set the brightness"), L.T("Lights off"), L.T("Lights on") };
                int ai = existing != null ? Array.IndexOf(Actions, existing.Action) : 1; if (ai < 0) ai = 1;
                act.SetSelectedIndexSilent(ai);
                act.Location = new Point(pad, la.Bottom + Theme.S(4)); f.Controls.Add(act);
                var lv = new DarkLabel(); lv.Text = L.T("Value"); lv.Dim = true; lv.Location = new Point(pad, act.Bottom + Theme.S(12)); f.Controls.Add(lv);
                var prof = new DropDown(); prof.Size = new Size(w - pad * 2, Theme.S(32));
                List<string> profiles = app.Store.ListProfiles();
                prof.Items = profiles.ToArray();
                // the entry's profile found as the app runs it (ProfileExists: case aside) - "fire" for Fire
                // was not found -, and one that does not exist (deleted) selects nothing: the box shows its name, and Save asks
                // for a profile. The first of the list was selected, and Save turned the entry to it without a word.
                string want = existing != null && existing.Action == ScheduleEntry.ActionProfile ? (existing.Value ?? "") : app.CurrentProfileName;
                int pi = profiles.FindIndex(delegate(string x) { return string.Equals(x, (want ?? "").Trim(), StringComparison.OrdinalIgnoreCase); });
                if (pi < 0 && existing != null && existing.Action == ScheduleEntry.ActionProfile && !string.IsNullOrEmpty(existing.Value))
                {
                    prof.SetSelectedIndexSilent(-1);
                    prof.Placeholder = L.F("{0} (no such profile)", existing.Value);
                }
                else prof.SetSelectedIndexSilent(pi >= 0 ? pi : 0);
                prof.Location = new Point(pad, lv.Bottom + Theme.S(4)); f.Controls.Add(prof);
                var bright = new SliderControl(); bright.Minimum = 0; bright.Maximum = 100; bright.Step = 1; bright.Unit = "%"; bright.Size = new Size(w - pad * 2, Theme.S(28));
                // a failed TryParse sets its out value to 0: an entry that applies a profile opened with the brightness at 0, not 30
                double bv = 30, parsed; if (existing != null && double.TryParse(existing.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed)) bv = parsed;
                bright.SetValueSilent(bv); bright.Location = new Point(pad, lv.Bottom + Theme.S(4)); f.Controls.Add(bright);
                Action sync = delegate
                {
                    int a = act.SelectedIndex;
                    prof.Visible = a == 0; bright.Visible = a == 1; lv.Visible = a <= 1;
                };
                act.SelectedIndexChanged += delegate { sync(); };
                sync();
                var ok = new DarkButton(L.T("Save")); ok.Primary = true;
                var cancel = new DarkButton(L.T("Cancel"));
                int y = prof.Bottom + Theme.S(18);
                cancel.Location = new Point(w - pad - cancel.Width, y);
                ok.Location = new Point(cancel.Left - Theme.S(8) - ok.Width, y);
                f.Controls.Add(ok); f.Controls.Add(cancel);   // as they stand, left to right: the tab order
                f.Size = new Size(w, y + ok.Height + pad);
                f.OkButton = ok;
                Explain.Set(nh, L.T("Time"), L.T("The hour (0–23) and the minute at which the action runs."));
                Explain.Set(nm, L.T("Time"), L.T("The hour (0–23) and the minute at which the action runs."));
                Explain.Set(act, L.T("Action"), L.T("What happens at that time."));
                Explain.Set(prof, L.T("Profile"), L.T("The profile to apply at that time."));
                Explain.Set(bright, L.T("Brightness"), L.T("The brightness to set at that time (0 = off, 100 = full)."));
                Explain.Set(f, L.T("Timed action"), L.T("On the chosen days, at the chosen time, the app does the chosen thing."));
                ScheduleEntry result = null;
                ok.Click += delegate
                {
                    int mask = 0;
                    for (int i = 0; i < 7; i++) if (days[i].Primary) mask |= 1 << i;
                    if (mask == 0) { Dialogs.Message(f, L.T("Timed action"), L.T("Pick at least one day.")); return; }
                    if (act.SelectedIndex == 0 && prof.SelectedIndex < 0) { Dialogs.Message(f, L.T("Timed action"), L.T("Choose the profile to apply.")); return; }   // (its profile is gone)
                    result = new ScheduleEntry();
                    result.Time = ((int)nh.Value).ToString("00", CultureInfo.InvariantCulture) + ":" + ((int)nm.Value).ToString("00", CultureInfo.InvariantCulture);
                    result.Days = mask;
                    result.Action = Actions[Math.Max(0, act.SelectedIndex)];
                    result.Value = act.SelectedIndex == 0 ? (prof.SelectedIndex >= 0 && profiles.Count > 0 ? profiles[prof.SelectedIndex] : "") : (act.SelectedIndex == 1 ? ((int)bright.Value).ToString(CultureInfo.InvariantCulture) : "");
                    f.DialogResult = DialogResult.OK; f.Close();
                };
                cancel.Click += delegate { f.DialogResult = DialogResult.Cancel; f.Close(); };
                DialogResult r = ModalHost.Run(owner, f);
                return r == DialogResult.OK ? result : null;
            }
        }
    }
}
