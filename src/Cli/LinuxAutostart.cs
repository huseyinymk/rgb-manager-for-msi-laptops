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
using System.Diagnostics;
using System.IO;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// The start with the session on Linux: a desktop entry in the user's autostart folder, which every
    /// desktop reads (the XDG autostart specification) - the entry other programs' switches show too. (without a
    /// desktop nothing started it) There it is the package's service of systemd, the user's own one ("rmfml run"), and
    /// systemd is told to start the user's services with the computer, not with a login (loginctl enable-linger).
    /// </summary>
    static class LinuxAutostart
    {
        static string Config
        {
            get
            {
                string config = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
                return !string.IsNullOrEmpty(config) ? config : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
            }
        }
        static string EntryPath { get { return Path.Combine(Config, "autostart", Installer.FileName + ".desktop"); } }

        const string Service = Installer.FileName + ".service";

        /// <summary>A package's command is where every session looks; the user's own folder of programs is not there on every system, so its whole path stands in the entry.</summary>
        static string Command { get { return Updates.Origin == Updates.From.Archive ? "\"" + Environment.ProcessPath + "\"" : Installer.FileName; } }

        /// <summary>A desktop runs in this session, or one has run the app's entry before.</summary>
        static bool Desktop { get { return !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")) || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY")) || File.Exists(EntryPath); } }

        /// <summary>What is left to do when the switch did not work: without a desktop only the administrator may let a user's services start with the computer.</summary>
        public static string Help { get { return Desktop ? L.T("The start with the system could not be changed.") : L.F("Once as the administrator, then again: {0}", "sudo loginctl enable-linger " + Environment.UserName); } }

        static bool Do(string program, params string[] args)
        {
            try
            {
                var start = new ProcessStartInfo(program, args) { RedirectStandardOutput = true, RedirectStandardError = true };
                using (Process p = Process.Start(start)) { p.StandardOutput.ReadToEnd(); p.WaitForExit(); return p.ExitCode == 0; }
            }
            catch (System.ComponentModel.Win32Exception) { return false; }   // (a system without systemd)
        }

        /// <summary>Either of the two, with a desktop and without: a service turned on before was not seen from a desktop, and could not be turned off there.</summary>
        public static bool IsOn { get { return EntryIsOn || ServiceIsOn; } }
        /// <summary>systemd's own mark of a service that is turned on (a program is not asked for it: the settings page looks often).</summary>
        static bool ServiceIsOn { get { return File.Exists(Path.Combine(Config, "systemd", "user", "default.target.wants", Service)); } }
        /// <summary>The entry, unless a desktop's own list of startup apps switched it off: the specification's word for that, or GNOME's.</summary>
        static bool EntryIsOn
        {
            get
            {
                try { string entry = File.Exists(EntryPath) ? File.ReadAllText(EntryPath) : null; return entry != null && !entry.Contains("Hidden=true") && !entry.Contains("X-GNOME-Autostart-enabled=false"); }
                catch (Exception) { return false; }
            }
        }

        public static bool Switch(bool on)
        {
            // (no password is asked for: the app's thread would wait for it)
            if (on && !Desktop) return Do("systemctl", "--user", "--no-ask-password", "enable", Service) && Do("loginctl", "--no-ask-password", "enable-linger");
            try
            {
                if (!on) { if (File.Exists(EntryPath)) Write(false); return !ServiceIsOn || Do("systemctl", "--user", "--no-ask-password", "disable", Service); }
                Directory.CreateDirectory(Path.GetDirectoryName(EntryPath));
                Write(true);
                return true;
            }
            catch (Exception) { return false; }
        }

        /// <summary>The entry, on or off: off, it stays in the desktop's own list of startup apps and can be switched on there. GNOME has a word of its own for that.</summary>
        static void Write(bool on)
        {
            File.WriteAllText(EntryPath, "[Desktop Entry]\nType=Application\nName=" + Installer.AppName + "\nExec=" + Command + " start\nIcon=" + Installer.FileName + "\nTerminal=false\n" + (on ? "" : "Hidden=true\n") + "X-GNOME-Autostart-enabled=" + (on ? "true" : "false") + "\n");
        }
    }
}
