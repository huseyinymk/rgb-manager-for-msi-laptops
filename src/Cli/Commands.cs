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
using System.Threading;
using System.Threading.Tasks;
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>A command line as the running app gets it: the words, and the terminal it came from.</summary>
    sealed class CommandRequest
    {
        public string[] Args { get; set; }
        public bool Color { get; set; }
        public int Width { get; set; }
        /// <summary>The folder the terminal is in: a file's name is read from there.</summary>
        public string Folder { get; set; }
    }

    /// <summary>What it answers, and the exit code: 0 = done, 1 = it could not be done, 2 = it was not understood.</summary>
    sealed class CommandReply
    {
        public string Text { get; set; }
        public int Code { get; set; }
        /// <summary>What the terminal's program does next (ConsoleProgram.Talk): asks this and sends the line typed back, or starts the app again and then gives it this command. null: nothing.</summary>
        public string Ask { get; set; }
        public string[] Restart { get; set; }
    }

    /// <summary>
    /// The commands of
    /// "rmfml". One pattern for all of them: what, then what to do with it, then "setting=value" -
    /// "rmfml keyboard effect comet speed=2". A name alone shows ("rmfml keyboard", "rmfml profiles"), so
    /// that looking never changes anything; what is typed wrong is answered with what would do.
    /// They run in the app that runs, on its UI thread, where the pages' clicks run: a command and a click do the same.
    /// </summary>
    sealed partial class Commands
    {
        readonly RgbAppContext _app;
        readonly CommandRequest _request;
        readonly CommandOutput _out;
        readonly CommandReply _reply = new CommandReply();

        Commands(RgbAppContext app, CommandRequest request)
        {
            _app = app; _request = request;
            _out = new CommandOutput(request.Color, request.Width);
        }

        /// <summary>Runs a command line; app null = no app runs (only what needs none: Local).</summary>
        public static CommandReply Run(RgbAppContext app, CommandRequest request)
        {
            var c = new Commands(app, request);
            string[] args = request.Args ?? new string[0];
            try { c.Dispatch(new List<string>(args)); c._reply.Text = c._out.ToString(); return c._reply; }
            catch (CommandException ex) { return new CommandReply { Text = ex.Message + "\n", Code = ex.Code }; }
            catch (Exception ex)
            {
                if (app != null) app.Store.Log("Command \"" + string.Join(" ", args) + "\": " + ex);
                return new CommandReply { Text = L.Why(ex) + "\n", Code = 1 };
            }
        }

        /// <summary>The commands that are answered without a running app: what the app knows by itself.</summary>
        public static bool Local(IList<string> args)
        {
            if (args.Count == 0) return false;
            string a = args[0].ToLowerInvariant();
            return a == "help" || a == "--help" || a == "-h" || a == "version" || a == "--version" || a == "effects" || a == "conditions" || a == "colors" || a == "udev" || a == "update" || a == "links" && args.Count == 1;
        }

        /// <summary>
        /// A command answered without the app that a running one answers better: the conditions, with the choices its drivers read -
        /// and an effect's settings on one zone ("effects keyboard lockKeys"), whose zones only the app knows.
        /// </summary>
        public static bool BetterFromApp(IList<string> args) { return args.Count > 0 && Is(args[0], "conditions") || args.Count > 2 && Is(args[0], "effects"); }

        /// <summary>The words that close the app: with none running they start none.</summary>
        public static bool Closes(string word) { return word == "stop" || word == "quit" || word == "exit"; }

        static readonly string[] Words =
        {
            "help", "version", "update", "effects", "conditions", "colors", "udev", "status", "on", "off", "toggle", "brightness", "profile", "profiles", "next", "prev", "zones",
            "devices", "packages", "rules", "schedule", "settings", "themes", "links", "setup", "backup", "restore", "log", "report", "show", "start", "stop", "restart", "run", "all"
        };

        void Dispatch(List<string> args)
        {
            string what = args.Count == 0 ? "status" : args[0].ToLowerInvariant();
            List<string> rest = args.Count == 0 ? args : args.GetRange(1, args.Count - 1);
            // the switches of version 3 ("--profile Gaming"), which shortcuts and scripts hold
            if (what.StartsWith("--", StringComparison.Ordinal)) what = what.Substring(2);
            switch (what)
            {
                case "help": case "-h": Help(); return;
                case "version":
                    // the version, the copyright and the license
                    _out.Line(Installer.AppName + " " + Installer.Version);
                    _out.Line(Installer.Copyright);
                    _out.Line(Installer.Licensed);
                    _out.Line(L.T("The license:") + " https://www.gnu.org/licenses/gpl-3.0.html");
                    _out.Line(L.T("The website:") + " " + Installer.SitePage);
                    _out.Line(L.T("The source code:") + " " + Link.Source.Known(Saved));
                    return;
                case "udev": _out.Text(UdevRules.Text()); return;
                case "update": Update(rest); return;
                case "links": Links(rest); return;
                case "effects": Effects(rest); return;
                case "conditions": Conditions(rest); return;
                case "colors": foreach (string n in CommandValues.ColorNames().Split(", ")) _out.Line("  " + _out.Swatch(CommandValues.Color(n)) + "  " + n); return;
            }
            if (_app == null) throw new CommandException(L.T("The app is not running. Start it with: rmfml start"));
            if (Closes(what)) { if (!_app.RequestExit()) throw new CommandException(L.T("The app cannot be stopped from here.")); _out.Line(L.T("The app closes.")); return; }
            switch (what)
            {
                case "status": Status(); return;
                case "on": SetLights(true); return;
                case "off": SetLights(false); return;
                case "toggle": SetLights(_app.MasterBrightness <= 0.005); return;
                case "lights":   // version 3
                    SetLights(rest.Count == 0 || Is(rest[0], "toggle") ? _app.MasterBrightness <= 0.005 : CommandValues.Switch(rest[0]) ?? throw Usage("lights on|off|toggle"));
                    return;
                case "brightness": Brightness(rest); return;
                case "profile": case "profiles": Profile(rest); return;
                case "next": StepProfile(1); return;
                case "prev": case "previous": StepProfile(-1); return;
                case "zones": Zones(); return;
                case "devices": case "device": Devices(rest); return;
                case "packages": case "package": Packages(rest); return;
                case "rules": case "rule": Rules(rest); return;
                case "schedule": Schedule(rest); return;
                case "settings": case "setting": Settings(rest); return;
                case "log": Log(rest); return;
                case "report": Report(rest); return;
                case "setup": TerminalSetup.Run(_app, rest, _out, _reply); return;
                case "backup": Backup(rest); return;
                case "restore": Restore(rest); return;
                case "themes": case "theme": Themes(rest); return;
                case "show": case "window": { if (!_app.RequestShow()) throw new CommandException(L.T("This app runs without a window.")); _out.Line(L.T("The window is open.")); return; }
            }
            List<ZoneInfo> zones = ZonesNamed(args[0]);
            if (zones == null)
            {
                var words = new List<string>(Words);
                foreach (ZoneInfo z in _app.Loop.Zones) words.Add(z.Id);
                throw new CommandException(CommandValues.Sentences(L.F("\"{0}\" is no command and no zone.", args[0]), CommandValues.DidYouMean(args[0], words), L.F("The zones here: {0}.", ZoneNames()), L.T("All commands: rmfml help")), 2);
            }
            if (zones.Count == 1) { Zone(zones[0], rest, false); return; }
            // among several zones one that cannot do it ("all effect lockKeys", and the logo has no key) is named and left as
            // it is: the command ended there as a mistake, with the zones before it changed and not a word of them
            CommandException refused = null;
            bool done = false;
            foreach (ZoneInfo z in zones)
            {
                try { Zone(z, rest, true); done = true; }
                catch (CommandException ex) { refused = refused ?? ex; _out.Line(ShortName(z) + ": " + ex.Message); }
            }
            if (!done) throw refused;
        }

        // ------------------------------------------------------------------ small things

        static bool Is(string text, string word) { return string.Equals(text, word, StringComparison.OrdinalIgnoreCase); }

        static CommandException Usage(string how) { return new CommandException(L.F("Like this: rmfml {0}", how), 2); }

        string OnOff(bool on) { return on ? _out.Good("on") : _out.Bad("off"); }

        /// <summary>The words without an "=" and the settings with one, in their order; a setting given twice is a mistake.</summary>
        static void Split(List<string> args, out List<string> words, out List<KeyValuePair<string, string>> settings)
        {
            words = new List<string>(); settings = new List<KeyValuePair<string, string>>();
            foreach (string a in args)
            {
                int eq = a.IndexOf('=');
                if (eq <= 0) { words.Add(a); continue; }
                string key = a.Substring(0, eq);
                foreach (KeyValuePair<string, string> s in settings) if (Is(s.Key, key)) throw new CommandException(L.F("{0} is given twice.", key), 2);
                settings.Add(new KeyValuePair<string, string>(key, a.Substring(eq + 1)));
            }
        }

        /// <summary>A setting of a list taken out of it; null when it is not there.</summary>
        static string Take(List<KeyValuePair<string, string>> settings, string key)
        {
            int i = settings.FindIndex(s => Is(s.Key, key));
            if (i < 0) return null;
            string v = settings[i].Value;
            settings.RemoveAt(i);
            return v;
        }

        /// <summary>A number in a list, counted from 1; one and many: what the list holds, one of it and all of it ("rule", "rules").</summary>
        static int Place(string text, int count, string one, string many)
        {
            int n;
            if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out n) || n < 1 || n > count)
                throw new CommandException(count == 0 ? L.F("There is no {0} yet.", one) : L.F("\"{0}\" is no number here: the {1} are numbered 1 to {2}.", text, many, count), 2);
            return n - 1;
        }

        string FileOf(string name)
        {
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (name.StartsWith("~/", StringComparison.Ordinal)) name = System.IO.Path.Combine(home, name.Substring(2));
            return System.IO.Path.GetFullPath(name, string.IsNullOrEmpty(_request.Folder) ? home : _request.Folder);
        }

        // ------------------------------------------------------------------ the lights as a whole

        void Status()
        {
            RenderStats st = _app.Loop.Stats;
            var rows = new List<string[]>
            {
                new[] { L.T("Lights"), _app.MasterBrightness > 0.005 ? OnOff(true) + "  " + Typed.Percent(_app.MasterBrightness) + (_app.Settings.MasterFollowsScreen ? "  " + _out.Dim(L.T("as bright as the screen")) : "") : OnOff(false) },
                new[] { L.T("Profile"), _out.Bold(_app.CurrentProfileName) }
            };
            var active = new List<string>();
            foreach (string id in _app.ActiveGroups)
            {
                Layer t = _app.TriggerOf(id);
                string name = t != null ? LayerName(t) : null;
                if (name != null && !active.Contains(name)) active.Add(name);
            }
            if (active.Count > 0) rows.Add(new[] { L.T("Now"), string.Join(", ", active) });
            foreach (ZoneInfo z in _app.Loop.Zones)
            {
                DeviceDesign d = _app.GetDesign(z.Id);
                rows.Add(new[] { ShortName(z), ZoneLine(z, d) + (st != null && d.Enabled ? "  " + _out.Dim(ModeShown(st.ModeOf(z.Id))) : "") });
            }
            if (_app.Loop.Zones.Count == 0) rows.Add(new[] { L.T("Zones"), L.T("no lights found - what to do: rmfml setup") });
            _out.Table(rows);
            if (!_app.Settings.SetupDone && _app.Loop.Zones.Count > 0) { _out.Line(); _out.Line(L.T("The first steps: rmfml setup")); }
            _out.Line();
            _out.Line(_out.Dim(L.T("All commands: rmfml help")));
        }

        static string ModeShown(string mode)
        {
            switch (mode)
            {
                case "software": return L.T("streamed");
                case "hardware": return L.T("played by the device");
                default: return "";
            }
        }

        string ZoneLine(ZoneInfo z, DeviceDesign d)
        {
            if (!d.Enabled) return OnOff(false);
            if (!_app.ZonePresent(z.Id)) return _out.Bad(RgbAppContext.RightsOf(_app.Loop.DeviceOf(z.Id)).Length > 0 ? L.T("Needs administrator rights") : L.T("not connected"));
            if (DevicePackages.FixedColor(z) != null) return OnOff(true) + (d.FollowMaster ? "" : "  " + (d.FollowScreen ? L.T("as bright as the screen") : Typed.Percent(d.Brightness)));
            var l = new List<string>();
            foreach (Layer layer in d.Layers) if (layer != null && layer.Enabled && !layer.IsTrigger) l.Insert(0, LayerName(layer));   // the top one first
            string s = l.Count == 0 ? L.T("no layer") : string.Join(" + ", l);
            if (!d.FollowMaster) s += "  " + (d.FollowScreen ? L.T("as bright as the screen") : Typed.Percent(d.Brightness));
            return s;
        }

        static string LayerName(Layer l)
        {
            if (!string.IsNullOrEmpty(l.Name)) return l.Name;
            if (l.IsTrigger) return TriggerKinds.Label(l, L.T, ChoiceText, L.Numbers, L.Code);
            if (l.IsSequence) return L.T("Sequence");
            return EffectRegistry.Summarize(l);
        }

        static string ChoiceText(string kind, string value)
        {
            string name = TriggerKinds.ChoiceLabel(kind, value);
            return L.T(name);
        }

        void SetLights(bool on)
        {
            _app.SwitchLights(on);
            _out.Line(on ? L.F("The lights are on: {0}", Typed.Percent(_app.MasterBrightness)) : L.T("The lights are off."));
        }

        void Brightness(List<string> args)
        {
            if (args.Count == 0) { _out.Line(Typed.Percent(_app.MasterBrightness)); return; }
            if (Is(args[0], "screen")) { FollowScreen(true); return; }
            double percent = CommandValues.Percent(args[0], _app.MasterBrightness * 100);   // read first: what is refused changes nothing
            if (_app.Settings.MasterFollowsScreen) FollowScreen(false);
            _app.SetMasterBrightness(percent / 100.0, true);
            _out.Line(Typed.Percent(_app.MasterBrightness));
        }

        void FollowScreen(bool on)
        {
            _app.SetScreenFollow(on);
            if (on) _out.Line(L.T("The lights are as bright as the screen from now on."));
        }

        // ------------------------------------------------------------------ help

        /// <summary>
        /// Where this copy came from and how it is updated - and, where it looks for new versions by
        /// itself, whether one is out: asked now, whatever "Check for updates automatically" says (the command is the asking).
        /// "install" brings it, as the window's button does. Answered without the app (Local): the question waits for the network.
        /// </summary>
        void Update(List<string> args)
        {
            bool install = args.Count == 1 && Is(args[0], "install");
            if (args.Count > 0 && !install) throw Usage("update [install]");
            Updates.From origin = Updates.Origin;
            _out.Line(Installer.AppName + " " + Installer.Version + " - " + Updates.OriginText(origin));
            if (!Updates.Looks(origin)) { _out.Line(Updates.HowText(origin)); return; }
            string why, moved, at = Link.NewVersions.Find(Saved, out moved);
            if (moved != null) { Moved(Link.NewVersions, at, moved); _out.Line(); }
            Updates.Release r = Updates.Latest(at, out why);
            if (r == null) _out.Line(why);
            else if (Updates.IfNewer(r) == null) _out.Line(_out.Good(L.T("This is the newest version.")));
            else NewVersion(r, origin, install);
        }

        /// <summary>A newer version: what changed, and the command that brings it - or the version itself, where the app downloads it.</summary>
        void NewVersion(Updates.Release r, Updates.From origin, bool install)
        {
            var heads = new HashSet<string>(StringComparer.Ordinal);
            string changed = Updates.Readable(r.Notes, heads);
            _out.Line(_out.Bold(L.F("Version {0} is out.", r.Version)) + " " + r.Page);
            _out.Line();
            foreach (string line in changed.Split('\n')) _out.Line(heads.Contains(line) ? _out.Bold(line) : line);
            _out.Line();
            if (origin == Updates.From.Download && r.File == null) { _out.Line(L.T("Open the download page") + ": " + r.Page); return; }   // no file "install" could bring
            if (!install || !Updates.Installs(r, origin)) { _out.Line(Updates.HowText(origin)); return; }
            // the answer is printed at the end: what goes on until then is said beside it
            using (FileStream file = Updates.Download(r, Updates.DownloadFolder, delegate(int p) { if (p % 10 == 0) Console.Error.WriteLine(L.F("Downloading… {0}", L.Num(p, "0", "%"))); }, CancellationToken.None, out string why))
            {
                if (file == null) throw new CommandException(why);
                if (!Installer.StartUpdateFrom(file.Name, out why)) throw new CommandException(L.T("The update could not be started:") + " " + why);
            }
            _out.Line(L.T("The new version is being installed; the app starts again by itself."));
        }

        /// <summary>The settings, of the app that runs or of the file (null: there is none yet).</summary>
        AppSettings Saved { get { return _app != null ? _app.Settings : AppStore.PeekSettings(ConsoleProgram.DataDir); } }

        /// <summary>
        /// Where each address of the app is now (Link), asked of the developer's server without the app (Local). One that changed is
        /// said with the command that confirms it; that one is the running app's: it keeps the settings.
        /// </summary>
        void Links(List<string> args)
        {
            if (args.Count > 0)
            {
                Link link = args.Count == 3 && Is(args[0], "confirm") ? Array.Find(Link.All, l => Is(args[1], l.Name)) : null;
                string address = link != null ? Link.Address(args[2]) : null;
                if (address == null) throw Usage("links | links confirm " + Link.Source.Name + " https://example.com/page");
                link.Confirm(_app.Settings, address);
                _app.Store.SaveSettings();
                _out.Line(L.F("{0} leads to {1} from now on.", link.Name, address));
                return;
            }
            var at = new string[Link.All.Length]; var moved = new string[at.Length];
            AppSettings s = Saved;
            Parallel.For(0, at.Length, i => { at[i] = Link.All[i].Find(s, out moved[i]); });
            var rows = new List<string[]>();
            for (int i = 0; i < at.Length; i++) rows.Add(new[] { Link.All[i].Name, at[i] });
            _out.Table(rows);
            for (int i = 0; i < at.Length; i++) if (moved[i] != null) { _out.Line(); Moved(Link.All[i], at[i], moved[i]); }
        }

        void Moved(Link link, string known, string moved)
        {
            _out.Line(_out.Bold(L.T("Link change detected")) + " - " + link.Name);
            _out.Line(L.T("Expected address:") + " " + link.Shown(known));
            _out.Line(L.T("Address from the server:") + " " + link.Shown(moved));
            _out.Paragraph(LinkDialog.Advice);
            _out.Line(L.F("To confirm it, type: {0}", "rmfml links confirm " + link.Name + " \"" + moved + "\""));
        }

        void Help()
        {
            _out.Line(_out.Bold(Installer.ShortName) + " = " + Installer.FileName + "  " + L.T("the lights of your laptop"));
            _out.Head(L.T("Everyday use"));
            _out.Table(new List<string[]>
            {
                new[] { "rmfml setup", L.T("the first steps: your keyboard, your lights, a check of them") },
                new[] { "rmfml [status]", L.T("how the lights are now") },
                new[] { "rmfml on | off | toggle", L.T("the lights on or off") },
                new[] { "rmfml brightness 40", L.T("how bright they are: 0 to 100, +10, -10, or \"screen\" to follow the screen") },
                new[] { "rmfml profile \"My lights\"", L.T("another profile by its name; \"next\" and \"prev\" step through them") },
                new[] { "rmfml keyboard effect comet speed=2", L.T("an effect on a zone, with its settings") },
                new[] { "rmfml keyboard color red", L.T("one color on a zone") }
            });
            _out.Head(L.F("A zone: {0}, or all", _app != null ? ZoneNames() : "keyboard, bar, logo"));
            _out.Table(new List<string[]>
            {
                new[] { "<zone>", L.T("its layers, with their numbers") },
                new[] { "<zone> effect <name> [setting=value ...]", L.T("this effect instead of the layers it has (its triggers stay)") },
                new[] { "<zone> add <name> [setting=value ...]", L.T("one more layer on top") },
                new[] { "<zone> set <number> setting=value ...", L.T("change a layer") },
                new[] { "<zone> remove | hide | show <number>", L.T("take a layer away, hide it, show it again") },
                new[] { "<zone> move <number> up | down", L.T("a layer over or under the next one") },
                new[] { "<zone> paint esc,wasd=red f1-f4=blue rest=black", L.T("a color of its own for each key or LED") },
                new[] { "<zone> when <condition> effect <name> ...", L.T("an effect that plays while or when something happens: rmfml conditions") },
                new[] { "<zone> on | off", L.T("this zone alone") },
                new[] { "<zone> brightness 40 | main | screen", L.T("a brightness of its own, the main one, or the screen's") },
                new[] { "<zone> mode auto | software | hardware", L.T("who plays the lighting: the app, or the device by itself") },
                new[] { "<zone> duplicate <number>", L.T("a layer once more, over itself") },
                new[] { "<zone> copy <other zone>", L.T("its layers on another zone, as far as that one can show them") },
                new[] { "<zone> clear", L.T("no layer at all") },
                new[] { "<zone> undo", L.T("as it was before the last of these commands") }
            });
            _out.Paragraph(L.T("Every layer also takes: keys=wasd,esc (which LEDs), opacity=50, blend=add, enter=fade:0.5, exit=wipe:1:left."), 2);
            _out.Head(L.T("What there is"));
            _out.Table(new List<string[]>
            {
                new[] { "effects [name]", L.T("all effects, or the settings of one") },
                new[] { "conditions", L.T("what a trigger can wait for") },
                new[] { "themes", L.T("colors that go together: rmfml keyboard effect comet colors=ocean") },
                new[] { "profiles", L.T("all profiles; new, save, rename, delete, export, import") },
                new[] { "zones", L.T("the zones with their LEDs") },
                new[] { "devices", L.T("the controllers and the package each one uses; rescan") },
                new[] { "packages", L.T("the device packages; import a file") }
            });
            _out.Head(L.T("By itself"));
            _out.Table(new List<string[]>
            {
                new[] { "rules", L.T("a profile for a program: rules add game.exe \"My lights\"") },
                new[] { "schedule", L.T("timed actions: schedule add 22:00 brightness 20 days=weekdays") }
            });
            _out.Head(L.T("The app"));
            _out.Table(new List<string[]>
            {
                new[] { "settings [name] [value]", L.T("all settings, or one of them") },
                new[] { "start | stop | restart | run", L.T("the app in the background, closed, started again, or in this terminal without a window") },
                new[] { "show", L.T("its window") },
                new[] { "log [lines] | report", L.T("what it wrote down, and the whole report for a bug") },
                new[] { "report laptop [save x.json]", L.T("what the app knows about this laptop, for a request on GitHub") },
                new[] { "backup | restore <file.zip>", L.T("your profiles, animations and settings in one file, and back") },
                new[] { "version", L.T("which one this is") },
                new[] { "update", L.T("where it came from, how it is updated, and whether a newer version is out") },
                new[] { "update install", L.T("downloads the newer version and installs it (Windows)") },
                new[] { "links", L.T("where the app's pages are now") }
            });
            if (!OperatingSystem.IsLinux()) return;
            _out.Head(L.T("Rights on the lighting controllers"));
            _out.Table(new List<string[]> { new[] { "udev", L.F("writes the rule that gives them to you: rmfml udev | sudo tee {0}", UdevRules.File) } });
        }
    }
}
