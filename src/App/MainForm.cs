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
using RgbManagerForMsiLaptops.Core;
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// Application shell: header (Home · Settings icons, the "?" button of the explain mode, title, brightness sun +
    /// main slider), page host with a device banner, tray integration, preview timer, DPI / device-change / session
    /// messages. UI thread only; the events of other threads (the device watch, the render loop, the app context's
    /// timers) are marshalled with BeginInvoke.
    /// </summary>
    public class MainForm : Form, IDialogPageHost
    {

        readonly SystemWatch _watch;          // what Windows tells the app: sleep, the lock screen, devices, keys, hotkeys, the session's end
        CommandServer _commands;

        readonly RgbAppContext _app;
        TrayIcon _tray;
        bool _exiting, _setupMode, _shutdownDone, _syncing, _bannerShown;
        string _bannerRights;         // the strip's button offers administrator rights: why a device needs them, null = none does
        bool _bannerSetup;            // the strip's button opens the welcome again: the setup is not finished
        bool _bannerRestart;          // the strip's button restarts the app (a new controller) instead of retrying
        string _newControllers;       // …and says which: null = none came after the start
        StoreNotice _bannerNotice;    // the store's notice the strip shows (its button: Details), null when it shows none
        StopMode _stopMode = StopMode.KeepRunning;

        // header
        readonly Panel _header;
        readonly DarkLabel _title;
        readonly IconButton _navHome, _navSettings, _help;
        readonly SunIcon _sun;
        readonly SliderControl _master;

        // page host + banner
        readonly Panel _pageHost;
        readonly Panel _banner;
        readonly DarkLabel _bannerText;
        readonly DarkButton _bannerRetry;

        // pages
        readonly HomePage _home;
        readonly SetupPage _setup;
        WelcomePage _welcome;      // made when it is first shown: a first start, Settings › Hardware
        bool _welcomeOpen;         // the first start's welcome stands in front of the app: the house leads back to it
        SettingsPage _settings;
        readonly Dictionary<string, DevicePage> _device = new Dictionary<string, DevicePage>(StringComparer.Ordinal);   // zone id → its page (built on first use or while idle)
        PageBase _current;
        Control IDialogPageHost.DialogArea { get { return _pageHost; } }   // a dialog is a page in the middle area (ModalHost)
        Control IDialogPageHost.CurrentPage { get { return _current; } }

        readonly Timer _previewTimer;
        readonly Timer _previewCatchUp;       // one-shot: shows a preview frame the Preview FPS throttle left out when no regular repaint followed it
        int _slowCounter;
        double _masterCommitted;                                                                 // main brightness before the current slider move: a release that ends there commits nothing
        bool _masterMoving;                                                                      // the slider's ValueChanged is setting the app's value: SyncBrightness keeps _masterCommitted
        readonly Timer _masterHold;                                                              // one-shot: a release of the main slider is taken a double-click's time later (OnMasterCommitted)

        public MainForm(RgbAppContext app)
        {
            _app = app;
            _app.UiInvoke = delegate(Action a) { UiUtil.Invoke(this, a); };
            _app.ShowRequested += delegate { UiUtil.Invoke(this, RestoreFromTray); };
            // "rmfml stop" and "restart" end the app with a window as the tray's Exit
            // does - after the command has had its answer: only the one without a window (HeadlessApp) heard them, and the
            // other said "The app cannot be stopped from here"
            _app.ExitRequested += delegate { Ui.Application.Post(OnTrayExit); };
            _watch = SystemWatch.Of(app);
            _watch.BeforeSave = CaptureWindowSettings;
            // (Windows ends the process itself once it is answered; Linux waits for it)
            _watch.SessionEnds = delegate(StopMode mode) { _stopMode = mode; ShutdownCore(); if (OperatingSystem.IsLinux()) Application.Exit(); };
            _watch.CloseAsked = ExitApplication;
            _watch.DevicesChanged = CheckNewControllers;
            // (ApplyLook - but the welcome shows the prints one after the other, and takes the settings' as it is left)
            _app.SettingsChanged += delegate { UiUtil.Invoke(this, delegate { if (!_welcomeOpen) ApplyLook(this, _app.Settings); if (_settings != null) _settings.RefreshFromSettings(); }); };

            Theme.Scale = Application.Platform.Scale;   // the scale of the screen it opens on, once it is there (OnLoad)
            ApplyLook(this, _app.Settings);   // before any keyboard view is made
            UiUtil.Log = _app.Store.Log;   // a view's broken drawing or failed layout goes to log.txt - and a failed call of UiUtil.Invoke
            Text = DevRun.Title(Installer.AppName);   // "(dev)" after it in a development run
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Font = Theme.Body;
            KeyPreview = true;

            AppSettings s = _app.Settings;
            // the one floor of the window size: the settings are held to it (AppStore.SanitizeSettings)
            MinimumSize = Theme.SZ(AppSettings.MinWindowWidth, AppSettings.MinWindowHeight);
            ClientSize = new Size(Theme.S(s.WindowWidth), Theme.S(s.WindowHeight));
            TakesFocus = !UiTest.Window;
            if (UiTest.Enabled && UiTest.Width > 0 && UiTest.Height > 0) ClientSize = new Size(Theme.S(UiTest.Width), Theme.S(UiTest.Height));   // --ui-size

            // ---- header (top): [Home] [Settings]  title ...... (?) ...... (sun) main brightness ----
            _header = new Panel(); _header.BackColor = Theme.Panel; _header.Height = Theme.S(56); _header.Dock = DockStyle.Top;
            _navHome = MakeNav(ButtonGlyph.Home, L.T("Home"), delegate { Navigate(_welcomeOpen ? _welcome : _setupMode ? (PageBase)_setup : _home); });
            // the zones are whatever this laptop's packages give - "the keyboard and - where the model
            // has them - the light bar and the lid logo" were the reference machine's; the start page names them itself
            Explain.Set(_navHome, L.T("Home"), L.T("The start page with every lighting zone."));
            _navSettings = MakeNav(ButtonGlyph.Gear, L.T("Settings"), delegate { Navigate(SettingsPageLazy()); });
            Explain.Set(_navSettings, L.T("Settings"), L.T("The app's settings."));
            // the question mark in the middle: the explain mode (Explain) — hover or click anything to read what it does
            _help = MakeNav(ButtonGlyph.Help, L.T("What does this do? (explain mode)"), delegate { Explain.Toggle(this, _help); });
            Explain.SetToggle(_help);
            _help.Flat = false;   // the bordered square of the effect list close button: one design for every such button
            UiUtil.SetHoverBox(_help, _help.HelpText);   // the one button that says what it is by itself: where everything else is explained
            Explain.Set(_help, L.T("Explain mode"), L.T("Point at anything to see what it does. Esc leaves."));
            _title = new DarkLabel(); _title.Text = DevRun.Title(Installer.AppName); _title.Bold = true; _title.FontPx = 18; _header.Controls.Add(_title);
            _sun = new SunIcon();
            _sun.TabStop = false;
            _sun.HelpText = L.T("Brightness — click: lights off / on, hold: follow the screen");
            Explain.Set(_sun, L.T("Lights off / on"), L.T("Click: lights off and on. Hold: the main brightness follows the laptop's screen."));
            _sun.Level = _app.MasterBrightness;
            _sun.Toggled += delegate { ToggleLights(); };
            _sun.Held += delegate { _app.SetScreenFollow(!_app.Settings.MasterFollowsScreen); };
            _header.Controls.Add(_sun);
            _master = new SliderControl(); _master.Size = Theme.SZ(190, 28); _master.Minimum = 0; _master.Maximum = 100; _master.Step = 1; _master.Unit = "%"; _master.DefaultValue = 100;
            _master.HelpText = L.T("Main brightness (0 = all lights off)");
            Explain.Set(_master, L.T("Main brightness"), L.T("The brightness of every zone that follows it. 0 = off."));
            _master.SetValueSilent(_app.MasterBrightness * 100);
            _masterCommitted = _app.MasterBrightness;
            _master.ValueChanged += delegate
            {
                if (_syncing) return;
                _sun.Level = _master.Value / 100.0;
                _masterMoving = true;   // the app's echo of this live value is not the value the move started from (SyncBrightness)
                try { _app.SetMasterBrightness(_master.Value / 100.0, false); }
                finally { _masterMoving = false; }
            };
            // a release is taken once a double-click's time has passed without another: the first
            // click of the double-click reset on the track moves the value, and its release would be a change of its own - a
            // "brightness lowered" for the triggers and a profile write, then "raised" for the reset. A release within that
            // time starts the wait again, so the double-click's reset is the one value committed. (The question about a zone
            // with a brightness of its own that this wait was made for is gone: a zone that follows takes the
            // main brightness as it is.)
            _masterHold = new Timer(); _masterHold.Interval = Math.Max(1, Application.DoubleClickTime);
            _masterHold.Tick += delegate { _masterHold.Stop(); OnMasterCommitted(); };
            _master.ValueCommitted += delegate { if (_syncing) return; _masterHold.Stop(); _masterHold.Start(); };
            _header.Controls.Add(_master);
            Controls.Add(_header);

            // ---- page host ----
            _pageHost = new Panel(); _pageHost.BackColor = Theme.Bg; _pageHost.Dock = DockStyle.Fill;
            Controls.Add(_pageHost);
            _pageHost.BringToFront();

            _banner = new Panel(); _banner.BackColor = Theme.AccentDim; _banner.Height = Theme.S(36); _banner.Dock = DockStyle.Top; _banner.Visible = false;
            _bannerText = new DarkLabel(); _bannerText.AutoSize = false; _bannerText.Text = ""; _banner.Controls.Add(_bannerText);
            _bannerRetry = new DarkButton(L.T("Retry")); _bannerRetry.Small = true; _bannerRetry.AutoSizeToText = true;
            _bannerRetry.Click += delegate
            {
                if (_bannerSetup) { OpenWelcome(); return; }
                if (_bannerRights != null) { OfferAdministratorMode(this, _bannerRights); return; }
                if (_bannerRestart) { RestartApplication(); return; }   // the strip offers a restart for a controller plugged in after the start
                StoreNotice n = _bannerNotice;
                if (n != null)
                {
                    // the data folder: what happened, why and where the file as it was is kept; read, it goes
                    Dialogs.Message(this, L.T("Data"), StoreNoticeText.Long(n, _app.Store.DataDir));
                    _app.Store.Dismiss(n);
                    UpdateBanner();
                    return;
                }
                _app.ScheduleRescan(true); UpdateDeviceStatus();   // the strip's explanation: "...sends the lighting to them once more"
            };
            Explain.Set(_banner, L.T("Device warning"), L.T("Something about the lights needs you: the text says what, the button does it."));
            _banner.Controls.Add(_bannerRetry);
            // A hidden docked strip keeps its old bounds (visible controls alone are laid out): it gets its real
            // width when it is shown, long after the window's own resize - without this the strip came up with the
            // Retry button at the left and no room for the text (seen in pictures of it).
            _banner.Resize += delegate { LayoutBanner(); };
            _pageHost.Controls.Add(_banner);

            _home = new HomePage(_app);
            _home.DeviceSelected += delegate(string zoneId) { DevicePage dp = DevicePageFor(zoneId); if (dp != null) Navigate(dp); };
            _setup = new SetupPage(_app);
            _setup.Continued += delegate { _setupMode = false; UpdateBanner(); Navigate(_home); };
            AddPage(_home); AddPage(_setup);

            // ---- timers ----
            // The live views repaint in step with the render loop (RenderLoop.PreviewPublished → OnLoopPreview).
            // This timer is only the housekeeping tick (preview on / off with the window, the pages' slow tick) and the
            // fallback that repaints when the loop has published nothing for a while. A timer cannot pace a 60 fps
            // view: Windows' timers tick every 15.6 or 31.2 ms whatever interval is set, which drew a front that moves one
            // LED per frame two LEDs at a time.
            _previewTimer = new Timer();
            _previewTimer.Interval = HousekeepingMs;
            _previewTimer.Tick += delegate { PreviewTick(); };
            _previewCatchUp = new Timer();
            _previewCatchUp.Tick += delegate
            {
                _previewCatchUp.Stop();
                if (_exiting || !PreviewActive || _current == null) return;
                ShowPreviewNow(_previewClock.Elapsed.TotalSeconds);
            };
            _app.Loop.PreviewPublished += OnLoopPreview;

            // ---- wiring ----
            _app.ProfileChanged += OnProfileChanged;
            _app.BrightnessChanged += OnBrightnessChanged;
            _app.DesignChanged += OnDesignChanged;
            _app.DevicesChanged += OnDevicesChanged;
            _app.Store.NoticeChanged += OnStoreNotice;   // a file the store could not save or read: the strip
            SyncBrightness();   // the slider as the settings have it from the start: not movable while it follows the screen

            _tray = new TrayIcon(_app);
            _tray.OpenRequested += RestoreFromTray;
            _tray.ExitRequested += OnTrayExit;
            _tray.ProfileRequested += OnTrayProfile;

            LayoutHeader(); LayoutBanner();

            // setup gate: first run, or the first zone's controller (the keyboard's on a laptop that has one) missing
            // at start-up. The others are optional: a laptop without the reference machine's bar + logo
            // controller is its keyboard's alone, not a laptop with something missing. The app context has scanned the
            // interfaces already (recognition)
            bool kb = _app.FirstZoneFoundAtStart;
            // …and a controller that wants the user's word: new on this laptop, its package gone, several fitting
            _setupMode = !UiTest.Enabled && (!s.SetupDone || !kb || _app.NeedsAsking);
            UpdateBanner();
            // the first start is the welcome's, and so is the start it asked for to use a package chosen in it
            _welcomeOpen = !UiTest.Enabled && (!s.SetupDone || s.WelcomeGoesOn);
            Navigate(_welcomeOpen ? WelcomePageLazy() : _setupMode ? (PageBase)_setup : _home);
            UpdateDeviceStatus();
            // the housekeeping tick runs while the window is shown alone (OnVisibleChanged starts and
            // stops it): it ran from here on, five times a second in the tray too, where it only told the loop "no preview".
            // Until the window shows, the loop renders no preview (a tray start never shows it)
            _app.Loop.SetPreviewEnabled(false);
        }

        // ------------------------------------------------------------------ construction helpers

        IconButton MakeNav(ButtonGlyph glyph, string helpText, EventHandler onClick)
        {
            var b = new IconButton(glyph, helpText);
            b.LogicalSize = 38;
            b.GlyphFraction = 0.55;
            b.TabStop = false;   // no focus ring on the navigation after a dialog returns focus to the form
            b.Click += onClick;
            _header.Controls.Add(b);
            return b;
        }

        void AddPage(PageBase p)
        {
            p.Visible = false;
            p.Dock = DockStyle.Fill;
            _pageHost.Controls.Add(p);
            // The warning strip is docked FIRST, i.e. it is the last in the order: docking begins at the back (Control.OnLayout), and a
            // Fill page docked before the strip got the whole area - its top lay under the strip whenever the strip
            // showed (found while the page transitions were built). Docked first, the strip takes its room
            // and every page, dialog page and transition layer gets what is below it. The new page is put directly
            // in front of the strip and the strip itself is left alone: a visible window whose place in the order
            // changes is erased on the screen at once, and the strip's text flickered when a page was built.
            ControlCollection cc = _pageHost.Controls;
            if (cc.Count >= 2 && cc.GetChildIndex(_banner) == cc.Count - 2) cc.SetChildIndex(p, cc.Count - 2);
            else { p.SendToBack(); _banner.SendToBack(); }
        }

        /// <summary>
        /// The page of a zone of the loop (built the first time it is asked for), null for a zone the loop does not have.
        /// The UI tour asks for its pages by zone id too (ZoneIds): the overload by the enum of the
        /// three standard zones went with that enum.
        /// </summary>
        DevicePage DevicePageFor(string zoneId)
        {
            DevicePage page;
            if (!_device.TryGetValue(zoneId, out page))
            {
                ZoneInfo zone = ZoneInfo.Current(zoneId);
                if (zone == null) return null;
                var sw = System.Diagnostics.Stopwatch.StartNew();
                page = new DevicePage(_app, zone); _device[zoneId] = page; AddPage(page);
                if (UiTest.Enabled) _app.Store.Log("UI shots: page for " + zoneId + " built in " + sw.Elapsed.TotalMilliseconds.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " ms");
            }
            return page;
        }

        // ------------------------------------------------------------------ what Windows tells the app, the command pipe

        /// <summary>What Windows tells the app; the settings apply their hotkeys there and say when the rules changed.</summary>
        internal SystemWatch Watch { get { return _watch; } }

        /// <summary>
        /// What the settings say about the window itself: how fast it moves, and what the keys of its keyboard pictures
        /// print, the hidden pages' too (a picture drawn in the legends before is drawn anew as it lays out: KeyboardView.
        /// ReloadArt). The one way for the start, the Settings page and the terminal, which wrote the two down and changed nothing.
        /// </summary>
        internal static void ApplyLook(Form window, AppSettings s)
        {
            Motion.Configure(s.UiMotion);
            string print = s.KeyLegends ?? KeyLayouts.Print;
            if (KeyLabels.LegendSource == print) return;
            KeyLabels.LegendSource = print;
            if (window != null) SettingsPage.ReloadKeyboards(window);
        }

        /// <summary>
        /// The command pipe as Settings › General's "Accept commands" says: started when it is on, and
        /// stopped at once when it is switched off - the switch only saved the setting, and the pipe went on taking commands
        /// from other programs until the app was restarted, the app possibly running with administrator rights. Called at the
        /// start and by the switch; nothing in the shots instance (nothing global there).
        /// </summary>
        public void SyncCommandServer()
        {
            if (UiTest.Enabled) return;
            _commands = CommandServerFor(_commands, _app.Settings.CommandServer && !_exiting, delegate
            {
                return new CommandServer(delegate(string line)
                {
                    string reply = null;
                    // the pipe is let go after the app has shut down (ShutdownCore): a command
                    // that comes meanwhile changes nothing of an app that is leaving
                    try { Invoke((Action)delegate { reply = _exiting ? "ERR the app is closing" : _app.RunCommand(line); }); }
                    catch (Exception ex) { reply = "ERR " + ex.Message; }
                    return reply;
                }, delegate(string msg) { _app.Store.Log(msg); });
            });
        }

        /// <summary>The server to keep: none while it is not wanted (the running one let go), the running one while it is, else a new one, started. (Static: the loop self-test lets a server of its own go through it.)</summary>
        static CommandServer CommandServerFor(CommandServer running, bool wanted, Func<CommandServer> make)
        {
            if (!wanted)
            {
                if (running != null) { try { running.Dispose(); } catch { } }
                return null;
            }
            if (running != null) return running;
            CommandServer s = make();
            s.Start();
            return s;
        }

        WelcomePage WelcomePageLazy()
        {
            if (_welcome == null)
            {
                _welcome = new WelcomePage(_app);
                _welcome.Finished += WelcomeDone;
                AddPage(_welcome);
            }
            return _welcome;
        }

        /// <summary>Settings › Hardware: the welcome from its first screen; the house leaves it as any page.</summary>
        public void OpenWelcome()
        {
            WelcomePage w = WelcomePageLazy();
            w.Begin();
            Navigate(w);
        }

        /// <summary>Settings › Hardware and the setup page: the report of this laptop, and back to the page that asked for it; then: what is left to do there.</summary>
        public void OpenReport(PageBase from, Action then)
        {
            WelcomePage w = WelcomePageLazy();
            w.OpenReport(delegate { Navigate(from); if (then != null) then(); });
            Navigate(w);
        }

        /// <summary>The welcome is finished: the start page - or the setup page, where no controller answers or one has no package to light it with.</summary>
        void WelcomeDone()
        {
            _welcomeOpen = false;
            _setupMode = !_app.ZoneDevices().Exists(d => RgbAppContext.StatusOf(d) == DeviceStatus.Connected)
                         || _app.ControllersInZoneOrder().Exists(ch => ch.Package == null && ch.Candidates.Count > 0 && !ch.Unused);
            UpdateBanner();
            Navigate(_setupMode ? (PageBase)_setup : _home);
        }

        /// <summary>The window is closing for good: an exit or a restart that started the next copy.</summary>
        public bool Exiting { get { return _exiting; } }

        SettingsPage SettingsPageLazy()
        {
            if (_settings == null)
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                _settings = new SettingsPage(_app);
                AddPage(_settings);
                if (UiTest.Enabled) _app.Store.Log("UI shots: settings page built in " + sw.Elapsed.TotalMilliseconds.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " ms");
            }
            return _settings;
        }

        IEnumerable<PageBase> Pages()
        {
            yield return _home;
            yield return _setup;
            if (_welcome != null) yield return _welcome;
            if (_settings != null) yield return _settings;
            foreach (DevicePage p in _device.Values) yield return p;
        }

        const int HousekeepingMs = 200;

        /// <summary>Seconds between two repaints of the live views: the Preview FPS setting (the loop may publish faster while it streams).</summary>
        double PreviewPeriod()
        {
            int fps = _app.Settings.PreviewFps;
            if (fps < AppSettings.PreviewFpsMin) fps = AppSettings.PreviewFpsMin; if (fps > AppSettings.PreviewFpsMax) fps = AppSettings.PreviewFpsMax;
            return 1.0 / fps;
        }

        // ------------------------------------------------------------------ navigation

        /// <summary>
        /// The window may move to this page now: the open dialog pages have closed (with Cancel, the newest first; one with
        /// unfinished work may refuse), the setup lets it go and the page that shows has no edits to keep.
        /// </summary>
        bool MayGoTo(PageBase page)
        {
            if (ModalHost.IsModal(this)) { ModalHost.CancelAll(this); if (ModalHost.IsModal(this)) return false; }
            if (page == _current) return false;
            // while the setup stands in front of the start page, the settings open all the same: a laptop none of
            // whose controllers the app knows stays there, and its hardware information, the EC tool and the packages folder
            // are what its owner needs then. The whole window was the setup page until then, and the guides sent them to
            // a page that did not open. The house leads back to the setup (the start page has nothing to show yet)
            if ((_setupMode || _welcomeOpen) && page != _setup && page != _settings && page != _welcome) return false;
            return _current == null || UiTest.Enabled || _current.CanLeave();   // shots mode: no save prompts
        }

        void Navigate(PageBase page)
        {
            if (page == null) return;
            // an open dialog page leaves first, and the page may ask about unsaved edits: what they leave standing is the
            // picture the new page comes out of (ModalHost.Leaving)
            PageTransition tr;
            using (ModalHost.Leaving leaving = ModalHost.Leave(this))
            {
                if (!MayGoTo(page)) return;
                tr = leaving.Go();
            }
            bool fromDialog = tr != null;
            // The old page stays on screen as a picture while the new one is shown, filled and laid out underneath
            // it; then the one moves into the other (PageTransition). No transition: tr is null and the
            // pages change as they always did.
            PageBase old = _current;
            var navWatch = System.Diagnostics.Stopwatch.StartNew();
            LedViewBase heroFrom, heroTo;
            PageMove move = MoveBetween(old, page, out heroFrom, out heroTo);
            if (fromDialog && move == PageMove.Hero) { move = PageMove.Fade; heroFrom = heroTo = null; }   // the zone's view is not in the picture the window shows
            // The new page takes its place in front of the others while it is still hidden, and gets its window
            // (hidden as well); then the layer goes in front of everything, and only under it the old page is hidden
            // and the new one shown. A page shown or brought to the front where it can be SEEN has its panels erased
            // on the screen at once, long before it paints: that showed for a moment as empty boxes of the
            // new page in the picture of the old one (see PageTransition).
            // (a page that was never shown still has the size it was born with - a hidden control is not docked - and
            // stood for a moment as a 200 x 100 box over the warning strip: it gets the old page's place beforehand)
            if (old != null && page.Bounds != old.Bounds) page.Bounds = old.Bounds;
            page.BringToFront();
            _banner.SendToBack();   // docked first: the pages get the room below the strip (see AddPage)
            if (fromDialog) tr.Cover();   // (the pages change under the dialog page's picture, as under the old page's)
            else tr = old != null ? PageTransition.Begin(_pageHost, old) : null;
            double tBegin = navWatch.Elapsed.TotalMilliseconds;
            Rectangle heroRect = tr != null && heroFrom != null ? PageTransition.HeroRectIn(old, heroFrom) : Rectangle.Empty;
            if (_current != null) { _current.PageHidden(); _current.Visible = false; }
            double tHide = navWatch.Elapsed.TotalMilliseconds;
            _current = page;
            page.Visible = true;
            if (tr != null) tr.Cover();
            double tShow = navWatch.Elapsed.TotalMilliseconds;
            if (_welcome != null && (page == _welcome || old == _welcome)) UpdateBanner();   // (the strip that leads to the welcome)
            page.PageShown();
            page.UpdatePreview();
            UpdateNavMarkers();
            if (UiTest.Enabled) _app.Store.Log("UI shots: page " + page.GetType().Name + " shown and filled in " + navWatch.Elapsed.TotalMilliseconds.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " ms (old picture + layer " + tBegin.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + ", old page hidden " + (tHide - tBegin).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + ", new page visible " + (tShow - tHide).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + ", filled " + (navWatch.Elapsed.TotalMilliseconds - tShow).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + ")");
            Action flown = null;
            if (tr != null && move == PageMove.Hero)
            {
                // the zone's lights for the travelling picture, straight from the loop (see PageTransition.HeroLights)
                DevicePage zone = (page as DevicePage) ?? (old as DevicePage);
                long firstNo = -1, lastNo = -1;
                if (zone != null)
                {
                    string zoneId = zone.ZoneId;
                    tr.HeroLights = delegate
                    {
                        PreviewFrame f = _app.Loop.GetPreview(zoneId);
                        if (f == null) return null;
                        if (firstNo < 0) firstNo = f.FrameNo;
                        lastNo = f.FrameNo;
                        return f.Rgb;
                    };
                }
                // the first flights of a session leave a line in the log: how many frames, whether the lights played on -
                // what the window really did on THIS machine is otherwise only in the copied diagnostics (the last
                // transition's line, RgbAppContext.DiagnosticsText)
                string what = (old is DevicePage ? "zone page" : "start page") + " -> " + (page is DevicePage ? ((DevicePage)page).ZoneId : "start page");
                // (written by a pool thread: a file is not touched by the UI thread at the very moment the picture lands)
                if (_flightsLogged < 12) flown = delegate
                {
                    _flightsLogged++;
                    string line = "Flight (" + what + "): " + PageTransition.LastReport + "; the render loop published " + (lastNo - firstNo) + " frames meanwhile";
                    System.Threading.ThreadPool.QueueUserWorkItem(delegate { try { _app.Store.Log(line); } catch { } });
                };
            }
            if (tr != null) tr.Play(page, move, heroFrom, heroRect, heroTo, flown);
        }

        int _flightsLogged;

        /// <summary>The place of a page in the order the pages are thought of: setup, start page, the zones, the settings.</summary>
        int PageOrder(PageBase p)
        {
            if (p == _setup || p == _welcome) return 0;
            if (p == _home) return 1;
            var dp = p as DevicePage;
            if (dp != null) { string zid = dp.ZoneId; return 2 + Math.Max(0, _app.Loop.Zones.FindIndex(z => z.Id == zid)); }   // the zones in the loop's order
            return 1000;   // the settings and the rest come after every zone
        }

        /// <summary>
        /// How one page gives way to another. Between the start page and a zone's page the zone's live picture
        /// travels from the card to the page and back; everything else slides: a page
        /// further along comes in from the right over the old one, and on the way back the same page leaves to the
        /// right again and uncovers the one it had covered.
        /// </summary>
        PageMove MoveBetween(PageBase from, PageBase to, out LedViewBase heroFrom, out LedViewBase heroTo)
        {
            heroFrom = null; heroTo = null;
            var fromZone = from as DevicePage; var toZone = to as DevicePage;
            if (from == _home && toZone != null) { heroFrom = _home.ViewOf(toZone.ZoneId); heroTo = toZone.LiveView; }
            else if (fromZone != null && to == _home) { heroFrom = fromZone.LiveView; heroTo = _home.ViewOf(fromZone.ZoneId); }
            if (heroFrom != null && heroTo != null) return PageMove.Hero;
            heroFrom = null; heroTo = null;
            return PageOrder(to) >= PageOrder(from) ? PageMove.FromRight : PageMove.ToRight;
        }

        void UpdateNavMarkers()
        {
            bool home = _current == _home || _current == _setup || _current == _welcome;
            bool settings = _settings != null && _current == _settings;
            _navHome.Accent = home; _navHome.Marker = home;
            _navSettings.Accent = settings; _navSettings.Marker = settings;
        }

        // ------------------------------------------------------------------ header / status data

        void ToggleLights() { _app.ToggleLights(); }

        void SyncBrightness()
        {
            double v = _app.MasterBrightness;
            // the slider's own live changes come back here (BrightnessChanged) and must not move the
            // value its move started from: a release would then always end where it started and commit nothing; every
            // other change (a hotkey, the tray, a profile) is the new starting value
            if (!_masterMoving) _masterCommitted = v;
            _syncing = true;
            try
            {
                if (Math.Abs(_master.Value - v * 100) >= 0.5) _master.SetValueSilent(v * 100);
                _sun.Level = v;
                // while the main brightness follows the screen (Settings › General) the slider shows it and
                // cannot be moved; the sun still switches the lights off and on
                bool follows = _app.Settings.MasterFollowsScreen;
                _sun.Follows = follows;
                if (_master.Enabled == follows)
                {
                    _master.Enabled = !follows;
                    _master.HelpText = follows ? L.T("Follows the screen brightness (Settings › General)") : L.T("Main brightness (0 = all lights off)");
                }
            }
            finally { _syncing = false; }
        }

        /// <summary>
        /// The main slider was released (a double-click's time ago: _masterHold): the value is committed - the triggers'
        /// "brightness raised / lowered" and the profile. A zone that follows the main
        /// brightness takes it as it is, and its own brightness cannot be moved while it does (DevicePage.SyncBrightnessSlider):
        /// the question this asked until then about a zone with a brightness of its own below 100 % ("Apply the main value to
        /// it anyway?" - Yes, No, "Exclude this zone") had nothing left to ask about, and went with Dialogs.Choose, its only user.
        /// </summary>
        void OnMasterCommitted()
        {
            double v = _master.Value / 100.0;
            // a value that ends where it started commits nothing: a drag back to the start, and a
            // double-click reset on the track at 100 % (its first click moved the value, the reset brought it back). A
            // click on the knob commits nothing at all any more (SliderControl: the knob is taken where it is).
            if (Math.Abs(v - _masterCommitted) < 0.005) return;
            _masterCommitted = v;
            _masterCommits++;
            _app.SetMasterBrightness(v, true);
        }

        int _masterCommits;   // UI shots: the header slider's commits (TestMasterSlider counts them)

        /// <summary>
        /// UI shots: the main slider driven through its own mouse handlers (as the window calls them, a
        /// double-click too) - clicks on the knob, off its centre as well, commit nothing and change nothing; a double-click on
        /// the track at 100 % commits nothing (its first click moved the value, the reset brought it back); a double-click on
        /// the knob at 57 % commits once, the reset alone; a drag commits once. "WRONG" when a count or a value differs. The
        /// value is put back afterwards. The commits are counted: the question about a zone with a brightness of
        /// its own, which this counted until then, went.
        /// </summary>
        string TestMasterSlider()
        {
            double start = _app.MasterBrightness;
            var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            System.Reflection.MethodInfo down = typeof(Control).GetMethod("OnMouseDown", flags), move = typeof(Control).GetMethod("OnMouseMove", flags),
                                         up = typeof(Control).GetMethod("OnMouseUp", flags), dbl = typeof(Control).GetMethod("OnMouseDoubleClick", flags);
            System.Reflection.PropertyInfo thumb = typeof(SliderControl).GetProperty("ThumbX", flags);
            int y = _master.Height / 2;
            Func<int> knob = delegate { return (int)thumb.GetValue(_master, null); };
            Action<System.Reflection.MethodInfo, int, int> send = delegate(System.Reflection.MethodInfo m, int x, int clicks) { m.Invoke(_master, new object[] { new MouseEventArgs(MouseButtons.Left, clicks, x, y, 0) }); };
            Action<int> click = delegate(int x) { send(down, x, 1); send(up, x, 1); };
            // the window's order: down, up, the second down (two clicks), the double-click, the second up
            Action<int> doubleClick = delegate(int x) { send(down, x, 1); send(up, x, 1); send(down, x, 2); send(dbl, x, 2); send(up, x, 2); };
            Action settle = delegate
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                do { Application.DoEvents(); System.Threading.Thread.Sleep(10); }
                while (sw.ElapsedMilliseconds < 4000 && _masterHold.Enabled);
            };
            Action<double> setMaster = delegate(double v) { _app.SetMasterBrightness(v, false); SyncBrightness(); };
            Func<int> pct = delegate { return (int)Math.Round(_app.MasterBrightness * 100); };
            try
            {
                int c0 = _masterCommits;
                setMaster(0.57);
                int k = knob();
                foreach (int dx in new[] { 0, 3, -5 }) click(k + dx);
                settle();
                int knobCommits = _masterCommits - c0, knobLeft = pct();
                setMaster(1.0);
                doubleClick(knob() - 60);
                settle();
                int trackCommits = _masterCommits - c0 - knobCommits, trackLeft = pct();
                setMaster(0.57);
                doubleClick(knob());
                settle();
                int resetCommits = _masterCommits - c0 - knobCommits - trackCommits, resetLeft = pct();
                setMaster(1.0);
                k = knob();
                send(down, k, 1); send(move, k - 20, 0); send(move, k - 40, 0);
                send(up, k - 40, 1);
                settle();
                int dragCommits = _masterCommits - c0 - knobCommits - trackCommits - resetCommits, dragLeft = pct();
                bool ok = knobCommits == 0 && knobLeft == 57 && trackCommits == 0 && trackLeft == 100 && resetCommits == 1 && resetLeft == 100 && dragCommits == 1 && dragLeft < 100;
                return (ok ? "ok" : "WRONG") + " - clicks on the knob (center, +3, -5 px) at 57% committed " + knobCommits + ", left " + knobLeft + "% (want 0, 57); a double-click on the track at 100% committed "
                       + trackCommits + ", left " + trackLeft + "% (want 0, 100); a double-click on the knob at 57% committed " + resetCommits + ", left " + resetLeft + "% (want 1, 100); a drag from 100% committed "
                       + dragCommits + ", left " + dragLeft + "% (want 1, below 100)";
            }
            catch (Exception ex) { return "WRONG: " + (ex.InnerException ?? ex).Message; }
            finally
            {
                _masterHold.Stop();
                _app.SetMasterBrightness(start, false);
                SyncBrightness();
            }
        }

        void OnProfileChanged()
        {
            SyncBrightness();
            foreach (PageBase p in Pages()) p.OnProfileChanged();
        }

        void OnBrightnessChanged() { SyncBrightness(); }

        void OnDesignChanged(string zoneId)
        {
            foreach (PageBase p in Pages()) p.OnDesignChanged(zoneId);
        }

        // the device watch's thread → UI thread: a device showed up, went missing, failed or came back
        void OnDevicesChanged()
        {
            if (_exiting || IsDisposed) return;
            try { BeginInvoke((Action)UpdateDeviceStatus); } catch { }
        }

        // Every change of a device's presence or status reaches UpdateDeviceStatus through the device watch (a quarter
        // second, every driver's devices) and the UI shots' TestSetPresent. (At first a once-a-second comparison
        // of the devices' states repeated the watch's work - from the days when only the SteelSeries hub raised an event.)
        void UpdateDeviceStatus()
        {
            if (IsDisposed) return;
            // The setup page shows while the first zone's controller (the keyboard's on a laptop that has one) is not
            // there (at boot a controller can enumerate a few seconds after the app). Once it is connected, every other
            // controller this laptop has is too and setup was completed before, the gate opens by itself (SetupGateOpens).
            if (_setupMode && !UiTest.Enabled && SetupGateOpens(_app.Settings.SetupDone, _app.ZoneDevices(), _app.NeedsAsking))
            {
                _setupMode = false;
                if (_current == _setup || _current == null) Navigate(_home);   // (someone in the settings stays there)
            }
            UpdateBanner();
            foreach (PageBase p in Pages()) p.OnDeviceStatusChanged();
        }

        /// <summary>
        /// true when the setup gate may open by itself: setup was completed before, nothing wants the user's word, the
        /// first zone's device (devices[0]) is connected, and so is every other device that has shown up in this session.
        /// The first device is asked itself: the rule for the others skips a device that has not
        /// shown up - IsPresent is "seen in this session", which a first controller late at boot is not yet -, and the
        /// gate opened at once, the start page coming up with the "not found" strip.
        /// </summary>
        static bool SetupGateOpens(bool setupDone, List<ILightingDevice> devices, bool needsAsking)
        {
            if (!setupDone || needsAsking || devices == null || devices.Count == 0) return false;
            if (RgbAppContext.StatusOf(devices[0]) != DeviceStatus.Connected) return false;
            foreach (ILightingDevice d in devices) if (RgbAppContext.PresentOf(d) && RgbAppContext.StatusOf(d) != DeviceStatus.Connected) return false;
            return true;
        }

        /// <summary>
        /// After a device change: a lighting controller a driver takes that this session has no zones for -
        /// plugged in after the start, never seen on this laptop - gets its pages with a restart. The strip says so and
        /// its button restarts (the setup page, when it shows, has a card of its own). A read-only look at the HID
        /// interfaces; nothing is sent. Said once per session. The look runs on a pool thread and its
        /// answer comes back to the UI thread (contributing.md: the UI thread never waits for hardware): every device change
        /// ran the HID enumeration - each interface opened for its attributes - and the drivers' finders on the UI thread
        /// (5 ms for 29 interfaces at the start; a slow device or driver was not measured). One look at
        /// a time; a device change during one is looked at by the next change's.
        /// </summary>
        void CheckNewControllers()
        {
            if (_exiting || _newControllers != null || _lookingForControllers) return;
            _lookingForControllers = true;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                List<FoundController> fresh = null;
                try { fresh = _app.NewControllers(); } catch (Exception ex) { _app.Store.Log("New controllers: " + ex.Message); }
                _lookingForControllers = false;
                if (fresh != null && fresh.Count > 0) UiUtil.Invoke(this, delegate { ShowNewControllers(fresh); });
            });
        }

        volatile bool _lookingForControllers;   // a look of CheckNewControllers runs on a pool thread

        /// <summary>The strip's sentence for the controllers CheckNewControllers found after the start (UI thread; once per session).</summary>
        void ShowNewControllers(List<FoundController> fresh)
        {
            if (_exiting || _newControllers != null) return;
            var names = new List<string>();
            foreach (FoundController c in fresh) { string n = c.Driver.DisplayName(L.Code); if (!names.Contains(n)) names.Add(n); }
            _app.Store.Log("New lighting controller(s) after the start: " + string.Join(", ", fresh.ConvertAll(c => c.Key).ToArray()) + " - their zones come with a restart");
            // the names after a colon, not in parentheses: a driver's name carries its own
            // ("SteelSeries KLC (per-key keyboard controller)"), and the pair around them nested
            _newControllers = L.F("New lighting controller: {0}. Restart the app to use it.", HardwareText.Join(names));
            UpdateDeviceStatus();
        }

        /// <summary>The store's notices change on the thread of its work (AppStore.NoticeChanged): the strip is brought up to date on the UI thread.</summary>
        void OnStoreNotice()
        {
            if (IsDisposed) return;
            try { BeginInvoke((Action)UpdateBanner); } catch { }   // (before the handle: the first UpdateBanner shows it)
        }

        /// <summary>The strip leads to the setup that is not finished: not over the welcome itself.</summary>
        static bool SetupStrip(bool open, bool inWelcome) { return open && !inWelcome; }

        /// <summary>Whether what is wrong with a device has its strip here: the setup page and the welcome list the devices with it themselves; a restart is offered in the welcome too.</summary>
        static bool DeviceStrip(bool inSetup, bool inWelcome, bool restart) { return !inSetup && (!inWelcome || restart); }

        void UpdateBanner()
        {
            List<ILightingDevice> devices = _app.ZoneDevices();
            var statuses = new List<DeviceStatus>(); var present = new List<bool>();
            foreach (ILightingDevice d in devices) { statuses.Add(RgbAppContext.StatusOf(d)); present.Add(RgbAppContext.PresentOf(d)); }
            string text = null;
            bool restart = _newControllers != null;   // a controller plugged in after the start: its zones come with a restart
            ILightingDevice barred = restart ? null : devices.Find(d => RgbAppContext.RightsOf(d).Length > 0);
            _bannerRights = barred != null ? RgbAppContext.RightsOf(barred) : null;
            if (restart) text = _newControllers;
            else if (barred != null) text = DeviceWords(barred, false) + ": " + L.T("Needs administrator rights");
            else text = StripSentence(statuses, present, delegate(int i, bool inSentence) { return DeviceWords(devices[i], inSentence); });
            // with nothing to say of the devices, what the store could not save or read: until this day
            // the log alone said it. Shown on the setup page too - an unreadable settings.json is a reason the setup shows.
            StoreNotice notice = text == null ? _app.Store.Notice : null;
            if (notice != null) text = StoreNoticeText.Short(notice);
            _bannerNotice = notice;
            bool inWelcome = _welcomeOpen || _welcome != null && _current == _welcome;
            bool show = text != null && (notice != null || barred != null || DeviceStrip(_setupMode, inWelcome, restart));
            // the welcome ended with something that is not right yet: said until one ends well
            _bannerSetup = !show && !_setupMode && SetupStrip(_app.Settings.SetupOpen, inWelcome);
            if (_bannerSetup) { show = true; text = L.T("The setup is not finished") + "."; }
            if (show) _bannerText.Text = text;
            string button = restart ? L.T("Restart") : notice != null ? L.T("Details") : _bannerSetup ? L.T("Go on") : barred != null ? L.T("Details") : L.T("Retry");
            if (_bannerRestart != restart || _bannerRetry.Text != button)
            {
                _bannerRestart = restart;
                _bannerRetry.Text = button;
                LayoutBanner();
            }
            // own flag, not _banner.Visible: inside a hidden window (tray start) a control's Visible always reads false,
            // so the strip shown at construction (devices not connected yet) was taken for hidden and stayed until the
            // window came up with a stale "not found"
            if (_bannerShown != show) { _bannerShown = show; _banner.Visible = show; if (show) _banner.SendToBack(); }
        }

        /// <summary>
        /// The strip's sentence about the devices, or null when they all answer. statuses[i] / present[i] are device i's
        /// (the first zone's device first - the keyboard's on a laptop that has one); words(i, inSentence) names it. The
        /// first device speaks for itself; of the others the first that does not answer does - the first in Error before
        /// one that is missing -, and one that has not shown up in this session is not warned about (a laptop without the
        /// reference machine's bar + logo controller: nothing missing). Both missing: one sentence names both. Both
        /// with a write error: one sentence too. One of each: the write error (it is being tried again; what is missing
        /// shows next). Both "not found" was said whenever neither answered - a device in Error, a
        /// write failed and it reconnects, was called not found. Static: the loop's self-test checks every pair.
        /// </summary>
        static string StripSentence(IList<DeviceStatus> statuses, IList<bool> present, Func<int, bool, string> words)
        {
            if (statuses.Count == 0) return null;
            DeviceStatus mainSt = statuses[0], otherSt = DeviceStatus.Connected;
            int other = -1;
            for (int i = 1; i < statuses.Count; i++)
            {
                if (!present[i] || statuses[i] == DeviceStatus.Connected) continue;
                if (other < 0 || (statuses[i] == DeviceStatus.Error && otherSt != DeviceStatus.Error)) { other = i; otherSt = statuses[i]; }   // an error outweighs a device that is missing
            }
            // Every device is named by the zones its packages give it - the reference machine's: "Keyboard",
            // "Matrix bar / Lid logo". Until then a device that drove only zones of the standard ids kept the
            // sentences - "Keyboard and light bar controller not found", "Light bar / logo controller not
            // found", "Light bar / logo write error" -, which named the reference machine's controllers: a bar-only
            // device of another laptop was called a "light bar / logo controller". The zones' own words say the same
            // for the reference machine. In a sentence of both, {1} stands inside it, so it takes the zones'
            // in-sentence words ("Keyboard and Matrix bar / lid logo not found"); with the row labels it read "... and
            // Matrix bar / Lid logo not found", a capital in the middle of the sentence. {0} opens it and keeps the labels.
            if (mainSt == DeviceStatus.Missing && otherSt == DeviceStatus.Missing)
                return L.F("{0} and {1} not found — check the connections", words(0, false), words(other, true));
            if (mainSt == DeviceStatus.Error && otherSt == DeviceStatus.Error)
                return L.F("{0} and {1}: write error — reconnecting", words(0, false), words(other, true));
            int who;
            DeviceStatus st;
            if (mainSt != DeviceStatus.Connected && (otherSt == DeviceStatus.Connected || mainSt == DeviceStatus.Error)) { who = 0; st = mainSt; }
            else if (otherSt != DeviceStatus.Connected) { who = other; st = otherSt; }
            else return null;
            return st == DeviceStatus.Error ? L.F("{0}: write error — reconnecting", words(who, false)) : L.F("{0} not found — check the connection", words(who, false));
        }

        /// <summary>
        /// A device as the strip names it: the zones it drives, else the driver's name for it. At the start of the
        /// sentence the zones' labels ("Keyboard", "Matrix bar / Lid logo"); inside it (inSentence) their in-sentence
        /// words ("keyboard", "Matrix bar / lid logo" - the packages' "inSentence").
        /// </summary>
        string DeviceWords(ILightingDevice d, bool inSentence)
        {
            if (d == null) return "?";
            var names = new List<string>();
            foreach (ZoneInfo z in _app.ZonesOfDevice(RgbAppContext.KeyOf(d))) names.Add(inSentence ? ZoneText.InSentence(z) : ZoneText.Label(z));
            return names.Count > 0 ? string.Join(" / ", names.ToArray()) : RgbAppContext.NameOf(d);
        }

        // ------------------------------------------------------------------ update / uninstall

        /// <summary>
        /// Settings > "Update to X": replaces this installed copy with the newer build found at the folder it was
        /// installed from (registry UpdateSource). Unsaved edits are dealt with first (the page asks), then the
        /// newer exe is started with --install-to: it asks this instance to leave, copies itself over, keeps the
        /// data and the registry entry, and starts the installed copy again.
        /// </summary>
        public void UpdateInstalledCopy()
        {
            string src = Installer.UpdateSourcePath;
            string upd = Installer.AvailableUpdateVersion();
            if (upd == null)
            {
                Dialogs.Message(this, L.T("Update"), L.F("Version {0} is the newest.", Installer.Version));
                return;
            }
            if (_current != null && !_current.CanLeave()) return;   // unsaved edits: the page asked Save / Discard / Cancel
            string q = L.F("Update to version {0}? The app restarts.", upd);
            if (!Dialogs.Confirm(this, L.T("Update installed copy"), q, L.T("Update"), L.T("Cancel"), false)) return;
            StartUpdate(src);
        }

        void StartUpdate(string exe)
        {
            SaveWindowSettings();
            try { _app.FlushPendingSave(); } catch { }
            string err;
            if (!Installer.StartUpdateFrom(exe, out err)) Dialogs.Message(this, L.T("Update"), L.T("The update could not be started:") + " " + err);
        }

        bool _newVersionToShow;   // told of by a notification, and not looked at yet

        /// <summary>The daily look was given another address to ask (Updates.Moved): the user is asked about it, once for each address. A confirmed one is asked at once, not tomorrow.</summary>
        static void AskAboutMovedLink(Form window, RgbAppContext app)
        {
            if (Updates.Moved != null && Link.NewVersions.Agreed(window, app, Updates.Moved)) Updates.LookAgain(app);
        }

        /// <summary>...at once in a window that is seen and free; else tell says it, and the window asks when it is opened next.</summary>
        static void OnMovedLink(Form window, RgbAppContext app, bool seen, Action tell)
        {
            if (seen && !ModalHost.IsModal(window)) AskAboutMovedLink(window, app); else tell();
        }

        /// <summary>The newer version that was found (Updates.Found): what changed, and the way to it. The one it downloads is installed as "Update to X" installs a build.</summary>
        public void ShowNewVersion()
        {
            _newVersionToShow = false;
            if (Updates.Found == null) return;
            using (var d = new UpdateDialog(_app, Updates.Found, Updates.Origin))
            {
                if (ModalHost.Run(this, d) != DialogResult.OK) return;
                using (d.File) if (_current == null || _current.CanLeave()) StartUpdate(d.File.Name);
            }
        }

        /// <summary>
        /// Removes the installed copy - this one: Settings shows the button to the installed copy alone. A copy of this exe
        /// does it (--uninstall --confirmed), which asks for the rights itself and asks this instance to leave first; unsaved
        /// edits are asked about here, before. In every folder: a copy outside Program Files was removed by this
        /// process itself until then, which could not delete the data folder it works in.
        /// </summary>
        public void UninstallFromWindows()
        {
            bool dataToo;
            if (!Dialogs.ConfirmUninstall(this, out dataToo)) return;
            if (_current != null && !_current.CanLeave()) return;
            try { _app.FlushPendingSave(); } catch { }
            string error;
            if (!Installer.StartProcess(RgbAppContext.ExePath, Installer.UninstallSwitches(dataToo), out error))
                Dialogs.Message(this, L.T("Uninstall"), L.T("The uninstall could not be started:") + " " + error);   // nothing was removed
            else _app.Store.Log("Uninstall: handed to a copy of this exe (--uninstall; it asks for administrator rights where it needs them)");
        }

        // ------------------------------------------------------------------ preview timer

        bool PreviewActive { get { return Visible && WindowState != FormWindowState.Minimized && !_exiting; } }

        readonly System.Diagnostics.Stopwatch _previewClock = System.Diagnostics.Stopwatch.StartNew();
        double _lastPreviewAt = -1;   // _previewClock seconds of the last repaint of the live views
        int _previewQueued;           // 1 while a repaint asked for by the render thread waits in the message queue
        int _pvOffered, _pvThinned;   // the loop's preview frames that reached the UI thread / were left out by the Preview FPS throttle (the UI shots measure them)

        /// <summary>
        /// Render thread: the loop published a preview frame. One repaint is queued on the UI thread (never more than
        /// one at a time), so the views move at the loop's exact rhythm - the Preview FPS setting thins the repaints
        /// out evenly (every second or third frame), it no longer drives a timer of its own.
        /// </summary>
        void OnLoopPreview()
        {
            if (_exiting || !Visible) return;
            if (System.Threading.Interlocked.Exchange(ref _previewQueued, 1) != 0) return;
            try { BeginInvoke((Action)PreviewFromLoop); }
            catch { System.Threading.Interlocked.Exchange(ref _previewQueued, 0); }
        }

        void PreviewFromLoop()
        {
            System.Threading.Interlocked.Exchange(ref _previewQueued, 0);
            if (_exiting || !PreviewActive || _current == null) return;
            double now = _previewClock.Elapsed.TotalSeconds;
            _pvOffered++;
            if (_previewDue >= 0 && now < _previewDue - PreviewSlack())
            {
                _pvThinned++;
                // the setting thins the repaints out. The frame left out may be the LAST one of a burst (the loop
                // goes back to its idle pace after an edit): the one-shot timer shows it two periods later unless a
                // regular repaint comes first - without it the final state of a drag appeared 200 ms late
                if (!_previewCatchUp.Enabled)
                {
                    _previewCatchUp.Interval = Math.Max(15, (int)Math.Round(PreviewPeriod() * 2000.0));
                    _previewCatchUp.Start();
                }
                return;
            }
            ShowPreviewNow(now);
        }

        /// <summary>
        /// How much earlier than its due time a frame may come and still be shown: three quarters of the loop's own
        /// frame time. The repaints are due on an even grid (one Preview FPS period apart), not "a period after the
        /// last one": this runs on the UI thread, which is a few milliseconds late now and then, and before, a
        /// repaint that was 5 ms late made the NEXT frame look 5 ms early - at Preview FPS = Streaming FPS it was
        /// thrown away, the picture stood still for two frames and then jumped. Measured in the UI shots at 60 / 60:
        /// 18 of 121 frames in 2 s were left out that way - a stutter in everything that moves fast (a comet).
        /// Thinning still works: at 20 fps over a 60 fps loop two frames are left out and the third is shown.
        /// </summary>
        double PreviewSlack()
        {
            int fps = _app.Settings.Fps;
            if (fps < AppSettings.FpsMin) fps = AppSettings.FpsMin; if (fps > AppSettings.FpsMax) fps = AppSettings.FpsMax;
            // the loop never offers more than its own rate: with Preview FPS at or above it there is nothing to thin
            // out, and every frame offered is shown however unevenly the UI thread got to them
            if (PreviewPeriod() <= 1.05 / fps) return double.MaxValue;
            return 0.75 / fps;
        }

        double _previewDue = -1;      // _previewClock seconds at which the next repaint of the live views is due

        void ShowPreviewNow(double now)
        {
            _previewCatchUp.Stop();
            _lastPreviewAt = now;
            // the next one is due a period after THIS one was due (an even grid); after a pause the grid starts again
            double period = PreviewPeriod();
            _previewDue = (_previewDue < 0 || now - _previewDue > period) ? now + period : _previewDue + period;
            try { _current.UpdatePreview(); }
            catch (Exception ex) { LogRepeating("UI preview: " + ex.Message); }
        }

        readonly RepeatedLines _faults = new RepeatedLines();   // the failing lines of the preview and the tick

        /// <summary>
        /// A line of the preview and the housekeeping tick, which run up to 60 times a second, written
        /// as RepeatedLines lets it through: each was a file write on the UI thread, and a repaint that fails every frame
        /// wrote 60 lines a second and turned the log over (1 MB) in minutes, the lines before it lost. UI thread.
        /// </summary>
        void LogRepeating(string line)
        {
            string text = _faults.Next(line, (long)_previewClock.Elapsed.TotalMilliseconds);
            if (text != null) _app.Store.Log(text);
        }

        /// <summary>
        /// Which lines of a stream that may repeat many times a second are written: a line at once,
        /// the same line again within a minute of its writing only counted, and written again after that minute with the
        /// count of the times it was held back. Its own type with the caller's clock: the loop self-test drives it (the main
        /// window is made by the UI shots alone).
        /// Each line is held back on its own: a preview that fails every frame and a tick that
        /// fails every second come in turns ("UI preview: …", "UI tick: …"), and with one line remembered each came after the
        /// other, was "new" and was written - two lines a second, the log turned over within an hour or two.
        /// </summary>
        sealed class RepeatedLines
        {
            const long QuietMs = 60000;   // the same line is written once a minute at most

            /// <summary>A line written lately: when, and how often it came again since.</summary>
            sealed class Written { public long At; public int Repeats; }

            // the lines written lately, each with its count (Forget: the list holds two minutes' lines at most)
            readonly Dictionary<string, Written> _written = new Dictionary<string, Written>(StringComparer.Ordinal);

            /// <summary>The text to write for line at nowMs (ms of the caller's clock) - with the count of the times it was held back when it comes again - or null: held back.</summary>
            public string Next(string line, long nowMs)
            {
                Written w;
                if (_written.TryGetValue(line, out w) && nowMs - w.At < QuietMs) { w.Repeats++; return null; }
                string again = w != null && w.Repeats > 0 ? " (again; it came " + w.Repeats + " more time" + (w.Repeats == 1 ? "" : "s") + " in the last minute)" : "";
                Forget(nowMs);
                var now = new Written();
                now.At = nowMs;
                _written[line] = now;
                return line + again;
            }

            /// <summary>
            /// The lines that need no keeping go: one written a minute ago or longer that did not come again (nothing to
            /// count), and any written two minutes ago or longer - a line held back is written with its count when it comes
            /// after its minute, and the minute after that is its time to come; whatever comes, the list holds two minutes'
            /// lines at most.
            /// </summary>
            void Forget(long nowMs)
            {
                List<string> old = null;
                foreach (KeyValuePair<string, Written> kv in _written)
                {
                    long age = nowMs - kv.Value.At;
                    if ((age >= QuietMs && kv.Value.Repeats == 0) || age >= 2 * QuietMs) { if (old == null) old = new List<string>(); old.Add(kv.Key); }
                }
                if (old != null) foreach (string k in old) _written.Remove(k);
            }
        }

        static IntPtr _layoutSeen;

        /// <summary>
        /// The keyboard layout is another one than at the last look: the pages take its letters (OnInputLanguageChanged).
        /// Windows tells its windows of a change itself (AvaloniaHost); on Linux nobody does, and the slow tick looks.
        /// </summary>
        static void FollowLayout(Form window, IntPtr now)
        {
            if (now == _layoutSeen) return;
            _layoutSeen = now;
            window.HostLanguageChanged();
        }

        void PreviewTick()
        {
            if (_exiting) return;
            bool active = PreviewActive;
            _app.Loop.SetPreviewEnabled(active);
            if (!active) return;
            try
            {
                // the fallback: nothing came from the loop lately (it idles, or it is being stopped)
                double now = _previewClock.Elapsed.TotalSeconds;
                if (_current != null && (_lastPreviewAt < 0 || now - _lastPreviewAt >= HousekeepingMs / 1000.0)) { _lastPreviewAt = now; _current.UpdatePreview(); }
                _slowCounter += _previewTimer.Interval;
                if (_slowCounter >= 1000)
                {
                    _slowCounter = 0;
                    if (OperatingSystem.IsLinux()) FollowLayout(this, KeyLabels.CurrentLayout());
                    if (_current != null) _current.SlowTick();
                }
            }
            catch (Exception ex) { LogRepeating("UI tick: " + ex.Message); }
        }

        // ------------------------------------------------------------------ layout

        void LayoutHeader()
        {
            int pad = Theme.S(10);
            int h = _header.Height;
            _navHome.Location = new Point(pad, (h - _navHome.Height) / 2);
            _navSettings.Location = new Point(_navHome.Right + Theme.S(2), (h - _navSettings.Height) / 2);
            _title.Location = new Point(_navSettings.Right + Theme.S(16), (h - _title.Height) / 2);
            _help.Location = new Point((_header.Width - _help.Width) / 2, (h - _help.Height) / 2);
            int rx = _header.Width - Theme.S(16);
            _master.Visible = _sun.Visible = _app.Loop.Zones.Count > 0;   // without lights there is no brightness to set
            _master.Location = new Point(rx - _master.Width, (h - _master.Height) / 2);
            _sun.Location = new Point(_master.Left - Theme.S(4) - _sun.Width, (h - _sun.Height) / 2);
        }

        void LayoutBanner()
        {
            int pad = Theme.S(12);
            int h = _banner.Height;
            _bannerRetry.Location = new Point(_banner.Width - pad - _bannerRetry.Width, (h - _bannerRetry.Height) / 2);
            _bannerText.SetBounds(pad, 0, Math.Max(20, _bannerRetry.Left - pad * 2), h);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            // MinimumSize/ClientSize in the constructor raise OnResize before the header controls exist.
            if (_header == null || _banner == null || _sun == null || _master == null || _bannerRetry == null || _title == null || _navHome == null || _navSettings == null || _help == null) return;
            LayoutHeader(); LayoutBanner();
            if (WindowState == FormWindowState.Minimized && _app.Settings.MinimizeToTray && Visible && !_exiting) HideToTray();
        }

        /// <summary>Re-applies Theme.Scale to every cached size (after OnScaleChanged, which set the smallest window already).</summary>
        void RelayoutAll()
        {
            _header.Height = Theme.S(56); _banner.Height = Theme.S(36);
            _master.Size = Theme.SZ(190, 28);
            _sun.Size = Theme.SZ(30, 30);
            _navHome.LogicalSize = 38; _navSettings.LogicalSize = 38; _help.LogicalSize = 38;
            _title.FontPx = 18;
            _bannerRetry.AutoSizeToText = true;
            LayoutHeader(); LayoutBanner();
            foreach (PageBase p in Pages()) { try { p.Relayout(); } catch (Exception ex) { _app.Store.Log("Relayout: " + ex.Message); } }
            Invalidate(true);
        }

        // ------------------------------------------------------------------ the window

        /// <summary>The window stands on a screen of another scale now (the system has sized it for that already).</summary>
        protected override void OnScaleChanged(double scale)
        {
            base.OnScaleChanged(scale);
            PageTransition.FinishAll(null);   // the page it shows is of the old scale
            Theme.Scale = scale;
            MinimumSize = MinimumFor(Host.WorkingArea, FrameSize);   // the smallest window of the screen it goes to
            RelayoutAll();
        }

        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            Motion.ReadSystem();   // the system's own switch for animations may have been used meanwhile
        }

        bool _watching;   // the watch runs since Start

        /// <summary>
        /// The app goes to work, whether the window is shown or not: what Windows tells it, the commands of other programs. A start
        /// in the tray shows no window, and the window's side of the system - the graphics card's, too - is not made before one is
        /// asked for.
        /// </summary>
        public void Start()
        {
            _watching = true;
            _watch.Start();
            SyncCommandServer();   // as "Accept commands" says
            UpdateDeviceStatus();
            // a newer version is told once: a click on the notification shows it, and so does the window when it is opened next; Settings › About has it from then on
            Updates.Start(_app, delegate { OnMovedLink(this, _app, PreviewActive, delegate { _tray.TellMovedLink(RestoreFromTray); }); }, delegate(Updates.Release r)
            {
                if (_app.Settings.UpdateTold != r.Version)
                {
                    _app.Settings.UpdateTold = r.Version;
                    _app.Store.SaveSettings();
                    _newVersionToShow = true;
                    _tray.TellNewVersion(r.Version, RestoreFromTray);
                }
                if (_settings != null) _settings.RefreshInstallation();
            });
        }

        protected override void OnFormClosed(EventArgs e)
        {
            base.OnFormClosed(e);
            // (a window that closes does not end the app: it goes on in the tray)
            if (_exiting) Application.Exit();
        }

        /// <summary>
        /// Before the window is first seen: it fits the work area of the screen it opens on. Nothing
        /// did - the smallest window was 1100 x 700 logical px and the saved (or the default 1280 x 800) size was taken as it
        /// was: at 150 % a 1920 x 1200 screen's work area is some 752 logical px high and the default window 831 (computed), so
        /// the Save / Cancel strip of the zone pages lay under the taskbar; on 1920 x 1080 at 150 % the window could not fit.
        /// The UI shots keep the size they ask for, off the screen.
        /// </summary>
        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            if (UiTest.Enabled) return;
            // the scale of the screen the window opens on, now that it has one: the constructor took the
            // primary screen's
            double ratio = Host.Scale / Theme.Scale;
            if (Math.Abs(ratio - 1) > 0.001) Theme.Scale = Host.Scale;
            Rectangle wa = Host.WorkingArea;
            MinimumSize = MinimumFor(wa, FrameSize);   // (first: the floor of the old scale would hold a window that gets smaller)
            var want = new Size((int)Math.Round(ClientSize.Width * ratio), (int)Math.Round(ClientSize.Height * ratio));
            ClientSize = new Size(Math.Min(want.Width, wa.Width - FrameSize.Width), Math.Min(want.Height, wa.Height - FrameSize.Height));
            if (Math.Abs(ratio - 1) > 0.001) RelayoutAll();
        }

        /// <summary>What the system puts around the window's inside: its border and the title bar.</summary>
        Size FrameSize { get { Size o = Host.OuterSize; return new Size(Math.Max(0, o.Width - ClientSize.Width), Math.Max(0, o.Height - ClientSize.Height)); } }

        /// <summary>
        /// The smallest window on a screen with this work area: a client area of AppSettings.MinWindowWidth x MinWindowHeight
        /// logical px - the floor the settings are held to - in its frame (the window's border and title bar: its outer size
        /// less its client size), no more than the work area has room for. The floor's own constants (they
        /// were written here again as 1100 and 700), and a client area (it was the outer size).
        /// </summary>
        static Size MinimumFor(Rectangle workArea, Size frame)
        {
            return new Size(Math.Min(Theme.S(AppSettings.MinWindowWidth), workArea.Width - frame.Width), Math.Min(Theme.S(AppSettings.MinWindowHeight), workArea.Height - frame.Height));
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (UiTest.Enabled) { _app.Loop.SetPreviewEnabled(true); if (!_toured && !UiTest.Window) { _toured = true; Application.Post(RunUiShots); } return; }
            if (_app.Settings.WindowMaximized) WindowState = FormWindowState.Maximized;
            UpdateDeviceStatus();   // whatever happened while the window was hidden (tray start): the strip and the setup gate follow the devices now
            _app.Loop.SetPreviewEnabled(true);
            StartPrebuild();
        }
        bool _toured;   // (the tour hides and shows the window once)

        // ------------------------------------------------------------------ pages built ahead of their first visit

        Timer _prebuild;

        /// <summary>
        /// A page is built the first time it is opened, and building the keyboard's page takes a moment (60 ms here,
        /// more on a slower machine) that was felt as a pause before the very first visit. Once the window is up, the
        /// pages the user may go to are built one at a time in quiet moments instead - never while a mouse button is
        /// down, a dialog is open or a transition runs. They stay hidden; a page that was opened in the meantime is simply
        /// skipped. A page that is built is also laid out at the size it will have and drawn once (Warm): the fonts,
        /// the keyboard's plate.
        /// </summary>
        void StartPrebuild()
        {
            if (_prebuild != null || UiTest.Enabled) return;
            _prebuild = new Timer();
            _prebuild.Interval = 600;
            _prebuild.Tick += delegate { PrebuildTick(); };
            _prebuild.Start();
        }

        void PrebuildTick()
        {
            if (_exiting || IsDisposed) { _prebuild.Stop(); return; }
            if (_setupMode || !Visible || WindowState == FormWindowState.Minimized) return;                        // later
            if (Application.MouseButtons != MouseButtons.None || PageTransition.IsRunning || ModalHost.IsModal(this)) return;
            try
            {
                if (_warmPage != null) { Warm(_warmPage); _warmPage = null; _prebuild.Interval = 600; return; }
                foreach (ZoneInfo z in _app.Loop.Zones)
                    if (!_device.ContainsKey(z.Id) && _app.ZonePresent(z.Id)) { _warmPage = DevicePageFor(z.Id); return; }   // one page per tick
                if (_settings == null) { _warmPage = SettingsPageLazy(); return; }
                // Everything is there (a zone whose controller shows up later is built on its first visit, as before).
                // From here on the timer only watches for a page that has another size than the page area - the
                // window was resized or maximised since the page was last shown: its layout and the new plate of its
                // zone view (the keyboard's artwork scaled again: tens of ms) are done in a quiet moment as well,
                // not at the click that opens the page.
                _prebuild.Interval = 1000;
                if (_current == null || !_current.Visible) return;
                foreach (PageBase p in Pages())
                    if (p != _current && p != _setup && p.Bounds != _current.Bounds) { _warmPage = p; _prebuild.Interval = 300; return; }
                // ...and for a zone page whose design changed while it was away (another profile, a design copied to
                // it): its layer list and settings panel are rebuilt now, one page per tick, not at the click
                foreach (DevicePage dp in _device.Values)
                    if (dp != _current && dp.IsStale) { dp.ReloadIfStale(); _warmPage = dp; _prebuild.Interval = 300; return; }
            }
            catch (Exception ex) { _app.Store.Log("Prebuild: " + ex.Message); _warmPage = null; }
        }

        PageBase _warmPage;

        /// <summary>A page that is away gets the size it will be shown at, and everything in it is drawn once.</summary>
        void Warm(PageBase p)
        {
            if (p.IsDisposed || p == _current || _current == null || !_current.Visible) return;
            if (p.Bounds != _current.Bounds) p.Bounds = _current.Bounds;
            Frame.Of(p).Dispose();
        }

        /// <summary>
        /// --ui-shots &lt;folder&gt;: walks the pages of this off-screen, hardware-free instance, saves a PNG of every
        /// state into the folder and exits. This is how the UI gets looked at during development while the user's
        /// installed copy keeps running: no activation, no hotkeys, no devices, temporary data.
        /// </summary>
        void RunUiShots()
        {
            string dir = UiTest.ShotDir;
            try
            {
                System.IO.Directory.CreateDirectory(dir);
                // the size the run has: --ui-size asks for one, which the window's smallest size may hold larger
                bool sized = UiTest.Width > 0 && UiTest.Height > 0;
                bool held = sized && (ClientSize.Width != Theme.S(UiTest.Width) || ClientSize.Height != Theme.S(UiTest.Height));
                _app.Store.Log("UI shots: window " + Width + " x " + Height + " px at the scale "
                               + Theme.Scale.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)
                               + (sized ? "; --ui-size asked for a client of " + Theme.S(UiTest.Width) + " x " + Theme.S(UiTest.Height) + " px" + (held ? ", held by the window's limits (its smallest size " + MinimumSize.Width + " x " + MinimumSize.Height + " px)" : "") : ""));
                _app.Store.Log("UI shots: line heights " + UiUtil.TestLineHeights());
                if (UiTest.Buttons != null) { RunWalk(dir); ExitApplication(); return; }
                if (UiTest.Machine.Length > 0) { RunMachineTour(dir); ExitApplication(); return; }
                // the window a downloaded exe shows (it is not the installed copy) - rendered off-screen like this one
                ShotSetup(dir);
                Shot(dir, "01-home");
                _app.Store.Log("UI shots: the main slider's commits - " + TestMasterSlider());
                _app.Store.Log("UI shots: the terminal's stop reaches the window - " + (_app.ExitIsHeard ? "ok" : "WRONG: nobody ends the app"));
                _app.Store.Log("UI shots: the system's keyboard layout types - " + KeyLayouts.SystemSample(KeyLabels.CurrentLayout()));   // (Linux too)
                ShotSun(dir, "01c-sun-and-screen");
                DevicePage kb = DevicePageFor(ZoneIds.Keyboard);
                Navigate(kb); Shot(dir, "02-keyboard");
                _app.Store.Log("UI shots: the keyboard page's right column - " + kb.TestRightColumn);
                _app.Store.Log("UI shots: the follow switches - " + kb.TestFollowSwitchesSlide());
                _app.Store.Log("UI shots: a zone's brightness slider while it follows - " + kb.TestBrightnessLock());
                _app.Store.Log("UI shots: a click on the empty room of the keyboard - " + kb.TestEmptyRoomClick());
                kb.TestOpenLibrary(); Shot(dir, "02b-keyboard-library"); kb.TestCloseLibrary();
                kb.TestSelectLayerRow(1); Shot(dir, "02c-keyboard-lower-layer"); kb.TestSelectLayerRow(0);
                // the frame editor over the keyboard page: its picture must sit where 02 shows it (02d); after its split
                // is dragged 60 px down (02e) the page's split follows, so the picture is 60 px lower in 02f than in 02
                Rectangle kbView = kb.TestViewScreenRect;
                using (var fe = new FrameEditor(ZoneInfo.Current(ZoneIds.Keyboard), null, delegate { return kb.TestViewScreenRect; }, delegate(Rectangle r) { kb.MatchViewTop(r.Top); }))
                {
                    using (ModalHost.Open(this, fe))
                    {
                        Shot(dir, "02d-frame-editor");
                        // a keyboard view added to a window on the screen gets no VisibleChanged:
                        // its indicator dots' timer followed that event only and never ran in the editor's picture
                        var fev = fe.TestView as KeyboardView;
                        _app.Store.Log("UI shots: the frame editor's keyboard view (added to a window on the screen) runs its indicator timer: " + (fev == null ? "no keyboard view" : fev.TestIndicatorTimerOn ? "yes" : "NO"));
                        fe.TestMoveSplitter(Theme.S(60)); Shot(dir, "02e-frame-editor-split-moved");
                    }
                    fe.Close();
                }
                Shot(dir, "02f-keyboard-after-editor");
                kb.MatchViewTop(kbView.Top);
                // a question card (the unsaved-changes question) in the middle area
                using (DialogPanel q = Dialogs.TestQuestion(L.T("Unsaved changes"), L.Sentence(L.F("The {0} design has unsaved changes. Save them to the device and the profile?", L.T("keyboard"))), new[] { L.T("Save"), L.T("Don't save"), L.T("Cancel") }))
                {
                    using (ModalHost.Open(this, q)) Shot(dir, "02g-question-card");
                    q.Close();
                }
                // triggers: an example trigger selected (its editor in the middle column), the
                // strobe inside it selected (the trigger previewed as active), and the library with the trigger row on top
                kb.TestAddTrigger(); Shot(dir, "02h-trigger-editor");
                // a row that is cut off says all of it in a hover box, a row that fits has none
                _app.Store.Log("UI shots: row tips of the layer list - the trigger's row: " + (kb.TestLayerRowTip(0) ?? "(none)").Replace("\r\n", " / ") + "; the row under it: " + (kb.TestLayerRowTip(1) ?? "(none)").Replace("\r\n", " / "));
                // the trigger's test run: "Stop" on the button while the two strobe passes play, then the
                // stack without the trigger for a moment, then the editing preview again - the phases go to the log
                kb.TestTriggerRun(); int ph0 = kb.TestTriggerPhase; Shot(dir, "02h2-trigger-test-run");
                Pump(700); int ph1 = kb.TestTriggerPhase;
                Pump(1900); int ph2 = kb.TestTriggerPhase;
                _app.Store.Log("UI shots: trigger test run phases " + ph0 + " -> " + ph1 + " -> " + ph2 + " (expected 1 -> 2 -> 0)");
                kb.TestSelectLayerRow(1); Shot(dir, "02i-trigger-child");
                kb.TestOpenLibrary(); Shot(dir, "02j-library-triggers"); kb.TestCloseLibrary();
                // the Fn lock switch dimmed: the shots instance has no administrator rights; the
                // rows name the zone's keys from its package, and the performance mode's colors by its driver's names
                _app.Store.Log("UI shots: the lock-key layer's rows: " + kb.TestAddLockKeys()); Shot(dir, "02k-lock-keys-no-admin");
                // entrance / exit animations: the rows under the effect's settings, the wave part-way over the
                // keys (the picture must show the candle inside a circle around J and nothing outside it), and the
                // rows dimmed with their reason while the zone is in Hardware mode
                _app.Store.Log("UI shots: the transitions picture (02m) - " + kb.TestTransitions(0)); Pump(1900); Shot(dir, "02m-transitions");   // what it has in sight
                // the preview pace with Preview FPS = Streaming FPS: a streamed effect is on the page now, and
                // no frame the loop offers should be left out - each one left out is a stutter in the picture
                {
                    int keepPv = _app.Settings.PreviewFps; _app.Settings.PreviewFps = 60;
                    Pump(300); _pvOffered = 0; _pvThinned = 0; Pump(2000);
                    _app.Store.Log("UI shots: preview at 60 / 60 fps for 2 s - frames offered " + _pvOffered + ", left out " + _pvThinned);
                    // ...and the throttle still thins: at 20 fps two of three frames are left out
                    _app.Settings.PreviewFps = 20;
                    Pump(300); _pvOffered = 0; _pvThinned = 0; Pump(2000);
                    _app.Store.Log("UI shots: preview at 20 / 60 fps for 2 s - frames offered " + _pvOffered + ", left out " + _pvThinned + " (shown " + (_pvOffered - _pvThinned) + ", about 40 expected)");
                    _app.Settings.PreviewFps = keepPv;
                }
                kb.TestTransitions(1); Pump(650); ShotNow(dir, "02n-entrance-wave-midway");
                Pump(1500);
                _app.Store.Log("UI shots: the transitions picture in Hardware mode (02o) - " + kb.TestTransitions(2)); Shot(dir, "02o-transitions-hardware-mode");
                kb.TestTransitions(3);
                // groups inside groups - a trigger that holds a sequence that holds two effects -, the sequence's
                // settings, the step rows of a layer inside it, the H badges of the effect list,
                // the new conditions at the end of the trigger editor, and where a dragged row lands: at the end of a
                // group a gap belongs to several levels, and the pointer says which (DarkListView.UpdateDrop)
                try
                {
                    kb.TestAddSequenceDemo(); Shot(dir, "02p-sequence");
                    string[,] drops =
                    {
                        // from, over, y share, x, expected, what
                        { "2", "6", "0.75", "200", "after row 6 at level 1", "the lower half of the last row, a trigger's layer: into that trigger, after it" },
                        { "2", "6", "1.30", "200", "after row 5 at level 0", "below the last row: out of the trigger, to the end of the list" },
                        { "2", "3", "0.75", "200", "after row 3 at level 2", "the lower half of the sequence's last step: after it, inside the sequence" },
                        { "4", "3", "0.75", "30", "after row 1 at level 1", "…with the pointer left of the steps' indent: after the sequence, inside the trigger" },
                        { "6", "4", "0.25", "200", "after row 0 at level 0", "the upper half of the row under the trigger's block: out of the block, above that row" },
                        { "4", "1", "0.50", "200", "into row 1 at level 2", "the middle of the sequence's row: into it" },
                        { "0", "2", "0.75", "200", "nowhere", "a trigger cannot be dropped into what it holds" },
                        { "6", "0", "0.10", "200", "before row 0 at level 0", "the upper edge of the first row: to the top of the list" }
                    };
                    int wrong = 0;
                    var rep = new System.Text.StringBuilder();
                    for (int i = 0; i < drops.GetLength(0); i++)
                    {
                        string got = kb.TestDrop(int.Parse(drops[i, 0]), int.Parse(drops[i, 1]), double.Parse(drops[i, 2], System.Globalization.CultureInfo.InvariantCulture), int.Parse(drops[i, 3]));
                        bool ok = got == drops[i, 4];
                        if (!ok) wrong++;
                        rep.Append("\r\n  ").Append(ok ? "ok    " : "WRONG ").Append(drops[i, 5]).Append(": ").Append(got).Append(ok ? "" : " (expected: " + drops[i, 4] + ")");
                    }
                    _app.Store.Log("UI shots: where a dragged layer lands - " + (wrong == 0 ? "all " + drops.GetLength(0) + " as expected" : wrong + " WRONG") + rep);
                    kb.TestSelectLayerRow(3); Shot(dir, "02q-sequence-step");
                    _app.Store.Log("UI shots: the start page's card and a sequence - " + HomePage.TestSequencePlays());   // a sequence's layers never counted there
                    kb.TestSelectLayerRow(1); kb.TestPlaySequence(); string pin0 = kb.TestSequencePin; Pump(4400); string pin1 = kb.TestSequencePin; Pump(4600); string pin2 = kb.TestSequencePin;
                    _app.Store.Log("UI shots: a sequence's \"Play the steps\" - first step " + (pin0 != null ? "shown" : "MISSING") + ", second step " + (pin1 != null && pin1 != pin0 ? "shown" : "MISSING") + ", over afterwards: " + (pin2 == null ? "yes" : "NO"));
                    kb.TestSelectLayerRow(0); kb.TestScrollTriggerEditor(); Shot(dir, "02r-trigger-new-conditions");
                    kb.TestOpenLibrary(); kb.TestScrollLibraryToMark(); Shot(dir, "02s-library-badges");
                    // the list row by row - heading, name, mark, eye, id - next to its picture: the order of the names it
                    // SHOWS, the H on nothing but what the device plays completely and no eye on the rows that add a group
                    string libRows = kb.TestLibraryDump();
                    System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "02s-library-rows.txt"), libRows);
                    // the rows whose effect is made by hand - per-key colors, frames - have nothing to preview:
                    // no eye (the frame animation's eye did nothing)
                    var handMadeEyes = new List<string>();
                    foreach (string row in libRows.Split('\n'))
                    {
                        string r = row.Trim();
                        if ((r.EndsWith("| frames", StringComparison.Ordinal) || r.EndsWith("| paint", StringComparison.Ordinal)) && r.Contains("| eye |")) handMadeEyes.Add(r);
                    }
                    _app.Store.Log("UI shots: the effect list's rows made by hand (per-key colors, frames) have no eye: " + (handMadeEyes.Count == 0 ? "yes" : "NO - " + string.Join("; ", handMadeEyes.ToArray())));
                    kb.TestCloseLibrary();
                    kb.TestClearLayers(); kb.TestApplyEffect("temperature"); Shot(dir, "02t-temperature-no-admin");
                    // the timer's number with its unit, the battery conditions, the attention box that may stay empty;
                    // then the volume meter's own panel
                    kb.TestAddTimerTrigger(); Shot(dir, "02u-trigger-timer");
                    kb.TestScrollTriggerEditorTo(TriggerKinds.ProgramInFront); Shot(dir, "02u2-trigger-attention");
                    // the scenario condition at the end: its choices are the values the scenario's driver
                    // declares (msi-ec's four on the reference machine), named in the language in use, dimmed without the rights
                    kb.TestScrollTriggerEditorTo(TriggerKinds.Scenario); Shot(dir, "02u3-trigger-scenario");
                    var scenarioNames = new List<string>();
                    foreach (string v in TriggerKinds.Choices(TriggerKinds.Scenario)) scenarioNames.Add(TriggerEditor.ChoiceText(TriggerKinds.Scenario, v));
                    string scenarioWhy;
                    Availability scenarioState = Capabilities.OfCondition(TriggerKinds.Scenario, out scenarioWhy);
                    _app.Store.Log("UI shots: the scenario condition offers " + (scenarioNames.Count > 0 ? string.Join(", ", scenarioNames.ToArray()) : "no value") + " - " + scenarioState + (scenarioWhy.Length > 0 ? " (" + scenarioWhy + ")" : ""));
                    // a saved value the driver here does not declare stays as saved in the editor's box
                    _app.Store.Log("UI shots: the scenario condition's box - " + TriggerEditor.TestUnknownChoice());
                    _app.Store.Log("UI shots: the rows of the timer design - " + kb.TestLayerRows);
                    kb.TestSelectLayerRow(0); Shot(dir, "02v-level-meter");
                    // a click on the empty room under the rows lets the layer go, and what is added then becomes
                    // the last row; then the one "Breathing" with the notes under Entrance / Exit animations (blue, and
                    // the new one that says they need the app's stream)
                    string letGo = kb.TestEmptyClickThenAdd(); Shot(dir, "02w-let-go-add-last");
                    _app.Store.Log("UI shots: a click on the list's empty room - " + letGo);
                    kb.TestClearLayers(); kb.TestApplyEffect("breathing"); Shot(dir, "02x-breathing");
                    kb.TestScrollParams(1000000); Pump(200); Shot(dir, "02x2-breathing-notes");
                    kb.TestClearLayers(); kb.TestApplyEffect("hwWave"); Shot(dir, "02x3-wave-center");   // the center's marker on the drawing
                    kb.TestClearLayers(); kb.TestApplyEffect("spiral"); Shot(dir, "02x4-spiral-center");
                    kb.TestAddCountdown(0); Shot(dir, "02x5-shortcut-guide");
                    kb.TestAddCountdown(1); Shot(dir, "02x6-countdown-trigger");
                    kb.TestAddCountdown(2); Shot(dir, "02x7-countdown");
                    // the controls: what was wrong there once, each with a check that stays
                    _app.Store.Log("UI shots: controls - a color list's remove button: " + ColorListEditor.TestRemoveButtonInside()
                        + "; a switch that needs rights the app has not, " + ParamPanel.TestUnavailableLetsGo() + "; a color row that needs them: "
                        + ParamPanel.TestBlockedNonSwitch() + "; Ctrl+click on a key twice quickly: " + kb.TestCtrlClickTwice());
                    // "Between the hours" with a text that is no range: the note under its box says so
                    kb.TestAddTimeRangeTrigger("10pm-7am"); Shot(dir, "02y-trigger-time-range");
                }
                catch (Exception ex) { _app.Store.Log("UI shots: sequence / groups FAILED: " + ex.Message); }
                kb.TestClearLayers(); Shot(dir, "03-keyboard-empty");
                DevicePage bar = DevicePageFor(ZoneIds.Bar);
                Navigate(bar); Shot(dir, "04-bar");
                bar.TestApplyEffect("hwWave"); Shot(dir, "04c-bar-wave-center");
                _app.Store.Log("UI shots: the bar page's right column - " + bar.TestRightColumn);
                using (var fb = new FrameEditor(ZoneInfo.Current(ZoneIds.Bar), null, delegate { return bar.TestViewScreenRect; }, null)) { using (ModalHost.Open(this, fb)) Shot(dir, "04b-frame-editor-bar"); fb.Close(); }
                Navigate(DevicePageFor(ZoneIds.Logo)); Shot(dir, "05-logo");
                SettingsPage sp = SettingsPageLazy();
                Navigate(sp); Shot(dir, "06-settings-general");
                sp.TestSelectTab(SettingsPage.TabHardware); Shot(dir, "06b-settings-hardware");
                ShotHardware(dir, sp, "06");
                ShotWelcome(dir, "06g"); Navigate(sp);
                sp.TestSelectTab(SettingsPage.TabAdvanced); Shot(dir, "07-settings-advanced");
                // the test color of the Color correction card: every zone shows it, and leaving the tab ends it
                sp.TestStartTestColor(); Pump(500); string tc = sp.TestTestColorState(); Shot(dir, "07b-settings-test-color");
                sp.TestSelectTab(SettingsPage.TabGeneral); Pump(100);
                _app.Store.Log("UI shots: the test color of Color correction - " + tc + "; after leaving its tab: " + (_app.Loop.TestColorActive ? "STILL ON" : "off"));
                sp.TestSelectTab(SettingsPage.TabProfiles); Shot(dir, "08-settings-profiles");
                // a per-app rule and a timed action whose profile was deleted - added for these pictures
                // and taken out after -: their rows say so, and the timed action's dialog selects no profile, its box naming
                // the one that is gone (the page reads the lists when it is shown)
                {
                    var goneRule = new AppRule(); goneRule.Process = "game.exe"; goneRule.Profile = "Old lights";
                    var goneEntry = new ScheduleEntry(); goneEntry.Time = "07:00"; goneEntry.Action = ScheduleEntry.ActionProfile; goneEntry.Value = "Old lights";
                    _app.Settings.AppRules.Add(goneRule); _app.Settings.Schedule.Add(goneEntry);
                    Navigate(_home); Navigate(sp); sp.TestSelectTab(SettingsPage.TabProfiles); sp.TestScrollHost.ScrollTo(1000000);
                    Shot(dir, "08f-settings-missing-profile");
                    ShotModal(dir, "41b-dialog-schedule-missing-profile", delegate { ScheduleDialog.Show(this, _app, goneEntry); });
                    _app.Settings.AppRules.Remove(goneRule); _app.Settings.Schedule.Remove(goneEntry);
                    sp.TestScrollHost.ScrollTo(0); Navigate(_home); Navigate(sp); sp.TestSelectTab(SettingsPage.TabProfiles);
                }
                // the Developers page: the diagnostics card first (a page of its own until then), the hardware
                // information, then scrolled to the raw console
                sp.TestSelectTab(SettingsPage.TabDevelopers); Shot(dir, "08d-settings-developers");
                sp.TestScrollHost.ScrollTo(1000000); Shot(dir, "08e-settings-developers-console"); sp.TestScrollHost.ScrollTo(0);
                ShotMapping(dir, sp, "08");
                ShotBench(dir, sp, "08");
                ShotEcTool(dir, sp, "08");
                sp.TestSelectTab(SettingsPage.TabAbout); Shot(dir, "08c-settings-about");
                // the same card in a development run (--dev): the installed copy's buttons gone, a note instead
                DevRun.Enabled = true; sp.RefreshInstallation(); Shot(dir, "08c2-settings-about-dev");
                DevRun.Enabled = false; sp.RefreshInstallation();
                Navigate(_setup); Shot(dir, "09-setup");
                // the dialogs live inside the window: the log viewer over the Developers page (its diagnostics card)
                Navigate(sp); sp.TestSelectTab(SettingsPage.TabDevelopers);
                using (var lv = new LogViewerDialog(_app))
                {
                    using (ModalHost.Open(this, lv)) Shot(dir, "10-log-viewer");
                    lv.Close();
                }
                // the tray menu: it had a tiny sub-menu arrow and a misaligned brightness row in it
                if (_tray != null)
                {
                    Bitmap mb = null;
                    LogCutOff("12-tray-menu", UiTest.Picture(this, delegate { mb = _tray.TestMenuSnapshot(); }));
                    using (mb) if (mb != null) mb.SavePng(System.IO.Path.Combine(dir, "12-tray-menu.png"));
                }
                // a laptop without its light strip's controller - the pictured reference machine without the
                // controller of its bar + logo: the home page with the keyboard alone, the keyboard page without "Copy
                // design to…", the color correction without the bar / logo rows, the setup page read again
                // (TestRecheck: its panels show each device's own status, which the pretence does not change). Then the
                // controller "shows up" again, as it does at boot
                ILightingDevice barDevice = _app.Loop.DeviceOf(ZoneIds.Bar);   // the device of the bar (and of the logo)
                _app.TestSetPresent(barDevice, false);
                UpdateDeviceStatus();
                Navigate(_home); Shot(dir, "13-no-strip-home");
                Navigate(kb); Shot(dir, "13b-no-strip-keyboard");
                Navigate(sp); sp.TestSelectTab(SettingsPage.TabAdvanced); Shot(dir, "13c-no-strip-settings");
                Navigate(_setup); _setup.TestRecheck(); Shot(dir, "13d-no-strip-setup");
                _app.TestSetPresent(barDevice, true);
                UpdateDeviceStatus();
                Navigate(_home); Shot(dir, "13e-strip-controller-back-home");
                // a controller plugged in after the start: the strip offers a restart (the shots find none by
                // themselves - they look at no hardware - so the message is set as the device change would set it)
                // (named as the device change would name it: by the driver package of a controller - the first zone's here)
                string firstKey = _app.ZoneDevices().Count > 0 ? RgbAppContext.KeyOf(_app.ZoneDevices()[0]) : "";
                Package firstDriver = _app.Packages.Find(firstKey.IndexOf('@') > 0 ? firstKey.Substring(0, firstKey.IndexOf('@')) : firstKey);
                _newControllers = L.F("New lighting controller: {0}. Restart the app to use it.", firstDriver != null ? firstDriver.DisplayName(L.Code) : "?");
                UpdateDeviceStatus();
                Shot(dir, "13f-new-controller-strip");
                _app.Store.Log("UI shots: the strip for a new controller - button \"" + _bannerRetry.Text + "\"" + (_bannerShown ? "" : " (NOT SHOWN)"));
                _newControllers = null; UpdateDeviceStatus();   // the strip goes back to "Retry"
                // the views of the zone shapes the reference machine does not have, built from packages made here: with
                // the generic keyboard (keyboard-generic), then with the machine's own keys drawn without their picture
                {
                    string gerr;
                    ShotViewGallery(dir, "14-view-gallery", DevicePackages.Zone(DevicePackages.GenericKeyboard(PackageStore.BuiltIn, null), DevicePackages.KeyboardZoneId(DevicePackages.GenericKeyboard(PackageStore.BuiltIn, null)), ProgramLimits.Model, out gerr));
                    ShotViewGallery(dir, "14b-view-gallery-drawn", KeyboardWithoutPicture());
                    ShotPointViews(dir, "14c-view-points");   // a lamp without a picture, a lid with a light logo
                }
                // the explain mode: the intro under the question mark, then the pinned explanation of the keyboard page's Mode box
                Navigate(kb);
                // the color themes, open under an effect's color list
                kb.TestApplyEffect("fireflies");
                ColorListEditor many = kb.TestColorList;
                _app.Settings.ColorThemes.Add(new ColorTheme { Name = "My evening", Colors = new List<string> { "#4000ff", "#ff0040", "#ff8000" } });
                many.OpenThemes(); Shot(dir, "11j-color-themes"); many.CloseThemes();
                _app.Settings.ColorThemes.Clear();
                kb.TestUndo();
                Explain.Toggle(this, _help); Shot(dir, "11-explain-intro");
                Explain.TestPin(kb.TestModeControl); Shot(dir, "11b-explain-pinned");
                // the layer toolbar's Add and Move up buttons, pinned: their texts say where a new layer
                // goes and how a step of a sequence moves (the keys' version here, the LEDs' on the bar below)
                Explain.TestPin(kb.TestAddButton); Shot(dir, "11f-explain-add");
                Explain.TestPin(kb.TestUpButton); Shot(dir, "11g-explain-move-up");
                // a choice of an open list explains itself: the Apply-to box's "No key"
                kb.TestTargetBox.Open();
                DarkListView choices = kb.TestTargetBox.TestOpenList;
                Rectangle third = choices == null ? Rectangle.Empty : choices.RowBounds(2);
                string choice = third.IsEmpty ? null : Explain.TestPinAt(choices, new Point(third.X + third.Width / 2, third.Y + third.Height / 2));
                Shot(dir, "11i-explain-choice");
                _app.Store.Log("UI shots: explain mode on an open list's choice - \"" + choice + "\"" + (choice == L.T("No key") ? "" : " - THE CHOICE DOES NOT EXPLAIN ITSELF"));
                DropDown.CloseOpen();
                // the H of a row explains itself: pointing at it showed the whole list's explanation
                kb.TestOpenLibrary();
                string onText = kb.TestExplainLibraryBadge(false), onMark = kb.TestExplainLibraryBadge(true);
                Shot(dir, "11c-explain-h-mark");
                _app.Store.Log("UI shots: explain mode in the effect list - on a row's text: \"" + onText + "\", on its H: \"" + onMark + "\"" + (onMark != null && onMark != onText ? "" : " - THE MARK DOES NOT EXPLAIN ITSELF") + (onText != null && onText != L.T("Effect list") ? "" : " - THE EFFECT DOES NOT EXPLAIN ITSELF, WRONG"));
                kb.TestCloseLibrary();
                // the pages' own words on the other zones, pinned: the strip's live view speaks of
                // LEDs and the single light's of its light - until then they said keys and "the lid logo"
                Navigate(bar); Explain.TestPin(bar.LiveView); Shot(dir, "11d-explain-bar-view");
                Explain.TestPin(bar.TestAddButton); Shot(dir, "11h-explain-bar-add");
                DevicePage point = DevicePageFor(ZoneIds.Logo);
                if (point != null) { Navigate(point); Explain.TestPin(point.LiveView); Shot(dir, "11e-explain-logo-view"); }
                Explain.Deactivate();
                // the dialogs that wait for an answer were in no shot until now: each one is opened the way
                // the app opens it, photographed from a timer inside its own message loop (texts that do not fit and
                // controls that overlap are logged with the shot, like everywhere else), and cancelled
                Navigate(sp);
                ShotModal(dir, "40-dialog-rule", delegate { string a, b = null; RuleDialog.Show(this, _app, "notepad.exe", out a, ref b); });
                ShotModal(dir, "41-dialog-schedule", delegate { ScheduleDialog.Show(this, _app, null); });
                // the app's own questions, from where the app asks them: a prompt, a pick among the zones
                // and a choice - they were made-up English texts, never the real sentences or their translations
                ShotModal(dir, "42-dialog-prompt", delegate { DevicePage.AskAnimationName(this); });
                ShotModal(dir, "42c-dialog-uninstall", delegate { ToggleSwitch data; using (DialogPanel d = Dialogs.UninstallPanel(out data)) ModalHost.Run(this, d); });
                foreach (Updates.From from in new[] { Updates.From.Download, Updates.From.Deb })
                    ShotModal(dir, "42d-dialog-update-" + from, delegate
                    {
                        var r = new Updates.Release { Version = "1.0.2", Page = Updates.ReleasesPage, File = Updates.ReleasesPage, Notes = "## 1.0.2\n### Added\n- A new effect, **Aurora**, for keyboards and light bars.\n- The lights of one more laptop\n  ([the list of controllers](docs/guides/controllers.md)).\n\n### Fixed\n- The lid logo stayed dark after a sleep.\n## 1.0.1\n### Fixed\n- A profile's hotkey was heard twice.\n" };
                        using (var d = new UpdateDialog(_app, r, from)) ModalHost.Run(this, d);
                    });
                ShotModal(dir, "42e-dialog-link", delegate { using (var d = new LinkDialog(DeviceReport.Form, DeviceReport.Form.Replace(Installer.DeveloperAccount, "new-user-name"))) ModalHost.Run(this, d); });
                ShotModal(dir, "42f-dialog-link-updates", delegate { using (var d = new LinkDialog(Link.NewVersions.Shown(Updates.ReleasesApi), "https://codeberg.org/new-user-name/rgb-manager-for-msi-laptops/releases")) ModalHost.Run(this, d); });
                ShotModal(dir, "42g-dialog-link-why", delegate { Dialogs.Message(this, L.T("More information"), LinkDialog.Why); });
                ShotModal(dir, "42b-dialog-license", delegate { using (var d = new TextDialog(L.T("License"), Assets.License)) ModalHost.Run(this, d); });
                ShotModal(dir, "42b2-dialog-third-party", delegate { using (var d = new TextDialog(L.T("Third-party licenses"), TextDialog.Plain(Assets.ThirdParty))) ModalHost.Run(this, d); });
                {
                    var zoneNames = new List<string>();
                    foreach (ZoneInfo z in _app.Loop.Zones) zoneNames.Add(ZoneText.Label(z));
                    ShotModal(dir, "43-dialog-pick", delegate { DevicePage.AskCopyTarget(this, zoneNames.ToArray()); });
                }
                Navigate(kb);
                // the settings panel of EVERY effect, on the keyboard's and the bar's
                // page: painted once each so that the text check sees every label, value and note (no pictures saved)
                {
                    int panels = 0, flagged = 0;
                    foreach (DevicePage page in new DevicePage[] { kb, bar })
                    {
                        Navigate(_home); Navigate(page);
                        foreach (IEffect fx in EffectRegistry.For(page.Zone.Type))
                        {
                            if (fx.Id == "frames") continue;   // applying it opens the frame editor and waits for an answer (the editor has shots of its own)
                            page.TestClearLayers(); page.TestApplyEffect(fx.Id);
                            for (int i = 0; i < 2; i++) Application.DoEvents();
                            string cut = PaintAway(), lay = UiTest.CheckLayout(this);
                            panels++;
                            if (cut.Length > 0 || lay.Length > 0) { flagged++; _app.Store.Log("UI shots: panel of " + fx.Id + " [" + page.ZoneId + "]:\r\n" + (cut + lay).TrimEnd()); }
                        }
                        page.TestClearLayers();
                    }
                    // ...and the effect list itself from its first row to its last, a page at a time (a list paints the rows in sight only)
                    foreach (DevicePage page in new DevicePage[] { kb, bar })
                    {
                        Navigate(_home); Navigate(page); page.TestOpenLibrary();
                        for (int guard = 0; guard < 60; guard++)
                        {
                            for (int i = 0; i < 2; i++) Application.DoEvents();
                            string cut = PaintAway();
                            if (cut.Length > 0) { flagged++; _app.Store.Log("UI shots: effect list [" + page.ZoneId + "]:\r\n" + cut.TrimEnd()); }
                            if (!page.TestPageLibrary()) break;
                        }
                        page.TestCloseLibrary();
                    }
                    _app.Store.Log("UI shots: effect panels painted: " + panels + ", with a text that does not fit or an overlap: " + flagged);
                }
                // the movements, which this instance does not show otherwise: every kind of page transition
                // as pictures of three moments, then run for real and measured (frames, cost, the longest gap)
                Motion.TestForce = true;
                // The flights are judged with lights that MOVE on every zone: a part of a view that a transition
                // shows as a still - the bar's reflection did once - is the same in every picture while the
                // lights stand still, and the landing check below found nothing wrong with it for four versions.
                // The tour walks the standard zones by id, in the order it always had (keyboard,
                // bar, logo); the enum it named them by went.
                foreach (string zk in ZoneIds.Standard)
                {
                    DevicePage zp = DevicePageFor(zk);
                    Navigate(zp); PageTransition.FinishAll(null); Pump(150);
                    zp.TestClearLayers(); zp.TestApplyEffect("rainbowWave"); Pump(100);
                    zp.Save(); Pump(200);
                }
                Navigate(_home); PageTransition.FinishAll(null); Pump(500);
                TestTransition(dir, "20-hero-home-to-keyboard", delegate { Navigate(kb); });
                TestTransition(dir, "21-hero-keyboard-to-home", delegate { Navigate(_home); });
                TestTransition(dir, "22-hero-home-to-bar", delegate { Navigate(bar); });
                TestTransition(dir, "23-slide-bar-to-settings", delegate { Navigate(sp); });
                TestTransition(dir, "24-tab-general-to-about", delegate { sp.TestClickTab(SettingsPage.TabAbout); });
                TestTransition(dir, "25-slide-settings-to-home", delegate { Navigate(_home); });
                DevicePage logo = DevicePageFor(ZoneIds.Logo);
                TestTransition(dir, "25b-hero-home-to-logo", delegate { Navigate(logo); });
                TestTransition(dir, "25c-hero-logo-to-home", delegate { Navigate(_home); });
                using (DialogPanel q = Dialogs.TestQuestion(L.T("Unsaved changes"), L.Sentence(L.F("The {0} design has unsaved changes. Save them to the device and the profile?", L.T("keyboard"))), new[] { L.T("Save"), L.T("Don't save"), L.T("Cancel") }))
                {
                    ModalHost mh = null;
                    TestTransition(dir, "26-question-opens", delegate { mh = ModalHost.Open(this, q); });
                    TestTransition(dir, "27-question-closes", delegate { mh.Dispose(); });
                    q.Close();
                }
                Navigate(kb); PageTransition.FinishAll(null); Pump(200);
                TestTransition(dir, "28-library-opens", delegate { kb.TestOpenLibrary(); });
                TestTransition(dir, "29-library-closes", delegate { kb.TestCloseLibrary(); });
                // thirty page changes in a row, each one cut short by the next: one transition runs at most, and none is left over
                for (int i = 0; i < 10; i++) { Navigate(_home); Navigate(sp); Navigate(kb); }
                PageTransition.FinishAll(null); Pump(300);
                int layers = 0; foreach (Control c in _pageHost.Controls) if (c is PageTransition) layers++;
                _app.Store.Log("UI shots: after 30 page changes in a row - " + (PageTransition.IsRunning || layers > 0 ? layers + " transition layers LEFT OVER" : "no transition is left over"));
                // the small movements: a card's border on its way into the hover look and there, a switch's knob on
                // its way
                Navigate(_home); PageTransition.FinishAll(null);
                {
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    _home.TestHoverCard(ZoneIds.Keyboard, true);
                    while (sw.ElapsedMilliseconds < 70) Application.DoEvents();
                    SaveShot(dir, "30-card-hover-on-its-way");
                    while (sw.ElapsedMilliseconds < 700) Application.DoEvents();
                    SaveShot(dir, "31-card-hover-there");
                    _home.TestHoverCard(ZoneIds.Keyboard, false);
                    long t1 = sw.ElapsedMilliseconds;
                    while (sw.ElapsedMilliseconds < t1 + 900) Application.DoEvents();
                    Navigate(sp); PageTransition.FinishAll(null);
                    sp.TestFlipSwitch();
                    sw.Restart();
                    while (sw.ElapsedMilliseconds < 60) Application.DoEvents();
                    SaveShot(dir, "32-switch-on-its-way");
                    while (sw.ElapsedMilliseconds < 600) Application.DoEvents();
                    sp.TestFlipSwitch();
                    while (sw.ElapsedMilliseconds < 1200) Application.DoEvents();
                }
                // A zone page that is away must follow what happens to its design (a page whose design did not
                // change is no longer rebuilt when it is shown): a design committed from elsewhere, another profile - read
                // again at the visit, or before it in a quiet moment (ReloadIfStale).
                try
                {
                    Navigate(_home); PageTransition.FinishAll(null); Pump(100);
                    // an installation starts with one profile: a second one with the same design, or there is no other to go to below
                    string unsaved;
                    if (_app.Store.ListProfiles().Count < 2) _app.SaveProfileAs("Tour", out unsaved);
                    string rows0 = kb.TestLayerRows;
                    DeviceDesign other = _app.GetDesign(ZoneIds.Keyboard);
                    other.Layers.Clear();
                    IEffect br = EffectRegistry.Get("breathing");
                    var nl = new Layer(); nl.EffectId = br.Id; nl.Params = EffectParams.Defaults(br.Params);
                    other.Layers.Add(nl);
                    _app.CommitDesign(ZoneIds.Keyboard, other);
                    bool staleAfterCommit = kb.IsStale;
                    Navigate(kb); PageTransition.FinishAll(null); Pump(100);
                    string rows1 = kb.TestLayerRows;
                    bool okCommit = staleAfterCommit && rows1 == EffectRegistry.Summarize(nl) && rows1 != rows0;
                    Navigate(_home); PageTransition.FinishAll(null); Pump(100);
                    string now = _app.CurrentProfileName, next = null;
                    foreach (string n in _app.Store.ListProfiles()) if (!string.Equals(n, now, StringComparison.OrdinalIgnoreCase)) { next = n; break; }
                    bool okProfile = false; string rows2 = "";
                    if (next != null)
                    {
                        _app.ApplyProfile(next);
                        bool staleAfterProfile = kb.IsStale;
                        kb.ReloadIfStale();   // what a quiet moment does
                        List<Layer> top = _app.GetDesign(ZoneIds.Keyboard).Layers;
                        Navigate(kb); PageTransition.FinishAll(null); Pump(100);
                        rows2 = kb.TestLayerRows;
                        okProfile = staleAfterProfile && !kb.IsStale && top.Count > 0 && rows2.Length > 0 && rows2 != rows1;
                    }
                    _app.Store.Log("UI shots: a zone page that is away follows its design - a design committed from elsewhere: " + (okCommit ? "ok" : "WRONG (\"" + rows0 + "\" -> \"" + rows1 + "\")")
                                 + "; another profile (" + next + "): " + (okProfile ? "ok" : "WRONG (\"" + rows2 + "\")"));
                }
                catch (Exception ex) { _app.Store.Log("UI shots: a zone page that is away follows its design - FAILED: " + ex.Message); }
                // the window's own key handling and housekeeping tick, which no self-test reaches
                // (this window is made by the shots alone): Ctrl+S on a zone page is taken whole - its character went on to
                // the focused box -, and the tick runs while the window is shown alone - it ticked five times a second in
                // the tray. Last of the tour: the window is hidden for a moment
                try
                {
                    Navigate(kb); PageTransition.FinishAll(null); Pump(100);
                    var ctrlS = new KeyEventArgs(Keys.Control | Keys.S);
                    OnKeyDown(ctrlS);
                    bool tickShown = _previewTimer.Enabled;
                    Hide(); Pump(50);
                    bool tickHidden = _previewTimer.Enabled;
                    Show(); Pump(50);
                    bool tickBack = _previewTimer.Enabled;
                    _app.Store.Log("UI shots: the window's keys and tick - Ctrl+S on a zone page taken with its character: " + (ctrlS.Handled && ctrlS.SuppressKeyPress ? "yes" : "NO")
                                 + "; the housekeeping tick shown / hidden / shown again: " + (tickShown ? "on" : "OFF") + " / " + (tickHidden ? "ON" : "off") + " / " + (tickBack ? "on" : "OFF"));
                }
                catch (Exception ex) { _app.Store.Log("UI shots: the window's keys and tick - FAILED: " + ex.Message); }
                Motion.TestForce = false;
                _app.Store.Log("UI shots written to " + dir);
            }
            catch (Exception ex)
            {
                string all = ex.ToString();
                _app.Store.Log("UI shots: STOPPED BY " + (all.Length > 900 ? all.Substring(0, 900) : all));   // with the place it came from (a bare message said nothing)
                Environment.ExitCode = 5;   // a stopped run says so to the script that started it; it ended with 0 before
            }
            ExitApplication();
        }

        /// <summary>
        /// --ui-window: the changes a user makes most, in the window on the screen and at its pace. The log has how many frames
        /// each movement showed and the longest time between two (PageTransition.LastReport), and how many a second the live view
        /// and a fading button get.
        /// </summary>
        public void StartWindowCheck()
        {
            var t = new Timer { Interval = 4000 };
            t.Tick += delegate
            {
                t.Dispose();
                try { NoteMemory("in the tray, before any window"); Show(); RunWindowCheck(); }
                catch (Exception ex) { _app.Store.Log("UI window: STOPPED BY " + ex); Environment.ExitCode = 5; }
                ExitApplication();
            };
            t.Start();
        }

        void NoteMemory(string when)
        {
            using (var me = System.Diagnostics.Process.GetCurrentProcess())
                _app.Store.Log("UI window: memory " + when + " - " + me.WorkingSet64 / 1048576 + " MB in use, " + me.PrivateMemorySize64 / 1048576 + " MB of its own; the app's objects " + GC.GetTotalMemory(false) / 1048576 + " MB");
        }

        void RunWindowCheck()
        {
            Action<int> wait = delegate(int ms) { var sw = System.Diagnostics.Stopwatch.StartNew(); Application.RunUntil(delegate { return sw.ElapsedMilliseconds >= ms; }); };
            Action<string, int> pace = delegate(string what, int ms)
            {
                int from = FramesShown; var sw = System.Diagnostics.Stopwatch.StartNew();
                wait(ms);
                _app.Store.Log("UI window: " + what + " - " + ((FramesShown - from) / sw.Elapsed.TotalSeconds).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " frames a second");
            };
            Motion.TestForce = true;
            _app.Settings.PreviewFps = 60;
            wait(1200);
            _app.Store.Log("UI window: inside " + Width + " x " + Height + ", scale " + Host.Scale + ", work area " + Host.WorkingArea.Width + " x " + Host.WorkingArea.Height);
            DevicePage kb = DevicePageFor(ZoneIds.Keyboard);
            kb.TestClearLayers(); kb.TestApplyEffect("rainbowWave"); kb.Save();
            pace("the start page with moving lights", 1500);
            Action<string, Action> move = delegate(string what, Action change)
            {
                PageTransition.LastReport = "no transition";
                change(); wait(900);
                _app.Store.Log("UI window: " + what + " - " + PageTransition.LastReport);
            };
            SettingsPage sp = SettingsPageLazy();
            for (int round = 0; round < 2; round++)
            {
                move("start page to keyboard", delegate { Navigate(kb); });
                move("keyboard to settings", delegate { Navigate(sp); });
                move("settings tab", delegate { sp.TestClickTab(SettingsPage.TabAdvanced); });
                move("settings to start page", delegate { Navigate(_home); });
            }
            Navigate(kb); wait(900);
            pace("the keyboard's page with moving lights", 1500);
            kb.TestOpenLibrary(); wait(800);
            for (int i = 0; i < 6; i++) { Wheel(new Point(Theme.S(120), Theme.S(300)), -120); wait(60); }
            pace("the effect list scrolling", 400);
            kb.TestCloseLibrary(); wait(600);
            Motion.TestForce = false;
            NoteMemory("with the window open");
            Hide(); wait(5000);
            NoteMemory("in the tray again");
            var back = System.Diagnostics.Stopwatch.StartNew();
            int shown = FramesShown;
            Show();
            Application.RunUntil(delegate { return FramesShown > shown; });
            _app.Store.Log("UI window: shown again after " + back.ElapsedMilliseconds + " ms");
            wait(1000);
        }

        /// <summary>UI shots: the header's symbol at four brightnesses, as a sun and as a screen; and what a short and a long press of it do.</summary>
        void ShotSun(string dir, string name)
        {
            using (var f = new Form { BackColor = Theme.Panel, ClientSize = Theme.SZ(4 * 50, 2 * 46) })
            {
                double[] levels = { 1, 0.5, 0.1, 0 };
                for (int i = 0; i < 8; i++) f.Controls.Add(new SunIcon { Level = levels[i % 4], Follows = i >= 4, Location = new Point(Theme.S(10 + 50 * (i % 4)), Theme.S(8 + 46 * (i / 4))) });
                f.Show(); Application.DoEvents();
                using (var b = new Bitmap(f.Width, f.Height)) { f.DrawToBitmap(b, f.ClientRectangle); b.SavePng(System.IO.Path.Combine(dir, name + ".png")); }
                f.Close();
            }
            var said = new List<string>();
            Func<string> state = delegate { return (_app.MasterBrightness > 0 ? "on" : "off") + (_app.Settings.MasterFollowsScreen ? ", follows the screen" : "") + (_sun.Follows ? ", a screen" : ", a sun"); };
            Point at = _sun.PointToWindow(new Point(_sun.Width / 2, _sun.Height / 2));
            Action<int> press = delegate(int ms) { MouseMoved(at); MousePressed(at, MouseButtons.Left); Pump(ms); if (ms > 600) said.Add("still held: " + state()); MouseReleased(at, MouseButtons.Left); Pump(50); said.Add(ms + " ms: " + state()); };
            press(900); press(900); press(60); press(60);
            _app.Store.Log("UI shots: the sun held and clicked - " + string.Join(" | ", said.ToArray()));
        }

        /// <summary>UI shots: a click in the middle of a control, as the mouse does it; false when something lies over that place.</summary>
        bool TestClick(Control c)
        {
            Point p = c.PointToWindow(new Point(c.Width / 2, c.Height / 2));
            if (At(p) != c) return false;
            MouseMoved(p); MousePressed(p, MouseButtons.Left); MouseReleased(p, MouseButtons.Left);
            Application.DoEvents();
            return true;
        }

        /// <summary>UI shots: `open` shows a dialog and waits for its answer; a timer inside that wait takes the picture and cancels the dialog.</summary>
        void ShotModal(string dir, string name, Action open)
        {
            var t = new Timer();
            t.Interval = 350;
            t.Tick += delegate
            {
                t.Stop();
                try { for (int i = 0; i < 3; i++) Application.DoEvents(); SaveShot(dir, name); } catch (Exception ex) { _app.Store.Log("UI shots: " + name + ": " + ex.Message); }
                ModalHost.CancelAll(this);
            };
            t.Start();
            try { open(); } catch (Exception ex) { _app.Store.Log("UI shots: " + name + ": " + ex.Message); }
            t.Stop(); t.Dispose();
        }

        /// <summary>
        /// UI shots: starts a change that comes with a transition, saves the transition's picture at a quarter, a half
        /// and three quarters of its way, then lets it run and logs how it went (PageTransition.LastReport).
        /// </summary>
        void TestTransition(string dir, string name, Action change)
        {
            PageTransition.LastReport = "no transition";
            change();
            PageTransition t = PageTransition.TestCurrent;
            if (t != null)
                foreach (int pc in new int[] { 25, 50, 75 })
                    using (Bitmap b = t.TestFrame(pc / 100.0))
                        if (b != null) b.SavePng(System.IO.Path.Combine(dir, name + "-" + pc + ".png"));
            // the queue is served without a pause, like the real message loop serves it (Pump sleeps between its rounds)
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < 800) Application.DoEvents();
            _app.Store.Log("UI shots: " + name + " - " + PageTransition.LastReport);
        }

        /// <summary>UI shots: lets the message loop (timers, repaints queued by the render thread) run for a while.</summary>
        static void Pump(int ms)
        {
            // a span on a Stopwatch: a wall-clock deadline waits longer when the clock is set back
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < ms) { Application.DoEvents(); System.Threading.Thread.Sleep(5); }
        }

        /// <summary>UI shots: a picture of this very moment (no settling time) - an animation caught part-way.</summary>
        void ShotNow(string dir, string name)
        {
            if (_current != null) { try { _current.UpdatePreview(); } catch { } }
            Application.DoEvents();
            SaveShot(dir, name);
        }

        /// <summary>
        /// UI shots: the strip for a file of the data folder that cannot be saved - settings.json
        /// made read-only here - and the message its Details button opens; then the file is made writable again and saved,
        /// which takes the notice away. On a machine whose controllers are there (the simulator's): the strip says what
        /// the devices lack first, and without hardware the reference machine's are never there.
        /// </summary>
        void ShotStoreNotice(string dir, string prefix)
        {
            string settingsFile = System.IO.Path.Combine(_app.Store.DataDir, AppStore.SettingsFileName);
            _app.Store.SaveSettings();   // (the file is there)
            System.IO.FileAttributes was = System.IO.File.GetAttributes(settingsFile);
            System.IO.File.SetAttributes(settingsFile, was | System.IO.FileAttributes.ReadOnly);
            try
            {
                _app.Store.SaveSettings();
                UpdateBanner();
                Navigate(_home); Shot(dir, prefix + "b-store-notice-strip");
                _app.Store.Log("UI shots: the strip for a settings file that cannot be saved - \"" + _bannerText.Text + "\", button \"" + _bannerRetry.Text + "\"" + (_bannerShown ? "" : " (NOT SHOWN)"));
                ShotModal(dir, prefix + "c-store-notice-details", delegate { _bannerRetry.PerformClick(); });
            }
            finally { System.IO.File.SetAttributes(settingsFile, was); }
            _app.Store.SaveSettings();
            UpdateBanner();
            _app.Store.Log("UI shots: the strip after the settings were saved again - " + (_bannerShown ? "\"" + _bannerText.Text + "\" (STILL SHOWN)" : "gone"));
        }

        /// <summary>
        /// UI shots of another laptop (--ui-machine): the pages as they are built from the zones recognition
        /// found there - the start page with its cards, every zone's page and its effect list, the settings, the setup
        /// check - with the zones logged, so the pictures can be checked against what the machine has.
        /// </summary>
        void RunMachineTour(string dir)
        {
            var zones = new List<string>();
            foreach (ZoneInfo z in _app.Loop.Zones) zones.Add(z.Id + " (" + z.Type + ", " + (z.Package != null ? z.Package.Id : "-") + ", " + z.Leds.Length + " LEDs)");
            _app.Store.Log("UI shots: machine " + UiTest.Machine + " - zones: " + string.Join(", ", zones.ToArray()));
            Shot(dir, "m01-home");
            ShotStoreNotice(dir, "m01");
            int n = 2;
            DevicePage first = null;
            foreach (ZoneInfo z in _app.Loop.Zones)
            {
                DevicePage page = DevicePageFor(z.Id);
                if (page == null) continue;
                if (first == null) first = page;
                string name = "m" + n.ToString("00", System.Globalization.CultureInfo.InvariantCulture) + "-" + z.Id.Replace('#', '-');
                Navigate(page); Shot(dir, name);
                page.TestOpenLibrary(); Shot(dir, name + "-library");
                // the effects drawn key by key, grayed out where the keys light in zones
                if (page.TestScrollLibraryToGrayed()) Shot(dir, name + "-library-grayed");
                _app.Store.Log("UI shots: effect list of " + z.Id + ":\r\n" + page.TestLibraryDump().TrimEnd());
                page.TestCloseLibrary();
                // the page's words for this zone and its device, pinned in the explain mode: the Mode
                // box (what the device keeps, or that it keeps nothing) and the live view (keys on a keyboard, LEDs elsewhere)
                Explain.Toggle(this, _help);
                Explain.TestPin(page.TestModeControl); Shot(dir, name + "-explain-mode");
                Explain.TestPin(page.LiveView); Shot(dir, name + "-explain-view");
                Explain.Deactivate();
                n++;
            }
            if (first != null)
            {
                // what the first zone makes of a layer it cannot show (kept, marked, left out), and the
                // conditions a trigger offers on this machine (a made-up one has none of this machine's signal drivers'
                // readings, except the ones --ui-machine driver: names)
                Navigate(first);
                _app.Store.Log("UI shots: unsupported layer on " + first.ZoneId + ": " + first.TestAddUnsupportedLayer());
                Shot(dir, "m" + n.ToString("00", System.Globalization.CultureInfo.InvariantCulture) + "-unsupported-layer"); n++;
                first.TestAddTrigger();
                Shot(dir, "m" + n.ToString("00", System.Globalization.CultureInfo.InvariantCulture) + "-trigger"); n++;
                first.TestScrollTriggerEditor();
                Shot(dir, "m" + n.ToString("00", System.Globalization.CultureInfo.InvariantCulture) + "-trigger-end"); n++;
                first.TestClearLayers();
            }
            SettingsPage sp = SettingsPageLazy();
            Navigate(sp); sp.TestSelectTab(SettingsPage.TabHardware); Shot(dir, "m" + n.ToString("00", System.Globalization.CultureInfo.InvariantCulture) + "-settings-hardware"); n++;
            ShotHardware(dir, sp, "m" + n.ToString("00", System.Globalization.CultureInfo.InvariantCulture)); n++;
            sp.TestSelectTab(SettingsPage.TabGeneral); Shot(dir, "m" + n.ToString("00", System.Globalization.CultureInfo.InvariantCulture) + "-settings-general");
            if (first != null) { sp.TestSelectTab(SettingsPage.TabAdvanced); Shot(dir, "m" + (n + 1).ToString("00", System.Globalization.CultureInfo.InvariantCulture) + "-settings-advanced"); }   // (a laptop without lights has no such page)
            sp.TestSelectTab(SettingsPage.TabDevelopers); Shot(dir, "m" + (n + 1).ToString("00", System.Globalization.CultureInfo.InvariantCulture) + "b-settings-developers");
            ShotMapping(dir, sp, "m" + (n + 1).ToString("00", System.Globalization.CultureInfo.InvariantCulture));
            ShotBench(dir, sp, "m" + (n + 1).ToString("00", System.Globalization.CultureInfo.InvariantCulture));
            ShotEcTool(dir, sp, "m" + (n + 1).ToString("00", System.Globalization.CultureInfo.InvariantCulture));
            Navigate(_setup); Shot(dir, "m" + (n + 2).ToString("00", System.Globalization.CultureInfo.InvariantCulture) + "-setup");
            ShotWelcome(dir, "m" + (n + 3).ToString("00", System.Globalization.CultureInfo.InvariantCulture));
            // the setup in front of the start page, as a first start has it: the settings open, the house comes back to it
            _setupMode = true;
            string at = "";
            TestClick(_navSettings); at += _current == sp ? "the settings open" : "the settings DO NOT OPEN";
            TestClick(_navHome); at += _current == _setup ? ", the house leads back to it" : ", the house DOES NOT lead back to it";
            Navigate(_home); at += _current == _setup ? ", the start page stays closed" : ", the start page OPENS";
            _setupMode = false;
            _app.Store.Log("UI shots: while the setup is shown " + at);
            // the first start's welcome stands there in the same way, until it is finished or skipped
            _welcomeOpen = true; Navigate(WelcomePageLazy()); at = "";
            TestClick(_navSettings); at += _current == sp ? "the settings open" : "the settings DO NOT OPEN";
            TestClick(_navHome); at += _current == _welcome ? ", the house leads back to it" : ", the house DOES NOT lead back to it";
            Navigate(_home); at += _current == _welcome ? ", the start page stays closed" : ", the start page OPENS";
            WelcomeDone(); at += ", after it the " + (_current == _setup ? "setup page" : _current == _home ? "start page" : "WELCOME STAYS") + (_welcomeOpen ? ", STILL IN FRONT" : "");
            _setupMode = false;
            _app.Store.Log("UI shots: while the welcome is shown " + at);
            // the reading sources as Hardware information shows them - a signal driver named in --ui-machine
            // driver:<id> included: its author had no picture of its line (below the fold) and no log of it
            _app.Store.Log("UI shots: reading sources - " + SignalBus.Diagnostics().Replace("\r", "").Replace("\n", " | "));
        }

        /// <summary>
        /// UI shots: the EC dump tool on a simulated memory - the shots never read the real controller -
        /// as it opens, then after two reads of "Fan boost off", the bit switched, two reads of "Fan boost on", the
        /// changed byte chosen and added to the map as the fan boost (where the map's driver is loaded: it names the
        /// signals), then the dialog of "A reading of its own" and one added. The changes, the map's problems and its
        /// package.json are logged. The settings page is on its Developers tab when this is called.
        /// </summary>
        void ShotEcTool(string dir, SettingsPage sp, string prefix)
        {
            EcDumpTool.TestForgetSessions();
            try
            {
                var mem = new SimulatedMemory(0x68);   // a byte that moves by itself as a temperature does (the shots choose it)
                ModalHost host;
                // the map is written for the driver the built-in EC maps are for (the app names no driver of its own)
                string ecDriver = null;
                foreach (Package map in _app.Packages.OfType(PackageTypes.EcMap)) { ecDriver = map.RequiresDriver; if (!string.IsNullOrEmpty(ecDriver)) break; }
                EcDumpTool t = sp.TestOpenEcTool(mem, ecDriver ?? "", out host);
                using (t)
                using (host)
                {
                    Pump(150);
                    Shot(dir, prefix + "o-ec-tool");
                    bool boxOnPage = t.TestStateBoxOnPage;
                    string off = L.T("Fan boost off"), on = L.T("Fan boost on");
                    // the simulated memory knows no machine: the shots choose the switch's byte themselves -
                    // bit 7 of 0x98, off before the first read and on after it
                    mem.Set(0x98, 0x02);
                    t.TestReadNow(off); t.TestReadNow(off);
                    mem.Set(0x98, 0x82);
                    t.TestReadNow(on);
                    // the last read as "Read now" does it: on the worker, the page told when it is over
                    t.TestStartRead(on);
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    while (t.TestReading && sw.ElapsedMilliseconds < 5000) Pump(20);
                    string progress = t.TestProgressText + (t.TestReading ? " (STILL READING)" : "");
                    t.TestSelectAddress(0x98);
                    t.TestChooseSignal(SignalNames.CoolerBoost);
                    bool added = t.TestAddEntry(), ownAdded = false;
                    Pump(100);
                    Shot(dir, prefix + "p-ec-tool-compare");
                    // the tool offers the signals of the map's driver only: on a made-up machine without that driver
                    // it offers none, and no entry can be made - what it should do there, not a failure
                    bool driverHere = false;
                    foreach (ISignalDriver d in SignalBus.Drivers) if (SignalDrivers.SafeId(d) == ecDriver) driverHere = true;
                    // "A reading of its own": its dialog, then the byte that moves by itself added as one - the map
                    // logged below declares it
                    Func<Reading> made; Func<ShortcutList> shortcuts;
                    var list = new ShortcutList { Held = ShortcutList.Ctrl | ShortcutList.Shift, Keys = { 0x04, 0x07, 0x16, 0x1A, 0x2B }, Program = "blender.exe" };
                    ZoneInfo keys = ZoneInfo.Current(ZoneIds.Keyboard);   // null: a laptop without lights
                    if (keys != null)
                        using (DialogPanel own = ShortcutDialog.Build(keys, list, out shortcuts))
                        using (ModalHost.Open(this, own)) { Pump(100); Shot(dir, prefix + "p1-shortcuts"); }
                    using (DialogPanel own = OwnReadingDialog.Build(null, out made))
                    using (ModalHost.Open(this, own)) { Pump(100); Shot(dir, prefix + "p2-ec-tool-own-reading"); }
                    if (driverHere)
                    {
                        t.TestAddOwnReading(Reading.Make(ReadingKind.Number, "Voltage regulator temperature", "°C", 30, 110, null, null));
                        t.TestSelectAddress(0x68);
                        ownAdded = t.TestAddEntry();
                        Pump(100);
                        Shot(dir, prefix + "p3-ec-tool-own-entry");
                    }
                    List<string> problems = t.TestMapProblems();
                    string entry = added ? "added" : driverHere ? "NOT ADDED: " + t.TestEntryText : "not made - the map's driver " + ecDriver + " is not loaded here, so the tool offers no signal (" + t.TestEntryText + ")";
                    _app.Store.Log("UI shots: the EC dump tool - the state box " + (boxOnPage ? "is on the page" : "IS NOT ON THE PAGE") + "; the worker's read: " + progress + "; changes " + t.TestChanges() + "; entry " + entry + (driverHere ? ownAdded ? "; a reading of its own added" : "; a reading of its own NOT ADDED: " + t.TestEntryText : "")
                        + "; the map " + (problems.Count == 0 ? "has no problem" : "has problems: " + string.Join(" | ", problems.ToArray())) + "\r\n" + t.TestMapJson());
                    t.Close();
                    Pump(100);
                }
            }
            catch (Exception ex) { _app.Store.Log("UI shots: the EC dump tool FAILED: " + ex); }
            EcDumpTool.TestForgetSessions();
        }

        /// <summary>
        /// UI shots: the driver test bench of the first controller the app drives - as it opens, after the
        /// tests that ask nothing and write no memory (a short frame run, the rescan, the honesty), and with the zones
        /// test asking its first question (a click on another test must not move the page while it runs); the results
        /// and the report are logged. The settings page is on its Developers tab when this is called.
        /// </summary>
        void ShotBench(string dir, SettingsPage sp, string prefix)
        {
            try
            {
                ModalHost host;
                DriverTestBench b = sp.TestOpenBench(0, out host);
                if (b == null) { _app.Store.Log("UI shots: the driver test bench - no controller to test"); return; }
                using (b)
                using (host)
                {
                    b.Quick = true;
                    Pump(150);
                    Shot(dir, prefix + "l-test-bench");
                    System.Threading.Tasks.Task run = b.TestRunAutomatic();
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    while (!run.IsCompleted && sw.ElapsedMilliseconds < 30000) Pump(50);
                    b.TestSelect("frames");
                    Pump(100);
                    Shot(dir, prefix + "m-test-bench-run");
                    _app.Store.Log("UI shots: the driver test bench - " + b.TestResults() + (run.IsCompleted ? "" : " (NOT FINISHED)") + "\r\n" + b.TestReport());
                    // a test that asks: the red picture's question, a click on another test while it runs (the page
                    // must stay on the running test), then the page "left" in the middle - the test ends unfinished
                    System.Threading.Tasks.Task zones = b.TestStart("zones");
                    if (zones != null)
                    {
                        sw.Restart();
                        while (!b.TestQuestionShown && !zones.IsCompleted && sw.ElapsedMilliseconds < 5000) Pump(50);
                        Pump(100);
                        Shot(dir, prefix + "n-test-bench-question");
                        b.TestClickList("frames");
                        Pump(50);
                        string shown = b.TestShownId;
                        b.TestAnswer(null);
                        sw.Restart();
                        while (!zones.IsCompleted && sw.ElapsedMilliseconds < 5000) Pump(50);
                        _app.Store.Log("UI shots: the driver test bench's question - " + (shown == "zones" ? "the page stayed on the running test" : "the page MOVED to " + shown + " while a test ran") + "; after the answer: " + b.TestResults());
                    }
                    else _app.Store.Log("UI shots: the driver test bench's question - the zones test could not start");
                    b.Close();
                    Pump(100);
                    _app.Store.Log("UI shots: after the test bench the zones' test designs are " + (_app.Loop.TestColorActive ? "STILL ON" : "off"));
                }
            }
            catch (Exception ex) { _app.Store.Log("UI shots: the driver test bench FAILED: " + ex); }
        }

        /// <summary>
        /// UI shots: the LED mapping tool of the first controller - as it opens, then with the finder at a LED
        /// the map has (its light marked), after a click that gives the lit LED to another light and an undo -, and of
        /// the second controller with its first zone's first light selected. What the finder lit, where the click put
        /// it, the package it would save and whether the lights came back are logged. The settings page is on its
        /// Developers tab when this is called; the tool's kept mappings are forgotten afterwards.
        /// </summary>
        void ShotMapping(string dir, SettingsPage sp, string prefix)
        {
            LedMappingTool.TestForgetDrafts();
            int count = sp.TestMappableCount;
            if (count == 0) { _app.Store.Log("UI shots: the LED mapping tool - no controller to map"); return; }
            try
            {
                ModalHost host;
                LedMappingTool t = sp.TestOpenMappingTool(0, out host);
                if (t == null) return;
                using (t)
                using (host)
                {
                    Pump(150);
                    Shot(dir, prefix + "g-mapping-tool");
                    LedMap m = t.TestMap;
                    // the finder at the first LED the map has: its light is marked
                    int led = -1, zone = -1;
                    for (int zi = 0; zi < m.Zones.Count && led < 0; zi++) { List<int> ids = m.Zones[zi].LedIds(); if (ids.Count > 0) { led = ids[Math.Min(3, ids.Count - 1)]; zone = zi; } }
                    var sb = new System.Text.StringBuilder();
                    List<string> problems = t.TestProblems();
                    sb.Append("the package it would save: ").Append(problems.Count == 0 ? "no problem (" + t.TestMap.PackageId + ")" : string.Join(" | ", problems.ToArray()));
                    if (led >= 0)
                    {
                        t.TestFind(led);
                        Pump(300);
                        Shot(dir, prefix + "h-mapping-finder");
                        sb.Append("; the finder lit ").Append(LedMap.Hex(t.TestLit));
                        // a click on another light of the zone gives it the lit LED; the finder goes on; undo takes both back
                        MapZone z = t.TestMap.Zones[zone];
                        int other = z.Slots.Count > 5 ? 5 : z.Slots.Count - 1;
                        t.TestClick(other);
                        MapSlot got = t.TestMap.Zones[zone].Slots[other];
                        sb.Append("; a click gave it to light ").Append(other + 1).Append(" (").Append(got.Led == led ? "it has it" : "IT HAS " + LedMap.Hex(got.Led)).Append("), the finder lit ").Append(LedMap.Hex(t.TestLit)).Append(" next");
                        t.TestUndo();
                        sb.Append("; after the undo light ").Append(other + 1).Append(" has ").Append(t.TestMap.Zones[zone].Slots[other].HasLed ? LedMap.Hex(t.TestMap.Zones[zone].Slots[other].Led) : "none").Append(" and the finder lit ").Append(LedMap.Hex(t.TestLit));
                        double[] times = _app.Loop.TakeDeviceFrameTimes(sp.TestMappableKey(0));
                        sb.Append("; ").Append(times.Length).Append(" picture(s) went to the controller");
                    }
                    // a key made wider over its neighbour: the picture marks both, the hint names
                    // them, Check gives the package rules' sentence; the undo takes it back and the marks go.
                    // The "[" key over "]": two keys whose legend depends on the print or the keyboard layout -
                    // the hint names them as the picture draws them (in the zone's print, as every keyboard view: [ and ]
                    // on the reference keyboard; Ğ and Ü with Turkish Q chosen), not by the package's labels
                    int kz = -1;
                    for (int zi = 0; zi < t.TestMap.Zones.Count && kz < 0; zi++) if (t.TestMap.Zones[zi].Type == ZoneType.Keyboard && t.TestMap.Zones[zi].Slots.Count > 20) kz = zi;
                    if (kz >= 0)
                    {
                        MapZone kmz = t.TestMap.Zones[kz];
                        int wide = 20, beside = -1;
                        for (int si = 0; si < kmz.Slots.Count; si++)
                        {
                            if (kmz.Slots[si].Usage == 0x2F) wide = si;
                            if (kmz.Slots[si].Usage == 0x30) beside = si;
                        }
                        int before = kmz.OverlappingKeys().Count;
                        t.TestSelect(kz, wide);
                        for (int i = 0; i < 4; i++) t.TestNudge(Keys.Right, true);
                        Pump(150);
                        Shot(dir, prefix + "h2-mapping-overlap");
                        int pairs = kmz.OverlappingKeys().Count;
                        string refused = "";
                        foreach (string p in t.TestProblems()) if (p.Contains("cover each other")) { refused = p; break; }
                        IntPtr hkl = KeyLabels.CurrentLayout();
                        string drawnA = MappingCanvas.KeyText(kmz.Slots[wide], kmz.Print, hkl), drawnB = beside >= 0 ? MappingCanvas.KeyText(kmz.Slots[beside], kmz.Print, hkl) : "?";
                        bool named = t.TestHint.Contains("'" + drawnA + "'") && t.TestHint.Contains("'" + drawnB + "'");
                        sb.Append("; the key drawn as '").Append(drawnA).Append("' (").Append(LedMap.Hex(kmz.Slots[wide].Usage)).Append(") made 0.2 wider over '").Append(drawnB)
                          .Append("': ").Append(before).Append(" overlapping pair(s) before, ").Append(pairs).Append(" then")
                          .Append(", the hint \"").Append(t.TestHint).Append("\", Check: ").Append(refused.Length > 0 ? "\"" + refused + "\"" : "NO OVERLAP SENTENCE");
                        for (int i = 0; i < 4; i++) t.TestUndo();
                        int after = t.TestMap.Zones[kz].OverlappingKeys().Count;   // the undo puts back a copy of the map: its zone anew
                        sb.Append("; after the undo ").Append(after).Append(" pair(s)");
                        if (pairs == 0 || refused.Length == 0 || after != before)
                            sb.Append(" - THE OVERLAP IS NOT FLAGGED AS IT SHOULD BE");
                        if (!named) sb.Append(" - THE HINT DOES NOT NAME THE KEYS AS THE PICTURE DRAWS THEM");
                    }
                    // a strip found LED by LED (its length unknown): a new empty strip, three free ids added with the
                    // main button, then reversed and one light dragged to another place
                    int free = t.TestFirstFreeCandidate();
                    if (free >= 0)
                    {
                        t.TestAddZone(ZoneType.Strip);
                        t.TestFind(free);
                        string button = t.TestPrimaryText;
                        var added = new List<string>();
                        for (int i = 0; i < 3; i++) { added.Add(LedMap.Hex(t.TestLit)); t.TestPrimary(); }
                        MapZone found = t.TestMap.Zones[t.TestMap.Zones.Count - 1];
                        string order1 = string.Join(" ", found.LedIds().ConvertAll(id => LedMap.Hex(id)).ToArray());
                        t.TestReverse();
                        string order2 = string.Join(" ", found.LedIds().ConvertAll(id => LedMap.Hex(id)).ToArray());
                        t.TestMoveLight(0, 2);
                        string order3 = string.Join(" ", found.LedIds().ConvertAll(id => LedMap.Hex(id)).ToArray());
                        Pump(150);
                        Shot(dir, prefix + "j-mapping-strip-found");
                        sb.Append("; a new strip found LED by LED (button \"").Append(button).Append("\", lit ").Append(string.Join(" ", added.ToArray()))
                          .Append("): ").Append(found.Slots.Count).Append(" lights ").Append(order1).Append(", reversed ").Append(order2).Append(", the first dragged to the third place ").Append(order3);
                    }
                    // every design only (Package.IsDesign: no LED ids yet) as the mapping starts
                    // from it (the machine tours skip them:
                    // the same drawings)
                    if (UiTest.Machine.Length == 0)
                    {
                        string[] sources = t.TestSources;
                        int shot = 0;
                        for (int i = 0; i < sources.Length; i++)
                        {
                            if (!t.TestSourceIsDesign(i) || !t.TestStartFrom(i)) continue;
                            Pump(100);
                            Shot(dir, prefix + "k" + (++shot) + "-mapping-design");
                            sb.Append("; design ").Append(sources[i]).Append(": ").Append(t.TestMap.PackageId).Append(" ").Append(t.TestMap.Version).Append(", ")
                              .Append(t.TestMap.Zones.Count > 0 ? t.TestMap.Zones[0].Slots.Count + " keys" : "no zone");
                        }
                        // the first zone keyboard's design found zone by zone: a zone lit, its first three keys
                        // clicked and the third once more (taken back), then Enter - the zone keeps two keys, the next is lit
                        for (int i = 0; i < sources.Length; i++)
                        {
                            if (!t.TestSourceIsDesign(i) || !t.TestStartFrom(i)) continue;
                            MapZone zk = t.TestMap.Zones.Count > 0 ? t.TestMap.Zones[0] : null;
                            if (zk == null || zk.LightZones == 0) continue;
                            int lit = t.TestFirstFreeCandidate();
                            t.TestFind(lit);
                            t.TestClick(0); t.TestClick(1); t.TestClick(2); t.TestClick(2);
                            string zoneHint = t.TestHint, zoneButton = t.TestPrimaryText;
                            int kept = 0;
                            foreach (MapSlot s in zk.Slots) if (s.Led == lit) kept++;
                            Pump(100);
                            Shot(dir, prefix + "l-mapping-zone-keyboard");
                            t.TestPrimary();
                            sb.Append("; a zone keyboard (").Append(t.TestMap.PackageId).Append(", ").Append(zk.LightZones).Append(" light zones) found zone by zone: LED ")
                              .Append(LedMap.Hex(lit)).Append(" kept by ").Append(kept).Append(" key(s) after three clicks and one taken back, the button \"").Append(zoneButton)
                              .Append("\", the hint \"").Append(zoneHint).Append("\"; after Enter LED ").Append(LedMap.Hex(t.TestLit)).Append(" is lit, ")
                              .Append(zk.DistinctLedCount).Append(" of ").Append(zk.LightZones).Append(" zones found");
                            break;
                        }
                    }
                    t.TestAddZone(ZoneType.Point);   // work of this visit: the page is left with it (the reopening below)
                    t.Close();
                    Pump(200);
                    sb.Append("; after the tool the zones' test designs are ").Append(_app.Loop.TestColorActive ? "STILL ON" : "off");
                    _app.Store.Log("UI shots: the LED mapping tool - " + sb);
                }
                // the mapping kept from that visit: the tool opened again has it, and "Start"
                // asks before it forgets it - it asked only about the changes of the visit it was pressed in
                {
                    ModalHost again;
                    LedMappingTool t3 = sp.TestOpenMappingTool(0, out again);
                    if (t3 != null)
                        using (t3)
                        using (again)
                        {
                            Pump(100);
                            _app.Store.Log("UI shots: the LED mapping tool opened again - " + t3.TestMap.Zones.Count + " zone(s) kept, \"Start\" " + (t3.TestStartAsks ? "asks first" : "DOES NOT ASK"));
                            t3.Close();
                        }
                }
                if (count > 1)
                {
                    LedMappingTool t2 = sp.TestOpenMappingTool(1, out host);
                    if (t2 != null)
                        using (t2)
                        using (host)
                        {
                            t2.TestSelect(0, 0);
                            Pump(150);
                            Shot(dir, prefix + "i-mapping-second");
                            t2.Close();
                        }
                }
            }
            catch (Exception ex) { _app.Store.Log("UI shots: the LED mapping tool FAILED: " + ex); }
            finally { LedMappingTool.TestForgetDrafts(); }
        }

        /// <summary>UI shots: the setup window for a computer without the app, with its data left, and with an older, the same and a newer copy; and the question of an uninstall.</summary>
        void ShotSetup(string dir)
        {
            Action<string, SetupState, InstallerForm.Step> shot = delegate(string name, SetupState state, InstallerForm.Step step)
            {
                using (var window = new InstallerForm(state))
                {
                    ((Form)window).Show();
                    window.Show(step);
                    for (int i = 0; i < 3; i++) Application.DoEvents();
                    Bitmap b = null;
                    LogCutOff(name, UiTest.Picture(window, delegate { b = window.Snapshot(); }));
                    string lay = UiTest.CheckLayout(window);
                    if (lay.Length > 0) _app.Store.Log("UI shots: " + name + " - layout:\r\n" + lay.TrimEnd());
                    using (b) b.SavePng(System.IO.Path.Combine(dir, name + ".png"));
                    ((Form)window).Close();
                }
            };
            Func<SetupState.Copy, string, SetupState> copy = delegate(SetupState.Copy c, string version) { return new SetupState { Installed = c, Version = version, Folder = Installer.DefaultInstallDir, HasData = true }; };
            var none = new SetupState();
            shot("00-setup-1-welcome", none, InstallerForm.Step.Welcome);
            shot("00-setup-2-terms", none, InstallerForm.Step.Terms);
            shot("00-setup-3-options", none, InstallerForm.Step.Options);
            shot("00-setup-3b-options-data-left", new SetupState { HasData = true }, InstallerForm.Step.Options);
            shot("00-setup-4-working", none, InstallerForm.Step.Working);
            shot("00-setup-5-failed", none, InstallerForm.Step.Failed);
            shot("00-setup-6-older", copy(SetupState.Copy.Older, "0.9.0"), InstallerForm.Step.Installed);
            shot("00-setup-7-same", copy(SetupState.Copy.Same, Installer.Version), InstallerForm.Step.Installed);
            shot("00-setup-8-newer", copy(SetupState.Copy.Newer, "99.0.0"), InstallerForm.Step.Installed);
        }

        /// <summary>UI shots: every screen of the welcome, and of its check the first part's and the last one's.</summary>
        void ShotWelcome(string dir, string prefix)
        {
            WelcomePage w = WelcomePageLazy();
            w.Begin();
            Navigate(w); Shot(dir, prefix + "-welcome-2-found");
            w.TestShow(WelcomePage.Step.Choose); Shot(dir, prefix + "-welcome-3-keyboard");
            if (w.TestAsks > 1) { w.TestShow(WelcomePage.Step.Choose, 1); Shot(dir, prefix + "-welcome-3b-other-lights"); }   // (a laptop without lights is asked for its keyboard alone)
            w.TestShow(WelcomePage.Step.NotHere); Shot(dir, prefix + "-welcome-4-not-here");
            int parts = WelcomeRules.Parts(_app).Count;
            if (parts > 0) { w.TestShow(WelcomePage.Step.Legends); Shot(dir, prefix + "-welcome-4b-legends"); }
            for (int part = 0; part < parts; part++)
                foreach (WelcomePage.Check c in Enum.GetValues(typeof(WelcomePage.Check)))
                {
                    if (part > 0 && c != WelcomePage.Check.Whole && c != WelcomePage.Check.Place) continue;
                    if (c == WelcomePage.Check.Place && WelcomeRules.Parts(_app)[part].Place == null) continue;
                    w.TestShow(WelcomePage.Step.Verify, part, c); Shot(dir, prefix + "-welcome-5-check-" + part + "-" + c.ToString().ToLowerInvariant());
                }
            w.TestShow(WelcomePage.Step.Report); Shot(dir, prefix + "-welcome-6-report");
            w.TestShow(WelcomePage.Step.Done); Shot(dir, prefix + "-welcome-7-done");
            if (parts > 0) { w.TestShow(WelcomePage.Step.Done, 0, WelcomePage.Check.WholeNo); Shot(dir, prefix + "-welcome-7b-not-finished"); }
            _app.Store.Log("UI shots: after the welcome's check the lights show " + (_app.Loop.TestColorActive ? "STILL THE CHECK" : "their own lighting"));
        }

        /// <summary>--ui-walk: the first start with its own buttons, a picture before each and of the page it ends on.</summary>
        void RunWalk(string dir)
        {
            Dialogs.ClipboardWriter = delegate { };   // (the clipboard is the user's)
            OpenWelcome();
            int n = 1;
            Shot(dir, "01");
            foreach (string what in UiTest.Buttons)
            {
                bool done = what[0] == '#' ? _welcome.TestChoose(what.Substring(1)) : what == "@hardware" || Press(_current, L.T(what));
                if (what == "@hardware") { SettingsPage sp = SettingsPageLazy(); Navigate(sp); sp.TestSelectTab(SettingsPage.TabHardware); }
                if (!done) _app.Store.Log("UI shots: WRONG: no \"" + what + "\" to press after picture " + n);
                Shot(dir, (++n).ToString("00", System.Globalization.CultureInfo.InvariantCulture));
                _app.Store.Log("UI shots: picture " + n + " shows " + _current.GetType().Name + (_current == _settings ? " " + _settings.TestTab : ""));
            }
        }

        static bool Press(Control parent, string text)
        {
            foreach (Control c in parent.Controls)
            {
                if (!c.Visible) continue;
                var b = c as DarkButton;
                if (b != null && b.Enabled && b.Text == text) { b.PerformClick(); return true; }
                if (Press(c, text)) return true;
            }
            return false;
        }

        /// <summary>
        /// UI shots: the Hardware page beyond its top - the check of the first controller lit on its
        /// pictures, the check's question, the gallery of its packages, the page scrolled to the packages -, each shot
        /// named prefix + a letter. The settings page is on its Hardware tab when this is called.
        /// </summary>
        void ShotHardware(string dir, SettingsPage sp, string prefix)
        {
            string lit = sp.TestStartCheck(0);
            Pump(400);
            Shot(dir, prefix + "c-hardware-check-lit");
            _app.StopCheck();
            _app.Store.Log("UI shots: the check of the first controller lights " + lit + "; after it: " + (_app.Loop.TestColorActive ? "STILL ON" : "off"));
            ShotModal(dir, prefix + "d-hardware-check-question", delegate { sp.TestAskCheck(0); });
            ShotModal(dir, prefix + "e-hardware-package-picker", delegate { using (PackagePickerDialog d = sp.TestPicker(0)) if (d != null) ModalHost.Run(this, d); });
            sp.TestScrollHost.ScrollTo(1000000);
            Shot(dir, prefix + "f-hardware-packages");
            sp.TestScrollHost.ScrollTo(0);
        }

        /// <summary>
        /// UI shots: the machine's keyboard zone from a copy of its package without anything the view could draw it
        /// from - its drawing (the reference keyboard has one), its picture and the photo rectangles (a
        /// package of a user's may still have those) -, so that the view draws the plain keys
        /// (KeyboardView.DrawPicture); the built-in generic keyboard's when the machine's keyboard has no package. (The
        /// copy has no file reader either - Package.FromJson(…, null) - so no file of the package could be read; the
        /// fields go so that the copy says what it is, and the shot does not depend on the missing reader alone.)
        /// </summary>
        static ZoneInfo KeyboardWithoutPicture()
        {
            ZoneInfo machineKb = ZoneInfo.CurrentOfShape(ZoneType.Keyboard);
            Package source = machineKb != null && machineKb.Package != null ? machineKb.Package : DevicePackages.GenericKeyboard(PackageStore.BuiltIn, null);
            Dictionary<string, object> m = PackageJson.ParseObject(PackageJson.Write(source.Manifest));
            string kbId = DevicePackages.KeyboardZoneId(source);   // the package's keyboard zone (its own id, not the app's "keyboard#2")
            foreach (object zo in PackageJson.GetArray(m, "zones"))
            {
                var z = (Dictionary<string, object>)zo;
                z.Remove("drawing"); z.Remove("image"); z.Remove("imageSize");
                foreach (string list in new[] { "keys", "virtualKeys" })
                {
                    List<object> ks = PackageJson.GetArray(z, list);
                    if (ks != null) foreach (object ko in ks) ((Dictionary<string, object>)ko).Remove("photo");
                }
            }
            m["id"] = "gallery-keyboard";
            string err;
            return DevicePackages.Zone(Package.FromJson(PackageJson.Write(m), PackageSource.Embedded, "gallery", null), kbId ?? ZoneIds.Keyboard, ProgramLimits.Model, out err);
        }

        /// <summary>
        /// UI shots: the views of the zone shapes the reference machine does not have,
        /// each built from a device package - the given keyboard zone (the generic one, or the machine's keys without
        /// their picture: the view draws them), a 16 × 5 matrix with two cells without a LED, a strip of 24 LEDs with
        /// one square each, a point without a picture (all three from packages made here) -, lit with a rainbow across
        /// each zone and a few LEDs selected, in one picture of their own.
        /// </summary>
        void ShotViewGallery(string dir, string name, ZoneInfo keyboard)
        {
            try
            {
                string err = "the keyboard zone";
                var zones = new List<ZoneInfo>();
                zones.Add(keyboard);
                const string head = "\"type\": \"device\", \"name\": \"Gallery\", \"version\": \"1.0.0\", \"requires\": { \"driver\": \"simulator\" }";
                var cells = new List<string>();
                for (int i = 0; i < 80; i++) cells.Add(i == 17 || i == 62 ? "null" : i.ToString());
                Package mp = Package.FromJson("{ \"id\": \"gallery-matrix\", " + head + ", \"zones\": [ { \"id\": \"matrix\", \"type\": \"matrix\", \"size\": [16, 5], \"rows\": 5, \"columns\": 16, \"leds\": [" + string.Join(", ", cells.ToArray()) + "] } ] }", PackageSource.Embedded, "gallery", null);
                zones.Add(DevicePackages.Zone(mp, "matrix", null, out err));
                var ids = new List<string>();
                for (int i = 0; i < 24; i++) ids.Add(i.ToString());
                Package sp = Package.FromJson("{ \"id\": \"gallery-strip\", " + head + ", \"zones\": [ { \"id\": \"strip\", \"type\": \"strip\", \"size\": [24, 1], \"leds\": [" + string.Join(", ", ids.ToArray()) + "] }, { \"id\": \"point\", \"type\": \"point\", \"size\": [1, 1], \"leds\": [99] } ] }", PackageSource.Embedded, "gallery", null);
                zones.Add(DevicePackages.Zone(sp, "strip", null, out err));
                zones.Add(DevicePackages.Zone(sp, "point", null, out err));
                foreach (ZoneInfo zi in zones) if (zi == null) { _app.Store.Log("UI shots: " + name + " - a zone could not be read: " + err); return; }

                using (var f = new Form())
                {
                    f.BackColor = Theme.Bg;
                    int w = Theme.S(1400), h = Theme.S(860), gap = Theme.S(16);
                    f.ClientSize = new Size(w, h);
                    Rectangle[] places =
                    {
                        new Rectangle(gap, gap, w - 2 * gap, h * 46 / 100),                                                  // keyboard
                        new Rectangle(gap, h * 46 / 100 + 2 * gap, w / 2 - 2 * gap, h - h * 46 / 100 - 3 * gap),            // matrix
                        new Rectangle(w / 2, h * 46 / 100 + 2 * gap, w / 2 - gap, (h - h * 46 / 100 - 3 * gap) / 2),        // strip
                        new Rectangle(w / 2, h * 46 / 100 + 3 * gap + (h - h * 46 / 100 - 3 * gap) / 2, w / 2 - gap, (h - h * 46 / 100 - 3 * gap) / 2 - gap)   // point
                    };
                    var views = new List<LedViewBase>();
                    for (int k = 0; k < zones.Count; k++)
                    {
                        LedViewBase v = ZoneViews.Create(zones[k]);
                        v.BackColor = Theme.Panel;
                        v.Bounds = places[k];
                        f.Controls.Add(v);
                        views.Add(v);
                    }
                    f.Show();
                    for (int i = 0; i < 3; i++) Application.DoEvents();
                    var log = new System.Text.StringBuilder();
                    foreach (LedViewBase v in views)
                    {
                        // a rainbow across the zone (by each LED's place), and three LEDs selected to show the outlines
                        LedPoint[] leds = v.Leds;
                        var rgb = new byte[leds.Length * 3];
                        for (int i = 0; i < leds.Length; i++) ColorMath.HsvToRgb(leds[i].X * 300.0, 1.0, 1.0 - leds[i].PY * 0.45, rgb, i * 3);
                        v.SetFrame(rgb);
                        var sel = new List<int>();
                        for (int i = 0; i < leds.Length && sel.Count < 3; i += Math.Max(1, leds.Length / 3)) sel.Add(leds[i].Id);
                        v.SetSelection(sel);
                        var kv = v as KeyboardView;
                        // and a keyboard's indicator dots: the keys that have one in its picture
                        log.Append(v.GetType().Name + " " + leds.Length + " LEDs" + (kv != null ? (kv.PackageDrawing ? " (the package's drawing" : kv.DrawnPicture ? " (picture drawn from the keys" : " (the package's picture") + "; indicator dots: " + kv.TestDots + ")" : "") + "; ");
                    }
                    for (int i = 0; i < 3; i++) Application.DoEvents();
                    using (var bmp = new Bitmap(f.Width, f.Height))
                    {
                        LogCutOff(name, UiTest.Picture(f, delegate { f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height)); }));
                        bmp.SavePng(System.IO.Path.Combine(dir, name + ".png"));
                    }
                    _app.Store.Log("UI shots: " + name + " - " + log.ToString().TrimEnd(' ', ';'));
                    f.Close();
                }
            }
            catch (Exception ex) { _app.Store.Log("UI shots: " + name + " FAILED: " + ex); }
        }

        /// <summary>
        /// UI shots: the faces of a point zone, from a package made here - without a picture a lamp (dark,
        /// then lit); with a white logo whose package says "lights": "light", a lid whose logo lights (lit, then dark);
        /// the same logo under the default rule, which lights only saturated pixels: its white (the ring, the star) is
        /// the outside, so only the grey bar is left as the lid's emblem - the rim, as it touches the outside - and it
        /// stays unlit grey, only the lid's bloom takes the color (what "light" is for). In one picture of their own;
        /// the log says which face each view took and whether the package passed the rules.
        /// </summary>
        void ShotPointViews(string dir, string name)
        {
            try
            {
                byte[] logo = WhiteLogoPng();
                Func<string, byte[]> files = delegate(string f) { return f == "logo.png" ? logo : null; };
                Package pk = Package.FromJson("{ \"id\": \"gallery-points\", \"type\": \"device\", \"name\": \"Points\", \"version\": \"1.0.0\", \"requires\": { \"driver\": \"simulator\" }, \"zones\": ["
                    + " { \"id\": \"lamp\", \"type\": \"point\", \"size\": [1, 1], \"leds\": [0] },"
                    + " { \"id\": \"light-logo\", \"type\": \"point\", \"size\": [1, 1], \"leds\": [1], \"image\": \"logo.png\", \"lights\": \"light\" },"
                    + " { \"id\": \"colorful-logo\", \"type\": \"point\", \"size\": [1, 1], \"leds\": [2], \"image\": \"logo.png\" } ] }", PackageSource.Embedded, "gallery", files);
                List<string> rules = PackageValidator.ValidateAll(new List<Package> { pk, PackageStore.BuiltIn.Find("simulator") });
                // the views, left to right: which zone, its color, the face it must take
                string[] zoneIds = { "lamp", "lamp", "light-logo", "light-logo", "colorful-logo" };
                Color[] colors = { Color.Black, Color.FromArgb(255, 120, 0), Color.FromArgb(0, 200, 255), Color.Black, Color.FromArgb(255, 0, 90) };
                bool[] lamps = { true, true, false, false, false };
                using (var f = new Form())
                {
                    f.BackColor = Theme.Bg;
                    int gap = Theme.S(16), vw = Theme.S(250), vh = Theme.S(210);   // five views within the gallery's 1400
                    f.ClientSize = new Size(gap + zoneIds.Length * (vw + gap), vh + 2 * gap);
                    var log = new System.Text.StringBuilder();
                    var views = new List<LogoView>();
                    for (int k = 0; k < zoneIds.Length; k++)
                    {
                        string err;
                        ZoneInfo z = DevicePackages.Zone(pk, zoneIds[k], null, out err);
                        if (z == null) { _app.Store.Log("UI shots: " + name + " - the zone " + zoneIds[k] + " could not be read: " + err); return; }
                        var v = new LogoView(z);
                        v.BackColor = Theme.Panel;
                        v.Bounds = new Rectangle(gap + k * (vw + gap), gap, vw, vh);
                        f.Controls.Add(v);
                        views.Add(v);
                    }
                    f.Show();
                    for (int i = 0; i < 3; i++) Application.DoEvents();
                    for (int k = 0; k < views.Count; k++)
                    {
                        views[k].SetFrame(new byte[] { colors[k].R, colors[k].G, colors[k].B });
                        log.Append(zoneIds[k] + " " + (colors[k].ToArgb() == Color.Black.ToArgb() ? "dark" : "lit") + ": " + (views[k].IsLamp ? "a lamp" : "a lid"));
                        if (views[k].IsLamp != lamps[k]) log.Append(" - IS NOT ").Append(lamps[k] ? "a lamp" : "a lid");
                        log.Append("; ");
                    }
                    views[1].SetSelection(new[] { views[1].Leds[0].Id });   // the selection outline round a lamp
                    for (int i = 0; i < 3; i++) Application.DoEvents();
                    using (var bmp = new Bitmap(f.Width, f.Height))
                    {
                        LogCutOff(name, UiTest.Picture(f, delegate { f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height)); }));
                        bmp.SavePng(System.IO.Path.Combine(dir, name + ".png"));
                    }
                    _app.Store.Log("UI shots: " + name + " - " + log + (rules.Count == 0 ? "the package passes the rules" : "the package IS NOT within the rules: " + string.Join(" | ", rules.ToArray())));
                    f.Close();
                }
            }
            catch (Exception ex) { _app.Store.Log("UI shots: " + name + " FAILED: " + ex); }
        }

        /// <summary>UI shots: a white logo on a transparent background (a ring, a star and a grey bar that lights half), as a PNG.</summary>
        static byte[] WhiteLogoPng()
        {
            using (var bmp = new Bitmap(240, 240))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                using (var ring = new Pen(Color.White, 16f))
                using (var grey = new SolidBrush(Color.FromArgb(140, 140, 140)))
                {
                    g.Clear(Color.Transparent);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.DrawEllipse(ring, 20, 20, 200, 200);
                    var star = new PointF[10];
                    for (int i = 0; i < 10; i++)
                    {
                        double a = -Math.PI / 2 + i * Math.PI / 5, r = i % 2 == 0 ? 72 : 30;
                        star[i] = new PointF((float)(120 + r * Math.Cos(a)), (float)(112 + r * Math.Sin(a)));
                    }
                    g.FillPolygon(Brushes.White, star);
                    g.FillRectangle(grey, 80, 176, 80, 14);
                }
                return bmp.Png();
            }
        }

        void Shot(string dir, string name)
        {
            // The loop takes a change of the page (edit design, layer focus, trigger preview) over with its next
            // frame, on its own thread: give it a few frames, then show the newest one - a shot taken right away
            // caught the frame from before the change (the keyboard page showed the start-up sweep instead
            // of the selected layer, the bar page nothing).
            Pump(120);
            if (_current != null) { try { _current.UpdatePreview(); } catch { } }
            for (int i = 0; i < 3; i++) Application.DoEvents();   // pending layout / repaints of the page just shown
            SaveShot(dir, name);
        }

        void SaveShot(string dir, string name)
        {
            using (var bmp = new Bitmap(Width, Height))
            {
                double ms = 0;
                string cut = UiTest.Picture(this, delegate
                {
                    // how long the whole window takes to paint: what a page change costs before anything can be shown
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    DrawToBitmap(bmp, new Rectangle(0, 0, Width, Height));
                    ms = sw.Elapsed.TotalMilliseconds;
                });
                _app.Store.Log("UI shots: " + name + " painted in " + ms.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " ms (" + Width + " x " + Height + " px)");
                string lay = UiTest.CheckLayout(this);
                if (lay.Length > 0) _app.Store.Log("UI shots: " + name + " - layout:\r\n" + lay.TrimEnd());
                LogCutOff(name, cut);
                bmp.SavePng(System.IO.Path.Combine(dir, name + ".png"));
            }
        }

        /// <summary>UI shots: logs the texts a picture's own paint drew that do not fit where they are drawn (UiTest.Picture).</summary>
        void LogCutOff(string name, string cut)
        {
            if (cut.Length > 0) _app.Store.Log("UI shots: " + name + " - texts that do not fit where they are drawn:\r\n" + cut.TrimEnd());
        }

        /// <summary>UI shots: the window painted into a picture that is not saved - for the texts that paint drew that do not fit (UiTest.Picture).</summary>
        string PaintAway()
        {
            using (var scratch = new Bitmap(Width, Height))
                return UiTest.Picture(this, delegate { DrawToBitmap(scratch, new Rectangle(0, 0, Width, Height)); });
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            _app.Loop.SetPreviewEnabled(PreviewActive);
            if (_prebuild != null) { try { _prebuild.Enabled = Visible && !_exiting; } catch { } }   // ...and no page is built, warmed or resized for one
            try { _previewTimer.Enabled = Visible && !_exiting; } catch { }   // nor ticks the housekeeping (a minimized window keeps it: PreviewTick tells the loop)
            // the current page learns about the tray round trip: a layer focus or a trigger preview must not stay on
            // the device while the window is away (a clicked layer kept playing after the close), and it
            // comes back with the window
            if (_exiting || IsDisposed || _current == null) return;
            try { if (Visible) _current.WindowShown(); else _current.WindowHidden(); }
            catch (Exception ex) { _app.Store.Log("Window " + (Visible ? "shown" : "hidden") + ": " + ex.Message); }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            // a press without Ctrl alone is none of the shortcuts (PageShortcut): the focus is not looked for at every key
            if ((e.KeyData & Keys.Modifiers) != Keys.Control || ModalHost.IsModal(this)) return;   // a dialog is up: the page's shortcuts stand back
            var dp = _current as DevicePage;
            // Ctrl+Z / Ctrl+Y in a text box are the box's own undo: the focused control is looked
            // for as deep as it goes - the form's ActiveControl stops at the page's split container, and the design was
            // undone with the focus in the effect filter or a box of the trigger editor or of the settings panel
            bool typing = UiUtil.FocusedLeaf(this) is TextBox;
            char shortcut = PageShortcut(e.KeyData, typing);
            if (shortcut == '\0' || (shortcut != 'S' && dp == null)) return;
            // the key's character goes nowhere, Ctrl+S's too: in a text box its control character
            // (0x13) reached the box - only Z and Y were held back
            e.Handled = true; e.SuppressKeyPress = true;
            if (shortcut == 'S') { if (dp != null) dp.Save(); else _app.SaveCurrentProfile(); }
            else if (shortcut == 'Z') dp.Undo();
            else dp.Redo();
        }

        /// <summary>
        /// The window's own shortcut a key press is: 'S' save, 'Z' undo, 'Y' redo (the latter two not while typing in a text
        /// box: its own undo), '\0' none. Ctrl alone with the key: AltGr comes as
        /// Ctrl+Alt, and AltGr+S - "ß" on the Turkish Q layout (the verifier's probe) - saved the design while the character
        /// was typed; AltGr+Z / Y undid and redid outside a text box. Static: the loop self-test asks it.
        /// </summary>
        static char PageShortcut(Keys keyData, bool typing)
        {
            if ((keyData & Keys.Modifiers) != Keys.Control) return '\0';
            Keys code = keyData & Keys.KeyCode;
            if (code == Keys.S) return 'S';
            if (typing) return '\0';
            return code == Keys.Z ? 'Z' : code == Keys.Y ? 'Y' : '\0';
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_exiting && e.CloseReason == CloseReason.UserClosing && _app.Settings.CloseToTray)
            {
                if (_current != null && !_current.CanLeave()) { e.Cancel = true; return; }
                e.Cancel = true;
                HideToTray();
                if (_tray != null) _tray.ShowHiddenHint();
                base.OnFormClosing(e);
                return;
            }
            // the window's own close leaves the app: an open dialog page asks first (DialogsLetGo), then the page
            if (!_exiting && e.CloseReason == CloseReason.UserClosing && (!DialogsLetGo(this) || (_current != null && !_current.CanLeave()))) { e.Cancel = true; return; }
            _exiting = true;
            // not once the app has shut down (ExitApplication: the tray's Exit, a restart, the end
            // of a shots run close the window after it): its "application exit" line is the last, and the settings were
            // written before it - this wrote them once more after it
            if (!_shutdownDone) SaveWindowSettings();
            ShutdownCore();
            base.OnFormClosing(e);
        }

        // ------------------------------------------------------------------ tray / exit

        /// <summary>
        /// The tray menu's profile list. A page with unsaved edits asks first (Save / Discard / Cancel), with the
        /// window brought up so the question can be seen: the switch reloads every page and would have dropped the
        /// edits without a word (the hotkeys, the commands and the automation all stand
        /// back from a page with unsaved edits, the menu did not). And before that a dialog page open over the
        /// page's design, which counts as one (DevicePage.KeepProfile).
        /// </summary>
        void OnTrayProfile(string name)
        {
            if (_exiting || string.IsNullOrEmpty(name)) return;
            if (_app.AutomationBlocked)
            {
                RestoreFromTray();
                if (!DialogsLetGo(this)) return;
                if (_current != null && !_current.CanLeave()) return;
            }
            _app.ApplyProfile(name);
        }

        /// <summary>
        /// The tray menu's Exit. A page with unsaved edits asks first (Save / Discard / Cancel), with the window brought
        /// up so the question can be seen - as the profile list above and the window's own close do: the edits were
        /// dropped without a word. The exit signal of an install, an update or an uninstall asks the
        /// same (ExitForSignal). And before it an open dialog page with unfinished work
        /// (DialogsLetGo).
        /// </summary>
        void OnTrayExit()
        {
            if (_exiting) return;
            // an open dialog page asks first as well (DialogsLetGo), with the window brought up for it
            if (ModalHost.IsModal(this) || _app.AutomationBlocked)
            {
                RestoreFromTray();
                if (!DialogsLetGo(this)) return;
                if (_app.AutomationBlocked && _current != null && !_current.CanLeave()) return;
            }
            ExitApplication();
        }

        /// <summary>
        /// The open dialog pages of a window close before the app leaves it - the tray's Exit, the
        /// exit signal, the window's own close, a restart -, as they close before a move to another page (Navigate): with
        /// Cancel, the newest first (ModalHost.CancelAll), and one with unfinished work asks there (the frame editor:
        /// "Discard the changes to the frames?") and may stay. true when none is open any more. The exits asked the page
        /// alone (CanLeave, AutomationBlocked): the frames painted in the frame editor are the page's only after its OK, so
        /// the page was clean, and those exits threw them away without a word. Static, over any window: the loop
        /// self-test runs it in a window of its own.
        /// </summary>
        static bool DialogsLetGo(Form host)
        {
            if (!ModalHost.IsModal(host)) return true;
            ModalHost.CancelAll(host);
            return !ModalHost.IsModal(host);
        }

        /// <summary>
        /// The exit signal (Program.WaitForSignals) - an install, an update or an uninstall run, the
        /// installer window's "Update to X", Settings › Apps, another account's install - asks about a page's unsaved edits
        /// as the tray's Exit does, with the window brought up: it left at once, and the page's edits were gone without a
        /// word, while the app's own Update and Uninstall asked first. While the question is open
        /// its marker is held (Program.OpenExitQuestion), and the run that sent the signal waits for the answer as long as it
        /// takes - with --quiet 12 s (Program.WaitForInstanceLocks). Save / Don't save: the marker is set, the app leaves and
        /// the run goes on - an update starts the new version. Cancel keeps the app and its edits: the marker goes, and the
        /// run stops without touching anything and says so - an uninstall too. An answer with leaving that comes once the run
        /// has stopped waiting (--quiet's 12 s, a run that ended) keeps the app and says why (LeavesForSignal): nothing would
        /// start it again. A signal of a run that holds no request of its own (one of an older version: Program.ExitRequestWaits)
        /// is left for at any answer, as before. Until then the run went on after the 12 s with the question open - an install
        /// tried to put the new exe in place of the one in use (Installer.CopyExeWithRetry), an uninstall removed the entries
        /// and left the exe to the self-deletion, which retries for about five minutes - and a Save / Don't save after that
        /// closed the app with no copy left running: the summary said an install could not replace the exe in use and an
        /// uninstall said the copy could not be removed completely, neither of which the code did. A copy that shows no
        /// question and does not leave within the 12 s is not waited for longer.
        /// One signal at a time: one that comes while this one's question is open (an install run started again, an
        /// uninstall) only brings the window up (_exitAsking) - it ran DialogsLetGo itself, whose ModalHost.CancelAll closed
        /// the open question unanswered (the frame editor asked again at once), and both calls logged and acted on their own
        /// answers.
        /// </summary>
        public void ExitForSignal()
        {
            if (_exiting || IsDisposed) return;
            if (_exitAsking) { RestoreFromTray(); return; }
            _exitAsking = true;
            System.Threading.EventWaitHandle question = null;
            bool leave = true;
            try
            {
                // an open dialog page asks first as well (DialogsLetGo)
                if (ModalHost.IsModal(this) || _app.AutomationBlocked)
                {
                    // whether a run of this version asked - it waits for the answer -, and the question's
                    // marker, held while it is open
                    bool requested = Program.ExitRequestWaits();
                    question = Program.OpenExitQuestion();
                    RestoreFromTray();
                    if (!DialogsLetGo(this)) { _app.Store.Log("Exit signal: an open dialog page kept its unfinished work - the app keeps running"); return; }
                    if (_app.AutomationBlocked && _current != null && !_current.CanLeave()) { _app.Store.Log("Exit signal: a page's unsaved edits were kept - the app keeps running"); return; }
                    leave = LeavesForSignal(question, requested, Program.ExitRequestWaits);
                    if (leave) { Program.LeavingQuestion = question; question = null; }   // set: held until the locks are free (Program.Main's end)
                    else _app.Store.Log("Exit signal: answered with leaving after the install or uninstall that asked had stopped waiting - the app keeps running");
                }
            }
            finally
            {
                _exitAsking = false;
                if (question != null) question.Close();   // the copy stays: the run that waits stops without touching anything
            }
            if (leave) { ExitApplication(); return; }
            Dialogs.Message(this, Installer.AppName, L.T("The app keeps running: the install or uninstall that asked it to close is no longer waiting for it."));
        }

        /// <summary>
        /// Whether ExitForSignal leaves once its question is answered with leaving. The question's
        /// marker is set first - the run that asked then waits for this copy to leave, and goes on -, and the run is asked
        /// then whether it still waits (requestWaits): a run that asked (requested: its request was there at the signal) and
        /// has stopped waiting since - --quiet's 12 s, a run that ended - starts nothing once this copy has gone, and the user
        /// was left without the app. In that order because a run that stops waiting lets its request go first and looks at
        /// the question's marker then (Program.WaitForInstanceLocks): one of the two sees the other's. A signal of a run that
        /// holds no request (one of an older version) is left for, as always; question null (it could not be made): the run's
        /// request alone counts. Static: the loop self-test asks it.
        /// </summary>
        static bool LeavesForSignal(System.Threading.EventWaitHandle question, bool requested, Func<bool> requestWaits)
        {
            if (question != null) { try { question.Set(); } catch { } }
            return !requested || requestWaits();
        }

        bool _exitAsking;   // ExitForSignal's questions are open: a second exit signal only brings the window up

        void HideToTray()
        {
            SaveWindowSettings();
            Hide();
            _app.Loop.SetPreviewEnabled(false);
        }

        /// <summary>Shows and activates the window (tray double-click, second instance). Any thread via BeginInvoke.</summary>
        public void RestoreFromTray()
        {
            if (_exiting || IsDisposed) return;
            if (!Visible) Show();
            if (WindowState == FormWindowState.Minimized) WindowState = _app.Settings.WindowMaximized ? FormWindowState.Maximized : FormWindowState.Normal;
            Activate();
            _app.Loop.SetPreviewEnabled(true);
            // after what opened the window: the tray's Exit and an update's signal ask their question first, and the dialog waits for the next time then
            if (_newVersionToShow || Updates.Moved != null) ModalHost.WhenFree(this, delegate
            {
                if (!_exiting) AskAboutMovedLink(this, _app);
                if (_newVersionToShow && !_exiting) ShowNewVersion();
            });
        }

        /// <summary>
        /// The window's size and state into the settings (CaptureWindowSettings) and the settings saved -
        /// only when they changed since they were last written (AppStore.SaveSettingsIfChanged): hiding to the tray,
        /// a restart, the end of a session wrote the same file again and again.
        /// </summary>
        void SaveWindowSettings()
        {
            CaptureWindowSettings();
            _app.Store.SaveSettingsIfChanged();   // (it never throws, as SaveSettings: no try around it)
        }

        /// <summary>The window's size and state into the settings, nothing written: WM_ENDSESSION leaves the write to the app's shutdown (RgbAppContext.Shutdown saves the settings once, if they changed) - and WM_QUERYENDSESSION makes its one write after the profile's pending save.</summary>
        void CaptureWindowSettings()
        {
            if (Host == null) return;   // never shown: as it was saved
            try
            {
                AppSettings s = _app.Settings;
                if (WindowState == FormWindowState.Normal)
                {
                    s.WindowWidth = (int)Math.Round(ClientSize.Width / Theme.Scale);
                    s.WindowHeight = (int)Math.Round(ClientSize.Height / Theme.Scale);
                }
                if (WindowState != FormWindowState.Minimized) s.WindowMaximized = WindowState == FormWindowState.Maximized;
            }
            catch { }
        }

        void ShutdownCore()
        {
            if (_shutdownDone) return;
            _shutdownDone = true;
            _exiting = true;
            try { _previewTimer.Stop(); _previewCatchUp.Stop(); } catch { }
            // a main slider release still waiting for a double-click's time (_masterHold): its
            // value is kept and saved with the profile below (_app.Shutdown)
            try
            {
                if (_masterHold.Enabled)
                {
                    _masterHold.Stop();
                    if (Math.Abs(_master.Value / 100.0 - _masterCommitted) >= 0.005) _app.SetMasterBrightness(_master.Value / 100.0, true);
                }
            }
            catch { }
            if (_watching) _watch.Dispose();
            try { _app.DevicesChanged -= OnDevicesChanged; } catch { }
            try { _app.Store.NoticeChanged -= OnStoreNotice; } catch { }
            // the lights first - the app stops the loop and writes the devices before its own slow
            // clean-ups (RgbAppContext.Shutdown) -, the command pipe (its stop connects to it, up to 200 ms) and the tray icon
            // (Explorer may answer late while Windows ends the session) after them: they came first, while the devices kept
            // what they showed. A command that comes meanwhile is refused (SyncCommandServer)
            try { _app.Shutdown(_stopMode); } catch { }
            try { if (_commands != null) { _commands.Dispose(); _commands = null; } } catch { }
            try { if (_tray != null) { _tray.Dispose(); _tray = null; } } catch { }
        }

        /// <summary>
        /// A language change, a controller plugged in after the start (the strip's and the setup page's Restart), a package
        /// tool's restart (HardwareFlows.OfferRestart): saves everything, starts a fresh copy of this exe (--wait takes the
        /// mutex once we are gone) and exits.
        /// With the rights this copy has: an elevated copy in "Run with administrator rights" mode starts
        /// the elevated copy straight away (RestartApplication(true)). It went down to the normal-level launch task, and the
        /// copy that started handed over to the elevated one again - two starts and two waits for the lock, the normal-level
        /// task registered again at every restart, and a UAC prompt out of the blue when the elevated task was missing. The
        /// normal level when the option is off: its own switch, turned off, passes false; the
        /// data restore passes what the restored settings ask for (SettingsPage.RestartsElevated) - it passed false always.
        /// </summary>
        public bool RestartApplication() { return RestartApplication(Installer.IsElevated && Installer.RunAsAdminMode); }

        /// <summary>
        /// A feature that needs administrator rights was tried without them (a layer's dimmed setting - ParamPanel,
        /// e.g. the Key indicators effect's Fn lock -, a dimmed condition of the trigger editor, the EC dump
        /// tool's read): says why and asks whether to switch the app to administrator mode. Yes: once the caller's
        /// handler (and a dialog page it may sit in) is out of the way, "Run with administrator rights" is switched on
        /// and the app restarts elevated (the one UAC prompt; from then on the launch task starts it without one); a
        /// declined prompt - or an elevated start that failed - switches the option off again and says so. No: nothing
        /// changes. Returns whether the user said yes (a dialog page should close then).
        /// </summary>
        public bool OfferAdministratorMode(Control owner, string reason)
        {
            if (Installer.IsElevated || _exiting) return false;
            // the reason is the reading driver's (its Access); one that gives none leaves the question alone,
            // not below two empty lines
            string why = (reason ?? "").Trim();
            string text = (why.Length > 0 ? why + "\r\n\r\n" : "") + L.T("Run the app with administrator rights from now on? It restarts, and Windows asks for permission once.");
            if (!Dialogs.Confirm(owner ?? this, L.T("Administrator rights needed"), text, L.T("Yes"), L.T("No"), false)) return false;
            BeginInvoke((Action)delegate
            {
                if (_exiting) return;
                if (_current != null && !_current.CanLeave()) return;   // unsaved edits kept: nothing changes
                _app.Settings.RunAsAdmin = true; Installer.RunAsAdminMode = true; _app.Store.SaveSettings();
                _app.Store.Log("Run as administrator: switched on for a feature that needs it");
                if (RestartApplication(true)) return;
                // the elevated copy did not start (the prompt was declined, or the start failed - the "Restart:" line
                // says which): back to normal mode, so the next start does not ask out of the blue
                _app.Settings.RunAsAdmin = false; Installer.RunAsAdminMode = false; _app.Store.SaveSettings();
                _app.Store.Log("Run as administrator: the elevated copy did not start (the prompt declined or the start failed); the option is off again");
                if (_settings != null) _settings.RefreshRights();
                Dialogs.Message(this, L.T("Administrator rights needed"), L.T("Windows did not grant the rights, so the option stays off."));
            });
            return true;
        }

        /// <summary>
        /// Like RestartApplication(); elevated = the new copy must run with administrator rights ("Run with
        /// administrator rights"): through the elevated launch task when it exists (no prompt), else through UAC -
        /// from an elevated copy as well through the task, else as a child of this copy, which
        /// inherits its rights (no prompt either). elevated = false from an elevated instance goes through the normal-level
        /// launch task, because a child process would inherit the elevation. Returns false when nothing happened: unsaved
        /// edits kept the page or an open dialog page (DialogsLetGo), or the new copy did not start - the elevation prompt
        /// declined, or any other failure (the log's "Restart:" line says which) - and the app keeps running as it is.
        /// </summary>
        public bool RestartApplication(bool elevated)
        {
            if (_exiting) return false;
            // an open dialog page asks first as well (DialogsLetGo): the strip's Restart stays clickable above one
            if (!DialogsLetGo(this)) return false;
            if (_current != null && !_current.CanLeave()) return false;
            try { _app.FlushPendingSave(); } catch { }
            SaveWindowSettings();
            bool started = false;
            try
            {
                // the launch tasks start the installed copy: a development run starts itself again (--dev),
                // elevated through the prompt; going back to normal rights it stays elevated until it is restarted by hand
                if (!DevRun.Enabled)
                {
                    // the elevated task from an elevated copy too: the copy starts as every elevated start does
                    if (elevated) started = Installer.RunLaunchTask(true, new[] { "--wait", "--elevated-launch" });
                    else if (Installer.IsElevated) { Installer.CreateLaunchTask(false); started = Installer.RunLaunchTask(false, new[] { "--wait" }); }
                }
                if (!started)
                {
                    string args = (DevRun.Enabled ? "--dev " : "") + (elevated ? "--wait --elevated-launch" : "--wait");
                    var psi = new System.Diagnostics.ProcessStartInfo(RgbAppContext.ExePath, args);
                    // up to the rights through UAC ("runas"); an elevated copy's child has them already
                    bool prompt = elevated && !Installer.IsElevated;
                    psi.UseShellExecute = prompt;
                    if (prompt) psi.Verb = "runas";
                    psi.WorkingDirectory = System.IO.Path.GetDirectoryName(RgbAppContext.ExePath);
                    System.Diagnostics.Process.Start(psi);
                }
            }
            catch (Exception ex)
            {
                _app.Store.Log("Restart: " + ex.Message);
                // the new copy did not start: this one keeps running. Only a declined
                // elevation prompt kept it before; a start that failed otherwise (the exe gone, a program blocking it)
                // went on to exit - and nothing ran the lights any more. A plain restart says so here. One up to the
                // rights says nothing here, whatever the cause - the prompt declined (ERROR_CANCELLED) or the start failed:
                // both callers (OfferAdministratorMode, Settings' "Run with administrator rights") answer it, switch
                // the option off again and tell the user that Windows did not grant the rights; the line above names
                // the cause. An elevated copy that keeps its rights (RestartApplication())
                // is a plain restart: its callers answer nothing
                if (!elevated || Installer.IsElevated) Dialogs.Message(this, L.T("Restart"), L.T("The app could not be started again:") + " " + L.Why(ex));
                return false;
            }
            _stopMode = StopMode.None;   // the new instance takes over the devices in a moment
            ExitApplication();
            return true;
        }

        /// <summary>
        /// Tray "Exit", the exit signal once its question is answered (ExitForSignal), a restart, the end of a shots run:
        /// saves, stops everything (_stopMode: at a plain exit a streamed zone keeps playing an in-device version of its
        /// design where its device can) and ends the message loop. The window's own since the exit signal goes through
        /// ExitForSignal: a caller from outside would skip the question about unsaved edits.
        /// </summary>
        void ExitApplication()
        {
            if (_exiting) return;
            _exiting = true;
            if (Visible) SaveWindowSettings();
            ShutdownCore();
            try { Close(); } catch { }
            Application.Exit();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try { _previewTimer.Dispose(); _previewCatchUp.Dispose(); _masterHold.Dispose(); if (_prebuild != null) _prebuild.Dispose(); } catch { }
                _app.ProfileChanged -= OnProfileChanged;
                try { _app.Loop.PreviewPublished -= OnLoopPreview; } catch { }
                _app.BrightnessChanged -= OnBrightnessChanged;
                _app.DesignChanged -= OnDesignChanged;
                try { _app.DevicesChanged -= OnDevicesChanged; } catch { }
                try { _app.Store.NoticeChanged -= OnStoreNotice; } catch { }
                if (_tray != null) { _tray.Dispose(); _tray = null; }
            }
            base.Dispose(disposing);
        }
    }
}
