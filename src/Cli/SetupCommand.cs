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
using System.IO;
using System.Text;
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// "rmfml setup", for a laptop without a desktop: the window's setup (WelcomePage) as questions in a terminal, with the
    /// same rules (WelcomeRules), the same order and the same report. It runs in the app, a step for each answer: a reply carries the
    /// next question (CommandReply.Ask), the terminal's program asks it and sends what was typed back (ConsoleProgram.Talk).
    /// </summary>
    sealed class TerminalSetup
    {
        static TerminalSetup _now;   // the one setup under way, UI thread

        readonly RgbAppContext _app;
        readonly List<PackageChoice> _asks = new List<PackageChoice>();   // the keyboard's first (null: the app knows none here), then the other controllers
        readonly List<PartAnswer> _answers = new List<PartAnswer>();
        List<WelcomePart> _parts = new List<WelcomePart>();
        PackageChoice _keyboard;
        Package _suggested, _picked;
        int _at, _part;
        bool _lit;

        CommandOutput _out; CommandReply _reply;
        Action<string> _answer;   // what the next line typed is for

        TerminalSetup(RgbAppContext app) { _app = app; }

        /// <summary>The commands "setup", "setup answer …" and the steps the terminal's program takes by itself.</summary>
        public static void Run(RgbAppContext app, List<string> args, CommandOutput o, CommandReply reply)
        {
            string verb = args.Count == 0 ? "" : args[0].ToLowerInvariant();
            if (verb == "stop") { if (_now != null) _now.Darken(); _now = null; return; }
            if (verb == "" || verb == "go-on")
            {
                if (_now != null) _now.Darken();
                _now = new TerminalSetup(app);
            }
            else if (_now == null || verb != "answer") throw new CommandException(L.F("Like this: rmfml {0}", "setup"), 2);
            TerminalSetup s = _now;
            s._out = o; s._reply = reply;
            try
            {
                if (verb == "") s.Begin();
                else if (verb == "go-on") s.GoOn();
                else s._answer(args.Count > 1 ? args[1].Trim() : "");
            }
            catch { s.Darken(); _now = null; throw; }   // (a step that failed is the end: no check's light stays on)
            if (reply.Ask == null && reply.Restart == null) _now = null;   // the end
        }

        // ------------------------------------------------------------------ asking

        void Ask(string question, Action<string> answer) { _reply.Ask = _out.Question(question); _answer = answer; }

        /// <summary>Yes or no; nothing typed is yes, what is neither is asked again.</summary>
        void YesNo(string question, Action yes, Action no)
        {
            Ask(question + " [" + L.T("Yes") + "/" + L.T("No") + "]", delegate(string typed)
            {
                bool? b = typed.Length == 0 ? true : Said(typed);
                if (b == null) YesNo(question, yes, no); else if (b.Value) yes(); else no();
            });
        }

        /// <summary>"yes" and "no" and how they begin, in English and in the app's language; null: neither.</summary>
        static bool? Said(string typed)
        {
            foreach (string w in new[] { "yes", L.T("Yes") }) if (L.Begins(w, typed)) return true;
            foreach (string w in new[] { "no", L.T("No") }) if (L.Begins(w, typed)) return false;
            return null;
        }

        /// <summary>One of a list by its number; first (0 = none) is taken when nothing is typed, "no" is none of them (where no is given).</summary>
        void Number(string question, int count, int first, Action<int> take, Action no)
        {
            Ask(question + (first > 0 ? " [" + first + "]" : ""), delegate(string typed)
            {
                int n;
                if (typed.Length == 0 && first > 0) take(first - 1);
                else if (int.TryParse(typed, out n) && n >= 1 && n <= count) take(n - 1);
                else if (no != null && Said(typed) == false) no();
                else Number(question, count, first, take, no);
            });
        }

        // ------------------------------------------------------------------ the steps, in the window's order

        void ReadControllers()
        {
            List<PackageChoice> choices = _app.ControllersInZoneOrder();
            _keyboard = WelcomeRules.KeyboardOf(choices);
            _suggested = WelcomeRules.Suggested(KeyboardPackages(), _app.Machine);
            _asks.Clear(); _asks.Add(_keyboard);
            foreach (PackageChoice ch in choices) if (ch != _keyboard && ch.Candidates.Count > 0) _asks.Add(ch);
        }

        List<Package> KeyboardPackages() { return _keyboard != null ? _keyboard.Candidates : WelcomeRules.Keyboards(_app.Packages, _app.Machine); }

        void Begin()
        {
            ReadControllers();
            bool fresh;
            List<string> lines = WelcomeRules.FoundLines(_app, out fresh);
            _out.Head(WelcomeRules.FoundTitle(lines.Count));
            _out.Line("  " + _out.Dim(_app.Machine.Product));
            foreach (string l in lines) _out.Line("  " + l);
            if (lines.Count == 0) foreach (string l in WelcomeRules.NoneFound()) _out.Paragraph(l, 2);
            _at = 0;
            Choose();
        }

        void Choose()
        {
            PackageChoice ch = _asks[_at];
            bool keyboard = _at == 0;
            List<Package> packages = keyboard ? KeyboardPackages() : ch.Candidates;
            if (packages.Count == 0) { NotHere(); return; }
            Package suggested = keyboard ? _suggested : WelcomeRules.Suggested(packages, _app.Machine) ?? ch.Package;
            string before = ch != null && ch.Reason == ChoiceReason.Remembered ? ch.Package.Id : null;
            int first = packages.FindIndex(p => p.Id == before);
            if (first < 0) first = packages.FindIndex(p => suggested != null && p.Id == suggested.Id);
            if (!keyboard && packages.Count == 1)
            {
                _out.Head(WelcomeRules.LightsOf(packages[0]));
                YesNo(L.T("Are these yours?"), delegate { Take(packages[0]); }, NotHere);
                return;
            }
            _out.Head(keyboard ? L.T("Which one is your keyboard?") : WelcomeRules.LightsOf(suggested ?? packages[0]));
            var rows = new List<string[]>();
            for (int i = 0; i < packages.Count; i++)
            {
                string why = PackagePickerDialog.Why(packages[i], _app.Machine, before, null);
                if (why.Length == 0) why = PackageCard.Fits(packages[i], _app.Machine, !keyboard && packages[i] == suggested);
                rows.Add(new[] { _out.Bold(Typed.Place(i)), HardwareText.PackageName(packages[i]), _out.Dim(why) });
            }
            _out.Table(rows);
            Number(L.T("Its number, or \"no\" when it is not here:"), packages.Count, first + 1, i => Take(packages[i]), NotHere);
        }

        void Take(Package p)
        {
            PackageChoice ch = _asks[_at];
            if (_at == 0) _picked = p;
            if (ch != null) { _app.UseLights(ch.Controller.Key); _app.RememberChoice(ch.Controller.Key, p.Id); }
            if (_at == 0 && ch != null) AskPrint(p); else Next();
        }

        void AskPrint(Package p)
        {
            string error;
            ZoneInfo zone = DevicePackages.Zone(p, DevicePackages.KeyboardZoneId(p), null, out error);
            if (zone == null) { Next(); return; }
            List<string> ids = WelcomeRules.Prints();
            _out.Head(L.T("What is printed on your keys?"));
            var rows = new List<string[]>();
            for (int i = 0; i < ids.Count; i++) rows.Add(new[] { _out.Bold(Typed.Place(i)), WelcomeRules.PrintName(ids[i]) });
            _out.Table(rows);
            Number(L.T("Its number:"), ids.Count, ids.IndexOf(WelcomeRules.PrintFirst(_app, zone)) + 1, delegate(int i) { _app.Settings.KeyLegends = ids[i]; _app.SettingsWereChanged(); _app.Store.SaveSettings(); Next(); }, null);
        }

        /// <summary>"It is not here": the general layout where the controller has one; its lights are mapped in the window, key by key on the picture.</summary>
        void NotHere()
        {
            PackageChoice ch = _asks[_at];
            if (_at == 0) _picked = null;
            Package general = ch != null ? ch.Candidates.Find(p => p.IsGeneric && HardwareText.HasKeyboard(p) == (_at == 0)) : null;
            if (general != null) { _out.Line("  " + L.T("The app uses the general layout for it.")); Take(general); return; }
            if (ch != null) { _app.LeaveLights(ch.Controller.Key); _out.Line("  " + L.T("The app does not use these lights.")); }
            Next();
        }

        void Next()
        {
            if (++_at < _asks.Count) { Choose(); return; }
            if (WelcomeRules.Waiting(_app, _asks, "") == null && !_app.UsedLightsChanged) { Check(); return; }
            // a package other than the one in use brings its zones with a restart: the terminal's program does it and goes on
            WelcomeRules.NoteRestart(_app, _suggested, _picked, "", false);
            _out.Line("  " + L.T("The app starts again with your choice…"));
            _reply.Restart = new[] { "setup", "go-on" };
        }

        void GoOn()
        {
            AppSettings s = _app.Settings;
            ReadControllers();
            _suggested = _app.Packages.Find(s.WelcomeSuggested); _picked = _app.Packages.Find(s.WelcomePicked);
            WelcomeRules.ForgetRestart(_app);
            Check();
        }

        // ---- the check of the lights

        void Check() { _parts = WelcomeRules.Parts(_app); _answers.Clear(); _part = -1; NextPart(); }

        void NextPart()
        {
            Darken();
            if (++_part >= _parts.Count) { Learned(); return; }
            WelcomePart p = _parts[_part];
            _answers.Add(new PartAnswer { Zone = DeviceReport.ZoneName(p.Zone.Package, p.Zone.Id, p.Zone.Type) });
            _out.Head(_parts.Count > 1 ? L.F("Let's check the lights ({0} of {1})", _part + 1, _parts.Count) : L.T("Let's check the lights"));
            string name = ZoneText.Label(p.Zone);
            if (RgbAppContext.StatusOf(_app.DeviceOfKey(p.Choice.Controller.Key)) != DeviceStatus.Connected) { _out.Line("  " + name + ": " + WelcomeRules.Silence(_app.DeviceOfKey(p.Choice.Controller.Key))); NextPart(); return; }
            if (p.InMemory && p.OwnColor == null) YesNo(L.F("{0}: for this check the app writes green into the controller's memory, and your own lighting back afterwards. Go on?", name), Whole, NextPart);
            else Whole();
        }

        void Whole()
        {
            WelcomePart p = _parts[_part]; PartAnswer a = _answers[_part];
            Light(p, p.All);
            YesNo(p.AskLit(ZoneText.Label(p.Zone)), delegate { a.Whole = PartAnswer.Yes; if (p.Place != null) Place(); else Right(p); }, delegate { a.Whole = PartAnswer.No; Again(); });
        }

        void Again()
        {
            Darken();
            _out.Paragraph(L.T("Close other lighting programs, and turn the lights up with the laptop's own light key. Then try again."));
            YesNo(L.T("Try again") + "?", Whole, Without);
        }

        void Place()
        {
            WelcomePart p = _parts[_part]; PartAnswer a = _answers[_part];
            Light(p, p.Place);
            YesNo(p.AskPlace(ZoneText.Label(p.Zone)),
                  delegate { a.Place = PartAnswer.Yes; Right(p); }, delegate { a.Place = PartAnswer.No; if (p.OwnColor != null) Again(); else Without(); });
        }

        /// <summary>What did not light up as asked is not used: the window's "Go on without it".</summary>
        void Without()
        {
            WelcomePart p = _parts[_part];
            _app.LeaveLights(p.Choice.Controller.Key, p.Zone.Id);
            _out.Line("  " + ZoneText.Label(p.Zone) + ": " + L.T("The app does not use these lights."));
            NextPart();
        }

        void Right(WelcomePart p)
        {
            _app.RememberChoice(p.Choice.Controller.Key, p.Choice.Package.Id);
            p.Choice.Reason = ChoiceReason.Remembered;
            NextPart();
        }

        void Light(WelcomePart p, List<int> leds) { _app.LightOnly(p.Zone, leds, p.InMemory); _lit = true; }
        void Darken() { if (!_lit) return; _lit = false; _app.StopCheck(); }

        // ---- the report

        void Learned()
        {
            bool worth = WelcomeRules.WorthReporting(_app.ControllersInZoneOrder(), _suggested, _picked, false, _answers);
            if (worth)
            {
                _out.Head(L.T("Help the app support more laptops"));
                ShowReport(_app, _out, WelcomeRules.Report(_app, _suggested, _picked, _answers, null));
            }
            Done(worth);
        }

        /// <summary>The report, and where a request with it is written.</summary>
        public static void ShowReport(RgbAppContext app, CommandOutput o, string report)
        {
            o.Line();
            o.Line(report.TrimEnd());
            o.Line();
            o.Paragraph(L.T("It has no name, no serial number and nothing about you in it. What you write on GitHub can be read by everybody."), 2);
            o.Line("  " + L.T("Open a request on GitHub with this report:"));
            o.Line("  " + Link.Report.Known(app.Settings));
            o.Paragraph(L.F("If that page does not open, type: {0}", "rmfml links"), 2);
        }

        // ---- the end

        void Done(bool reported)
        {
            bool lights = WelcomeRules.HasLights(_app);
            _app.Settings.SetupDone = true; _app.Settings.SetupOpen = false;
            _app.Store.SaveSettings();
            _app.SettingsWereChanged();
            _out.Head(lights ? L.T("Your lights are ready") : L.T("The app cannot light this laptop yet"));
            for (int i = 0; i < _answers.Count; i++)
            {
                PartAnswer a = _answers[i];
                if (_app.IsUnused(_parts[i].Choice.Controller.Key, _parts[i].Zone.Id)) continue;
                _out.Line("  " + ZoneText.Label(_parts[i].Zone) + " - " + (a.Whole == PartAnswer.Yes ? _out.Good(L.T("works")) : L.T("not checked")));
            }
            List<string> unused = WelcomeRules.Unused(_app);
            foreach (string u in unused) _out.Line("  " + u + " - " + _out.Dim(L.T("not used")));
            if (unused.Count > 0 || !lights) _out.Line("  " + _out.Dim(L.T("Once more: rmfml setup")));
            if (!reported) _out.Line("  " + _out.Dim(lights ? L.T("A light is missing? rmfml report laptop") : L.T("Ask for support") + ": rmfml report laptop"));   // (only its user knows of a light that the app does not)
            if (lights && _app.KnowsAutostart && !_app.AutostartIsOn())
                YesNo(L.T("Start the app by itself from now on?"), delegate { if (!_app.SwitchAutostart(true)) _out.Line("  " + _out.Bad(OperatingSystem.IsLinux() ? LinuxAutostart.Help : L.T("The start with the system could not be changed."))); Last(); }, Last);
            else Last();
        }

        void Last()
        {
            _out.Line("  " + _out.Dim(L.T("What you can do now: rmfml help")));
            if (_app.UsedLightsChanged) _reply.Restart = new[] { "status" };   // (what is not used leaves the app with it)
        }
    }

    sealed partial class Commands
    {
        /// <summary>"report": everything for a bug. "report laptop": what the project needs to support this laptop, shown or kept as a file.</summary>
        void Report(List<string> args)
        {
            if (args.Count == 0) { _out.Line(_app.DiagnosticsText()); return; }
            bool laptop = Is(args[0], "laptop");
            if (laptop && args.Count == 1) TerminalSetup.ShowReport(_app, _out, WelcomeRules.Report(_app));
            else if (laptop && args.Count == 3 && Is(args[1], "save")) { string file = FileOf(args[2]); File.WriteAllText(file, WelcomeRules.Report(_app), new UTF8Encoding(false)); _out.Line(L.F("Saved: {0}", file)); }
            else throw Usage("report | report laptop | report laptop save report.json");
        }
    }
}
