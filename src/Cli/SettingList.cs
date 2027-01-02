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
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// One of the app's settings as a name and a value: what "rmfml settings" shows and changes.
    /// Set writes it into the settings and does what goes with it at once (a timer, a follower, the process' priority) -
    /// the same as its switch on the page.
    /// </summary>
    sealed class SettingItem
    {
        public string Key, Label;
        string[] _choices;                       // null: on / off, or a number from _min to _max
        double _min = double.NaN, _max;
        string _unit = "";
        public Func<string> Get;
        public Action<string> Set;

        SettingItem() { }

        public string Takes { get { return _choices != null ? string.Join(", ", _choices) : double.IsNaN(_min) ? "on, off" : L.F("{0} to {1}", L.Num(_min, "0.##"), L.Num(_max, "0.##", _unit)); } }

        /// <summary>The settings there are, in the order of the pages.</summary>
        public static List<SettingItem> All(RgbAppContext app)
        {
            AppSettings s = app.Settings;
            var list = new List<SettingItem>();
            Action save = delegate { app.Store.SaveSettings(); };
            Action<string, string, Func<bool>, Action<bool>> flag = delegate(string key, string label, Func<bool> get, Action<bool> set)
            {
                list.Add(new SettingItem { Key = key, Label = label, Get = () => get() ? "on" : "off", Set = v => { set(CommandValues.Switch(v) ?? throw new CommandException(L.F("{0} is on or off.", key), 2)); save(); } });
            };
            Action<string, string, double, double, double, string, Func<double>, Action<double>> number = delegate(string key, string label, double min, double max, double step, string unit, Func<double> get, Action<double> set)
            {
                list.Add(new SettingItem
                {
                    Key = key, Label = label, _min = min, _max = max, _unit = unit, Get = () => Typed.Number(get()),
                    Set = text =>
                    {
                        double v;
                        if (!CommandValues.Number(text, out v) || v < min || v > max) throw new CommandException(L.F("{0} is a number from {1} to {2}.", key, L.Num(min, "0.##"), L.Num(max, "0.##", unit)), 2);
                        set(min + Math.Round((v - min) / step) * step); save();
                    }
                });
            };
            Action<string, string, string[], Func<string>, Action<string>> choice = delegate(string key, string label, string[] choices, Func<string> get, Action<string> set)
            {
                list.Add(new SettingItem { Key = key, Label = label, _choices = choices, Get = get, Set = v => { set(CommandValues.Choice(key, v, choices, null)); save(); } });
            };

            var languages = new List<string> { "system", "en" };
            foreach (L.LanguageInfo l in L.Available()) if (!languages.Contains(l.Code)) languages.Add(l.Code);
            choice("language", "Language", languages.ToArray(), () => string.IsNullOrEmpty(s.Language) ? "system" : s.Language, v => s.Language = v == "system" ? "" : v);
            choice("key-legends", "Key legends", new List<string>(WelcomeRules.Prints()) { KeyLayouts.Print }.ToArray(), () => s.KeyLegends ?? KeyLayouts.Print, v => s.KeyLegends = v);
            choice("before-start", "Lights before the app runs", new[] { "dark", "start-animation", "lighting" }, () => new[] { "dark", "start-animation", "lighting" }[Math.Max(0, Math.Min(2, s.PowerOnLighting))], v => s.PowerOnLighting = v == "dark" ? 0 : v == "lighting" ? 2 : 1);
            flag("follow-screen", "The main brightness follows the screen brightness", () => s.MasterFollowsScreen, app.SetScreenFollow);
            if (app.HasLightKey) flag("light-key", "The keyboard's light key changes the main brightness", () => s.LightKeyIsMain, v => { s.LightKeyIsMain = v; app.ConfigureLightKey(); });
            if (app.KnowsAutostart) flag("autostart", OperatingSystem.IsWindows() ? "Start with Windows (in the tray)" : "Start with the session (in the tray)", app.AutostartIsOn, v => { if (!app.SwitchAutostart(v)) throw new CommandException(OperatingSystem.IsLinux() ? LinuxAutostart.Help : L.T("The start with the system could not be changed.")); });
            flag("start-hidden", "Start in the tray when opened by hand", () => s.StartMinimized, v => s.StartMinimized = v);
            flag("close-to-tray", "Close to tray", () => s.CloseToTray, v => s.CloseToTray = v);
            flag("minimize-to-tray", "Minimize to tray", () => s.MinimizeToTray, v => s.MinimizeToTray = v);
            flag("developer-mode", "Developer mode", () => s.DeveloperMode, v => s.DeveloperMode = v);
            number("fps", "Streaming FPS", AppSettings.FpsMin, AppSettings.FpsMax, 1, "fps", () => s.Fps, v => s.Fps = (int)v);
            number("preview-fps", "Preview FPS", AppSettings.PreviewFpsMin, AppSettings.PreviewFpsMax, 1, "fps", () => s.PreviewFps, v => s.PreviewFps = (int)v);
            number("cross-fade", "Cross-fade between designs", 0, AppSettings.TransitionMsMax, AppSettings.TransitionMsStep, "ms", () => s.TransitionMs, v => s.TransitionMs = (int)v);
            choice("motion", "Interface animations", new[] { "off", "fast", "normal", "slow" }, () => s.UiMotion, v => s.UiMotion = v);
            flag("after-sleep", "Re-apply lighting after sleep", () => s.ReapplyOnResume, v => s.ReapplyOnResume = v);
            flag("look-for-updates", "Check for updates automatically", () => s.LookForUpdates, v => s.LookForUpdates = v);
            if (OperatingSystem.IsWindows()) flag("follow-ledkeeper", "Follow the LEDKeeper app", () => s.FollowLedKeeper, v => { s.FollowLedKeeper = v; app.ConfigureLedKeeper(); });
            if (OperatingSystem.IsWindows()) flag("high-priority", "High process priority", () => s.HighPriority, v => { s.HighPriority = v; app.ApplyProcessPriority(); });
            flag("catch-up", "After a start or a wake from sleep, apply the last action that was missed", () => s.ScheduleCatchUp, v => s.ScheduleCatchUp = v);
            number("shuffle", "Change the profile every", 0, AppSettings.ShuffleMinutesMax, AppSettings.ShuffleMinutesStep, "min", () => s.ShuffleMinutes, v => { s.ShuffleMinutes = (int)v; app.RearmShuffle(); });
            flag("shuffle-random", "Pick the next profile at random (off: in list order)", () => s.ShuffleRandom, v => s.ShuffleRandom = v);
            if (OperatingSystem.IsWindows())   // (on Linux the desktop gives keys to commands)
            {
                Action<string, string, Func<string>, Action<string>> hotkey = delegate(string key, string label, Func<string> get, Action<string> set)
                {
                    list.Add(new SettingItem
                    {
                        Key = "hotkey." + key, Label = label, Get = () => string.IsNullOrEmpty(get()) ? "off" : get(),
                        Set = v =>
                        {
                            RgbManagerForMsiLaptops.Ui.Keys k = HotkeyManager.Parse(v);
                            if (k == RgbManagerForMsiLaptops.Ui.Keys.None && CommandValues.Switch(v) != false) throw new CommandException(L.F("\"{0}\" is no hotkey. One is: ctrl+alt+f9, or off", v), 2);
                            // what the window's box refuses: a bare letter as a hotkey could be typed in no program any more
                            string why = null;
                            if (k != RgbManagerForMsiLaptops.Ui.Keys.None) HotkeyBox.Recorded(k, false, HotkeyManager.Layouts(), out why);
                            if (why != null) throw new CommandException(why, 2);
                            set(k == RgbManagerForMsiLaptops.Ui.Keys.None ? "" : HotkeyManager.Format(k)); save();
                        }
                    });
                };
                hotkey("next-profile", "Next profile", () => s.HotkeyNextProfile, v => s.HotkeyNextProfile = v);
                hotkey("previous-profile", "Previous profile", () => s.HotkeyPrevProfile, v => s.HotkeyPrevProfile = v);
                hotkey("lights", "Lights off / on", () => s.HotkeyToggleLights, v => s.HotkeyToggleLights = v);
                hotkey("brighter", "Brightness up", () => s.HotkeyBrightnessUp, v => s.HotkeyBrightnessUp = v);
                hotkey("darker", "Brightness down", () => s.HotkeyBrightnessDown, v => s.HotkeyBrightnessDown = v);
                hotkey("rules", "Per-app profiles on / off", () => s.HotkeyToggleAutomation, v => s.HotkeyToggleAutomation = v);
            }
            // the white balance of each zone: what is let through of red, green and blue
            foreach (ZoneInfo z in app.Loop.Zones)
            {
                string id = z.Id, name = ZoneText.Label(z);
                if (DevicePackages.FixedColor(z) != null) continue;   // nothing to correct
                foreach (string c in new[] { "red", "green", "blue" })
                {
                    string channel = c;
                    number("color." + id + "." + channel, L.F("Color correction of {0}: {1}", name, channel), AppSettings.GainMin * 100, 100, AppSettings.GainStep * 100, "%",
                           () => { ZoneGain g = s.GainOr(id); return (channel == "red" ? g.R : channel == "green" ? g.G : g.B) * 100; },
                           v => { ZoneGain g = s.GainOf(id); if (channel == "red") g.R = v / 100; else if (channel == "green") g.G = v / 100; else g.B = v / 100; app.ApplyColorCorrection(); });
                }
            }
            return list;
        }
    }

    sealed partial class Commands
    {
        void Settings(List<string> args)
        {
            List<SettingItem> all = SettingItem.All(_app);
            // "settings fps=30" as well as "settings fps 30"
            if (args.Count == 1 && args[0].IndexOf('=') > 0) args = new List<string>(args[0].Split('=', 2));
            if (args.Count == 0)
            {
                _out.Table(all.ConvertAll(x => new[] { _out.Bold(x.Key), x.Get(), L.T(x.Label) }));
                _out.Line();
                _out.Line(_out.Dim(L.T("Change one: rmfml settings fps 30")));
                return;
            }
            SettingItem item = all.Find(x => Is(x.Key, args[0]));
            if (item == null)
            {
                List<SettingItem> near = all.FindAll(x => x.Key.StartsWith(args[0], StringComparison.OrdinalIgnoreCase));
                if (near.Count != 1) throw new CommandException(CommandValues.Sentences(L.F("There is no setting called \"{0}\".", args[0]), CommandValues.DidYouMean(args[0], all.ConvertAll(x => x.Key)), L.T("All of them: rmfml settings")), 2);
                item = near[0];
            }
            if (args.Count > 1)
            {
                item.Set(string.Join(" ", args.GetRange(1, args.Count - 1)));
                _app.SettingsWereChanged();
            }
            _out.Table(new List<string[]> { new[] { _out.Bold(item.Key), item.Get(), L.T(item.Label) } });
            if (args.Count == 1) _out.Line("  " + _out.Dim(item.Takes));
            string note = item.Key.StartsWith("hotkey.", StringComparison.Ordinal) ? _app.HotkeyNote() : "";
            if (note.Length > 0) _out.Line(note.Replace("\r\n", "\n"));
        }
    }
}
