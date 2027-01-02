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
using System.Text;
using RgbManagerForMsiLaptops.Engine;
using RgbManagerForMsiLaptops.Ui;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// The welcome: the app's first screens after an install (on Windows the setup window has
    /// said welcome: InstallerForm), one question a screen.
    /// What the app found on this laptop; which keyboard it has (always asked: the app's own finding is only the suggestion on
    /// top) and what is printed on its keys; which its other lights are; the mapping tool where no package is right; a check of
    /// every part with the lights on; and - where the project learns something from it - the device report, which its user can
    /// open a request on GitHub with. Nothing goes past it, and it never says that lights are ready which its user said are
    /// not: the last screen names them, and the main window keeps saying so (AppSettings.SetupOpen). The setup page keeps what
    /// comes later: a controller that is new or gone, a package that is missing. Settings › Hardware opens the welcome again, or
    /// its report alone.
    /// UI thread only.
    /// </summary>
    public sealed class WelcomePage : PageBase
    {
        public enum Step { Found, Choose, NotHere, Legends, Verify, Report, Done }

        /// <summary>Where the check of a part stands: its controller does not answer (yet), may its memory be written, is all of it lit, is one place of it lit - and the two that follow a "No".</summary>
        public enum Check { Waiting, MayWrite, Whole, WholeNo, Place, PlaceNo }

        readonly DarkLabel _title, _text, _found, _privacy;
        readonly DarkButton _left, _third, _second, _next;
        readonly Dictionary<DarkButton, Action> _does = new Dictionary<DarkButton, Action>();
        readonly ScrollHost _gallery;   // Choose: the packages of the controller asked about
        readonly List<PackageCard> _cards = new List<PackageCard>();
        PackageCard _card;
        readonly DarkTextBox _report;   // Report: the whole text
        readonly ToggleSwitch _autostart;
        LedViewBase _view;              // Verify: the picture of the zone asked about; Legends: of the keyboard
        ZoneInfo _viewZone;

        Step _step;
        PackageChoice _keyboard;        // the controller the keyboard is asked for (null: the app knows none on this laptop)
        readonly List<PackageChoice> _asks = new List<PackageChoice>();   // the keyboard's first, then every other controller there is a package for
        int _ask;
        Package _suggested, _picked;    // the keyboard package on top, and the one the user chose (null: none)
        string _mapped = "";            // the package the user made in this welcome with the mapping tool ("": none)
        readonly DropDown _legends;     // Legends: the layout printed on the keys
        string[] _layouts;
        string _layout;                 // the layout taken in this welcome (null: none yet)
        Action _afterLegends;
        bool _open;                     // Done: what was chosen waits for a restart
        readonly Dictionary<string, string> _chosen = new Dictionary<string, string>(StringComparer.Ordinal);   // controller -> the package chosen in this welcome

        readonly List<WelcomePart> _parts = new List<WelcomePart>();
        readonly List<PartAnswer> _answers = new List<PartAnswer>();
        int _part;
        Check _check;
        bool _lit;                      // the laptop shows the check
        string _reportText = "";        // Report: what is shown, as it is copied and saved
        Action _reportBack;             // ...and where its "Back" leads (null: it is a step of the setup, and goes on)

        /// <summary>The user is through.</summary>
        public event Action Finished;

        public WelcomePage(RgbAppContext app) : base(app)
        {
            Explain.Set(this, L.T("Setup"), L.T("Finds the lights of this laptop and checks them with you."));
            _title = new DarkLabel(); _title.Bold = true; _title.FontPx = 26; _title.AutoSize = false; _title.Wrap = true; Controls.Add(_title);
            _text = new DarkLabel(); _text.FontPx = 15; _text.AutoSize = false; _text.Wrap = true; _text.Dim = true; Controls.Add(_text);
            _found = new DarkLabel(); _found.FontPx = 15; _found.AutoSize = false; _found.Wrap = true; Controls.Add(_found);
            _gallery = new ScrollHost(); Controls.Add(_gallery);

            _legends = new DropDown(); _legends.Size = Theme.SZ(300, 30); Controls.Add(_legends);
            _legends.SelectedIndexChanged += delegate { ShowLegends(_layouts[_legends.SelectedIndex]); };
            Explain.Set(_legends, L.T("Key legends"), L.T("What the keyboard pictures print on the keys."));

            _report = new DarkTextBox(); _report.Multiline = true; _report.ReadOnly = true; _report.WordWrap = true; _report.Font = Theme.Mono(12); Controls.Add(_report);
            Explain.Set(_report, L.T("Device report"), L.T("Shows what the app knows about this laptop, to ask for support with it."));
            _privacy = new DarkLabel(); _privacy.AutoSize = false; _privacy.Wrap = true; _privacy.Muted = true; Controls.Add(_privacy);
            _privacy.Text = L.T("It has no name, no serial number and nothing about you in it. What you write on GitHub can be read by everybody.");

            _autostart = new ToggleSwitch(L.T("Start with the session")); _autostart.SwitchFirst = true; Controls.Add(_autostart);
            _autostart.CheckedChanged += delegate { ApplyAutostart(_autostart); };
            Explain.Set(_autostart, _autostart.Label, L.T("The app starts with the session and waits in the tray."));   // (it is shown on Linux alone)

            _left = NewButton(); _third = NewButton(); _second = NewButton(); _next = NewButton(); _next.Primary = true;
            if (App.Settings.WelcomeGoesOn) GoOn(); else Begin();
        }

        DarkButton NewButton()
        {
            var b = new DarkButton(""); b.AutoSizeToText = true;
            b.Click += delegate { _does[b](); };
            Controls.Add(b);
            return b;
        }

        /// <summary>From the first screen: a first start, and the button on Settings › Hardware.</summary>
        public void Begin()
        {
            _answers.Clear(); _parts.Clear(); _chosen.Clear(); _layout = null; _mapped = ""; _picked = null;
            ReadControllers();
            Show(Step.Found);
        }

        /// <summary>At the check of the lights, after the restart that brought the zones of the package chosen.</summary>
        void GoOn()
        {
            AppSettings s = App.Settings;
            ReadControllers();
            _suggested = App.Packages.Find(s.WelcomeSuggested);
            _picked = App.Packages.Find(s.WelcomePicked);
            Package made = s.DeviceChoices.TryGetValue(s.WelcomeMapped, out string id) ? App.Packages.Find(id) : null;
            _mapped = made != null && made.Source == PackageSource.User ? id : "";   // (else the app ended before the tool installed one)
            ForgetRestart();
            if (_mapped.Length > 0 && _keyboard != null && _keyboard.Package != null && _keyboard.Package.Id == _mapped) AskLegends(_keyboard.Package, StartVerify);
            else StartVerify();
        }

        void ReadControllers()
        {
            List<PackageChoice> choices = App.ControllersInZoneOrder();
            _keyboard = WelcomeRules.KeyboardOf(choices);
            _suggested = WelcomeRules.Suggested(KeyboardPackages(), App.Machine);
            _asks.Clear(); _asks.Add(_keyboard);
            foreach (PackageChoice ch in choices) if (ch != _keyboard && ch.Candidates.Count > 0) _asks.Add(ch);
        }

        List<Package> KeyboardPackages() { return _keyboard != null ? _keyboard.Candidates : WelcomeRules.Keyboards(App.Packages, App.Machine); }

        // ------------------------------------------------------------------ the screens

        void Show(Step step)
        {
            _step = step;
            if (step != Step.Verify) Darken();
            _found.Visible = step == Step.Found || step == Step.Done;
            _legends.Visible = step == Step.Legends;
            _gallery.Visible = step == Step.Choose;
            _report.Visible = _privacy.Visible = step == Step.Report;
            _autostart.Visible = false;
            _text.Dim = step != Step.Verify;   // (there it is the question itself)
            _next.Enabled = true;
            if (step != Step.Verify && step != Step.Legends) SetView(null, null);
            switch (step)
            {
                case Step.Found: ShowFound(); break;
                case Step.Choose: ShowGallery(); break;
                case Step.NotHere: ShowNotHere(); break;
                case Step.Legends: break;   // (AskLegends filled it)
                case Step.Verify: ShowCheck(); break;
                case Step.Report: ShowReport(); break;
                default: ShowDone(); break;
            }
            LayoutStep();
            if (step == Step.Choose) { _gallery.ScrollTo(0); if (_card != null) _gallery.BringIntoSight(_card); }   // (one chosen before can be far down)
            if (IsPageVisible) (_next.Enabled ? _next : step == Step.Choose ? _left : _second).Focus();   // (Enter takes no keyboard that was not chosen)
        }

        /// <summary>The row of buttons: one at the left, the others at the right, the last one highlighted; a null text is no button.</summary>
        void Buttons(string left, Action onLeft, string third, Action onThird, string second, Action onSecond, string next, Action onNext)
        {
            Set(_left, left, onLeft); Set(_third, third, onThird); Set(_second, second, onSecond); Set(_next, next, onNext);
        }

        void Set(DarkButton b, string text, Action does)
        {
            b.Visible = text != null;
            b.Text = text ?? "";
            _does[b] = text != null ? does : null;   // (LayoutStep gives a button without one no room)
        }

        // ---- what the app found

        void ShowFound()
        {
            _text.Text = App.Machine.Product;
            bool fresh;
            List<string> lines = WelcomeRules.FoundLines(App, out fresh).ConvertAll(l => "•  " + l);
            if (fresh) Buttons(null, null, null, null, L.T("Continue"), AskFirst, L.T("Restart"), delegate { Restart(); });
            else Buttons(null, null, null, null, L.T("Check again"), delegate { App.ScheduleRescan(false); Show(Step.Found); }, L.T("Continue"), AskFirst);
            _title.Text = WelcomeRules.FoundTitle(lines.Count);
            if (lines.Count == 0) lines = WelcomeRules.NoneFound();
            _found.Text = string.Join("\r\n\r\n", lines.ToArray());
        }

        void AskFirst() { _ask = 0; Show(Step.Choose); }

        // ---- which keyboard

        void ShowGallery()
        {
            PackageChoice ch = _asks[_ask];
            bool keyboard = _ask == 0;
            List<Package> packages = keyboard ? KeyboardPackages() : ch.Candidates;
            if (packages.Count == 0) { NotHere(); return; }
            Package suggested = keyboard ? _suggested : WelcomeRules.Suggested(packages, App.Machine);
            if (suggested == null && !keyboard) suggested = ch.Package;   // (the lights beside a keyboard go by their controller: few packages name a laptop)
            // the one the user chose before stands, else the suggestion; where nothing names this laptop, no keyboard is chosen
            string before;
            if (ch == null) before = _picked != null ? _picked.Id : null;
            else if (!_chosen.TryGetValue(ch.Controller.Key, out before) && ch.Reason == ChoiceReason.Remembered) before = ch.Package.Id;
            foreach (PackageCard c in _cards) { _gallery.Content.Controls.Remove(c); c.Dispose(); }
            _cards.Clear();
            foreach (Package p in packages)
            {
                var card = new PackageCard(p, App.Machine, ch != null ? ch.Controller : null, PackagePickerDialog.Why(p, App.Machine, before, null), !keyboard && suggested != null && p.Id == suggested.Id);
                Explain.Set(card, HardwareText.PackageName(p), L.T("Click the one with the same keys in the same places as yours."));
                card.Chosen += delegate(object s, EventArgs e) { Choose((PackageCard)s); };
                card.DoubleChosen += delegate(object s, EventArgs e) { Choose((PackageCard)s); BeginInvoke((Action)TakeChosen); };   // (the next gallery disposes this card: not inside its own click)
                _cards.Add(card); _gallery.Content.Controls.Add(card);
            }
            // the other lights are asked for by what they are, "Matrix bar and Lid logo", as the keyboard is
            _title.Text = keyboard ? L.T("Which one is your keyboard?") : WelcomeRules.LightsOf(suggested ?? packages[0]);
            _text.Text = keyboard ? "" : packages.Count > 1 ? L.T("Which ones are yours?") : L.T("Are these yours?");
            Buttons(L.T("Back"), delegate { if (_ask > 0) { _ask--; Show(Step.Choose); } else Show(Step.Found); }, null, null,
                    keyboard ? L.T("My keyboard is not here") : L.T("None of these"), NotHere, L.T("Continue"), TakeChosen);
            Choose(_cards.Find(c => c.Package.Id == before) ?? _cards.Find(c => suggested != null && c.Package.Id == suggested.Id));
        }

        void Choose(PackageCard card)
        {
            _card = card;
            foreach (PackageCard c in _cards) c.Selected = ReferenceEquals(c, card);
            _next.Enabled = card != null;
            if (card != null && IsPageVisible) _next.Focus();
        }

        void TakeChosen()
        {
            if (_step != Step.Choose || _card == null) return;
            PackageChoice ch = _asks[_ask];
            Take(ch, _card.Package);
        }

        /// <summary>The package is the user's choice for the controller (null: the app knows none on this laptop); for the keyboard its legends are asked next.</summary>
        void Take(PackageChoice ch, Package p)
        {
            if (_ask == 0) _picked = p;
            if (ch != null) { App.UseLights(ch.Controller.Key); _chosen[ch.Controller.Key] = p.Id; App.RememberChoice(ch.Controller.Key, p.Id); }
            if (_ask == 0 && ch != null) AskLegends(p, AskNext); else AskNext();
        }

        // ---- what is printed on its keys

        /// <summary>The layout printed on the keys (WelcomeRules.PrintFirst: which one stands there).</summary>
        void AskLegends(Package p, Action then)
        {
            string error;
            ZoneInfo zone = DevicePackages.Zone(p, DevicePackages.KeyboardZoneId(p), null, out error);
            if (zone == null) { then(); return; }
            _afterLegends = then;
            List<string> ids = WelcomeRules.Prints();
            _layouts = ids.ToArray();
            _legends.Items = ids.ConvertAll(WelcomeRules.PrintName).ToArray();
            string id0 = _layout ?? WelcomeRules.PrintFirst(App, zone);
            _legends.SetSelectedIndexSilent(Array.IndexOf(_layouts, id0));
            KeyLabels.LegendSource = id0;
            _title.Text = L.T("What is printed on your keys?");
            _text.Text = "";
            bool back = then == AskNext;   // (after the mapping tool's restart there is no gallery to go back to)
            Buttons(back ? L.T("Back") : null, delegate { KeyLabels.LegendSource = KeyLabels.Effective(App.Settings.KeyLegends); Show(Step.Choose); }, null, null, null, null, L.T("Continue"), TakeLegends);
            SetView(zone, null);
            Show(Step.Legends);
        }

        void ShowLegends(string layout)
        {
            KeyLabels.LegendSource = layout;
            SettingsPage.ReloadKeyboards(_view);
        }

        void TakeLegends()
        {
            App.Settings.KeyLegends = _layout = _layouts[_legends.SelectedIndex];
            App.Store.SaveSettings();
            SettingsPage.ReloadKeyboards(FindForm());   // (the start page's pictures are there already)
            _afterLegends();
        }

        void AskNext()
        {
            if (++_ask < _asks.Count) { Show(Step.Choose); return; }
            // a package other than the one in use brings its zones with a restart, and lights that are not the user's go with one: the
            // welcome does it and goes on by itself
            if (Waiting() != null || App.UsedLightsChanged)
            {
                NoteRestart("");
                if (Restart()) return;
                ForgetRestart();
                Learned();   // it runs on with the old package: there is nothing to check yet
            }
            else StartVerify();
        }

        PackageChoice Waiting() { return WelcomeRules.Waiting(App, _asks, _mapped); }
        void NoteRestart(string mapping) { WelcomeRules.NoteRestart(App, _suggested, _picked, mapping, true); }
        void ForgetRestart() { WelcomeRules.ForgetRestart(App); }

        /// <summary>Starts the app again; false: it runs on (the main window said why). The pictures never do.</summary>
        bool Restart()
        {
            var main = FindForm() as MainForm;
            return main != null && !UiTest.Enabled && main.RestartApplication();
        }

        // ---- "my keyboard is not here"

        void NotHere()
        {
            if (_ask == 0) _picked = null;
            // nothing to map and no general layout: the page said what the first one had said, and asked for nothing
            if (!CanMap(_asks[_ask]) && GeneralOf(_asks[_ask]) == null) GoOnWithout(); else Show(Step.NotHere);
        }

        /// <summary>Its controller shows frames, so that the mapping tool can light one light after another.</summary>
        bool CanMap(PackageChoice ch)
        {
            ILightingDevice device = ch != null ? App.DeviceOfKey(ch.Controller.Key) : null;
            return ch != null && (device == null || (RgbAppContext.CapsOf(device) & LightCaps.Stream) != 0);
        }
        Package GeneralOf(PackageChoice ch) { return ch != null ? ch.Candidates.Find(p => p.IsGeneric && HardwareText.HasKeyboard(p) == (_ask == 0)) : null; }

        /// <summary>Lights that are not the user's are left alone: until then they were tested and shown as the app had found them.</summary>
        void GoOnWithout()
        {
            if (_asks[_ask] != null) App.LeaveLights(_asks[_ask].Controller.Key);
            AskNext();
        }

        void ShowNotHere()
        {
            PackageChoice ch = _asks[_ask];
            bool map = CanMap(ch);
            // the general layout is a choice of its own: "not now" kept the keyboard the app had found, as if nothing had been said
            Package general = GeneralOf(ch);
            Action take = general != null ? (Action)delegate { Take(ch, general); } : GoOnWithout;
            _title.Text = _ask == 0 ? L.T("Your keyboard is not here yet") : L.T("The app does not know your lights yet");
            _text.Text = map ? L.T("You can add it: the app lights one key after another, and you click each one on the picture.") : L.T("The app uses the general layout for it.");
            // Back to the gallery - or, for a controller that no package describes, to the first screen: it has no gallery, and
            // Back came out on this screen again
            Step back = ch != null && ch.Candidates.Count == 0 ? Step.Found : Step.Choose;
            Buttons(L.T("Back"), delegate { Show(back); }, null, null, !map ? null : general != null ? L.T("Use the general layout") : L.T("Go on without it"), take,
                    map ? L.T("Map the lights") : L.T("Continue"), map ? (Action)delegate { Map(ch); } : take);
        }

        /// <summary>
        /// The LED mapping tool for a controller. What it installs is used after a restart, which the tool offers itself: the
        /// welcome goes on after it. Put off, the welcome goes past the check: the new package has no lights to show yet.
        /// </summary>
        void Map(PackageChoice ch)
        {
            Package picked = _picked;
            var main = FindForm() as MainForm;
            Darken();
            if (ch == _keyboard) _picked = null;
            NoteRestart(ch.Controller.Key);
            string made = HardwareFlows.MakePackage(this, App, ch);
            if (main == null || main.Exiting) return;   // the app starts again: what was noted is for the next start
            ForgetRestart();
            if (made != null) { _mapped = made; App.UseLights(ch.Controller.Key); Learned(); }
            else _picked = picked;
        }

        // ---- the check of the lights

        void StartVerify()
        {
            _parts.Clear(); _parts.AddRange(WelcomeRules.Parts(App));
            _answers.Clear(); _part = -1;
            NextPart();
        }

        void NextPart()
        {
            if (++_part >= _parts.Count) { Learned(); return; }
            ZoneInfo z = _parts[_part].Zone;
            _answers.Add(new PartAnswer { Zone = DeviceReport.ZoneName(z.Package, z.Id, z.Type) });
            StartPart();
        }

        void StartPart()
        {
            WelcomePart p = _parts[_part];
            ILightingDevice d = App.DeviceOfKey(p.Choice.Controller.Key);
            Enter(RgbAppContext.StatusOf(d) != DeviceStatus.Connected ? Check.Waiting : p.InMemory && p.OwnColor == null ? Check.MayWrite : Check.Whole);
        }

        void Enter(Check check) { _check = check; Show(Step.Verify); }

        void ShowCheck()
        {
            WelcomePart p = _parts[_part];
            PartAnswer a = _answers[_part];
            string name = ZoneText.Label(p.Zone);
            _title.Text = _parts.Count > 1 ? L.F("Let's check the lights ({0} of {1})", _part + 1, _parts.Count) : L.T("Let's check the lights");
            List<int> lit = _check == Check.Whole ? p.All : _check == Check.Place ? p.Place : null;
            SetView(p.Zone, lit ?? (_check == Check.MayWrite ? p.All : new List<int>()));
            switch (_check)
            {
                case Check.Waiting:
                    string rights = RgbAppContext.RightsOf(App.DeviceOfKey(p.Choice.Controller.Key));
                    _text.Text = rights.Length > 0 ? name + ": " + L.T("Needs administrator rights") : L.F("{0}: waiting for an answer…", name);
                    Buttons(null, null, null, null, rights.Length > 0 ? L.T("Details") : null, delegate { AskRights(rights); }, L.T("Continue"), NextPart);   // (it stays in use: "Go on without it" leaves a light out)
                    break;
                case Check.MayWrite:
                    _text.Text = L.F("{0}: for this check the app writes green into the controller's memory, and your own lighting back afterwards. Go on?", name);
                    Buttons(null, null, null, null, L.T("No"), NextPart, L.T("Yes"), delegate { Enter(Check.Whole); });
                    break;
                case Check.Whole:
                    _text.Text = p.AskLit(name);
                    Buttons(null, null, null, null, L.T("No"), delegate { a.Whole = PartAnswer.No; Enter(Check.WholeNo); },
                            L.T("Yes"), delegate { a.Whole = PartAnswer.Yes; if (p.Place != null) Enter(Check.Place); else IsRight(p); });
                    break;
                case Check.WholeNo:
                    _text.Text = L.T("Close other lighting programs, and turn the lights up with the laptop's own light key. Then try again.");
                    Buttons(L.T("Go on without it"), PartWithout, null, null, p.Choice.Candidates.Count > 1 ? L.T("Choose another one") : null, delegate { ChooseAgain(p.Choice); }, L.T("Try again"), delegate { Enter(Check.Whole); });
                    break;
                case Check.Place:
                    _text.Text = p.AskPlace(name);
                    Buttons(null, null, null, null, L.T("No"), delegate { a.Place = PartAnswer.No; Enter(p.OwnColor != null ? Check.WholeNo : Check.PlaceNo); },
                            L.T("Yes"), delegate { a.Place = PartAnswer.Yes; IsRight(p); });
                    break;
                default:
                    _text.Text = L.T("Choose another picture, or show the app where each light is.");
                    Action map = delegate { Map(p.Choice); };
                    if (p.Choice.Candidates.Count > 1) Buttons(L.T("Go on without it"), PartWithout, null, null, L.T("Map the lights"), map, L.T("Choose another one"), delegate { ChooseAgain(p.Choice); });
                    else Buttons(L.T("Go on without it"), PartWithout, null, null, null, null, L.T("Map the lights"), map);
                    break;
            }
            Control window = FindForm();
            if (lit == null) Darken();
            else if (window != null && window.Visible) { App.LightOnly(p.Zone, lit, p.InMemory); _lit = true; }   // (a window that waits in the tray asks nothing: WindowShown lights them)
        }

        /// <summary>A part that did not light up as asked, and the user goes on: it is not used. The report says what did not light up.</summary>
        void PartWithout()
        {
            WelcomePart p = _parts[_part];
            App.LeaveLights(p.Choice.Controller.Key, p.Zone.Id);
            NextPart();
        }

        /// <summary>All that was asked about the part was right: its package is the user's choice from now on, and not asked about again.</summary>
        void IsRight(WelcomePart p)
        {
            App.RememberChoice(p.Choice.Controller.Key, p.Choice.Package.Id);
            p.Choice.Reason = ChoiceReason.Remembered;
            NextPart();
        }

        /// <summary>The app starts again as the administrator when the user says so, and goes on here.</summary>
        void AskRights(string why)
        {
            var main = FindForm() as MainForm;
            if (main != null && main.OfferAdministratorMode(this, why)) NoteRestart("");
        }

        void ChooseAgain(PackageChoice ch)
        {
            if (!_asks.Contains(ch)) _asks.Add(ch);
            _ask = _asks.IndexOf(ch);
            _asks.RemoveRange(_ask + 1, _asks.Count - _ask - 1);   // (the ones after it are answered)
            Show(Step.Choose);
        }

        /// <summary>Ends the check's lights: every zone shows its own lighting again.</summary>
        void Darken()
        {
            if (!_lit) return;
            _lit = false;
            App.StopCheck();
        }

        // ---- the report

        void Learned()
        {
            if (WelcomeRules.WorthReporting(App.ControllersInZoneOrder(), _suggested, _picked, _mapped.Length > 0, _answers)) AskForSupport(null); else Show(Step.Done);
        }

        void AskForSupport(Action back)
        {
            _reportText = WelcomeRules.Report(App, _suggested, _picked, _answers, _mapped.Length > 0 ? App.UserPackage(_mapped) : null);
            _reportBack = back;
            Show(Step.Report);
        }

        /// <summary>The report of the laptop as it is, without a setup; back: where its "Back" leads. The setup stands at its beginning after it.</summary>
        public void OpenReport(Action back)
        {
            _reportText = WelcomeRules.Report(App);
            _reportBack = delegate { Begin(); back(); };
            Show(Step.Report);
        }

        void ShowReport()
        {
            _title.Text = L.T("Help the app support more laptops");
            _text.Text = L.T("The app copies this report and opens a form on GitHub: paste it there.");
            _report.Text = _reportText.Replace("\n", "\r\n");
            Buttons(_reportBack != null ? L.T("Back") : null, delegate { _reportBack(); }, L.T("Save as file"), SaveReport, _reportBack == null ? L.T("Continue") : null, delegate { Show(Step.Done); }, L.T("Open GitHub"), OpenForm);
            Explain.Set(_next, L.T("Open GitHub"), L.T("Opens the project's form in your browser. It needs a free GitHub account."));
        }

        void OpenForm()
        {
            if (!Dialogs.Copy(FindForm(), L.T("Device report"), _reportText)) return;
            Link.Report.With(FindForm(), App, delegate(string at)
            {
                if (at == null) return;
                string form = DeviceReport.FormFor(at, App.Machine.Product);
                if (!UiUtil.OpenUrl(form)) Dialogs.Message(FindForm(), L.T("Device report"), L.T("The browser could not be opened. The report was copied; the form is here:") + "\r\n" + form);
            });
        }

        void SaveReport()
        {
            string file = Dialogs.SaveFile(FindForm(), L.T("Device report"), L.T("Device report"), ".json", "rgb-manager-device-report.json");
            if (file == null) return;
            try { File.WriteAllText(file, _reportText, new UTF8Encoding(false)); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { Dialogs.Message(FindForm(), L.T("Device report"), L.T("The file could not be written:") + " " + L.Why(ex)); }
        }

        // ---- the end

        void ShowDone()
        {
            bool lights = WelcomeRules.HasLights(App);
            PackageChoice waits = Waiting();
            var lines = new List<string>();
            for (int i = 0; i < _answers.Count; i++)
            {
                PartAnswer a = _answers[i];
                if (App.IsUnused(_parts[i].Choice.Controller.Key, _parts[i].Zone.Id)) continue;
                lines.Add("•  " + ZoneText.Label(_parts[i].Zone) + " - " + (a.Whole == PartAnswer.Yes ? L.T("works") : L.T("not checked")));
            }
            List<string> unused = WelcomeRules.Unused(App);
            foreach (string u in unused) lines.Add("•  " + u + " - " + L.T("not used"));
            if (waits != null) lines.Add("•  " + HardwareText.DriverName(waits) + " - " + L.T("after a restart"));
            _open = waits != null;
            _title.Text = _open ? L.T("The setup is not finished") : lights ? L.T("Your lights are ready") : L.T("The app cannot light this laptop yet");
            _text.Text = "";
            _found.Text = string.Join("\r\n\r\n", lines.ToArray());
            _autostart.Visible = lights && !OperatingSystem.IsWindows() && App.KnowsAutostart && !DevRun.Enabled;   // (the setup window asks it on Windows)
            _autostart.SetCheckedSilent(App.AutostartIsOn());
            // a light that is there and that the app does not know looks like nothing here: only its user can say so
            if (!_open) Buttons(lights ? L.T("A light is missing") : L.T("Ask for support"), delegate { AskForSupport(delegate { Show(Step.Done); }); }, null, null, unused.Count > 0 || !lights ? L.T("Setup again") : null, Begin, L.T("Open the app"), Finish);
            else Buttons(null, null, null, null, L.T("Open the app"), Finish, L.T("Restart"), delegate { NoteRestart(_mapped.Length > 0 ? waits.Controller.Key : ""); if (!Restart()) ForgetRestart(); });
        }

        void Finish()
        {
            App.Settings.SetupDone = true; App.Settings.SetupOpen = _open;
            App.Store.SaveSettings();
            if (App.UsedLightsChanged && Restart()) return;   // (what is not used leaves the app with it)
            Action h = Finished;
            if (h != null) h();
        }

        // ------------------------------------------------------------------ the page

        protected override void OnPageShown()
        {
            if (_step == Step.Legends) ShowLegends(_layouts[_legends.SelectedIndex]);
            WindowShown();
        }
        protected override void OnPageHidden()
        {
            Darken();
            if (_step == Step.Legends) KeyLabels.LegendSource = KeyLabels.Effective(App.Settings.KeyLegends);   // (left before it was taken)
        }
        public override void WindowHidden() { Darken(); }
        public override void WindowShown() { if (_step == Step.Verify && !_lit) ShowCheck(); }

        public override void OnDeviceStatusChanged()
        {
            if (!IsPageVisible) return;
            if (_step == Step.Found) { ShowFound(); LayoutStep(); }
            else if (_step == Step.Verify && _check == Check.Waiting && RgbAppContext.StatusOf(App.DeviceOfKey(_parts[_part].Choice.Controller.Key)) == DeviceStatus.Connected) StartPart();
        }

        /// <summary>The picture of a zone (null: none): these lights of it green and the others dark; lit null: every light white.</summary>
        void SetView(ZoneInfo zone, List<int> lit)
        {
            if (_view != null && !ReferenceEquals(_viewZone, zone)) { Controls.Remove(_view); _view.Dispose(); _view = null; }
            _viewZone = zone;
            if (zone == null) return;
            if (_view == null) { _view = ZoneViews.Create(zone); _view.Interactive = false; Controls.Add(_view); }
            var rgb = new byte[zone.Leds.Length * 3];
            int[] own = DevicePackages.FixedColor(zone), color = own ?? (lit == null ? new[] { 255, 255, 255 } : new[] { 0, 255, 0 });
            for (int i = 0; i < zone.Leds.Length; i++)
                if (lit == null || lit.Contains(zone.Leds[i].Id)) for (int c = 0; c < 3; c++) rgb[i * 3 + c] = (byte)color[c];
            _view.SetFrame(rgb);
        }

        /// <summary>The arrow keys choose a card of the gallery, as in "Choose another".</summary>
        protected override bool ProcessDialogKey(Keys keyData)
        {
            int at = _cards.IndexOf(_card), to = -1;
            if (_step == Step.Choose)
                switch (keyData)
                {
                    case Keys.Up: to = Math.Max(0, at - 1); break;
                    case Keys.Down: to = Math.Min(_cards.Count - 1, at + 1); break;
                    case Keys.Home: to = 0; break;
                    case Keys.End: to = _cards.Count - 1; break;
                }
            if (to < 0) return base.ProcessDialogKey(keyData);
            Choose(_cards[to]);
            _gallery.BringIntoSight(_cards[to]);
            return true;
        }

        // ------------------------------------------------------------------ layout

        protected override void OnResize(EventArgs e) { base.OnResize(e); LayoutStep(); }
        public override void Relayout() { _report.Font = Theme.Mono(12); LayoutStep(); base.Relayout(); }

        static int Wrapped(DarkLabel l, int w) { return UiUtil.MeasureWrap(l.Text, l.TextFont, Math.Max(1, w)).Height + Theme.S(4); }

        void LayoutStep()
        {
            if (_next == null) return;
            int pad = Theme.S(24), gap = Theme.S(8);
            int w = Math.Min(ClientSize.Width - pad * 2, Theme.S(900)), h = ClientSize.Height;
            if (w < 200 || h < 200) return;
            int x = (ClientSize.Width - w) / 2, y = Theme.S(36), bottom = h - pad - _next.Height;

            int right = x + w;
            foreach (DarkButton b in new[] { _next, _second, _third }) if (_does[b] != null) { b.Location = new Point(right - b.Width, bottom); right = b.Left - gap; }
            _left.Location = new Point(x, bottom);
            bottom -= Theme.S(20);

            _title.SetBounds(x, y, w, Wrapped(_title, w)); y = _title.Bottom + Theme.S(8);
            _text.SetBounds(x, y, w, _text.Text.Length > 0 ? Wrapped(_text, w) : 0); y = _text.Bottom + Theme.S(_text.Text.Length > 0 ? 20 : 8);
            int room = Math.Max(Theme.S(40), bottom - y);
            switch (_step)
            {
                case Step.Found: _found.SetBounds(x, y, w, Math.Min(room, Wrapped(_found, w))); break;
                case Step.Choose:
                    _gallery.SetBounds(x, y, w, room);
                    int cy = 0;
                    foreach (PackageCard c in _cards) { c.Width = _gallery.ContentWidth - Theme.S(4); c.Location = new Point(0, cy); cy = c.Bottom + gap; }   // (a card takes the height its width needs)
                    _gallery.Content.Height = Math.Max(1, cy - gap);
                    _gallery.UpdateScroll();
                    break;
                case Step.Report:
                    int privacy = Wrapped(_privacy, w);
                    _privacy.SetBounds(x, bottom - privacy, w, privacy);
                    _report.SetBounds(x, y, w, Math.Max(Theme.S(60), _privacy.Top - Theme.S(10) - y));
                    break;
                case Step.Done:
                    _found.SetBounds(x, y, w, _found.Text.Length > 0 ? Math.Min(room, Wrapped(_found, w)) : 0);
                    _autostart.Location = new Point(x, _found.Bottom + Theme.S(_found.Text.Length > 0 ? 24 : 0));
                    break;
                case Step.Legends:
                    _legends.Size = Theme.SZ(300, 30); _legends.Location = new Point(x, y);
                    y = _legends.Bottom + Theme.S(16); room = Math.Max(Theme.S(40), bottom - y);
                    goto default;
                default:
                    if (_view != null) _view.SetBounds(x, y, w, Math.Min(room, _viewZone.Type == ZoneType.Keyboard ? (int)(w * _viewZone.Height / _viewZone.Width) : ControllerPanel.ViewHeight(_viewZone, w)));
                    break;
            }
        }

        // ------------------------------------------------------------------ the pictures

        /// <summary>How many controllers are asked for, the keyboard's included.</summary>
        public int TestAsks { get { return _asks.Count; } }

        /// <summary>UI shots: a click on the gallery's card of a package; false: it is not there.</summary>
        public bool TestChoose(string package)
        {
            PackageCard card = _cards.Find(c => c.Package.Id == package);
            if (card != null) { Choose(card); _gallery.BringIntoSight(card); }
            return card != null;
        }

        /// <summary>UI shots and the loop self-test: a screen of the welcome; of the galleries, which (0 = the keyboards); of the check, the part and where it stands; of the end, WholeNo: after a "No".</summary>
        public void TestShow(Step step, int part = 0, Check check = Check.Whole)
        {
            if (step == Step.Legends) { AskLegends(_keyboard.Package, StartVerify); return; }
            if (step == Step.Report) { AskForSupport(null); return; }
            if (step != Step.Verify && check != Check.WholeNo) { _ask = step == Step.Choose ? part : 0; Show(step); return; }
            StartVerify();
            if (step == Step.Done) { _answers[0].Whole = PartAnswer.No; Show(step); return; }
            while (_step == Step.Verify && _part < part) NextPart();
            if (_step == Step.Verify) Enter(check);
        }
    }
}
