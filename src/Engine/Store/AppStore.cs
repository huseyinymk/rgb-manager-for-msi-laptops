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
using System.Reflection;
using System.Text;
using RgbManagerForMsiLaptops.Core;

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>
    /// Persistence: settings.json, profiles\*.json, animations\*.json and log.txt under the data directory.
    ///
    /// Data directory: %LOCALAPPDATA%\&lt;app name&gt; (DefaultDataDir) - the one data folder of the installed copy
    /// (no portable mode). Falls back to %TEMP% when that folder cannot be made (TryCreateTree); one that exists but
    /// cannot be written is used all the same - its settings and profiles are read, and its saves fail, which the window
    /// shows (Notice).
    ///
    /// Threading: every public method is safe to call from any thread — file operations are serialised by
    /// an internal lock and Log has its own lock. The Settings object itself is a plain POCO: mutate it from
    /// the UI thread only, then call SaveSettings(). Loaded Profile / CustomAnimation instances are fresh
    /// objects owned by the caller. No method of a store throws for I/O or JSON problems but ReplaceWith (a restore,
    /// whose caller puts the folder back); of the statics, the parsers (ParseProfile, ParseSettings), CopyTree and
    /// SwapIntoPlace throw and their callers catch (SwapIntoPlace was missing from this
    /// list). Failures are recorded in log.txt and the method degrades (null / false / defaults) - a
    /// settings file it cannot use in full is kept aside first (KeepAside), a profile file too (KeepProfileAside) -, and
    /// what the user should know of is the window's to show (Notice, NoticeChanged).
    /// </summary>
    public class AppStore
    {
        // the data folder carries the app's name - Installer.AppName, which the engine cannot see from here
        // (the loop self-test checks that the two are the same text)
        public const string AppFolderName = "RGB Manager for MSI Laptops";
        const long LogRotateBytes = 1024 * 1024;
        const string JsonExt = ".json";

        readonly object _ioLock = new object();
        static readonly object LogFileLock = new object();   // every log line of the process: AppendLine

        readonly string _dataDir, _profilesDir, _animationsDir, _logPath, _settingsPath;
        AppSettings _settings;

        public string DataDir { get { return _dataDir; } }
        public string LogPath { get { return _logPath; } }

        /// <summary>Loaded once in the constructor; never null.</summary>
        public AppSettings Settings { get { return _settings; } }

        /// <summary>%LOCALAPPDATA%\&lt;app name&gt; (a temp folder when that cannot be resolved): the data folder of the installed copy.</summary>
        public static string DefaultDataDir { get { return Path.Combine(LocalRoot(), AppFolderName); } }

        /// <summary>The data folder of a development run (--dev): beside the installed copy's, never the same.</summary>
        public static string DevDataDir { get { return Path.Combine(LocalRoot(), AppFolderName + " (dev)"); } }

        static string LocalRoot()
        {
            string local = null;
            // made where it is not there yet: a new account on a Linux server has no ~/.local/share, Windows' name for "nothing"
            // came back, and profiles and settings went into the temporary folder, which the next start of the computer empties
            try { local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create); } catch { }
            if (string.IsNullOrEmpty(local)) { try { local = Path.GetTempPath(); } catch { local = "."; } }
            return local;
        }

        /// <summary>
        /// The saved settings without touching any folder (nothing is created, nothing moved): the language and the
        /// rights are needed before the data folder may be prepared - an install run reads them while the running copy
        /// still owns the folder. Null when there is no settings file (a first start).
        /// </summary>
        public static AppSettings PeekSettings() { return PeekSettings(DefaultDataDir); }

        /// <summary>The settings file of a given data folder (a development run's own), read the same way; null when there is none.</summary>
        public static AppSettings PeekSettings(string dataDir)
        {
            try
            {
                string path = Path.Combine(dataDir, "settings" + JsonExt);
                if (!File.Exists(path)) return null;
                AppSettings s = ParseSettings(File.ReadAllText(path, Encoding.UTF8));
                if (s == null) return null;
                SanitizeSettings(s);
                return s;
            }
            catch { return null; }
        }

        /// <summary>
        /// Copies a folder with everything in it into dst (made when missing), over the files of the same name there. A
        /// file that is busy for a moment is tried again (CopyOver). The one copy of a data folder there is.
        /// </summary>
        static void CopyTree(string src, string dst)
        {
            Directory.CreateDirectory(dst);
            foreach (string f in Directory.GetFiles(src)) CopyOver(f, Path.Combine(dst, Path.GetFileName(f)));
            foreach (string d in Directory.GetDirectories(src)) CopyTree(d, Path.Combine(dst, Path.GetFileName(d)));
        }

        /// <summary>
        /// File.Copy over an existing file, tried again for a moment when the file is busy: the
        /// app's own threads append to log.txt while a restore copies over it, and a line written just then failed the
        /// restore half way - some files already the backup's, the rest this copy's. (from the
        /// Settings page, with CopyTree.)
        /// </summary>
        static void CopyOver(string from, string to)
        {
            for (int attempt = 0; ; attempt++)
            {
                try { File.Copy(from, to, true); return; }
                catch (IOException) { if (attempt >= 4) throw; System.Threading.Thread.Sleep(40); }
            }
        }

        public AppStore() : this(null) { }

        /// <param name="dataDirOverride">
        /// Data folder to use instead of the default (the --ui-shots instance uses a temporary one). Null / empty =
        /// DefaultDataDir.
        /// </param>
        public AppStore(string dataDirOverride)
        {
            string dir = !string.IsNullOrEmpty(dataDirOverride) ? dataDirOverride : DefaultDataDir;

            if (!TryCreateTree(dir))
            {
                // Last resort: a temp folder. The app keeps working, edits just do not persist across cleanups.
                string tmp = dir;
                try { tmp = Path.Combine(Path.GetTempPath(), AppFolderName); } catch { }
                TryCreateTree(tmp);
                dir = tmp;
            }

            _dataDir = dir;
            _profilesDir = Path.Combine(dir, "profiles");
            _animationsDir = Path.Combine(dir, "animations");
            _logPath = Path.Combine(dir, "log.txt");
            _settingsPath = Path.Combine(dir, "settings" + JsonExt);

            _settings = LoadSettings();
        }

        static bool TryCreateTree(string dir)
        {
            try
            {
                Directory.CreateDirectory(dir);
                Directory.CreateDirectory(Path.Combine(dir, "profiles"));
                Directory.CreateDirectory(Path.Combine(dir, "animations"));
                return Directory.Exists(dir);
            }
            catch { return false; }
        }

        // ================================================================ settings

        AppSettings LoadSettings()
        {
            AppSettings s = null;
            byte[] bytes = null;
            string unreadable = null, why = "";   // why: the reader's own message, for the window's notice (the log has unreadable)
            var dropped = new List<string>();
            if (File.Exists(_settingsPath))
            {
                // the file is read once, as bytes: what is parsed is what a copy aside keeps. The copy
                // used to read the file a second time - and a file another program had held through the first read (half a
                // second) but let go of just then was kept aside as "unreadable" although it was fine, and the defaults
                // took its place
                try { bytes = ReadRetrying(_settingsPath); }
                catch (Exception ex)
                {
                    _settingsHeld = true;
                    Log("Settings: settings.json could not be read (" + ex.Message + ") - the default settings are used, and the file is left as it is: no setting is saved until the next start");
                    Noted(new StoreNotice(StoreNoticeKind.SettingsHeld, SettingsFileName, null, ex.Message, false));   // (the log alone said it)
                }
                if (bytes != null)
                {
                    string json = TextOf(bytes);
                    if (json.Length == 0)
                    {
                        Log("Settings: settings.json is empty - the default settings are used");
                        Noted(new StoreNotice(StoreNoticeKind.SettingsSetAside, SettingsFileName, null, "", false));   // (nothing to keep aside)
                    }
                    else
                    {
                        try { s = ParseSettings(json, out dropped); } catch (Exception ex) { unreadable = "could not be read as settings (" + ex.Message + ")"; why = ex.Message; }
                        if (s == null && unreadable == null) unreadable = "holds no settings object";
                        // what the file holds, for SaveSettingsIfChanged: settings that are the
                        // same at the end are not written again (the decoded text: WriteAtomic writes UTF-8 without a byte
                        // order mark, and this store's own file reads back as it was written). Values left out or changed
                        // at the start (ParseSettings, SanitizeSettings), another format: their text differs, and the
                        // first save writes the file, as it should
                        if (s != null) _settingsWritten = json;
                        if (s != null && dropped.Count > 0)
                            Log("Settings: values in settings.json that do not fit their setting were left out, their defaults are used: " + string.Join("; ", dropped.ToArray()));
                    }
                }
            }
            if (s == null) s = new AppSettings();
            var unusable = new List<string>();
            SanitizeSettings(s, unusable);
            if (unusable.Count > 0) Log("Settings: timed actions the schedule cannot run were left out (a time that is none, an unknown action or no day): " + string.Join("; ", unusable.ToArray()));
            if (unreadable != null) KeepAside(bytes, "unreadable", "settings.json " + unreadable + " - the default settings are used", why);
            else if (dropped.Count > 0 || unusable.Count > 0)
            {
                var left = new List<string>(dropped); left.AddRange(unusable);
                KeepAside(bytes, "partial", "what was left out of settings.json", string.Join("; ", left.ToArray()));
            }
            return s;
        }

        /// <summary>
        /// The bytes of a file, tried again for half a second while another program holds it: a read that failed here meant
        /// the default settings, and the next save replaced the file.
        /// </summary>
        static byte[] ReadRetrying(string path)
        {
            for (int attempt = 0; ; attempt++)
            {
                try { return File.ReadAllBytes(path); }
                catch (IOException) { if (attempt >= 9) throw; System.Threading.Thread.Sleep(50); }
            }
        }

        /// <summary>A file's bytes as File.ReadAllText(path, Encoding.UTF8) reads them: UTF-8, or what a byte order mark says.</summary>
        static string TextOf(byte[] bytes)
        {
            using (var r = new StreamReader(new MemoryStream(bytes), Encoding.UTF8, true)) return r.ReadToEnd();
        }

        /// <summary>
        /// The start could not use all of settings.json (what: the log line's start): the file as it
        /// was - its bytes as read - is copied aside as settings.&lt;kind&gt;-&lt;date-time&gt;.json before the next save
        /// replaces it. kind "unreadable": not JSON or no object - the defaults take its place; until this day nothing of it
        /// was left, and one missing comma in a hand edit (the guides invite editing it) lost the setup, the active profile,
        /// the rules, the schedule, the hotkeys and the drivers' options. kind "partial": values or timed actions that do
        /// not fit were left out (ParseSettings, SanitizeSettings) - the log names them cut short, and the next save wrote
        /// the file without them, so a long one (a driver's whole options) was lost for good. The copy stays until the user
        /// deletes it; a copy of the same kind with the same bytes is not made again. A copy that cannot be written leaves
        /// the file as it is for this session (_settingsHeld). Never throws; the log line names the copy.
        /// So does the window: a notice (StoreNotice) with the copy's name and detail - why the file could not
        /// be read, or what was left out -, which only the log had.
        /// </summary>
        void KeepAside(byte[] bytes, string kind, string what, string detail)
        {
            string kept = null, failed = null;
            try
            {
                foreach (string f in Directory.GetFiles(_dataDir, "settings." + kind + "-*" + JsonExt))
                    if (Bytes.Same(File.ReadAllBytes(f), bytes)) { kept = f; break; }
                if (kept == null)
                {
                    string stem = Path.Combine(_dataDir, "settings." + kind + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture));
                    kept = stem + JsonExt;
                    for (int i = 2; File.Exists(kept); i++) kept = stem + "-" + i + JsonExt;
                    File.WriteAllBytes(kept, bytes);
                }
            }
            catch (Exception ex) { kept = null; failed = ex.Message; }
            if (kept != null)
            {
                Log("Settings: " + what + "; the file as it was is kept as " + Path.GetFileName(kept) + " (the next save replaces settings.json)");
                Noted(new StoreNotice(StoreNoticeKind.SettingsSetAside, SettingsFileName, Path.GetFileName(kept), detail, kind == "partial"));
            }
            else
            {
                _settingsHeld = true;
                Log("Settings: " + what + "; the file could not be copied aside (" + failed + "), so it is left as it is: no setting is saved until the next start");
                Noted(new StoreNotice(StoreNoticeKind.SettingsHeld, SettingsFileName, null, failed, kind == "partial"));
            }
        }

        /// <summary>settings.json could not be read at the start, or not be copied aside when the start could not use all of it (KeepAside): it is not replaced in this session.</summary>
        bool _settingsHeld;

        /// <summary>
        /// Writes the settings as they are now (under _ioLock) - unless the file is held (_settingsHeld: nothing written, the
        /// window's notice says so) - and keeps the notice of their saves (StoreNotice): a failure is
        /// logged and noted, a write that goes through clears it. true when the file was written. Never throws: every save
        /// of the settings comes here (SaveSettings, a rename), and
        /// two of them dropped a failure without a word.
        /// </summary>
        bool WriteSettingsFile() { string error; return WriteSettingsFile(null, out error); }

        /// <summary>
        /// WriteSettingsFile with the system's message of a failure in error (null when it was written, or held). text: the
        /// settings serialized already - SaveSettingsIfChanged serializes them to compare, and
        /// they were serialized a second time here -; null serializes them here.
        /// </summary>
        bool WriteSettingsFile(string text, out string error)
        {
            error = null;
            if (_settingsHeld) return false;
            try
            {
                if (text == null) text = Json.Serialize(_settings);
                WriteAtomic(_settingsPath, text);
                _settingsWritten = text;
                Cleared(StoreNoticeKind.SaveFailed, SettingsFileName);
                return true;
            }
            catch (Exception ex)
            {
                _settingsWritten = null;   // (what the file holds now is not known)
                Log("Settings: save failed. " + ex.Message);
                Noted(new StoreNotice(StoreNoticeKind.SaveFailed, SettingsFileName, null, ex.Message, false));
                error = ex.Message;
                return false;
            }
        }

        /// <summary>
        /// (under _ioLock) The text this store last wrote to settings.json -
        /// or read from it at the start (LoadSettings); null = neither, or the file was replaced since (ReplaceWith)
        /// or a write failed.
        /// </summary>
        string _settingsWritten;

        /// <summary>The settings file's name, as the notices name it (StoreNotice.Subject).</summary>
        public const string SettingsFileName = "settings" + JsonExt;

        static void SanitizeSettings(AppSettings s) { SanitizeSettings(s, null); }

        /// <summary>Every setting within what the app offers (dropped, may be null: gets a line for each timed action left out).</summary>
        static void SanitizeSettings(AppSettings s, List<string> dropped)
        {
            // the bounds and steps of the settings' sliders and of the window (AppSettings.*Min / *Max /
            // *Step); a value outside goes back to the default the constructor gives - the one the Settings page's
            // double-click brings back too
            var def = new AppSettings();
            if (string.IsNullOrEmpty(s.ActiveProfile)) s.ActiveProfile = DefaultProfile.Name;
            if (s.Fps < AppSettings.FpsMin || s.Fps > AppSettings.FpsMax) s.Fps = def.Fps;
            if (s.PreviewFps < AppSettings.PreviewFpsMin || s.PreviewFps > AppSettings.PreviewFpsMax) s.PreviewFps = def.PreviewFps;
            if (s.UiMotion != "off" && s.UiMotion != "fast" && s.UiMotion != "slow") s.UiMotion = "normal";
            // the layout ids are the app's (KeyLayouts): an empty or missing value is the keyboard's print; an id the
            // app does not know is taken as Windows' layout where it is used (KeyLabels.SourceFor)
            if (string.IsNullOrEmpty(s.KeyLegends)) s.KeyLegends = "print";
            // the smallest window MainForm makes (it used the floors 1100 x 700 while these kept 400 x 300)
            if (s.WindowWidth < AppSettings.MinWindowWidth) s.WindowWidth = AppSettings.MinWindowWidth;
            if (s.WindowHeight < AppSettings.MinWindowHeight) s.WindowHeight = AppSettings.MinWindowHeight;
            if (s.Language == null) s.Language = "";
            s.TransitionMs = OnSteps(s.TransitionMs, AppSettings.TransitionMsMax, AppSettings.TransitionMsStep, def.TransitionMs);
            if (s.PowerOnLighting < 0 || s.PowerOnLighting > 2) s.PowerOnLighting = def.PowerOnLighting;   // 0 dark, 1 the start-up animation, 2 normal lighting
            // the drivers' options: each driver checks its own (IDriverOptions); only the shape is the app's
            if (s.DriverOptions == null) s.DriverOptions = new Dictionary<string, Dictionary<string, object>>(StringComparer.Ordinal);
            var driverIds = new List<string>(s.DriverOptions.Keys);
            foreach (string id in driverIds) if (string.IsNullOrEmpty(id) || s.DriverOptions[id] == null) s.DriverOptions.Remove(id);
            // (a zone gets its entry the first time the app shows it: AppSettings.SeeZone, with its package's correction)
            if (s.ColorCorrection == null) s.ColorCorrection = new Dictionary<string, ZoneGain>(StringComparer.Ordinal);
            foreach (ZoneGain g in s.ColorCorrection.Values) if (g != null) { g.R = Gain(g.R); g.G = Gain(g.G); g.B = Gain(g.B); }
            if (s.SeenDevices == null) s.SeenDevices = new List<string>();
            // a count of sessions without a device is kept for a device that is expected alone,
            // and only as a count (1 or more)
            var missed = new Dictionary<string, int>(StringComparer.Ordinal);
            if (s.MissedSessions != null)
                foreach (KeyValuePair<string, int> m in s.MissedSessions)
                    if (!string.IsNullOrEmpty(m.Key) && m.Value > 0 && s.SeenDevices.Contains(m.Key)) missed[m.Key] = m.Value;
            s.MissedSessions = missed;
            if (s.DeviceChoices == null) s.DeviceChoices = new Dictionary<string, string>(StringComparer.Ordinal);
            var moved = new Dictionary<string, string>(StringComparer.Ordinal);
            if (s.MovedLinks != null)
                foreach (KeyValuePair<string, string> m in s.MovedLinks) { Uri at; if (Uri.TryCreate(m.Value, UriKind.Absolute, out at) && at.Scheme == Uri.UriSchemeHttps) moved[m.Key] = m.Value; }
            s.MovedLinks = moved;
            s.UnusedLights ??= new List<string>(); s.UnusedLights.RemoveAll(string.IsNullOrEmpty);
            s.WelcomeSuggested ??= ""; s.WelcomePicked ??= ""; s.WelcomeMapped ??= "";
            s.FormatVersion = AppSettings.CurrentFormat;
            if (s.AppRules == null) s.AppRules = new List<AppRule>();
            for (int i = s.AppRules.Count - 1; i >= 0; i--)
            {
                // trimmed first, then asked whether anything is left - the program and the
                // profile alike: a program of spaces (a hand-edited file) passed the question before its trim and was kept
                // as a rule for no program, a nameless row of Settings that matches nothing (FindRule leaves it out), and a
                // profile of spaces was never trimmed and stayed for good, "(no such profile)"
                AppRule r = s.AppRules[i];
                if (r != null)
                {
                    if (r.Process != null) r.Process = r.Process.Trim();
                    if (r.Profile != null) r.Profile = r.Profile.Trim();
                }
                if (r == null || string.IsNullOrWhiteSpace(r.Process) || string.IsNullOrWhiteSpace(r.Profile)) s.AppRules.RemoveAt(i);
            }
            // a theme needs a name and one color that reads; the ones that do not are left out of it
            if (s.ColorThemes == null) s.ColorThemes = new List<ColorTheme>();
            foreach (ColorTheme t in s.ColorThemes)
            {
                if (t == null) continue;
                t.Name = (t.Name ?? "").Trim();
                var colors = new List<string>();
                foreach (string c in t.Colors ?? new List<string>())
                {
                    int[] rgb = EffectParams.ParseHex(c);
                    if (rgb != null && colors.Count < ParamSpec.MaxColors) colors.Add(EffectParams.ToHex(rgb));
                }
                t.Colors = colors;
            }
            s.ColorThemes.RemoveAll(t => t == null || t.Name.Length == 0 || t.Colors.Count == 0);
            if (s.Schedule == null) s.Schedule = new List<ScheduleEntry>();
            for (int i = s.Schedule.Count - 1; i >= 0; i--)
            {
                // an entry the scheduler cannot run goes, and the start's log names it: a time that is
                // none ("99:99"), an action it does not know, no day (the dialog refuses one; the 7 day bits only) - such an
                // entry was kept, listed ("99:99   dance") and silently never ran, and no day was read as every day
                ScheduleEntry e = s.Schedule[i];
                int h, m;
                if (e != null) e.Days &= 127;
                if (e == null || !ScheduleEntry.TryParseTime(e.Time, out h, out m) || !ScheduleEntry.IsKnownAction(e.Action) || e.Days == 0)
                {
                    if (dropped != null) dropped.Add(e == null ? "an empty entry" : (e.Time ?? "") + " " + (e.Action ?? "") + (string.IsNullOrEmpty(e.Value) ? "" : " " + e.Value) + ", days " + e.Days);
                    s.Schedule.RemoveAt(i);
                    continue;
                }
                if (e.Value == null) e.Value = "";
            }
            if (s.ScheduleLastRun == null) s.ScheduleLastRun = "";   // (a stamp that does not read is none: the scheduler's ReadStamp)
            s.ShuffleMinutes = OnSteps(s.ShuffleMinutes, AppSettings.ShuffleMinutesMax, AppSettings.ShuffleMinutesStep, def.ShuffleMinutes);
            if (s.HotkeyNextProfile == null) s.HotkeyNextProfile = "";
            if (s.HotkeyPrevProfile == null) s.HotkeyPrevProfile = "";
            if (s.HotkeyToggleLights == null) s.HotkeyToggleLights = "";
            if (s.HotkeyBrightnessUp == null) s.HotkeyBrightnessUp = "";
            if (s.HotkeyBrightnessDown == null) s.HotkeyBrightnessDown = "";
            if (s.HotkeyToggleAutomation == null) s.HotkeyToggleAutomation = "";
        }

        /// <summary>
        /// A setting of 0..max in steps (0 = off): outside that, the fallback; else the nearest step - a value above 0 at
        /// least one step, so a hand-written 2 minutes of shuffle or 25 ms of cross-fade does not become "off".
        /// </summary>
        static int OnSteps(int v, int max, int step, int fallback)
        {
            if (v < 0 || v > max) return fallback;
            int snapped = (int)Math.Round((double)v / step, MidpointRounding.AwayFromZero) * step;
            if (snapped == 0 && v > 0) snapped = step;
            return Math.Min(max, snapped);
        }

        /// <summary>
        /// A color gain as the Color correction sliders can show it: AppSettings.GainMin..1 in steps of GainStep.
        /// A gain of 0 or below - a hand-written "blue off" - is the lowest gain: it was full
        /// strength, the opposite of what it asked for, while 0.1 became 25 % (DevicePackages.DefaultGain clamps a package's
        /// value the same way). Not a number: full strength.
        /// </summary>
        static double Gain(double v)
        {
            if (double.IsNaN(v)) return 1.0;
            if (v <= AppSettings.GainMin) return AppSettings.GainMin;
            if (v >= 1) return 1.0;
            return Math.Round(v / AppSettings.GainStep) / Math.Round(1 / AppSettings.GainStep);
        }

        // ================================================================ the saved files Every read of a profile or
        // of the settings goes through ParseProfile / ParseSettings, whichever way the text came.

        /// <summary>
        /// A profile from its JSON; null for the JSON null. Throws for any other JSON that is not an
        /// object - an array, a number, a string, a bool: the conversion throws, InvalidOperationException
        /// (measured) - and for text that is not JSON (ArgumentException); the store's callers catch. ParseSettings gives
        /// null for those instead. What did not fit is left out (ParseProfile with dropped).
        /// </summary>
        public static Profile ParseProfile(string json)
        {
            List<string> dropped;
            return ParseProfile(json, out dropped);
        }

        /// <summary>
        /// ParseProfile, naming in dropped ("$.Zones.keyboard.Layers[2].Opacity: \"0,5\"") what was left out.
        /// Read part by part when the whole does not convert (ReadObject): a value of the wrong type - a Turkish
        /// "0,5" for an opacity, a word for a switch or a mode - leaves the member at its default, a layer or a condition
        /// that is not one leaves its list; everything else is kept. One such value made the whole profile unreadable: it
        /// was not listed, and the app fell back to another profile without a word (measured: 1631 of 4000 one-value
        /// changes did that). The settings are read so too (ParseSettings); the store keeps a file read
        /// in part aside before its next save drops what was left out (ReadProfileFile).
        /// </summary>
        static Profile ParseProfile(string json, out List<string> dropped)
        {
            dropped = new List<string>();
            object o = Json.DeserializeObject(json);   // throws for a text that is not JSON
            if (o == null) return null;                 // the JSON null
            Profile p = ReadObject<Profile>(o, "$", dropped);
            if (p.Zones == null) p.Zones = new Dictionary<string, DeviceDesign>(StringComparer.Ordinal);
            p.FormatVersion = Profile.CurrentFormat;
            return p;
        }

        /// <summary>
        /// A JSON value (from DeserializeObject, not null) as an object of type T: the whole when it
        /// converts; else, for a JSON object, part by part (Fit) - what does not fit is left out and named in dropped under
        /// path. Any other JSON (an array, a number, a string) throws, as its conversion does: the callers catch.
        /// </summary>
        static T ReadObject<T>(object o, string path, List<string> dropped)
        {
            var raw = o as Dictionary<string, object>;
            if (raw == null) return Json.ConvertTo<T>(o);
            try { return Json.ConvertTo<T>(raw); }
            catch (Exception)
            {
                object fitted;
                Fit(raw, typeof(T), path, dropped, out fitted);   // an object is fitted member by member: something always fits
                return Json.ConvertTo<T>(fitted ?? new Dictionary<string, object>());
            }
        }

        /// <summary>
        /// A JSON-shaped value made to convert to a type, part by part: as it is when it converts
        /// (Fits); else an object member by member, a list element by element, a dictionary entry by entry - each part
        /// fitted the same way: a member that does not fit keeps its default, an element or an entry that does not leaves
        /// its list or dictionary; each is named in dropped ("path: value"). false (fitted null) when nothing of the value
        /// fits as that type - a number where a layer should be: the caller leaves it out in turn. A key the type has no
        /// member for stays as it is (the serializer passes over it, an older file's computed property among them). The
        /// reader of the profiles and the animations (ReadObject); the settings - a flat object - have theirs
        /// (ParseSettings).
        /// </summary>
        static bool Fit(object value, Type t, string path, List<string> dropped, out object fitted)
        {
            fitted = value;
            if (Fits(value, t)) return true;
            var dict = value as Dictionary<string, object>;
            var list = value as System.Collections.IList;
            Type element;
            if (dict != null && DictionaryOf(t, out element))
            {
                var d = new Dictionary<string, object>(dict.Comparer);
                foreach (KeyValuePair<string, object> e in dict)
                {
                    object v;
                    if (Fit(e.Value, element, path + "." + e.Key, dropped, out v)) d[e.Key] = v;
                }
                fitted = d;
            }
            else if (dict != null && !ListOf(t, out element) && !t.IsPrimitive && !t.IsEnum && t != typeof(string))
            {
                var d = new Dictionary<string, object>(dict.Comparer);
                foreach (KeyValuePair<string, object> e in dict)
                {
                    Type member = MemberType(t, e.Key);
                    if (member == null) { d[e.Key] = e.Value; continue; }
                    object v;
                    if (Fit(e.Value, member, path + "." + e.Key, dropped, out v)) d[e.Key] = v;
                }
                fitted = d;
            }
            else if (list != null && ListOf(t, out element))
            {
                var l = new List<object>();
                for (int i = 0; i < list.Count; i++)
                {
                    object v;
                    if (Fit(list[i], element, path + "[" + i + "]", dropped, out v)) l.Add(v);
                }
                fitted = l.ToArray();   // (an object[], as the reader makes a JSON array: it converts to a list or an array alike)
            }
            else fitted = null;
            if (fitted != null && Fits(fitted, t)) return true;
            dropped.Add(path + ": " + JsonText(value));
            fitted = null;
            return false;
        }

        /// <summary>true when the value converts to the type (Json.ConvertTo, which a read of the whole file makes too).</summary>
        static bool Fits(object value, Type t)
        {
            try { Json.ConvertTo(value, t); return true; }
            catch (Exception) { return false; }
        }

        /// <summary>
        /// The type of the member a JSON key sets, as the serializer finds it - a public property with a setter, else a public
        /// field, its name in any case -; null for none, and for a name two members share apart from case (the serializer's
        /// lookup finds them ambiguous). The names - identifiers of the app's own types - are compared case aside ordinally:
        /// a merge met the check of comparisons that set case aside (build\check.ps1),
        /// which cannot tell the reflection API's lookup flag "IgnoreCase" from a comparison in the current culture.
        /// </summary>
        static Type MemberType(Type t, string name)
        {
            const BindingFlags members = BindingFlags.Public | BindingFlags.Instance;
            PropertyInfo pi = null; int properties = 0;
            foreach (PropertyInfo p in t.GetProperties(members)) if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) { pi = p; properties++; }
            if (properties > 1) return null;
            if (pi != null && pi.GetSetMethod() != null) return pi.PropertyType;
            FieldInfo fi = null; int fields = 0;
            foreach (FieldInfo f in t.GetFields(members)) if (string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase)) { fi = f; fields++; }
            return fields == 1 ? fi.FieldType : null;
        }

        /// <summary>true for a dictionary with string keys (its values' type in element).</summary>
        static bool DictionaryOf(Type t, out Type element)
        {
            element = null;
            if (!t.IsGenericType) return false;
            Type g = t.GetGenericTypeDefinition();
            Type[] args = t.GetGenericArguments();
            if ((g != typeof(Dictionary<,>) && g != typeof(IDictionary<,>)) || args[0] != typeof(string)) return false;
            element = args[1];
            return true;
        }

        /// <summary>true for an array or a list (its elements' type in element).</summary>
        static bool ListOf(Type t, out Type element)
        {
            element = null;
            if (t.IsArray) { element = t.GetElementType(); return true; }
            if (!t.IsGenericType) return false;
            Type g = t.GetGenericTypeDefinition();
            if (g != typeof(List<>) && g != typeof(IList<>) && g != typeof(ICollection<>) && g != typeof(IEnumerable<>)) return false;
            element = t.GetGenericArguments()[0];
            return true;
        }

        /// <summary>The settings from their JSON; null when the JSON is not an object. Not sanitised. Throws when the
        /// text is not JSON.</summary>
        public static AppSettings ParseSettings(string json)
        {
            List<string> dropped;
            return ParseSettings(json, out dropped);
        }

        /// <summary>
        /// ParseSettings, naming in dropped ("key: value") what was left out. Read key by key: a value
        /// that does not convert to its setting's type ("Fps": 30.5, "CloseToTray": null, a color gain "half", a driver's
        /// options that are a number) is left out and the setting keeps its default; of a list or a dictionary of settings
        /// (the timed actions, the zones' gains, the drivers' options) only the entry that does not convert goes. Until this
        /// day one such value threw for the whole file, and every setting went back to its default.
        /// </summary>
        public static AppSettings ParseSettings(string json, out List<string> dropped)
        {
            dropped = new List<string>();
            var raw = Json.DeserializeObject(json) as Dictionary<string, object>;
            if (raw == null) return null;
            AppSettings s;
            try { s = Json.ConvertTo<AppSettings>(raw); }
            catch (Exception)
            {
                var fit = new Dictionary<string, object>(raw.Comparer);
                foreach (KeyValuePair<string, object> kv in raw)
                {
                    if (SettingConverts(kv.Key, kv.Value)) { fit[kv.Key] = kv.Value; continue; }
                    object entries = ConvertibleEntries(kv.Key, kv.Value, dropped);
                    if (entries != null) fit[kv.Key] = entries;
                    else dropped.Add(kv.Key + ": " + JsonText(kv.Value));
                }
                s = Json.ConvertTo<AppSettings>(fit);
            }
            // the preview came with 20 pictures a second until then, and that number is in every file written
            // before: it is taken for the default it was, which is the lights' rate now. One chosen since stays
            double format;
            if (!Number(raw, "FormatVersion", out format)) format = 0;
            if (format < 3 && s.PreviewFps == 20) s.PreviewFps = new AppSettings().PreviewFps;
            // the follow of MSI's LEDKeeper was on from the start, and stands so in every file written before: off
            // now, as a new installation has it. One switched on since stays
            if (format < 4) s.FollowLedKeeper = false;
            // before the app runs the lights showed the start-up animation, and that choice stands in every file
            // written before: dark now, as a new installation has it. The normal lighting was chosen and stays, and so does the
            // animation chosen since
            if (format < 5 && s.PowerOnLighting == 1) s.PowerOnLighting = new AppSettings().PowerOnLighting;
            return s;
        }

        /// <summary>true when a settings file holding only this key and value converts (the value fits its setting's type).</summary>
        static bool SettingConverts(string key, object value)
        {
            try { Json.ConvertTo<AppSettings>(new Dictionary<string, object> { { key, value } }); return true; }
            catch (Exception) { return false; }
        }

        /// <summary>
        /// A dictionary or a list value that does not convert as a whole, with only the entries that do (each tried as the
        /// setting's only entry); the others are named in dropped ("key.entry: value", "key[index]: value"). null for any
        /// other value, or when the entries that convert still do not make a value of the setting's type.
        /// </summary>
        static object ConvertibleEntries(string key, object value, List<string> dropped)
        {
            var left = new List<string>();
            object kept = null;
            var dict = value as Dictionary<string, object>;
            var list = value as System.Collections.IList;
            if (dict != null)
            {
                var d = new Dictionary<string, object>(dict.Comparer);
                foreach (KeyValuePair<string, object> e in dict)
                {
                    if (SettingConverts(key, new Dictionary<string, object> { { e.Key, e.Value } })) d[e.Key] = e.Value;
                    else left.Add(key + "." + e.Key + ": " + JsonText(e.Value));
                }
                kept = d;
            }
            else if (list != null)
            {
                var l = new List<object>();
                for (int i = 0; i < list.Count; i++)
                {
                    if (SettingConverts(key, new object[] { list[i] })) l.Add(list[i]);
                    else left.Add(key + "[" + i + "]: " + JsonText(list[i]));
                }
                kept = l.ToArray();
            }
            if (kept == null || !SettingConverts(key, kept)) return null;
            dropped.AddRange(left);
            return kept;
        }

        /// <summary>A value as the JSON text it came from, cut after 60 characters (for a log line).</summary>
        static string JsonText(object value)
        {
            string s;
            try { s = Json.Serialize(value); } catch (Exception) { s = Convert.ToString(value, CultureInfo.InvariantCulture) ?? ""; }
            return s.Length > 60 ? s.Substring(0, 60) + "…" : s;
        }

        /// <summary>A number of a raw settings field (EffectParams.TryNumber: text in the invariant form only).</summary>
        static bool Number(Dictionary<string, object> raw, string key, out double v)
        {
            v = 0;
            object o;
            return raw.TryGetValue(key, out o) && EffectParams.TryNumber(o, out v);
        }

        volatile bool _frozen;

        /// <summary>
        /// on = the data folder is being replaced from a backup (Settings > Data > Restore, from just before ReplaceWith):
        /// nothing of this process's memory is written over it any more - settings, profiles, animations; the log goes on.
        /// The restart that follows reads what the backup brought. Not frozen, that very restart saved the window size,
        /// and the exit saved the settings once more: the restored settings.json was overwritten within the second, and a
        /// restore never brought the settings back (the self-test holds it). off = the restore failed
        /// and the folder was put back as it was: the app goes on as it was.
        /// </summary>
        public void Freeze(bool on) { _frozen = on; }

        // ================================================================ notices
        // What the store could not do that the user should know of - a file it could not write, or not read in full - for
        // the window's warning strip. Until this day every such failure was in log.txt alone: a settings file that could not
        // be written lost every change of the session, a profile read in part or not at all was left out or fell back to
        // another, and nothing on the screen said so.

        readonly object _noticeLock = new object();
        readonly List<StoreNotice> _notices = new List<StoreNotice>();        // (under _noticeLock) in the order they came
        readonly HashSet<string> _dismissed = new HashSet<string>(StringComparer.Ordinal);   // (under _noticeLock) StoreNotice.Key of the ones the user has read

        /// <summary>The most serious notice now (the first kind of StoreNoticeKind; of one kind, the oldest), null for none. Any thread.</summary>
        public StoreNotice Notice
        {
            get
            {
                lock (_noticeLock)
                {
                    StoreNotice best = null;
                    foreach (StoreNotice n in _notices) if (best == null || n.Kind < best.Kind) best = n;
                    return best;
                }
            }
        }

        /// <summary>Raised when Notice may have changed - on the thread of the store's work (any thread): a window marshals it.</summary>
        public event Action NoticeChanged;

        /// <summary>
        /// The user has read a notice: it goes, and the same one does not come back - a save that keeps failing (the
        /// autosave a second after each change) does not bring its strip back until a save of that file has gone through
        /// and failed again. Any thread. It goes by its identity (Key: its kind, subject and
        /// copy), not as the object read: the strip's Details window is open while the read one is replaced by a newer of
        /// the same identity (the autosave failing again with another message: Noted), and the newer one stayed - the
        /// strip came back at once, and the notices after it stayed away, their key taken.
        /// </summary>
        public void Dismiss(StoreNotice n)
        {
            if (n == null) return;
            string key = n.Key;
            lock (_noticeLock) { _notices.RemoveAll(delegate(StoreNotice x) { return x.Key == key; }); _dismissed.Add(key); }
            RaiseNoticeChanged();
        }

        /// <summary>A notice comes (one of the same kind and subject is replaced; one the user has read stays away).</summary>
        void Noted(StoreNotice n)
        {
            lock (_noticeLock)
            {
                if (_dismissed.Contains(n.Key)) return;
                int at = _notices.FindIndex(delegate(StoreNotice x) { return x.Kind == n.Kind && x.Subject == n.Subject; });
                if (at >= 0)
                {
                    StoreNotice old = _notices[at];
                    if (old.Copy == n.Copy && old.Detail == n.Detail && old.Partial == n.Partial) return;   // nothing new
                    _notices[at] = n;
                }
                else _notices.Add(n);
            }
            RaiseNoticeChanged();
        }

        /// <summary>A notice of a kind about a subject goes (a save of that file went through), and may come again.</summary>
        void Cleared(StoreNoticeKind kind, string subject)
        {
            bool changed;
            lock (_noticeLock)
            {
                changed = _notices.RemoveAll(delegate(StoreNotice x) { return x.Kind == kind && x.Subject == subject; }) > 0;
                _dismissed.RemoveWhere(delegate(string k) { return k.StartsWith(StoreNotice.KeyOf(kind, subject), StringComparison.Ordinal); });
            }
            if (changed) RaiseNoticeChanged();
        }

        void RaiseNoticeChanged()
        {
            Action h = NoticeChanged;
            if (h != null) { try { h(); } catch (Exception ex) { Log("Notices: " + ex.Message); } }
        }

        /// <summary>
        /// Settings > Data > Restore: the settings file, the profiles and the saved animations of the
        /// data folder become exactly a backup's (backupDir: an extracted backup zip) - they are deleted first, then every
        /// file of the backup is copied in (CopyTree: the other files, the log and the user's packages and language packs,
        /// go over the files of the same name). What the backup does not hold, the folder does not keep: a backup without a
        /// settings file leaves the folder without one - the restore takes only a zip that holds one (every backup the app
        /// makes does: SettingsPage.BackupProblem), and the put-back of a failed restore wants exactly what was there. Until
        /// this day the restore only copied over, so a profile made after the backup stayed, although the page said the
        /// folder was replaced. Works while frozen (it is the restore itself); throws on a failure, part done - the caller
        /// has saved the folder before (SettingsPage.Restore) and puts that back the same way (SettingsPage.ReplaceData).
        /// </summary>
        public void ReplaceWith(string backupDir)
        {
            lock (_ioLock)
            {
                _settingsWritten = null;   // the file is the backup's from here: SaveSettingsIfChanged writes it again
                if (File.Exists(_settingsPath)) File.Delete(_settingsPath);
                foreach (string f in SafeGetFiles(_profilesDir)) File.Delete(f);
                foreach (string f in SafeGetFiles(_animationsDir)) File.Delete(f);
                lock (_nameCache) { _nameCache.Clear(); _readFailed.Clear(); }
                CopyTree(backupDir, _dataDir);
            }
        }

        /// <summary>
        /// Writes Settings atomically. Never throws. true when the file was written; a failure is
        /// logged and shown by the window's warning strip (Notice) until a save goes through - it was in the log alone, and
        /// a read-only settings.json lost every change of the session without a word.
        /// </summary>
        public bool SaveSettings()
        {
            if (_frozen) return false;
            lock (_ioLock)
            {
                try { SanitizeSettings(_settings); }
                catch (Exception ex) { Log("Settings: save failed. " + ex.Message); return false; }
                return WriteSettingsFile();
            }
        }

        /// <summary>
        /// SaveSettings when the settings changed since this store last wrote them: the same text
        /// is not written again (true then: the file holds them). The app's end saves this way - the window's settings at
        /// WM_QUERYENDSESSION and at the tray's Exit (MainForm.SaveWindowSettings), the rest at the end of Shutdown: the end
        /// of a Windows session wrote settings.json three times (WM_QUERYENDSESSION, WM_ENDSESSION, Shutdown), mostly the same
        /// text, and the tray's Exit once more after its "application exit" line. Never throws.
        /// "Since this store last wrote them" counts the start's read too (LoadSettings): a session that changed nothing -
        /// one that started with Windows, its window never hidden - wrote the same file again at WM_QUERYENDSESSION, its
        /// first write. The text compared is the one written (it was serialized again for the write).
        /// </summary>
        public bool SaveSettingsIfChanged()
        {
            if (_frozen) return false;
            lock (_ioLock)
            {
                string text;
                try { SanitizeSettings(_settings); text = Json.Serialize(_settings); }
                catch (Exception ex) { Log("Settings: save failed. " + ex.Message); return false; }
                if (_settingsWritten != null && text == _settingsWritten) return true;
                string error;
                return WriteSettingsFile(text, out error);
            }
        }

        // ================================================================ profiles
        // Each is a file of profiles\, the user's own. The app comes with one to start with (DefaultProfile).

        string ProfilePath(string name) { return Path.Combine(_profilesDir, SanitizeFileName(name) + JsonExt); }

        /// <summary>
        /// The order of the names in the lists of the user's profiles and animations (ListProfiles,
        /// ListAnimations - the Settings list, the tray menu, next / previous, the library's "My animations"):
        /// the app gives the rules of its language (L.Compare), by which its effect list is sorted. The ordinal order put
        /// "Çalışma", "Şarkı" and "İş" after "Zebra". null (a tool, a self-test): the invariant culture's rules, case aside -
        /// not the current culture's (build\check.ps1's rule of comparisons that set case aside).
        /// Names are still told apart without regard to case, as ever (one file per name).
        /// </summary>
        public Comparison<string> NameOrder { get; set; }

        /// <summary>Two names in the lists' order (NameOrder); a comparison that throws counts as the invariant culture's.</summary>
        int CompareNames(string a, string b)
        {
            Comparison<string> order = NameOrder;
            if (order != null) { try { return order(a ?? "", b ?? ""); } catch { } }
            return string.Compare(a ?? "", b ?? "", StringComparison.InvariantCultureIgnoreCase);
        }

        /// <summary>The profiles: names (JSON Name field, falling back to the file name) in the lists' order (NameOrder).</summary>
        public List<string> ListProfiles()
        {
            var names = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            lock (_ioLock)
            {
                string[] files = SafeGetFiles(_profilesDir);
                foreach (string f in files)
                {
                    string name = ReadProfileName(f);
                    if (!string.IsNullOrEmpty(name) && seen.Add(name)) names.Add(name);
                }
            }
            names.Sort(CompareNames);
            return names;
        }

        /// <summary>
        /// The first profile of the list. A folder without one - a fresh installation, the last profile deleted - gets the
        /// app's own first (DefaultProfile), never over a file that cannot be read (UniqueProfileName). Call it after
        /// recognition: that profile depends on the machine's zones.
        /// </summary>
        public string FirstProfile()
        {
            lock (_ioLock)
            {
                List<string> names = ListProfiles();
                if (names.Count > 0) return names[0];
                Profile p = DefaultProfile.Build();
                p.Name = UniqueProfileName(p.Name);
                SaveProfile(p);
                return p.Name;
            }
        }

        /// <summary>
        /// A name no profile uses yet and no profile's file stands for (ProfileFileOwner) - nor a file that cannot be read
        /// (UnreadableProfileFile: an import over it replaced the user's file) -: baseName (trimmed;
        /// "Profile" when it is blank), else "baseName 2", "baseName 3"… A long name is cut so that its number still
        /// stands in the file's name (MaxFileName): "name 2", "name 3" and so on were all one file, no name was ever free,
        /// and "New profile" beside a profile of about 100 characters never came back.
        /// </summary>
        public string UniqueProfileName(string baseName)
        {
            baseName = (baseName ?? "").Trim();
            if (baseName.Length == 0) baseName = "Profile";
            var all = new HashSet<string>(ListProfiles(), StringComparer.OrdinalIgnoreCase);
            string name = baseName;
            for (int i = 2; all.Contains(name) || ProfileFileOwner(name) != null || UnreadableProfileFile(name) != null; i++)
            {
                string number = " " + i.ToString(CultureInfo.InvariantCulture);
                int room = MaxFileName - number.Length;
                name = (baseName.Length <= room ? baseName : baseName.Substring(0, room).TrimEnd()) + number;
            }
            return name;
        }

        /// <summary>
        /// The name a profile file carries (its Name field, else the file name); null for an unreadable file. The
        /// answer is remembered while the file's time stamp and size stay what they were: listing the profiles - the
        /// tray menu, the settings list, next / previous, every rename check - used to parse every file every time,
        /// and an unreadable file was reported in the log at every listing. Only a file
        /// whose bytes were read and hold no profile is remembered so; one that could not be read at all - held by
        /// another program past ReadRetrying's half second (a backup, an antivirus, a sync tool) - is read again at the
        /// next listing. It was remembered as unreadable too, with its time stamp and size, which a file nobody changes
        /// keeps: the profile was left out of every list for the rest of the session, and the pages took it for an
        /// unreadable file (UnreadableProfileFile).
        /// </summary>
        string ReadProfileName(string file)
        {
            long stamp = 0, length = -1;
            try { var fi = new FileInfo(file); stamp = fi.LastWriteTimeUtc.Ticks; length = fi.Length; } catch { }
            if (length >= 0)
                lock (_nameCache)
                {
                    NameEntry hit;
                    if (_nameCache.TryGetValue(file, out hit) && hit.Stamp == stamp && hit.Length == length) return hit.Name;
                }
            string name;
            byte[] bytes = null;
            bool failedBefore;
            lock (_nameCache) failedBefore = _readFailed.Contains(file);
            try
            {
                // a file whose read failed before is tried once at the next
                // listings, not with ReadRetrying's half second: held for long by another program, it made every listing
                // wait that long under the store's lock - the tray menu, every rule and schedule row of the Settings page,
                // the next / previous profile on the UI thread, and the saves waiting for the lock meanwhile
                bytes = failedBefore ? File.ReadAllBytes(file) : ReadRetrying(file);
                lock (_nameCache) _readFailed.Remove(file);   // read again: a later failure to read it is told again
                Profile p = ParseProfile(TextOf(bytes));
                name = p != null && !string.IsNullOrEmpty(p.Name) ? p.Name.Trim() : Path.GetFileNameWithoutExtension(file);
            }
            catch (Exception ex)
            {
                name = null;
                if (bytes == null)
                {
                    // not read at all: nothing is remembered - the next listing reads it again -,
                    // nothing is kept aside (there are no bytes) and the window is not told (the file is not known to be
                    // broken). The log says it once until the file has been read again: the listings come often (the tray
                    // menu, the Settings page, the autosave's look at the profile), and each would add the same line.
                    bool first;
                    lock (_nameCache) first = _readFailed.Add(file);
                    if (first) Log("Profiles: " + Path.GetFileName(file) + " could not be read now (" + ex.Message + ") - it is not listed until it can be read; every listing tries again");
                    return null;
                }
                // a file that holds no profile the store can read - not JSON, or nested past the
                // reader's limit (one wrong value no longer does it: ParseProfile) - is kept aside at first sight, and the
                // window says so: it is not listed, and a save under its name would replace it (UnreadableProfileFile)
                string copy = KeepProfileAside(file, bytes, "unreadable");
                Log("Profiles: skipping unreadable file " + Path.GetFileName(file) + ". " + ex.Message + (copy != null ? " - the file as it was is kept as " + copy : ""));
                Noted(new StoreNotice(StoreNoticeKind.ProfileSetAside, Path.GetFileName(file), copy, ex.Message, false));
            }
            if (length >= 0)
                lock (_nameCache)
                {
                    var e = new NameEntry(); e.Stamp = stamp; e.Length = length; e.Name = name;
                    _nameCache[file] = e;
                }
            return name;
        }

        sealed class NameEntry { public long Stamp, Length; public string Name; }
        readonly Dictionary<string, NameEntry> _nameCache = new Dictionary<string, NameEntry>(StringComparer.OrdinalIgnoreCase);
        /// <summary>(under _nameCache's lock) The profile files a read of which failed and was logged, until one is read again.</summary>
        readonly HashSet<string> _readFailed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>The folder of the data folder that keeps the profile files the store could not read in full (KeepProfileAside).</summary>
        const string SetAsideFolder = "set-aside";

        /// <summary>
        /// A profile file the store could not read in full - kind "partial": values were left
        /// out, which the next save of the profile drops for good - or not at all - kind "unreadable": it is not listed, and
        /// a save under its name would replace it: its bytes as read are copied into the data folder's set-aside folder as
        /// &lt;file&gt;.&lt;kind&gt;-&lt;date-time&gt;.json, once per content (a copy with the same bytes is enough). Not
        /// into profiles\, where it would be listed as a profile. Returns the copy's path in the data folder
        /// ("set-aside\Mine.partial-20261002-101500.json"), or null when it could not be written (logged). The settings
        /// have theirs (KeepAside), and the profiles had none: a file that one value made unreadable was left
        /// to the next save of a profile of its name. Never throws.
        /// </summary>
        string KeepProfileAside(string file, byte[] bytes, string kind)
        {
            try
            {
                string dir = Path.Combine(_dataDir, SetAsideFolder);
                Directory.CreateDirectory(dir);
                string stem = Path.GetFileNameWithoutExtension(file);
                string kept = null;
                foreach (string f in Directory.GetFiles(dir, stem + "." + kind + "-*" + JsonExt))
                    if (Bytes.Same(File.ReadAllBytes(f), bytes)) { kept = f; break; }
                if (kept == null)
                {
                    string baseName = Path.Combine(dir, stem + "." + kind + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture));
                    kept = baseName + JsonExt;
                    for (int i = 2; File.Exists(kept); i++) kept = baseName + "-" + i + JsonExt;
                    File.WriteAllBytes(kept, bytes);
                }
                return Path.Combine(SetAsideFolder, Path.GetFileName(kept));
            }
            catch (Exception ex) { Log("Profiles: " + Path.GetFileName(file) + " could not be copied aside. " + ex.Message); return null; }
        }

        /// <summary>
        /// A profile file read for a load or a rewrite (its bytes once; throws when it cannot be read or parsed - the callers
        /// catch): the profile, null for the JSON null. Values that did not fit were left out
        /// (ParseProfile): the log names them, the file as it was is kept aside (KeepProfileAside) and the window says so
        /// (StoreNotice) - the profile's next save drops them for good.
        /// </summary>
        Profile ReadProfileFile(string file)
        {
            byte[] bytes = ReadRetrying(file);
            List<string> dropped;
            Profile p = ParseProfile(TextOf(bytes), out dropped);
            if (p != null && dropped.Count > 0)
            {
                string name = !string.IsNullOrEmpty(p.Name) ? p.Name.Trim() : Path.GetFileNameWithoutExtension(file);
                string copy = KeepProfileAside(file, bytes, "partial");
                string left = string.Join("; ", dropped.ToArray());
                Log("Profiles: values in " + Path.GetFileName(file) + " that do not fit were left out, their defaults are used: " + left
                    + (copy != null ? "; the file as it was is kept as " + copy : ""));
                Noted(new StoreNotice(StoreNoticeKind.ProfileSetAside, name, copy, left, true));
            }
            return p;
        }

        /// <summary>
        /// The name of the file ("Mine.json") a save under this name would replace when that file
        /// holds no profile the store can read - not listed, kept aside at first sight (ReadProfileName) -; null when there
        /// is none. Such a file was taken for a free name: ProfileFileOwner gives a file's owner by the file's own name when
        /// it cannot be read, the same name, so "New profile" and an import went over the
        /// user's hand-edited file without a question (UniqueProfileName passes such a name by now; the pages ask). Never
        /// throws.
        /// </summary>
        public string UnreadableProfileFile(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            lock (_ioLock)
            {
                try
                {
                    string file = ProfilePath(name);
                    return File.Exists(file) && ReadProfileName(file) == null ? Path.GetFileName(file) : null;
                }
                catch { return null; }
            }
        }

        /// <summary>Resolves the file of a profile: sanitised-name file first, else a scan for a matching Name field.</summary>
        string FindProfileFile(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            string direct = ProfilePath(name);
            if (File.Exists(direct)) return direct;
            foreach (string f in SafeGetFiles(_profilesDir))
            {
                string n = ReadProfileName(f);
                if (n != null && string.Equals(n, name.Trim(), StringComparison.OrdinalIgnoreCase)) return f;
            }
            return null;
        }

        /// <summary>Loads a profile by name; null when missing or corrupt. The result is always fully populated.</summary>
        public Profile LoadProfile(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            lock (_ioLock)
            {
                string file = FindProfileFile(name);
                if (file == null) return null;
                try
                {
                    Profile p = ReadProfileFile(file);   // (what did not fit is kept aside and told)
                    if (p == null) return null;
                    if (string.IsNullOrEmpty(p.Name)) p.Name = name;
                    NormalizeProfile(p);
                    return p;
                }
                catch (Exception ex)
                {
                    Log("Profiles: failed to load '" + name + "'. " + ex.Message);
                    return null;
                }
            }
        }

        /// <summary>
        /// The name of the profile that saving under <paramref name="name"/> would overwrite, or null when the
        /// file is free. Names are stored as profiles\&lt;sanitised name&gt;.json, so two different display names can
        /// map to one file ("Bar:Only" and "Bar?Only" both sanitise to Bar_Only.json) — a caller that only compares
        /// display names would replace an unrelated profile without warning. Never throws. A file that cannot be read has
        /// no owner it could name - it is taken for the name's own -: UnreadableProfileFile asks for it.
        /// </summary>
        public string ProfileFileOwner(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            lock (_ioLock)
            {
                try
                {
                    string file = ProfilePath(name);
                    if (!File.Exists(file)) return null;
                    string owner = ReadProfileName(file);
                    if (string.IsNullOrEmpty(owner)) owner = Path.GetFileNameWithoutExtension(file);
                    return string.Equals(owner, name.Trim(), StringComparison.OrdinalIgnoreCase) ? null : owner;
                }
                catch { return null; }
            }
        }

        /// <summary>
        /// Atomic write to the profile's file - the one it was found in, else profiles\&lt;sanitised name&gt;.json. Never throws.
        /// true when the profile is on the disk as it is now; false when it is not - error
        /// is then the system's message (null while a restore waits for the
        /// restart: Freeze). A failure is logged and shown by the window's warning strip (Notice) until a save of that
        /// profile goes through; it was in the log alone, and the pages said it was saved.
        /// </summary>
        public bool SaveProfile(Profile p) { string error; return SaveProfile(p, out error); }

        /// <summary>SaveProfile with the reason of a failure (the pages that save under a new name say it).</summary>
        public bool SaveProfile(Profile p, out string error)
        {
            error = null;
            if (p == null || _frozen) return false;
            lock (_ioLock)
            {
                try
                {
                    if (string.IsNullOrEmpty(p.Name)) p.Name = "Profile";
                    NormalizeProfile(p);
                    // into the file the profile was found in (FindProfileFile: the file of its
                    // sanitised name, else the one whose Name field it is - a file renamed by hand, one an older rule of
                    // SanitizeFileName named): every save went to the sanitised name, and such a profile got a second file
                    // of the same name - listed once, its delete removing one of the two and bringing the other back
                    WriteAtomic(FindProfileFile(p.Name) ?? ProfilePath(p.Name), Json.Serialize(p));
                    Cleared(StoreNoticeKind.SaveFailed, p.Name.Trim());
                    return true;
                }
                catch (Exception ex)
                {
                    Log("Profiles: save of '" + p.Name + "' failed. " + ex.Message);
                    Noted(new StoreNotice(StoreNoticeKind.SaveFailed, p.Name.Trim(), null, ex.Message, false));
                    error = ex.Message;
                    return false;
                }
            }
        }

        /// <summary>
        /// Deletes the profile file. True when a file was removed.
        /// error: the system's message when the delete failed (null without one), for the page to say.
        /// A notice that the profile could not be saved goes with it: the strip said "could not be saved"
        /// of a profile that was no more, until the app closed or the user read it.
        /// </summary>
        public bool DeleteProfile(string name, out string error)
        {
            error = null;
            // frozen: the restored data is not changed by this process - deletes and renames
            // included, as saves (Freeze)
            if (string.IsNullOrEmpty(name) || _frozen) return false;
            lock (_ioLock)
            {
                try
                {
                    string file = FindProfileFile(name);
                    if (file == null) return false;
                    File.Delete(file);
                    Cleared(StoreNoticeKind.SaveFailed, name.Trim());   // the subject SaveProfile gave it
                    return true;
                }
                catch (Exception ex) { Log("Profiles: delete of '" + name + "' failed. " + ex.Message); error = ex.Message; return false; }
            }
        }

        /// <summary>
        /// Renames a profile (file + Name field). False when the source is missing, the new name is empty or
        /// another profile already uses it. A pure case change of the same name is allowed. A notice that the
        /// profile could not be saved under its old name goes: the file it is about was just written anew, under the
        /// new name - the strip went on saying the old name could not be saved.
        /// </summary>
        public bool RenameProfile(string oldName, string newName)
        {
            if (string.IsNullOrEmpty(oldName) || newName == null || _frozen) return false;
            newName = newName.Trim();
            if (newName.Length == 0) return false;
            lock (_ioLock)
            {
                try
                {
                    string oldFile = FindProfileFile(oldName);
                    if (oldFile == null) return false;
                    string newFile = ProfilePath(newName);
                    // as the system tells files apart: on Linux "evening" and "Evening" are two, and the old one stayed beside the new
                    bool sameFile = string.Equals(Path.GetFullPath(oldFile), Path.GetFullPath(newFile), OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
                    if (!sameFile && File.Exists(newFile)) return false;
                    if (!sameFile && !string.Equals(oldName.Trim(), newName, StringComparison.OrdinalIgnoreCase) && FindProfileFile(newName) != null) return false;

                    Profile p = ReadProfileFile(oldFile);   // (a file read in part is kept aside before it is written anew)
                    if (p == null) return false;
                    p.Name = newName;
                    NormalizeProfile(p);
                    WriteAtomic(newFile, Json.Serialize(p));
                    if (!sameFile) File.Delete(oldFile);
                    Cleared(StoreNoticeKind.SaveFailed, oldName.Trim());   // (and the new name's: the profile of that name is on the disk now, as a save that goes through clears it)
                    Cleared(StoreNoticeKind.SaveFailed, newName);
                    if (_settings != null && string.Equals(_settings.ActiveProfile, oldName, StringComparison.OrdinalIgnoreCase))
                    {
                        _settings.ActiveProfile = newName;
                        WriteSettingsFile();   // (a failure is logged and noted there: it was dropped here without a word)
                    }
                    return true;
                }
                catch (Exception ex) { Log("Profiles: rename '" + oldName + "' → '" + newName + "' failed. " + ex.Message); return false; }
            }
        }

        /// <summary>Parses profile JSON; null when invalid. Does not write anything.</summary>
        Profile ImportProfileJson(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            try
            {
                string t = json.TrimStart();
                if (t.Length == 0 || t[0] != '{') return null;
                List<string> dropped;
                Profile p = ParseProfile(json, out dropped);
                if (p == null) return null;
                if (!LooksLikeProfile(p)) return null;
                // read in part: the file imported from stays as it is, the log names what was left out
                if (dropped.Count > 0) Log("Profiles: values of the imported profile that do not fit were left out, their defaults are used: " + string.Join("; ", dropped.ToArray()));
                if (string.IsNullOrEmpty(p.Name)) p.Name = "Imported";
                NormalizeProfile(p);
                return p;
            }
            catch (Exception ex) { Log("Profiles: import failed. " + ex.Message); return null; }
        }

        static bool LooksLikeProfile(Profile p)
        {
            // The reader makes a default Profile from "{}" or unrelated JSON — reject those.
            foreach (KeyValuePair<string, DeviceDesign> z in p.OrderedZones())
                if (z.Value != null && z.Value.Layers != null && z.Value.Layers.Count > 0) return true;
            return false;
        }

        /// <summary>
        /// Writes the profile JSON to an arbitrary path (UTF-8). Never throws. false when it was not
        /// written, error the system's message: a failure was in the log alone, and the Settings page's export closed its
        /// dialog as if the file were there (a folder that cannot be written, Windows' Controlled folder access).
        /// </summary>
        public bool ExportProfileToFile(Profile p, string path, out string error)
        {
            error = null;
            if (p == null || string.IsNullOrEmpty(path)) return false;
            lock (_ioLock)
            {
                try
                {
                    string dir = Path.GetDirectoryName(path);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    WriteAtomic(path, Json.Serialize(p));
                    return true;
                }
                catch (Exception ex) { Log("Profiles: export to '" + path + "' failed. " + ex.Message); error = ex.Message; return false; }
            }
        }

        /// <summary>Reads a profile from an arbitrary file; null when missing/invalid. Does not save it.</summary>
        public Profile ImportProfileFromFile(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            try
            {
                if (!File.Exists(path)) return null;
                Profile p = ImportProfileJson(File.ReadAllText(path, Encoding.UTF8));
                if (p != null && (p.Name == "Imported" || string.IsNullOrEmpty(p.Name)))
                {
                    string fn = Path.GetFileNameWithoutExtension(path);
                    if (!string.IsNullOrEmpty(fn)) p.Name = fn;
                }
                return p;
            }
            catch (Exception ex) { Log("Profiles: import from '" + path + "' failed. " + ex.Message); return null; }
        }

        /// <summary>
        /// A fresh installation once started with "Profile 1" ("Profil 1" in Turkish): "Default" as it was then
        /// (DefaultProfile.Before). One that was never changed becomes today's "Default", and the settings follow; one
        /// with the user's changes stays as it is. Call it after recognition.
        /// </summary>
        public void TakeOverStarter()
        {
            foreach (string old in new[] { "Profile 1", "Profil 1" })
                lock (_ioLock)
                {
                    Profile p = FindProfileFile(old) != null ? LoadProfile(old) : null;
                    if (p == null) continue;
                    Profile was = DefaultProfile.Before(), now = DefaultProfile.Build();
                    NormalizeProfile(was);
                    if (Array.Exists(ZoneIds.Standard, id => LightingJson(p.ZoneDesign(id)) != LightingJson(was.ZoneDesign(id)))) continue;
                    if (!RenameProfile(old, now.Name)) continue;
                    p.Name = now.Name;
                    foreach (string id in ZoneIds.Standard) p.SetZoneDesign(id, now.ZoneDesign(id));
                    SaveProfile(p);
                    RenameUses(old, now.Name);
                    SaveSettings();
                    Log("Profiles: \"" + old + "\", never changed, is \"" + now.Name + "\" now");
                }
        }

        /// <summary>The per-app rules and the schedule follow a profile's new name; true when one of them named it (the caller saves the settings).</summary>
        public bool RenameUses(string oldName, string newName)
        {
            bool changed = false;
            foreach (AppRule r in Settings.AppRules)
                if (r != null && string.Equals(r.Profile, oldName, StringComparison.OrdinalIgnoreCase)) { r.Profile = newName; changed = true; }
            foreach (ScheduleEntry e in Settings.Schedule)
                if (e != null && e.Action == ScheduleEntry.ActionProfile && string.Equals(e.Value, oldName, StringComparison.OrdinalIgnoreCase)) { e.Value = newName; changed = true; }
            return changed;
        }

        /// <summary>
        /// A design as canonical text: keys sorted, layer ids left out, numbers in one spelling. The serializer's own
        /// text cannot be compared: it writes the properties in reflection order, and that order depends on which
        /// property the process happened to touch first (reading a file asks for them in the file's order) - the same
        /// design came out as "Mode, FollowMaster, Layers" once and "Mode, Layers, …, FollowMaster" another time (seen
        /// on an unedited profile, which then looked "different"). FollowScreen is part of the text only when it is on:
        /// a design that does not follow the screen is the same text whether its file names the switch or not (a
        /// default profile's untouched copy).
        /// </summary>
        public static string LightingJson(DeviceDesign d)
        {
            var sb = new StringBuilder();
            object o = Json.DeserializeObject(Json.Serialize(d));
            var top = o as Dictionary<string, object>;
            object follows;
            if (top != null && top.TryGetValue("FollowScreen", out follows) && follows is bool && !(bool)follows) top.Remove("FollowScreen");
            Canonical(o, sb);
            return sb.ToString();
        }

        static void Canonical(object o, StringBuilder sb)
        {
            if (o == null) { sb.Append("null"); return; }
            var dict = o as Dictionary<string, object>;
            if (dict != null)
            {
                var keys = new List<string>(dict.Keys);
                keys.Sort(StringComparer.Ordinal);
                sb.Append('{');
                foreach (string k in keys)
                {
                    if (k == "Id") continue;
                    sb.Append(k).Append(':'); Canonical(dict[k], sb); sb.Append(';');
                }
                sb.Append('}');
                return;
            }
            string s = o as string;
            if (s != null) { sb.Append('"').Append(s).Append('"'); return; }
            var list = o as System.Collections.IEnumerable;
            if (list != null)
            {
                sb.Append('[');
                foreach (object x in list) { Canonical(x, sb); sb.Append(';'); }
                sb.Append(']');
                return;
            }
            if (o is bool) { sb.Append((bool)o ? "true" : "false"); return; }
            try { sb.Append(Convert.ToDouble(o, CultureInfo.InvariantCulture).ToString("R", CultureInfo.InvariantCulture)); }
            catch { sb.Append(Convert.ToString(o, CultureInfo.InvariantCulture)); }
        }

        /// <summary>Guarantees non-null designs, layer lists, layer ids and parameter dictionaries; fixes out-of-range scalars.</summary>
        public static void NormalizeProfile(Profile p)
        {
            if (p == null) return;
            // every profile has a design for each standard zone (ZoneIds.Standard)
            foreach (string id in ZoneIds.Standard) if (p.ZoneDesign(id) == null) p.SetZoneDesign(id, new DeviceDesign());
            if (double.IsNaN(p.MasterBrightness) || p.MasterBrightness < 0) p.MasterBrightness = 0;
            if (p.MasterBrightness > 1) p.MasterBrightness = 1;
            // every zone the profile holds, not only the standard three: a profile of the modular app
            // carries any zone id ("keyboard#2", another package's strip), and a hand-edited or imported file can bring
            // a design without a layer list or with empty rows there too. A zone whose entry is null keeps it: it
            // borrows the design of its standard zone (Profile.DesignFor), as a zone without an entry does.
            foreach (KeyValuePair<string, DeviceDesign> z in p.OrderedZones()) NormalizeDesign(z.Value);
        }

        /// <summary>Guarantees a sound layer tree: no null list, no empty row, every value one the engine
        /// knows.</summary>
        public static void NormalizeDesign(DeviceDesign d)
        {
            if (d == null) return;
            if (d.Layers == null) d.Layers = new List<Layer>();
            if (double.IsNaN(d.Brightness) || d.Brightness < 0) d.Brightness = 0;
            if (d.Brightness > 1) d.Brightness = 1;
            // an enum the serializer took as a bare number ("Mode": 7): what the engine does with it anyway
            if (d.Mode != RenderMode.Auto && d.Mode != RenderMode.Software && d.Mode != RenderMode.Hardware) d.Mode = RenderMode.Auto;
            SplitPaint(d.Layers);
            for (int i = d.Layers.Count - 1; i >= 0; i--)
            {
                Layer l = d.Layers[i];
                if (l == null) { d.Layers.RemoveAt(i); continue; }
                NormalizeLayer(l);
            }
        }

        public static void NormalizeLayer(Layer l)
        {
            if (l == null) return;
            if (string.IsNullOrEmpty(l.Id)) l.Id = Guid.NewGuid().ToString("N");
            if (string.IsNullOrEmpty(l.EffectId)) l.EffectId = "static";
            if (l.Params == null) l.Params = new Dictionary<string, object>();
            if (double.IsNaN(l.Opacity) || l.Opacity < 0) l.Opacity = 0;
            if (l.Opacity > 1) l.Opacity = 1;
            if (l.Blend != BlendMode.Normal && l.Blend != BlendMode.Add) l.Blend = BlendMode.Normal;   // a bare number in a hand-edited file
            // a step's own seconds: 0 = as its sequence says, else what the sequence editor offers
            // (the engine played a hand-edited value the editor could not show - it showed its limit)
            if (double.IsNaN(l.StepSeconds) || l.StepSeconds < 0) l.StepSeconds = 0;
            if (l.StepSeconds > 0) l.StepSeconds = TriggerRun.ClampStepSeconds(l.StepSeconds);
            if (l.IsSequence)
            {
                // a sequence: its layers, how long a step takes; it paints nothing and has no conditions
                if (l.Children == null) l.Children = new List<Layer>();
                for (int i = l.Children.Count - 1; i >= 0; i--)
                {
                    Layer c = l.Children[i];
                    if (c == null) { l.Children.RemoveAt(i); continue; }
                    NormalizeLayer(c);
                }
                l.Conditions = null;
                if (l.Run != TriggerRun.Once && l.Run != TriggerRun.Seconds) l.Run = TriggerRun.Seconds;
                l.RunValue = TriggerRun.ClampStepSeconds(l.RunValue);
                l.Mask = null; l.Enter = null; l.Exit = null;
                return;
            }
            if (l.IsTrigger)
            {
                if (l.Children == null) l.Children = new List<Layer>();
                SplitPaint(l.Children);
                for (int i = l.Children.Count - 1; i >= 0; i--)
                {
                    Layer c = l.Children[i];
                    if (c == null) { l.Children.RemoveAt(i); continue; }
                    NormalizeLayer(c);
                }
                if (l.Conditions == null) l.Conditions = new List<TriggerCondition>();
                for (int i = l.Conditions.Count - 1; i >= 0; i--)
                {
                    TriggerCondition c = l.Conditions[i];
                    if (c == null || !TriggerKinds.IsKnown(c.Kind)) { l.Conditions.RemoveAt(i); continue; }
                    if (c.Text == null) c.Text = "";
                    if (double.IsNaN(c.Value)) c.Value = TriggerKinds.DefaultValue(c.Kind);
                    c.Value = TriggerKinds.ClampValue(c);
                }
                if (!TriggerRun.IsKnown(l.Run)) l.Run = TriggerRun.While;
                l.RunValue = TriggerRun.ClampValue(l.Run, l.RunValue);   // what the trigger editor offers
                l.Mask = null;   // a trigger paints nothing itself
                l.Enter = null; l.Exit = null;   // …and neither enters nor leaves: its layers do
                return;
            }
            l.Children = null; l.Conditions = null;
            l.Shuffle = false; l.PlayOnce = false;
            l.Enter = NormalizeTransition(l.Enter);
            l.Exit = NormalizeTransition(l.Exit);
            if (l.EffectId == "paint")
            {
                // one color is one static layer; what more is left here - a step of a sequence, many colors - is a picture
                List<Layer> still = StillLayers(l);
                if (still != null && still.Count == 1) { l.EffectId = still[0].EffectId; l.Params = still[0].Params; l.Mask = still[0].Mask; }
                else l.EffectId = "picture";
            }
            // an effect whose settings had other keys or values in an earlier build takes them over
            var upgrade = EffectRegistry.Get(l.EffectId) as IUpgradesParams;
            if (upgrade != null) upgrade.Upgrade(l.Params);
            ClampNumbers(l);
        }

        /// <summary>
        /// Every number setting of the layer's effect within the range its editor offers (the
        /// ParamSpec's Min..Max; an angle turned into 0..360). The editor's slider shows a value clamped to that range, and
        /// the effect played the stored one: a hand-edited or imported profile with "speed": -3 showed the slider's
        /// smallest speed while half the particle effects stood still or went dark (their drops flew up and never came
        /// back). No value the app itself writes lies outside (every default and every built-in profile was checked: none),
        /// so nothing made in the app changes. A value that is not a number at all gives way to the default.
        /// </summary>
        static void ClampNumbers(Layer l)
        {
            IEffect fx = EffectRegistry.Get(l.EffectId);
            if (fx == null || fx.Params == null || l.Params == null) return;
            foreach (ParamSpec s in fx.Params)
            {
                if (s == null || s.Key == null || (s.Type != ParamType.Number && s.Type != ParamType.Angle)) continue;
                object v;
                if (!l.Params.TryGetValue(s.Key, out v) || v == null || v is bool) continue;
                double d;
                string text = v as string;
                if (text != null) { if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) continue; }
                else { try { d = Convert.ToDouble(v, CultureInfo.InvariantCulture); } catch { continue; } }
                if (double.IsNaN(d) || double.IsInfinity(d)) { l.Params.Remove(s.Key); continue; }   // the effect read its default for it anyway (EffectParams.Num)
                double clamped;
                if (s.Type == ParamType.Angle) { clamped = d; if (d < 0 || d > 360) { clamped = d % 360.0; if (clamped < 0) clamped += 360.0; } }   // 360 itself is the slider's end
                else
                {
                    if (!(s.Max > s.Min)) continue;
                    clamped = d < s.Min ? s.Min : (d > s.Max ? s.Max : d);
                }
                if (clamped != d || text != null) l.Params[s.Key] = clamped;
            }
        }

        /// <summary>An entrance / exit as the engine uses it: null unless it is a known kind other than "none"; the duration inside its range, the direction never null (a hand-edited file).</summary>
        static LayerTransition NormalizeTransition(LayerTransition t)
        {
            if (t == null || !t.IsSet) return null;
            t.Seconds = t.EffectiveSeconds;
            if (t.Direction == null) t.Direction = "";
            return t;
        }

        /// <summary>As many colors a painted layer may have to become a layer for each; one of more is a picture's.</summary>
        const int MostPaintedColors = 8;

        /// <summary>
        /// The per-LED colors layers ("paint") of a list as Static color layers, one for each of
        /// their colors, in their place: the same picture, whose keys are chosen in the live view as every layer's are. The
        /// app makes no such layer any more. Not a sequence's: each of its layers is a step of its own.
        /// </summary>
        static void SplitPaint(List<Layer> layers)
        {
            for (int i = layers.Count - 1; i >= 0; i--)
            {
                if (layers[i] == null || layers[i].EffectId != "paint" || layers[i].IsGroup) continue;
                List<Layer> still = StillLayers(layers[i]);
                if (still == null) continue;
                layers.RemoveAt(i);
                layers.InsertRange(i, still);
            }
        }

        /// <summary>
        /// What shows the same as a painted layer ("paint"): a static layer for each color, the one with the layer's own id first -
        /// null where that is not so or would be too many. The layer's background is one of them: on the keys of its mask that
        /// have no color, or - painted over the whole zone - under the others; there the layer has to cover what lies below
        /// it, as a background seen through half a layer would be seen twice.
        /// </summary>
        static List<Layer> StillLayers(Layer l)
        {
            object v;
            var map = l.Params != null && l.Params.TryGetValue("map", out v) ? v as Dictionary<string, object> : null;
            string bg = l.Params != null && l.Params.TryGetValue("bg", out v) && EffectParams.ParseHex(v as string) != null ? (string)v : "#000000";
            var order = new List<string>(); var keys = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
            Action<string, int> add = delegate(string color, int id)
            {
                List<int> ids;
                if (!keys.TryGetValue(color, out ids)) { keys[color] = ids = new List<int>(); order.Add(color); }
                ids.Add(id);
            };
            Dictionary<int, int[]> painted = PictureEffect.ParseMap(map, null);
            if (l.Mask == null)
            {
                if (l.Opacity < 0.999 || l.Blend != BlendMode.Normal) return null;
                foreach (KeyValuePair<int, int[]> kv in painted) add(EffectParams.ToHex(kv.Value), kv.Key);
                order.Insert(0, null);   // the whole zone
            }
            else
                foreach (int id in l.Mask)
                {
                    int[] color;
                    add(painted.TryGetValue(id, out color) ? EffectParams.ToHex(color) : bg, id);
                }
            if (order.Count == 0) order.Add(null);   // on no key
            if (order.Count > MostPaintedColors || (order.Count > 1 && (l.Enter != null || l.Exit != null))) return null;
            var still = new List<Layer>();
            foreach (string color in order)
            {
                Layer s = l.Clone();
                if (still.Count > 0) s.Id = Guid.NewGuid().ToString("N");
                s.EffectId = "static";
                s.Params = new Dictionary<string, object>();
                s.Params["color"] = color ?? bg;
                if (color != null) { s.Mask = keys[color]; s.Mask.Sort(); }
                still.Add(s);
            }
            return still;
        }

        // ================================================================ custom animations

        string AnimationPath(string id) { return Path.Combine(_animationsDir, SanitizeFileName(id) + JsonExt); }

        /// <summary>All saved animations by name, in the lists' order (NameOrder). Corrupt files are skipped.</summary>
        public List<CustomAnimation> ListAnimations()
        {
            var list = new List<CustomAnimation>();
            lock (_ioLock)
            {
                foreach (string f in SafeGetFiles(_animationsDir))
                {
                    try
                    {
                        // read part by part, as a profile: one value of the wrong type left out
                        // (named in the log), not the whole animation - the app never writes an animation again, so the file
                        // keeps what was left out
                        object o = Json.DeserializeObject(File.ReadAllText(f, Encoding.UTF8));
                        if (o == null) continue;
                        var dropped = new List<string>();
                        CustomAnimation a = ReadObject<CustomAnimation>(o, "$", dropped);
                        if (dropped.Count > 0) Log("Animations: values in " + Path.GetFileName(f) + " that do not fit were left out, their defaults are used: " + string.Join("; ", dropped.ToArray()));
                        NormalizeAnimation(a, Path.GetFileNameWithoutExtension(f));
                        // an animation's id is the name of the file it was read from - the app writes
                        // the two the same; a file copied or renamed by hand ("x - Copy.json" holding the id "x") was listed
                        // under the id inside it, and its delete looked for x.json: it did nothing (and a second file of one
                        // id listed twice under it)
                        a.Id = Path.GetFileNameWithoutExtension(f);
                        list.Add(a);
                    }
                    catch (Exception ex) { Log("Animations: skipping unreadable file " + Path.GetFileName(f) + ". " + ex.Message); }
                }
            }
            list.Sort(delegate(CustomAnimation x, CustomAnimation y) { return CompareNames(x.Name, y.Name); });
            return list;
        }

        /// <summary>
        /// Saves (or overwrites) animations\&lt;id&gt;.json atomically. Assigns an id when missing. Never throws.
        /// false when it was not written, error the system's message (null while a restore waits for the
        /// restart: Freeze) - the zone page says so; a failure was in the log alone.
        /// </summary>
        public bool SaveAnimation(CustomAnimation a, out string error)
        {
            error = null;
            if (a == null || _frozen) return false;
            lock (_ioLock)
            {
                try
                {
                    if (string.IsNullOrEmpty(a.Id)) a.Id = Guid.NewGuid().ToString("N");
                    NormalizeAnimation(a, a.Id);
                    WriteAtomic(AnimationPath(a.Id), Json.Serialize(a));
                    return true;
                }
                catch (Exception ex) { Log("Animations: save of '" + a.Name + "' failed. " + ex.Message); error = ex.Message; return false; }
            }
        }

        /// <summary>
        /// Deletes the file of the animation with this id - animations\&lt;id&gt;.json, the file it was listed from
        /// (ListAnimations: the id is the file's name). True when a file was removed; else false, and error is the system's
        /// message (null when there was no file, or while a restore waits for the restart: Freeze).
        /// </summary>
        public bool DeleteAnimation(string id, out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(id) || _frozen) return false;   // frozen: the restored data stays as it is (Freeze)
            lock (_ioLock)
            {
                try
                {
                    // the listed file by its own name; an id the app gave (a new animation's) by the name it writes (AnimationPath)
                    string file = id.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 ? Path.Combine(_animationsDir, id + JsonExt) : null;
                    if (file == null || !File.Exists(file)) file = AnimationPath(id);
                    if (!File.Exists(file)) return false;
                    File.Delete(file);
                    return true;
                }
                catch (Exception ex) { Log("Animations: delete of '" + id + "' failed. " + ex.Message); error = ex.Message; return false; }
            }
        }

        static void NormalizeAnimation(CustomAnimation a, string fallbackId)
        {
            if (string.IsNullOrEmpty(a.Id)) a.Id = string.IsNullOrEmpty(fallbackId) ? Guid.NewGuid().ToString("N") : fallbackId;
            if (string.IsNullOrEmpty(a.Name)) a.Name = "My animation";
            if (a.Shape < ZoneType.Keyboard || a.Shape > ZoneType.Point) a.Shape = ZoneType.Keyboard;   // a bare number no shape has: the library of no zone would list it
            if (string.IsNullOrEmpty(a.Created)) a.Created = DateTime.Now.ToString("s");
            if (a.Layers == null) a.Layers = new List<Layer>();
            SplitPaint(a.Layers);
            for (int i = a.Layers.Count - 1; i >= 0; i--)
            {
                if (a.Layers[i] == null) { a.Layers.RemoveAt(i); continue; }
                NormalizeLayer(a.Layers[i]);
            }
        }

        // ================================================================ log

        /// <summary>Appends a timestamped line to log.txt (rotates to log.old.txt above 1 MB). Thread-safe, never throws.</summary>
        public void Log(string message) { AppendLine(_logPath, message); }

        /// <summary>
        /// A line in the log of a data folder without a store: nothing is made (not the folder, not
        /// its profiles), no setting is read - a store's constructor makes its folder tree and reads the settings, which may
        /// keep a broken file aside, for the one line of an install run or of a start that failed.
        /// False when the folder is not there or the line could not be written. Thread-safe, never throws.
        /// </summary>
        public static bool AppendLog(string dataDir, string message)
        {
            try { return !string.IsNullOrEmpty(dataDir) && Directory.Exists(dataDir) && AppendLine(Path.Combine(dataDir, "log.txt"), message); }
            catch { return false; }
        }

        /// <summary>
        /// One timestamped line at the end of a log file, which goes to log.old.txt beside it above 1 MB first.
        /// Under one lock for the process (LogFileLock): it was each store's own, and two stores of one folder
        /// in one process wrote the file at once. False when it could not be written.
        /// </summary>
        static bool AppendLine(string logPath, string message)
        {
            if (message == null) message = "";
            lock (LogFileLock)
            {
                try
                {
                    if (string.IsNullOrEmpty(logPath)) return false;
                    try
                    {
                        var fi = new FileInfo(logPath);
                        if (fi.Exists && fi.Length > LogRotateBytes)
                        {
                            // the older log goes when this one takes its place, not before
                            string old = Path.Combine(Path.GetDirectoryName(logPath), "log.old.txt");
                            SwapIntoPlace(logPath, old);
                        }
                    }
                    catch { }
                    string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "  " + message.Replace("\r\n", " ").Replace('\n', ' ') + Environment.NewLine;
                    File.AppendAllText(logPath, line, Encoding.UTF8);
                    return true;
                }
                catch { return false; }
            }
        }

        // ================================================================ helpers

        /// <summary>The longest file name made of a profile's name, in characters, without the extension.</summary>
        const int MaxFileName = 100;

        /// <summary>
        /// Maps an arbitrary name to a safe Windows file name (without extension): invalid characters → '_',
        /// trimmed, reserved device names prefixed, empty → "profile", at most MaxFileName characters.
        /// </summary>
        public static string SanitizeFileName(string name)
        {
            if (name == null) name = "";
            name = name.Trim();
            var sb = new StringBuilder(name.Length);
            foreach (char c in name) sb.Append(c < 32 || "\"<>|:*?\\/".IndexOf(c) >= 0 ? '_' : c);   // Windows' own list on Linux too: a backup goes from one to the other
            string s = sb.ToString().Trim().TrimEnd('.', ' ');
            if (s.Length > MaxFileName) s = s.Substring(0, MaxFileName).TrimEnd('.', ' ');
            if (s.Length == 0) s = "profile";
            // by Windows' naming rules a device name is one with an extension too - "AUX.json",
            // "con.backup.json" -, which Windows 10 and before keep to (Windows 11 writes such names as plain files; the app
            // runs on both: build\app.manifest; Windows 10 was not tried), so the part before the first point is what is
            // compared. Only the bare name was (tried on Windows 11 alone): on Windows 10 the save of a
            // profile named "aux.old" would go to the device and fail.
            // A file of such a name that Windows 11 wrote keeps its saves: the store finds a profile's file by the name in
            // it when the file of its sanitised name is not there, and saves into it (FindProfileFile, SaveProfile). The
            // names are the one list of the device names (Package.IsDeviceName), which lacked COM0, LPT0, the superscript
            // digits and the console's CONIN$ / CONOUT$ here.
            if (Package.IsDeviceName(s)) s = "_" + s;
            return s;
        }

        static string[] SafeGetFiles(string dir)
        {
            try
            {
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                return Directory.GetFiles(dir, "*" + JsonExt);
            }
            catch { return new string[0]; }
        }

        /// <summary>
        /// Writes text to a temp file in the same directory and swaps it into place (SwapIntoPlace).
        /// The temp file's bytes are on the disk before the swap (FileStream.Flush(true): FlushFileBuffers): File.WriteAllText
        /// left them in Windows' cache, and NTFS may log the rename before the data - a blue screen or a power cut a few
        /// seconds after a save could leave settings.json or a profile empty or full of zero bytes, which the next start
        /// reads as unreadable (the defaults, a profile that is not listed). Flushed first, a crash leaves the old file or
        /// the new one, whole.
        /// </summary>
        static void WriteAtomic(string path, string text)
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            string tmp = path + ".tmp";
            byte[] bytes = new UTF8Encoding(false).GetBytes(text);
            bool swapping = false;   // the swap has begun: it may have taken the old file away
            try
            {
                using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    fs.Write(bytes, 0, bytes.Length);
                    fs.Flush(true);
                }
                swapping = true;
                SwapIntoPlace(tmp, path);
            }
            catch
            {
                // a write or a swap that failed takes its temporary file away: it stayed where it
                // was - "Name.json.tmp" in profiles\, for good once the profile was deleted, "settings.json.tmp" in the data
                // folder, "x.json.tmp" in the folder the user exported a profile to while the file there was open elsewhere.
                // (One the delete cannot take - held by another program - stays; the failure that matters is rethrown.)
                // Only while the old file is still in its place, or before the
                // swap began: a swap can fail after the old file is gone - File.Replace's "unable to move the replacement",
                // or its fallback's delete done and its move failed -, and the temporary file is then the only copy of the
                // new data: it stays for whoever looks (the next write that goes through takes its name over: FileMode.Create).
                // Deleted there too, neither file was left - a profile renamed in its letter case alone, an animation saved.
                try { if ((!swapping || File.Exists(path)) && File.Exists(tmp)) File.Delete(tmp); } catch { }
                throw;
            }
        }

        /// <summary>
        /// Puts a finished file (temp, beside path: on the same volume) in the place of path:
        /// File.Replace when path exists - the old file stays whole until the new one has taken its place -, else a move.
        /// Where File.Replace fails for the file system (some network shares) the old file is deleted and the new one moved.
        /// The one way the app puts a file it wrote in place: the store's settings and profiles (WriteAtomic), the log's
        /// rotation (Log), an exported package (PackageExport) and a backup of the data folder (Settings › Data). The export,
        /// the backup and the rotation deleted the file they replaced first and then moved theirs - a move that failed then
        /// left neither. Throws on a failure.
        /// </summary>
        public static void SwapIntoPlace(string temp, string path)
        {
            if (File.Exists(path))
            {
                try { File.Replace(temp, path, null, true); }
                catch (Exception)
                {
                    // File.Replace can fail on some file systems (e.g. network shares) — fall back to delete + move.
                    File.Delete(path);
                    File.Move(temp, path);
                }
            }
            else File.Move(temp, path);
        }
    }

    /// <summary>What a StoreNotice is about, the most serious first: AppStore.Notice gives the first.</summary>
    public enum StoreNoticeKind
    {
        /// <summary>A file could not be written (Subject: AppStore.SettingsFileName or a profile's name; Detail: the system's message): the change holds until the app closes. It goes when that file is written again.</summary>
        SaveFailed = 0,
        /// <summary>settings.json is not written in this session: it could not be read, or not be copied aside before its first save (Detail: why).</summary>
        SettingsHeld = 1,
        /// <summary>settings.json could not be used in full at the start - Partial: some values were left out (Detail: which), else none of it (the defaults are used; Detail: why) -; Copy: the file as it was (null for an empty file).</summary>
        SettingsSetAside = 2,
        /// <summary>A profile file could not be read in full - Partial: some values were left out (Subject: the profile's name, Detail: which) - or not at all (Subject: the file's name, Detail: why; it is not listed). Copy: the file as it was (null: it could not be copied).</summary>
        ProfileSetAside = 3
    }

    /// <summary>
    /// Something the store could not do that the user should know of - a file it could not write,
    /// or not read in full -, for the window's warning strip (AppStore.Notice; the user reads it and dismisses it,
    /// AppStore.Dismiss). The engine speaks no language: the app words it (StoreNoticeText).
    /// </summary>
    public sealed class StoreNotice
    {
        public readonly StoreNoticeKind Kind;
        /// <summary>What it is about: AppStore.SettingsFileName, a profile's name, or a profile file's name ("Mine.json") when no name of it can be read.</summary>
        public readonly string Subject;
        /// <summary>The copy kept of the file as it was, its path in the data folder ("settings.unreadable-20261002-101500.json", "set-aside\Mine.partial-….json"), or null.</summary>
        public readonly string Copy;
        /// <summary>The system's message, or what was left out (the log's words, which may be long); "" when there is nothing to add.</summary>
        public readonly string Detail;
        /// <summary>A file read in part (SettingsSetAside, ProfileSetAside): some values were left out, the rest is used.</summary>
        public readonly bool Partial;

        internal StoreNotice(StoreNoticeKind kind, string subject, string copy, string detail, bool partial)
        {
            Kind = kind; Subject = subject ?? ""; Copy = copy; Detail = detail ?? ""; Partial = partial;
        }

        /// <summary>The notice's identity for AppStore.Dismiss: its kind, subject and copy (a new copy is a new notice).</summary>
        internal string Key { get { return KeyOf(Kind, Subject) + (Copy ?? ""); } }

        internal static string KeyOf(StoreNoticeKind kind, string subject) { return (int)kind + "|" + subject + "|"; }
    }
}
