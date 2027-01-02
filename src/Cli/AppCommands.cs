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
using System.Globalization;
using System.IO;
using System.Text;
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.App
{
    // The commands of what is not a zone: profiles, the rules and the schedule, the devices and their packages, the log.
    sealed partial class Commands
    {
        // ------------------------------------------------------------------ profiles

        /// <summary>A profile by its name, or the beginning of one that fits one profile.</summary>
        string ProfileNamed(string text)
        {
            string s = text.Trim();
            var begins = new List<string>();
            foreach (string n in _app.Store.ListProfiles())
            {
                if (Is(n, s)) return n;
                if (s.Length > 1 && (n.StartsWith(s, StringComparison.OrdinalIgnoreCase) || L.Begins(n, s))) begins.Add(n);
            }
            if (begins.Count == 1) return begins[0];
            if (begins.Count > 1) throw new CommandException(L.F("\"{0}\" could be {1}.", text, string.Join(", ", begins)), 2);
            throw new CommandException(CommandValues.Sentences(L.F("There is no profile called \"{0}\".", text), CommandValues.DidYouMean(text, _app.Store.ListProfiles()), L.T("All of them: rmfml profiles")), 2);
        }

        void Profile(List<string> args)
        {
            string verb = args.Count == 0 ? "" : args[0].ToLowerInvariant();
            string name = args.Count > 1 ? string.Join(" ", args.GetRange(1, args.Count - 1)) : null;
            string error;
            switch (verb)
            {
                case "":
                    {
                        var rows = new List<string[]>();
                        foreach (string n in _app.Store.ListProfiles())
                        {
                            bool now = Is(n, _app.CurrentProfileName);
                            rows.Add(new[] { now ? _out.Good("*") : " ", now ? _out.Bold(n) : n });
                        }
                        _out.Table(rows);
                        return;
                    }
                case "next": StepProfile(1); return;
                case "prev": case "previous": StepProfile(-1); return;
                case "new":
                case "save":
                    if (name == null) throw Usage("profile " + verb + " \"My lights\"");
                    if (_app.ProfileExists(name)) throw new CommandException(L.F("There is a profile called \"{0}\" already.", name));
                    if (!_app.SaveProfileAs(name, out error)) throw new CommandException(error ?? L.T("The profile could not be saved."));
                    _out.Line(L.F("The lighting of now is the profile \"{0}\", which is in use.", _app.CurrentProfileName));
                    return;
                case "delete":
                case "remove":
                    {
                        if (name == null) throw Usage("profile delete \"My lights\"");
                        string p = ProfileNamed(name);
                        if (!_app.DeleteProfile(p, out error)) throw new CommandException(error ?? L.T("The profile could not be deleted."));
                        _out.Line(L.F("\"{0}\" is deleted.", p));
                        return;
                    }
                case "rename":
                    {
                        if (args.Count != 3) throw Usage("profile rename \"My lights\" \"Evening\"");
                        string p = ProfileNamed(args[1]);
                        if (_app.ProfileExists(args[2]) && !Is(p, args[2])) throw new CommandException(L.F("There is a profile called \"{0}\" already.", args[2]));
                        if (!_app.RenameProfile(p, args[2])) throw new CommandException(L.T("The profile could not be renamed."));
                        _out.Line(L.F("\"{0}\" is called \"{1}\" now.", p, args[2].Trim()));
                        return;
                    }
                case "export":
                    {
                        if (args.Count != 3) throw Usage("profile export \"My lights\" lights.json");
                        string p = ProfileNamed(args[1]), file = FileOf(args[2]);
                        if (!_app.ExportProfile(p, file, out error)) throw new CommandException(error ?? L.T("The profile could not be read."));
                        _out.Line(file);
                        return;
                    }
                case "import":
                    {
                        if (args.Count != 2) throw Usage("profile import lights.json");
                        string file = FileOf(args[1]);
                        if (!File.Exists(file)) throw new CommandException(L.F("There is no file {0}.", file));
                        string got = _app.ImportProfile(file, out error);
                        if (got == null) throw new CommandException(string.IsNullOrEmpty(error) ? L.T("The file holds no profile.") : error);
                        _out.Line(L.F("It is the profile \"{0}\" now. To use it: rmfml profile \"{0}\"", got));
                        return;
                    }
            }
            UseProfile(ProfileNamed(string.Join(" ", args)));
        }

        void UseProfile(string name)
        {
            if (_app.AutomationBlocked) throw new CommandException(L.T("A page of the app's window has edits that are not saved yet: save or cancel them first."));
            _app.ApplyProfile(name);
            if (!Is(_app.CurrentProfileName, name)) throw new CommandException(L.T("The profile could not be used."));
            _out.Line(_app.CurrentProfileName);
        }

        void StepProfile(int direction)
        {
            if (_app.AutomationBlocked) throw new CommandException(L.T("A page of the app's window has edits that are not saved yet: save or cancel them first."));
            if (!_app.StepProfile(direction)) throw new CommandException(L.T("The profile could not be used."));
            _out.Line(_app.CurrentProfileName);
        }

        // ------------------------------------------------------------------ a profile for a program

        void Rules(List<string> args)
        {
            AppSettings s = _app.Settings;
            string verb = args.Count == 0 ? "" : args[0].ToLowerInvariant();
            switch (verb)
            {
                case "": break;
                case "on": case "off": s.AppRulesEnabled = verb == "on"; break;
                case "add":
                    {
                        if (args.Count < 3) throw Usage("rules add game.exe \"My lights\"");
                        string program = args[1], profile = ProfileNamed(string.Join(" ", args.GetRange(2, args.Count - 2)));
                        AppRule there = s.AppRules.Find(r => r != null && Is(TriggerKinds.BareProcess(r.Process), TriggerKinds.BareProcess(program)));
                        if (there != null) there.Profile = profile; else s.AppRules.Add(new AppRule { Process = program, Profile = profile });
                        break;
                    }
                case "remove": case "delete": if (args.Count != 2) throw Usage("rules remove 1"); s.AppRules.RemoveAt(Place(args[1], s.AppRules.Count, L.T("rule"), L.T("rules"))); break;
                default: throw Usage("rules | rules add game.exe \"My lights\" | rules remove 1 | rules on | rules off");
            }
            if (verb.Length > 0) { _app.AppRulesChanged(); _app.SettingsWereChanged(); }
            _out.Line(L.T("A program in front brings its profile with it:") + " " + OnOff(s.AppRulesEnabled));
            var rows = new List<string[]>();
            for (int i = 0; i < s.AppRules.Count; i++) rows.Add(new[] { _out.Dim(Typed.Place(i)), s.AppRules[i].Process, s.AppRules[i].Profile });
            if (rows.Count == 0) _out.Line("  " + L.T("no rule yet - one: rmfml rules add game.exe \"My lights\""));
            _out.Table(rows);
        }

        // ------------------------------------------------------------------ timed actions

        void Schedule(List<string> args)
        {
            AppSettings s = _app.Settings;
            const string how = "schedule add 22:00 off | on | brightness 20 | profile \"My lights\"  [days=weekdays]";
            string verb = args.Count == 0 ? "" : args[0].ToLowerInvariant();
            switch (verb)
            {
                case "": break;
                case "on": case "off": s.ScheduleEnabled = verb == "on"; break;
                case "add":
                    {
                        List<string> words; List<KeyValuePair<string, string>> settings;
                        Split(args.GetRange(1, args.Count - 1), out words, out settings);
                        string days = Take(settings, "days");
                        int h, m;
                        if (words.Count < 2 || settings.Count > 0 || !ScheduleEntry.TryParseTime(words[0], out h, out m)) throw Usage(how);
                        var e = new ScheduleEntry { Time = h.ToString("00", CultureInfo.InvariantCulture) + ":" + m.ToString("00", CultureInfo.InvariantCulture), Days = days != null ? CommandValues.Days(days) : 127, Action = words[1].ToLowerInvariant(), Value = "" };
                        string value = string.Join(" ", words.GetRange(2, words.Count - 2));
                        if (!ScheduleEntry.IsKnownAction(e.Action) || ((e.Action == ScheduleEntry.ActionProfile || e.Action == ScheduleEntry.ActionBrightness) != (value.Length > 0))) throw Usage(how);
                        if (e.Action == ScheduleEntry.ActionProfile) e.Value = ProfileNamed(value);
                        if (e.Action == ScheduleEntry.ActionBrightness) e.Value = CommandValues.Percent(value, 0).ToString("0", CultureInfo.InvariantCulture);
                        s.Schedule.Add(e);
                        break;
                    }
                case "remove": case "delete": if (args.Count != 2) throw Usage("schedule remove 1"); s.Schedule.RemoveAt(Place(args[1], s.Schedule.Count, L.T("timed action"), L.T("timed actions"))); break;
                default: throw Usage(how);
            }
            if (verb.Length > 0) { _app.ScheduleChanged(); _app.SettingsWereChanged(); }
            _out.Line(L.T("Timed actions:") + " " + OnOff(s.ScheduleEnabled));
            var rows = new List<string[]>();
            for (int i = 0; i < s.Schedule.Count; i++)
            {
                ScheduleEntry e = s.Schedule[i];
                rows.Add(new[] { _out.Dim(Typed.Place(i)), _out.Bold(e.Time), CommandValues.DaysShown(e.Days), e.Action, e.Action == ScheduleEntry.ActionProfile ? e.Value : e.Action == ScheduleEntry.ActionBrightness ? e.Value : "" });
            }
            if (rows.Count == 0) _out.Line("  " + L.T("none yet - one: rmfml schedule add 22:00 brightness 20"));
            _out.Table(rows);
        }

        // ------------------------------------------------------------------ the controllers and their packages

        void Devices(List<string> args)
        {
            List<PackageChoice> choices = _app.ControllersInZoneOrder();
            string verb = args.Count == 0 ? "" : args[0].ToLowerInvariant();
            if (verb == "rescan") { _app.ScheduleRescan(true); _out.Line(L.T("The app looks for the controllers again and sends them the lighting once more.")); return; }
            if (verb == "use")
            {
                if (args.Count != 3) throw Usage("devices use 1 <package>");
                PackageChoice c = choices[Place(args[1], choices.Count, L.T("controller"), L.T("controllers"))];
                Package p = c.Candidates.Find(x => Is(x.Id, args[2]));
                if (p == null) throw new CommandException(L.F("\"{0}\" is no package for this controller. The ones that are: {1}", args[2], string.Join(", ", c.Candidates.ConvertAll(x => x.Id))), 2);
                _app.UseLights(c.Controller.Key); _app.RememberChoice(c.Controller.Key, p.Id);
                _out.Line(L.F("{0} is used from the next start on: rmfml restart", p.DisplayName(L.Code)));
                return;
            }
            int only = -1;
            if (verb.Length > 0) { if (args.Count != 1) throw Usage("devices | devices 1 | devices use 1 <package> | devices rescan"); only = Place(args[0], choices.Count, L.T("controller"), L.T("controllers")); }
            if (choices.Count == 0) { _out.Line(L.T("No controller was found that a driver here knows.")); return; }
            for (int i = 0; i < choices.Count; i++)
            {
                if (only >= 0 && i != only) continue;
                PackageChoice c = choices[i];
                ILightingDevice d = c.Controller != null ? _app.DeviceOfKey(c.Controller.Key) : null;
                bool here = d != null && RgbAppContext.PresentOf(d) && RgbAppContext.StatusOf(d) == DeviceStatus.Connected;
                _out.Line(_out.Dim(Typed.Place(i)) + "  " + _out.Bold(d != null ? RgbAppContext.NameOf(d) : c.Controller != null ? c.Controller.DriverId : "?") + "  " + (here ? _out.Good(L.T("connected")) : c.Unused ? _out.Dim(L.T("not used")) : _out.Bad(L.T("not connected"))) + "  " + _out.Dim(c.Controller != null ? c.Controller.Key : ""));
                _out.Line("   " + (c.Package != null ? c.Package.DisplayName(L.Code) + "  " + _out.Dim(c.Package.Id + " " + c.Package.Version) : _out.Bad(L.T("no package yet")) + (c.Candidates.Count > 0 ? "  " + L.F("choose one: rmfml devices use {0} <package>", i + 1) : "")));
                if (c.Candidates.Count < 2) continue;
                if (only < 0) { _out.Line("   " + _out.Dim(L.F("more than one package fits it: rmfml devices {0}", i + 1))); continue; }
                _out.Table(c.Candidates.ConvertAll(x => new[] { x == c.Package ? _out.Good("*") : " ", x.Id, x.DisplayName(L.Code) }), 3);
            }
        }

        void Packages(List<string> args)
        {
            string verb = args.Count == 0 ? "" : args[0].ToLowerInvariant();
            if (verb == "import")
            {
                if (args.Count != 2) throw Usage("packages import keyboard.rgbpkg");
                PackageImport import = _app.ReadImport(FileOf(args[1]));
                if (import.Error != null) throw new CommandException(L.T(import.Error));
                Sentence error = _app.InstallImport(import);
                if (error != null) throw new CommandException(L.T(error));
                _out.Line(L.F("{0} is used from the next start on: rmfml restart", import.Package.DisplayName(L.Code)));
                return;
            }
            if (verb.Length > 0 && verb != "all") throw Usage("packages | packages all | packages import keyboard.rgbpkg");
            foreach (string type in new[] { PackageTypes.Device, PackageTypes.LightDriver, PackageTypes.SignalDriver, PackageTypes.EcMap })
            {
                var rows = new List<string[]>();
                foreach (Package p in _app.Packages.OfType(type))
                    if (verb == "all" || p.Source == PackageSource.User || InUse(p)) rows.Add(new[] { _out.Bold(p.Id), p.Version, p.DisplayName(L.Code) + (p.Source == PackageSource.User ? "  " + _out.Dim(L.T("yours")) : "") });
                if (rows.Count == 0) continue;
                _out.Head(type == PackageTypes.Device ? L.T("Devices") : type == PackageTypes.LightDriver ? L.T("Light drivers") : type == PackageTypes.SignalDriver ? L.T("Readings") : L.T("Maps of embedded controllers"));
                _out.Table(rows);
            }
            if (verb.Length == 0) { _out.Line(); _out.Line(_out.Dim(L.T("The ones in use here. Every one: rmfml packages all"))); }
        }

        bool InUse(Package p)
        {
            foreach (PackageChoice c in _app.ControllersInZoneOrder())
                if ((c.Package != null && (c.Package.Id == p.Id || c.Package.RequiresDriver == p.Id)) || (c.Controller != null && c.Controller.DriverId == p.Id)) return true;
            return false;
        }

        // ------------------------------------------------------------------ the color themes

        /// <summary>"themes", "themes save "Evening" red,orange", "themes delete "Evening"": a name there is in the place of an effect's colors.</summary>
        void Themes(List<string> args)
        {
            const string how = "themes | themes save \"Evening\" red,orange,#400080 | themes delete \"Evening\"";
            List<ColorTheme> own = _app.Settings.ColorThemes;
            string verb = args.Count == 0 ? "" : args[0].ToLowerInvariant();
            if (verb == "save" || verb == "delete")
            {
                if (args.Count != (verb == "save" ? 3 : 2) || string.IsNullOrWhiteSpace(args[1])) throw Usage(how);
                ColorTheme there = own.Find(t => Is(t.Name, args[1]));
                if (there == null && ColorThemes.IsReady(args[1])) throw new CommandException(L.F("\"{0}\" is one of the app's own themes.", args[1]), 2);
                if (verb == "delete")
                {
                    if (there == null) throw new CommandException(L.F("There is no theme of yours called \"{0}\".", args[1]), 2);
                    own.Remove(there);
                }
                else
                {
                    var colors = new List<string>();
                    foreach (string c in args[2].Split(',')) colors.Add(CommandValues.ColorOrThrow(c));
                    if (colors.Count > ParamSpec.MaxColors) throw new CommandException(L.F("{0} takes at most {1}.", args[1], ParamSpec.MaxColors), 2);
                    if (there == null) own.Add(there = new ColorTheme());
                    there.Name = args[1]; there.Colors = colors;
                }
                _app.Store.SaveSettings();
            }
            else if (verb.Length > 0) throw Usage(how);
            _out.Table(ColorThemes.All(_app.Settings).ConvertAll(t => new[] { _out.Bold(ColorThemes.IsReady(t.Name) ? L.T(t.Name) : t.Name), string.Join(_out.Color ? " " : ",", t.Colors.ConvertAll(c => _out.Swatch(c))) }));
        }

        // ------------------------------------------------------------------ the data in one file, and back

        void Backup(List<string> args)
        {
            if (args.Count > 1) throw Usage("backup lights.zip");
            string file = FileOf(args.Count == 1 ? args[0] : Installer.FileName + "-backup-" + DateTime.Now.ToString("yyyyMMdd-HHmm", CultureInfo.InvariantCulture) + ".zip");
            SettingsPage.BackupTo(_app, file);
            _out.Line(L.F("Saved: {0}", file));
        }

        /// <summary>As the window's Restore, without its question: what was there is kept in a file beside the data folder, and its name is said.</summary>
        void Restore(List<string> args)
        {
            if (args.Count != 1) throw Usage("restore lights.zip");
            if (_app.AutomationBlocked) throw new CommandException(L.T("A page of the app's window has edits that are not saved yet: save or cancel them first."));
            string file = FileOf(args[0]), safety = SettingsPage.SafetyBackupPath(_app.Store.DataDir, DateTime.Now);
            if (!File.Exists(file)) throw new CommandException(L.F("There is no file {0}.", file));
            bool asItWas;
            string failed = SettingsPage.RestoreFrom(_app, file, safety, out asItWas);
            if (failed != null) throw new CommandException(failed);
            _out.Line(L.F("The data was restored. What was there before is saved in:\r\n{0}\r\nThe app restarts now.", safety).Replace("\r\n", "\n"));
            _reply.Restart = new[] { "status" };
        }

        // ------------------------------------------------------------------ the log

        void Log(List<string> args)
        {
            int lines = 30;
            if (args.Count > 1 || (args.Count == 1 && (!int.TryParse(args[0], NumberStyles.None, CultureInfo.InvariantCulture, out lines) || lines < 1))) throw Usage("log 100");
            var all = new Queue<string>();
            using (var r = new StreamReader(new FileStream(_app.Store.LogPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete), Encoding.UTF8))
            {
                string l;
                while ((l = r.ReadLine()) != null) { all.Enqueue(l); if (all.Count > lines) all.Dequeue(); }
            }
            foreach (string l in all) _out.Line(l);
            _out.Line(_out.Dim(_app.Store.LogPath));
        }
    }
}
