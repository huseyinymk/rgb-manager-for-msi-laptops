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
using System.Globalization;
using System.Threading;
using RgbManagerForMsiLaptops.Core;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// Follows MSI's LEDKeeper and has the app's lighting written again once a run of it has finished
    /// (Settings › General › "Follow the LEDKeeper app", off by default; RgbAppContext.ConfigureLedKeeper).
    ///
    /// LEDKeeper2.exe belongs to the Mystic Light module of MSI Center. It runs for a few seconds at every sign-in (three
    /// times within the first ~45 s), after an unlock and after some USB device changes, and ends each run with a "Reset
    /// Effect" (MSI's own log). On the reference machine that left the keyboard and the light bar dark about 20 s after
    /// the app had lit them, at every boot, until the app wrote them again; with Mystic Light removed they stayed lit.
    /// Its files name the keyboard controller: VID_1038&amp;PID_1122 in MysticLight_AllDevice.dll,
    /// PID_1122 with Set_NB_KB_Styles and Set_Color_PerKeyRGB in LEDKeeper2.exe. The app stays compatible with it - the
    /// rule: MSI's software is part of the laptop, the app never stops or changes it -: it lets LEDKeeper finish
    /// and then writes its own lighting once, from the moment LEDKeeper finished (RenderLoop.Reapply: a device written
    /// since is left alone). The app, not a driver package, follows it: LEDKeeper comes with MSI Center, whatever
    /// lighting controller the laptop has. What a streamed device gets then - its
    /// memory as well, under its stream, or the next frame alone - the app decides by the moment of the run
    /// (RgbAppContext.LedKeeperResetsStreams): after the runs of a sign-in and of an unlock the lights had stayed dark or
    /// without their stream, after the runs of USB device changes a stream went on.
    ///
    /// How it learns that a run finished: Windows' process-exit notification (WMI Win32_ProcessStopTrace), with no look
    /// at the process list at all, where the app has administrator rights - Windows refuses the notification without them
    /// ("Access denied", tried) -; else a look at the process list every 2 s (a look took 1.3 ms of one core on
    /// the reference machine with 275 processes running). A run has finished when no copy of the
    /// program has been running for 5 s (SettleMs): a run can start two copies at once (one of the user, one of the
    /// SYSTEM account, MSI's log), the runs of a sign-in follow each other a few seconds apart - and MSI's reset reaches
    /// the lights some seconds after LEDKeeper's log says it ended, not always after the same time. Measured on the
    /// reference machine with a wait of 1.5 s: after the three runs of a sign-in the app's write, 3.6 to 4.9 s
    /// after each reset, lit the lights again; after an unlock the same write, 4 s after the reset, left them dark, and the
    /// same bytes written again 4 minutes later ("Rescan devices", over the same open controllers) lit them. So there is
    /// one write after a wait of 5 s (about 7 s after the reset), and not one quick write with two later ones (at
    /// 10 s and 30 s, each restarting the device's own animations). Not every case is covered: writes 5 s
    /// (keyboard) and 8 s (bar) after a reset have left the lights dark too - "Rescan devices" writes them again by hand.
    /// The look keeps the copies it saw by their process ids: a copy of the look before that
    /// is gone has exited, whether or not another one started meanwhile - a count of one before and one now said nothing.
    ///
    /// When a run started is noted too, for the app's line (its place beside the start-up
    /// animation): the earliest start of its copies - Windows' process-start notification (Win32_ProcessStartTrace) beside
    /// the exit's, the copies' start times at a look, and once at Start the copies running already (a run of the sign-in
    /// that began before the app). Nothing is decided by it.
    ///
    /// A notification that stops (WMI's service restarted, the subscription canceled) hands
    /// over to the look every 2 s, says so in the log, and is tried again every minute (RetryMs) until it works: the watch
    /// went on saying "followed through Windows' process-exit notification" and followed nothing.
    /// A stop in its first moments counts too (BeginNotify) - not the one that comes with a
    /// start Windows refuses; when it works again, one last look before the look stops sees a copy that went in
    /// between; and an exit told while Start still works is written for.
    ///
    /// Threading: the notifications arrive on WMI threads, the looks, the settle time and the retry on thread-pool timers;
    /// the state is under _lock. The callbacks (finished, note) run outside the lock - finished on a thread-pool thread.
    /// </summary>
    sealed class LedKeeperWatch : IDisposable
    {
        const string ProgramName = "LEDKeeper2";   // the process of MSI Center's Mystic Light module (3.0.35.6 on the reference machine)
        const int LookMs = 2000;                   // the look at the process list without administrator rights
        const int SettleMs = 5000;                 // no copy running for this long: the run is over, and MSI's reset has (mostly) reached the lights (see above)
        const int RetryMs = 60000;                 // the notification is tried again this long after it stopped, and again until it works
        const string NotifyHow = "Windows' process-exit notification", LookHow = "a look every 2 s";   // How: the log's English words (LookMs)

        readonly Action<DateTime, DateTime> _finished;   // the run's start (UTC; MinValue = not seen) and the moment it finished (UTC): the app writes its lighting again
        readonly Func<Dictionary<int, DateTime>> _running;   // the copies running now: process id -> start (UTC; MinValue = Windows does not say), null = the list could not be read
        readonly Action<string> _note;             // a line for the app's log: the notification stopped, or works again; null = none
        readonly object _lock = new object();
        WmiWatch _notify;                          // under _lock: the process-exit notification, or null
        WmiWatch _starts;                          // under _lock: the process-start notification beside it, or null
        Timer _look;                               // under _lock: the look every 2 s, or null
        Timer _retry;                              // under _lock: the next try of the notification after it stopped, or null
        Timer _settle;                             // under _lock: the settle time after a copy went, null until Start
        Dictionary<int, DateTime> _copies = new Dictionary<int, DateTime>();   // under _lock: the copies at the last look, by process id, with their starts
        bool _looked;                              // under _lock: a look has read the list once (a copy new after it started since the look before)
        DateTime _finishedUtc = DateTime.MinValue; // under _lock: when the last copy went - a run whose end is still to be written for
        DateTime _startedUtc = DateTime.MinValue;  // under _lock: the earliest start of a copy of that run, MinValue = none seen
        bool _disposed;
        int _runs;                                 // runs followed (written for), for the diagnostics
        DateTime _lastUtc = DateTime.MinValue;     // ...and when the last of them finished

        /// <summary>
        /// running: the copies running now, by process id with their starts (null: the process list's); note: the app's log
        /// for the watch's own lines (null: none). Nothing is watched before Start.
        /// </summary>
        public LedKeeperWatch(Action<DateTime, DateTime> finished, Func<Dictionary<int, DateTime>> running, Action<string> note)
        {
            _finished = finished;
            _running = running ?? RunningCopies;
            _note = note;
        }

        /// <summary>How the watch learns of an exit: "Windows' process-exit notification" or "a look every 2 s" - "... (the notification stopped)" after it stopped (for the log).</summary>
        public string How { get; private set; }

        /// <summary>"3 runs followed, the last finished at 09:01:14" - or none yet (the diagnostics).</summary>
        public string Summary()
        {
            lock (_lock)
                return _runs == 0 ? "no run followed yet"
                    : _runs + (_runs == 1 ? " run" : " runs") + " followed, the last finished at " + _lastUtc.ToLocalTime().ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>Starts watching: the notification where Windows gives it, else the look every 2 s.</summary>
        public void Start()
        {
            // no administrator rights (Access denied), or WMI is not there: no notification - the look every 2 s does it.
            // The starts beside the exits, where Windows gives those: when a run began. The look
            // learns them from the copies it finds; with the notification, the copies running already are read once here
            WmiWatch w = BeginNotify();
            WmiWatch s = w != null ? SubscribeStarts() : null;
            Dictionary<int, DateTime> already = null;
            if (w != null) { try { already = _running(); } catch { } }
            bool keep = false;
            lock (_lock)
            {
                if (!_disposed)
                {
                    _settle = new Timer(OnSettle, null, Timeout.Infinite, Timeout.Infinite);
                    // an exit the notification told meanwhile - the start
                    // notification's subscription and the process list take tens to hundreds of milliseconds at a sign-in,
                    // when LEDKeeper runs too - noted the run's end with no timer to arm (ExitedLocked), and that run was
                    // never written for: MSI's reset could leave the lights dark
                    if (_finishedUtc != DateTime.MinValue) _settle.Change(SettleMs, Timeout.Infinite);
                    // the notification is kept while it is still the one in use: one that
                    // stopped meanwhile has handed over to the look already, and is tried again (NotifyStopped)
                    keep = w != null && ReferenceEquals(_notify, w);
                    if (keep) { _starts = s; How = NotifyHow; }
                    else if (w == null) { StartLookLocked(); if (_retry == null) How = LookHow; }   // (one that began and stopped at once said so: BeginNotify)
                    if (already != null) foreach (KeyValuePair<int, DateTime> c in already) StartedLocked(c.Value);
                }
            }
            // disposed or stopped meanwhile: the start notification goes, outside the lock - a stop waits for the
            // notification's own threads, which take it (the exit notification went with Dispose or NotifyStopped)
            if (!keep && s != null) s.Dispose();
        }

        /// <summary>
        /// The exit notification (Start, OnRetry), made the one in use
        /// (_notify) BEFORE its start: a stop by itself in its first moments is then a stop of the notification in use -
        /// the look takes over, and it is tried again (NotifyStopped). It became _notify only after the start
        /// notification's subscription (and at Start the process list): a stop meanwhile was taken for one of a
        /// notification the watch no longer used, and the dead one was kept - no look, no retry, the log saying that it
        /// worked (again): nothing was followed until the app started again. Returns it started - the caller takes it while
        /// it is still _notify -, or null: Windows gives none (no administrator rights, "Access denied"; no WMI) and _notify
        /// is null again, or the watch was disposed (meanwhile too: it is stopped here, as Dispose may have stopped it
        /// before its start), or it has one already. A notification Windows refuses throws and nothing more
        /// (WmiWatch): the stop WMI used to tell along with the refusal, and the two fields that told the two apart, are gone.
        /// </summary>
        WmiWatch BeginNotify()
        {
            WmiWatch w = Watcher("Win32_ProcessStopTrace", ExitArrived, ExitStopped);
            lock (_lock)
            {
                if (_disposed || _notify != null) return null;
                _notify = w;
            }
            bool began = Began(w), disposed;
            lock (_lock)
            {
                disposed = _disposed;
                if (!began && ReferenceEquals(_notify, w)) _notify = null;
            }
            if (began && disposed) { w.Dispose(); return null; }
            return began ? w : null;
        }

        /// <summary>The process-start notification, started, or null where Windows gives none - nobody is told of its stop: the starts decide nothing.</summary>
        WmiWatch SubscribeStarts()
        {
            WmiWatch s = Watcher("Win32_ProcessStartTrace", StartArrived, null);
            return Began(s) ? s : null;
        }

        /// <summary>
        /// A notification of WMI's process trace (traceClass: Win32_ProcessStopTrace / Win32_ProcessStartTrace) for the
        /// program, made and not started yet (Began starts it). stopped: told when it stops by itself; null = nobody.
        /// </summary>
        static WmiWatch Watcher(string traceClass, Action<WmiObject> arrived, Action<WmiWatch, string> stopped)
        {
            return new WmiWatch(@"root\CIMV2", "SELECT * FROM " + traceClass + " WHERE ProcessName = '" + ProgramName + ".exe'", arrived, stopped);
        }

        /// <summary>Starts a notification Watcher made: false where Windows gives none (no administrator rights: "Access denied"; no WMI).</summary>
        static bool Began(WmiWatch w)
        {
            try { w.Start(); return true; }
            catch { return false; }
        }

        // a notification's own thread: its events
        void ExitArrived(WmiObject e) { Exited(DateTime.UtcNow); }
        void StartArrived(WmiObject e) { Started(StartOf(e)); }
        void ExitStopped(WmiWatch watch, string why) { NotifyStopped(watch, why); }

        /// <summary>Under _lock: the look every 2 s from now, its first at once - a list of copies of its own, read afresh (nothing when it looks already).</summary>
        void StartLookLocked()
        {
            if (_look != null) return;
            _copies = new Dictionary<int, DateTime>();
            _looked = false;
            _look = new Timer(OnLook, null, 0, LookMs);
        }

        /// <summary>
        /// The exit notification stopped by itself (why: WMI's status): the look every 2 s takes
        /// over, the log hears of it, and the notification is tried again every RetryMs (OnRetry). Only the notification in
        /// use counts - a stop of the watch's own (Dispose, the stop of one it let go) comes with another or none.
        /// The one starting is in use already (BeginNotify): a stop in its first moments
        /// counts.
        /// </summary>
        void NotifyStopped(WmiWatch watch, string why)
        {
            WmiWatch starts;
            lock (_lock)
            {
                if (_disposed || watch == null || !ReferenceEquals(watch, _notify)) return;
                starts = _starts;
                _notify = null; _starts = null;
                StartLookLocked();
                How = LookHow + " (the notification stopped)";
                ArmRetryLocked();
            }
            // the seconds stand in the line's pattern: a unit added to a number by hand is what
            // lang-check refuses in the app's texts (rule 4c), and Note is not one of the log calls it knows
            Note(string.Format(CultureInfo.InvariantCulture, "the process-exit notification stopped ({0}) - looking every 2 s instead; the notification is tried again every {1} s", why, RetryMs / 1000));
            if (starts != null) starts.Dispose();   // (the stopped one is over)
        }

        /// <summary>Under _lock: the next try of the notification, RetryMs from now.</summary>
        void ArmRetryLocked()
        {
            if (_retry == null) _retry = new Timer(OnRetry, null, RetryMs, Timeout.Infinite);
            else _retry.Change(RetryMs, Timeout.Infinite);
        }

        // thread-pool timer: the notification tried again after it stopped - taken when it
        // works (the look stops, the log hears of it), else tried again RetryMs later
        void OnRetry(object state)
        {
            try
            {
                lock (_lock) { if (_disposed || _notify != null) return; }
                WmiWatch w = BeginNotify();
                if (w == null)
                {
                    lock (_lock) { if (!_disposed && _notify == null) ArmRetryLocked(); }   // (refused again; nothing when disposed)
                    return;
                }
                WmiWatch s = SubscribeStarts();
                // one last look, the notification on, before the look stops: a
                // copy that went after the look before and before the notification started was seen by neither - the
                // notification tells of the exits after its start alone -, and its run was never written for. Its end is
                // this look's moment, as at every look (up to 2 s late); an exit both tell is harmless (the later moment,
                // the settle time again)
                try { Looked(_running(), DateTime.UtcNow); } catch { }
                Timer look = null;
                bool back;
                lock (_lock)
                {
                    // taken while it is still the one in use: not disposed, nor stopped again
                    // meanwhile - NotifyStopped kept the look then, and tries it again
                    back = ReferenceEquals(_notify, w);
                    if (back) { _starts = s; look = _look; _look = null; How = NotifyHow; }
                }
                if (!back && s != null) s.Dispose();   // (the exit notification went with Dispose or NotifyStopped)
                if (look != null) { try { look.Dispose(); } catch { } }
                if (back) Note("the process-exit notification works again - the look every 2 s stops");
            }
            catch { }
        }

        /// <summary>A line for the app's log (the note callback), outside the lock.</summary>
        void Note(string line)
        {
            Action<string> n = _note;
            if (n != null) { try { n(line); } catch { } }
        }

        /// <summary>When the copy of a process-start notification started: the event's TIME_CREATED (a FILETIME, UTC), else now.</summary>
        static DateTime StartOf(WmiObject e)
        {
            try
            {
                object created = e["TIME_CREATED"];
                if (created != null) return DateTime.FromFileTimeUtc((long)Convert.ToUInt64(created, CultureInfo.InvariantCulture));
            }
            catch { }
            return DateTime.UtcNow;
        }

        public void Dispose()
        {
            WmiWatch w, s; Timer look, settle, retry;
            lock (_lock)
            {
                if (_disposed) return;
                _disposed = true;
                w = _notify; s = _starts; look = _look; settle = _settle; retry = _retry;
                _notify = null; _starts = null; _look = null; _settle = null; _retry = null;
            }
            if (w != null) w.Dispose();
            if (s != null) s.Dispose();
            if (look != null) { try { look.Dispose(); } catch { } }
            if (settle != null) { try { settle.Dispose(); } catch { } }
            if (retry != null) { try { retry.Dispose(); } catch { } }
        }

        // the copies of the program running now (every session's: the SYSTEM account's copy too) by process id, with their
        // starts (UTC; MinValue where Windows does not say it - another account's copy without administrator rights), null
        // when the list cannot be read
        static Dictionary<int, DateTime> RunningCopies()
        {
            Process[] found = null;
            try
            {
                found = Process.GetProcessesByName(ProgramName);
                var copies = new Dictionary<int, DateTime>();
                foreach (Process p in found)
                {
                    DateTime start = DateTime.MinValue;
                    try { start = p.StartTime.ToUniversalTime(); } catch { }
                    copies[p.Id] = start;
                }
                return copies;
            }
            catch { return null; }
            finally { if (found != null) foreach (Process p in found) { try { p.Dispose(); } catch { } } }
        }

        // thread-pool timer: the look every 2 s
        void OnLook(object state)
        {
            try { Looked(_running(), DateTime.UtcNow); } catch { }
        }

        // thread-pool timer: the settle time after a copy went
        void OnSettle(object state)
        {
            try
            {
                Dictionary<int, DateTime> now = _running();
                DateTime started;
                DateTime f = Settled(now != null ? now.Count : -1, out started);
                if (f == DateTime.MinValue) return;
                Action<DateTime, DateTime> h = _finished;
                if (h != null) h(started, f);
            }
            catch { }
        }

        // ---- the decisions, apart from the clocks and the process list: the loop self-test drives them with its own ----

        /// <summary>
        /// A look found these copies running (process id -> start; null = the list could not be read: nothing learned). A
        /// copy of the look before that is not there any more has exited - whether or not
        /// another one started meanwhile: the count went from one to one and said nothing, until a look found none -, and
        /// so has one whose process id a copy with another start holds now. A copy not seen before has started:
        /// at its start, else - Windows does not say it - at this look, but at the first look (it ran before the watch).
        /// </summary>
        void Looked(Dictionary<int, DateTime> running, DateTime nowUtc)
        {
            lock (_lock)
            {
                if (running == null) return;
                bool gone = false;
                foreach (KeyValuePair<int, DateTime> was in _copies)
                {
                    DateTime now;
                    if (!running.TryGetValue(was.Key, out now) || OtherCopy(was.Value, now)) gone = true;
                }
                foreach (KeyValuePair<int, DateTime> c in running)
                {
                    DateTime was;
                    if (_copies.TryGetValue(c.Key, out was) && !OtherCopy(was, c.Value)) continue;
                    StartedLocked(c.Value != DateTime.MinValue ? c.Value : _looked ? nowUtc : DateTime.MinValue);
                }
                _copies = new Dictionary<int, DateTime>(running);
                _looked = true;
                if (gone) ExitedLocked(nowUtc);
            }
        }

        /// <summary>Two starts under one process id that are both known and differ: another copy has the id now.</summary>
        static bool OtherCopy(DateTime was, DateTime now) { return was != DateTime.MinValue && now != DateTime.MinValue && was != now; }

        /// <summary>A copy exited (the notification): the run may be over - the settle time decides.</summary>
        void Exited(DateTime nowUtc)
        {
            lock (_lock) ExitedLocked(nowUtc);
        }

        void ExitedLocked(DateTime nowUtc)
        {
            if (_disposed) return;
            if (nowUtc > _finishedUtc) _finishedUtc = nowUtc;
            if (_settle != null) _settle.Change(SettleMs, Timeout.Infinite);   // restarted by every exit within it
        }

        /// <summary>A copy started (the notification): the run's start, when it is the earliest of its copies.</summary>
        void Started(DateTime startUtc)
        {
            lock (_lock) StartedLocked(startUtc);
        }

        void StartedLocked(DateTime startUtc)
        {
            if (_disposed || startUtc == DateTime.MinValue) return;
            if (_startedUtc == DateTime.MinValue || startUtc < _startedUtc) _startedUtc = startUtc;
        }

        /// <summary>
        /// The settle time is over: the moment the run finished, when no copy runs any more (once: a second call returns
        /// nothing), else DateTime.MinValue - a copy that still runs, or one that started again, re-arms it when it exits.
        /// A list that could not be read (-1) counts as none running: one write too many is harmless, one too few is not.
        /// started: the run's start - the earliest of its copies -, MinValue when none was seen.
        /// </summary>
        DateTime Settled(int running, out DateTime started)
        {
            lock (_lock)
            {
                started = DateTime.MinValue;
                if (_disposed || running > 0 || _finishedUtc == DateTime.MinValue) return DateTime.MinValue;
                DateTime f = _finishedUtc;
                started = _startedUtc;
                _finishedUtc = DateTime.MinValue;
                _startedUtc = DateTime.MinValue;
                _runs++;
                _lastUtc = f;
                return f;
            }
        }
    }
}
