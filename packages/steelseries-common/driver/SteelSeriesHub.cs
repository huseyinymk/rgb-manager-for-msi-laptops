// RGB Manager for MSI Laptops - lighting for the keyboards, light bars and lid logos of MSI laptops
// Copyright (C) 2026 Hüseyin Yamakoğlu <huseyin@yamakoglu.com>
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
using System.Threading;
using RgbManagerForMsiLaptops.Core;
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.Packages.SteelSeries
{
    /// <summary>
    /// The real ISteelSeriesHub (the golden-trace harness and the loop's self-test have fakes of their own). Owns the KLC
    /// (keyboard) and ALC (bar + logo) HID links, a fast synchronous 0x0C path for the render thread and one
    /// background writer thread ("DeviceWriter") that writes coalesced persistent states (programs → record tables →
    /// commit). The engine does not see it: it sees the two devices over it, KlcDevice and AlcDevice (3.0's drivers
    /// moved it from the app into this package). The links are IHidLinks - HidDevice in the app,
    /// a recorder in the loop self-test, which runs this very writer and checks what it sends (HubWriterTests).
    ///
    /// Threading model
    /// * SendFrame / SendRaw / Rescan / SetHardwareState / ReapplyAll / Flush: any thread.
    /// * Per physical device there is one lock (_devLock[i]); a full packet sequence (programs, records, commit,
    ///   busy wait) is executed while holding it, so a 0x0C frame never interleaves with it.
    /// * _queueLock guards the pending states, the writer flags and Flush's wait; never held while doing I/O.
    /// * _stateLock guards the status, the commit times and the highest program slots written, the connect attempts and
    ///   the presence (not the path: the link keeps it under its own lock); never held while doing I/O.
    /// It said "status / path / commit-time bookkeeping".
    /// * A status change is logged by the thread that detected it (render thread, writer thread or the caller of
    ///   Rescan), always outside of every hub lock. The app learns of it through the devices' IsPresent / Status,
    ///   which its device watch polls (DeviceWatch).
    /// </summary>
    public class SteelSeriesHub : ISteelSeriesHub
    {
        /// <summary>
        /// Short English log lines (connect / disconnect / commit / error): the driver host's log (DriverHost.Log - the app
        /// writes them as "Device: ..."). May be null. Called on arbitrary threads. (At first a static event the app
        /// subscribed to: the app made the hub itself.)
        /// </summary>
        readonly Action<string> _log;

        const int DeviceCount = 2;
        const int ReconnectIntervalMs = 2000;   // SendFrame reconnect throttle; the writer's reconnect after a failed write (NoteWriteFailure)
        // a Rescan within this long of the last scan returns at once, and the writer scans once more when it is up (the
        // second device's Rescan right after the first's: two scans, the second deferred); the asks in between share
        // that scan
        const int RescanDebounceMs = 500;
        const int WriterJoinMs = 1000;
        const int ColorScaleEveryMs = 250;      // the shortest time between two color scales (SendColorScale): the keys go black for each (SetUpAnew)
        const int BrightnessEveryMs = 250;      // the shortest time between two levels of a slider being dragged (SetBrightness)
        const int DarkMs = 25;                  // …and how long the keys are black before the keyboard's controller sets its LEDs up anew (SetUpAnew)
        const int FramesAgainMs = 30;           // the light key's controllers have begun by then what wipes a frame (OnKeys)
        const int LevelWaitMs = 400;            // a press of the light key the app sets no new level for: the old one goes back to the controllers after this long (OnKeys)
        const int FrameLockWaitMs = 4;          // a 0x0C frame waits this long for the device (another frame or a raw report: ~2 ms), never for a table write
        const string NotConnected = "the controller is not connected";   // SendRaw's reason when it cannot be opened (nothing is recorded for that)

        volatile bool _writingKlc, _writingAlc; // the writer is inside a table sequence of the device (IsWriting)

        static readonly string[] DeviceNames = { SteelSeriesShared.KlcName, SteelSeriesShared.AlcName };   // the devices' own names, written once

        readonly IHidLink[] _dev = new IHidLink[DeviceCount];
        // the machine's HID interface paths now (HidDevice.EnumeratePaths in the app; the loop self-test's own list)
        readonly Func<List<string>> _enumerate;
        readonly object[] _devLock = new object[DeviceCount];
        readonly object _queueLock = new object();
        readonly object _stateLock = new object();
        readonly object _scanLock = new object();

        // guarded by _stateLock
        readonly DeviceStatus[] _status = new DeviceStatus[DeviceCount];
        readonly DateTime[] _lastCommit = new DateTime[DeviceCount];
        readonly int[] _highestSlot = new int[DeviceCount];          // the highest program slot written in this session (HighestSlotWritten)
        readonly long[] _lastConnectAttempt = new long[DeviceCount]; // Ticks.Now
        readonly bool[] _everAttempted = new bool[DeviceCount];
        readonly bool[] _present = new bool[DeviceCount];        // the interface was seen in this session (IsPresent); never goes back to false

        // guarded by _queueLock
        readonly HardwareState[] _pending = new HardwareState[DeviceCount];
        readonly HardwareState[] _lastDesired = new HardwareState[DeviceCount];
        readonly bool[] _forceNext = new bool[DeviceCount];           // ignore the dedup image for the next write
        readonly byte[][] _colorScale = new byte[DeviceCount][];     // the report of SetColorScale; null = the controller keeps its own
        readonly bool[] _colorScaleDue = new bool[DeviceCount], _colorScaleLogged = new bool[DeviceCount];
        readonly bool[] _fullBrightness = new bool[DeviceCount], _brightnessDue = new bool[DeviceCount], _brightnessLogged = new bool[DeviceCount];
        readonly Tries[] _colorScaleTries = { new Tries(), new Tries() }, _brightnessTries = { new Tries(), new Tries() };   // the ones that did not reach a controller
        readonly long[] _brightnessDueTick = new long[DeviceCount];  // not before this (Ticks.Now)
        readonly long[] _brightnessAt = { long.MinValue / 2, long.MinValue / 2 };   // when the last level went out (Ticks.Now): one moment for both controllers (SendBrightness)
        readonly int[] _brightness = { -1, -1 };                     // the controllers' own brightness (SetBrightness); -1 = theirs, nothing is sent
        readonly byte[][] _scaleWithWrite = new byte[DeviceCount][]; // the color scale that goes out with the memory write that waits (SendScaleWithWrite); null = none
        Action<LightKeyPress> _lightKey;                             // who is told the presses of the keyboard's light key (TakeLightKey); null = the key is the controllers'
        bool _lightKeyDue;                                           // the keyboard controller is to be told so
        readonly Tries _lightKeyTries = new Tries();                 // the times it did not take that
        long _lightKeyDueTick;                                       // when the keyboard controller is to be told (Ticks.Now)
        int _lightKeysHeld;                                          // (the last key map's: SsProtocol.LightKeysHeld)
        bool _fnHeld;                                                // (so is this)
        // the levels the controllers went to by themselves at the presses the app has not answered yet (OnKeys): one it sets is not sent
        readonly List<int>[] _keyLevels = { new List<int>(), new List<int>() };
        bool _keyPressed;                                            // the light key was pressed since Fn was let go last
        bool _framesDue;                                             // the frames that stood are shown again, not before _framesDueTick (SendFramesAgain)
        long _framesDueTick;
        readonly int[] _brightnessSent = { -1, -1 }, _brightnessKept = { -1, -1 };   // the level a controller has, and the one in its flash
        readonly long[] _colorScaleTick = new long[DeviceCount];     // when the last one went out (writer thread)
        bool _writing;
        bool _scanRequested;
        long _scanDueTick;
        // the reconnect a failed write asks for (NoteWriteFailure, Reconnect)
        readonly bool[] _reconnectArmed = new bool[DeviceCount];
        readonly long[] _reconnectDueTick = new long[DeviceCount];
        readonly bool[] _reconnectSpent = new bool[DeviceCount];     // it reopened the controller and re-queued its state: a failed write arms no other until one goes through

        // guarded by the device's lock: the last frame that went out, and whether it still stands on the LEDs (ShowFrameAgain)
        readonly byte[][] _frame = { new byte[SsProtocol.FeatureLength], new byte[SsProtocol.FeatureLength] };
        readonly bool[] _frameStands = new bool[DeviceCount];

        // writer thread only
        readonly byte[][] _lastImage = new byte[DeviceCount][];

        readonly AutoResetEvent _signal = new AutoResetEvent(false);
        readonly Thread _writer;
        volatile bool _stop;
        volatile string _lastError;
        readonly bool _noHardware;
        long _writesCompleted;
        long _lastScanTick;
        bool _scannedOnce;
        bool _absenceLogged;                                       // "no bar controller on this laptop" was written to the log (once)
        volatile bool _disposed;

        /// <summary>
        /// A hub whose log lines go to log (null: none). It does not touch the hardware synchronously: the writer thread
        /// performs the first scan right after construction; Rescan() scans at once. noHardware = true: a hub that
        /// never opens a HID interface (UI tests beside the running copy); both devices stay "Missing".
        /// </summary>
        public SteelSeriesHub(bool noHardware, Action<string> log)
            : this(noHardware, new HidDevice(SsProtocol.KeyboardMatch, SsProtocol.FeatureLength, SsProtocol.OutputLength),
                   new HidDevice(SsProtocol.AlcMatch, SsProtocol.FeatureLength, SsProtocol.OutputLength), HidDevice.EnumeratePaths, log)
        {
        }

        /// <summary>
        /// A hub over links of the caller's: klc and alc stand where the two controllers' HID
        /// interfaces would be, enumerate gives the machine's interface paths. The loop self-test runs the real writer
        /// over recorders this way - the packets, their order and pace, the skipped repeats, the busy flag, the raw
        /// console's guard -, which no test reached before: the golden traces run a copy of the writer of their own.
        /// </summary>
        public SteelSeriesHub(IHidLink klc, IHidLink alc, Func<List<string>> enumerate, Action<string> log)
            : this(false, klc, alc, enumerate, log)
        {
        }

        SteelSeriesHub(bool noHardware, IHidLink klc, IHidLink alc, Func<List<string>> enumerate, Action<string> log)
        {
            if (klc == null) throw new ArgumentNullException("klc");
            if (alc == null) throw new ArgumentNullException("alc");
            if (enumerate == null) throw new ArgumentNullException("enumerate");
            _log = log;
            _noHardware = noHardware;
            _enumerate = enumerate;
            if (noHardware) { _present[0] = true; _present[1] = true; }   // UI tests: every zone is shown, as on a laptop that has both controllers
            _dev[(int)PhysicalDevice.Klc] = klc;
            _dev[(int)PhysicalDevice.Alc] = alc;
            for (int i = 0; i < DeviceCount; i++)
            {
                _devLock[i] = new object();
                _status[i] = DeviceStatus.Missing;
                _lastCommit[i] = DateTime.MinValue;
                _lastConnectAttempt[i] = Ticks.Now - ReconnectIntervalMs;
                _colorScaleTick[i] = Ticks.Now - ColorScaleEveryMs;
            }
            _scanRequested = true;
            _scanDueTick = Ticks.Now;
            _writer = new Thread(WriterLoop);
            _writer.IsBackground = true;
            _writer.Name = "DeviceWriter";
            _writer.Priority = ThreadPriority.Normal;
            _writer.Start();
        }

        // ------------------------------------------------------------------ status

        public DeviceStatus GetStatus(PhysicalDevice device)
        {
            lock (_stateLock) { return _status[(int)device]; }
        }

        public string GetPath(PhysicalDevice device)
        {
            IHidLink d = _dev[(int)device];
            return d.Connected ? d.Path : null;
        }

        /// <summary>
        /// true once the controller's HID interface has been seen in this session. The bar + logo controller (ALC)
        /// exists on some models only: a laptop without it - a Vector, say - is not a laptop with a broken bar
        /// (the keyboard's device does not ask: KlcDevice is present from the start). Until the interface shows up, the
        /// app behaves as if the controller did not exist: no zones, no warnings, no frames, no table writes. Once seen
        /// it stays "present" for the session, so a controller that drops off the bus (resume, a driver restart) is
        /// reported as missing instead of its zones vanishing from under the user.
        /// </summary>
        public bool IsPresent(PhysicalDevice device) { lock (_stateLock) return _present[(int)device]; }

        /// <summary>
        /// Marks the controllers whose interface is among these HID paths as present (nothing is sent: each link's Find
        /// opens a path with the match in it without access rights, only to read its report lengths - HidDevice.Find,
        /// as recognition's HidInfo.FromPath does -, and closes it again). SteelSeriesShared.Hub calls it with the
        /// start's enumeration (DriverHost.HidPaths) as it makes the hub, before anything else looks at IsPresent, so
        /// the first page, the first trigger evaluation and the first frame already know what this laptop has.
        /// It returned whether that changed something, which its one caller never read.
        /// </summary>
        public void NotePresence(IList<string> paths)
        {
            if (_noHardware || paths == null) return;
            for (int i = 0; i < DeviceCount; i++)
                if (_dev[i].Find(paths) != null) MarkPresent(i);
        }

        /// <summary>Sets the sticky presence flag, with a log line the first time.</summary>
        void MarkPresent(int device)
        {
            lock (_stateLock)
            {
                if (_present[device]) return;
                _present[device] = true;
            }
            Emit(DeviceNames[device] + ": interface present");
        }

        public int PendingJobs
        {
            get
            {
                lock (_queueLock)
                {
                    int n = _writing ? 1 : 0;
                    for (int i = 0; i < DeviceCount; i++) if (_pending[i] != null) n++;
                    return n;
                }
            }
        }

        /// <summary>"yyyy-MM-dd HH:mm:ss  message" of the last error, or null.</summary>
        public string LastError { get { return _lastError; } }

        public long WritesCompleted { get { return Interlocked.Read(ref _writesCompleted); } }

        public DateTime LastCommitTime(PhysicalDevice device)
        {
            lock (_stateLock) { return _lastCommit[(int)device]; }
        }

        public int HighestSlotWritten(PhysicalDevice device)
        {
            lock (_stateLock) { return _highestSlot[(int)device]; }
        }

        /// <summary>Notes a program slot the controller was written (HighestSlotWritten); slots past the ones a controller holds count as its last.</summary>
        void NoteSlot(int device, int slot)
        {
            if (slot > SsProtocol.MaxProgramSlots) slot = SsProtocol.MaxProgramSlots;
            lock (_stateLock) { if (slot > _highestSlot[device]) _highestSlot[device] = slot; }
        }

        public string PowerStates(PhysicalDevice device)
        {
            string p = GetPath(device);
            return p == null ? "not connected" : HidDevice.PowerStates(p);
        }

        /// <summary>
        /// Re-queues the last desired state of one device, ignoring the dedup image: ILightingDevice.Reapply through
        /// SteelSeriesDevice.Reapply - the driver test bench's busy test, and the render loop's re-apply (after a resume
        /// with "Re-apply lighting after sleep" on, a rescan the user asked for, and each run
        /// of MSI's LEDKeeper the app follows) when it leaves the other controller out (not configured, written since, or
        /// streaming over its table); both together go through ReapplyAll. A controller that (re)connects is re-queued by
        /// the hub itself (EnsureConnected).
        /// </summary>
        public void Reapply(PhysicalDevice device)
        {
            if (_disposed) return;
            QueueReapply((int)device);
        }

        void Emit(string msg)
        {
            Action<string> l = _log;
            if (l == null) return;
            try { l(msg); } catch { }
        }

        /// <summary>Notes an error (LastError, the log) and returns the text LastError now holds: the raw console's reason (SendRaw).</summary>
        string RecordError(string msg)
        {
            string e = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture) + "  " + msg;
            _lastError = e;
            Emit("error: " + msg);
            return e;
        }

        /// <summary>
        /// A controller's status change, noted under the hub's locks and logged after them
        /// (LogStatus). A private note, not an event: nothing subscribes - the app's device watch polls the devices'
        /// IsPresent / Status. It was DeviceStatusEventArgs, "raised" by a Raise that only wrote a log line.
        /// </summary>
        sealed class StatusChange
        {
            public readonly PhysicalDevice Device;
            public readonly DeviceStatus Status;
            public StatusChange(PhysicalDevice device, DeviceStatus status) { Device = device; Status = status; }
        }

        /// <summary>Updates the status under _stateLock; returns the change to log later (outside locks) or null when unchanged.</summary>
        StatusChange SetStatus(PhysicalDevice device, DeviceStatus status)
        {
            lock (_stateLock)
            {
                int i = (int)device;
                if (_status[i] == status) return null;
                _status[i] = status;
            }
            return new StatusChange(device, status);
        }

        /// <summary>Writes a status change to the log: "KLC keyboard: Connected (path)".</summary>
        void LogStatus(StatusChange c)
        {
            if (c == null) return;
            Emit(DeviceNames[(int)c.Device] + ": " + c.Status + (c.Status == DeviceStatus.Connected ? " (" + _dev[(int)c.Device].Path + ")" : ""));
        }

        void LogStatus(List<StatusChange> changes)
        {
            if (changes == null) return;
            for (int i = 0; i < changes.Count; i++) LogStatus(changes[i]);
        }

        static List<StatusChange> Add(List<StatusChange> list, StatusChange c)
        {
            if (c == null) return list;
            if (list == null) list = new List<StatusChange>(2);
            list.Add(c);
            return list;
        }

        // ------------------------------------------------------------------ connection helpers (device lock held by the caller)

        /// <summary>
        /// Ensures the device is open. Called with _devLock[device] held. A failed attempt is not repeated for
        /// ReconnectIntervalMs unless force is set. Appends status changes to the list (logged by the caller outside the lock).
        /// After a successful (re)connect the last desired state is re-queued (ignoring the dedup image).
        /// </summary>
        bool EnsureConnected(int device, bool force, IList<string> paths, ref List<StatusChange> changes)
        {
            if (_noHardware) return false;
            IHidLink d = _dev[device];
            if (d.Connected) return true;
            long now = Ticks.Now;
            lock (_stateLock)
            {
                if (!force && _everAttempted[device] && Ticks.Since(_lastConnectAttempt[device], now) < ReconnectIntervalMs) return false;
                _lastConnectAttempt[device] = now;
                _everAttempted[device] = true;
            }
            // without a scan's paths: the machine's interfaces now (one SetupDi pass on this thread)
            bool ok = d.Connect(paths ?? _enumerate());
            if (ok)
            {
                _frameStands[device] = false;
                MarkPresent(device);
                changes = Add(changes, SetStatus((PhysicalDevice)device, DeviceStatus.Connected));
                QueueReapply(device);
            }
            else
            {
                changes = Add(changes, SetStatus((PhysicalDevice)device, DeviceStatus.Missing));
            }
            return ok;
        }

        /// <summary>
        /// Called after a write failure with the device lock held: the link (HidDevice) already retried once and closed itself.
        /// The controller is in Error - a write failed and is being tried again - until the next reconnect makes it
        /// Connected, or Missing when it cannot be opened: a frame's (throttled to ReconnectIntervalMs), a write's, a
        /// rescan's, and the one this asks the writer for ReconnectIntervalMs later (Reconnect). It
        /// was Error only while the handle stayed open, which it never does after a failed write: a transient write error
        /// read "not found" on the device strip and the card. The writer's reconnect: until then nothing
        /// reconnected a controller after a failed memory write of a design it plays by itself (no frames, no new state),
        /// so it stayed in Error for good, the lighting the write lost unwritten. It is not repeated: a failed write after
        /// the reconnect it made arms no other until a write goes through (NoteCommitted) - the app never rewrites a
        /// controller periodically. Returns what was recorded (the raw console's reason).
        /// </summary>
        string NoteWriteFailure(int device, string what, ref List<StatusChange> changes)
        {
            string error = RecordError(DeviceNames[device] + " " + what + " failed: " + _dev[device].LastErrorText);
            lock (_stateLock) { _lastConnectAttempt[device] = Ticks.Now; _everAttempted[device] = true; }
            changes = Add(changes, SetStatus((PhysicalDevice)device, DeviceStatus.Error));
            bool armed = false;
            lock (_queueLock)
            {
                if (!_reconnectSpent[device] && !_reconnectArmed[device])
                {
                    _reconnectArmed[device] = true;
                    _reconnectDueTick[device] = Ticks.Now + ReconnectIntervalMs;
                    armed = true;
                }
            }
            if (armed) Wake();   // the writer waits for it
            return error;
        }

        /// <summary>
        /// Writer thread, ReconnectIntervalMs after a failed write (NoteWriteFailure): the controller is opened again -
        /// Connected, and its last desired state re-queued once (EnsureConnected), which the writer writes next - or
        /// Missing when it cannot be opened. Nothing when it is open already: a frame, a write or a rescan reconnected it
        /// meanwhile (and re-queued its state then).
        /// </summary>
        void Reconnect(int device)
        {
            List<StatusChange> changes = null;
            lock (_devLock[device])
            {
                if (!_dev[device].Connected)
                {
                    Emit(DeviceNames[device] + ": reconnecting after the failed write");
                    if (EnsureConnected(device, true, null, ref changes))
                        lock (_queueLock) { if (_pending[device] != null) _reconnectSpent[device] = true; }
                }
            }
            LogStatus(changes);
        }

        // ------------------------------------------------------------------ fast path (render thread)

        /// <summary>
        /// Sends a 0x0C frame to the keyboard. Render thread, up to 60 fps, no allocations on the success path.
        /// Returns false when the keyboard is unavailable; reconnect attempts are throttled to one per 2 s. It waits at
        /// most FrameLockWaitMs (4 ms) for the device: a frame never waits for a table write in progress -
        /// it is left out, and the call returns false (SendFrameTo).
        /// </summary>
        public bool SendFrame(byte[] frame525) { return SendFrameTo((int)PhysicalDevice.Klc, frame525); }

        /// <summary>0x0C frame to the bar controller: index 0 = logo, 1..52 = bar, byte 3 = record count (verified, volatile).</summary>
        public bool SendAlcFrame(byte[] frame525) { return SendFrameTo((int)PhysicalDevice.Alc, frame525); }

        bool SendFrameTo(int device, byte[] frame525)
        {
            // only the frame command travels this way; everything else goes through the writer or SendRaw's guard
            if (_disposed || frame525 == null || frame525.Length != SsProtocol.FeatureLength || frame525[1] != SsProtocol.CmdFrame) return false;
            List<StatusChange> changes = null;
            bool ok = false;
            // The writer holds this lock for a whole table sequence: packets 20 ms apart, the commit, and the 250 ms
            // the controller must be left alone after it. A frame is a complete picture and the next one is a few
            // milliseconds away, so the sender does not queue up behind the writer (before, it did: a table
            // write of the bar controller froze the render thread, and with it the KEYBOARD's animation, for its
            // whole length). Not sent = false; the loop sends its next frame whatever its dedup says.
            if (!Monitor.TryEnter(_devLock[device], FrameLockWaitMs)) return false;
            try
            {
                if (EnsureConnected(device, false, null, ref changes))
                {
                    ok = _dev[device].SetFeature(frame525);
                    if (!ok) NoteWriteFailure(device, "0x0C frame", ref changes);
                    else
                    {
                        Buffer.BlockCopy(frame525, 0, _frame[device], 0, SsProtocol.FeatureLength);
                        _frameStands[device] = true;
                    }
                }
            }
            finally { Monitor.Exit(_devLock[device]); }
            LogStatus(changes);
            return ok;
        }

        /// <summary>true while the writer thread is inside a table sequence of the device (packets, commit, busy wait).</summary>
        public bool IsWriting(PhysicalDevice device) { return device == PhysicalDevice.Klc ? _writingKlc : _writingAlc; }

        // ------------------------------------------------------------------ raw

        /// <summary>
        /// The only output reports that are documented, byte for byte: "09" (commit) and "0D 00 02" (save), everything
        /// after them zero - and "51 00 R G B", the color scale, none of the three below a quarter. Before, the raw console's guard looked at the command byte alone, so "0D" with any
        /// other bytes behind it would have gone out - and an output report nobody has documented is what switched the
        /// bar controller dark once.
        /// </summary>
        static bool IsDocumentedOutput(byte[] report)
        {
            if (report == null || report.Length != SsProtocol.OutputLength) return false;
            byte[] want = report[1] == SsProtocol.CmdCommit ? SsProtocol.Commit() : report[1] == SsProtocol.CmdSave ? SsProtocol.Save()
                        : report[1] == SsProtocol.CmdColorScale ? SsProtocol.ColorScale(report[3], report[4], report[5]) : null;
            if (want == null || want.Length != report.Length) return false;
            for (int i = 0; i < report.Length; i++) if (report[i] != want[i]) return false;
            return true;
        }

        /// <summary>
        /// 525 bytes → feature report, 65 bytes → output report, anything else → false. Serialised with the writer. error:
        /// why it failed - what this call recorded (LastError's text), or that the controller is not connected (nothing is
        /// recorded for that) -, null when it went out. The raw console took LastError for
        /// the reason, which was the session's last error: an old one, or one another thread recorded meanwhile (the other
        /// controller's frame, the writer, a rescan).
        /// </summary>
        public bool SendRaw(PhysicalDevice device, byte[] report, out string error)
        {
            error = null;
            if (_disposed) { error = NotConnected; return false; }
            bool feature;
            if (report != null && report.Length == SsProtocol.FeatureLength) feature = true;
            else if (report != null && report.Length == SsProtocol.OutputLength) feature = false;
            else { error = "a report of this controller is " + SsProtocol.FeatureLength + " (feature) or " + SsProtocol.OutputLength + " (output) bytes long"; return false; }
            // Safety net: an output report nobody here knew (0x0C, the controller's own brightness) left the bar
            // dark, kept so in its flash, and only the same command with a higher level brought it back
            // (tools/alc-recovery). Only the documented commit, save and color scale leave as output reports, only the
            // table / program / frame commands as feature reports; anything else is refused and logged - that brightness
            // too: the app sets it itself (SetBrightness), and a level sent by hand would stay at the next commit.
            byte cmd = report[1];
            bool allowed = feature ? (cmd == SsProtocol.CmdRecords || cmd == SsProtocol.CmdProgram || cmd == SsProtocol.CmdFrame)
                                   : IsDocumentedOutput(report);
            if (!allowed)
            {
                // RecordError, not Emit: the refusal is the console's reason and stays in LastError (Settings ›
                // Developers › Diagnostics); it used to read "device unavailable" in the console
                error = RecordError(DeviceNames[(int)device] + ": raw " + (feature ? "feature" : "output") + " report with command 0x" + cmd.ToString("X2") + " refused (not a documented command)");
                return false;
            }
            // a program packet with no transition in it (or a run length of zero) takes the backlight down until the
            // controller is written again from another tool: the app's own builder refuses to make one, and the raw
            // console must not be the way around that
            if (feature && cmd == SsProtocol.CmdProgram)
            {
                int steps = report[1 + 0x96], total = report[1 + 0x98] | (report[1 + 0x99] << 8);
                // the engine's name for the most transitions, not SsProtocol's alias of it
                if (steps < 1 || steps > DeviceProgram.MaxSteps || total < 1)
                {
                    error = RecordError(DeviceNames[(int)device] + ": raw program packet refused (" + steps + " transitions, run length " + total + " - a program needs 1.." + DeviceProgram.MaxSteps + " transitions and a run length)");
                    return false;
                }
            }
            int i = (int)device;
            List<StatusChange> changes = null;
            bool ok = false;
            lock (_devLock[i])
            {
                if (!EnsureConnected(i, true, null, ref changes)) error = NotConnected;
                else
                {
                    ok = feature ? _dev[i].SetFeature(report) : _dev[i].SetOutputReport(report);
                    if (!ok) error = NoteWriteFailure(i, "raw " + (feature ? "feature" : "output") + " report", ref changes);
                    // a raw program packet takes the slot its first transition names (payload byte 2,
                    // SsProtocol.BuildProgramPacket): the exit state darkens it too. 0 is the last one (OnTheWire)
                    else if (feature && cmd == SsProtocol.CmdProgram) NoteSlot(i, report[1 + 0x02] == 0 ? SsProtocol.MaxProgramSlots : report[1 + 0x02]);
                    else if (!feature && report[1] == SsProtocol.CmdColorScale) ShowFrameAgain(i);
                    else if (!feature && report[1] == SsProtocol.CmdCommit)
                    {
                        _frameStands[i] = false;
                        // a raw commit is a flash write: record it and respect the busy window like the writer does
                        lock (_stateLock) { _lastCommit[i] = DateTime.UtcNow; }
                        Interlocked.Increment(ref _writesCompleted);
                        Emit(DeviceNames[i] + ": raw commit");
                        Thread.Sleep(SsProtocol.CommitBusyMs);
                    }
                }
            }
            LogStatus(changes);
            return ok;
        }

        // ------------------------------------------------------------------ queue

        /// <summary>Stores the newest desired state (cloned) and wakes the writer. Intermediate states are dropped.</summary>
        public void SetHardwareState(PhysicalDevice device, HardwareState state, bool force)
        {
            if (_disposed || state == null) return;
            HardwareState copy = state.Clone();
            lock (_queueLock)
            {
                QueueStateLocked((int)device, copy, force, state.ColorScale);
            }
            _signal.Set();
        }

        public void SetHardwareStates(HardwareState klc, HardwareState alc, bool forceKlc, bool forceAlc)
        {
            if (_disposed || (klc == null && alc == null)) return;
            lock (_queueLock)
            {
                if (klc != null) QueueStateLocked(0, klc.Clone(), forceKlc, klc.ColorScale);
                if (alc != null) QueueStateLocked(1, alc.Clone(), forceAlc, alc.ColorScale);
            }
            _signal.Set();
        }

        void QueueStateLocked(int i, HardwareState copy, bool force, int[] scale)
        {
            _lastDesired[i] = copy;
            _pending[i] = copy;
            if (force) _forceNext[i] = true;
            if (scale != null && !_colorScaleTries[i].GivenUp)
            {
                byte[] report = SsProtocol.ColorScale(scale[0], scale[1], scale[2]);
                _scaleWithWrite[i] = Bytes.Same(report, _colorScale[i]) ? null : report;
            }
        }

        /// <summary>Re-queues the last desired state of both devices ignoring the dedup image.</summary>
        public void ReapplyAll()
        {
            if (_disposed) return;
            lock (_queueLock)
            {
                for (int i = 0; i < DeviceCount; i++) QueueReapplyLocked(i);
            }
            _signal.Set();
        }

        void QueueReapply(int device)
        {
            lock (_queueLock) { QueueReapplyLocked(device); }
            _signal.Set();
        }

        void QueueReapplyLocked(int device)
        {
            if (_colorScale[device] != null) { _colorScaleDue[device] = true; _colorScaleLogged[device] = false; }
            if (_fullBrightness[device] || _lightKey != null) DueBrightnessLocked(device, true);
            if (device == (int)PhysicalDevice.Klc && _lightKey != null) DueLightKeyLocked(0);
            _forceNext[device] = true;
            if (_lastDesired[device] != null && _pending[device] == null) _pending[device] = _lastDesired[device];
        }

        public void SetColorScale(PhysicalDevice device, int r, int g, int b)
        {
            int i = (int)device;
            byte[] report = SsProtocol.ColorScale(r, g, b);
            lock (_queueLock)
            {
                if (_disposed || _colorScaleTries[i].GivenUp) return;
                if (_scaleWithWrite[i] != null) { _scaleWithWrite[i] = report; return; }   // it is for the picture the waiting write brings, and goes out with it
                // the controller has it, or gets it when it connects
                if (Bytes.Same(report, _colorScale[i])) return;
                _colorScale[i] = report;
                _colorScaleDue[i] = true;
            }
            _signal.Set();
        }

        public void SetFullBrightness(PhysicalDevice device)
        {
            lock (_queueLock) { _fullBrightness[(int)device] = true; _brightness[(int)device] = 255; DueBrightnessLocked((int)device, true); }
            _signal.Set();
        }

        public bool DimsItself(PhysicalDevice device) { lock (_queueLock) return _lightKey != null && !_brightnessTries[(int)device].GivenUp; }

        public int StaysAt(PhysicalDevice device)
        {
            lock (_queueLock)
            {
                if (_lightKey == null || _brightnessTries[(int)device].Lost == 0 || _brightnessTries[(int)device].GivenUp) return -1;
                int there = LevelThereLocked((int)device);
                return there < 0 ? 255 : there;   // (it never told: the colors do all of it)
            }
        }

        /// <summary>The level a controller has now: the one it went to by itself at the light key's last press, or the last one sent. -1 = not known.</summary>
        int LevelThereLocked(int device) { List<int> levels = _keyLevels[device]; return levels.Count > 0 ? levels[levels.Count - 1] : _brightnessSent[device]; }

        public void SetBrightness(PhysicalDevice device, int level)
        {
            int i = (int)device;
            lock (_queueLock)
            {
                if (_disposed || _lightKey == null || level == _brightness[i]) return;
                int there = _keyLevels[i].IndexOf(level);
                if (there >= 0)
                {
                    // the light key: the controller has gone there by itself, and keeps it in its flash as the key is let go
                    _keyLevels[i].RemoveRange(0, there + 1);
                    _brightness[i] = _brightnessSent[i] = _brightnessKept[i] = level;
                    _brightnessTries[i].Reached();
                    if (_keyLevels[i].Count == 0) _brightnessDue[i] = false;
                    return;
                }
                bool first = _brightness[i] < 0;
                _brightness[i] = level;
                // of a slider's levels the newest, four a second; one that is due already keeps its moment, which is both controllers'
                int wait = (int)Math.Max(0, BrightnessEveryMs - (Ticks.Now - _brightnessAt[i]));
                if (_brightnessDue[i]) wait = Math.Min(wait, (int)Math.Max(0, _brightnessDueTick[i] - Ticks.Now));
                DueBrightnessLocked(i, first, wait);
            }
            _signal.Set();
        }

        /// <summary>The controller's own brightness goes out next (SendBrightness); log: with a line, as at a connect - not at every press of the light key.</summary>
        void DueBrightnessLocked(int device, bool log, int ms = 0)
        {
            if (_brightnessTries[device].GivenUp || _brightness[device] < 0) return;
            _brightnessDue[device] = true;
            _brightnessDueTick[device] = Ticks.Now + ms;
            if (log) _brightnessLogged[device] = false;
        }

        /// <summary>
        /// Device lock held, after a setting's report that did not go out: the controller is there, so it did not take it. It is not
        /// asked again at every connect - the failed report closed it, and that would close it for good -, but after a while (Tries).
        /// false: it left the bus - a sleep, a driver's restart - and gets the setting when it is back; it was once taken
        /// for a refusal too.
        /// </summary>
        bool Refused(int device) { return _dev[device].Find(_enumerate()) != null; }

        /// <summary>
        /// The reports of one setting a controller did not take although it was there. One lost report left the setting
        /// alone until the app was closed. Now it goes out again after 3 s, then after twice as long each time, a minute at the most - every
        /// try closes the controller, and its picture is written anew. One that took none in this session does not know the
        /// command: given up after the third. Locked: _queueLock.
        /// </summary>
        sealed class Tries
        {
            bool _known;                                       // it took one in this session
            public int Lost { get; private set; }              // not taken, one after the other
            public long Again { get; private set; }            // not before this (Ticks.Now)
            public bool GivenUp { get { return !_known && Lost >= 3; } }
            public bool Wait { get { return Ticks.Now - Again < 0; } }
            public void Reached() { _known = true; Lost = 0; Again = 0; }
            public void Missed() { Again = Ticks.Now + Math.Min(60000, 3000 << Math.Min(Lost, 5)); Lost++; }
        }

        /// <summary>
        /// Device lock held: a setting's report the controller did not take (Refused). The link is closed: the writer opens it
        /// again as after a failed write (Reconnect), if nothing else does before. The log says the first and the one it is given
        /// up with. true = it is tried again.
        /// </summary>
        bool TryAgain(int device, Tries tries, string what)
        {
            bool given;
            lock (_queueLock)
            {
                tries.Missed();
                given = tries.GivenUp;
                _reconnectArmed[device] = true; _reconnectDueTick[device] = Ticks.Now + ReconnectIntervalMs;
                if (!given && tries.Lost > 1) return true;
            }
            RecordError(DeviceNames[device] + " " + what + ": " + _dev[device].LastErrorText + (given ? " - given up" : " - tried again"));
            return !given;
        }

        /// <summary>
        /// Writer thread: the controller's own brightness, when it is due and the controller is open. While one does not take it
        /// (Tries) it stays at the brightness it has, and the loop does the rest in the colors (StaysAt). true = a report went out: the caller
        /// pauses before the controller's next one - not between the two controllers, whose lights change together, and not with
        /// the device locked where it need not be: the frames of a live effect go on while a slider is dragged. now: before a
        /// memory write, whose commit keeps the level.
        /// </summary>
        bool SendBrightness(int device, bool now = false)
        {
            int level;
            bool tell;
            lock (_queueLock)
            {
                if (!_brightnessDue[device] || _brightnessTries[device].Wait || (!now && Ticks.Now - _brightnessDueTick[device] < 0)) return false;
                _brightnessDue[device] = false;
                // right after the other controller: its moment counts for both, so that they go together the next time too
                long other = _brightnessAt[1 - device];
                _brightnessAt[device] = Ticks.Now - other < BrightnessEveryMs / 2 ? other : Ticks.Now;
                _brightnessSent[device] = LevelThereLocked(device);
                _keyLevels[device].Clear();
                level = _brightness[device];
                tell = !_brightnessLogged[device];
            }
            lock (_devLock[device])
            {
                if (!_dev[device].Connected) return false;
                if (SetUpAnew(device, SsProtocol.Brightness(level)))
                {
                    lock (_queueLock) { _brightnessSent[device] = level; _brightnessTries[device].Reached(); }
                    if (tell) { lock (_queueLock) _brightnessLogged[device] = true; Emit(DeviceNames[device] + ": brightness " + level + " of 255"); }
                }
                else if (Refused(device))
                {
                    bool again = TryAgain(device, _brightnessTries[device], "took no brightness");
                    lock (_queueLock) { _brightnessDue[device] = again; _brightnessLogged[device] = false; }
                }
            }
            return true;
        }

        /// <summary>
        /// Device lock held: sends a report that has the controller set up every LED anew (its brightness, its color scale).
        /// The keyboard's controller lights its keys row after row, and stands still while it does that: the row that is lit stays lit, and
        /// its keys flashed brighter than they ever are (seen in slow motion; the GE76's program, 8005694, does it within the USB
        /// interrupt, which the rows' timer has to wait for). So the keys are black for a moment first - tried on the reference machine: no flash.
        /// </summary>
        bool SetUpAnew(int device, byte[] report)
        {
            HardwareState shown = null;
            if (device == (int)PhysicalDevice.Klc) lock (_queueLock) shown = _lastDesired[device];
            if (shown != null && shown.Records.Count > 0)
            {
                byte[] ids = shown.Records.ConvertAll(r => r.Index).ToArray(), black = SsProtocol.NewFrameBuffer();
                SsProtocol.FillFrame(black, ids, new byte[ids.Length * 3], ids.Length);
                if (_dev[device].SetFeature(black)) Thread.Sleep(DarkMs);
            }
            if (_dev[device].SetOutputReport(report)) { ShowFrameAgain(device); return true; }
            // not taken by a controller that is there: the black frame must not stay on the keys
            if (shown != null && Refused(device)) lock (_queueLock) { _forceNext[device] = true; if (_pending[device] == null) _pending[device] = _lastDesired[device]; }
            return false;
        }

        /// <summary>
        /// After a report that shows the controller's table anew (the color scale, the brightness), device lock
        /// held: the frame that stood on the LEDs goes out again, at once. Without it a picture that stands still - black in
        /// the table, which a streamed zone is - was dark until the loop's next keep-alive, up to 2 s.
        /// </summary>
        void ShowFrameAgain(int device)
        {
            if (_frameStands[device]) _dev[device].SetFeature(_frame[device]);
        }

        // ------------------------------------------------------------------ the keyboard's light key

        public void TakeLightKey(Action<LightKeyPress> pressed)
        {
            lock (_queueLock)
            {
                if (_disposed || pressed == _lightKey) return;
                _lightKey = pressed;
                DueLightKeyLocked(0);
                // taken: the caller sets the level. Given back: full, as before the app - for the colors, which have the brightness from now on
                // (a level that waited still went out as "not known", which is 0 - dark)
                for (int i = 0; i < DeviceCount; i++) { _keyLevels[i].Clear(); _brightnessDue[i] = false; _brightness[i] = pressed != null ? -1 : 255; if (pressed == null) DueBrightnessLocked(i, true); }
            }
            _signal.Set();
        }

        /// <summary>The keyboard controller is told in ms from now whether it is to tell its keys (SendLightKey).</summary>
        void DueLightKeyLocked(int ms)
        {
            if (_lightKeyTries.GivenUp) return;
            _lightKeyDue = true;
            _lightKeyDueTick = Ticks.Now + ms;
        }

        /// <summary>
        /// Writer thread: when it is due and the keyboard controller is open, it is told to tell its keys, and the app listens - or
        /// both end. One that is not open is told when it connects (QueueReapply), and one that left the bus without anything
        /// having missed it yet is tried every 2 s until then. One that does not take it is told again after a while (Tries), and gets
        /// the app's brightness with it: a press meanwhile changed the lights, and nobody told. One that never does keeps its light key.
        /// </summary>
        void SendLightKey()
        {
            const int device = (int)PhysicalDevice.Klc;
            bool on;
            lock (_queueLock)
            {
                if (!_lightKeyDue || _lightKeyTries.Wait || Ticks.Now - _lightKeyDueTick < 0) return;
                _lightKeyDue = false;
                _lightKeysHeld = 0; _fnHeld = false; _keyPressed = false;
                on = _lightKey != null;
            }
            lock (_devLock[device])
            {
                IHidLink d = _dev[device];
                if (!d.Connected) return;
                bool ok = !on || d.Listen(SsProtocol.InputLength, OnKeys, OnKeysEnded);
                if (ok) ok = d.SetOutputReport(SsProtocol.TellKeys(on));
                if (!on || !ok) d.StopListening();
                if (ok)
                {
                    lock (_queueLock)
                    {
                        if (_lightKeyTries.Lost > 0) for (int i = 0; i < DeviceCount; i++) DueBrightnessLocked(i, false);
                        _lightKeyTries.Reached();
                    }
                    Emit(DeviceNames[device] + ": the light key is " + (on ? "the app's" : "the controller's"));
                }
                else if (Refused(device))
                {
                    bool again = TryAgain(device, _lightKeyTries, "does not tell its light key");
                    lock (_queueLock) _lightKeyDue = again;
                }
                else if (on) lock (_queueLock) DueLightKeyLocked(ReconnectIntervalMs);
                Thread.Sleep(SsProtocol.InterPacketDelayMs);
            }
        }

        /// <summary>
        /// The keyboard controller told the keys held (a thread of Windows' pool). At a press of the light key both controllers
        /// have changed their brightness already, and whoever took the key is told. The level it sets then (SetBrightness)
        /// is mostly the one they went to by themselves (AfterLightKey), and nothing is sent: the lights change once, by the laptop's
        /// own hand. Another level goes out at once; none set, the old one goes back after LevelWaitMs. A frame that stood on the
        /// LEDs is wiped by what the controllers do then, and again as the key and Fn are let go: it is shown again.
        /// A report that is no key map (SsProtocol.IsKeyMap) says nothing of the keys. One that comes while Fn is held may
        /// have been a press all the same: the level goes back then too, so that the lights are not left at another one, and the user
        /// presses again.
        /// </summary>
        void OnKeys(byte[] report)
        {
            bool map = SsProtocol.IsKeyMap(report);
            int held = map ? SsProtocol.LightKeysHeld(report) : 0, pressed = 0;
            Action<LightKeyPress> told;
            lock (_queueLock)
            {
                told = _lightKey;
                if (told == null || (!map && !_fnHeld)) return;
                if (map)
                {
                    bool fnWas = _fnHeld;
                    _fnHeld = SsProtocol.FnHeld(report);
                    if (held == _lightKeysHeld && !(_keyPressed && fnWas && !_fnHeld)) return;
                    pressed = held & ~_lightKeysHeld;
                    _lightKeysHeld = held;
                    _keyPressed = pressed != 0 || (_keyPressed && _fnHeld);
                    _framesDue = true; _framesDueTick = Ticks.Now + FramesAgainMs;
                }
                if (!map || pressed != 0)
                    for (int i = 0; i < DeviceCount; i++)
                    {
                        List<int> levels = _keyLevels[i];
                        int now = _brightnessTries[i].GivenUp ? -1 : LevelThereLocked(i);   // (the one it has: a slider's last may wait still)
                        for (int k = 0; k < SsProtocol.LightKeys.Length; k++)
                        {
                            int after = (pressed & (1 << k)) == 0 || now < 0 ? -1 : SsProtocol.AfterLightKey(SsProtocol.LightKeys[k], now);
                            if (after >= 0) levels.Add(after);
                        }
                        DueBrightnessLocked(i, false, LevelWaitMs);
                    }
            }
            Wake();
            for (int i = 0; i < SsProtocol.LightKeys.Length; i++)
            {
                if ((pressed & (1 << i)) == 0) continue;
                Emit(DeviceNames[(int)PhysicalDevice.Klc] + ": the light key was pressed (" + SsProtocol.LightKeys[i] + ")");
                told(SsProtocol.LightKeys[i]);
            }
        }

        /// <summary>Writer thread: the frames that stood on the LEDs before the light key's controllers wiped them (OnKeys).</summary>
        void SendFramesAgain()
        {
            lock (_queueLock)
            {
                if (!_framesDue || Ticks.Now - _framesDueTick < 0) return;
                _framesDue = false;
            }
            for (int i = 0; i < DeviceCount; i++) lock (_devLock[i]) if (_dev[i].Connected) ShowFrameAgain(i);
        }

        /// <summary>
        /// The reading ended by itself: the controller left the bus. Told again when it connects; and from here, for one that
        /// comes back before anything missed it (a write that failed opened it again: HidDevice.Send).
        /// </summary>
        void OnKeysEnded()
        {
            lock (_queueLock) { if (_lightKey == null) return; DueLightKeyLocked(ReconnectIntervalMs); }
            Wake();
        }

        /// <summary>The writer looks at once. From a thread that may be late: a hub that is disposed has no signal any more.</summary>
        void Wake() { try { _signal.Set(); } catch (ObjectDisposedException) { } }

        public bool ColorScaleRefused(PhysicalDevice device) { lock (_queueLock) return _colorScaleTries[(int)device].GivenUp; }

        /// <summary>
        /// Writer thread: the controller's color scale, when it is due and the controller is open (one that is not gets it when
        /// it connects: QueueReapply), before a memory write that waits. The log says it at a connect and a re-apply, not at
        /// every step of a slider. A controller that never takes one (Tries) keeps the scale it has, the loop corrects
        /// the colors (SteelSeriesDevice.ScalesColors), and its frames and memory writes go on.
        /// </summary>
        void SendColorScale(int device)
        {
            byte[] report;
            bool tell;
            lock (_queueLock) if (!_colorScaleDue[device] || _colorScale[device] == null || _colorScaleTries[device].Wait) return;
            int rest = ColorScaleEveryMs - Ticks.Since(_colorScaleTick[device], Ticks.Now);
            if (rest > 0 && rest <= ColorScaleEveryMs) Thread.Sleep(rest);   // a slider being dragged: the newest, four a second
            lock (_queueLock)
            {
                _colorScaleDue[device] = false;
                report = _colorScale[device];
                tell = !_colorScaleLogged[device];
            }
            lock (_devLock[device])
            {
                if (!_dev[device].Connected) return;
                if (SetUpAnew(device, report))
                {
                    ScaleReached(device);
                    if (tell) { lock (_queueLock) _colorScaleLogged[device] = true; Emit(DeviceNames[device] + ": color scale " + report[3] + " " + report[4] + " " + report[5]); }
                }
                else if (Refused(device)) ScaleMissed(device);
                Thread.Sleep(SsProtocol.InterPacketDelayMs);
            }
        }

        void ScaleReached(int device) { _colorScaleTick[device] = Ticks.Now; lock (_queueLock) _colorScaleTries[device].Reached(); }

        void ScaleMissed(int device)
        {
            bool again = TryAgain(device, _colorScaleTries[device], "took no color scale");
            lock (_queueLock)
            {
                _colorScaleDue[device] = again; _colorScaleLogged[device] = false;
                if (!again) { _colorScale[device] = null; _scaleWithWrite[device] = null; }
            }
        }

        /// <summary>
        /// Writer thread, device lock held: the color scale that came with the state being written (HardwareState.ColorScale),
        /// after its packets and right before the commit that shows them - or alone, for a state the controller holds already.
        /// </summary>
        void SendScaleWithWrite(int device)
        {
            byte[] report;
            lock (_queueLock)
            {
                report = _scaleWithWrite[device];
                if (report == null) return;
                _scaleWithWrite[device] = null;
                _colorScale[device] = report; _colorScaleDue[device] = _colorScaleTries[device].Wait;
                if (_colorScaleDue[device]) return;
            }
            if (SetUpAnew(device, report)) ScaleReached(device);
            else if (Refused(device)) ScaleMissed(device);
        }

        /// <summary>Blocks until no state is pending and the writer is idle, or the timeout elapses.</summary>
        public bool Flush(int timeoutMs)
        {
            if (_disposed) return true;
            if (Thread.CurrentThread == _writer) return true;   // never wait for ourselves
            // the time left on a Stopwatch: a wall-clock deadline waited longer when the
            // clock was set back meanwhile (this runs while the app leaves, Windows' shutdown among the times)
            var waited = System.Diagnostics.Stopwatch.StartNew();
            int budget = timeoutMs < 0 ? 0 : timeoutMs;
            lock (_queueLock)
            {
                while (true)
                {
                    bool busy = _writing;
                    for (int i = 0; i < DeviceCount && !busy; i++) if (_pending[i] != null) busy = true;
                    if (!busy) return true;
                    int remaining = budget - (int)waited.ElapsedMilliseconds;
                    if (remaining <= 0) return false;
                    Monitor.Wait(_queueLock, remaining);
                }
            }
        }

        // ------------------------------------------------------------------ rescan

        /// <summary>
        /// Re-enumerates (one SetupDi pass) and (re)connects both devices synchronously, logging every change on the
        /// calling thread. If a scan ran less than RescanDebounceMs (500 ms) ago the call returns immediately and the
        /// writer thread scans again when that time is up. The hub does not see Windows' device changes itself - the app
        /// coalesces them and asks each device once (AppContext.ScheduleRescan, RescanDevices; who asks:
        /// ISteelSeriesHub.Rescan) -: what this catches is the second of the two devices over this hub asking right after
        /// the first (SteelSeriesDevice.Rescan), whose scan is then the writer's, a moment later; a scan asked meanwhile is
        /// never lost. The app's 2 s look in the first minute while a controller is missing
        /// (AppContext.WatchArrivals) asks both devices, so it comes here twice each time: one scan, one deferred.
        /// </summary>
        public void Rescan()
        {
            if (_disposed) return;
            long now = Ticks.Now;
            lock (_queueLock)
            {
                if (_scannedOnce && Ticks.Since(_lastScanTick, now) < RescanDebounceMs)
                {
                    _scanRequested = true;
                    _scanDueTick = _lastScanTick + RescanDebounceMs;
                    _signal.Set();
                    return;
                }
            }
            DoScan();
        }

        void DoScan()
        {
            List<StatusChange> changes = null;
            lock (_scanLock)
            {
                lock (_queueLock) { _lastScanTick = Ticks.Now; _scannedOnce = true; _scanRequested = false; }
                if (_noHardware) return;
                List<string> paths = _enumerate();
                // presence first, for every controller, before any of them is opened: whoever sees the keyboard
                // connected also knows by then whether this laptop has a bar controller
                for (int i = 0; i < DeviceCount; i++)
                    if (_dev[i].Find(paths) != null) MarkPresent(i);
                if (!_absenceLogged && !IsPresent(PhysicalDevice.Alc))
                {
                    _absenceLogged = true;
                    Emit(DeviceNames[(int)PhysicalDevice.Alc] + ": no such controller on this laptop for now - the keyboard controller is driven alone until one shows up");   // this driver's pair, not the app's: other drivers' devices go on as they are
                }
                for (int i = 0; i < DeviceCount; i++)
                {
                    IHidLink d = _dev[i];
                    string found = d.Find(paths);
                    lock (_devLock[i])
                    {
                        if (found == null)
                        {
                            if (d.Connected) { d.Close(); Emit(DeviceNames[i] + ": interface disappeared"); }
                            changes = Add(changes, SetStatus((PhysicalDevice)i, DeviceStatus.Missing));
                            continue;
                        }
                        if (d.Connected)
                        {
                            // still open; if the interface path changed (re-enumerated by the bus) reopen it
                            if (!string.Equals(d.Path, found, StringComparison.OrdinalIgnoreCase)) d.Close();
                            else { changes = Add(changes, SetStatus((PhysicalDevice)i, DeviceStatus.Connected)); continue; }
                        }
                        if (!EnsureConnected(i, true, paths, ref changes))
                            RecordError(DeviceNames[i] + " present but CreateFile failed: " + d.LastErrorText);
                    }
                }
            }
            LogStatus(changes);
        }

        // ------------------------------------------------------------------ writer thread

        void WriterLoop()
        {
            while (!_stop)
            {
                try
                {
                    int wait = Timeout.Infinite;
                    lock (_queueLock)
                    {
                        if (_scanRequested) wait = Until(_scanDueTick, wait);
                        if (_lightKeyDue) wait = Until(Math.Max(_lightKeyDueTick, _lightKeyTries.Again), wait);
                        if (_framesDue) wait = Until(_framesDueTick, wait);
                        for (int i = 0; i < DeviceCount; i++) if (_reconnectArmed[i]) wait = Until(_reconnectDueTick[i], wait);
                        for (int i = 0; i < DeviceCount; i++) if (_brightnessDue[i]) wait = Until(Math.Max(_brightnessDueTick[i], _brightnessTries[i].Again), wait);
                        for (int i = 0; i < DeviceCount; i++) if (_colorScaleDue[i]) wait = Until(_colorScaleTries[i].Again, wait);
                    }
                    if (wait != 0) _signal.WaitOne(wait);
                    if (_stop) break;

                    bool scan;
                    var reconnect = new bool[DeviceCount];
                    lock (_queueLock)
                    {
                        scan = _scanRequested && Ticks.Now - _scanDueTick >= 0;
                        for (int i = 0; i < DeviceCount; i++)
                            if (_reconnectArmed[i] && Ticks.Now - _reconnectDueTick[i] >= 0) { _reconnectArmed[i] = false; reconnect[i] = true; }
                    }
                    if (scan) DoScan();
                    for (int i = 0; i < DeviceCount; i++) if (reconnect[i]) Reconnect(i);

                    while (!_stop)
                    {
                        bool dimmed = false;
                        for (int i = 0; i < DeviceCount; i++) dimmed |= SendBrightness(i);   // both, then the rest: the lights change together
                        if (dimmed) Thread.Sleep(SsProtocol.InterPacketDelayMs);
                        SendFramesAgain();
                        SendLightKey();
                        for (int i = 0; i < DeviceCount; i++) SendColorScale(i);
                        // everything pending is taken at once: two pending states are written as a pair (see WriteStates)
                        var states = new HardwareState[DeviceCount];
                        var forces = new bool[DeviceCount];
                        int n = 0;
                        lock (_queueLock)
                        {
                            for (int i = 0; i < DeviceCount; i++)
                            {
                                if (_pending[i] == null) continue;
                                states[i] = _pending[i]; _pending[i] = null;
                                forces[i] = _forceNext[i]; _forceNext[i] = false;
                                n++;
                            }
                            if (n == 0) break;
                            _writing = true;
                        }
                        try { WriteStates(states, forces); }
                        catch (Exception ex) { RecordError("writer: " + ex.Message); }
                        finally
                        {
                            lock (_queueLock) { _writing = false; Monitor.PulseAll(_queueLock); }
                        }
                    }
                }
                catch (Exception ex)
                {
                    RecordError("writer loop: " + ex.Message);
                }
            }
        }

        /// <summary>The writer's wait: the milliseconds until dueTick (0 when it has passed), or wait when that is sooner.</summary>
        static int Until(long dueTick, int wait)
        {
            long rem = dueTick - Ticks.Now;
            if (rem < 0) rem = 0;
            return wait == Timeout.Infinite || rem < wait ? (int)rem : wait;
        }

        /// <summary>Builds every packet of the state (no I/O). Returns null (and records the error) when the state is invalid.</summary>
        List<byte[]> BuildPackets(int device, HardwareState state)
        {
            try { return Packets((PhysicalDevice)device, state); }
            catch (Exception ex)
            {
                RecordError(DeviceNames[device] + " state rejected: " + ex.Message);
                return null;
            }
        }

        /// <summary>
        /// Every packet the writer sends for a state, in order (no I/O): its programs (0x0B), then the controller's table -
        /// the keyboard's packets with a record for each of its table's ids (SsProtocol.KeyboardTable), a bar controller's record for each of
        /// its lights (the reference machine's 53, 0 = the logo, 1..52 = the bar, in two packets of 30 and 23) -; an id the state
        /// has no record for is static black, and of two records with one id the later counts. Throws for an invalid state (a null or invalid program: a packet
        /// without a transition is never made). Open for the golden traces, which wrote the packets
        /// of each state with a copy of this once: a change here did not reach them.
        /// </summary>
        public static List<byte[]> Packets(PhysicalDevice device, HardwareState state)
        {
            if (state == null) throw new ArgumentNullException("state");
            var packets = new List<byte[]>(8);
            if (state.Programs != null)
            {
                foreach (DeviceProgram p in state.Programs)
                {
                    if (p == null) throw new InvalidOperationException("null program in state");
                    packets.Add(SsProtocol.BuildProgramPacket(p));   // throws for invalid programs (never sends 0 transitions)
                }
            }
            // the state's record of each id (a table write is rare: two small arrays a write)
            var records = new ColorRecord[256];
            var present = new bool[256];
            if (state.Records != null)
                foreach (ColorRecord r in state.Records) { records[r.Index] = r; present[r.Index] = true; }
            Func<byte, ColorRecord> lookup = delegate(byte id) { return present[id] ? records[id] : ColorRecord.Static(id, 0, 0, 0); };
            if (device == PhysicalDevice.Klc)
            {
                packets.AddRange(SsProtocol.BuildKeyboardTable(lookup, state.Table ?? SsProtocol.KeyboardTable(false, new int[0])));
            }
            else
            {
                var recs = new List<ColorRecord>(state.AlcLights);
                for (int i = 0; i < state.AlcLights; i++) recs.Add(lookup((byte)i));
                packets.AddRange(SsProtocol.BuildAlcTable(recs));
            }
            return packets;
        }

        static byte[] Concat(List<byte[]> packets)
        {
            int n = 0;
            for (int i = 0; i < packets.Count; i++) n += packets[i].Length;
            var img = new byte[n];
            int o = 0;
            for (int i = 0; i < packets.Count; i++) { Buffer.BlockCopy(packets[i], 0, img, o, packets[i].Length); o += packets[i].Length; }
            return img;
        }

        /// <summary>
        /// How the controller took one write, for its log line (Measured): the time its packets' hand-overs
        /// took together - HidD_SetFeature returns once the controller has taken the report -, the slowest of them, and the
        /// commit's (HidD_SetOutputReport). They say whether the controller took a write as fast as usual (1-3 ms a report on
        /// the reference machine) or held it up - a controller another program talks to at the same moment may. They showed
        /// once that the app wrote nothing when the GE68's lights went dark after a boot: it was MSI's LEDKeeper,
        /// which the app can follow (LedKeeperWatch).
        /// </summary>
        sealed class WriteTimes
        {
            public double PacketsMs, SlowestMs, CommitMs;
        }

        /// <summary>
        /// "bytes 1a2b3c4d, packets 4.1 ms (slowest 1.2), commit 2.0 ms": a short hash of everything the write sent (FNV-1a
        /// over the packets; two writes of the same bytes have the same one) and its times (WriteTimes).
        /// </summary>
        static string Measured(byte[] image, WriteTimes t)
        {
            uint h = 2166136261;
            for (int i = 0; i < image.Length; i++) { h ^= image[i]; h *= 16777619; }
            System.Globalization.CultureInfo inv = System.Globalization.CultureInfo.InvariantCulture;
            return "bytes " + h.ToString("x8", inv) + ", packets " + t.PacketsMs.ToString("0.0", inv) + " ms (slowest " + t.SlowestMs.ToString("0.0", inv) + "), commit " + t.CommitMs.ToString("0.0", inv) + " ms";
        }

        /// <summary>
        /// Writer thread. One state: programs → records → commit under the device lock. Both states: every packet
        /// of both controllers first, then the two commits back to back and one busy wait, so a situation switch
        /// (screen off, wake, start-up) starts on the keyboard and on the bar within ~20 ms of each other instead
        /// of a commit busy window apart. Identical images are skipped unless forced. Each commit's log line says what
        /// was written and how long the controller took (Measured).
        /// </summary>
        void WriteStates(HardwareState[] states, bool[] forces)
        {
            var packets = new List<byte[]>[DeviceCount];
            var images = new byte[DeviceCount][];
            var times = new WriteTimes[DeviceCount];
            for (int i = 0; i < DeviceCount; i++) times[i] = new WriteTimes();
            int n = 0, single = -1;
            for (int i = 0; i < DeviceCount; i++)
            {
                if (states[i] == null) continue;
                List<byte[]> p = BuildPackets(i, states[i]);
                if (p == null) continue;
                byte[] img = Concat(p);
                // the one byte comparison, RgbManagerForMsiLaptops.Core.Bytes (it was SsProtocol.SameBytes)
                // a commit keeps the controller's own brightness too: at another level than the last one's it is not the same state
                bool kept; lock (_queueLock) kept = _brightnessSent[i] == _brightnessKept[i];
                if (!forces[i] && Bytes.Same(img, _lastImage[i]) && kept) { lock (_devLock[i]) SendScaleWithWrite(i); Emit(DeviceNames[i] + ": state unchanged, commit skipped"); continue; }
                packets[i] = p; images[i] = img; n++; single = i;
            }
            if (n == 0) return;

            List<StatusChange> changes = null;
            var committed = new bool[DeviceCount];
            // IsWriting: the render loop holds its frames back for the length of the sequence instead of waiting for the lock
            if (packets[0] != null) _writingKlc = true;
            if (packets[1] != null) _writingAlc = true;
            try
            {
                if (n == 1)
                {
                    lock (_devLock[single])
                    {
                        // not connected: the state stays in _lastDesired and is re-applied after the next successful connect
                        bool ok = EnsureConnected(single, true, null, ref changes);
                        if (ok && SendBrightness(single, true)) Thread.Sleep(SsProtocol.InterPacketDelayMs);   // (just connected: the level first, which the commit keeps)
                        if (ok) ok = SendPackets(single, packets[single], times[single], ref changes);
                        if (ok) SendScaleWithWrite(single);
                        if (ok) ok = SendCommit(single, times[single], ref changes);
                        if (ok) { NoteCommitted(single, images[single], states[single]); Thread.Sleep(SsProtocol.CommitBusyMs); committed[single] = true; }
                    }
                }
                else
                {
                    // the only place both device locks are held at once, always in this order (KLC, then ALC)
                    lock (_devLock[0])
                    lock (_devLock[1])
                    {
                        var ok = new bool[DeviceCount];
                        for (int i = 0; i < DeviceCount; i++) ok[i] = EnsureConnected(i, true, null, ref changes);
                        for (int i = 0; i < DeviceCount; i++) if (ok[i] && SendBrightness(i, true)) Thread.Sleep(SsProtocol.InterPacketDelayMs);
                        for (int i = 0; i < DeviceCount; i++) if (ok[i]) ok[i] = SendPackets(i, packets[i], times[i], ref changes);
                        for (int i = 0; i < DeviceCount; i++) if (ok[i]) SendScaleWithWrite(i);
                        for (int i = 0; i < DeviceCount; i++) if (ok[i]) committed[i] = SendCommit(i, times[i], ref changes);
                        for (int i = 0; i < DeviceCount; i++) if (committed[i]) NoteCommitted(i, images[i], states[i]);
                        if (committed[0] || committed[1]) Thread.Sleep(SsProtocol.CommitBusyMs);
                    }
                }
            }
            finally { _writingKlc = false; _writingAlc = false; }
            LogStatus(changes);
            if (committed[0] && committed[1])
                Emit(DeviceNames[0] + " + " + DeviceNames[1] + ": committed together (" + packets[0].Count + " + " + packets[1].Count + " packets, v" + states[0].Version + " / v" + states[1].Version + ") - " +
                     DeviceNames[0] + ": " + Measured(images[0], times[0]) + "; " + DeviceNames[1] + ": " + Measured(images[1], times[1]));
            else
                for (int i = 0; i < DeviceCount; i++) if (committed[i]) Emit(DeviceNames[i] + ": committed " + packets[i].Count + " packets (v" + states[i].Version + ") - " + Measured(images[i], times[i]));
        }

        // device lock held: programs and record packets, 20 ms apart, and the pause before the commit; times: how long the controller took them (the pauses between them not counted)
        bool SendPackets(int device, List<byte[]> packets, WriteTimes times, ref List<StatusChange> changes)
        {
            IHidLink d = _dev[device];
            var watch = new System.Diagnostics.Stopwatch();
            for (int i = 0; i < packets.Count; i++)
            {
                watch.Restart();
                bool ok = d.SetFeature(packets[i]);
                double ms = watch.Elapsed.TotalMilliseconds;
                times.PacketsMs += ms;
                if (ms > times.SlowestMs) times.SlowestMs = ms;
                if (!ok)
                {
                    NoteWriteFailure(device, "packet " + (i + 1) + "/" + packets.Count + " (0x" + packets[i][1].ToString("X2") + ")", ref changes);
                    return false;
                }
                Thread.Sleep(i + 1 < packets.Count ? SsProtocol.InterPacketDelayMs : SsProtocol.CommitDelayMs);
            }
            return true;
        }

        // device lock held: the 09 commit (flash write); times: how long the controller took it
        bool SendCommit(int device, WriteTimes times, ref List<StatusChange> changes)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            bool ok = _dev[device].SetOutputReport(SsProtocol.Commit());
            times.CommitMs = watch.Elapsed.TotalMilliseconds;
            _frameStands[device] = false;   // the commit shows the table; the loop sends its frame again when it sees it (LastCommitTime)
            if (ok) return true;
            NoteWriteFailure(device, "commit (09)", ref changes);
            return false;
        }

        // device lock held, right after a successful commit
        void NoteCommitted(int device, byte[] image, HardwareState state)
        {
            lock (_stateLock) { _lastCommit[device] = DateTime.UtcNow; }
            // the slots this write filled: the exit state darkens every slot written in the session
            if (state != null && state.Programs != null)
                foreach (DeviceProgram p in state.Programs) if (p != null) NoteSlot(device, p.Slot);
            Interlocked.Increment(ref _writesCompleted);
            _lastImage[device] = image;
            lock (_queueLock)
            {
                _brightnessKept[device] = _brightnessSent[device];
                // a reconnect inside EnsureConnected re-queued this very state; it is written now, drop the duplicate
                if (_pending[device] == state) { _pending[device] = null; _forceNext[device] = false; }
                _reconnectSpent[device] = false;   // a write went through: the next failed one may ask for a reconnect again (NoteWriteFailure)
            }
        }

        // ------------------------------------------------------------------ dispose

        /// <summary>Stops the writer (join ≤ 1 s) and closes both devices. Pending states are dropped.</summary>
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _stop = true;
            try { _signal.Set(); } catch { }
            try { if (_writer != null && _writer.IsAlive && Thread.CurrentThread != _writer) _writer.Join(WriterJoinMs); } catch { }
            bool keyTaken;
            lock (_queueLock) { keyTaken = _lightKey != null && !_lightKeyTries.GivenUp; _lightKey = null; }
            for (int i = 0; i < DeviceCount; i++)
            {
                try
                {
                    lock (_devLock[i])
                    {
                        // the light key is the controller's again, as it was before the app
                        if (keyTaken && i == (int)PhysicalDevice.Klc && _dev[i].Connected) _dev[i].SetOutputReport(SsProtocol.TellKeys(false));
                        _dev[i].Close();
                    }
                }
                catch { }
            }
            lock (_stateLock) { for (int i = 0; i < DeviceCount; i++) _status[i] = DeviceStatus.Missing; }   // no status line after dispose
            lock (_queueLock) { Monitor.PulseAll(_queueLock); }
            try { _signal.Close(); } catch { }
            Emit("device hub disposed");
        }
    }
}
