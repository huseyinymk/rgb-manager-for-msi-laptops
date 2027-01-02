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
using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using RgbManagerForMsiLaptops.Core;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// A named pipe (\\.\pipe\ and Installer.AppId) through which a second launch of the exe — or any script —
    /// sends one text command to the running instance and reads one reply line (see RgbAppContext.RunCommand).
    /// One background thread waits for connections; the command itself runs on the UI thread (synchronously, so
    /// the reply reflects the result). Only the current user and the administrators can connect (PipeAccess).
    /// Every wait on the pipe has a limit (ReadLine, WaitForClose): a pipe stream has no read
    /// timeout, and a client that connected and sent nothing held the server for good, as a server that took the
    /// connection and never replied held the client.
    /// </summary>
    sealed class CommandServer : IDisposable
    {
        /// <summary>The app's pipe; a made-up laptop (UiTest) has one of its own.</summary>
        internal static string PipeName
        {
            get
            {
                string name = UiTest.Enabled ? Installer.AppId + "_Pretend" : Installer.AppId;
                // on Linux a pipe is a file in the one temporary folder of all accounts: another account's app had the name, and
                // nobody else's commands reached their own
                return OperatingSystem.IsWindows() ? name : name + "_" + Environment.UserName;
            }
        }
        /// <summary>How long the server waits for a client's command, and for the client to close the pipe after the reply.</summary>
        const int ClientWaitMs = 3000;
        /// <summary>No command is longer: a client that sends more without a line end is dropped.</summary>
        const int MaxLineBytes = 64 * 1024;
        /// <summary>...and no answer: the whole report of the app is the longest.</summary>
        const int MaxReplyBytes = 8 * 1024 * 1024;

        readonly string _pipeName;
        readonly Func<string, string> _run;   // executes on the UI thread and returns the reply
        readonly Action<string> _log;
        Thread _thread;
        volatile bool _stop;
        NamedPipeServerStream _current;

        public CommandServer(Func<string, string> run, Action<string> log) : this(PipeName, run, log) { }

        /// <summary>A server on a pipe of another name (the self-test's: the app's own may be in use by the installed copy).</summary>
        CommandServer(string pipeName, Func<string, string> run, Action<string> log)
        {
            _pipeName = pipeName; _run = run; _log = log;
        }

        public void Start()
        {
            if (_thread != null) return;
            _thread = new Thread(Run);
            _thread.IsBackground = true;
            _thread.Name = "CommandServer";
            _thread.Start();
        }

        NamedPipeServerStream Make()
        {
            // elsewhere a pipe is a socket file of the user's, which nobody else may open (CurrentUserOnly); two of the name: Run
            return OperatingSystem.IsWindows()
                ? NamedPipeServerStreamAcl.Create(_pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 4096, 4096, PipeAccess())
                : new NamedPipeServerStream(_pipeName, PipeDirection.InOut, 2, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        }

        void Run()
        {
            // a pipe that cannot be made is logged once, not at every retry: one another process holds
            // (the machine has one name for it) made the loop write "Command server: All pipe instances are busy." once a
            // second, and log.txt (1 MB) rotated every few hours. The same failure again is not logged; the pipe made again
            // is. A connection's own failure is logged as before, once per connection.
            string cannotMake = null;
            // on Linux the socket goes with the last pipe of its name, and with it whoever has connected and is not taken yet: a
            // command sent right after another was never answered. This one takes nobody and keeps the socket for the next
            NamedPipeServerStream name = null;
            while (!_stop)
            {
                NamedPipeServerStream pipe = null;
                bool made = false;
                try
                {
                    if (name == null && !OperatingSystem.IsWindows()) name = Make();
                    pipe = Make();   // overlapped: ReadLine can give up
                    made = true;
                    if (cannotMake != null && _log != null) _log("Command server: the pipe could be made again");
                    cannotMake = null;
                    _current = pipe;
                    pipe.WaitForConnection();
                    if (_stop) break;
                    // the command within ClientWaitMs: a client that sends none is dropped (a closed one
                    // quietly - it asked nothing), where the ReadLine waited for it for ever and no other command got through
                    bool closed, tooLong;
                    string line = ReadLine(pipe, ClientWaitMs, MaxLineBytes, out closed, out tooLong);
                    if (line == null)
                    {
                        // a line past the limit is said as such: it was logged as no command at all
                        if (tooLong && !_stop && _log != null) _log("Command server: a connection sent a command longer than " + (MaxLineBytes / 1024) + " KB; it was dropped");
                        else if (!closed && !_stop && _log != null) _log("Command server: a connection sent no command within " + (ClientWaitMs / 1000) + " s; it was dropped");
                        continue;
                    }
                    string reply;
                    try { reply = _run(line); }
                    catch (Exception ex) { reply = "ERR " + ex.Message; }
                    var bytes = new UTF8Encoding(false).GetBytes((reply ?? "OK") + "\n");
                    // the pipe is let go once the client has closed its end - it has read the reply then - or ClientWaitMs
                    // later (WaitForPipeDrain waited for a client that never reads for ever)
                    try { pipe.Write(bytes, 0, bytes.Length); pipe.Flush(); WaitForClose(pipe, ClientWaitMs); } catch { }
                }
                catch (Exception ex)
                {
                    if (!made)
                    {
                        if (!_stop && _log != null && ex.Message != cannotMake) _log("Command server: " + ex.Message + " (tried again every second; logged once)");
                        cannotMake = ex.Message;
                    }
                    else if (!_stop && _log != null) _log("Command server: " + ex.Message);
                    if (!_stop) Thread.Sleep(1000);
                }
                finally
                {
                    _current = null;
                    if (pipe != null) { try { if (pipe.IsConnected) pipe.Disconnect(); } catch { } try { pipe.Dispose(); } catch { } }
                }
            }
            if (name != null) name.Dispose();
        }

        /// <summary>
        /// The user's own account (and administrators) may connect. Explicit, because an instance running with
        /// administrator rights would otherwise create the pipe with the elevated token's default access list and
        /// refuse the user's unelevated command-line launches ("--status" from a plain console).
        /// </summary>
        static PipeSecurity PipeAccess()
        {
            try
            {
                var ps = new PipeSecurity();
                SecurityIdentifier me = WindowsIdentity.GetCurrent().User;
                if (me != null) ps.AddAccessRule(new PipeAccessRule(me, PipeAccessRights.FullControl, AccessControlType.Allow));
                ps.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), PipeAccessRights.FullControl, AccessControlType.Allow));
                return ps;
            }
            catch { return null; }   // null = the default access list
        }

        /// <summary>
        /// Client side: sends one command to a running instance and returns its reply, or null when no instance takes the
        /// connection within timeoutMs, or the one that took it does not reply within timeoutMs after the command.
        /// Only the connection had the limit: an instance that took it and never replied (its UI
        /// thread hung, the command runs there) kept a command line waiting for ever. connected
        /// tells the two nulls apart: no instance took the connection (none runs, or the one that runs takes no commands),
        /// or the one that took it did not reply - the command line said "did not answer" for both.
        /// </summary>
        public static string Send(string command, int timeoutMs, out bool connected) { return Send(PipeName, command, timeoutMs, timeoutMs, out connected); }

        /// <summary>The same with a limit of its own for the answer: connecting is quick or not at all, a command may take its time.</summary>
        public static string Send(string command, int connectMs, int answerMs, out bool connected) { return Send(PipeName, command, connectMs, answerMs, out connected); }

        /// <summary>Elsewhere than on Windows a server of this account alone is talked to: the name is in a folder everybody writes in, and another account's program could take it and answer.</summary>
        static PipeOptions ClientOptions { get { return OperatingSystem.IsWindows() ? PipeOptions.Asynchronous : PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly; } }

        /// <summary>Send to a pipe of another name (the self-test's).</summary>
        static string Send(string pipeName, string command, int connectMs, int answerMs, out bool connected)
        {
            connected = false;
            try
            {
                using (var client = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, ClientOptions))
                {
                    client.Connect(connectMs);
                    connected = true;
                    byte[] bytes = new UTF8Encoding(false).GetBytes(command + "\n");
                    client.Write(bytes, 0, bytes.Length);
                    client.Flush();
                    bool closed, tooLong;
                    return ReadLine(client, answerMs, MaxReplyBytes, out closed, out tooLong);
                }
            }
            catch { return null; }
        }

        /// <summary>
        /// One line from the pipe (UTF-8, without its line end), or null when none came within
        /// timeoutMs - closed tells whether the other end closed first (a line cut short by a close is returned as it
        /// is), and tooLong that the line went past maxBytes (it was taken for one that never
        /// came). A pipe stream has no read timeout (CanTimeout is false: a ReadLine waits for ever), so the pipes are
        /// opened for overlapped I/O and read asynchronously; the caller disposes or disconnects the pipe afterwards,
        /// which ends a read still pending.
        /// </summary>
        static string ReadLine(PipeStream pipe, int timeoutMs, int maxBytes, out bool closed, out bool tooLong)
        {
            closed = false; tooLong = false;
            var line = new MemoryStream();
            var buffer = new byte[512];
            long start = Ticks.Now;
            while (true)
            {
                int left = timeoutMs - Ticks.Since(start);
                if (left <= 0) return null;
                Task<int> read = pipe.ReadAsync(buffer, 0, buffer.Length);
                if (!read.Wait(left)) { Observe(read); return null; }
                int n = read.Result;
                if (n <= 0) { closed = true; return line.Length > 0 ? LineText(line) : null; }
                int end = Array.IndexOf(buffer, (byte)'\n', 0, n);
                if (end >= 0) { line.Write(buffer, 0, end); return LineText(line); }
                line.Write(buffer, 0, n);
                if (line.Length > maxBytes) { tooLong = true; return null; }
            }
        }

        /// <summary>Waits until the other end has closed the pipe (a read gives nothing), timeoutMs at most; what it still sends is not looked at.</summary>
        static void WaitForClose(PipeStream pipe, int timeoutMs)
        {
            var buffer = new byte[256];
            long start = Ticks.Now;
            while (true)
            {
                int left = timeoutMs - Ticks.Since(start);
                if (left <= 0) return;
                Task<int> read = pipe.ReadAsync(buffer, 0, buffer.Length);
                if (!read.Wait(left)) { Observe(read); return; }
                if (read.Result <= 0) return;
            }
        }

        /// <summary>A line's bytes as text: UTF-8, a carriage return at its end left out (as StreamReader.ReadLine reads it).</summary>
        static string LineText(MemoryStream bytes)
        {
            return new UTF8Encoding(false).GetString(bytes.GetBuffer(), 0, (int)bytes.Length).TrimEnd('\r');
        }

        /// <summary>A read given up on ends with an error when its pipe is closed: that error is looked at here, so it is not reported as unobserved.</summary>
        static void Observe(Task read)
        {
            read.ContinueWith(delegate(Task t) { GC.KeepAlive(t.Exception); }, TaskContinuationOptions.OnlyOnFaulted);
        }

        public void Dispose()
        {
            _stop = true;
            // a dummy connection releases WaitForConnection so the thread can end
            try { using (var c = new NamedPipeClientStream(".", _pipeName, PipeDirection.InOut, ClientOptions)) { c.Connect(200); } } catch { }
            try { NamedPipeServerStream cur = _current; if (cur != null) cur.Dispose(); } catch { }
        }
    }
}
