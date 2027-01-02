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
using System.Runtime.InteropServices;
using System.Threading;
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// "rmfml" in a terminal. A command goes to the app that runs, over its pipe, and its answer is
    /// printed; only what needs no running app is answered here (Commands.Local), and "run" is the app itself, in this
    /// terminal and without a window. Exit codes: 0 = done, 1 = it could not be done, 2 = it was not understood.
    /// </summary>
    static class ConsoleProgram
    {
        const int AnswerMs = 15000;   // a command that writes a controller's memory or a file takes its time
        /// <summary>The switch the installed command for the terminal starts the exe with on Windows (InstalledParts).</summary>
        public const string Switch = "--terminal";
        /// <summary>The switch the desktop's menu entry starts the app with on Linux, where "rmfml" alone is the terminal's.</summary>
        public const string WindowSwitch = "--window";

        /// <summary>"run" for a command that starts the app and ends: no terminal's program, or it was closed with the terminal's window.</summary>
        const string Background = "--background";

        /// <summary>
        /// Whether this start is a command, and not the app with its window: the words and what asks for help on either system,
        /// "rmfml" alone on Linux. The app's own starts are switches (Program), version 3's commands ("--profile Gaming")
        /// among them, which shortcuts and scripts hold.
        /// </summary>
        public static bool IsFor(string[] args)
        {
            if (args.Length == 0) return !OperatingSystem.IsWindows();
            string a = args[0].ToLowerInvariant();
            if (a == Switch || a == "--help" || a == "-h" || a == "-?" || a == "/?" || a == "--version") return true;
            return a.Length > 0 && a[0] != '-' && (a[0] != '/' || !OperatingSystem.IsWindows());
        }

        public static int Run(string[] args)
        {
            if (args.Length > 0 && string.Equals(args[0], Switch, StringComparison.OrdinalIgnoreCase)) args = args[1..];
            if (!OperatingSystem.IsWindows() || args.Length > 1 && args[1] == Background) return Answer(args);
            using (WindowsConsole.Of()) return Answer(args);
        }

        static int Answer(string[] args)
        {
            string first = args.Length > 0 ? args[0].ToLowerInvariant().TrimStart('-', '/') : "";
            if (first == "?" || first == "h") args = new[] { first = "help" };
            // RMFML_PRETEND=reference (or another machine of --ui-machine): a made-up laptop with a folder of its own - no
            // light is touched, and the app that runs is not asked. For trying commands, and for whoever writes them
            string pretend = Environment.GetEnvironmentVariable("RMFML_PRETEND");
            if (!string.IsNullOrEmpty(pretend)) { UiTest.Enabled = UiTest.InTerminal = true; UiTest.Pretend(pretend); }
            // the app's language also where no app is asked: the settings' or the system's
            L.UserDir = Path.Combine(DataDir, L.FolderName);
            L.Use(L.ForStart(AppStore.PeekSettings(DataDir)));
            if (first == "run") return HeadlessApp.Run();
            if (first == "start") return Start();
            if (first == "restart") return Restart();
            var request = new CommandRequest { Args = args, Color = HasColors(), Width = Width(), Folder = Environment.CurrentDirectory };
            if (Commands.Local(args))
            {
                // what a running app knows better is asked of it first: the choices its drivers
                // read (the performance modes of "scenario"). Without it - or from version 3, which answers no such question - here.
                bool asked;
                CommandReply better = Commands.BetterFromApp(args) ? Ask(request, 200, out asked) : null;
                return Print(better != null && better.Code == 0 ? better : Commands.Run(null, request));
            }
            bool connected;
            CommandReply reply = Ask(request, 600, out connected);
            if (reply == null && !connected && args.Length > 0 && !Commands.Closes(first) && first != "status")
            {
                // nothing runs: the command starts the app, and then is answered by it
                if (!Launch()) return Say(L.T("The app is not running and could not be started."), 1);
                for (int i = 0; i < 40 && reply == null; i++) { Thread.Sleep(250); reply = Ask(request, 600, out connected); }
            }
            if (reply != null) return Talk(request, reply);
            if (connected) return Say(L.T("The app runs and does not answer."), 1);
            return Say(L.T("The app is not running. Start it with: rmfml start"), Commands.Closes(first) ? 0 : 1);
        }

        internal static string DataDir { get { return UiTest.Enabled ? UiTest.DataDir : AppStore.DefaultDataDir; } }

        static int Print(CommandReply reply)
        {
            (reply.Code == 0 ? Console.Out : Console.Error).Write(reply.Text);
            return reply.Code;
        }

        static int Say(string text, int code) { return Print(new CommandReply { Text = text + "\n", Code = code }); }

        // ------------------------------------------------------------------ the terminal

        /// <summary>The output is a terminal that shows colors, and nobody asked for none (NO_COLOR: no-color.org).</summary>
        static bool HasColors()
        {
            if (Console.IsOutputRedirected || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("NO_COLOR"))) return false;
            if (!OperatingSystem.IsWindows()) return Environment.GetEnvironmentVariable("TERM") != "dumb";
            return WindowsConsole.TakeColors();
        }

        static int Width()
        {
            try { return Console.IsOutputRedirected ? 120 : Math.Max(40, Console.WindowWidth - 1); }
            catch (IOException) { return 100; }
        }

        // ------------------------------------------------------------------ the running app

        static CommandReply Ask(CommandRequest request, int connectMs, out bool connected)
        {
            string line = CommandServer.Send(Json.Serialize(request), connectMs, AnswerMs, out connected);
            if (line == null) return null;
            try { return Json.ConvertTo<CommandReply>(Json.DeserializeObject(line)); }
            catch (Exception)
            {
                // version 3 runs: it knows no such question
                return new CommandReply { Text = L.T("An older version of the app runs, which does not know these commands.") + "\n", Code = 1 };
            }
        }

        /// <summary>
        /// A reply, and what it asks for after it: a question is put to whoever sits at the terminal and the line typed goes back to
        /// the app, until a reply asks nothing more. Every other end stops it, and the check's lights go out: Ctrl+C, the end of the input, an app that answers no more and
        /// a terminal that is closed, which left them green.
        /// </summary>
        static int Talk(CommandRequest request, CommandReply r)
        {
            bool connected;
            bool over = false;
            Action stop = delegate { bool c; if (!over) Ask(new CommandRequest { Args = new[] { "setup", "stop" } }, 600, out c); };
            using (PosixSignalRegistration.Create(PosixSignal.SIGINT, c => stop()))
            using (PosixSignalRegistration.Create(PosixSignal.SIGTERM, c => stop()))
            using (PosixSignalRegistration.Create(PosixSignal.SIGHUP, c => stop()))   // (on Windows: its window is closed)
            try
            {
                while (true)
                {
                    Print(r);
                    if (r.Restart != null)
                    {
                        if (Restart(true) != 0) return Say(L.T("The app could not be started."), 1);
                        request.Args = r.Restart;
                    }
                    else if (r.Ask != null)
                    {
                        Console.Out.Write(r.Ask + " ");
                        string typed = Console.ReadLine();
                        if (typed == null) { Console.Out.WriteLine(); return 1; }
                        request.Args = new[] { "setup", "answer", typed };
                    }
                    else { over = true; return r.Code; }
                    r = Ask(request, 600, out connected);
                    if (r == null) return Say(connected ? L.T("The app runs and does not answer.") : L.T("The app is not running. Start it with: rmfml start"), 1);
                }
            }
            finally { stop(); }
        }

        static int Start(bool quiet = false)
        {
            bool connected;
            var request = new CommandRequest { Args = new[] { "status" }, Color = HasColors(), Width = Width() };
            if (Ask(request, 600, out connected) != null || connected) return Say(L.T("The app runs already."), 0);
            if (!Launch()) return Say(L.T("The app could not be started."), 1);
            for (int i = 0; i < 40; i++)
            {
                Thread.Sleep(250);
                CommandReply r = Ask(request, 600, out connected);
                if (r != null) return quiet ? 0 : Print(r);
            }
            return Say(L.T("The app was started and does not answer yet."), 1);
        }

        static int Restart(bool quiet = false)
        {
            bool connected;
            Ask(new CommandRequest { Args = new[] { "stop" } }, 600, out connected);
            for (int i = 0; i < 60 && connected; i++) { Thread.Sleep(250); CommandServer.Send("{}", 200, 200, out connected); }
            return connected || !LetGo(HeadlessApp.OneCopy, 10000) ? Say(L.T("The app could not be stopped."), 1) : Start(quiet);
        }

        /// <summary>
        /// Waits until the copy that was stopped has let go of the right to be the one copy (take: HeadlessApp.OneCopy), and
        /// lets go of it again at once. It answers no more a while before: it writes the lights first. The new one, started in
        /// between, found it still taken and left without a word, and no app ran after a "restart".
        /// </summary>
        static bool LetGo(Func<IDisposable> take, int waitMs)
        {
            var waited = Stopwatch.StartNew();
            while (true)
            {
                using (IDisposable one = take()) if (one != null) return true;
                if (waited.ElapsedMilliseconds >= waitMs) return false;
                Thread.Sleep(100);
            }
        }

        /// <summary>Starts the app by itself: with its window in the tray where there is a desktop, else without one.</summary>
        static bool Launch()
        {
            string me = Environment.ProcessPath;
            // a copy that is not the installed one only offers to install itself: the installed one starts, if there is one
            bool windows = OperatingSystem.IsWindows(), installed = windows && (Installer.RunningInstalled || File.Exists(Installer.InstalledExe));
            bool desktop = windows ? installed : !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")) || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY"));
            if (UiTest.Enabled) desktop = false;   // the made-up laptop has no window
            else if (installed && !Installer.RunningInstalled) me = Installer.InstalledExe;
            var start = new ProcessStartInfo(me) { UseShellExecute = false, CreateNoWindow = true };
            if (Path.GetFileNameWithoutExtension(me).Equals("dotnet", StringComparison.OrdinalIgnoreCase)) start.ArgumentList.Add(Environment.GetCommandLineArgs()[0]);   // (a development run)
            start.ArgumentList.Add(desktop ? "--tray" : "run");
            if (!desktop) start.ArgumentList.Add(Background);
            // on Linux a session of its own for the same reason: "ssh -t laptop rmfml start" ended the app with itself
            if (!windows) { start.ArgumentList.Insert(0, me); start.FileName = "setsid"; }
            // its output belongs to no terminal: the log file has everything
            if (!desktop || !windows) start.RedirectStandardOutput = start.RedirectStandardError = start.RedirectStandardInput = true;
            if (windows) WindowsConsole.KeepOutput();
            try { using (Process p = Process.Start(start)) return p != null; }
            catch (Exception) { return false; }
        }
    }
}
