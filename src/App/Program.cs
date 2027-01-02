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
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using RgbManagerForMsiLaptops.Ui;
using RgbManagerForMsiLaptops.Engine;

// The system's libraries (hid.dll, pdh.dll, ...) from the system's folder alone. .NET looks beside the exe first, and a
// downloaded exe stands in a folder any program can write to: a file of such a name there ran with the setup's rights.
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// --ui-shots &lt;folder&gt;: a second, hardware-free instance (own single-instance lock, temporary data, nothing
    /// global registered) that walks its pages off-screen, saves a PNG of every state and exits — how the UI is
    /// looked at during development while the user's installed copy keeps running (see MainForm.RunUiShots).
    /// </summary>
    static class UiTest
    {
        public static bool Enabled;
        public static string ShotDir;
        /// <summary>--ui-lang &lt;code&gt;: the language of the shots instance ("" = English). --ui-scale &lt;factor&gt;: its scale instead of the screen's. --ui-size &lt;w&gt;x&lt;h&gt;: its window's client size in logical px.</summary>
        public static string Lang = "";
        public static double Scale;
        public static int Width, Height;
        /// <summary>
        /// --ui-window: instead of the tour, the window on the screen for half a minute, without taking the keys from the one in
        /// front - how many frames each movement really shows on this screen goes to the log (MainForm.RunWindowCheck).
        /// </summary>
        public static bool Window;

        /// <summary>
        /// --ui-machine &lt;name&gt;: the laptop the shots picture - "" = the reference machine (the laptop
        /// the built-in packages were made on, found in their data: its controllers and board), "keyboard-only" = a
        /// laptop with its keyboard controller alone and a board no package names (the generic keyboard; a short tour:
        /// MainForm.RunMachineTour), "simulator" = a machine whose one lighting device is the simulator (a 20 × 6
        /// matrix that only takes frames: what the pages offer for a device with no memory and no programs of its own),
        /// "none" = a laptop with no controller the app knows (no HID interface a driver takes), "unknown" = the same with a
        /// controller of a maker's own making that no driver takes, "partly-known" = that one beside the reference machine's
        /// keyboard: a laptop one of whose lights the app does not know,
        /// "driver:&lt;id&gt;[,&lt;id&gt;…]" = a development machine with a controller of each named light
        /// driver and its first device package - how a driver's author sees its pages, mapping tool and test bench
        /// without the hardware, beside the installed copy. A made-up machine has none of this machine's signal drivers
        /// (e.g. the msi-ec driver of the embedded controller), so their readings are not there - but for the signal
        /// drivers "driver:" names.
        /// </summary>
        public static string Machine = "";
        /// <summary>The made-up laptop's controllers answer: its lights can be checked and are ready. Without a name (the whole tour) they do not.</summary>
        public static bool Answering;
        /// <summary>
        /// --ui-walk &lt;buttons&gt;: instead of the tour, the first start as its user goes through it - a picture, the next button
        /// pressed, a picture ... The buttons by their English texts with "|" between them; "#&lt;package id&gt;" chooses a card, "@hardware" goes to Settings › Hardware.
        /// </summary>
        public static string[] Buttons;
        /// <summary>The made-up laptop is a terminal's (RMFML_PRETEND): it begins with a first start and keeps what is set.</summary>
        public static bool InTerminal;
        /// <summary>The web address that would have been opened: a made-up laptop opens no browser.</summary>
        public static string Opened;
        /// <summary>Where a made-up laptop asks for an address that moved (Link.Server for a real one); null: nowhere.</summary>
        public static string LinkServer { get; set; }

        /// <summary>Takes a machine's name from --ui-machine or the environment: "reference" is the machine without a name, and "+silent" behind any has controllers that do not answer.</summary>
        public static void Pretend(string name)
        {
            const string silent = "+silent";
            Answering = !name.EndsWith(silent, StringComparison.Ordinal);
            if (!Answering) name = name.Substring(0, name.Length - silent.Length);
            Machine = name == "reference" ? "" : name;
        }

        // ---- texts that do not fit where they are drawn: every text the shots paint is measured ----
        static readonly System.Collections.Generic.Dictionary<string, string> CutOff = new System.Collections.Generic.Dictionary<string, string>();

        /// <summary>Called by UiUtil.DrawText in the shots instance: notes a text that is wider (single line) or taller (wrapped) than its rectangle.</summary>
        public static void NoteText(string text, Ui.Font font, System.Drawing.Rectangle r, Ui.TextFormatFlags flags)
        {
            try
            {
                if (string.IsNullOrEmpty(text) || CutOff.ContainsKey(text)) return;
                bool wrap = (flags & Ui.TextFormatFlags.WordBreak) != 0;
                if (wrap)
                {
                    System.Drawing.Size need = UiUtil.MeasureWrap(text, font, Math.Max(1, r.Width));   // the app's own word wrap: what is drawn is what is measured
                    if (need.Height > r.Height + 2) CutOff[text] = "wrapped text needs " + need.Height + " px of height, has " + r.Height;
                }
                else
                {
                    System.Drawing.Size need = UiUtil.MeasureText(text, font);
                    if (need.Width > r.Width + 1) CutOff[text] = "needs " + need.Width + " px, has " + r.Width;
                }
            }
            catch { }
        }

        // ---- controls that overlap a sibling or stick out of their parent ----
        static readonly System.Collections.Generic.HashSet<string> LayoutSeen = new System.Collections.Generic.HashSet<string>();

        static string NameOf(Ui.Control c)
        {
            string t = c.Text ?? "";
            if (t.Length > 40) t = t.Substring(0, 40) + "...";
            return c.GetType().Name + (t.Length > 0 ? " \"" + t + "\"" : "") + " " + c.Bounds.X + "," + c.Bounds.Y + " " + c.Bounds.Width + "x" + c.Bounds.Height;
        }

        /// <summary>
        /// Walks the visible controls under root: a control that reaches outside its parent's client area is cut off
        /// there, and two visible siblings that share pixels hide each other. The height of what a container scrolls (it
        /// is taller than the container by design; its width is not: a Greek switch ran out of the page's
        /// right column unseen), the transition layer and the explanation popup (both float over the page
        /// on purpose: every explain-mode shot reported the popup over the page) are left out. New
        /// findings only, one per line.
        /// </summary>
        public static string CheckLayout(Ui.Control root)
        {
            var sb = new System.Text.StringBuilder();
            try { Walk(root, sb); } catch { }
            return sb.ToString();
        }

        static void Walk(Ui.Control parent, System.Text.StringBuilder sb)
        {
            if (parent == null || !parent.Visible || Floats(parent)) return;
            bool scrolls = parent.Parent is ScrollHost || parent is ScrollHost || parent is ParamPanel || parent.Parent is ParamPanel;
            System.Drawing.Rectangle client = parent.ClientRectangle;
            var kids = new System.Collections.Generic.List<Ui.Control>();
            foreach (Ui.Control c in parent.Controls) if (c.Visible && c.Width > 0 && c.Height > 0 && !Floats(c)) kids.Add(c);
            for (int i = 0; i < kids.Count; i++)
            {
                Ui.Control c = kids[i];
                {
                    System.Drawing.Rectangle inside = System.Drawing.Rectangle.Intersect(c.Bounds, client);
                    int lostW = c.Width - Math.Max(0, inside.Width), lostH = scrolls ? 0 : c.Height - Math.Max(0, inside.Height);
                    if (scrolls && inside.Height == 0) lostW = c.Right - client.Width;   // scrolled out of sight: its width still counts
                    if (lostW > 1 || lostH > 1)
                    {
                        string key = "OUT " + parent.GetType().Name + "/" + NameOf(c);
                        if (LayoutSeen.Add(key)) sb.Append("  STICKS OUT: ").Append(NameOf(c)).Append(" in ").Append(parent.GetType().Name).Append(" ").Append(client.Width).Append("x").Append(client.Height)
                                                   .Append(" (").Append(lostW).Append(" px of width, ").Append(lostH).Append(" px of height are cut off)\r\n");
                    }
                }
                for (int j = i + 1; j < kids.Count; j++)
                {
                    System.Drawing.Rectangle both = System.Drawing.Rectangle.Intersect(c.Bounds, kids[j].Bounds);
                    if (both.Width > 1 && both.Height > 1)
                    {
                        string key = "OVER " + parent.GetType().Name + "/" + NameOf(c) + "/" + NameOf(kids[j]);
                        if (LayoutSeen.Add(key)) sb.Append("  OVERLAP: ").Append(NameOf(c)).Append("  AND  ").Append(NameOf(kids[j])).Append(" in ").Append(parent.GetType().Name)
                                                   .Append(" (").Append(both.Width).Append("x").Append(both.Height).Append(" px shared)\r\n");
                    }
                }
                Walk(c, sb);
            }
        }

        /// <summary>A control that floats over the page on purpose: the transition layer, the explanation popup, an open list or picker (they are part of the window).</summary>
        static bool Floats(Ui.Control c) { return c is PageTransition || c is ExplainPopup || c is PopupWindow; }

        /// <summary>
        /// Takes a picture of `what`: draws everything in it anew, runs paint (its DrawToBitmap) and returns
        /// the texts THAT paint drew which do not fit, one per line ("" = none). The list is emptied first: what earlier
        /// paints noted is no part of this picture. The list was taken right after the
        /// window's DrawToBitmap, so the texts of the dialog drawn over the window next (the LED mapping tool's package
        /// and design names, the log viewer's path) were reported for the picture after it, where they are not.
        /// </summary>
        public static string Picture(Ui.Control what, Action paint)
        {
            CutOff.Clear();
            what.Invalidate(true);
            paint();
            var sb = new System.Text.StringBuilder();
            foreach (System.Collections.Generic.KeyValuePair<string, string> kv in CutOff)
                sb.Append("  CUT OFF: \"").Append(kv.Key.Length > 90 ? kv.Key.Substring(0, 90) + "..." : kv.Key).Append("\" - ").Append(kv.Value).Append("\r\n");
            CutOff.Clear();
            return sb.ToString();
        }
        public static string DataDir { get { return System.IO.Path.Combine(System.IO.Path.GetTempPath(), "rgb-manager-for-msi-laptops-ui-shots-data"); } }
    }

    /// <summary>
    /// --dev: a development run of a build - the exe runs as it is, without the
    /// installer window, with a data folder of its own (AppStore.DevDataDir: "%LOCALAPPDATA%\RGB Manager for MSI
    /// Laptops (dev)" - its profiles, settings, log and the packages a developer adds), and touches nothing of the
    /// installed copy: not its data, not its autostart entries, not its launch tasks (a restart starts this exe again,
    /// never the installed one). It holds the same single-instance lock as the installed copy, because two copies
    /// would both drive the lights: it does not start while the installed copy runs (it says so), the installed copy
    /// does not start while it runs, and an install, update or uninstall stops it like the installed copy.
    /// </summary>
    static class DevRun
    {
        public static bool Enabled;
        /// <summary>--quiet with --dev: a refusal is the exit code (3) and a line on the console, no window (scripts, tests).</summary>
        public static bool Quiet;
        public static string DataDir { get { return AppStore.DevDataDir; } }
        /// <summary>A window's or the tray icon's title: " (dev)" after it in a development run, so the two copies are never mistaken.</summary>
        public static string Title(string name) { return Enabled ? name + " (dev)" : name; }
    }

    /// <summary>
    /// Entry point. The app runs as the installed copy; any other exe (a download, a build) shows the
    /// installer window (InstallerForm) and installs, updates or opens the installed copy - unless it carries
    /// remote-control switches, which it passes to the running instance, or is a development run (--dev) or the UI
    /// shots (--ui-shots), which run as they are. Command line: --tray or --minimized (start hidden),
    /// --wait (retry the single-instance lock for a few seconds — used when the installed copy is started after an
    /// install), --install-to &lt;folder&gt; [--quiet] [--from winget] [--no-updates] (install this exe there - Program Files as
    /// a rule - elevating itself when the folder needs it; a running instance is asked to exit first;
    /// --from winget says that winget installs it, --first-install, --no-updates, --no-autostart, --desktop-shortcut and
    /// --language &lt;code&gt; what the setup window said of a first install: Installer.FirstInstall), --reset (deletes this account's profiles, settings and everything else the
    /// app stored; the running copy leaves first), --uninstall [--delete-data] (with the same)
    /// [--quiet] [--confirmed] (remove the installed copy: asks unless quiet or confirmed already, elevates itself
    /// for a copy in Program Files, asks a running instance to exit first; started by Settings &gt; Apps), and the
    /// remote-control switches --profile &lt;name&gt;, --brightness &lt;0-100&gt;, --lights on|off|toggle, --next, --prev,
    /// --status, --profiles, --show (brings the window up): sent to the running instance through its command pipe (the
    /// reply goes to the console the command was typed in), or applied right after start-up when no instance runs - a
    /// start with such switches stays in the tray unless --show is among them. --elevated-launch marks a
    /// copy started by the elevation hand-over (it never hands over again). --for-user &lt;SID&gt; and --remove &lt;folder&gt;
    /// What an install or uninstall run tells the elevated copy of itself it waits for - see
    /// RunSilentInstall. An install or uninstall run that failed - or stopped before it touched
    /// anything, as the running copy stayed - ends with exit code 1 or 3 (ElevatedToldFailure, ElevatedFailed), else with 0
    /// (2, 4 and 5 are an elevated copy's answers to its caller alone). One copy runs per computer,
    /// whichever Windows account started it (the single-instance lock: AcquireInstanceLock). --ui-shots &lt;folder&gt;:
    /// see UiTest.
    /// --dev [--quiet]: a development run of this exe, beside the installed copy's data and entries - see DevRun.
    /// --launch-task, first: a copy a launch task started (Installer.LaunchTaskMarker) - it reads only the
    /// switches the tasks exist for, see StartArgs.
    /// </summary>
    static class Program
    {
        // ONE copy per computer. The single-instance lock and the exit signal were the session's alone (no "Global\"
        // prefix): two Windows accounts signed in at once (fast user switching) each ran a copy, and both drove the
        // same controllers with their own profiles. A copy now holds its session's lock AND the machine's; it takes
        // them in that order, so a copy that gets its session's lock and finds the machine's taken knows the other copy
        // runs in another session - another account - and says so. The show signal stays the session's: a second start
        // shows THIS session's window. An install or uninstall stops the copy of any account (StopRunningInstance): the
        // exe it replaces is the machine's.
        const string MutexName = Installer.AppId + "_SingleInstance";   // the app's id from its one constant
        const string MachineMutexName = @"Global\" + MutexName;
        // a screenshot run's lock is its data folder's (%TEMP%\rgb-manager-for-msi-laptops-ui-shots-data): two runs with
        // different TEMP folders - the tests of two worktrees at once - do not stop each other; two with one folder still
        // do, as they would write over each other. It was one lock for every screenshot run until then.
        static string MutexNameNow { get { return UiTest.Enabled ? MutexName + "_UiShots_" + Fnv1a(UiTest.DataDir.ToLowerInvariant()) : MutexName; } }

        /// <summary>A stable hash of a text as eight hex digits (FNV-1a): a lock name may not carry a path's backslashes.</summary>
        static string Fnv1a(string s)
        {
            uint h = 2166136261;
            unchecked { foreach (char c in s) { h ^= c; h *= 16777619; } }
            return h.ToString("x8", System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// --ui-shots, once the run holds the lock of its data folder: the folder starts afresh (fresh defaults every run),
        /// with a copy of RGB_REC_PROFILE's profile when that is set, and the language is chosen again without the old
        /// folder's language packs - as it was when the folder was cleared before the lock.
        /// </summary>
        static void FreshShotsData()
        {
            try { if (System.IO.Directory.Exists(UiTest.DataDir)) System.IO.Directory.Delete(UiTest.DataDir, true); } catch { }
            try
            {
                // RGB_REC_PROFILE=<file>: the instance starts with a COPY of that profile as its active one, at
                // 60 / 60 fps with Live Preview on - a fault that shows with the user's own layers is looked for with them.
                // The file says this app's format: without it the store changes values as for an earlier one
                string prof = Environment.GetEnvironmentVariable("RGB_REC_PROFILE");
                if (!string.IsNullOrEmpty(prof) && System.IO.File.Exists(prof))
                {
                    string pd = System.IO.Path.Combine(UiTest.DataDir, "profiles");
                    System.IO.Directory.CreateDirectory(pd);
                    string name = System.IO.Path.GetFileNameWithoutExtension(prof);
                    System.IO.File.Copy(prof, System.IO.Path.Combine(pd, name + ".json"), true);
                    System.IO.File.WriteAllText(System.IO.Path.Combine(UiTest.DataDir, "settings.json"),
                        "{\"FormatVersion\":" + AppSettings.CurrentFormat.ToString(System.Globalization.CultureInfo.InvariantCulture) + ",\"ActiveProfile\":\"" + name.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\",\"Fps\":60,\"PreviewFps\":60,\"LivePreview\":true,\"SetupDone\":true}");
                }
            }
            catch { }
            try { L.Use(UiTest.Lang ?? ""); } catch { }
        }
        const string ShowEventName = Installer.AppId + "_Show";
        const string ExitEventName = Installer.AppId + "_Exit";
        const string MachineExitEventName = @"Global\" + ExitEventName;
        /// <summary>
        /// The two markers of an exit request - named manual-reset events, the machine's ("Global\"):
        /// the running copy and the run that asks it to leave may be in two accounts' sessions. ExitQuestionName: held by the
        /// running copy while MainForm.ExitForSignal's question is open (unsaved changes, an open dialog page), and set once it
        /// is answered with leaving - the run waits for the answer (WaitForInstanceLocks). ExitRequestName: held by an install
        /// or uninstall run from before its exit signals until it lets the locks go (StopRunningInstance) - a question answered
        /// with leaving once the run has stopped waiting keeps the app (MainForm.LeavesForSignal): nothing would start it again.
        /// </summary>
        const string ExitQuestionName = @"Global\" + Installer.AppId + "_ExitQuestion";
        const string ExitRequestName = @"Global\" + Installer.AppId + "_ExitRequest";
        /// <summary>
        /// Held while a start in another account's session shows its message (RefuseOtherAccount): one message at a time -
        /// a start while it is still open says nothing (at sign-in the logon task and the Run entry start the app one soon
        /// after the other). A start after it was closed says it again.
        /// </summary>
        const string OtherAccountNoticeName = Installer.AppId + "_OtherAccountNotice";

        // what the elevated copy of an install or uninstall tells the copy that asked for it (the
        // exit code, RunElevatedAndWait): the rest is done, or the files are and the account's part is the caller's (the
        // elevated copy runs as another account), or it failed before it could tell
        const int ElevatedDone = 0;          // this account's elevated copy did everything (a failure it told and dealt with: ElevatedToldFailure)
        const int ElevatedToldFailure = 1;
        const int ElevatedFilesDone = 2;     // another account's: the files are done, the account's part is the caller's
        const int ElevatedFailed = 3;        // another account's failure, or any unexpected one: the caller logs it and starts the previous copy again
        const int ElevatedFilesKept = 4;     // another account's uninstall: the files stay - another account still uses the copy -, the account's part is the caller's
        const int ElevatedStayed = 5;        // another account's: the running copy stayed (StopRunningInstance) - nothing was touched; the caller logs it and starts nothing
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool AttachConsole(int pid);
        const int ATTACH_PARENT_PROCESS = -1;

        static RgbAppContext _app;
        static MainForm _form;
        static int _errorShown;

        /// <summary>
        /// The interface's side of the system, made when something of it is first needed: a command line, an install without a
        /// window never do. The shots run on one that has no screen. What comes up before the main window - the installer
        /// window, a question of the uninstall - has the primary screen's scale.
        /// </summary>
        static IPlatform StartInterface()
        {
            IPlatform p;
            if (UiTest.Enabled && !UiTest.Window) p = new MemoryPlatform { Scale = UiTest.Scale > 0 ? UiTest.Scale : 2 };
            else { Form.Icon = Assets.Icon; p = OperatingSystem.IsWindows() ? (IPlatform)new QuietPlatform(delegate { return new AvaloniaPlatform(); }) : new AvaloniaPlatform(); }
            Theme.Scale = p.Scale;
            Application.ThreadException += delegate(Exception ex) { ReportError(ex, true, false); };
            return p;
        }
        static volatile bool _exiting;

        /// <summary>
        /// The one program, on Windows and Linux: a command for the terminal (ConsoleProgram), or the app with its window.
        /// The exit code is Environment.ExitCode, which the parts below set where they end in something else than 0.
        /// </summary>
        [STAThread]
        static int Main(string[] args)
        {
            if (ConsoleProgram.IsFor(args)) return ConsoleProgram.Run(args);
            NativePart.Load();
            Application.Starter = StartInterface;
            if (OperatingSystem.IsWindows()) StartOnWindows(args); else StartOnLinux(args);
            return Environment.ExitCode;
        }

        /// <summary>What the arguments of a screenshot run and of a development run switch on, whatever the system.</summary>
        static void TakeTestArgs(StartArgs a)
        {
            // the data folder of the shots starts afresh once the run holds its lock (FreshShotsData): at first it was
            // cleared while the arguments were read, before the lock - a second run cleared the folder of the one still running
            if (a.UiShots != null) { UiTest.Enabled = true; UiTest.ShotDir = a.UiShots; }
            if (a.Dev) DevRun.Enabled = true;   // a development run: see DevRun
            UiTest.Window = a.UiWindow;
            if (a.UiLang != null) UiTest.Lang = a.UiLang;
            if (a.UiMachine != null) UiTest.Pretend(a.UiMachine);
            UiTest.Buttons = a.UiWalk;
            if (a.UiScale > 0) UiTest.Scale = a.UiScale;
            UiTest.Width = a.UiWidth; UiTest.Height = a.UiHeight;
        }

        /// <summary>The folder of the user's own language packs, before the first L.Use. One line for both systems: the window's start on Linux had none, and showed no pack of the user's.</summary>
        static void FindOwnPacks()
        {
            L.UserDir = System.IO.Path.Combine(UiTest.Enabled ? UiTest.DataDir : DevRun.Enabled ? DevRun.DataDir : AppStore.DefaultDataDir, L.FolderName);
        }

        /// <summary>
        /// The app with its window on Linux: the package manager installs, updates and removes it, and nothing here needs more
        /// rights than its user has (a udev rule opens the devices) - so a start is the one copy, the window or the tray, and
        /// the session's end.
        /// </summary>
        static void StartOnLinux(string[] args)
        {
            StartArgs parsed = StartArgs.Parse(args);
            TakeTestArgs(parsed);
            if (UiTest.Enabled) DevRun.Enabled = false;
            DevRun.Quiet = DevRun.Enabled && parsed.Quiet;
            FindOwnPacks();
            try { L.Use(UiTest.Enabled ? UiTest.Lang ?? "" : L.ForStart(AppStore.PeekSettings(DevRun.Enabled ? DevRun.DataDir : AppStore.DefaultDataDir))); } catch (Exception) { }
            using (IDisposable one = HeadlessApp.OneCopy())
            {
                if (one == null)
                {
                    if (UiTest.Enabled) { Environment.ExitCode = 4; return; }
                    if (DevRun.Enabled) { RefuseDevRun(); return; }
                    if (!parsed.Tray) { bool there; CommandServer.Send("show", 3000, out there); }   // the copy that runs shows its window
                    return;
                }
                if (UiTest.Enabled) FreshShotsData();
                AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
                Action<System.Runtime.InteropServices.PosixSignalContext> end = delegate(System.Runtime.InteropServices.PosixSignalContext c) { c.Cancel = true; MainForm f = _form; if (f != null) f.BeginInvoke((Action)f.ExitForSignal); };
                using (System.Runtime.InteropServices.PosixSignalRegistration.Create(System.Runtime.InteropServices.PosixSignal.SIGTERM, end))
                using (System.Runtime.InteropServices.PosixSignalRegistration.Create(System.Runtime.InteropServices.PosixSignal.SIGINT, end))
                    RunApp(parsed, null);
            }
        }

        /// <summary>The app from its making to its end; listen is called once it is at work (Windows: the signals of other copies).</summary>
        static void RunApp(StartArgs parsed, Action listen)
        {
            System.Collections.Generic.List<string> commands = parsed.Commands;
            try
            {
                _app = new RgbAppContext();
                // remote-control switches given to a fresh start (a shortcut, a Stream Deck button) are applied now;
                // such a launch stays in the tray like the running instance would, unless --show asks for the window
                bool startHidden = UiTest.Window || !UiTest.Enabled && (parsed.Tray || _app.Settings.StartMinimized || (commands.Count > 0 && !commands.Contains("show")));
                if (UiTest.Enabled) commands.Clear();
                // as part of the app's start: a "--profile" here is the profile the app starts with, and plays its start-up triggers
                _app.RunAsStart(delegate { foreach (string c in commands) _app.Store.Log("Command line: " + c + " → " + _app.RunCommand(c)); });
                _form = new MainForm(_app);
                // the app is at work BEFORE the signals are listened to: a "show" or "exit" a second start or an installer gave in between was taken by the waiter (the
                // events reset themselves) and dropped
                _form.Start();
                if (!startHidden) _form.Show();
                if (UiTest.Window) _form.StartWindowCheck();
                if (listen != null) listen();
                Application.Run();   // (a closed window does not end it: the app goes on in the tray)
            }
            catch (Exception ex)
            {
                // the app could not be made - its context (the settings, the packages, the devices),
                // the start's commands, the window -: logged where the app logs and told, and the process ends. It went on
                // to the unhandled handler, which logged nothing while the app was not made and said "Details were written
                // to the log" all the same. (What fails in the loop goes to Application.ThreadException: StartInterface.)
                ReportError(ex, true, true);
            }
            finally
            {
                _exiting = true;
                try { if (_app != null) _app.Shutdown(); } catch { }
            }
        }

        /// <summary>The right to be the one copy, for one without a window (HeadlessApp.OneCopy): null when another one runs, in this session or another account's.</summary>
        internal static IDisposable TakeLocks()
        {
            InstanceLock held;
            return AcquireInstanceLock(LockRights(), 0, out held) == RunningCopy.None ? held : null;
        }

        /// <summary>A lock taken, as what lets go of it: closed alone, Linux keeps it for the thread that took it until that thread ends.</summary>
        internal static IDisposable Holding(Mutex taken) { return new InstanceLock { Session = taken }; }

        static MutexSecurity LockRights()
        {
            var ms = new MutexSecurity();
            ms.AddAccessRule(new MutexAccessRule(new SecurityIdentifier(WellKnownSidType.WorldSid, null), MutexRights.Synchronize | MutexRights.Modify, AccessControlType.Allow));
            return ms;
        }

        static void StartOnWindows(string[] args)
        {
            StartArgs parsed = StartArgs.Parse(args);
            bool trayArg = parsed.Tray, uninstall = parsed.Uninstall, wait = parsed.Wait, quiet = parsed.Quiet, elevatedLaunch = parsed.ElevatedLaunch, confirmed = parsed.Confirmed;
            string installTo = parsed.InstallTo, forUser = parsed.ForUser;
            System.Collections.Generic.List<string> commands = parsed.Commands, remove = parsed.Remove;
            TakeTestArgs(parsed);
            if (parsed.FromLaunchTask && parsed.LeftOut.Count > 0)
                LogEarly("Started by a launch task: left out what the tasks do not pass - \"" + string.Join("\" \"", parsed.LeftOut.ToArray()) + "\"");
            bool installRun = uninstall || installTo != null;
            if (installRun || parsed.Reset || UiTest.Enabled) DevRun.Enabled = false;   // an install run and the shots are what they are, never a development run
            DevRun.Quiet = DevRun.Enabled && quiet;

            // The language is chosen in Settings; every window reads it through L.T, so it is selected first - from
            // the settings file alone (PeekSettings): an install run must not create or move any data folder before
            // the copy that owns it has left. An empty setting - the default, what the installer saves - and a copy
            // without settings follow the Windows language, at every start (L.ForStart).
            FindOwnPacks();
            bool runAsAdmin = false;
            try
            {
                AppSettings pre = UiTest.Enabled ? null : DevRun.Enabled ? AppStore.PeekSettings(DevRun.DataDir) : AppStore.PeekSettings();
                L.Use(UiTest.Enabled ? (UiTest.Lang ?? "") : Installer.Language ?? L.ForStart(pre));
                runAsAdmin = pre != null && pre.RunAsAdmin && !UiTest.Enabled;
                Installer.RunAsAdminMode = runAsAdmin;
            }
            catch { }

            MutexSecurity ms = LockRights();

            // what has a window without being the app - the setup, a message of an install, an uninstall or a reset - is a program of its own on the taskbar
            if (installRun || parsed.Reset || !UiTest.Enabled && !DevRun.Enabled && !Installer.RunningInstalled) WindowsNative.OnItsOwnInTheTaskbar(Installer.AppId + ".Setup");

            if (parsed.Reset) { RunReset(quiet, RealSteps(ms)); return; }
            if (installRun)
            {
                RunInstallRun(uninstall, installTo, quiet, confirmed, forUser, remove, RealSteps(ms));
                return;
            }

            // an exe that is not the installed copy only installs, updates or opens it (or passes commands on) -
            // unless it is a development run (--dev) or the UI shots (--ui-shots), which run as they are
            if (!UiTest.Enabled && !DevRun.Enabled && !Installer.RunningInstalled)
            {
                if (commands.Count > 0) { Environment.ExitCode = SendCommands(commands); return; }
                RunInstallerWindow();
                return;
            }

            // An autostart launch (--tray: the Run entry and the logon task) obeys the switch of Task Manager's "Startup
            // apps" page. Windows skips a disabled Run entry by itself; the logon task asks here, so the one
            // switch stops every autostart path. A start by hand is never affected.
            if (trayArg && !UiTest.Enabled && !DevRun.Enabled && !elevatedLaunch && !RgbAppContext.AutostartApproved())
            {
                // the line alone: no store is made for it (AppStore.AppendLog)
                AppStore.AppendLog(AppStore.DefaultDataDir, "Autostart: switched off on Task Manager's \"Startup apps\" page - the app does not start with Windows");
                return;
            }

            InstanceLock mutex;
            RunningCopy other = AcquireInstanceLock(ms, wait ? 8000 : 0, out mutex);
            if (other != RunningCopy.None)
            {
                // a copy in another account's session: one copy per computer - said, and this one leaves
                if (other == RunningCopy.OtherAccount) { RefuseOtherAccount(commands.Count > 0); return; }
                if (commands.Count > 0) { Environment.ExitCode = SendCommands(commands); return; }
                if (DevRun.Enabled)
                {
                    // two copies would both drive the lights: a development run waits for the running one to be closed
                    RefuseDevRun();
                    return;
                }
                // a screenshot run whose data folder another one uses ends at once with exit code 4 - until then
                // it asked "the running instance" to show its window, and the installed copy, which listens for that
                // too, came up on the screen
                if (UiTest.Enabled) { Environment.ExitCode = 4; return; }
                // another instance runs: ask it to show its window and leave — unless this is an autostart launch
                // (Run key and logon task both fire at logon; the second one must not pop the window out of the tray)
                if (!trayArg) SignalEvent(ShowEventName);
                return;
            }
            if (UiTest.Enabled) FreshShotsData();   // the lock is this run's: its data folder may start afresh

            // "Run with administrator rights" and nothing runs yet: this copy hands over to an elevated one —
            // through the elevated launch task without a prompt (registered by the first elevated instance), else
            // through UAC. An autostart launch (--tray: the Run entry exists in this mode too, so Task
            // Manager lists the app) only takes the prompt-free way - Windows must never ask for permission out of
            // the blue at logon; without the task it simply runs unelevated. A copy that was started by the
            // hand-over itself never hands over again (--elevated-launch: elevated or not — never a loop). Install /
            // uninstall runs keep whatever rights they were started with.
            if (runAsAdmin && !elevatedLaunch && !Installer.IsElevated)
            {
                mutex.Release();
                if (trayArg)
                {
                    // (the launch task starts the installed copy: a development run never goes through it)
                    // with the start's commands, those that fit the task's arguments (TrayHandOver)
                    var leftOut = new System.Collections.Generic.List<string>();
                    if (!DevRun.Enabled && Installer.RunLaunchTask(true, TrayHandOver(commands, leftOut)))
                    {
                        if (leftOut.Count > 0)
                            AppStore.AppendLog(AppStore.DefaultDataDir, "Run as administrator: the start's commands that do not fit the elevated launch task's " + Installer.LaunchTaskMaxArgs + " arguments were left out - \"" + string.Join("\" \"", leftOut.ToArray()) + "\"");
                        return;
                    }
                }
                else
                {
                    if (RelaunchElevated(args)) return;
                    AppStore.AppendLog(DevRun.Enabled ? DevRun.DataDir : AppStore.DefaultDataDir, "Run as administrator: the elevation prompt was declined or failed; running with normal rights");   // no store for the line
                }
                if (AcquireInstanceLock(ms, 2000, out mutex) != RunningCopy.None) return;   // the hand-over did start something after all (or the elevated logon task was faster)
            }

            AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;

            EventWaitHandleSecurity es = SignalSecurity();
            // the shots instance shares no signal with the user's copy (same names would make it react to that copy's uninstaller)
            EventWaitHandle showEvent = UiTest.Enabled ? null : OpenOrCreateEvent(ShowEventName, es);
            EventWaitHandle exitEvent = UiTest.Enabled ? null : OpenOrCreateEvent(ExitEventName, es);
            // the machine's exit signal: an install or uninstall in another account stops this copy too
            EventWaitHandle machineExitEvent = UiTest.Enabled ? null : OpenOrCreateEvent(MachineExitEventName, es);

            RunApp(parsed, delegate
            {
                if (exitEvent == null && machineExitEvent == null && !UiTest.Enabled) _app.Store.Log("Warning: the exit signal could not be created — this instance cannot be stopped by --uninstall.");
                else if (machineExitEvent == null && !UiTest.Enabled) _app.Store.Log("Warning: the machine's exit signal could not be created — an install or uninstall in another Windows account cannot stop this instance.");
                if (showEvent == null && exitEvent == null && machineExitEvent == null) return;
                var waiter = new Thread(delegate() { WaitForSignals(showEvent, exitEvent, machineExitEvent); });
                waiter.IsBackground = true;
                waiter.Name = "SignalWaiter";
                waiter.Start();
            });
            try { if (showEvent != null) { showEvent.Set(); showEvent.Close(); } } catch { }
            try { if (exitEvent != null) { exitEvent.Set(); exitEvent.Close(); } } catch { }
            try { if (machineExitEvent != null) { machineExitEvent.Set(); machineExitEvent.Close(); } } catch { }
            mutex.Release();
            // the answered question's marker after the locks: the run that asked takes them while it
            // is set, and goes on (LeavingQuestion)
            try { if (LeavingQuestion != null) LeavingQuestion.Close(); } catch { }
        }

        /// <summary>
        /// A copy of the app runs in another Windows account (the machine's lock is taken, this
        /// session's is not): one copy drives the lights at a time. Said on the console for a command line (exit code 2,
        /// as a command the running copy did not answer) and a quiet development run (3, as RefuseDevRun), else in a
        /// message - one at a time (OtherAccountNoticeName): a start while that message is open says nothing.
        /// </summary>
        static void RefuseOtherAccount(bool commandLine)
        {
            string text = L.F("{0} is already running in another Windows account. One copy drives the lights at a time: exit it there first (tray icon › Exit).", Installer.AppName);   // the name from its one constant
            if (DevRun.Enabled) Environment.ExitCode = 3;
            if (commandLine || DevRun.Quiet)
            {
                if (commandLine) Environment.ExitCode = 2;
                try { if (AttachConsole(ATTACH_PARENT_PROCESS)) { Console.Out.WriteLine((commandLine ? "ERR " : "--dev: ") + text); Console.Out.Flush(); } } catch { }
                return;
            }
            try
            {
                bool first;
                using (var once = new Mutex(true, OtherAccountNoticeName, out first))
                {
                    if (!first) return;
                    Dialogs.Message(null, DevRun.Title(Installer.AppName), text);
                    once.ReleaseMutex();
                }
            }
            catch { }
        }

        /// <summary>
        /// A development run found the single-instance lock taken - by the installed copy or by another development
        /// run - and leaves: two copies would both drive the lights. It says so in a window, or with --quiet on the
        /// console it was started from; the exit code is 3 either way.
        /// </summary>
        static void RefuseDevRun()
        {
            string text = L.F("{0} is running already - the installed copy or another development run. Exit it first (tray icon › Exit): two copies would both drive the lights.", Installer.AppName);   // the name from its one constant
            Environment.ExitCode = 3;
            if (DevRun.Quiet)
            {
                try { if (AttachConsole(ATTACH_PARENT_PROCESS)) { Console.Out.WriteLine("--dev: " + text); Console.Out.Flush(); } } catch { }
                return;
            }
            try { Dialogs.Message(null, DevRun.Title(Installer.AppName), text); } catch { }
        }

        /// <summary>
        /// The installer window (InstallerForm) of an exe that is not the installed copy; the process ends when it closes.
        /// Its error messages speak of the window (ErrorText), and a failure that ends it says so:
        /// they said "The app keeps running" - there is no app, and the process was ending.
        /// </summary>
        static void RunInstallerWindow()
        {
            _installerWindow = true;
            AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
            try { using (var f = new InstallerForm()) f.ShowDialog(); }
            catch (Exception ex) { ReportError(ex, true, true); }   // the window could not be made, or its loop ended with this: the process ends
        }

        static bool _installerWindow;   // this run shows the installer window (RunInstallerWindow): no app, no Start menu entry yet

        /// <summary>
        /// Sends the command-line commands to the running instance through its pipe and prints the replies to the
        /// console this process was started from (a WinExe has none of its own). Exit code 0 = every reply OK,
        /// 1 = a command was refused, 2 = no answer (NoAnswer says why). Once nobody took the
        /// connection, the commands after it are not tried again: each waited the 3 s for a connection.
        /// </summary>
        static int SendCommands(System.Collections.Generic.List<string> commands)
        {
            bool console = false;
            try { console = AttachConsole(ATTACH_PARENT_PROCESS); } catch { }
            int code = 0;
            string unreached = null;   // the answer once nobody took a connection: the same for every command after it
            foreach (string c in commands)
            {
                string reply = unreached;
                bool answered = false;
                if (reply == null)
                {
                    bool connected;
                    reply = CommandServer.Send(c, 3000, out connected);
                    answered = reply != null;
                    if (!answered) { reply = NoAnswer(connected); if (!connected) unreached = reply; }
                }
                if (!answered) code = 2;
                else if (reply.StartsWith("ERR", StringComparison.Ordinal) && code == 0) code = 1;
                if (console) { try { Console.Out.WriteLine(reply); Console.Out.Flush(); } catch { } }
            }
            return code;
        }

        /// <summary>
        /// Why a command got no answer, after the "ERR " the scripts read - in the user's words (the
        /// setting's name as Settings shows it: it was named in English alone). connected: the running copy took the
        /// connection and did not reply in time. Not connected: no copy runs (this exe is not the installed copy - which
        /// applies the commands it is started with - or nothing at all is installed), or the copy that runs takes no
        /// commands. It said "the running instance did not answer" and blamed the setting whether a copy ran or not.
        /// </summary>
        static string NoAnswer(bool connected)
        {
            if (connected) return "ERR " + L.T("the running app did not answer in time.");
            if (CopyRuns()) return "ERR " + L.F("the running app takes no commands - is \"{0}\" on in Settings › General?", L.T("Accept commands from the command line and scripts"));
            if (Installer.IsInstalled && !Installer.RunningInstalled) return "ERR " + L.F("the app is not running. The installed copy applies the commands it is started with: {0}", Installer.InstalledExe);
            return "ERR " + L.T("the app is not running.");
        }

        /// <summary>true when a copy of the app holds its single-instance lock - this session's or the machine's (one at another integrity level or in another account too).</summary>
        static bool CopyRuns() { return MutexHeld(new[] { MutexName, MachineMutexName }); }

        /// <summary>true when one of the named locks is held by a process (one at another integrity level or in another account too).</summary>
        static bool MutexHeld(string[] names)
        {
            foreach (string name in names)
            {
                try
                {
                    Mutex m;
                    if (MutexAcl.TryOpenExisting(name, MutexRights.Synchronize, out m)) { m.Close(); return true; }
                }
                catch (UnauthorizedAccessException) { return true; }   // it is there, and not ours to open
                catch { }
            }
            return false;
        }

        /// <summary>
        /// Starts this exe again elevated with the same arguments (+ --wait: the new copy retries the single-instance
        /// lock while this one leaves; + --elevated-launch: it never hands over again): through the elevated launch
        /// task when it exists and the arguments fit (no prompt), else through the UAC prompt ("runas"). False when
        /// the user declined or both failed. A development run (--dev, among the arguments it passes on) always takes
        /// the prompt: the launch task starts the installed copy, not this exe.
        /// </summary>
        static bool RelaunchElevated(string[] args)
        {
            var list = new System.Collections.Generic.List<string>();
            // (not the marker of a copy a launch task started: the task that runs the new copy puts its own first)
            if (args != null) foreach (string a in args) if (!string.IsNullOrEmpty(a) && !string.Equals(a.Trim(), Installer.LaunchTaskMarker, StringComparison.OrdinalIgnoreCase)) list.Add(a);
            list.Add("--wait"); list.Add("--elevated-launch");
            if (!DevRun.Enabled && list.Count <= Installer.LaunchTaskMaxArgs && Installer.RunLaunchTask(true, list.ToArray())) return true;
            try
            {
                var psi = new System.Diagnostics.ProcessStartInfo(RgbAppContext.ExePath, Installer.CommandLine(list.ToArray()));
                psi.UseShellExecute = true;
                psi.Verb = "runas";
                psi.WorkingDirectory = System.IO.Path.GetDirectoryName(RgbAppContext.ExePath);
                System.Diagnostics.Process.Start(psi);
                return true;
            }
            catch { return false; }   // ERROR_CANCELLED (1223) when the prompt is declined
        }

        /// <summary>
        /// What an autostart start (--tray) in administrator mode gives the elevated launch task:
        /// the start's remote-control commands as their switches ("profile Gaming": --profile Gaming), in their order, each
        /// while it fits the task's Installer.LaunchTaskMaxArgs arguments - the others go into leftOut, for the log -, then
        /// --wait and --elevated-launch, and --tray first unless the commands passed keep the copy in the tray by themselves
        /// (a start with commands stays there unless --show is among them: Main's startHidden). The fixed three went alone:
        /// a shortcut's "rgb-manager-for-msi-laptops.exe --tray --profile Gaming" started the elevated copy without its profile, and nothing
        /// said so - while a start without --tray hands every argument over (RelaunchElevated). Static: the loop self-test
        /// asks it.
        /// </summary>
        static string[] TrayHandOver(System.Collections.Generic.List<string> commands, System.Collections.Generic.List<string> leftOut)
        {
            var passed = new System.Collections.Generic.List<string>();
            string[] args = TrayHandOverOf(passed);
            foreach (string c in commands)
            {
                passed.Add(c);
                string[] with = TrayHandOverOf(passed);
                if (with.Length <= Installer.LaunchTaskMaxArgs) args = with;
                else { passed.RemoveAt(passed.Count - 1); leftOut.Add(c); }
            }
            return args;
        }

        /// <summary>TrayHandOver's arguments for the commands given (StartArgs.Parse's form: "profile Gaming", "next").</summary>
        static string[] TrayHandOverOf(System.Collections.Generic.List<string> commands)
        {
            var list = new System.Collections.Generic.List<string>();
            if (commands.Count == 0 || commands.Contains("show")) list.Add("--tray");
            foreach (string c in commands)
            {
                int space = c.IndexOf(' ');
                if (space < 0) list.Add("--" + c);
                else { list.Add("--" + c.Substring(0, space)); list.Add(c.Substring(space + 1)); }
            }
            list.Add("--wait"); list.Add("--elevated-launch");
            return list.ToArray();
        }

        /// <summary>
        /// The command line as Main reads it (Parse), the switches in the class summary above. A copy that a
        /// launch task started - Installer.LaunchTaskMarker first, the tasks' own first argument - reads only the switches
        /// the tasks exist for (TaskSwitches) and leaves out everything else (LeftOut, logged). The elevated launch task
        /// starts the installed copy with full rights and no prompt, and any program of the user can run it with arguments
        /// of its choice in the task's "$(ArgN)": --install-to, --uninstall, --for-user / --remove or --ui-shots were done
        /// elevated - an install into a folder of the program's choice, files removed where it named them.
        /// </summary>
        sealed class StartArgs
        {
            public bool Tray, Uninstall, Reset, Wait, Quiet, ElevatedLaunch, Confirmed, Dev, UiWindow;
            public string InstallTo, ForUser, UiShots, UiLang, UiMachine;
            public string[] UiWalk;
            public double UiScale;
            public int UiWidth, UiHeight;
            public readonly System.Collections.Generic.List<string> Commands = new System.Collections.Generic.List<string>();
            public readonly System.Collections.Generic.List<string> Remove = new System.Collections.Generic.List<string>();
            /// <summary>Started by a launch task (the marker first).</summary>
            public bool FromLaunchTask;
            /// <summary>What a launch task's copy left out: every argument that is not one of TaskSwitches (or its value).</summary>
            public readonly System.Collections.Generic.List<string> LeftOut = new System.Collections.Generic.List<string>();

            StartArgs() { }   // Parse makes them

            /// <summary>
            /// The switches the launch tasks pass on - what Installer.RunLaunchTask's callers give them: the autostart's
            /// hand-over (--tray --wait --elevated-launch and the start's commands: Main,
            /// TrayHandOver), a restart's (--wait, --elevated-launch for the elevated one:
            /// MainForm.RestartApplication, StartInstalledCopy) and what a start by hand hands over to its elevated copy
            /// (RelaunchElevated: the remote-control commands --profile / --brightness / --lights with their value, --next,
            /// --prev, --status, --profiles, --show).
            /// </summary>
            static readonly string[] TaskSwitches = { "--tray", "--wait", "--elevated-launch", "--profile", "--brightness", "--lights", "--next", "--prev", "--status", "--profiles", "--show" };

            public static StartArgs Parse(string[] args)
            {
                var a = new StartArgs();
                if (args == null) return a;
                int first = 0;
                if (args.Length > 0 && string.Equals((args[0] ?? "").Trim(), Installer.LaunchTaskMarker, StringComparison.OrdinalIgnoreCase)) { a.FromLaunchTask = true; first = 1; }
                for (int i = first; i < args.Length; i++)
                {
                    string s = (args[i] ?? "").Trim().ToLowerInvariant();
                    if (a.FromLaunchTask && Array.IndexOf(TaskSwitches, s) < 0) { if (s.Length > 0) a.LeftOut.Add(args[i]); continue; }   // (the unused "$(ArgN)" arrive empty)
                    if (s == ConsoleProgram.WindowSwitch) { }   // the app with its window: what it is without any switch on Windows
                    else if (s == "--tray" || s == "-tray" || s == "/tray" || s == "--minimized" || s == "-minimized" || s == "/minimized") a.Tray = true;
                    else if (s == "--uninstall" || s == "/uninstall") a.Uninstall = true;
                    else if (s == "--wait") a.Wait = true;
                    else if (s == "--elevated-launch") a.ElevatedLaunch = true;
                    else if (s == "--confirmed") a.Confirmed = true;   // --uninstall: the question was asked by the copy that started this (elevated) one
                    else if (s == "--ui-shots" && i + 1 < args.Length) a.UiShots = args[++i];
                    else if (s == "--dev") a.Dev = true;
                    else if (s == "--ui-window") a.UiWindow = true;
                    else if (s == "--ui-lang" && i + 1 < args.Length) a.UiLang = args[++i];
                    else if (s == "--ui-machine" && i + 1 < args.Length) a.UiMachine = args[++i].Trim().ToLowerInvariant();
                    else if (s == "--ui-walk" && i + 1 < args.Length) a.UiWalk = args[++i].Split('|');
                    else if (s == "--ui-scale" && i + 1 < args.Length) { double sc; if (double.TryParse(args[++i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out sc) && sc >= 0.5 && sc <= 5) a.UiScale = sc; }
                    else if (s == "--ui-size" && i + 1 < args.Length)
                    {
                        string[] wh = args[++i].Split('x'); int uw, uh;
                        if (wh.Length == 2 && int.TryParse(wh[0], out uw) && int.TryParse(wh[1], out uh)) { a.UiWidth = uw; a.UiHeight = uh; }
                    }
                    else if (s == "--quiet" || s == "/quiet" || s == "/s") a.Quiet = true;
                    else if (s == "--install-to" && i + 1 < args.Length) a.InstallTo = args[++i];   // silent install (scripts, tests, the installer window)
                    else if (s == "--from" && i + 1 < args.Length) Installer.InstallOrigin = args[++i] == Installer.FromWinget ? Installer.FromWinget : null;   // winget's installer switches
                    else if (s == "--no-updates") Installer.LookForUpdatesOff = true;   // the setup's switches (Installer.LookForUpdatesOff ...)
                    else if (s == "--first-install") Installer.FirstInstall = true;
                    else if (s == "--language" && i + 1 < args.Length) { string code = args[++i]; if (L.Available().Exists(l => l.Code == code)) Installer.Language = code; }
                    else if (s == "--no-autostart") Installer.AutostartOff = true;
                    else if (s == "--desktop-shortcut") Installer.WantsDesktopShortcut = true;
                    else if (s == "--delete-data") Installer.DeleteDataToo = true;
                    else if (s == "--reset") a.Reset = true;
                    // given by an install / uninstall run to its elevated copy: the account it is for, and
                    // the folders whose copy of the app that copy removes when it runs as another account (RunSilentInstall)
                    else if (s == "--for-user" && i + 1 < args.Length) a.ForUser = args[++i];
                    else if (s == "--remove" && i + 1 < args.Length) a.Remove.Add(args[++i]);
                    else if ((s == "--profile" || s == "--brightness" || s == "--lights") && i + 1 < args.Length) a.Commands.Add(s.Substring(2) + " " + args[++i]);
                    else if (s == "--next" || s == "--prev" || s == "--status" || s == "--profiles" || s == "--show") a.Commands.Add(s.Substring(2));
                }
                return a;
            }
        }

        /// <summary>Which copy holds the single-instance lock: none (this one has it now), one in this session, one in another account's session.</summary>
        enum RunningCopy { None, ThisSession, OtherAccount }

        /// <summary>
        /// The single-instance locks a copy holds: its session's and the machine's ("Global\"; none for the screenshot
        /// runs, whose lock is their data folder's). Release lets go of what it holds; a lock that holds nothing lets
        /// go of nothing.
        /// </summary>
        sealed class InstanceLock : IDisposable
        {
            public void Dispose() { Release(); }
            public Mutex Session, Machine;
            /// <summary>
            /// An install or uninstall run's exit request (ExitRequestName; null: none), held with the
            /// locks and let go with them - or before, when the run stops waiting for the running copy (Withdraw).
            /// </summary>
            public EventWaitHandle Request;
            public void Release()
            {
                ReleaseMutex(Machine); Machine = null;
                ReleaseMutex(Session); Session = null;
                Withdraw();
            }
            /// <summary>Lets the exit request go: a question of the running copy answered with leaving after this keeps the app running (MainForm.LeavesForSignal).</summary>
            public void Withdraw()
            {
                try { if (Request != null) Request.Close(); } catch { }
                Request = null;
            }
        }

        /// <summary>
        /// Takes this instance's single-instance locks - its session's first, then the machine's -, retrying for waitMs
        /// (an instance that was just asked to exit is still closing). ThisSession when this session's lock stayed taken
        /// (a copy runs here: a second start shows its window); OtherAccount when only the machine's did - the copy that
        /// holds it runs in another session, since every copy takes its session's lock first. A shots run has no
        /// machine's lock (its data folder's lock is its session's).
        /// </summary>
        static RunningCopy AcquireInstanceLock(MutexSecurity ms, int waitMs, out InstanceLock held)
        {
            return AcquireInstanceLock(MutexNameNow, UiTest.Enabled ? null : MachineMutexName, ms, waitMs, out held);
        }

        /// <summary>AcquireInstanceLock with the locks' names given (machineName null: none) - the self-test's own names.</summary>
        static RunningCopy AcquireInstanceLock(string sessionName, string machineName, MutexSecurity ms, int waitMs, out InstanceLock held)
        {
            held = new InstanceLock();
            var waited = System.Diagnostics.Stopwatch.StartNew();   // a span: a wall-clock deadline waits longer when the clock is set back
            while (true)
            {
                bool createdNew;
                RunningCopy found;
                Mutex session = AcquireMutex(sessionName, ms, 0, out createdNew);
                if (!createdNew) found = RunningCopy.ThisSession;
                else
                {
                    held.Session = session;
                    if (machineName == null) return RunningCopy.None;
                    held.Machine = AcquireMutex(machineName, ms, 0, out createdNew);
                    if (createdNew) return RunningCopy.None;
                    held.Release();
                    found = RunningCopy.OtherAccount;
                }
                if (waited.ElapsedMilliseconds >= waitMs) return found;
                Thread.Sleep(200);
            }
        }

        /// <summary>Takes the named mutex, retrying for waitMs; null (createdNew false) when it stayed taken.</summary>
        static Mutex AcquireMutex(string name, MutexSecurity ms, int waitMs, out bool createdNew)
        {
            var waited = System.Diagnostics.Stopwatch.StartNew();   // (as AcquireInstanceLock)
            while (true)
            {
                Mutex m = null;
                createdNew = false;
                try { m = MutexAcl.Create(true, name, out createdNew, ms); }
                catch (UnauthorizedAccessException) { createdNew = false; }   // exists at another integrity level / account → another instance runs
                catch { createdNew = true; return null; }                     // no mutex support: run anyway
                if (createdNew) return m;
                if (m != null) { try { m.Close(); } catch { } }
                if (waited.ElapsedMilliseconds >= waitMs) return null;
                Thread.Sleep(200);
            }
        }

        /// <summary>
        /// How long StopRunningInstance gives the running copy to leave: one budget for all its
        /// locks (WaitForInstanceLocks) - the time MainForm.ExitForSignal's summary names. Not while
        /// the copy's question is open, unless --quiet: the run waits for the answer then.
        /// </summary>
        const int StopWaitMs = 12000;

        /// <summary>The short retry of this session's lock once the machine's has been taken (WaitForInstanceLocks).</summary>
        const int SessionLockRetryMs = 2000;

        /// <summary>
        /// How long the question's marker is gone, the locks still held, before the run takes it that
        /// the copy stayed (WaitForInstanceLocks): a copy that leaves lets its locks go before its marker (Main's end), but one
        /// that ends in a crash lets every handle go at once, in an order the run cannot count on.
        /// </summary>
        const int QuestionGoneMs = 1000;

        /// <summary>
        /// Asks the running instance to leave through its exit events (the machine's reaches a copy in another
        /// account's session too) and waits until the single-instance locks are free (12 s for all of them: StopWaitMs,
        /// WaitForInstanceLocks) - or, unless quiet, as long as the copy's question about unsaved
        /// changes is open. The locks are kept and returned, so nothing starts while the caller installs or uninstalls;
        /// the caller releases them. stayed: why the copy stays - kept open at its question, or the question still open at
        /// the end of a quiet run's budget -, the caller then stops without touching anything; null when the copy left, or
        /// showed no question and did not leave in the budget (the caller goes on without it). The run's exit
        /// request (ExitRequestName) is made before the signals and held with the locks: the copy asks for it once its
        /// question is answered with leaving (MainForm.LeavesForSignal).
        /// </summary>
        static InstanceLock StopRunningInstance(MutexSecurity ms, bool quiet, out string stayed)
        {
            EventWaitHandle request = CreateMarker(ExitRequestName);
            SignalEvent(MachineExitEventName);
            SignalEvent(ExitEventName);
            return WaitForInstanceLocks(MutexName, MachineMutexName, ExitQuestionName, request, ms, StopWaitMs, quiet, out stayed);
        }

        /// <summary>
        /// The single-instance locks alone, with no exit request - no signal, no marker, no
        /// question looked at: the copy that waited for another account's elevated copy takes them to write the account's part
        /// once that copy put the files in place, as it asked the running copy to leave already (InstallFilesForAnotherAccount,
        /// UninstallFilesForAnotherAccount). It asked again (StopRunningInstance): a copy that was kept open at its question
        /// asked the same question a second time, some 12 s after the first.
        /// </summary>
        static InstanceLock TakeInstanceLocks(MutexSecurity ms)
        {
            string stayed;   // (no question is looked at: always null)
            return WaitForInstanceLocks(MutexName, MachineMutexName, null, null, ms, StopWaitMs, false, out stayed);
        }

        /// <summary>
        /// StopRunningInstance's wait, the names given (the loop self-test's own): this session's lock and the
        /// machine's, in one budget (budgetMs). Each had 12 s of its own: a copy that held on - its question about
        /// unsaved edits not answered - kept the install waiting 24 s with nothing on the screen, while the window's
        /// summary said 12 s. And once the machine's lock is taken - the copy that held it has left - this session's is
        /// taken too when it is free (a short retry): a copy here holds both and lets them go together, and when the
        /// session's wait had ended a moment before, the install went on without it - a start by hand meanwhile found
        /// it free and the machine's taken, and said the app ran in another Windows account. And the running copy's
        /// question (questionName; null: none is looked at) is waited for: while MainForm.ExitForSignal asks about
        /// unsaved changes or an open dialog page - its marker held -, the budget does not run out. Answered with
        /// leaving (the marker set): the copy has the budget again to leave in, and the run goes on. Answered with
        /// staying (the marker gone, the locks still held QuestionGoneMs later): stayed says why, and the caller stops
        /// without touching anything. quiet (--quiet: nobody may be there to answer): the budget runs as for a copy
        /// without a question; a question still open at its end makes the run withdraw its request (request, the marker
        /// MainForm.LeavesForSignal asks for) and look once more - a question answered with leaving in that moment may
        /// have seen the request, and is waited for; one still open is not. The run went on after the 12 s with the
        /// question open: an install put the new exe in place beside the copy that still ran (or failed:
        /// Installer.CopyExeWithRetry), an uninstall removed the entries - and a Save / Don't save after that closed
        /// the app with no copy left running. A copy that shows no question keeps the one budget: the run goes on
        /// without it at the end.
        /// </summary>
        static InstanceLock WaitForInstanceLocks(string sessionName, string machineName, string questionName, EventWaitHandle request,
                                                 MutexSecurity ms, int budgetMs, bool quiet, out string stayed)
        {
            stayed = null;
            var held = new InstanceLock();
            held.Request = request;
            bool sessionFree = false, machineFree = false, asked = false, leaving = false, withdrawn = false;
            var waited = System.Diagnostics.Stopwatch.StartNew();   // the budget (a span, as AcquireInstanceLock's): started again while the question is open, and when it is answered with leaving
            var gone = new System.Diagnostics.Stopwatch();          // since the question's marker was seen gone, the locks still held
            while (true)
            {
                bool createdNew;
                // a lock is free once it could be made afresh (or there is no lock support: AcquireMutex's createdNew)
                if (!sessionFree) { held.Session = AcquireMutex(sessionName, ms, 0, out createdNew); sessionFree = createdNew; }
                if (!machineFree) { held.Machine = AcquireMutex(machineName, ms, 0, out createdNew); machineFree = createdNew; }
                if (sessionFree && machineFree) return held;
                MarkerState question = questionName == null ? MarkerState.None : MarkerOf(questionName);
                if (question == MarkerState.Set)
                {
                    if (!leaving) waited.Restart();   // answered with leaving: the budget again, for the copy to leave in
                    asked = leaving = true;
                    gone.Reset();
                }
                else if (question == MarkerState.Held)
                {
                    if (withdrawn) { stayed = "its question about unsaved changes was not answered within " + (budgetMs / 1000) + " s (--quiet)"; return held; }
                    asked = true;
                    gone.Reset();
                    if (!quiet) waited.Restart();   // open: the budget does not run out while the user is asked
                }
                else if (asked)
                {
                    // gone: answered with staying - or the copy ended, and its locks are free a moment later
                    if (!gone.IsRunning) gone.Start();
                    else if (gone.ElapsedMilliseconds >= QuestionGoneMs)
                    {
                        stayed = withdrawn ? "its question about unsaved changes was not answered within " + (budgetMs / 1000) + " s (--quiet)"
                                           : "it was kept open at its question about unsaved changes";
                        return held;
                    }
                }
                if (!gone.IsRunning && waited.ElapsedMilliseconds >= budgetMs)
                {
                    // --quiet, the question still open: the request is withdrawn first, then the question is looked at once more
                    if (question == MarkerState.Held && !withdrawn) { held.Withdraw(); withdrawn = true; continue; }
                    // over for a copy that shows no question, or did not leave once it said it would: the run goes on without it
                    // - with this session's lock as well when the machine's is had (a short retry)
                    if (held.Machine != null && held.Session == null) held.Session = AcquireMutex(sessionName, ms, SessionLockRetryMs, out createdNew);
                    return held;
                }
                Thread.Sleep(200);
            }
        }

        /// <summary>What a marker of the exit request's says (MarkerOf): no process holds it, held (unset), set.</summary>
        enum MarkerState { None, Held, Set }

        /// <summary>
        /// The state of a marker of the exit request's (ExitQuestionName, ExitRequestName), held by
        /// another process - one at another integrity level or in another account too: one that is there and not ours to open
        /// counts as held.
        /// </summary>
        static MarkerState MarkerOf(string name)
        {
            EventWaitHandle ev = null;
            try { if (!EventWaitHandleAcl.TryOpenExisting(name, EventWaitHandleRights.Synchronize, out ev)) return MarkerState.None; }
            catch (UnauthorizedAccessException) { return MarkerState.Held; }   // there, and not ours to read
            catch { return MarkerState.None; }
            try { return ev.WaitOne(0) ? MarkerState.Set : MarkerState.Held; }   // (a manual-reset event: the look does not unset it)
            catch { return MarkerState.Held; }
            finally { ev.Close(); }
        }

        /// <summary>
        /// A marker of the exit request's (ExitQuestionName, ExitRequestName): a named manual-reset
        /// event, made unset - or opened and unset, when a handle of an earlier one is still open somewhere (the other side
        /// looks at it a moment at a time). Null when it can be neither: the other side then sees none.
        /// </summary>
        static EventWaitHandle CreateMarker(string name)
        {
            try
            {
                bool createdNew;
                var ev = EventWaitHandleAcl.Create(false, EventResetMode.ManualReset, name, out createdNew, SignalSecurity());
                if (!createdNew) ev.Reset();
                return ev;
            }
            catch { return null; }
        }

        /// <summary>
        /// true while an install or uninstall run of this version waits for the running copy to leave
        /// or works with its locks (its marker, ExitRequestName): MainForm.ExitForSignal asks it at the signal and once its
        /// question is answered with leaving. A run of an older version may hold none.
        /// </summary>
        internal static bool ExitRequestWaits() { return MarkerOf(ExitRequestName) != MarkerState.None; }

        /// <summary>The marker MainForm.ExitForSignal holds while its question is open (ExitQuestionName): the run that asked waits for the answer. Null when it cannot be made.</summary>
        internal static EventWaitHandle OpenExitQuestion() { return CreateMarker(ExitQuestionName); }

        /// <summary>
        /// The question's marker once it was answered with leaving (MainForm.ExitForSignal): set, and
        /// held until this copy has let its locks go at the end of Main - the run that asked takes them then, and goes on. Let
        /// go first, it would tell the run that the copy stayed.
        /// </summary>
        internal static EventWaitHandle LeavingQuestion;

        static void ReleaseMutex(Mutex m)
        {
            try { if (m != null) { m.ReleaseMutex(); m.Close(); } } catch { }
        }

        /// <summary>
        /// How long the signal waiter takes the other exit event as part of the same request: an
        /// install or uninstall sets the machine's and this session's one right after the other (StopRunningInstance).
        /// </summary>
        const int ExitSignalMergeMs = 300;

        // background thread: wakes up when another process signals one of the named events (either exit event: this
        // session's or the machine's)
        static void WaitForSignals(EventWaitHandle show, EventWaitHandle exit, EventWaitHandle machineExit)
        {
            var handles = new System.Collections.Generic.List<WaitHandle>();
            if (show != null) handles.Add(show);
            if (exit != null) handles.Add(exit);
            if (machineExit != null) handles.Add(machineExit);
            WaitHandle[] arr = handles.ToArray();
            while (!_exiting)
            {
                try
                {
                    int i = WaitHandle.WaitAny(arr, 1000);
                    if (i == WaitHandle.WaitTimeout) continue;
                    if (_exiting) break;
                    // the two exit events of one request are one signal: the other one, set right
                    // after (or before) this one, is taken with it. Each woke the waiter and asked the window to leave, and the
                    // second call's DialogsLetGo closed the first one's open question unanswered (MainForm.ExitForSignal holds
                    // a signal that comes while its question is open to bringing the window up)
                    if (arr[i] != show)
                    {
                        EventWaitHandle other = arr[i] == exit ? machineExit : exit;
                        if (other != null) other.WaitOne(ExitSignalMergeMs);
                    }
                    MainForm f = _form;
                    if (f == null || f.IsDisposed) continue;
                    if (arr[i] == show) f.BeginInvoke((Action)f.RestoreFromTray);
                    else f.BeginInvoke((Action)f.ExitForSignal);   // unsaved edits are asked about first
                }
                catch (ObjectDisposedException) { break; }
                catch (Exception) { }
            }
        }

        /// <summary>
        /// The named auto-reset event, created if it does not exist yet. Falls back to opening an existing one with
        /// just the rights needed to signal it, then to a plain unsecured create, so a leftover object from an
        /// earlier instance can never leave this one without its signals. Null only when all three fail.
        /// </summary>
        static EventWaitHandle OpenOrCreateEvent(string name, EventWaitHandleSecurity security)
        {
            bool createdNew;
            try { return EventWaitHandleAcl.Create(false, EventResetMode.AutoReset, name, out createdNew, security); }
            catch { }
            try { return EventWaitHandleAcl.OpenExisting(name, EventWaitHandleRights.Synchronize | EventWaitHandleRights.Modify); }
            catch { }
            try { return new EventWaitHandle(false, EventResetMode.AutoReset, name, out createdNew); }
            catch { }
            return null;
        }

        /// <summary>
        /// The rights of the app's named events - its signals and the exit request's markers: Everyone
        /// may wait for them and set them (an install or uninstall run of another account, an elevated one). The owner needs
        /// full control as well: the constructor OPENS the object when the name already exists (a previous instance's event
        /// can outlive it while another handle is held) and asks for full control to do it. With only the Everyone rule in
        /// the DACL that open is denied, and the app would then run with no exit event at all — silently ignoring "stop the
        /// running instance" from the uninstaller.
        /// </summary>
        static EventWaitHandleSecurity SignalSecurity()
        {
            var es = new EventWaitHandleSecurity();
            es.AddAccessRule(new EventWaitHandleAccessRule(new SecurityIdentifier(WellKnownSidType.WorldSid, null), EventWaitHandleRights.Synchronize | EventWaitHandleRights.Modify, AccessControlType.Allow));
            try
            {
                SecurityIdentifier self = WindowsIdentity.GetCurrent().User;
                if (self != null) es.AddAccessRule(new EventWaitHandleAccessRule(self, EventWaitHandleRights.FullControl, AccessControlType.Allow));
            }
            catch { }
            return es;
        }

        /// <summary>Sets a named event created by the running instance. False when it does not exist or is not writable.</summary>
        static bool SignalEvent(string name)
        {
            try
            {
                using (EventWaitHandle ev = EventWaitHandleAcl.OpenExisting(name, EventWaitHandleRights.Synchronize | EventWaitHandleRights.Modify))
                {
                    ev.Set();
                    return true;
                }
            }
            catch { return false; }
        }

        /// <summary>
        /// A log line before the data folder may be prepared (an install run): written into the folder that holds the
        /// data right now - when that is there, with nothing made and no setting read (AppStore.AppendLog). It made a
        /// whole store for the line: the folder tree, and the settings read, which keeps a broken file aside while the
        /// copy that owns the folder may still run.
        /// </summary>
        static void LogEarly(string message) { AppStore.AppendLog(AppStore.DefaultDataDir, message); }

        /// <summary>
        /// What an install or an uninstall run does outside its own process, one step each: the real
        /// work (RealSteps), or the loop self-test's stand-ins, which record what a run asked for. The protocol between a
        /// run and its elevated copy - which exit code leads to which half, and that another account's elevated copy never
        /// writes the account's part - is checked so, without an elevated copy, the registry, the running copy or the
        /// user's data.
        /// </summary>
        sealed class InstallSteps
        {
            // the files halves are told the account they work for (the elevated copy of another
            // account: its caller's, --for-user), whose record they write or take away beside the exe; an uninstall's files
            // half says whether the files stayed for another account (kept)
            public delegate bool FolderStep(string dir, out string error);
            public delegate bool AccountFilesStep(string dir, string sid, out string error);
            public delegate bool AccountStep(out string error);
            public delegate bool UninstallStep(out bool kept, out string error);
            public delegate bool FilesStep(string dir, bool running, string sid, out bool kept, out string error);
            public delegate bool ElevatedStep(string[] args, out int exitCode, out string error);
            public delegate Action StopStep(bool quiet, out string stayed);

            public Func<string, bool> NeedsElevationFor;                        // Installer.NeedsElevationFor
            public ElevatedStep RunElevated;                                    // Installer.RunElevatedAndWait
            public StopStep StopRunning;                                        // StopRunningInstance: the running copy leaves; the Action lets its locks go - stayed: why the run stops untouched
            public Func<Action> TakeLocks;                                      // TakeInstanceLocks: the locks alone, with no exit request
            public FolderStep Install, InstallForUser;                          // Installer's
            public AccountFilesStep InstallFiles;                               // Installer.InstallFiles
            public Action<string, System.Collections.Generic.IEnumerable<string>, string> RemoveOldCopies;   // Installer.RemoveOldCopies
            public UninstallStep Uninstall;                                     // Installer.Uninstall
            public AccountStep UninstallForUser;                                // Installer.UninstallForUser
            public AccountStep DeleteData;                                      // Installer.DeleteUserData
            public FilesStep UninstallFiles;                                    // Installer.UninstallFiles
            public Action<string> RemoveRunningCopy;                           // Installer.RemoveRunningCopy
            public Func<AppStore> LiveStore;                                    // the data folder once the install or uninstall is done (its log)
            public Action<string> Log;                                          // LogEarly
            public Action<AppStore> StartInstalled;                             // StartInstalledCopy
            public Action<string, AppStore> StartPrevious;                      // StartPreviousCopy
            public Action<string, string> Tell;                                 // a message to the user (title, text): Dialogs.Message - never with --quiet
        }

        /// <summary>The real steps of an install or uninstall run; ms guards the single-instance locks it holds while it works.</summary>
        static InstallSteps RealSteps(MutexSecurity ms)
        {
            var s = new InstallSteps();
            s.NeedsElevationFor = Installer.NeedsElevationFor;
            s.RunElevated = Installer.RunElevatedAndWait;
            s.StopRunning = delegate(bool quiet, out string stayed) { InstanceLock held = StopRunningInstance(ms, quiet, out stayed); return new Action(held.Release); };
            s.TakeLocks = delegate { InstanceLock held = TakeInstanceLocks(ms); return new Action(held.Release); };
            s.Install = Installer.Install; s.InstallFiles = Installer.InstallFiles; s.InstallForUser = Installer.InstallForUser;
            s.RemoveOldCopies = Installer.RemoveOldCopies;
            s.Uninstall = Installer.Uninstall; s.UninstallForUser = Installer.UninstallForUser; s.DeleteData = Installer.DeleteUserData;
            s.UninstallFiles = Installer.UninstallFiles;
            s.RemoveRunningCopy = Installer.RemoveRunningCopy;
            s.LiveStore = delegate { return new AppStore(); };
            s.Log = LogEarly;
            s.StartInstalled = StartInstalledCopy;
            s.StartPrevious = StartPreviousCopy;
            s.Tell = delegate(string title, string text) { Dialogs.Message(null, title, text); };
            return s;
        }

        /// <summary>
        /// An install or uninstall run (--install-to, --uninstall). It has none of the handlers the app
        /// and the installer window hook: anything unexpected in it is logged here and told unless --quiet (a bad
        /// --install-to folder ended in Windows' crash report), and the exit code (ElevatedFailed) tells a caller waiting
        /// for this run as its elevated copy to log it and start the copy that was running again. The elevated copy of
        /// another account logs nothing: its log would be the administrator's, in a data folder made in that profile.
        /// </summary>
        static void RunInstallRun(bool uninstall, string installTo, bool quiet, bool confirmed, string forUser, System.Collections.Generic.List<string> remove, InstallSteps steps)
        {
            // --for-user is an account's SID or the run does nothing: it names a file beside the exe
            // (Installer.RecordAccount, LeaveCopy) that the elevated copy writes or deletes, and was used as it came. Taken in
            // Windows' spelling from here on. Nothing is logged or told: no copy of the app passes another text
            if (forUser != null)
            {
                string sid = Installer.ValidSid(forUser);
                if (sid == null) { Environment.ExitCode = ElevatedFailed; return; }
                forUser = sid;
            }
            try
            {
                if (uninstall) RunUninstall(quiet, confirmed, forUser, remove, steps);
                else RunSilentInstall(installTo, quiet, forUser, remove, steps);
            }
            catch (Exception ex)
            {
                Environment.ExitCode = ElevatedFailed;
                if (Installer.IsCurrentUser(forUser)) steps.Log((uninstall ? "Uninstall" : "Install to " + installTo) + ": FAILED (" + ex + ")");
                if (!quiet)
                {
                    string told = uninstall ? L.T("The app could not be removed completely:") : L.T("The app could not be installed:");
                    try { steps.Tell(Installer.AppName, told + " " + L.Why(ex)); } catch { }
                }
            }
        }

        /// <summary>What the copy that waited for its elevated copy does next (AfterElevated).</summary>
        enum ElevatedOutcome { Done, AccountsPart, Stayed, Failed }

        /// <summary>
        /// The elevated copy's exit code, read by the copy that waited for it (RunSilentInstall,
        /// RunUninstall): ElevatedDone and ElevatedToldFailure - nothing is left (this account's elevated copy did it all,
        /// and told and dealt with a failure; its code is the run's); ElevatedFilesDone and
        /// ElevatedFilesKept - the account's part (another account's elevated copy did the files, or left them for an
        /// account that still uses them); ElevatedStayed - nothing was touched, as the running
        /// copy stayed (another account's elevated copy told it unless --quiet; the caller logs it and starts nothing, the
        /// copy runs); anything else - ElevatedFailed, or an end no copy of this exe gives (a crash) - failed.
        /// </summary>
        static ElevatedOutcome AfterElevated(int code)
        {
            if (code == ElevatedDone || code == ElevatedToldFailure) return ElevatedOutcome.Done;
            if (code == ElevatedFilesDone || code == ElevatedFilesKept) return ElevatedOutcome.AccountsPart;
            if (code == ElevatedStayed) return ElevatedOutcome.Stayed;
            return ElevatedOutcome.Failed;
        }

        /// <summary>
        /// --install-to &lt;folder&gt;: installs this exe there without any question (scripts, tests, and the hand-over
        /// from the windows: the installer window, Settings' "Update to X"). The folder is Program Files unless a
        /// script names another. The running instance is asked to leave first, and the installed copy is started at the
        /// end, with the user's normal rights unless the settings say administrator. A failure goes to the log (and a
        /// message unless --quiet), and the copy that was running is started again, so the user is never left without
        /// the app. A running copy that stays - kept open at its question about unsaved changes, or the question still
        /// open at the end of --quiet's 12 s (StopRunningInstance) - ends the run before anything is touched: logged,
        /// told unless --quiet, exit code 1, and nothing is started (that copy runs).
        ///
        /// A folder this process may not write to: this exe is started again elevated (the one UAC prompt) with
        /// --for-user (this account) and --remove (the old copies' folders), and this copy waits for it.
        /// An administrator's account gives its own rights: that copy does all the work and ends. A standard
        /// account's prompt takes an administrator's password, and the elevated copy runs as that administrator - the
        /// Apps entry, the autostart entries, the Start menu shortcut and the data folder it wrote were the
        /// administrator's, and the user got an exe in Program Files and nothing else. That copy puts the files in place
        /// alone (InstallFilesForAnotherAccount) and this one writes the account's part. What the elevated copy's exit
        /// code leaves for this one: AfterElevated. This run's own exit code says how it
        /// went - it said 0 whenever it had waited for an elevated copy, the prompt declined or the install failed alike.
        /// </summary>
        static void RunSilentInstall(string dir, bool quiet, string forUser, System.Collections.Generic.List<string> remove, InstallSteps steps)
        {
            bool mine = Installer.IsCurrentUser(forUser);
            string target, bad;
            if (!Installer.TryNormalizeInstallDir(dir, out target, out bad))
            {
                // a text that is no folder: logged and said like every other failure (it ended in Windows' crash report)
                Environment.ExitCode = ElevatedFailed;
                if (mine) steps.Log("Install to " + dir + ": FAILED (" + bad + ")");   // (not in another account's elevated copy: RunInstallRun)
                if (!quiet) steps.Tell(L.T("Install"), L.T("The app could not be installed:") + " " + bad);
                return;
            }
            if (!mine) { InstallFilesForAnotherAccount(target, quiet, forUser, remove, steps); return; }
            string previousExe = Installer.IsInstalled ? Installer.InstalledExe : null;
            System.Collections.Generic.List<string> old = Installer.OldCopyDirs(target);
            bool filesDone = false;
            if (steps.NeedsElevationFor(target))
            {
                var a = new System.Collections.Generic.List<string>(); a.Add("--install-to"); a.Add(target); a.Add("--for-user"); a.Add(Installer.CurrentUserSid);
                foreach (string d in old) { a.Add("--remove"); a.Add(d); }
                if (quiet) a.Add("--quiet");
                if (Installer.InstallOrigin != null) { a.Add("--from"); a.Add(Installer.InstallOrigin); }
                if (Installer.LookForUpdatesOff) a.Add("--no-updates");
                if (Installer.FirstInstall) a.Add("--first-install");
                if (Installer.Language != null) { a.Add("--language"); a.Add(Installer.Language); }
                if (Installer.AutostartOff) a.Add("--no-autostart");
                if (Installer.WantsDesktopShortcut) a.Add("--desktop-shortcut");
                int code; string err;
                if (!steps.RunElevated(a.ToArray(), out code, out err))
                {
                    Environment.ExitCode = ElevatedFailed;
                    steps.Log("Install to " + target + ": administrator rights are needed - the prompt was declined or failed (" + err + "); nothing was changed");
                    // and told unless --quiet, as every other failure of the run and the uninstall's
                    // declined prompt: the installer window and "Update to X" close as they start this run, and a declined
                    // prompt left the user with nothing to see
                    if (!quiet) steps.Tell(L.T("Install"), L.T("The app could not be installed:") + " " + err);
                    return;
                }
                ElevatedOutcome next = AfterElevated(code);
                if (next == ElevatedOutcome.Done) { Environment.ExitCode = code; return; }   // this account's elevated copy: it did the rest, and logged and told it
                if (next == ElevatedOutcome.Stayed)
                {
                    // another account's copy found the running copy staying, and told it unless --quiet:
                    // nothing was touched, and that copy runs - nothing is started
                    Environment.ExitCode = ElevatedToldFailure;
                    steps.Log("Install to " + target + ": nothing was changed - the running app stayed (the elevated copy found it so)");
                    return;
                }
                if (next == ElevatedOutcome.Failed)
                {
                    // another account's copy failed (it told unless --quiet), or any copy ended unexpectedly
                    Environment.ExitCode = ElevatedFailed;
                    steps.Log("Install to " + target + ": FAILED in the elevated copy (exit code " + code + ")");
                    steps.StartPrevious(previousExe, null);
                    return;
                }
                filesDone = true;   // another account's rights: the files are in place, this account's part is done here
            }
            // once another account's copy put the files in place, the locks alone: that copy asked
            // the running one to leave already, and a second request asked a copy that was kept open the same question again
            string stayed = null;
            Action release = filesDone ? steps.TakeLocks() : steps.StopRunning(quiet, out stayed);
            if (stayed != null)
            {
                // the running copy stays: nothing is touched, nothing is started (it runs), and it is said.
                // The run went on after the 12 s and tried to replace the exe of a copy that still ran
                release();
                Environment.ExitCode = ElevatedToldFailure;
                steps.Log("Install to " + target + ": nothing was changed - the running app stayed: " + stayed);
                if (!quiet) steps.Tell(L.T("Install"), L.T("Nothing was installed: the app is still open."));
                return;
            }
            string error;
            bool ok = filesDone ? steps.InstallForUser(target, out error) : steps.Install(target, out error);
            if (ok && filesDone) steps.RemoveOldCopies(target, old, Installer.CurrentUserSid);   // what that copy left for this account
            AppStore store = steps.LiveStore();   // after the instance left: the live folder
            if (ok) store.SaveSettings();   // the live folder's settings in this copy's format (a first installation gets its file here); autostart is Install's (Windows' own entry). (It never throws)
            release();
            store.Log("Install to " + target + ": " + (ok ? "ok" : "FAILED") + (error != null ? " (" + error + ")" : "") + (Installer.IsElevated ? " [with administrator rights]" : "")
                      + (filesDone ? " [the files with another account's administrator rights]" : "") + ", v" + Installer.Version);
            Environment.ExitCode = ok ? ElevatedDone : ElevatedToldFailure;
            if (ok) { steps.StartInstalled(store); return; }
            if (!quiet) steps.Tell(L.T("Install"), L.T("The app could not be installed:") + " " + error);
            steps.StartPrevious(previousExe, store);
        }

        /// <summary>
        /// After a failed install: the copy that was running is started again (it was asked to leave), so the user is never
        /// left without the app. With the user's normal rights unless the settings ask for
        /// administrator rights, as after a good install (StartInstalledCopy): an elevated install run went on to start it
        /// as its child, which inherits the elevation - the app ran as administrator for the session with "Run with
        /// administrator rights" off. The normal-level launch task starts the installed copy alone (Installer.AutostartTarget):
        /// a copy elsewhere, or a task that does not start, is started directly, and the log says so.
        /// </summary>
        static void StartPreviousCopy(string previousExe, AppStore store)
        {
            if (previousExe == null || !System.IO.File.Exists(previousExe)) return;
            Action<string> log = delegate(string line) { if (store != null) store.Log(line); else LogEarly(line); };
            if (PreviousThroughTask(Installer.IsElevated, AdminAsked(), previousExe, Installer.AutostartTarget))
            {
                if (Installer.CreateLaunchTask(false) && Installer.RunLaunchTask(false, new[] { "--wait" })) return;
                log("Install: the normal-level launch task could not start the previous copy; it starts with this process's rights this once");
            }
            else if (Installer.IsElevated && !AdminAsked()) log("Install: the previous copy is not the one the launch task starts; it starts with this process's rights this once");
            string e2;
            if (Installer.StartProcess(previousExe, new[] { "--wait" }, out e2)) return;
            log("Install: the previous copy could not be started again (" + e2 + ")");
        }

        /// <summary>
        /// Whether the copy started again after a failed install goes through the normal-level launch
        /// task: this process is elevated (its child would inherit it), the settings do not ask for administrator rights,
        /// and the copy is the one the task starts (taskTarget). Static: the loop self-test asks it.
        /// </summary>
        static bool PreviousThroughTask(bool elevated, bool adminAsked, string previousExe, string taskTarget)
        {
            return elevated && !adminAsked && Installer.PathsEqual(previousExe, taskTarget);
        }

        /// <summary>
        /// "Run with administrator rights" as the saved settings have it - read from the file alone (AppStore.PeekSettings):
        /// a whole store was made for the one value after an install.
        /// </summary>
        static bool AdminAsked()
        {
            AppSettings saved = AppStore.PeekSettings();
            return saved != null && saved.RunAsAdmin;
        }

        /// <summary>
        /// The elevated copy of another account's install (--for-user names another account): the
        /// Program Files work alone - the running copy is asked to leave, the exe and the language packs go into the
        /// folder, the old copies the caller named (--remove) are removed. The account's part is the caller's: written
        /// here it would be this administrator's. Nothing is logged here, an unexpected failure neither (RunInstallRun):
        /// the log is in the caller's data folder, and one written here would make a data folder in the administrator's
        /// profile. The exit code says how it went, and a failure is told unless --quiet. The
        /// account the files are for is the caller's (forUser): its record goes beside the exe, and it leaves the old copies.
        /// A running copy that stays (StopRunningInstance) ends it before anything is touched:
        /// ElevatedStayed, told unless --quiet - the caller logs it, and asks the running copy nothing more.
        /// </summary>
        static void InstallFilesForAnotherAccount(string target, bool quiet, string forUser, System.Collections.Generic.List<string> remove, InstallSteps steps)
        {
            string stayed;
            Action release = steps.StopRunning(quiet, out stayed);
            if (stayed != null)
            {
                release();
                Environment.ExitCode = ElevatedStayed;
                if (!quiet) steps.Tell(L.T("Install"), L.T("Nothing was installed: the app is still open."));
                return;
            }
            string error;
            bool ok = steps.InstallFiles(target, forUser, out error);
            if (ok) steps.RemoveOldCopies(target, remove, forUser);
            release();
            Environment.ExitCode = ok ? ElevatedFilesDone : ElevatedFailed;
            if (!ok && !quiet) steps.Tell(L.T("Install"), L.T("The app could not be installed:") + " " + error);
        }

        /// <summary>
        /// Starts the installed copy after an install. An elevated installer must not hand its rights down unless
        /// the settings ask for them: it goes through the normal-level launch task then (an elevated process cannot
        /// start an unelevated child by itself), and directly - inheriting the elevation - in RunAsAdmin mode.
        /// </summary>
        static void StartInstalledCopy(AppStore store)
        {
            bool admin = AdminAsked();
            if (Installer.IsElevated && !admin)
            {
                if (Installer.CreateLaunchTask(false) && Installer.RunLaunchTask(false, new[] { "--wait" })) return;
                store.Log("Install: the normal-level launch task could not start the installed copy; it starts with this process's rights this once");
            }
            if (!Installer.StartInstalled("--wait")) store.Log("Install: the installed copy could not be started");
        }

        /// <summary>
        /// --uninstall (Settings &gt; Apps / Control Panel, the app's Settings): asks first (unless --quiet, or
        /// --confirmed: the copy that started this one asked), then stops the running instance and removes the registry
        /// entries, the tasks, the shortcuts and the installed copy. The data folder stays, unless its user switched on that it goes too (--delete-data). A copy in Program
        /// Files needs administrator rights: this exe starts itself again through the UAC prompt with --for-user and
        /// --remove (the installed copy's folder) and waits, as RunSilentInstall does - the
        /// elevated copy of another account (a standard account's prompt) removes the files alone
        /// (UninstallFilesForAnotherAccount), and this copy removes the account's entries: removed there, they were the
        /// administrator's, and the user's stayed. The exit code as RunSilentInstall's. The
        /// installed copy's files stay while another Windows account still uses them (Installer.UninstallFiles: kept) -
        /// the message says so, and no self-deletion is scheduled. A running copy that stays ends the
        /// run before anything is removed, as RunSilentInstall's: logged, told unless --quiet, exit code 1. It went on after
        /// the 12 s: the entries went, and the copy ran on without them.
        /// </summary>
        static void RunUninstall(bool quiet, bool confirmed, string forUser, System.Collections.Generic.List<string> remove, InstallSteps steps)
        {
            if (!Installer.IsCurrentUser(forUser)) { UninstallFilesForAnotherAccount(quiet, forUser, remove, steps); return; }
            if (!quiet && !confirmed)
            {
                if (!Dialogs.ConfirmUninstall(null, out Installer.DeleteDataToo)) return;
            }
            string dir = Installer.InstallDir;   // read before the Apps entry that records it goes
            bool filesDone = false, kept = false;
            if (steps.NeedsElevationFor(dir))
            {
                var a = new System.Collections.Generic.List<string>(); a.Add("--uninstall"); a.Add("--confirmed"); a.Add("--for-user"); a.Add(Installer.CurrentUserSid); a.Add("--remove"); a.Add(dir);
                if (quiet) a.Add("--quiet");
                if (Installer.DeleteDataToo) a.Add("--delete-data");
                int code; string err;
                if (!steps.RunElevated(a.ToArray(), out code, out err))
                {
                    Environment.ExitCode = ElevatedFailed;
                    // the elevated copy did not start: nothing was removed
                    if (!quiet) steps.Tell(Installer.AppName, L.T("The uninstall could not be started:") + " " + err);
                    return;
                }
                ElevatedOutcome next = AfterElevated(code);
                if (next == ElevatedOutcome.Done) { Environment.ExitCode = code; return; }   // this account's elevated copy: it did the rest, and told it
                if (next == ElevatedOutcome.Stayed)
                {
                    // another account's copy found the running copy staying (it told it unless --quiet)
                    Environment.ExitCode = ElevatedToldFailure;
                    steps.Log("Uninstall: nothing was removed - the running app stayed (the elevated copy found it so)");
                    return;
                }
                if (next == ElevatedOutcome.Failed)
                {
                    Environment.ExitCode = ElevatedFailed;
                    steps.Log("Uninstall: FAILED in the elevated copy (exit code " + code + ")");   // (another account's told unless --quiet)
                    return;
                }
                // another account's rights: the files are gone - or stay for an account that still uses them -, this
                // account's entries go here
                filesDone = true;
                kept = code == ElevatedFilesKept;
            }
            bool wasInstalledCopy = Installer.RunsFrom(dir);
            string stayed = null;
            Action release = filesDone ? steps.TakeLocks() : steps.StopRunning(quiet, out stayed);   // (as RunSilentInstall)
            if (stayed != null)
            {
                // the running copy stays: nothing is removed, and it is said
                release();
                Environment.ExitCode = ElevatedToldFailure;
                steps.Log("Uninstall: nothing was removed - the running app stayed: " + stayed);
                if (!quiet) steps.Tell(Installer.AppName, L.T("Nothing was removed: the app is still open."));
                return;
            }
            string error;
            bool ok = filesDone ? steps.UninstallForUser(out error) : steps.Uninstall(out kept, out error);
            string dataError = null;
            bool dataGone = ok && Installer.DeleteDataToo && steps.DeleteData(out dataError);
            if (!dataGone) try { steps.LiveStore().Log("Uninstalled" + (ok ? "" : " with errors: " + error) + (kept ? " [the installed copy stays: another Windows account may use it]" : "") + (filesDone ? " [the files with another account's administrator rights]" : "")); } catch { }
            Environment.ExitCode = ok && dataError == null ? ElevatedDone : ElevatedToldFailure;
            if (!quiet)
            {
                var msg = new System.Collections.Generic.List<string>();
                if (!ok) msg.Add(L.T("The app could not be removed completely:") + " " + error);
                // "may": the files stay too when it cannot be told whether another account uses them
                // (Installer.FilesStay) - the text said "uses it" then as well
                else if (kept) msg.Add(L.F("{0} was removed from this Windows account. Its files stay: another account may still use them.", Installer.AppName));
                else msg.Add(L.F("{0} was removed.", Installer.AppName));
                if (dataError != null) msg.Add(L.T("Not everything it had stored could be deleted:") + " " + dataError + "\r\n" + Installer.UserDataDir);
                steps.Tell(Installer.AppName, string.Join("\r\n\r\n", msg));
            }
            if (wasInstalledCopy && !filesDone && !kept) steps.RemoveRunningCopy(dir);   // (the elevated copy of another account has done it: it runs that exe too)
            release();
        }

        /// <summary>
        /// --reset: the app as after its first install - this account's profiles, settings and everything else it stored are
        /// deleted, once the running copy has left. Nothing is logged (the log is one of them), and no copy is started: the setup
        /// window, which asked the user, offers that.
        /// </summary>
        static void RunReset(bool quiet, InstallSteps steps)
        {
            string stayed, error = null;
            Action release = steps.StopRunning(quiet, out stayed);
            if (stayed != null) error = L.T("the app is still open");
            else steps.DeleteData(out error);
            release();
            Environment.ExitCode = error == null ? ElevatedDone : ElevatedToldFailure;
            if (error != null && !quiet) steps.Tell(Installer.AppName, L.T("The profiles and settings could not be reset:") + " " + error);
        }

        /// <summary>
        /// The elevated copy of another account's uninstall (--for-user names another account): the
        /// installed copy's files alone, in the one folder the caller named (--remove) - its language packs, the exe (moved
        /// away right before the exit when this process runs it: RemoveRunningCopy) and the folder when that left it empty. The
        /// account's entries are the caller's. Nothing is logged here (InstallFilesForAnotherAccount says why). The exit
        /// code says how it went; a failure is told unless --quiet. The account that leaves the
        /// copy is the caller's (forUser): its record goes, and the files stay while another account still uses them
        /// (ElevatedFilesKept; the exe is not moved away then). A running copy that stays ends it before
        /// anything is removed: ElevatedStayed, told unless --quiet (InstallFilesForAnotherAccount).
        /// </summary>
        static void UninstallFilesForAnotherAccount(bool quiet, string forUser, System.Collections.Generic.List<string> remove, InstallSteps steps)
        {
            if (remove.Count != 1) { Environment.ExitCode = ElevatedFailed; return; }
            string dir = remove[0];
            bool running = Installer.RunsFrom(dir);
            string stayed;
            Action release = steps.StopRunning(quiet, out stayed);
            if (stayed != null)
            {
                release();
                Environment.ExitCode = ElevatedStayed;
                if (!quiet) steps.Tell(Installer.AppName, L.T("Nothing was removed: the app is still open."));
                return;
            }
            string error;
            bool kept;
            bool ok = steps.UninstallFiles(dir, running, forUser, out kept, out error);
            Environment.ExitCode = !ok ? ElevatedFailed : kept ? ElevatedFilesKept : ElevatedFilesDone;
            if (!ok && !quiet) steps.Tell(Installer.AppName, L.T("The app could not be removed completely:") + " " + error);
            if (running && !kept) steps.RemoveRunningCopy(dir);
            release();
        }

        static void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            // An exception that escaped a background thread ends the process when this handler returns - the
            // message used to say "the app keeps running" all the same, and the devices were left with whatever
            // frame was on them. Now the loop is stopped first (the controllers keep their last table) and the
            // message says what happens. (The line goes into the log before the shutdown's own lines.)
            bool logged = LogUnhandled(e.ExceptionObject as Exception, e.IsTerminating);
            if (e.IsTerminating) { try { if (_app != null) _app.Shutdown(StopMode.None); } catch { } }
            ShowError(e.ExceptionObject as Exception, false, e.IsTerminating, logged);
        }

        /// <summary>An error nothing else caught: logged (LogUnhandled) and told (ShowError). terminating: the process ends with it.</summary>
        static void ReportError(Exception ex, bool uiThread, bool terminating)
        {
            ShowError(ex, uiThread, terminating, LogUnhandled(ex, terminating));
        }

        /// <summary>
        /// The error's line in this run's log: through the app's store once the app is made, else
        /// straight into this run's data folder when that is there (AppStore.AppendLog) - a start that failed before the app
        /// was made, the installer window. Both handlers wrote it only through the app: nothing was written then, and the
        /// message said it was. False when it was not written (the message then does not say it).
        /// </summary>
        static bool LogUnhandled(Exception ex, bool terminating)
        {
            string line = (terminating ? "UNHANDLED (the process ends): " : "UNHANDLED: ") + (ex == null ? "unknown error" : ex.ToString());
            RgbAppContext app = _app;
            if (app != null) { app.Store.Log(line); return true; }   // (never throws)
            return AppStore.AppendLog(RunDataDir, line);
        }

        /// <summary>
        /// The data folder this run logs into without the app's store: the shots', a development
        /// run's, else the installed copy's (the installer window's too).
        /// </summary>
        static string RunDataDir
        {
            get { return UiTest.Enabled ? UiTest.DataDir : DevRun.Enabled ? DevRun.DataDir : AppStore.DefaultDataDir; }
        }

        /// <summary>
        /// What the error message says: whether the process ends, whether the details are in the
        /// log - only when they were written (logged) -, and of the installer window as a window: it has no app that keeps
        /// running, and no Start menu entry to start again from.
        /// </summary>
        static string ErrorText(bool terminating, bool logged)
        {
            if (_installerWindow)
                return terminating ? (logged ? L.T("An unexpected error occurred and this window has to close. Details were written to the log.") : L.T("An unexpected error occurred and this window has to close."))
                                   : (logged ? L.T("An unexpected error occurred. This window stays open; details were written to the log.") : L.T("An unexpected error occurred. This window stays open."));
            return terminating ? (logged ? L.T("An unexpected error occurred and the app has to close. Details were written to the log; start the app again from the Start menu.") : L.T("An unexpected error occurred and the app has to close. Start the app again from the Start menu."))
                               : (logged ? L.T("An unexpected error occurred. The app keeps running; details were written to the log.") : L.T("An unexpected error occurred. The app keeps running."));
        }

        /// <summary>The message of an error (ErrorText, the error's type and text) - the first one of the process only.</summary>
        static void ShowError(Exception ex, bool uiThread, bool terminating, bool logged)
        {
            if (Interlocked.Exchange(ref _errorShown, 1) != 0) return;
            string msg = ErrorText(terminating, logged) + "\r\n\r\n" + (ex == null ? "" : ex.GetType().Name + ": " + ex.Message);
            try
            {
                if (uiThread) Dialogs.Message(_form != null && !_form.IsDisposed && _form.Visible ? (Control)_form : null, Installer.AppName, msg);
                else Application.SystemError(msg, Installer.AppName);
            }
            catch
            {
                Application.SystemError(msg, Installer.AppName);
            }
        }
    }
}
