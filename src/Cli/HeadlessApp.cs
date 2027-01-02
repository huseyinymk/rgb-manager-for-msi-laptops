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
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Threading;
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// The app without a window: "rmfml run", what a service or a login starts on a computer whose
    /// user wants the lights and the commands alone. One thread stands for the window's: everything the app's core wants
    /// done there (RgbAppContext.OnUi) waits in a line, and so do the commands. It ends with Ctrl+C, a service's stop or
    /// "rmfml stop", the way the app ends with its window's: saved, and the lights as the settings say.
    /// </summary>
    sealed class HeadlessApp : IDisposable
    {
        readonly BlockingCollection<Action> _line = new BlockingCollection<Action>();
        readonly RgbAppContext _app;
        readonly SystemWatch _watch;
        CommandServer _commands;

        HeadlessApp()
        {
            _app = new RgbAppContext();
            _app.UiInvoke = a => { try { _line.Add(a); } catch (InvalidOperationException) { } };   // (the line is closed: the app has ended)
            _app.ExitRequested += End;
            _watch = SystemWatch.Of(_app);
            if (_watch == null) return;
            // the system waits for this: the devices are written and let go before the line ends
            _watch.SessionEnds = delegate(StopMode mode) { _watch.Dispose(); _app.Shutdown(mode); End(); };
            _watch.CloseAsked = End;
        }

        void End() { try { _line.CompleteAdding(); } catch (ObjectDisposedException) { } }

        /// <summary>The whole run; returns the exit code.</summary>
        public static int Run()
        {
            Ui.NativePart.Load();   // (a picture of a layer is read with Skia)
            using (IDisposable one = OneCopy())
            {
                if (one == null) { Console.Error.WriteLine(L.T("The app runs already.")); return 1; }
                using (var h = new HeadlessApp())
                using (PosixSignalRegistration.Create(PosixSignal.SIGTERM, h.OnSignal))
                using (PosixSignalRegistration.Create(PosixSignal.SIGINT, h.OnSignal))
                using (PosixSignalRegistration.Create(PosixSignal.SIGHUP, h.OnSignal))
                    h.Loop();
            }
            return 0;
        }

        /// <summary>The right to be the one copy that drives the lights, until it is let go: null when another one runs.</summary>
        internal static IDisposable OneCopy()
        {
            if (OperatingSystem.IsWindows() && !UiTest.Enabled) return Program.TakeLocks();   // the machine's: another account's copy counts too
            bool mine;
            // "Global": without it Linux keeps the name for one terminal's session alone, and a second terminal started a second copy
            var m = new Mutex(true, (OperatingSystem.IsWindows() ? "" : "Global\\") + CommandServer.PipeName + (UiTest.Enabled ? "" : "_SingleInstance"), out mine);
            if (mine) return Program.Holding(m);
            m.Dispose();
            return null;
        }

        void OnSignal(PosixSignalContext c)
        {
            c.Cancel = true;   // the end comes after the app has said goodbye to the lights
            End();
        }

        void Loop()
        {
            Console.WriteLine(Installer.AppName + " " + Installer.Version + " - " + L.T("the app runs here, without a window. Ctrl+C ends it."));
            Console.WriteLine(Installer.Copyright);
            Console.WriteLine(Installer.Licensed);
            Console.WriteLine(L.T("More: rmfml version"));
            Console.WriteLine(L.F("Its log: {0}", _app.Store.LogPath));
            if (_watch != null) _watch.Start();
            _commands = new CommandServer(OnCommand, _app.Store.Log);
            _commands.Start();
            // a newer version, said in the terminal it runs in - and an address that moved, with the command that shows and confirms it
            Updates.Start(_app, delegate { Console.WriteLine(L.T("Link change detected") + ": rmfml links"); }, delegate(Updates.Release r) { Console.WriteLine(L.F("Version {0} is out.", r.Version) + " " + r.Page); });
            foreach (Action a in _line.GetConsumingEnumerable())
            {
                try { a(); }
                catch (Exception ex) { _app.Store.Log("Error: " + ex); }
            }
        }

        /// <summary>A command's thread waits for its turn in the line, as a window's does.</summary>
        string OnCommand(string text)
        {
            string reply = null;
            using (var done = new ManualResetEventSlim())
            {
                try { _line.Add(delegate { try { reply = _app.RunCommand(text); } finally { done.Set(); } }); }
                catch (InvalidOperationException) { return "ERR the app is closing"; }
                done.Wait();
            }
            return reply;
        }

        public void Dispose()
        {
            if (_watch != null) _watch.Dispose();
            if (_commands != null) _commands.Dispose();
            _app.Shutdown();
            _line.Dispose();
        }
    }
}
