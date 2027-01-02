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
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// Installation (no installer framework; one UAC prompt per install, update or uninstall). The app runs as
    /// the installed copy - an exe anywhere else shows the installer window (InstallerForm) and installs, updates or
    /// opens the installed copy -, except a development run (--dev: the exe as it is, with a data folder of its own;
    /// DevRun) and the UI shots (--ui-shots: a hardware-free instance with temporary data; UiTest).
    ///
    /// * The exe is copied to Program Files (%ProgramFiles%\&lt;app name&gt;, a folder only administrators can change)
    /// or
    ///   to the folder the user chooses in the setup window, the language packs embedded in it are written next to it
    ///   (languages\*.json), the folder is recorded as InstallLocation in the HKCU Uninstall key (which lists the app
    ///   in Settings &gt; Apps and in the Control Panel; its UninstallString runs the installed exe with --uninstall),
    ///   and the app is started with Windows through the HKCU Run key plus a logon task (Task Scheduler fires it a
    ///   little earlier than the Run key, which is as early as a program without a service can start).
    /// * The data (settings, profiles, animations, log) lives in %LOCALAPPDATA%\&lt;app name&gt; (UserDataDir), so
    ///   installing, updating and uninstalling move nothing.
    /// * Which copy is running is decided from the registry: the exe that sits in InstallLocation is the installed
    ///   one.
    /// * Two halves: the files in Program Files (InstallFiles, UninstallFiles, RemoveOldCopies)
    ///   and the account's part - the Apps entry, the Run value, the logon task, the Start menu shortcut, the data
    ///   folder (InstallForUser, UninstallForUser). On a standard account the UAC prompt asks for an administrator's
    ///   password and the elevated copy runs as THAT administrator: its HKCU, %LOCALAPPDATA% and Start menu are the
    ///   administrator's. So an elevated copy of another account does the files alone, and the unelevated copy that
    ///   asked for it writes the account's part (Program.RunSilentInstall / RunUninstall).
    /// * One program, each account's own part: every Windows account that installs or updates
    ///   the copy is recorded beside the exe (AccountsFolderName), and the tasks are each account's (AccountTaskName: a
    ///   task's name with the account's SID after it) - Program Files and the root folder of Task Scheduler are the
    ///   machine's, the Apps entry, the Run value and the Start menu the account's. An uninstall removes the account's
    ///   part and its record, and the files only while no other account is known to use them - by its record, or by a
    ///   task of its own (LeaveCopy, TaskOwners; when that cannot be told, the files stay).
    /// * Why Program Files: with "Run with administrator rights" on, a Task Scheduler task starts the exe with the
    ///   highest privileges. An exe in a folder the user can write to would let any program running as the user
    ///   replace it and gain those rights without a prompt (CWE-732 / CWE-426). So a highest-privilege task is only
    ///   ever registered for the exe in Program Files\&lt;app name&gt; (MayRunElevatedTask). (The app loads no plug-ins,
    ///   the second way in that rule once had to guard.)
    /// </summary>
    public static class Installer
    {
        // The app's and the developer's names are written once, here: the tools' reports, the
        // autostart value, the About card and the installer window wrote them out themselves, and build\build.ps1 reads
        // AppName and DeveloperName from this file for the exe's file details. (The engine's data folder name,
        // AppStore.AppFolderName, cannot see this class: the loop self-test checks that it is AppName.)
        // The license gives no right to this name and to the icon (its section 7(e)): TRADEMARKS.md.
        public const string AppName = "RGB Manager for MSI Laptops";
        /// <summary>
        /// The app's name without spaces, for the names Windows keeps: the Apps entry's key, the
        /// command pipe, the single-instance mutex and the show / exit events. Never changed: a copy of another version
        /// finds the running one by them.
        /// </summary>
        public const string AppId = FileName;
        /// <summary>
        /// The version of this build: the exe's file version (build.ps1 reads it from here), the Apps entry and About
        /// show it, and an installed copy offers a build with a higher one as "Update to X" (AvailableUpdateVersion).
        /// </summary>
        public const string Version = "1.0.1";
        /// <summary>
        /// The day this exe was built - its file's time - as the About card and the installer window
        /// write it: dd.MM.yyyy; "" when it cannot be read.
        /// </summary>
        public static string BuildDate
        {
            get
            {
                try { return File.GetLastWriteTime(RgbAppContext.ExePath).ToString("dd.MM.yyyy", System.Globalization.CultureInfo.InvariantCulture); }
                catch { return ""; }
            }
        }
        /// <summary>
        /// The one who made the app and holds its copyright, as the app names them (About, the installer window, the
        /// publisher of the Apps entry, the exe's file details, the Linux package); the years of the
        /// released versions - a new one is added, the old ones stay.
        /// </summary>
        public const string DeveloperName = "Hüseyin Yamakoğlu";
        const string CopyrightYears = "2026, 2027";
        public const string Copyright = "Copyright © " + CopyrightYears + " " + DeveloperName;
        /// <summary>The license, in the line under the copyright; its whole text, the disclaimer of warranty in it, is behind the About card's "License".</summary>
        public static string Licensed { get { return L.T("Licensed under the GNU GPL 3.0"); } }
        /// <summary>The developer's GitHub account, its page, and the name on the About card's button that opens it.</summary>
        public const string DeveloperAccount = "huseyinymk", DeveloperNick = "Hüseyin [YMK]";
        public const string DeveloperUrl = "https://github.com/" + DeveloperAccount;
        /// <summary>The developer's own site: the page with their projects, and the server that knows where the links are now (Link).</summary>
        public const string Site = "https://yamakoglu.com/", SitePage = Site + "my-projects";
        /// <summary>The app's name in files, folders, the Linux packages and the terminal, and its initials: the short name of the same command.</summary>
        public const string FileName = "rgb-manager-for-msi-laptops", ShortName = "rmfml";
        const string ExeName = FileName + ".exe";
        const string UninstallKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + AppId;
        // The kinds of task the app registers - the logon task and the two launch tasks -, each once for every Windows
        // account: its name is the kind's below with the account's SID after it (AccountTaskName). The root folder of
        // Task Scheduler is the machine's: under the bare names one account's install would replace the other's logon
        // task, and its uninstall remove it.
        const string LogonTaskBase = AppName;
        const string ElevatedLaunchTaskBase = AppName + " (elevated launch)";
        const string NormalLaunchTaskBase = AppName + " (normal launch)";
        static readonly string[] TaskBases = { LogonTaskBase, ElevatedLaunchTaskBase, NormalLaunchTaskBase };

        // ------------------------------------------------------------------ locations

        /// <summary>Where an install puts the app (the installer window, --install-to without a folder of a script's own): Program Files, which only administrators can change.</summary>
        public static string DefaultInstallDir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), AppName); }
        }

        /// <summary>The folder an install request really means: nothing = Program Files\&lt;app name&gt;; anything else
        /// as given (scripts, tests). Throws for a text that is no path (TryNormalizeInstallDir does not).</summary>
        static string NormalizeInstallDir(string dir)
        {
            if (string.IsNullOrEmpty(dir)) return DefaultInstallDir;
            // GetFullPath says it of a path too long alone in modern .NET: the characters no folder's name can
            // have, and a colon anywhere but after the drive's letter, are looked for here
            if (dir.IndexOfAny(new[] { '"', '<', '>', '|', '?', '*' }) >= 0 || dir.IndexOf(':', Math.Min(2, dir.Length)) >= 0)
                throw new ArgumentException(L.T("a folder's name has none of the characters \" < > | ? * :"));
            return Path.GetFullPath(dir);
        }

        /// <summary>
        /// NormalizeInstallDir for a folder from the command line: false with the reason for a text
        /// that is no path ("C:\a|b", "C:\a:b", one too long). --install-to ran it bare, before any error handler of the
        /// process existed: a script's bad argument ended in Windows' crash report, with no log line and no message.
        /// The reason is the user's language, as every reason an install shows (the message puts it after "The app could
        /// not be installed:").
        /// </summary>
        public static bool TryNormalizeInstallDir(string dir, out string target, out string error)
        {
            target = null; error = null;
            try { target = NormalizeInstallDir(dir); return true; }
            catch (Exception ex) { error = L.F("\"{0}\" is not a folder: {1}", dir, L.Why(ex)); return false; }
        }

        /// <summary>
        /// The folder an update of a copy installed in dir goes to: the one it is in, which its user chose.
        /// </summary>
        internal static string UpdateTargetFor(string dir) { return string.IsNullOrEmpty(dir) ? DefaultInstallDir : dir; }

        /// <summary>
        /// Whether the app may be installed into the folder the user typed or chose in the setup window; target: that folder, or
        /// error: why not, in their language. A folder of its own with its whole path: not a drive itself, not Program Files or
        /// Windows' folder, and not the one the data is in - an uninstall can delete that one.
        /// </summary>
        public static bool MayInstallInto(string text, out string target, out string error)
        {
            target = null; error = null;
            string dir = (text ?? "").Trim().Trim('"').Trim();
            if (!Path.IsPathFullyQualified(dir)) { error = L.T("Write the whole path of the folder, with its drive."); return false; }
            if (!TryNormalizeInstallDir(dir, out target, out error)) return false;
            string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            bool taken = PathsEqual(target, Path.GetPathRoot(target)) || PathsEqual(target, windows) || IsInside(target, windows) || IsInside(target, UserDataDir) || PathsEqual(target, UserDataDir);
            foreach (Environment.SpecialFolder f in new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.UserProfile, Environment.SpecialFolder.DesktopDirectory })
                if (PathsEqual(target, Environment.GetFolderPath(f))) taken = true;
            if (taken) error = L.T("Choose a folder of its own for the app.");
            return !taken;
        }

        static bool IsInside(string path, string folder) { return Path.GetFullPath(path).StartsWith(Path.GetFullPath(folder).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase); }

        /// <summary>
        /// true for the one exe a highest-privilege task may start: rgb-manager-for-msi-laptops.exe in DefaultInstallDir, the folder the
        /// elevated installer makes in Program Files (its access list is Program Files': users read and run). Not any
        /// exe under Program Files: the exe the tasks start is the HKCU InstallLocation's, which every program of the
        /// user can rewrite: pointed at a folder under Program Files that users may write to (vendor folders with
        /// Users:Modify exist), "Update to X" installed there without a prompt, and the next elevated start registered
        /// prompt-free highest tasks for an exe the user could swap.
        /// </summary>
        public static bool MayRunElevatedTask(string exe)
        {
            return PathsEqual(exe, Path.Combine(DefaultInstallDir, ExeName));
        }

        /// <summary>The recorded install folder (registry InstallLocation), or the default when nothing is recorded.</summary>
        public static string InstallDir
        {
            get
            {
                string dir = ReadValue("InstallLocation");
                return string.IsNullOrEmpty(dir) ? DefaultInstallDir : dir;
            }
        }

        public static string InstalledExe { get { return Path.Combine(InstallDir, ExeName); } }

        /// <summary>true when this process runs the exe in dir (an uninstall of that folder cannot delete the exe, only move it away: RemoveRunningCopy).</summary>
        public static bool RunsFrom(string dir)
        {
            return !string.IsNullOrEmpty(dir) && PathsEqual(RgbAppContext.ExePath, Path.Combine(dir, ExeName));
        }

        /// <summary>The data folder: %LOCALAPPDATA%\&lt;app name&gt; (the AppStore default) - the same for every install, update and uninstall.</summary>
        public static string UserDataDir { get { return AppStore.DefaultDataDir; } }

        /// <summary>Version recorded for the installed copy (DisplayVersion), or null.</summary>
        public static string InstalledVersion { get { return ReadValue("DisplayVersion"); } }

        /// <summary>true when the registry records an installation AND the recorded exe exists.</summary>
        public static bool IsInstalled
        {
            get
            {
                try { return ReadValue("InstallLocation") != null && File.Exists(InstalledExe); }
                catch { return false; }
            }
        }

        /// <summary>true when the running process is the installed copy (its exe sits in the recorded install folder).</summary>
        public static bool RunningInstalled
        {
            get
            {
                if (ReadValue("InstallLocation") == null) return false;
                return PathsEqual(RgbAppContext.ExePath, InstalledExe);
            }
        }

        /// <summary>true when changing the installed copy in dir needs administrator rights this process does not have (the folder is not writable for it).</summary>
        public static bool NeedsElevationFor(string dir) { return !IsElevated && !FolderWritable(dir); }

        /// <summary>
        /// Starts exe with the arguments (each quoted) and this process's rights. False with the reason when the start
        /// failed. An install or uninstall that needs administrator rights is started this way too:
        /// the copy started here asks for them itself (RunElevatedAndWait), so it can write the account's part itself.
        /// </summary>
        public static bool StartProcess(string exe, string[] args, out string error)
        {
            error = null;
            try
            {
                var psi = new ProcessStartInfo(exe, CommandLine(args));
                psi.UseShellExecute = false;
                psi.WorkingDirectory = Path.GetDirectoryName(exe);
                Process.Start(psi);
                return true;
            }
            catch (Exception ex) { error = L.Why(ex); return false; }
        }

        /// <summary>
        /// Starts this exe again through the UAC prompt with the arguments and waits until it ends:
        /// its exit code says what is left for this copy (Program.RunSilentInstall / RunUninstall). False with the reason
        /// (the user's language: the uninstall shows it) when the prompt was declined (ERROR_CANCELLED) or the start failed.
        /// </summary>
        public static bool RunElevatedAndWait(string[] args, out int exitCode, out string error) { return RunAndWait(args, true, out exitCode, out error); }

        /// <summary>The same with this process's own rights: the setup window's runs, which ask for more themselves where they need them.</summary>
        public static bool RunAndWait(string[] args, out int exitCode, out string error) { return RunAndWait(args, false, out exitCode, out error); }

        static bool RunAndWait(string[] args, bool elevated, out int exitCode, out string error)
        {
            exitCode = -1; error = null;
            try
            {
                var psi = new ProcessStartInfo(RgbAppContext.ExePath, CommandLine(args));
                psi.UseShellExecute = elevated;
                if (elevated) psi.Verb = "runas";
                psi.WorkingDirectory = Path.GetDirectoryName(RgbAppContext.ExePath);
                using (Process p = Process.Start(psi))
                {
                    if (p == null) { error = L.T("the elevated copy did not start"); return false; }
                    p.WaitForExit();
                    exitCode = p.ExitCode;
                    return true;
                }
            }
            catch (Exception ex) { error = L.Why(ex); return false; }
        }

        /// <summary>The SID of the account this process runs as ("" when Windows does not say): an elevated copy compares it with its caller's (--for-user).</summary>
        public static string CurrentUserSid
        {
            get
            {
                try
                {
                    using (System.Security.Principal.WindowsIdentity id = System.Security.Principal.WindowsIdentity.GetCurrent())
                        return id.User != null ? id.User.Value : "";
                }
                catch { return ""; }
            }
        }

        /// <summary>
        /// false when the SID is another account's than this process's: the elevated copy of a
        /// standard account runs as the administrator whose password the UAC prompt took. An empty SID on either side
        /// counts as this account (what every elevated copy was until then).
        /// </summary>
        public static bool IsCurrentUser(string sid)
        {
            string me = CurrentUserSid;
            return string.IsNullOrEmpty(sid) || me.Length == 0 || string.Equals(sid, me, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>The arguments as one command line, each quoted (QuoteArgument); null entries are left out.</summary>
        public static string CommandLine(string[] args)
        {
            var sb = new System.Text.StringBuilder();
            if (args != null)
                foreach (string a in args)
                {
                    if (a == null) continue;
                    if (sb.Length > 0) sb.Append(' ');
                    sb.Append(QuoteArgument(a));
                }
            return sb.ToString();
        }

        /// <summary>
        /// One argument in quotes, the way the C runtime (and so a .NET Main) reads it back: backslashes are doubled
        /// where a quote follows them - the closing quote too. A folder "D:\Apps\" used to go out as
        /// "D:\Apps\" - the last backslash escaped the closing quote, and the new process got D:\Apps" plus the
        /// arguments after it run together.
        /// </summary>
        static string QuoteArgument(string a)
        {
            var sb = new System.Text.StringBuilder("\"");
            int slashes = 0;
            foreach (char c in a ?? "")
            {
                if (c == '\\') { slashes++; continue; }
                if (c == '"') { sb.Append('\\', slashes * 2 + 1).Append('"'); slashes = 0; continue; }
                sb.Append('\\', slashes).Append(c);
                slashes = 0;
            }
            sb.Append('\\', slashes * 2).Append('"');
            return sb.ToString();
        }

        /// <summary>The exe the autostart entries launch: the installed copy when there is one.</summary>
        public static string AutostartTarget { get { return IsInstalled ? InstalledExe : RgbAppContext.ExePath; } }

        /// <summary>This exe's version against the installed copy's: 1 = newer (or that version unknown), 0 = the same, -1 = older. Meaningful with IsInstalled.</summary>
        public static int CompareWithInstalled() { return CompareVersions(Version, InstalledVersion); }

        /// <summary>
        /// A version against an installed one, as CompareWithInstalled gives it: 1 = newer (or the
        /// installed one unknown or no version: it is offered), 0 = the same, -1 = older; 0 for a version of its own that is
        /// none. Major, minor and build alone (VersionOf3): "3.0.6" and "3.0.6.0" are one version - Version.CompareTo took the
        /// second for the newer by its revision. Static, without the registry: the loop self-test holds every case.
        /// </summary>
        static int CompareVersions(string mine, string installed)
        {
            Version m = VersionOf3(mine);
            if (m == null) return 0;
            Version theirs = VersionOf3(installed);
            if (theirs == null) return 1;   // unknown old version: offer
            int c = m.CompareTo(theirs);
            return c > 0 ? 1 : (c < 0 ? -1 : 0);
        }

        /// <summary>
        /// The version a build's file version names when it is newer than the running one's ("3.0.7"
        /// for "3.0.7.0" over "3.0.6"), else null - the same, an older one, none or no version. As AvailableUpdateVersion
        /// offers it ("Update to X"). Static: the loop self-test holds every case.
        /// </summary>
        internal static string NewerVersion(string running, string fileVersion)
        {
            Version mine = VersionOf3(running), theirs = VersionOf3(fileVersion);
            if (mine == null || theirs == null) return null;
            return theirs > mine ? theirs.ToString(3) : null;
        }

        /// <summary>A version text as its major, minor and build (a missing build is 0, a revision left out), or null for none.</summary>
        static Version VersionOf3(string text)
        {
            Version v;
            if (string.IsNullOrEmpty(text) || !System.Version.TryParse(text.Trim(), out v)) return null;
            return new Version(v.Major, v.Minor, Math.Max(0, v.Build));
        }

        // ------------------------------------------------------------------ update from the build folder

        /// <summary>What the installed copy came from (registry InstalledFrom): winget, a build of the source code, or a downloaded file (anything else).</summary>
        public const string FromWinget = "winget", FromBuild = "build";
        const string FromDownload = "download";
        /// <summary>The install run's "--from" (winget's installer switches name it); null: told by the exe that installs (FromOf).</summary>
        public static string InstallOrigin;
        public static string InstalledFrom { get { return ReadValue("InstalledFrom"); } }
        /// <summary>
        /// What the setup window says of an install where no copy is ("--first-install": its switches count, whatever entries a
        /// copy deleted by hand left): "--no-updates" (do not look for new versions), "--no-autostart" (do not start with
        /// Windows), "--desktop-shortcut", "--language tr" (the one chosen there: null = Windows').
        /// </summary>
        public static bool FirstInstall, LookForUpdatesOff, AutostartOff, WantsDesktopShortcut;
        public static string Language;
        /// <summary>An uninstall run's "--delete-data": the account's profiles, settings and everything else the app stored go too.</summary>
        public static bool DeleteDataToo;
        /// <summary>The switches of an uninstall run whose question was asked already (Dialogs.ConfirmUninstall).</summary>
        public static string[] UninstallSwitches(bool dataToo) { return dataToo ? new[] { "--uninstall", "--confirmed", "--delete-data" } : new[] { "--uninstall", "--confirmed" }; }
        static string FromOf(string exe) { return InstallOrigin == FromWinget ? FromWinget : IsBuild(exe) ? FromBuild : FromDownload; }

        /// <summary>A build: an exe in a checkout of the source code (the project file in a folder at most three above it); any other exe was downloaded.</summary>
        internal static bool IsBuild(string exe)
        {
            try
            {
                string d = Path.GetDirectoryName(exe);
                for (int i = 0; i < 3 && !string.IsNullOrEmpty(d); i++, d = Path.GetDirectoryName(d)) if (File.Exists(Path.Combine(d, "rgb-manager-for-msi-laptops.csproj"))) return true;
            }
            catch (Exception) { }
            return false;
        }

        /// <summary>The exe that installed or last updated the installed copy (registry UpdateSource), or null.</summary>
        public static string UpdateSourcePath { get { return ReadValue("UpdateSource"); } }

        /// <summary>
        /// Installed copy only: the version of the exe at UpdateSource when it is newer than the running one
        /// (its file version, stamped by the build script), else null. A file read: cheap on a local disk, but the source is
        /// where the installing exe was, and a network share that cannot be reached holds it until the network gives up (not
        /// measured) - the Settings page looks on a pool thread (SettingsPage.CheckForUpdate);
        /// Settings' "Update" button asks it once.
        /// </summary>
        public static string AvailableUpdateVersion()
        {
            try
            {
                if (!RunningInstalled) return null;
                string src = UpdateSourcePath;
                if (string.IsNullOrEmpty(src) || !File.Exists(src) || PathsEqual(src, RgbAppContext.ExePath)) return null;
                return NewerVersion(Version, FileVersionInfo.GetVersionInfo(src).FileVersion);
            }
            catch { return null; }
        }

        /// <summary>
        /// Starts the newer exe with --install-to for this install folder: it asks the running instance to leave,
        /// replaces the exe (data and registry entry kept), and starts the installed copy again.
        /// </summary>
        public static bool StartUpdateFrom(string src, out string error)
        {
            error = null;
            try
            {
                // the folder stays the one it is in; the newer exe asks for the rights that folder needs
                return StartProcess(src, new[] { "--install-to", UpdateTargetFor(InstallDir) }, out error);
            }
            catch (Exception ex) { error = L.Why(ex); return false; }
        }

        static string ReadValue(string name)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(UninstallKeyPath, false))
                {
                    if (k == null) return null;
                    string v = k.GetValue(name) as string;
                    return string.IsNullOrEmpty(v) ? null : v;
                }
            }
            catch { return null; }
        }

        /// <summary>true when the two paths name the same file or folder (full paths, case aside, a trailing backslash aside); false for an empty or invalid one.</summary>
        public static bool PathsEqual(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
            try { return string.Equals(Path.GetFullPath(a).TrimEnd('\\'), Path.GetFullPath(b).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        }

        /// <summary>true when a file can be created in the folder (the folder is created when missing).</summary>
        static bool FolderWritable(string dir)
        {
            try
            {
                Directory.CreateDirectory(dir);
                string probe = Path.Combine(dir, ".write-test-" + Guid.NewGuid().ToString("N"));
                File.WriteAllText(probe, "x");
                File.Delete(probe);
                return true;
            }
            catch { return false; }
        }

        // ------------------------------------------------------------------ install / update

        /// <summary>
        /// An update replaces the exe of the copy that was just asked to exit. Never written in place:
        /// the new exe goes into "rgb-manager-for-msi-laptops.exe.new" beside it first, written through to the disk, and then takes the old
        /// one's place in one step (File.Replace; the old one becomes "rgb-manager-for-msi-laptops.exe.old" and is deleted). A copy cut short -
        /// a power cut, the run ended at sign-out (it has no window, so Windows ends it without asking) - left a broken exe in
        /// Program Files, which the autostart entries and the start of the previous copy then ran. A first install moves the
        /// new file into place. What a run cut short left (DeleteExeLeftovers) is written over or deleted at the next install,
        /// and the uninstall takes it too. A replace that fails is tried again for up to 6 s: a
        /// file held for a moment - the copy that left, whose process ends a moment after it let its lock go, or a virus
        /// scanner reading the new file. The exe of a copy that still runs - one that showed no question and did not leave
        /// within 12 s (Program.WaitForInstanceLocks) - is not kept from the replace by this code: Windows lets an exe in use
        /// be renamed, though not written or deleted, so the replace may move it to ".old" under the copy (which runs on from
        /// it, and the ".old" stays for the next install or the uninstall), or fail after the 6 s, and the install says so -
        /// which of the two is not measured. The summary said a mapped image refuses the replace, while the end of this method
        /// counted on a replace that got past one.
        /// </summary>
        static void CopyExeWithRetry(string src, string exe)
        {
            string fresh = exe + NewExeSuffix, old = exe + OldExeSuffix;
            using (var input = new FileStream(src, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var output = new FileStream(fresh, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                input.CopyTo(output);
                output.Flush(true);   // on the disk before it takes the exe's place
            }
            try { if (File.Exists(old)) File.Delete(old); } catch { }   // an earlier run's: the replace below writes its own
            for (int attempt = 1; ; attempt++)               // 24 × 250 ms = 6 s (an attempt counter cannot wrap like TickCount)
            {
                try
                {
                    if (File.Exists(exe)) File.Replace(fresh, exe, old, true);
                    else File.Move(fresh, exe);
                    break;
                }
                catch (IOException) { if (attempt >= 24) throw; }
                catch (UnauthorizedAccessException) { if (attempt >= 24) throw; }
                Thread.Sleep(250);
            }
            try { if (File.Exists(old)) File.Delete(old); } catch { }   // still in use (the copy that left is closing, or one runs on from it): the next install or the uninstall takes it
        }

        /// <summary>The files CopyExeWithRetry writes beside the exe on the way: the new exe before it takes the place, the old one after.</summary>
        internal const string NewExeSuffix = ".new";
        const string OldExeSuffix = ".old";
        /// <summary>...and the folder beside it that a download lies in while the app has administrator rights (Updates.DownloadFolder).</summary>
        internal const string UpdateFolder = "update";

        /// <summary>Deletes what a replace of the exe in dir left beside it (CopyExeWithRetry: a run cut short, an old image still mapped) - ours, by its names alone.</summary>
        static void DeleteExeLeftovers(string dir)
        {
            foreach (string suffix in new[] { NewExeSuffix, OldExeSuffix })
            {
                try { string f = Path.Combine(dir, ExeName + suffix); if (File.Exists(f)) DeleteFileWithRetry(f); } catch { }
            }
            string update = Path.Combine(dir, UpdateFolder), file = Path.Combine(update, Updates.WindowsFile);
            try { if (File.Exists(file)) { File.Delete(file); Directory.Delete(update); } } catch { }
        }

        /// <summary>
        /// Installs (or updates) the running exe into targetDir - Program Files as a rule, so the caller is elevated
        /// then (NeedsElevationFor): the files (InstallFiles), then the account's part (InstallForUser), then the
        /// files of a copy in another folder once everything points at the new one (RemoveOldCopies).
        /// One process does it all when it is the account's own: an unelevated one for a folder it may write to, or the
        /// elevated copy of an administrator's account. The elevated copy of ANOTHER account - a
        /// standard account's UAC prompt takes an administrator's password - does the files and the old copies alone
        /// and leaves InstallForUser to the copy that asked (Program.RunSilentInstall). Returns false with a reason; a
        /// partial problem (an entry refused) returns true with the reason in error.
        /// </summary>
        public static bool Install(string targetDir, out string error)
        {
            error = null;
            try
            {
                targetDir = NormalizeInstallDir(targetDir);
                List<string> old = OldCopyDirs(targetDir);   // read before InstallForUser records the new folder
                string filesError;
                if (!InstallFiles(targetDir, CurrentUserSid, out filesError)) { error = filesError; return false; }
                if (!InstallForUser(targetDir, out error)) return false;
                if (filesError != null) error = (error == null ? "installed" : error) + "; " + filesError;
                RemoveOldCopies(targetDir, old, CurrentUserSid);
                return true;
            }
            catch (Exception ex) { error = L.Why(ex); return false; }
        }

        /// <summary>
        /// The folder of the copy an install into targetDir replaces (the recorded one's), read before any entry
        /// changes; none when there is no other copy. Never targetDir itself.
        /// </summary>
        public static List<string> OldCopyDirs(string targetDir)
        {
            var dirs = new List<string>();
            string recorded = ReadValue("InstallLocation");
            if (!string.IsNullOrEmpty(recorded) && !PathsEqual(recorded, targetDir)) dirs.Add(recorded);
            return dirs;
        }

        /// <summary>
        /// The files of an install: the running exe into targetDir (a normalized folder) and the
        /// libraries and language packs embedded in it next to it, with the command for the terminal (InstalledParts) - and the record of the account the install
        /// is for (sid: this process's own, or the caller's that another account's elevated copy works for) beside them
        /// (RecordAccount). Nothing of the account's (registry, data, Start menu). False with the reason; the language
        /// packs' or the record's failure alone is true with the reason in error (the install still counts). The reason
        /// of a failure is in the user's language (the install run shows it); a partial one is never shown - English,
        /// for the log.
        /// </summary>
        public static bool InstallFiles(string targetDir, string sid, out string error)
        {
            error = null;
            try
            {
                if (!FolderWritable(targetDir))
                {
                    error = IsElevated ? L.F("the folder is not writable: {0}", targetDir) : L.F("the folder is not writable: {0} (administrator rights are needed)", targetDir);
                    return false;
                }
                string exe = Path.Combine(targetDir, ExeName);
                string src = RgbAppContext.ExePath;
                InstalledParts.Write(targetDir);   // before the exe: the new one finds its libraries from its first start
                if (!PathsEqual(src, exe)) CopyExeWithRetry(src, exe);
                error = ExtractLanguages(targetDir);
                string recorded = RecordAccount(targetDir, sid);
                if (recorded != null) error = error == null ? recorded : error + "; " + recorded;
                return true;
            }
            catch (Exception ex) { error = L.Why(ex); return false; }
        }

        /// <summary>
        /// The account's part of an install into targetDir (the exe is there already: InstallFiles). The data lives in
        /// the user folder (UserDataDir). Writes the Apps entry with InstallLocation, the autostart entries (Run key +
        /// logon task, at the highest level in RunAsAdmin mode when this process may register one), the elevated launch
        /// task of RunAsAdmin mode (when elevated - the launch tasks are made afresh: their paths were the old copy's)
        /// and the Start menu shortcut. An unelevated caller in RunAsAdmin mode registers the logon task at the user's
        /// level; the first elevated start raises it (RgbAppContext.SyncAutostartMode). False with a reason (shown: the
        /// user's language, or the system's text); a partial problem (an entry refused) returns true with the reason in
        /// error (logged only: English).
        /// </summary>
        public static bool InstallForUser(string targetDir, out string error)
        {
            error = null;
            try
            {
                string exe = Path.Combine(targetDir, ExeName);
                string src = RgbAppContext.ExePath;
                string oldDir = ReadValue("InstallLocation");   // the copy being updated
                // an update keeps the user's autostart choice (every update used to switch it back on): it is read
                // before the old entries go. A first installation starts with Windows, unless the setup's switch says
                // no.
                bool update = !FirstInstall && !string.IsNullOrEmpty(oldDir);
                bool autostart = update ? RgbAppContext.GetAutostart() || LogonTaskExists() : !AutostartOff;

                Directory.CreateDirectory(UserDataDir);
                try
                {
                    var store = new AppStore();
                    RunAsAdminMode = store.Settings.RunAsAdmin;   // the settings decide the shape of the entries below
                    // a first installation is set up on the app's first screens, also where an earlier one left its data; and
                    // the setup's switch for new versions says what the settings start with
                    if (!update) { store.Settings.SetupDone = false; store.Settings.LookForUpdates = !LookForUpdatesOff; if (Language != null) store.Settings.Language = Language; store.SaveSettings(); }
                }
                catch { }

                long size = 0;
                try { size = new FileInfo(exe).Length; foreach (string f in InstalledParts.Ours(targetDir)) size += new FileInfo(f).Length; } catch { }   // with the libraries beside it
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(UninstallKeyPath))
                {
                    if (k == null) throw new InvalidOperationException(L.T("the registry key could not be created"));
                    k.SetValue("DisplayName", AppName);
                    k.SetValue("DisplayVersion", Version);
                    k.SetValue("Publisher", DeveloperName);
                    k.SetValue("InstallLocation", targetDir);
                    k.SetValue("DisplayIcon", exe);
                    k.SetValue("UninstallString", "\"" + exe + "\" --uninstall");
                    k.SetValue("QuietUninstallString", "\"" + exe + "\" --uninstall --quiet");
                    k.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture));
                    if (!PathsEqual(src, exe)) k.SetValue("UpdateSource", src);   // where the next build will appear: the installed copy watches this exe
                    if (!PathsEqual(src, exe)) k.SetValue("InstalledFrom", FromOf(src));   // how a newer version reaches it (Updates)
                    k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                    k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                    k.SetValue("EstimatedSize", (int)Math.Max(1, size / 1024), RegistryValueKind.DWord);
                }
                // theirs was the old copy's path; the elevated one is made again below or by the elevated instance
                DeleteLaunchTasks();
                if (autostart)
                {
                    // the Run entry in both modes: it is what Task Manager's "Startup apps" page lists and switches
                    if (!RgbAppContext.SetAutostart(true)) error = "installed, but the autostart entry could not be written";
                    // the highest level needs an elevated process: an unelevated one (the account's half of a standard
                    // account's install) registers the user's level, and the first elevated start raises it
                    if (RgbAppContext.AutostartApproved() && !CreateLogonTask(exe, RunAsAdminMode && IsElevated)) error = (error == null ? "installed" : error) + "; the logon task could not be created (the Run entry still starts the app)";
                }
                else ApplyAutostart(false, RunAsAdminMode);
                if (RunAsAdminMode && IsElevated && !CreateLaunchTask(true)) error = (error == null ? "installed" : error) + "; the elevated launch task could not be created (the next start asks for permission)";
                if (!InstalledParts.SetPath(targetDir, oldDir)) error = (error == null ? "installed" : error) + "; the command for the terminal could not be added to the PATH";
                if ((WantsDesktopShortcut && !update) || File.Exists(DesktopShortcutPath)) CreateShortcut(DesktopShortcutPath, exe);   // (one that is there follows the exe to its folder)
                if (!CreateShortcut(StartMenuShortcutPath, exe)) error = (error == null ? "installed" : error) + "; the Start menu shortcut could not be created";
                return true;
            }
            catch (Exception ex) { error = L.Why(ex); return false; }
        }

        /// <summary>
        /// Removes the old copies' files (OldCopyDirs, read before the install) - never targetDir, never
        /// what is not ours (RemoveOldCopy). The account sid leaves each: a copy another account is
        /// known to use - its record, its task - keeps its files, and so does one where that cannot be told (LeaveCopy).
        /// </summary>
        public static void RemoveOldCopies(string targetDir, IEnumerable<string> dirs, string sid)
        {
            if (dirs == null) return;
            List<string> owners = null;
            foreach (string d in dirs)
            {
                if (string.IsNullOrEmpty(d) || PathsEqual(d, targetDir)) continue;
                if (owners == null) owners = TaskOwners();   // (asked once, and only when there is an old copy)
                RemoveOldCopy(d, sid, owners);
            }
        }

        /// <summary>
        /// Writes the language packs embedded in this exe (build.ps1: languages\*.json) into &lt;dir&gt;\languages - the
        /// editable copies a translator starts from. Null, or what went wrong (the install still counts).
        /// </summary>
        static string ExtractLanguages(string dir)
        {
            try
            {
                string langDir = Path.Combine(dir, L.FolderName);
                Directory.CreateDirectory(langDir);
                Assembly asm = Assembly.GetExecutingAssembly();
                string prefix = L.ResourcePrefix;   // the one spelling, the reader's
                foreach (string res in asm.GetManifestResourceNames())
                {
                    if (!res.StartsWith(prefix, StringComparison.Ordinal)) continue;
                    string file = Path.Combine(langDir, res.Substring(prefix.Length));
                    using (Stream s = asm.GetManifestResourceStream(res))
                    using (FileStream f = new FileStream(file, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        if (s != null) s.CopyTo(f);
                    }
                }
                return null;
            }
            catch (Exception ex) { return "the language packs could not be written (" + ex.Message + ")"; }
        }

        /// <summary>
        /// Removes the copy an installation replaces: its exe (retried while the old image is still mapped), its
        /// language packs, and the folder itself when nothing else is in it - never anything that is not ours. Failures
        /// are swallowed: a leftover file is a nuisance, not a broken installation. No data folder: a "data" folder
        /// with a settings file there is another program's. The account sid leaves the copy first: while another
        /// account is known to use it - or that cannot be told - nothing but the account's record goes (LeaveCopy;
        /// taskOwners: TaskOwners).
        /// </summary>
        static void RemoveOldCopy(string dir, string sid, IList<string> taskOwners)
        {
            try
            {
                if (LeaveCopy(dir, sid, taskOwners)) return;
                string exe = Path.Combine(dir, ExeName);
                if (File.Exists(exe)) DeleteFileWithRetry(exe);
                DeleteExeLeftovers(dir);
                DeleteOurLanguages(dir);
                InstalledParts.Delete(dir);
                if (Directory.Exists(dir) && Directory.GetFileSystemEntries(dir).Length == 0) Directory.Delete(dir);
            }
            catch { }
        }

        /// <summary>The file names ExtractLanguages writes next to the exe: the language packs embedded in it ("tr.json" …).</summary>
        static List<string> OurLanguageFiles()
        {
            var files = new List<string>();
            string prefix = L.ResourcePrefix;
            try
            {
                foreach (string res in Assembly.GetExecutingAssembly().GetManifestResourceNames())
                    if (res.StartsWith(prefix, StringComparison.Ordinal) && res.Length > prefix.Length) files.Add(res.Substring(prefix.Length));
            }
            catch { }
            return files;
        }

        /// <summary>
        /// Removes the language packs this app writes (OurLanguageFiles) from dir\languages, and the folder when that
        /// leaves it empty - never a file that is not one of ours. The folder went with
        /// everything in it: a folder --install-to shared with another program lost that program's "languages".
        /// </summary>
        static void DeleteOurLanguages(string dir)
        {
            if (string.IsNullOrEmpty(dir)) return;
            string lang = Path.Combine(dir, L.FolderName);
            if (!Directory.Exists(lang)) return;
            foreach (string file in OurLanguageFiles())
            {
                try { string f = Path.Combine(lang, file); if (File.Exists(f)) DeleteFileWithRetry(f); } catch { }
            }
            try { if (Directory.GetFileSystemEntries(lang).Length == 0) Directory.Delete(lang); } catch { }
        }

        static void DeleteFileWithRetry(string path)
        {
            for (int attempt = 1; ; attempt++)               // 24 × 250 ms = 6 s, like CopyExeWithRetry
            {
                try { File.Delete(path); return; }
                catch (IOException) { if (attempt >= 24) throw; }
                catch (UnauthorizedAccessException) { if (attempt >= 24) throw; }
                Thread.Sleep(250);
            }
        }

        static void DeleteTreeWithRetry(string dir)
        {
            for (int attempt = 1; ; attempt++)
            {
                try { if (Directory.Exists(dir)) Directory.Delete(dir, true); return; }
                catch (IOException) { if (attempt >= 24) throw; }
                catch (UnauthorizedAccessException) { if (attempt >= 24) throw; }
                Thread.Sleep(250);
            }
        }

        /// <summary>
        /// Removes the installed copy: the account's part (UninstallForUser), then its files (UninstallFiles). The data
        /// folder stays. A copy in Program Files needs an elevated caller (NeedsElevationFor); the
        /// elevated copy of another account removes the files alone and leaves UninstallForUser to the copy that asked
        /// (Program.RunUninstall). When the running process IS the installed copy the exe cannot be deleted yet: the
        /// caller calls RemoveRunningCopy right before exiting, with the folder it read before this (InstallDir falls
        /// back to the default folder once the Apps entry is gone) - unless kept: the files stay
        /// for another account that uses the copy.
        /// </summary>
        public static bool Uninstall(out bool kept, out string error)
        {
            string dir = InstallDir;
            bool running = RunningInstalled;
            bool ok = UninstallForUser(out error);
            string filesError;
            if (!UninstallFiles(dir, running, CurrentUserSid, out kept, out filesError)) { ok = false; error = error == null ? filesError : error + "; " + filesError; }
            return ok;
        }

        /// <summary>
        /// The account's part of an uninstall: the autostart entries (Run value, logon task), the launch tasks, the
        /// Start menu shortcut and the Apps entry. The tasks are this account's - another account's stay. False with
        /// the reason when the Apps entry could not be removed.
        /// </summary>
        public static bool UninstallForUser(out string error)
        {
            error = null;
            bool ok = true;
            try { RgbAppContext.SetAutostart(false); } catch { }
            // and Task Manager's switch of that entry (StartupApproved): a switch the user had turned off
            // stayed when the entry went, and the next first install's autostart entry stood switched off - against the
            // installer window's "starts with Windows" (the logon task asks the same switch: AutostartApproved)
            RgbAppContext.ApproveAutostart();
            DeleteLogonTask();
            DeleteLaunchTasks();
            DeleteShortcuts();
            DeleteTemporaryParts();
            InstalledParts.SetPath(null, InstallDir);   // (the folder is read from the Apps entry: before that goes)
            try { Registry.CurrentUser.DeleteSubKeyTree(UninstallKeyPath, false); }
            catch (Exception ex) { error = L.Why(ex); ok = false; }
            return ok;
        }

        /// <summary>
        /// The files of an uninstall of the copy in dir: its language packs and - unless this process runs that exe
        /// (running: RemoveRunningCopy takes it away right before the exit) - the exe, and the folder when that left it
        /// empty; never anything that is not ours. No data folder: no copy keeps its data next to its exe - a "data"
        /// folder there is another program's, in a folder --install-to shares. sid: the account that leaves the copy -
        /// this process's, or the caller's that another account's elevated copy works for. Its record goes first; kept:
        /// the files stay, because another account is known to use the copy or that cannot be told (LeaveCopy, with the
        /// accounts of the tasks there are: TaskOwners) - the caller then leaves the running copy where it is. The
        /// leaving account's own tasks never count (FilesStay skips its SID), whether its part is done already (its own
        /// uninstall: Uninstall) or comes after this (another account's elevated copy does the files first:
        /// Program.UninstallFilesForAnotherAccount).
        /// </summary>
        public static bool UninstallFiles(string dir, bool running, string sid, out bool kept, out string error)
        {
            return RemoveFiles(dir, running, sid, TaskOwners(), out kept, out error);
        }

        /// <summary>UninstallFiles with the tasks' accounts given (taskOwners: TaskOwners) - the loop self-test tries it with its own, Task Scheduler not asked.</summary>
        static bool RemoveFiles(string dir, bool running, string sid, IList<string> taskOwners, out bool kept, out string error)
        {
            error = null;
            kept = LeaveCopy(dir, sid, taskOwners);
            if (kept) return true;
            try { DeleteOurLanguages(dir); } catch { }   // our packs only, as RemoveOldCopy
            try { InstalledParts.Delete(dir); } catch { }
            DeleteExeLeftovers(dir);   // before the exe: the folder of a running copy goes only when it is empty (RemoveRunningCopy)
            if (running) return true;
            try
            {
                string exe = Path.Combine(dir, ExeName);
                // retried, as RemoveOldCopy retries it: the copy just asked to leave may keep its image
                // mapped for a moment after its lock is free (StopRunningInstance waits for the lock, not for the process)
                if (File.Exists(exe)) DeleteFileWithRetry(exe);
                DeleteIfEmpty(dir);
                return true;
            }
            catch (Exception ex) { error = L.Why(ex); return false; }
        }

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool MoveFileEx(string from, string to, int flags);
        const int MOVEFILE_DELAY_UNTIL_REBOOT = 4;

        /// <summary>
        /// Takes the copy in dir away while a process runs its exe: our language packs and libraries, the exe and the folder, when that left it
        /// empty - never anything that is not ours. A running exe cannot be deleted, but it can be moved within its drive: it
        /// goes to the temporary folder under a name of its own and Windows deletes it there at its next start (which takes
        /// administrator rights; without them it waits for Windows' own clean-up). Where it cannot be moved there it keeps
        /// its folder under such a name, and both go at the next start - never the exe by its own name, which an
        /// install made before that start would have written again. Until then a hidden command
        /// window (cmd with ping as its clock) waited for the process to end and deleted the files: the one thing in this app that
        /// looks like what malware does, and that virus scanners' heuristics look for.
        /// </summary>
        public static void RemoveRunningCopy(string dir) { MoveRunningCopy(dir, Path.GetTempPath()); }

        /// <summary>RemoveRunningCopy with the temporary folder given - the loop self-test tries it with its own.</summary>
        static void MoveRunningCopy(string dir, string temp)
        {
            try
            {
                if (string.IsNullOrEmpty(dir)) return;
                DeleteOurLanguages(dir);   // (UninstallFiles has done this: the line is for what was locked then)
                InstalledParts.Delete(dir);
                foreach (string part in InstalledParts.Ours(dir)) MoveAside(part, dir, temp);   // the libraries this process has open
                InstalledParts.DeleteEmptyFolders(dir);
                string exe = Path.Combine(dir, ExeName);
                if (File.Exists(exe)) MoveAside(exe, dir, temp);
                DeleteIfEmpty(dir);
            }
            catch { }
        }

        /// <summary>
        /// The copy's folder goes when nothing is left in it. Windows deletes no folder that a
        /// process has as its current one, and this process may (StartInstalled starts the app in it), and the copy that just
        /// left for a moment longer: it steps out of it first, and tries for two seconds. One that cannot go now goes at
        /// Windows' next start - if it is empty then, and with administrator rights.
        /// </summary>
        static void DeleteIfEmpty(string dir)
        {
            if (!Directory.Exists(dir)) return;
            try { Environment.CurrentDirectory = Path.GetTempPath(); } catch { }
            for (int attempt = 1; attempt <= 8 && Directory.GetFileSystemEntries(dir).Length == 0; attempt++)
            {
                try { Directory.Delete(dir); return; }
                catch (IOException) { System.Threading.Thread.Sleep(250); }
            }
            MoveFileEx(dir, null, MOVEFILE_DELAY_UNTIL_REBOOT);
        }

        /// <summary>A file in use, out of its place under a name of its own - into temp, else into dir - until Windows' next start deletes it.</summary>
        static void MoveAside(string file, string dir, string temp)
        {
            string name = Path.GetFileNameWithoutExtension(file) + "-" + Guid.NewGuid().ToString("N").Substring(0, 12) + ".old";
            string there = Path.Combine(temp, name);
            if (!MoveFileEx(file, there, 0)) { there = Path.Combine(dir, name); MoveFileEx(file, there, 0); }
            MoveFileEx(there, null, MOVEFILE_DELAY_UNTIL_REBOOT);
        }

        /// <summary>Starts the installed copy (e.g. with "--wait" so it waits for this instance to leave).</summary>
        public static bool StartInstalled(string args)
        {
            try
            {
                var psi = new ProcessStartInfo(InstalledExe, args ?? "");
                psi.UseShellExecute = false;
                psi.WorkingDirectory = InstallDir;
                Process.Start(psi);
                return true;
            }
            catch { return false; }
        }

        // ------------------------------------------------------------------ logon task (earliest start without a service)

        /// <summary>
        /// Set at start-up from Settings.RunAsAdmin: the logon task is then registered with the highest run level
        /// (which needs this process to be elevated). The Run key entry is written in both modes - Task Manager's
        /// "Startup apps" page lists the app by it - and in this one its unelevated --tray launch hands over to the
        /// elevated launch task (see ApplyAutostart).
        /// </summary>
        public static bool RunAsAdminMode;

        /// <summary>
        /// true when this process runs with administrator rights. Asked once: a process never changes its rights,
        /// and the pages ask for every row they build (each question used to open a token handle and leave it to
        /// the finalizer).
        /// </summary>
        public static bool IsElevated
        {
            get
            {
                int e = _elevated;
                if (e < 0)
                {
                    bool admin = false;
                    try
                    {
                        using (System.Security.Principal.WindowsIdentity id = System.Security.Principal.WindowsIdentity.GetCurrent())
                            admin = new System.Security.Principal.WindowsPrincipal(id).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
                    }
                    catch { admin = false; }
                    e = admin ? 1 : 0;
                    _elevated = e;
                }
                return e == 1;
            }
        }
        static volatile int _elevated = -1;

        /// <summary>
        /// The user switched "Start with Windows" in the app: the very switch of Task Manager's "Startup apps" page.
        /// The Run entry, which that page lists, comes with the
        /// installation and goes with it; on and off only turn its switch, and the entries follow it
        /// (RefreshAutostartEntries). The Run entry exists in RunAsAdmin mode too: its unelevated --tray launch
        /// hands over to the elevated launch task without a prompt (Program.Main), and the second of the two autostart
        /// launches finds the first one running and leaves. Returns false when something could not be written.
        /// </summary>
        public static bool ApplyAutostart(bool on, bool runAsAdmin)
        {
            if (on) RgbAppContext.ApproveAutostart();
            else if (!RgbAppContext.DisapproveAutostart()) return false;   // (the switch first: the entry is never there without it)
            return RefreshAutostartEntries(runAsAdmin);
        }

        /// <summary>
        /// Writes the autostart entries for the mode (Run entry + logon task) without touching Task Manager's switch - the
        /// start-up sync and the "Run with administrator rights" change. Switched off there, the logon task goes; one
        /// this process may not delete (an elevated installer's - see Register) asks that switch when it starts
        /// the app (Program.Main). The logon task at the highest
        /// level only from an elevated process, which alone may register one; an unelevated one registers it at the user's
        /// level and the first elevated start raises it (RgbAppContext.SyncAutostartMode) - InstallForUser's rule. Settings'
        /// "Start with Windows" switched on in administrator mode without the rights (the prompt declined: "Later") asked for
        /// the highest level, was refused, and said "could not be written" while the switch stayed on.
        /// </summary>
        public static bool RefreshAutostartEntries(bool runAsAdmin)
        {
            bool ok = RgbAppContext.SetAutostart(true);
            if (!RgbAppContext.AutostartApproved()) DeleteLogonTask();
            else if (!CreateLogonTask(AutostartTarget, runAsAdmin && IsElevated)) ok = false;
            return ok;
        }

        /// <summary>true when the app starts with Windows: an entry exists (the Run value, or the logon task of an older RunAsAdmin installation) and Task Manager's switch for it is not off.</summary>
        public static bool AutostartOn(bool runAsAdmin)
        {
            if (!RgbAppContext.GetAutostart() && !(runAsAdmin && LogonTaskExists())) return false;
            return RgbAppContext.AutostartApproved();
        }

        /// <summary>
        /// The Task Scheduler priority of the logon task and the launch tasks: 5, a normal
        /// process in Task Scheduler's table (4-6 are for interactive programs, 7-10 for background tasks). They had none set,
        /// so the default 7, a background task's - the installed copy started so was measured with a low
        /// I/O and memory priority beside its "High" priority class, which the app's own ApplyProcessPriority does not change;
        /// in administrator mode every start goes through a task. A task takes it when it is registered again: the logon task
        /// at every start that keeps the autostart entries (RgbAppContext.SyncAutostartMode - in administrator mode an
        /// elevated one) and at an install, the elevated launch task at every elevated start in administrator mode and at an
        /// install, the normal-level one before each of its runs.
        /// </summary>
        const int TaskPriority = 5;

        /// <summary>
        /// Registers a Task Scheduler logon task for the current user through the Schedule.Service COM API (late bound,
        /// no interop assembly). Task Scheduler starts it as soon as the session begins — before the shell processes
        /// the Run key. schtasks.exe refuses an ONLOGON trigger without elevation ("access denied", verified); the COM
        /// API accepts a task for the user's own logon. The highest run level (highest: RunAsAdmin mode) needs an
        /// elevated process AND the exe in Program Files\&lt;app name&gt; - see MayRunElevatedTask. Under this
        /// account's own name (Register). One that is there and may not be replaced, but starts this exe just so, is no
        /// failure: it was one at every start.
        /// </summary>
        static bool CreateLogonTask(string exe, bool highest)
        {
            // the highest run level only for the exe a standard user cannot replace (MayRunElevatedTask); any other
            // exe's task runs with the user's rights and the app starts unelevated at logon (RunAsAdmin mode degrades
            // to a prompt per manual start instead of handing full rights to a file anyone could swap)
            if (highest && !MayRunElevatedTask(exe)) highest = false;
            try
            {
                object svc = Scheduler();
                object def = Call(svc, "NewTask", new object[] { 0 });
                Set(Get(def, "RegistrationInfo"), "Description", "Starts " + AppName + " in the tray right after logon (earlier than the Run entry).");
                object trigger = Call(Get(def, "Triggers"), "Create", new object[] { 9 });       // TASK_TRIGGER_LOGON
                Set(trigger, "UserId", Environment.UserDomainName + "\\" + Environment.UserName);
                object action = Call(Get(def, "Actions"), "Create", new object[] { 0 });         // TASK_ACTION_EXEC
                Set(action, "Path", exe);
                Set(action, "Arguments", "--tray");
                Set(action, "WorkingDirectory", Path.GetDirectoryName(exe));
                object settings = Get(def, "Settings");
                Set(settings, "DisallowStartIfOnBatteries", false);
                Set(settings, "StopIfGoingOnBatteries", false);
                Set(settings, "ExecutionTimeLimit", "PT0S");                                      // never stop it
                Set(settings, "StartWhenAvailable", true);
                Set(settings, "Priority", TaskPriority);                                          // an interactive program's, not a background task's
                Set(Get(def, "Principal"), "RunLevel", highest ? 1 : 0);                           // TASK_RUNLEVEL_HIGHEST / TASK_RUNLEVEL_LUA
                try { return Register(Root(svc), LogonTaskBase, def, highest); }
                catch { return IsLogonTask(TaskOfKind(Root(svc), LogonTaskBase), exe, highest); }
            }
            catch { return false; }
        }

        /// <summary>The task starts this exe at logon as CreateLogonTask would make it.</summary>
        static bool IsLogonTask(object task, string exe, bool highest)
        {
            if (task == null || !(bool)Get(task, "Enabled")) return false;
            object def = Get(task, "Definition"), action = Item(Get(def, "Actions"), 1);
            return PathsEqual(Get(action, "Path") as string, exe) && Get(action, "Arguments") as string == "--tray"
                && Convert.ToInt32(Get(Get(def, "Principal"), "RunLevel"), System.Globalization.CultureInfo.InvariantCulture) == (highest ? 1 : 0);
        }

        /// <summary>Removes this account's logon task (DeleteMine).</summary>
        static void DeleteLogonTask() { DeleteMine(new[] { LogonTaskBase }); }

        /// <summary>true when this account's logon task is registered (Settings shows it; TaskOfKind).</summary>
        public static bool LogonTaskExists()
        {
            try { return LogonTaskExists(Root(Scheduler())); }
            catch { return false; }
        }

        /// <summary>LogonTaskExists in the folder given: Task Scheduler's root folder, or the loop self-test's stand-in for it.</summary>
        static bool LogonTaskExists(object folder) { return TaskOfKind(folder, LogonTaskBase) != null; }

        // ------------------------------------------------------------------ launch tasks (a rights change without a prompt)

        /// <summary>
        /// The first argument of every launch task, fixed in its action (LaunchTaskArguments): a copy that finds
        /// it first was started by a launch task - by whatever program ran the task, with whatever that program put into
        /// its "$(ArgN)" - and reads only the switches the tasks exist for (Program.StartArgs). The elevated task starts
        /// its copy with full rights and no prompt; a copy it started read any switch until then. A task registered before
        /// (no marker) is made again at the next elevated start in "Run with administrator rights" mode (SyncAutostartMode)
        /// and at an install that runs elevated.
        /// </summary>
        public const string LaunchTaskMarker = "--launch-task";

        /// <summary>A launch task's action arguments: LaunchTaskMarker, then the LaunchTaskMaxArgs "$(ArgN)" in quotes (Run fills them; the unused ones arrive empty).</summary>
        static string LaunchTaskArguments
        {
            get
            {
                var sb = new System.Text.StringBuilder(LaunchTaskMarker);
                for (int i = 0; i < LaunchTaskMaxArgs; i++) sb.Append(" \"$(Arg").Append(i).Append(")\"");
                return sb.ToString();
            }
        }

        /// <summary>How many arguments a launch task passes on: its action's "$(Arg0)" .. "$(Arg3)" (CreateLaunchTask), all of them given to every Run (RunLaunchTask). A caller with more cannot go through it.</summary>
        public const int LaunchTaskMaxArgs = 4;

        /// <summary>
        /// Registers an on-demand task (no trigger) that starts the exe with the highest privileges (highest = true)
        /// or with the user's normal rights, passing up to LaunchTaskMaxArgs arguments given to Run(). A highest-level task can
        /// only be registered by an elevated process — that is the one UAC prompt "Run with administrator rights"
        /// costs; every later launch goes through RunLaunchTask without a prompt (Task Scheduler starts it with the
        /// elevated token). The normal-level task is the way back: an elevated process cannot start an unelevated
        /// child by itself (the child inherits the elevation). Under this account's own name (Register).
        /// </summary>
        public static bool CreateLaunchTask(bool highest)
        {
            try
            {
                string exe = AutostartTarget;
                // never a highest-privilege task for an exe the user can replace (see the class summary);
                // one registered before for such an exe goes, else the next start without rights still ran it elevated
                if (highest && !MayRunElevatedTask(exe)) { DeleteMine(new[] { ElevatedLaunchTaskBase }); return false; }
                object svc = Scheduler();
                object def = Call(svc, "NewTask", new object[] { 0 });
                Set(Get(def, "RegistrationInfo"), "Description", "Starts " + AppName + (highest ? " with administrator rights" : " with normal rights") + " when the app asks for it (no trigger).");
                object action = Call(Get(def, "Actions"), "Create", new object[] { 0 });         // TASK_ACTION_EXEC
                Set(action, "Path", exe);
                Set(action, "Arguments", LaunchTaskArguments);   // the marker, then what Run() fills (unused ones arrive as empty strings)
                Set(action, "WorkingDirectory", Path.GetDirectoryName(exe));
                object settings = Get(def, "Settings");
                Set(settings, "DisallowStartIfOnBatteries", false);
                Set(settings, "StopIfGoingOnBatteries", false);
                Set(settings, "ExecutionTimeLimit", "PT0S");
                Set(settings, "AllowDemandStart", true);
                Set(settings, "MultipleInstances", 0);                                            // TASK_INSTANCES_PARALLEL: a lingering "running" entry never blocks a start
                Set(settings, "Priority", TaskPriority);                                          // as the logon task's
                Set(Get(def, "Principal"), "RunLevel", highest ? 1 : 0);                           // TASK_RUNLEVEL_HIGHEST / TASK_RUNLEVEL_LUA
                return Register(Root(svc), highest ? ElevatedLaunchTaskBase : NormalLaunchTaskBase, def, highest);
            }
            catch { return false; }
        }

        /// <summary>
        /// Starts the exe through the launch task (CreateLaunchTask) with up to LaunchTaskMaxArgs arguments; false when the
        /// task is missing or Task Scheduler refused. This account's own task (TaskOfKind), never another account's.
        /// </summary>
        public static bool RunLaunchTask(bool highest, string[] args)
        {
            try { return RunLaunchTask(Root(Scheduler()), highest, args); }
            catch { return false; }
        }

        /// <summary>RunLaunchTask in the folder given: Task Scheduler's root folder, or the loop self-test's stand-in for it. Throws when the task refuses to run.</summary>
        static bool RunLaunchTask(object folder, bool highest, string[] args)
        {
            object task = TaskOfKind(folder, highest ? ElevatedLaunchTaskBase : NormalLaunchTaskBase);
            if (task == null) return false;
            // Run() wants a SAFEARRAY of BSTR: a string[] marshals to that, an object[] is refused with
            // E_INVALIDARG (verified with a throwaway task); a single string leaves $(Arg1)..
            // unreplaced, so all four are always passed (empty ones arrive as empty strings)
            var p = new string[LaunchTaskMaxArgs];
            for (int i = 0; i < p.Length; i++) p[i] = LaunchTaskArgument(args != null && i < args.Length ? args[i] : null);
            return Call(task, "Run", new object[] { p }) != null;
        }

        /// <summary>
        /// An argument as it goes into the launch task's "$(ArgN)": the task's own quotes are around it, so it is escaped
        /// the way QuoteArgument escapes, without the quotes of its own. It went in raw - the
        /// class QuoteArgument was fixed for once: a folder "D:\Apps\" escaped the task's closing quote, and the
        /// elevated copy got D:\Apps" with --wait and --elevated-launch run into it.
        /// </summary>
        static string LaunchTaskArgument(string a)
        {
            if (string.IsNullOrEmpty(a)) return "";
            string quoted = QuoteArgument(a);
            return quoted.Substring(1, quoted.Length - 2);
        }

        /// <summary>Removes both of this account's launch tasks (normal mode, uninstall; DeleteMine). Silently does
        /// nothing it is not allowed to.</summary>
        public static void DeleteLaunchTasks()
        {
            DeleteMine(new[] { ElevatedLaunchTaskBase, NormalLaunchTaskBase });
        }

        // ------------------------------------------------------------------ the tasks of one account

        /// <summary>
        /// The name of this app's task of one kind (its base: LogonTaskBase, ElevatedLaunchTaskBase,
        /// NormalLaunchTaskBase) for one Windows account: the base, " - " and the account's SID ("RGB Manager for MSI Laptops
        /// (elevated launch) - S-1-5-21-…-1001"). The SID, not the account's name: a name can change, and "PC\user" holds a
        /// backslash, which Task Scheduler reads as a folder. null for an account whose SID is not known: no task is made,
        /// run or removed under such a name (a task registered without a name gets a new one of Task Scheduler's own).
        /// </summary>
        static string AccountTaskName(string baseName, string sid)
        {
            return string.IsNullOrEmpty(sid) ? null : baseName + " - " + sid;
        }

        /// <summary>This account's task of one kind (AccountTaskName with CurrentUserSid); null when Windows does not say who it is.</summary>
        static string Mine(string baseName) { return AccountTaskName(baseName, CurrentUserSid); }

        /// <summary>Task Scheduler, connected (the Schedule.Service COM object, late bound - no interop assembly). Throws when it cannot be reached.</summary>
        static object Scheduler() { return _scheduler(); }
        static volatile Func<object> _scheduler = ConnectScheduler;   // (volatile: the loop self-test puts a stand-in here)
        static object ConnectScheduler()
        {
            object svc = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));
            Call(svc, "Connect", null);
            return svc;
        }

        /// <summary>The root folder of Task Scheduler, where every task of this app is: the machine's, one for every account.</summary>
        static object Root(object svc) { return Call(svc, "GetFolder", new object[] { "\\" }); }

        /// <summary>
        /// Registers a task as this account's task of a kind (Mine) - the one place the app registers a task, so that
        /// none is made under a name every account shares (the loop self-test holds it). false when the account is not
        /// known; throws when Task Scheduler refuses. What an elevated process registers belongs to the administrators,
        /// and Windows lets the account itself read it alone: the app, unelevated from then on, could neither renew nor
        /// delete it. The account may change such a task - never one with the highest rights, which would hand them to
        /// every program of the account. (The rights given with the registration itself count for a new task only -
        /// tried; set after it, for both.)
        /// </summary>
        static bool Register(object folder, string baseName, object def, bool highest)
        {
            string name = Mine(baseName);
            if (name == null) return false;
            object task = Call(folder, "RegisterTaskDefinition", new object[] { name, def, 6, null, null, 3 });   // CREATE_OR_UPDATE, INTERACTIVE_TOKEN
            if (IsElevated && !highest)
            {
                try { Call(task, "SetSecurityDescriptor", new object[] { "D:(A;;FA;;;SY)(A;;FA;;;BA)(A;;FA;;;" + CurrentUserSid + ")", 0 }); } catch { }   // it is there and runs, all the same
            }
            return true;
        }

        /// <summary>
        /// This account's task of a kind (its base) in the folder (Mine); null for none. The one rule for what starts
        /// the app (RunLaunchTask) and what counts as autostart (LogonTaskExists).
        /// </summary>
        static object TaskOfKind(object folder, string kind)
        {
            string name = Mine(kind);
            if (name == null) return null;
            try { return Call(folder, "GetTask", new object[] { name }); }
            catch { return null; }   // (none of that name, or none this process may read)
        }

        /// <summary>
        /// Removes this account's tasks of these kinds (their bases: Mine). Never another account's.
        /// Silently does nothing it is not allowed to.
        /// </summary>
        static void DeleteMine(string[] bases)
        {
            try { DeleteMine(Root(Scheduler()), bases); }
            catch { }
        }

        /// <summary>DeleteMine in the folder given: Task Scheduler's root folder, or the loop self-test's stand-in for it.</summary>
        static void DeleteMine(object folder, string[] bases)
        {
            foreach (string b in bases)
            {
                string name = Mine(b);
                if (name != null) { try { Call(folder, "DeleteTask", new object[] { name, 0 }); } catch { } }
            }
        }

        /// <summary>
        /// The accounts of the tasks of this app there are, for LeaveCopy: under each account's own names
        /// (AccountTaskName) the SID in the name (AccountsOfTaskNames). An account that took the update of another
        /// account is known by its tasks alone: it never writes a record beside the exe (AccountsFolderName). Task
        /// Scheduler that cannot be asked, or whose list cannot be read, counts as a task of no known account. The
        /// files half of a copy in Program Files asks from an elevated process, which Task Scheduler lets read every
        /// account's task (not measured: the self-tests never ask the real Task Scheduler).
        /// </summary>
        static List<string> TaskOwners()
        {
            object folder;
            try { folder = Root(Scheduler()); }
            catch { return new List<string> { null }; }
            return TaskOwners(folder);
        }

        /// <summary>TaskOwners in the folder given: Task Scheduler's root folder, or the loop self-test's stand-in for it.</summary>
        static List<string> TaskOwners(object folder)
        {
            List<string> listed = TaskNames(folder);
            return listed == null ? new List<string> { null } : AccountsOfTaskNames(listed);
        }

        /// <summary>
        /// The names of the tasks in the folder, hidden ones too (GetTasks with
        /// TASK_ENUM_HIDDEN; its collection counts from 1), or null when the list cannot be read.
        /// </summary>
        static List<string> TaskNames(object folder)
        {
            try
            {
                object tasks = Call(folder, "GetTasks", new object[] { 1 });   // TASK_ENUM_HIDDEN
                int count = Convert.ToInt32(Get(tasks, "Count"), System.Globalization.CultureInfo.InvariantCulture);
                var names = new List<string>(Math.Max(0, count));
                for (int i = 1; i <= count; i++)
                {
                    string n = Get(Item(tasks, i), "Name") as string;
                    if (n != null) names.Add(n);
                }
                return names;
            }
            catch { return null; }
        }

        /// <summary>
        /// The accounts of the task names among these that have the form of this app's
        /// per-account names (AccountTaskName: a name of TaskBases, " - ", then the account's SID): each one's SID in
        /// Windows' spelling - null for one whose end is no SID: a task of no known account, which keeps a copy's files
        /// (FilesStay). Any other name is no account's. The loop self-test gives it lists of its own.
        /// </summary>
        static List<string> AccountsOfTaskNames(IEnumerable<string> names)
        {
            var sids = new List<string>();
            if (names == null) return sids;
            foreach (string n in names)
            {
                if (n == null) continue;
                foreach (string b in TaskBases)
                {
                    // "RGB Manager for MSI Laptops - " is no start of "RGB Manager for MSI Laptops (elevated launch) - …": one base at most
                    string head = b + " - ";
                    if (!n.StartsWith(head, StringComparison.OrdinalIgnoreCase)) continue;
                    string sid = null;
                    try { sid = new System.Security.Principal.SecurityIdentifier(n.Substring(head.Length).Trim()).Value; } catch { }
                    sids.Add(sid);
                    break;
                }
            }
            return sids;
        }

        // ------------------------------------------------------------------ the accounts of an installation

        /// <summary>
        /// The folder beside the exe that records the Windows accounts of the copy: a file
        /// "&lt;SID&gt;.txt" (the account's name in it, for a reader) for every account that installed or updated it
        /// (RecordAccount). The program is one per computer, while the Apps entry, the Run value, the Start menu shortcut
        /// and the tasks are each account's: the uninstall of one account reads this folder, and the other accounts' tasks
        /// (TaskOwners), to know whether another uses the copy (LeaveCopy). An account the update of
        /// another moved to this version has no record here - it installed nothing - and is known by its tasks alone. In
        /// Program Files as a rule, which only an administrator changes: the install's elevated copy writes it, and no
        /// program of a user can take another account's record away.
        /// </summary>
        const string AccountsFolderName = "accounts";

        /// <summary>
        /// An account's SID in Windows' own spelling, or null for a text that is no SID - the one form
        /// in which a SID from outside (--for-user, which an elevated copy reads) becomes a file's name: RecordAccount and
        /// LeaveCopy wrote and deleted "&lt;sid&gt;.txt" with the text as it came, and "..\..\folder\name" wrote and deleted
        /// outside the accounts folder with administrator rights.
        /// </summary>
        public static string ValidSid(string sid)
        {
            if (string.IsNullOrEmpty(sid)) return null;
            try { return new System.Security.Principal.SecurityIdentifier(sid.Trim()).Value; }
            catch { return null; }
        }

        /// <summary>Records the account (its SID) in the accounts folder of the copy in dir: null, or what went wrong (English, for the log; the install still counts).</summary>
        static string RecordAccount(string dir, string sid)
        {
            sid = ValidSid(sid);   // a file name of a SID alone
            if (sid == null) return "the account could not be recorded beside the exe (Windows did not say which it is, or it is no account)";
            try
            {
                string folder = Path.Combine(dir, AccountsFolderName);
                Directory.CreateDirectory(folder);
                string name = "";
                try { name = new System.Security.Principal.SecurityIdentifier(sid).Translate(typeof(System.Security.Principal.NTAccount)).Value; } catch { }
                File.WriteAllText(Path.Combine(folder, sid + ".txt"), name + "\r\n", new System.Text.UTF8Encoding(false));
                return null;
            }
            catch (Exception ex) { return "the account could not be recorded beside the exe (" + ex.Message + ")"; }
        }

        /// <summary>The SIDs recorded in the accounts folder of the copy in dir (none when it has no such folder); null when the folder is there and cannot be read.</summary>
        static List<string> AccountsOf(string dir)
        {
            try
            {
                var sids = new List<string>();
                string folder = Path.Combine(dir, AccountsFolderName);
                if (Directory.Exists(folder)) foreach (string f in Directory.GetFiles(folder, "*.txt")) sids.Add(Path.GetFileNameWithoutExtension(f));
                return sids;
            }
            catch { return null; }
        }

        /// <summary>
        /// The account sid leaves the copy in dir - an uninstall, or an install that moves its copy
        /// to another folder: its record goes, and the accounts folder when that empties it. true when the copy's files
        /// stay: another account is known to use it, or that cannot be told (FilesStay, on the records left and the
        /// accounts of the tasks there are: taskOwners, TaskOwners).
        /// </summary>
        static bool LeaveCopy(string dir, string sid, IList<string> taskOwners)
        {
            sid = ValidSid(sid);   // a file name of a SID alone; none: the files stay (FilesStay)
            if (sid != null)
            {
                try
                {
                    string folder = Path.Combine(dir, AccountsFolderName);
                    string own = Path.Combine(folder, sid + ".txt");
                    if (File.Exists(own)) File.Delete(own);
                    if (Directory.Exists(folder) && Directory.GetFileSystemEntries(folder).Length == 0) Directory.Delete(folder);
                }
                catch { }
            }
            return FilesStay(sid, AccountsOf(dir), taskOwners);
        }

        /// <summary>
        /// Whether a copy's files stay when the account sid leaves it - the rule, on its facts (the loop self-test
        /// tries it). Yes while another account is known to use the copy: a record of another account (registered), or
        /// a task of another account (taskOwners); and yes whenever that cannot be told: the leaving account is not
        /// known, the records cannot be read (registered null), a task's account cannot be told (null among taskOwners,
        /// or no list). The leaving account's own tasks do not count. Never a guess from the processes running: the
        /// copy that runs is stopped, whoever's it is (Program.StopRunningInstance). An account with none of these is
        /// not known: one that took another account's update, with neither autostart nor administrator mode (no task).
        /// </summary>
        static bool FilesStay(string sid, IList<string> registered, IList<string> taskOwners)
        {
            if (string.IsNullOrEmpty(sid) || registered == null || taskOwners == null) return true;
            foreach (string r in registered) if (!string.Equals(r, sid, StringComparison.OrdinalIgnoreCase)) return true;
            foreach (string o in taskOwners) if (o == null || !string.Equals(o, sid, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        // ------------------------------------------------------------------ Start menu

        /// <summary>
        /// The Start menu shortcut of the installed copy, in the user's Programs folder. The Apps list and the
        /// Control Panel come from the registry entry; Windows Search (typing "rgb manager" in Start) only finds
        /// Start menu shortcuts, so the installed copy gets one.
        /// </summary>
        static string StartMenuShortcutPath
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), AppName + ".lnk"); }
        }

        /// <summary>The shortcut on the account's desktop, where the setup window's switch asked for one.</summary>
        static string DesktopShortcutPath
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), AppName + ".lnk"); }
        }

        /// <summary>Writes the .lnk through the WScript.Shell COM object (late-bound, no interop assembly).</summary>
        static bool CreateShortcut(string path, string exe)
        {
            try
            {
                Type t = Type.GetTypeFromProgID("WScript.Shell");
                if (t == null) return false;
                object shell = Activator.CreateInstance(t);
                object sc = Call(shell, "CreateShortcut", new object[] { path });
                Set(sc, "TargetPath", exe);
                Set(sc, "Arguments", "");
                Set(sc, "WorkingDirectory", Path.GetDirectoryName(exe));
                Set(sc, "Description", AppName);
                Set(sc, "IconLocation", exe + ",0");
                Call(sc, "Save", null);
                return File.Exists(path);
            }
            catch { return false; }
        }

        static void DeleteShortcuts()
        {
            foreach (string file in new[] { StartMenuShortcutPath, DesktopShortcutPath })
                try { if (File.Exists(file)) File.Delete(file); } catch { }
        }

        // ------------------------------------------------------------------ the account's data

        /// <summary>Something of the app is kept for this account: profiles, settings, packages, the log.</summary>
        public static bool HasUserData { get { try { return Directory.Exists(UserDataDir) && Directory.GetFileSystemEntries(UserDataDir).Length > 0; } catch { return false; } } }

        /// <summary>Deletes all of it - the app has left: the reset of the setup window, an uninstall whose user asked for it. false with the reason when something of it is still there.</summary>
        public static bool DeleteUserData(out string error) { return DeleteFolder(UserDataDir, out error); }

        static bool DeleteFolder(string dir, out string error)
        {
            error = null;
            try { DeleteTreeWithRetry(dir); return true; }
            catch (Exception ex) { error = L.Why(ex); return false; }
        }

        /// <summary>The libraries a copy outside its install folder - the downloaded file, this setup - wrote into the temporary folder (NativePart). One this setup has open goes when Windows starts next.</summary>
        static void DeleteTemporaryParts()
        {
            string dir = Ui.NativePart.TemporaryFolder;
            try { Directory.Delete(dir, true); } catch { }
            try
            {
                if (!Directory.Exists(dir)) return;
                foreach (string file in Directory.GetFiles(dir, "*", SearchOption.AllDirectories)) MoveFileEx(file, null, MOVEFILE_DELAY_UNTIL_REBOOT);
                string[] folders = Directory.GetDirectories(dir, "*", SearchOption.AllDirectories);
                Array.Sort(folders, StringComparer.Ordinal);
                for (int i = folders.Length - 1; i >= 0; i--) MoveFileEx(folders[i], null, MOVEFILE_DELAY_UNTIL_REBOOT);   // (the inner ones first: only an empty folder goes)
                MoveFileEx(dir, null, MOVEFILE_DELAY_UNTIL_REBOOT);
            }
            catch { }
        }

        static object Call(object o, string name, object[] args) { return o.GetType().InvokeMember(name, BindingFlags.InvokeMethod, null, o, args); }
        static object Get(object o, string name) { return o.GetType().InvokeMember(name, BindingFlags.GetProperty, null, o, null); }
        static object Item(object list, int index) { return list.GetType().InvokeMember("Item", BindingFlags.GetProperty, null, list, new object[] { index }); }
        static void Set(object o, string name, object value) { o.GetType().InvokeMember(name, BindingFlags.SetProperty, null, o, new object[] { value }); }

        // the recursive copy of a folder is the engine's (AppStore.CopyTree): this class had one of its
        // own, as had the Settings page's restore
    }
}
