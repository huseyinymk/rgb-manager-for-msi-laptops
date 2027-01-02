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
using System.Runtime.InteropServices;
using System.Threading;
using RgbManagerForMsiLaptops.Core;

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>What the devices should keep showing after the loop stops.</summary>
    public enum StopMode
    {
        /// <summary>
        /// User exit: a streamed zone gets an in-device approximation of its design so it keeps animating (as vendor
        /// lighting software does - SteelSeries GG on the reference machine).
        /// </summary>
        KeepRunning = 0,
        /// <summary>Windows shutdown / log-off: everything black until the app starts again (welcome animation).</summary>
        Dark = 1,
        /// <summary>Just stop (crash paths).</summary>
        None = 2,
        /// <summary>Windows shutdown / log-off with a chosen leave-behind (RenderLoop.SetLeaveBehind): the devices play it from power-on until the app is back.</summary>
        LeaveBehind = 3
    }

    /// <summary>
    /// The render thread: composites every zone at settings.Fps, streams frames to the devices of the zones that are
    /// streamed, describes what the devices should play by themselves (StillBuilder; their drivers compile it and the
    /// loop hands it over debounced) and publishes preview frames for the UI.
    ///
    /// Zones and devices: the loop is given its zones, each with the device that drives it (LightingZone). A device
    /// can drive several zones - e.g. the reference machine's light bar and lid logo share one controller and one
    /// memory -, and what a device gets always covers all of its zones: one frame with every LED of them, one state for
    /// its memory. A zone is streamed, played by its device, or off (ZoneMode); a device streams while any of its zones
    /// is streamed, and its other zones ride along in its frames with the picture the device itself would show.
    ///
    /// Designs: every zone has an APPLIED design (the profile) and optionally an EDIT design (the zone page's
    /// working copy). The devices are driven by the edit design while "live preview" is on, else by the applied
    /// one; the on-screen preview always shows the edit design when there is one. So a zone can be edited
    /// without touching the device (Save applies), or with the device following along.
    ///
    /// Threads:
    ///   * UI thread: Start / Stop / the Set… members (SetProfile, SetDesign, SetEditDesign, SetMasterBrightness,
    ///     SetLivePreview, SetPreviewEnabled, SetTestColor, SetTestDesigns, SetDeviceFrame…) / PlayTransition /
    ///     GetPreview / Stats and the other members that only read. None of them block on device I/O; the ones whose
    ///     summary says "any thread" may be called from another thread as well.
    ///   * The app's trigger evaluation (any thread: the window, the thread-pool timers, the power and network events):
    ///     SetActiveGroups / SetScreenOffMode / HoldHardwareWrites / ForceWakeRewrite / ForceNext / RestartGroups (a
    ///     page's test run too), and the end of a Windows session (BeginSessionEnd / CancelSessionEnd). Each
    ///     takes a lock (the configuration's; RestartGroups the compositors') and wakes the render thread - none waits for
    ///     it or for a device.
    ///   * KeyStroke comes from the window's key input (any thread); Reapply from the app's resume and rescan timers and,
    ///     after a run of MSI's LEDKeeper, from the LEDKeeper watch's settle timer (pool threads);
    /// Wake from a signal driver's event (the thread the driver raised it on).
    ///   * Render thread ("RenderLoop"): the frames - compositing, streaming, the hand-overs, the previews. ModeChanged,
    ///     InputWantedChanged, PreviewPublished and Note are raised on it, and Reapply's told is called on it;
    /// Fault on the thread that met the error.
    /// Configuration crosses threads through _cfg (lock); previews through per-zone triple buffers.
    /// Call SetProfile() before Start(): a device without a design is left alone so start-up never causes a
    /// needless memory write.
    ///
    /// The public members name the zones by zone id (the pages go by zone; the
    /// overloads by the enum of the three standard zones are gone). Inside, everything goes by zone
    /// and by device.
    /// </summary>
    public class RenderLoop : IDisposable
    {
        const long EditKeyFlag = 1L << 40;
        const long TestKeyFlag = 1L << 41;     // the design key of the test color (SetTestColor)
        const long SessionKeyFlag = 1L << 42;  // the design key of the black a session's end leaves (BeginSessionEnd)

        // (Windows alone has a timer that is coarse until a program asks for a finer one)
        [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);
        [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint ms);
        static void TimeBeginPeriod(uint ms) { if (OperatingSystem.IsWindows()) timeBeginPeriod(ms); }
        static void TimeEndPeriod(uint ms) { if (OperatingSystem.IsWindows()) timeEndPeriod(ms); }

        /// <summary>Debounced memory state of one device (render thread only, except Stop()).</summary>
        class Pending
        {
            public DeviceState Candidate;      // newest desired state, not yet handed to the device
            public double Since;               // clock seconds when Candidate last changed
            public double Settle;              // seconds the candidate must stay unchanged (the device's Timing.SettleSeconds)
            public DeviceState Sent;           // last state handed to the device
            public double SentAt;              // clock seconds of the last hand-over
            public bool Force;                 // send the next candidate immediately (start-up / ForceNext / a zone that starts streaming / ForceRewrite / a hand-over whose Queue threw)
            public bool ForceWrite;            // ...and make the device write it even when its image is unchanged (ForceRewrite)
        }

        /// <summary>
        /// One device as the loop drives it: its zones, its frame, its memory state and the watch on its stream.
        /// Render thread only, except Stop() and the counters other threads read (Interlocked / volatile).
        /// </summary>
        sealed class DeviceRun
        {
            public ILightingDevice Device;
            public string Key;                 // the device key recognition gave it (DeviceManager.KeyOf), read once: SetDeviceFrame and the stats go by it
            public string Label;               // the zones it drives, for log lines: "keyboard", "bar + logo"
            public int[] Zones;                // zone indices in the device's order (the order the zones were given)
            public int[] Offsets;              // the first LED of each zone in the device frame
            public DeviceFrame Frame;          // reused every frame: the LEDs of its zones, zone after zone
            public byte[] LastRgb;             // the colors of the last frame handed over (the dedup)
            public bool LastValid;
            public double LastSendTime;
            public DateTime LastSeenCommit = DateTime.MinValue;   // the device's LastCommit at the last streamed frame
            public volatile bool Streaming;    // at least one of its zones was streamed in the last frame (StreamCalmSeconds reads it)
            public volatile bool Stepped;      // stepped once while there and configured: whether it streams is known (StreamCalmSeconds)
            public bool Present = true;        // the frame's copy of Device.IsPresent: false = this laptop has no such device (so far)
            // what a re-apply (ReapplyAll) needs to leave a device alone that got its memory
            // written after the ask, and to keep the rule of TakePending. On the loop's own clock
            // (seconds, monotonic): they were wall-clock times, and a clock set back after a write made every write look
            // later than the ask - the re-apply after LEDKeeper or a wake-up left the device dark
            public double HandedAt = double.NegativeInfinity;    // the last hand-over the device has to write: forced, or another state than before
            public bool ReapplyDeferred;                         // a re-apply the stream held back: the table is forced once when the stream ends…
            public double DeferredReapply;                       // …unless the memory was written after this moment (the ask's)
            public DateTime CommitSeen = DateTime.MinValue;      // the device's LastCommit at the last look (NoteCommit)
            public double CommitAt = double.NegativeInfinity;    // …and when, on the loop's clock, that write was (never: -infinity)
            public double LookedAt = double.NegativeInfinity;    // the last look
            public readonly Pending Pending = new Pending();
            public readonly object PendingLock = new object();
            public long FramesSent, FramesSkipped, FramesFailed;  // Interlocked.Read from other threads
            public long CalmSince, SendStart;  // StreamTicks: since when every frame went out fast (0 = not calm) / of the hand-over in progress (0 = none)
            public long LastSendUtcTicks;      // DateTime.UtcNow.Ticks of the last frame handed over
            public double Slowest;             // the slowest hand-over since StreamCounters(reset) - a diagnostic, read without a lock
            public double GapMsMax, WriteMsMax; // the worst of the running stats second
            // ---- a picture by LED id (SetDeviceFrame), render thread only ----
            public DeviceFrame Override;       // this frame's copy: sent instead of the zones' picture, null = none
            public long OverrideVersion;       // …and the version it was set with
            public long OverrideSentVersion = -1;
            public DeviceFrame OverrideWas;    // the last one sent: when it ends, its LEDs get one black frame
            public int OverrideEndTries;       // how often that black frame did not go out (DeviceStep)
            public bool EndFrameDue;           // the last frame of a stream did not go out: tried again until it does (EndFrame)
            public readonly List<double> OverrideTimes = new List<double>();   // how long each of its frames took to hand over, ms (lock it; TakeDeviceFrameTimes)
            // ---- the end of a Windows session, render thread (Stop's at the exit) ----
            public DeviceState SessionLeave;   // the dark leave state it took while the session ended dark (WriteSessionLeave), null = none: Stop(StopMode.Dark) does not write it again
            public double Dim = 1;             // the part of the brightness its controller's color scale does now (DimByScale); written by the render thread, read by SetColorCorrection
            public double Level = 1;           // the brightness its controller has itself (IDimsItself), 1 = it dims nothing (ShareBrightness)
            public bool EndedDark;             // …a stream ended while that was 0: its black last frame stands on the LEDs, over the memory's picture (DeviceStep)
            public bool SessionDone;           // …it was made for this dark (handed, or its driver gave none): not asked again every frame
        }

        /// <summary>Triple-buffered preview of one zone: Write (loop), Ready (exchange), Display (UI).</summary>
        class PreviewSlot
        {
            public readonly object Lock = new object();
            public PreviewFrame Write, Ready, Display;
            public bool ReadyNew;
            public long FrameNo;
        }

        readonly AppSettings _settings;
        readonly Func<string, IEffect> _resolve;
        /// <summary>
        /// Per zone: the effect lookup of its compositors - _resolve with the effects the zone cannot show answered as
        /// unknown (Capabilities.ResolverFor: a layer "not supported on this device" is neither drawn nor sent).
        /// </summary>
        readonly Func<string, IEffect>[] _resolveOf;
        readonly LightingZone[] _zones;
        // the keyboard and the strips along its front edge: a layer both designs have plays
        // once for them (DeckScenes; null = no such zones). What its links were last worked out from, per zone: the key of
        // the design in use (UpdateDeck)
        readonly DeckScenes _deck;
        readonly long[] _deckKey;
        readonly int _zoneCount;
        readonly DeviceRun[] _devs;
        readonly int[] _devOfZone;
        readonly Dictionary<string, int> _zoneById = new Dictionary<string, int>(StringComparer.Ordinal);
        readonly int _kbZone;                                           // the first keyboard zone (Input, InputZone, LastFrameUtc), -1 = none
        readonly Compositor[] _comp;                                    // drives the devices
        readonly Compositor[] _editComp;                                // previews an edit design that does not drive the devices
        readonly Stopwatch _clock = Stopwatch.StartNew();

        // ---- configuration written by the UI thread, read by the render thread (guarded by _cfg) ----
        readonly object _cfg = new object();
        readonly DeviceDesign[] _designs;
        readonly DeviceDesign[] _edits;
        readonly long[] _designVersion;
        readonly long[] _editVersion;
        double _master = 1.0;
        bool _live = true;
        bool _previewEnabled = true;
        bool _reapplyRequested;     // Reapply(): every device gets its last state again, once (ReapplyAll, render thread)...
        double _reapplySince;       // ...unless its memory was written after this moment (the loop's clock; the newest ask's)...
        bool _reapplyUnderStream;   // ...a streamed device's memory now as well, under its stream (an ask's memoryReplaced)
        readonly List<Action<string>> _reapplyTold = new List<Action<string>>();   // ...and who is told what it did (Reapply's told)
        bool _brightnessAtOnce;     // SetMasterBrightness(…, true): a memory write the new brightness needs does not wait for the settle time
        bool _brightnessByKey;      // SetMasterBrightness(…, …, true): the lights are at it already, no layer leaves or arrives for it
        bool _immediateRequested;   // ForceNext(): the next memory states are written without the settle delay
        double _holdRequest = -1;   // HoldHardwareWrites(): seconds to hold every memory write (0 = release), -1 = no request
        bool _forceWakeRequested;   // ForceWakeRewrite(): the devices the display blanks get their memory written whatever the dedups say
        HashSet<string> _groups = new HashSet<string>();   // ids of the active triggers (they gate the layers inside them)
        long _groupsVersion;        // bumped by every SetActiveGroups: the compositors are rebuilt when it changes
        long _urgentGroupsVersion = -1;   // the groups version whose leaving layers go without their exit animations (Windows is shutting down)
        // the end of a Windows session (BeginSessionEnd)
        HashSet<string> _sessionTriggers; // the shutdown triggers that play for it, null = no session ends
        bool _sessionDark;                // …and their runs are over: every zone shows black until CancelSessionEnd or Stop
        long _sessionVersion;             // bumped when the lights go dark for it and when they come back
        readonly bool[] _editAnimate;     // a page asked for its next edit design to be animated like a real change (a trigger's test run); one shot
        readonly bool[] _fEditAnimate;
        bool _transitionsWaitForDevice = true;
        int _playZone = -1; string _playLayer; bool _playExit;   // PlayTransition(): carried out by the next frame
        bool _screenOffMode;        // a screen-off trigger is active: the devices with StandbyPrograms keep their colors with programs so they survive standby
        bool _fKeepAlive;           // the frame's copy
        readonly HashSet<string>[] _editExtra;   // triggers a zone page previews as active on top of the real ones (its selected layer's), or null
        readonly long[] _editExtraVersion;
        readonly HashSet<string>[] _fEditExtra;
        readonly long[] _fEditExtraVersion;
        readonly int[] _editTop;      // a zone page's layer focus: index of the topmost layer shown (-1 = the whole stack)
        readonly int[] _fEditTop;
        readonly ChannelGain[] _gain;   // color correction per zone
        readonly ChannelGain[] _fGain;
        readonly ChannelGain[] _fWhole;                                 // the frame's copy of the whole correction, the controller's part in it (Dimmer)
        readonly int[][] _ownColor;                                    // per zone: the one color its lights have by themselves (DevicePackages.FixedColor), null = any
        readonly int[] _dimmest;                                        // per zone: the lowest level that lights its LEDs (DevicePackages.Dimmest), 0 = not known
        readonly Dimmer[] _dimmer, _shownDimmer;                        // DimmerOf's
        readonly AutoResetEvent _wake = new AutoResetEvent(false);   // wakes the loop out of its idle pace at once
        readonly FramePacer _pacer = new FramePacer();               // the wait between two frames: exact whatever the system timer resolution is
        bool _published;                                             // a preview frame was published in this frame (PreviewPublished)

        // ---- key input (IInputEffect layers) ----
        // a bus per keyboard zone, in that zone's own LED indices (KeyStroke fills them all); there
        // was one bus, the first keyboard zone's, and every zone's compositors read it
        readonly InputState[] _inputOf;      // per zone: its key event bus, null for a zone that is no keyboard
        readonly int[] _keyZones;            // the keyboard zones (the ones with a bus), in zone order
        readonly InputState _firstInput;     // Input: the first keyboard zone's bus, or an idle one of no LEDs without a keyboard zone
        readonly HashSet<int> _unplacedHeld = new HashSet<int>();   // the keys no keyboard zone has that are down now, by usage (KeyStroke; lock it)
        volatile bool _inputWanted;

        // ---- cross-fade between applied designs of a streamed zone (CrossFades) ----
        readonly byte[][] _fadeFrom, _fadeBuf, _lastRender;   // null for a zone that does not cross-fade
        readonly bool[] _lastRenderValid;
        readonly double[] _fadeStart;

        // ---- render thread private state ----
        double _hwHoldUntil = -1;   // clock seconds until which memory writes are held (-1 = none); the blanked devices are forced when it ends
        long _fSessionVersion;      // the session version (_sessionVersion) the zones' black was made for
        readonly DeviceDesign[] _black;      // …per zone, the black it shows while the session ends dark (BlackDesign), null = none
        long _sessionWrittenVersion = -1;    // (Interlocked) the session version whose dark leave state every device has (SessionEndWritten)
        readonly double[] _dynAt;   // last IDynamicStatic re-evaluation per zone
        readonly DeviceDesign[] _driveDesign;
        readonly DeviceDesign[] _showDesign;
        readonly long[] _driveKey;
        readonly long[] _showKey;
        readonly long[] _editKey;    // design currently loaded into _editComp
        readonly long[] _compGroupsVer;   // trigger set version the driving compositor was last built with…
        readonly long[] _compExtraVer;    // …and the page-extra version
        readonly long[] _editGroupsVer;   // same for the edit compositor
        readonly long[] _editExtraVer;
        // ---- entrance / exit animations ----
        readonly bool[] _leaving;            // the zone's lights went off and its layers are playing their exits (LeaveGate)
        readonly double[] _leaveBrightness;  // …at the brightness the zone had before
        readonly bool[] _dark;               // …and the zone is dark now: its compositor is in its leave until the lights are back
        readonly int[] _compTop;             // layer focus the driving compositor was last built with
        readonly int[] _editCompTop;         // same for the edit compositor
        readonly Compositor[] _showComp;
        // render-thread scratch for Frame(), reused so the loop allocates nothing per frame
        readonly DeviceDesign[] _fDrive;
        readonly DeviceDesign[] _fShow;
        readonly long[] _fDriveKey;
        readonly long[] _fShowKey;
        readonly double[] _loopBrightness;   // the brightness a zone's colors get…
        readonly double[] _lit;              // …and the one it shows: the device may have a part of it itself (DeviceRun.Level)
        readonly bool[] _dirty;
        readonly string[] _mode;
        readonly byte[][] _scaled;
        // the picture of the SHOW compositor has a buffer of its own. It was rendered into _scaled - the very
        // buffer the device's frame is made from right afterwards: with Live Preview off and an unsaved edit, a
        // streamed zone showed the edit on the device as if Live Preview were on (proven by the
        // loop's self-test: applied red, edit green, the keyboard and the bar got green)
        readonly byte[][] _shown;
        readonly PreviewSlot[] _preview;
        readonly DeviceState[] _dueState;    // TickPending's scratch, per device
        readonly bool[] _dueForce;
        // Serialises Frame() with Stop()'s LeaveDevices(): the join in Stop() can time out while the render thread
        // is blocked inside a driver (a writer holds the device during a commit), and LeaveDevices reads the
        // render thread's private state. Uncontended in normal operation, so it costs nothing per frame.
        readonly object _frameLock = new object();
        long _stateVersion;

        Thread _thread;
        volatile bool _running;
        volatile RenderStats _stats = new RenderStats();
        volatile string _lastError;
        const int FaultNotesMax = 100;                               // Fault lines a session (a driver that fails in a new way every frame does not fill the log)
        readonly HashSet<string> _faults = new HashSet<string>(StringComparer.Ordinal);   // the kinds of error told so far (lock it)
        readonly string[] _effectError, _editEffectError;           // render thread: per zone, the last compositor error noted (NoteEffectErrors)
        string _deckError;                                           // …and the deck's
        long _framesHeld;                                            // frames (every device) held back while a device wrote its memory (IsBusy)
        long _loopLateMaxUs;                                         // the worst lateness of a frame's start (µs) since StreamCounters(true)

        // ---- stream watch: do the frames get through to the devices, and how fast? ----
        // The first seconds after a boot are restless: the frames sent then do not always show. At one boot
        // on the reference machine the start-up sweep was never seen - the keyboard came on red, the sweep's end - while
        // the app's log said that everything had gone well: it had no word about the frames themselves. Why is not known.
        // MSI's LEDKeeper (Mystic Light) runs at every sign-in there and was shown to write the keyboard
        // controller then: its files name the controller, a run left the lights dark about 20 s after the app had lit them,
        // and with Mystic Light removed they stayed lit - whether it also cost that sweep is not known; the app follows it
        // now (Settings › General, LedKeeperWatch). A frame normally takes a few milliseconds to hand over (1-3 ms on the
        // reference machine's controllers); the watch notes the ones that take long or fail, says so in the log (Note), and
        // tells the start-up clock for how long the streams have been calm.
        const double SlowWriteMs = 40;
        const double DisturbReportSeconds = 5.0;
        const int DisturbNotesMax = 40;                              // lines a session
        int _distSlow, _distFailed, _distNotes; double _distMaxMs, _distSince = -1;   // render thread: the report window that is open
        string _distMaxLabel;                                        // …and the device of its slowest frame

        /// <summary>Raised on the render thread, rarely: a line for the log (frames were slow to reach the controllers).</summary>
        public event Action<string> Note;

        // the built-in screen's brightness in whole percent (0..100; SystemLevels.ScreenBrightnessRounded; 5 %
        // steps at first), -1 = not known: read once a frame while a zone's design follows the screen
        // (DeviceDesign.FollowScreen) - the reading keeps a sampler thread alive -, the last reading otherwise (the
        // leave-behind at the exit takes it too). A count, not the value: a float of 0.3 is not the double 0.3 a main brightness of
        // 30 % is, and the two scaled a color apart
        volatile int _screenPercent = -1;

        /// <summary>The screen's brightness the zones that follow it take (0..1 to the whole percent), -1 = not known.</summary>
        double ScreenLevel { get { int s = _screenPercent; return s < 0 ? -1 : s / 100.0; } }

        /// <summary>
        /// Raised the first time the loop catches an error of a kind, with a line for the log: a member
        /// of a device's driver that threw (once per device and member - one that throws every frame writes one line, not
        /// sixty a second), an effect or the effect lookup in a zone's stack (once per message), the loop's own code. The
        /// same text becomes LastError. Raised on the thread that met the error - the render thread, Stop's, or one that
        /// asked a public member such as CapsOf -, at most FaultNotesMax times a session; the handler must return at once.
        /// Until then the guards kept only the last message (LastError), most of those around a driver's members nothing.
        /// </summary>
        public event Action<string> Fault;

        /// <summary>An error the loop caught: it is LastError, and the first of its kind (once) is raised as Fault. Any thread.</summary>
        void Report(string once, string text)
        {
            _lastError = text;
            Action<string> h = Fault;
            if (h == null) return;   // nobody listens yet (the constructor asks the drivers too): the first time someone does, it is told
            lock (_faults) { if (_faults.Count >= FaultNotesMax || !_faults.Add(once)) return; }
            try { h(text); } catch { }
        }

        /// <summary>A member of a device's driver threw: "keyboard: SendFrame: …" - the device goes by the zones it drives. Any thread.</summary>
        void DriverFault(DeviceRun run, string member, Exception ex)
        {
            string label = run != null ? run.Label : "a device";   // (the constructor asks before the device's run is made)
            Report(label + "|" + member, label + ": " + member + ": " + ex.Message);
        }

        /// <summary>The loop's own run of a device, null for one it does not drive (or before the constructor made the runs).</summary>
        DeviceRun RunOf(ILightingDevice dev)
        {
            DeviceRun[] devs = _devs;
            if (devs != null) foreach (DeviceRun r in devs) if (ReferenceEquals(r.Device, dev)) return r;
            return null;
        }

        /// <summary>
        /// For how many seconds every frame has reached the devices quickly - the smallest value of the streams;
        /// 0 while a frame is stuck, failed or none has gone out yet; a large number when nothing is streamed (there
        /// is nothing to disturb). 0 too while a device is there and has a design but the
        /// loop has not stepped it yet (Stepped): whether it streams is not known, and a bar + logo controller that had just
        /// come counted as calm until the loop's next frame looked at it - the start-up clock could start before its first
        /// frame and its first memory write. On the loop's own clock (StreamTicks). Any thread.
        /// </summary>
        public double StreamCalmSeconds()
        {
            long now = StreamTicks(), slow = (long)(SlowWriteMs / 1000.0 * Stopwatch.Frequency);
            double calm = double.MaxValue;
            for (int d = 0; d < _devs.Length; d++)
            {
                DeviceRun r = _devs[d];
                if (!r.Stepped)
                {
                    if (IsPresent(r) && HasDesign(r)) return 0;
                    continue;
                }
                if (!r.Streaming) continue;
                long started = Interlocked.Read(ref r.SendStart);
                if (started != 0 && now - started > slow) return 0;
                long since = Interlocked.Read(ref r.CalmSince);
                if (since == 0) return 0;
                calm = Math.Min(calm, (now - since) / (double)Stopwatch.Frequency);
            }
            return calm == double.MaxValue ? 1e9 : Math.Max(0, calm);
        }

        /// <summary>
        /// The stream watch's clock in Stopwatch ticks (CalmSince, SendStart,
        /// StreamCalmSeconds): the loop's own, Now - the real one, or the test harness's virtual clock when it gives one,
        /// so that the app's start-up wait can be run on it with fake devices (the watch read the real Stopwatch alone,
        /// and on a virtual clock no stream was ever calm). Never 0 - 0 is "not calm" / "no hand-over" there. Any thread.
        /// </summary>
        long StreamTicks() { return Math.Max(1, (long)(Now() * Stopwatch.Frequency)); }

        /// <summary>A zone of the device has a design to show: the applied one, an edit or a test design (what DeviceStep's "configured" is made of). Any thread.</summary>
        bool HasDesign(DeviceRun r)
        {
            lock (_cfg)
            {
                foreach (int k in r.Zones) if (_designs[k] != null || _edits[k] != null || _test[k] != null) return true;
            }
            return false;
        }

        /// <summary>
        /// "keyboard 412 sent / 0 failed / slowest 3 ms, bar + logo 410 / 0 / 2 ms, 27 held back by own table writes, the
        /// loop at most 4 ms late": the counters since the loop started, the slowest hand-overs and the loop's worst
        /// lateness since the last call that reset them. Any thread.
        /// </summary>
        public string StreamCounters(bool resetSlowest)
        {
            var sb = new System.Text.StringBuilder();
            for (int d = 0; d < _devs.Length; d++)
            {
                DeviceRun r = _devs[d];
                string slowest = r.Slowest.ToString("0", CultureInfo.InvariantCulture);
                if (d == 0) sb.Append(r.Label).Append(' ').Append(Interlocked.Read(ref r.FramesSent)).Append(" sent / ").Append(Interlocked.Read(ref r.FramesFailed)).Append(" failed / slowest ").Append(slowest).Append(" ms, ");
                else sb.Append(r.Label).Append(' ').Append(Interlocked.Read(ref r.FramesSent)).Append(" / ").Append(Interlocked.Read(ref r.FramesFailed)).Append(" / ").Append(slowest).Append(" ms, ");
            }
            sb.Append(Interlocked.Read(ref _framesHeld)).Append(" held back by own table writes");
            // how late the loop itself started a frame, at worst, since the last reset
            sb.Append(", the loop at most ").Append((Interlocked.Read(ref _loopLateMaxUs) / 1000.0).ToString("0", CultureInfo.InvariantCulture)).Append(" ms late");
            if (resetSlowest) { foreach (DeviceRun r in _devs) r.Slowest = 0; Interlocked.Exchange(ref _loopLateMaxUs, 0); }
            return sb.ToString();
        }

        /// <summary>Render thread, after every frame that was handed to a device.</summary>
        void NoteSend(DeviceRun run, double now, bool ok, double writeMs)
        {
            if (_distSince >= 0 && now - _distSince >= DisturbReportSeconds)
            {
                if (_distNotes < DisturbNotesMax)
                {
                    _distNotes++;
                    Action<string> h = Note;
                    if (h != null)
                        try
                        {
                            // a plain count: the line no longer guesses at a cause it cannot see.
                            // It names the device of the slowest frame: with two streamed controllers the reader could not tell
                            // which driver waited - and one frame that hangs holds every device's frames back as long.
                            // Two counts that do not overlap: the frames that got through after a
                            // wait, and every frame that failed in the window, at once or after a wait - "and 0 failed" read
                            // as the window's failures while it counted only the failures that had waited first.
                            // The longest wait comes after both counts: it may
                            // be a frame's that failed after its wait - which held every device's frames back as long too -,
                            // and right after "took over 40 ms to reach a controller" it read as a frame that had reached one,
                            // beside "0 frame(s)" as well
                            h("Slow frames: within " + DisturbReportSeconds.ToString("0", CultureInfo.InvariantCulture) + " s " + _distSlow + " frame(s) took over " + SlowWriteMs.ToString("0", CultureInfo.InvariantCulture) +
                              " ms to reach a controller and " + _distFailed + " frame(s) failed in that time, at once or after a wait (the longest wait " +
                              _distMaxMs.ToString("0", CultureInfo.InvariantCulture) + " ms, the " + _distMaxLabel + " controller's)");
                        }
                        catch { }
                }
                _distSince = -1; _distSlow = 0; _distFailed = 0; _distMaxMs = 0; _distMaxLabel = null;
            }
            if (writeMs > run.Slowest) run.Slowest = writeMs;
            bool slow = writeMs > SlowWriteMs;
            bool bad = !ok || slow;
            long t = bad ? 0 : StreamTicks();
            if (bad || Interlocked.Read(ref run.CalmSince) == 0) Interlocked.Exchange(ref run.CalmSince, t);
            // a window opens with a frame that waited: one that fails at once is a device that is not there - its driver's log
            // tells that; the watch is about the ones that wait. Once it is open, every frame
            // that fails counts in it, the ones that fail at once too
            if (slow && _distSince < 0) _distSince = now;
            if (_distSince >= 0)
            {
                if (!ok) _distFailed++;
                else if (slow) _distSlow++;
                if (slow && writeMs > _distMaxMs) { _distMaxMs = writeMs; _distMaxLabel = run.Label; }
            }
        }

        /// <summary>Raised on the render thread when a zone's mode changes: "software" / "hardware" / "off".</summary>
        public event Action<string, string> ModeChanged;

        /// <summary>Raised on the render thread when InputWanted changes (the window registers / drops RawInput).</summary>
        public event Action<bool> InputWantedChanged;

        /// <summary>
        /// Raised on the render thread after a frame that published at least one preview: the window repaints its
        /// live views in step with the loop. A UI timer did that once; Windows' timers tick every 15.6 or 31.2 ms
        /// whatever interval is asked for, so a 60 fps preview moved in an uneven 32-64 fps rhythm and a front that
        /// advances one LED per frame was drawn two LEDs at a time.
        /// </summary>
        public event Action PreviewPublished;

        /// <param name="zones">The zones to drive, each with its device; a device that drives several zones is listed with each of them (the same object).</param>
        public RenderLoop(IList<LightingZone> zones, AppSettings settings, Func<string, IEffect> resolve)
        {
            // no zone at all is a machine without a lighting controller the app knows: the loop then runs idle
            // (the setup page says so), nothing breaks
            if (zones == null) zones = new List<LightingZone>();
            _settings = settings ?? new AppSettings();
            _resolve = resolve;
            int z = zones.Count;
            _zoneCount = z;
            _zones = new LightingZone[z]; _devOfZone = new int[z];
            _comp = new Compositor[z]; _editComp = new Compositor[z]; _resolveOf = new Func<string, IEffect>[z];
            _designs = new DeviceDesign[z]; _edits = new DeviceDesign[z]; _designVersion = new long[z]; _editVersion = new long[z];
            _editAnimate = new bool[z]; _fEditAnimate = new bool[z];
            _editExtra = new HashSet<string>[z]; _editExtraVersion = new long[z]; _fEditExtra = new HashSet<string>[z]; _fEditExtraVersion = new long[z];
            _editTop = new int[z]; _fEditTop = new int[z];
            _gain = new ChannelGain[z]; _fGain = new ChannelGain[z]; _fWhole = new ChannelGain[z];
            _dimmest = new int[z]; _ownColor = new int[z][]; _dimmer = new Dimmer[z]; _shownDimmer = new Dimmer[z];
            _fadeFrom = new byte[z][]; _fadeBuf = new byte[z][]; _lastRender = new byte[z][];
            _lastRenderValid = new bool[z]; _fadeStart = new double[z];
            _dynAt = new double[z]; _driveDesign = new DeviceDesign[z]; _showDesign = new DeviceDesign[z];
            _driveKey = new long[z]; _showKey = new long[z]; _editKey = new long[z];
            _compGroupsVer = new long[z]; _compExtraVer = new long[z]; _editGroupsVer = new long[z]; _editExtraVer = new long[z];
            _leaving = new bool[z]; _leaveBrightness = new double[z]; _dark = new bool[z]; _compTop = new int[z]; _editCompTop = new int[z];
            _showComp = new Compositor[z];
            _fDrive = new DeviceDesign[z]; _fShow = new DeviceDesign[z]; _fDriveKey = new long[z]; _fShowKey = new long[z];
            _loopBrightness = new double[z]; _lit = new double[z]; _dirty = new bool[z]; _mode = new string[z];
            _scaled = new byte[z][]; _shown = new byte[z][];
            _preview = new PreviewSlot[z];
            _test = new DeviceDesign[z];
            _black = new DeviceDesign[z];
            _effectError = new string[z]; _editEffectError = new string[z];

            var devs = new List<DeviceRun>();
            int kb = -1;
            for (int k = 0; k < z; k++)
            {
                LightingZone lz = zones[k];
                if (lz == null || lz.Zone == null || lz.Device == null) throw new ArgumentException("zone " + k + " has no zone or no device", "zones");
                _zones[k] = lz;
                _zoneById[lz.Zone.Id] = k;
                int d = -1;
                for (int i = 0; i < devs.Count; i++) if (ReferenceEquals(devs[i].Device, lz.Device)) d = i;
                if (d < 0) { var run = new DeviceRun(); run.Device = lz.Device; devs.Add(run); d = devs.Count - 1; }
                _devOfZone[k] = d;
                if (kb < 0 && lz.Zone.Type == ZoneType.Keyboard) kb = k;

                LedPoint[] leds = lz.Zone.Leds;
                _resolveOf[k] = Capabilities.ResolverFor(lz.Zone, CapsOf(lz.Device), resolve);
                _comp[k] = new Compositor(lz.Zone, _resolveOf[k]);
                _scaled[k] = new byte[leds.Length * 3];
                _shown[k] = new byte[leds.Length * 3];
                _driveKey[k] = -1; _showKey[k] = -1; _editKey[k] = -1;
                _editTop[k] = -1; _fEditTop[k] = -1; _compTop[k] = -1; _editCompTop[k] = -1;
                _loopBrightness[k] = -1; _lit[k] = -1;
                _mode[k] = null;
                _gain[k] = ChannelGain.One; _fGain[k] = ChannelGain.One; _fWhole[k] = ChannelGain.One;
                _dimmest[k] = DevicePackages.Dimmest(zones[k].Zone);
                _ownColor[k] = DevicePackages.FixedColor(zones[k].Zone);
                _fadeStart[k] = -1;
                if (CrossFades(k)) { _fadeFrom[k] = new byte[leds.Length * 3]; _fadeBuf[k] = new byte[leds.Length * 3]; _lastRender[k] = new byte[leds.Length * 3]; }
                var ps = new PreviewSlot();
                ps.Write = NewFrame(leds); ps.Ready = NewFrame(leds); ps.Display = NewFrame(leds);
                _preview[k] = ps;
            }
            _kbZone = kb;

            // every device's frame carries the LEDs of its zones, zone after zone, in the order the zones were given
            _devs = devs.ToArray();
            for (int d = 0; d < _devs.Length; d++)
            {
                DeviceRun run = _devs[d];
                var zs = new List<int>();
                for (int k = 0; k < z; k++) if (_devOfZone[k] == d) zs.Add(k);
                run.Zones = zs.ToArray();
                run.Offsets = new int[zs.Count];
                var ids = new List<int>();
                var names = new List<string>();
                for (int i = 0; i < zs.Count; i++)
                {
                    run.Offsets[i] = ids.Count;
                    foreach (LedPoint lp in _zones[zs[i]].Zone.Leds) ids.Add(lp.Id);
                    names.Add(_zones[zs[i]].Zone.Id);
                }
                run.Label = string.Join(" + ", names.ToArray());
                run.Key = DeviceManager.KeyOf(run.Device);
                run.Frame = new DeviceFrame(ids.ToArray());
                run.LastRgb = new byte[run.Frame.Rgb.Length];
                run.Pending.Force = true;
            }
            _dueState = new DeviceState[_devs.Length];
            _dueForce = new bool[_devs.Length];

            // key input: every keyboard zone has a bus of its own - its LEDs and the keys its package places without a
            // LED (e.g. the reference keyboard's space bar) - and KeyStroke hands each key press to all of them, placed
            // by each zone's own layout. There was one bus, sized and filled for the first
            // keyboard zone, and every zone's compositors read it: a second keyboard zone (a second keyboard package,
            // an external keyboard another driver lights) had its ripples, glows and heatmaps light the first
            // keyboard's LED indices on its own keys (the wrong keys), and never move when it alone reacted to keys
            // (InputWanted asked the first keyboard's stacks only, so it did not turn the key listener on). The other
            // zones get no bus: an effect that reacts to keys is not drawn there (Capabilities: "needs the keys of a
            // keyboard"), so none reads one.
            _inputOf = new InputState[z];
            var keyZones = new List<int>();
            for (int k = 0; k < z; k++)
            {
                ZoneInfo zi = _zones[k].Zone;
                if (zi.Type != ZoneType.Keyboard) continue;
                KeyboardLayout layout = zi.Layout;
                // a zone keyboard's keys are held each by itself (InputState.ZoneKeyEvent)
                var bus = new InputState(zi.Leds.Length, layout != null ? layout.VirtualKeyCount : 0, layout != null && layout.SharesLeds ? layout.Keys.Count : 0);
                bus.Wake = Kick;   // a key press ends the idle pace of a reactive-only stack at once
                _inputOf[k] = bus;
                _comp[k].Input = bus;
                keyZones.Add(k);
            }
            _keyZones = keyZones.ToArray();
            _firstInput = kb >= 0 ? _inputOf[kb] : new InputState(0, 0);

            // the deck: the first keyboard and the strips whose packages put them along the
            // laptop's front edge. Its zones' compositors draw the layers both designs have from its one picture
            var zoneInfos = new List<ZoneInfo>(z);
            for (int k = 0; k < z; k++) zoneInfos.Add(_zones[k].Zone);
            _deck = DeckScenes.For(zoneInfos);
            _deckKey = new long[z];
            for (int k = 0; k < z; k++) { _deckKey[k] = long.MinValue; if (_deck != null && _deck.Has(_zones[k].Zone.Id)) _comp[k].Deck = _deck; }
        }

        static PreviewFrame NewFrame(LedPoint[] leds)
        {
            var f = new PreviewFrame();
            f.Rgb = new byte[leds.Length * 3];
            return f;
        }

        /// <summary>
        /// Every zone cross-fades between applied designs while it is streamed (its mode is "software"; a zone that plays
        /// from its device's memory switches as the device does). Only keyboard zones did, as once in every
        /// version - the light bar's stream came later and never did: a strip, a matrix or a single light switched
        /// hard. A zone without LEDs has nothing to fade.
        /// </summary>
        bool CrossFades(int k) { return _zones[k].Zone.Leds.Length > 0; }

        /// <summary>The index of the zone with this id, -1 when the loop has no such zone.</summary>
        int Z(string zoneId)
        {
            int k;
            return zoneId != null && _zoneById.TryGetValue(zoneId, out k) ? k : -1;
        }

        DeviceRun DevOf(int zone) { return _devs[_devOfZone[zone]]; }

        // ------------------------------------------------------------------ public API (UI thread)

        /// <summary>The compositor driving a zone (the window recorder of --ui-record and the self-test look into it), null when the loop has no such zone. Thread-safe.</summary>
        public Compositor GetCompositor(string zoneId) { int k = Z(zoneId); return k >= 0 ? _comp[k] : null; }

        /// <summary>The loop's zones in their order (the standard ones first); a copy.</summary>
        public List<ZoneInfo> Zones { get { var l = new List<ZoneInfo>(_zoneCount); for (int k = 0; k < _zoneCount; k++) l.Add(_zones[k].Zone); return l; } }

        /// <summary>The device driving a zone, or null.</summary>
        public ILightingDevice DeviceOf(string zoneId) { int k = Z(zoneId); return k >= 0 ? _zones[k].Device : null; }

        /// <summary>What the zone's device can do (None for an unknown zone). Fixed while the app runs. Any thread.</summary>
        public LightCaps CapsOf(string zoneId) { int k = Z(zoneId); return k >= 0 ? CapsOf(_zones[k].Device) : LightCaps.None; }

        /// <summary>
        /// The effect lookup the zone's compositors use: an effect the zone cannot show is unknown (null). The trigger
        /// engine and the device pages work out what a zone shows with it, so their timings match what is drawn.
        /// An unknown zone gets the plain lookup. Any thread.
        /// </summary>
        public Func<string, IEffect> ResolverOf(string zoneId) { int k = Z(zoneId); return k >= 0 ? _resolveOf[k] : _resolve; }

        /// <summary>
        /// The first keyboard zone's key event bus (its LED indices), an idle bus of no LEDs without a keyboard zone.
        /// Every keyboard zone has one now (InputOf) and the window hands its key presses to
        /// KeyStroke, which fills them all; this one stays for the self-tests, which press keys by LED index.
        /// </summary>
        public InputState Input { get { return _firstInput; } }

        /// <summary>The key event bus of a zone (its LED indices), null for a zone that is no keyboard or not the loop's. Any thread.</summary>
        public InputState InputOf(string zoneId) { int k = Z(zoneId); return k >= 0 ? _inputOf[k] : null; }

        /// <summary>
        /// The zone whose LEDs the Input's indices are: the first keyboard zone, whatever its id (a package may name its
        /// keyboard other than "keyboard"), or null without one.
        /// </summary>
        public ZoneInfo InputZone { get { return _kbZone >= 0 ? _zones[_kbZone].Zone : null; } }

        /// <summary>
        /// A key went down or up, by its HID usage code (the window's RawInput: which key, never which character).
        /// Every keyboard zone gets it on its own bus, placed by that zone's own layout: the key's LED there, or the
        /// place its package gives a key without a LED (e.g. the reference keyboard's space bar); a key the zone does
        /// not have is no event there and counts for its typing rate only - the presses per minute are the typing's,
        /// whichever keyboard has the key - and a typematic repeat that a zone with the key dropped is dropped by the
        /// others too, so every zone counts the same strokes; the repeats of a key no zone has are dropped too, by its
        /// usage (each counted as a press). With one keyboard zone this is exactly what the window
        /// did itself before. The window placed the presses by the first keyboard zone's layout
        /// only, on the one bus every zone read: a second keyboard zone got them in the first keyboard's LED indices
        /// (the wrong keys), or none when it alone reacted to keys. Any thread; nothing is allocated but a LED-less
        /// key's point.
        /// </summary>
        public void KeyStroke(int usage, bool down)
        {
            bool known = false, repeat = false;
            // the zones that have the key: its LED, or its place without a LED
            for (int i = 0; i < _keyZones.Length; i++)
            {
                int k = _keyZones[i];
                ZoneInfo zone = _zones[k].Zone;
                int key = KeyOfUsage(zone, usage), v = key < 0 ? PlaceOfUsage(zone, usage) : -1;
                if (key < 0 && v < 0) continue;
                known = true;
                bool recorded;
                if (key >= 0)
                {
                    // the key's LED - its zone's on a zone keyboard, where the key is held by itself - and the
                    // key's own place: a ripple starts at the key, not at its zone's middle
                    KeyboardLayout layout = zone.Layout;
                    int led = layout.LedIndexOfKey(key);
                    LedPoint p = layout.KeyPoint(key);
                    recorded = layout.SharesLeds ? _inputOf[k].ZoneKeyEvent(led, key, down, p.X, p.Y, layout.KeyHalfWidth(key))
                                                 : _inputOf[k].KeyEvent(led, -1, down, p.X, p.Y, layout.KeyHalfWidth(key));
                }
                else
                {
                    LedPoint p = zone.Layout.VirtualPoint(v);
                    recorded = _inputOf[k].KeyEvent(-1, v, down, p.X, p.Y, zone.Layout.VirtualHalfWidth(v));
                }
                if (!recorded) repeat = true;
            }
            // a key no keyboard zone has - no LED, no place: keys the packages leave out
            // (the Copilot key's F23), Alt+PrtSc, a scan code no usage stands for (-1, all of them one key here) - is held
            // here by its usage: Windows repeats a key held down about 30 times a second, and every repeat counted as a
            // press for the typing rate (a held Fn+volume key made dozens a minute). A key a zone has is held by its bus
            if (!known)
            {
                lock (_unplacedHeld)
                {
                    if (!down) _unplacedHeld.Remove(usage);
                    else if (!_unplacedHeld.Add(usage)) return;   // a typematic repeat: one press per physical stroke
                }
            }
            // the zones that do not have it: the typing rate only
            for (int i = 0; i < _keyZones.Length; i++)
            {
                int k = _keyZones[i];
                ZoneInfo zone = _zones[k].Zone;
                if (KeyOfUsage(zone, usage) >= 0 || PlaceOfUsage(zone, usage) >= 0) continue;
                if (known && down && repeat) continue;
                _inputOf[k].KeyEvent(-1, -1, down, 0f, 0f, 0f);
            }
        }

        /// <summary>
        /// The index of a key with a LED in a keyboard zone (into its layout's Keys) by its HID usage code, -1 when the zone
        /// has no LED for it. The key, not its LED: on a zone keyboard the two differ (KeyboardLayout.LedIndexOfKey).
        /// </summary>
        static int KeyOfUsage(ZoneInfo zone, int usage)
        {
            KeyboardLayout layout = zone.Layout;
            if (layout == null) return -1;
            int key = layout.KeyIndexOfUsage(usage), led = layout.LedIndexOfKey(key);
            return led >= 0 && led < zone.Leds.Length ? key : -1;
        }

        /// <summary>The index of a key the zone's package places without a LED (KeyboardLayout.VirtualKeys) by its HID usage code, or -1.</summary>
        static int PlaceOfUsage(ZoneInfo zone, int usage)
        {
            KeyboardLayout layout = zone.Layout;
            int v = layout != null ? layout.VirtualKeyOfUsage(usage) : -1;
            return v >= 0 && v < layout.VirtualKeyCount ? v : -1;
        }

        /// <summary>true while a keyboard design in use (applied or edited, on any keyboard zone) has a layer that reacts to key presses.</summary>
        public bool InputWanted { get { return _inputWanted; } }

        /// <summary>Sets the color correction of a zone (applied to what the device gets, never to the preview). Any thread.</summary>
        public void SetColorCorrection(string zoneId, ChannelGain gain)
        {
            int k = Z(zoneId);
            if (k < 0) return;
            lock (_cfg) _gain[k] = gain;
            IColorScaled dev = ScaledBy(k);
            if (dev != null)
            {
                ChannelGain scale = ScaleOf(DevOf(k), Volatile.Read(ref DevOf(k).Dim));
                try { dev.SetColorScale(scale.R, scale.G, scale.B); } catch (Exception ex) { DriverFault(DevOf(k), "SetColorScale", ex); }
            }
            Kick();
        }

        /// <summary>The scale of such a device's controller: the color correction it applies (MostGain) and the part of the brightness it does.</summary>
        ChannelGain ScaleOf(DeviceRun run, double dim)
        {
            ChannelGain most = MostGain(run.Zones[0]);
            return new ChannelGain(most.R * dim, most.G * dim, most.B * dim);
        }

        /// <summary>
        /// Render thread (Stop's at the exit): what each zone of the device shows (_lit) shared between the controller,
        /// where it dims itself (IDimsItself), and the zones' colors. It gets its brightest zone's brightness, the zone's colors stay
        /// whole, and a darker zone has the rest in its colors: the main brightness changes, and nothing else does. While
        /// it did not reach the controller (StaysAt) the colors are dimmed from the one it has to the one it should have.
        /// </summary>
        void ShareBrightness(DeviceRun run, double master)
        {
            double whole;
            run.Level = LevelOf(run, _lit, master, out whole);
            SetLevel(run, run.Level);
            IDimsItself dev = DimmedBy(run);
            double stays = -1;
            try { if (dev != null) stays = dev.StaysAt; } catch (Exception ex) { DriverFault(run, "StaysAt", ex); }
            if (stays >= 0) run.Level = stays;
            if (stays > 0) whole = stays;
            foreach (int k in run.Zones)
            {
                double b = Math.Min(1, _lit[k] / whole);
                if (b != _loopBrightness[k]) { _loopBrightness[k] = b; _dirty[k] = true; }
            }
        }

        /// <summary>
        /// The brightness the device's controller has itself for zones lit like this: its brightest zone's, but never below what
        /// lights its LEDs (LeastBrightness) while a zone is lit, full for a picture by LED id, and the main brightness while every
        /// zone is off - 0 with the lights. whole: what the zones' brightnesses are parts of. 1 and 1 where the loop does it all.
        /// </summary>
        double LevelOf(DeviceRun run, double[] lit, double master, out double whole)
        {
            whole = 1;
            IDimsItself dev = DimmedBy(run);
            if (dev == null) return 1;
            double brightest = 0, least = 0;
            foreach (int k in run.Zones) brightest = Math.Max(brightest, lit[k]);
            try { least = dev.LeastBrightness; } catch (Exception ex) { DriverFault(run, "LeastBrightness", ex); }
            if (brightest > 0) whole = brightest;
            double level = run.Override != null ? 1 : brightest > 0 ? brightest : master <= 0.005 ? 0 : master;
            return level > 0 ? Math.Max(level, least) : 0;
        }

        /// <summary>The device when its controller dims everything it shows itself (IDimsItself), else null: the loop does.</summary>
        IDimsItself DimmedBy(DeviceRun run)
        {
            var dev = run.Device as IDimsItself;
            if (dev == null) return null;
            try { return dev.DimsItself ? dev : null; }
            catch (Exception ex) { DriverFault(run, "DimsItself", ex); return null; }
        }

        void SetLevel(DeviceRun run, double level)
        {
            IDimsItself dev = DimmedBy(run);
            if (dev == null) return;
            try { dev.SetBrightness(level); } catch (Exception ex) { DriverFault(run, "SetBrightness", ex); }
        }

        /// <summary>The state is the one the device was handed last.</summary>
        bool Holds(DeviceRun run, DeviceState state)
        {
            DeviceState sent;
            lock (run.PendingLock) sent = run.Pending.Sent;
            return state != null && sent != null && SameState(run, state, sent);
        }

        /// <summary>
        /// Render thread: the part of the brightness the device's color scale can do, so that its memory need not be
        /// written - 0 when it cannot. A zone's effect that plays in the controller has its brightness in the memory's colors:
        /// a press of the light key came a settle time and a write later, on the keyboard after 0.5 s and on the bar after 0.9 s
        /// (the lights came back at the old level first). The scale is one for the whole controller: every lit zone
        /// must have changed alike since the memory was written, no zone may have gone on or off, and the scale only dims, down to
        /// the controller's least. Not while frames stand on the LEDs: they carry the brightness themselves. For a
        /// controller whose own brightness is not the app's to set: one that dims itself keeps the colors it has (ShareBrightness).
        /// </summary>
        double DimByScale(DeviceRun run, bool streaming)
        {
            DeviceState sent;
            lock (run.PendingLock) sent = run.Pending.Sent;
            if (streaming || sent == null || sent.Brightness == null) return 0;
            if (LastCommit(run).Ticks <= Interlocked.Read(ref run.LastSendUtcTicks)) return 0;
            IColorScaled dev = ScaledBy(run.Zones[0]);
            if (dev == null) return 0;
            double dim = 0;
            for (int i = 0; i < run.Zones.Length; i++)
            {
                double wanted = MemoryBrightness(run.Zones[i]), was = sent.Brightness[i];
                if (wanted <= 0 && was <= 0) continue;
                if (wanted <= 0 || was <= 0) return 0;
                double part = wanted / was;
                if (dim > 0 && Math.Abs(part - dim) > 0.002) return 0;
                if (dim <= 0) dim = part;
            }
            if (dim <= 0 || dim > 1.0005) return 0;
            dim = Math.Min(1, dim);
            ChannelGain scale = ScaleOf(run, dim);
            try { return dev.TakesColorScale(scale.R, scale.G, scale.B) ? dim : 0; }
            catch (Exception ex) { DriverFault(run, "TakesColorScale", ex); return 0; }
        }

        /// <summary>The brightness of a zone's picture in the device's memory: 0 for a zone that is off or streamed (static black there).</summary>
        double MemoryBrightness(int k) { return _mode[k] == "hardware" ? _loopBrightness[k] : 0; }

        /// <summary>Render thread: the device's controller dims by this part now (no memory write).</summary>
        void SetDim(DeviceRun run, double dim)
        {
            if (run.Dim == dim) return;
            Volatile.Write(ref run.Dim, dim);
            IColorScaled dev = ScaledBy(run.Zones[0]);
            if (dev == null) return;
            ChannelGain scale = ScaleOf(run, dim);
            try { dev.SetColorScale(scale.R, scale.G, scale.B); } catch (Exception ex) { DriverFault(run, "SetColorScale", ex); }
        }

        /// <summary>Before a hand-over: the scale the state is shown with. The state the device holds already goes out again at the scale it has now.</summary>
        void ScaleWith(DeviceRun run, DeviceState s)
        {
            if (ReferenceEquals(s, run.Pending.Sent)) s.Dim = run.Dim;
            s.ColorScale = ScaledBy(run.Zones[0]) != null ? ScaleOf(run, s.Dim) : (ChannelGain?)null;
        }

        /// <summary>The zone's device when its controller applies color corrections (IColorScaled), else null: the loop does.</summary>
        IColorScaled ScaledBy(int k)
        {
            DeviceRun run = DevOf(k);
            var dev = run.Device as IColorScaled;
            if (dev == null) return null;
            try { return dev.ScalesColors ? dev : null; }
            catch (Exception ex) { DriverFault(run, "ScalesColors", ex); return null; }
        }

        /// <summary>What such a controller is set to: the largest factor of each channel among the zones it drives.</summary>
        ChannelGain MostGain(int k)
        {
            double r = 0, g = 0, b = 0;
            lock (_cfg) foreach (int z in DevOf(k).Zones) { r = Math.Max(r, _gain[z].R); g = Math.Max(g, _gain[z].G); b = Math.Max(b, _gain[z].B); }
            return new ChannelGain(r, g, b);
        }

        /// <summary>The correction the loop applies to the zone's colors itself: the whole one, or what its controller leaves to do.</summary>
        ChannelGain GainHere(int k)
        {
            ChannelGain own = _gain[k];
            if (ScaledBy(k) == null) return own;
            ChannelGain most = MostGain(k);
            return new ChannelGain(own.R / most.R, own.G / most.G, own.B / most.B);
        }

        /// <summary>
        /// Wakes the render thread out of a slower pace than the full rate (its idle pace, a slow stack's) so a change reaches
        /// the devices without waiting for the next tick; at the full rate the change goes out with the next frame of the
        /// beat, a frame away at most (Run).
        /// </summary>
        void Kick() { _kicked = true; try { _wake.Set(); } catch { } }

        /// <summary>Latest health snapshot (replaced once per second).</summary>
        public RenderStats Stats { get { return _stats; } }

        /// <summary>
        /// UTC time of the last frame handed to the device of the first keyboard zone (without one, the first device),
        /// DateTime.MinValue before the first. Any thread.
        /// </summary>
        public DateTime LastFrameUtc
        {
            get
            {
                if (_devs.Length == 0) return DateTime.MinValue;   // a machine without a lighting controller
                DeviceRun r = _kbZone >= 0 ? DevOf(_kbZone) : _devs[0];
                long t = Interlocked.Read(ref r.LastSendUtcTicks);
                return t == 0 ? DateTime.MinValue : new DateTime(t, DateTimeKind.Utc);
            }
        }

        /// <summary>Last exception message of the loop (diagnostics), or null.</summary>
        public string LastError { get { return _lastError; } }

        public bool IsRunning { get { return _running; } }

        public void Start()
        {
            lock (_cfg)
            {
                if (_running) return;
                _running = true;
                _thread = new Thread(Run);
                _thread.Name = "RenderLoop";
                _thread.IsBackground = true;
                _thread.Priority = ThreadPriority.AboveNormal;
                _thread.Start();
            }
        }

        /// <summary>
        /// Stops the thread (joins up to 1 s) and leaves the devices in the state asked for (LeaveDevices - KeepRunning:
        /// the streamed zones as programs approximating their designs; Dark: black; LeaveBehind: what SetLeaveBehind
        /// prepared - black when nothing was; None: nothing more), KeepRunning and None with the memory states still
        /// debouncing. The test designs (a test color, a check, a bench test) and a picture by LED id are dropped first:
        /// they are nothing to leave behind. A frame that has not ended 1.5 s after the join leaves the devices as they are
        /// (said in the log): Stop returns.
        /// </summary>
        public void Stop(StopMode mode)
        {
            Thread t;
            lock (_cfg)
            {
                if (!_running) return;
                _running = false;
                t = _thread;
                _thread = null;
            }
            Kick();   // the thread may be in its idle wait (up to 250 ms): end it now, the join is then a frame at most
            if (t != null && t != Thread.CurrentThread)
            {
                try { t.Join(1000); } catch { }
            }
            // Under _frameLock even after the join: if the join timed out the thread is still inside Frame(), and
            // it leaves the loop as soon as that frame ends (_running is false), so this waits for that -
            // for StopFrameWaitMs at most: a frame that never ends (an effect caught in a loop, a driver call
            // that hangs) held the app's exit and Windows' shutdown on the UI thread for good, and nothing was written
            // anyway. Without the lock the devices' leave state is not written - said in the log - and the exit goes on
            bool taken = false;
            try
            {
                Monitor.TryEnter(_frameLock, StopFrameWaitMs, ref taken);
                if (taken) LeaveDevices(mode);
                else Report("leave|stuck", "the render thread did not end: the devices' leave state was not written");
            }
            catch (Exception ex) { Report("leave", "leave: " + ex.Message); }
            finally { if (taken) Monitor.Exit(_frameLock); }
        }

        const int StopFrameWaitMs = 1500;   // Stop: how long it waits for a frame still running after the join

        public void Dispose() { Stop(StopMode.None); _pacer.Dispose(); }

        /// <summary>Replaces every applied design (clones); pending edits are dropped. Main brightness is NOT changed.</summary>
        public void SetProfile(Profile p)
        {
            if (p == null) return;
            lock (_cfg)
            {
                for (int k = 0; k < _zoneCount; k++)
                {
                    DeviceDesign d = InItsColor(k, p.DesignFor(_zones[k].Zone));
                    _designs[k] = d != null ? d.Clone() : new DeviceDesign();
                    _designVersion[k]++;
                    _edits[k] = null;
                    _editVersion[k]++;
                }
            }
            Kick();
        }

        /// <summary>Applies one zone's design (stores a clone; the loop picks it up at the next frame). The zone's edit design is dropped.</summary>
        public void SetDesign(string zoneId, DeviceDesign d)
        {
            int k = Z(zoneId);
            if (k < 0) return;
            lock (_cfg)
            {
                _designs[k] = d != null ? InItsColor(k, d).Clone() : new DeviceDesign();
                _designVersion[k]++;
                _edits[k] = null;
                _editVersion[k]++;
            }
            Kick();
        }

        /// <summary>
        /// What a zone shows whose lights have one color of their own: that color, as bright as the design says - whatever layers a
        /// profile has for it, one of another laptop say. The profile keeps them. Another zone's design is given back as it is.
        /// </summary>
        DeviceDesign InItsColor(int k, DeviceDesign d)
        {
            if (_ownColor[k] == null || d == null) return d;
            DeviceDesign one = DeviceDesign.Single("static", new Dictionary<string, object> { { "color", EffectParams.ToHex(_ownColor[k]) } });
            one.Enabled = d.Enabled; one.Brightness = d.Brightness; one.FollowMaster = d.FollowMaster; one.FollowScreen = d.FollowScreen;
            return one;
        }

        /// <summary>Sets (clone) or clears (null) the edit design of a zone: shown on screen, sent to the device only while live preview is on.</summary>
        public void SetEditDesign(string zoneId, DeviceDesign d) { SetEditDesign(zoneId, d, null, -1, false); }

        /// <summary>
        /// Like SetEditDesign(zoneId, d), with extra triggers (their ids) treated as active for the on-screen copy - a
        /// zone page previews the layer it is editing (one inside an idle trigger, say) as if that trigger had fired,
        /// and with live preview shows it on the device too - and with a layer focus: topLayer is the index (flattened
        /// stack, bottom = 0) of the layer the page is editing, and the layers above it are left out of the on-screen
        /// copy - and, with live preview, of the device - so that layer is seen whatever covers it. -1 = the whole
        /// stack. (the form with extra triggers alone went with the enum of the three zones - it
        /// had no zone-id twin; its callers give -1.)
        /// </summary>
        public void SetEditDesign(string zoneId, DeviceDesign d, ICollection<string> extraGroups, int topLayer) { SetEditDesign(zoneId, d, extraGroups, topLayer, false); }

        /// <summary>
        /// Like SetEditDesign(zoneId, d, extraGroups, topLayer); animate = this push is shown like a real change: the
        /// layers that stop showing play their exits, the ones that arrive their entrances. Edits are never animated
        /// (a slider drag pushes a design per tick); a trigger's test run is - it exists to show how the trigger will look.
        /// </summary>
        public void SetEditDesign(string zoneId, DeviceDesign d, ICollection<string> extraGroups, int topLayer, bool animate)
        {
            int k = Z(zoneId);
            if (k < 0) return;
            lock (_cfg)
            {
                _edits[k] = d != null ? InItsColor(k, d).Clone() : null;
                _editVersion[k]++;
                _editExtra[k] = d != null && extraGroups != null && extraGroups.Count > 0 ? new HashSet<string>(extraGroups) : null;
                _editExtraVersion[k]++;
                _editTop[k] = d != null ? topLayer : -1;
                _editAnimate[k] = animate;
            }
            Kick();
        }

        /// <summary>
        /// A zone page plays the entrance (or the exit, after which the layer comes back) of one layer of the
        /// design on screen - and on the device when that design drives it. The request is carried out by the next
        /// frame, after the designs the page pushed before it are in the compositors (a page changes a transition
        /// and plays it in one go). Nothing happens when the layer does not show right now, has no such animation,
        /// or the zone is in Hardware mode. Any thread.
        /// </summary>
        public void PlayTransition(string zoneId, string layerId, bool exit)
        {
            int k = Z(zoneId);
            if (layerId == null || k < 0) return;
            lock (_cfg) { _playZone = k; _playLayer = layerId; _playExit = exit; }
            Kick();
        }

        /// <summary>
        /// true (default): entrance and exit animations wait while the zone's device is not connected - at boot
        /// the app can be there seconds before a controller, and a fade nobody can see has not begun. The UI tests run
        /// without any hardware and switch it off. Set only (the get half had no caller).
        /// </summary>
        public bool TransitionsWaitForDevice
        {
            set { lock (_cfg) _transitionsWaitForDevice = value; }
        }

        /// <summary>
        /// Tells the loop which triggers are active right now (their layer ids). The layers inside them take part,
        /// the layers of the other triggers drop out; the compositors keep the layer states, a layer that (re)enters
        /// starts from T = 0, and a streamed zone cross-fades (CrossFades). Any thread (the app's trigger evaluation runs
        /// on its timers too).
        /// </summary>
        public void SetActiveGroups(ICollection<string> ids) { SetActiveGroups(ids, false); }

        /// <summary>
        /// Like SetActiveGroups(ids); urgent = Windows is shutting down and grants a few seconds for everything: the layers
        /// that leave go without their exit animations (Compositor.SetDesign's skipExits), while the arriving layers still
        /// play their entrances and a streamed zone still cross-fades into the new picture (TransitionMs).
        /// It said the change "must show at once": the cross-fade has always played - the user keeps it, the
        /// few seconds are enough. While a Windows session ends (BeginSessionEnd) a set that holds none of its shutdown
        /// triggers turns the lights black instead (SessionEndDark). Any thread.
        /// </summary>
        public void SetActiveGroups(ICollection<string> ids, bool urgent)
        {
            lock (_cfg)
            {
                if (ids == null ? _groups.Count == 0 : _groups.SetEquals(ids)) return;
                _groups = ids != null ? new HashSet<string>(ids) : new HashSet<string>();
                _groupsVersion++;
                if (urgent) _urgentGroupsVersion = _groupsVersion;
                DarkenForSessionEnd();
            }
            Kick();
        }

        /// <summary>
        /// Windows is ending the session (the app: WM_QUERYENDSESSION), and the shutdown
        /// triggers that fired for it play: their layer ids. From now on a set of active triggers that holds none of them -
        /// their runs are over (SetActiveGroups) - does not bring the normal lighting back: the lights go black, with the
        /// transitions they would have played into another design (the layers that leave play their exits, a streamed zone
        /// cross-fades: TransitionMs), and stay black whatever sets, designs or brightness come after, until CancelSessionEnd
        /// or Stop (SessionEndDark). As soon as every zone of a device - of its write group, of every device of it - shows
        /// black, the device's memory gets its dark leave state at once (black tables, black programs in the slots its last
        /// states used: what Stop(StopMode.Dark) writes), and nothing else goes into a device's memory meanwhile: the next
        /// power-on starts dark even when Windows ends the app before it stops the loop, and a Stop(StopMode.Dark) that
        /// follows has nothing more to write (SessionEndWritten). The normal animation came back for a moment
        /// between the shutdown animation and the dark: the end of the run handed the normal design back
        /// to the loop, and the dark came only with Stop at WM_ENDSESSION, up to seconds later - the log had "Triggers: none"
        /// before "Shutdown (Dark)" at every shutdown. A set that holds none of them already turns the lights black at once;
        /// null or none changes nothing. Any thread.
        /// </summary>
        public void BeginSessionEnd(ICollection<string> shutdownTriggers)
        {
            lock (_cfg)
            {
                if (shutdownTriggers == null || shutdownTriggers.Count == 0) return;
                _sessionTriggers = new HashSet<string>(shutdownTriggers);
                DarkenForSessionEnd();
            }
            Kick();
        }

        /// <summary>
        /// Windows did not end the session after all (the app: WM_ENDSESSION with FALSE, or none
        /// came in time): the designs come back where the lights were black - with their entrances and the cross-fade, as
        /// after any change - and their memory states are written again at once (the devices hold the dark leave state).
        /// Shutdown triggers that still play end by their own run, and the normal lighting comes back after them as ever.
        /// Any thread.
        /// </summary>
        public void CancelSessionEnd()
        {
            lock (_cfg)
            {
                _sessionTriggers = null;
                if (!_sessionDark) return;
                _sessionDark = false;
                _sessionVersion++;
                _immediateRequested = true;
            }
            Kick();
        }

        /// <summary>true while the lights are black for the end of a Windows session: its shutdown triggers are over (BeginSessionEnd). Any thread.</summary>
        public bool SessionEndDark { get { lock (_cfg) return _sessionDark; } }

        /// <summary>
        /// true once the lights are black for the end of a Windows session in every zone of the
        /// devices that are there, and every one of them that keeps a memory was handed its dark leave state (BeginSessionEnd):
        /// the app's wait at WM_ENDSESSION has nothing more to wait for. Any thread.
        /// </summary>
        public bool SessionEndWritten
        {
            get { lock (_cfg) return _sessionDark && Interlocked.Read(ref _sessionWrittenVersion) == _sessionVersion; }
        }

        /// <summary>Under _cfg: a session ends and the active set holds none of its shutdown triggers any more - the lights go black (BeginSessionEnd).</summary>
        void DarkenForSessionEnd()
        {
            if (_sessionTriggers == null || _sessionDark) return;
            foreach (string id in _sessionTriggers) if (_groups.Contains(id)) return;
            _sessionDark = true;
            _sessionVersion++;
        }

        /// <summary>
        /// on = a screen-off trigger is active: a device with StandbyPrograms - whose LEDs only a running program keeps lit
        /// while the display is off - plays every zone it can from its memory, its static colors as hold programs (ZoneMode,
        /// Still); a device without that flag goes on as it was. Any thread.
        /// </summary>
        public void SetScreenOffMode(bool on)
        {
            lock (_cfg) { if (_screenOffMode == on) return; _screenOffMode = on; }
            Kick();
        }

        /// <summary>The layers inside these triggers start again from T = 0 (drive and edit stacks). Any thread.</summary>
        public void RestartGroups(IEnumerable<string> triggerIds) { RestartGroups(triggerIds, false); }

        /// <summary>Like RestartGroups(triggerIds); withEntrance = their entrance animations start again too (the start-up triggers, once the devices are there; a test run). Any thread.</summary>
        public void RestartGroups(IEnumerable<string> triggerIds, bool withEntrance)
        {
            if (triggerIds == null) return;
            foreach (string id in triggerIds)
                for (int k = 0; k < _zoneCount; k++)
                {
                    try
                    {
                        _comp[k].RestartGroup(id, withEntrance);
                        Compositor e = _editComp[k];
                        if (e != null) e.RestartGroup(id, withEntrance);
                    }
                    catch (Exception ex) { Report("restart", _zones[k].Zone.Id + ": restart: " + ex.Message); }
                }
            Kick();
        }

        StillDescription[] _leaveStills;   // under _cfg: what Stop(StopMode.LeaveBehind) writes, per device; null = none prepared
        double[] _leaveLevels;            // …and the brightness each controller has itself then (LevelOf), set with it

        /// <summary>
        /// What the devices should hold while the app is not running (Settings › "Lights before the app runs"):
        /// the profile's designs with the given triggers active, described like a "keep running" exit (in-device
        /// approximations allowed) with the current color correction and main brightness, for Stop(StopMode.LeaveBehind).
        /// Fresh compositors, nothing is written. Returns a line for the log ("keyboard 3 programs, bar + logo 1
        /// program, matrix nothing (it only takes frames)"). Any thread, before Stop. A device that
        /// only takes frames keeps nothing after the app (LeaveDevices passes it by): its zones are not described, and the
        /// line says so - it counted programs for it that were never written.
        /// </summary>
        public string SetLeaveBehind(Profile p, ICollection<string> activeGroups)
        {
            if (p == null) { lock (_cfg) _leaveStills = null; return null; }
            double master;
            var gain = new ChannelGain[_zoneCount];
            var whole = new ChannelGain[_zoneCount];
            lock (_cfg) { master = _master; for (int k = 0; k < _zoneCount; k++) { gain[k] = GainHere(k); whole[k] = _gain[k]; } }
            var zoneStill = new StillZone[_zoneCount];
            // the brightness a controller has itself stays behind beside its picture
            var lit = new double[_zoneCount]; var levels = new double[_devs.Length]; var wholes = new double[_devs.Length];
            for (int k = 0; k < _zoneCount; k++) lit[k] = Effective(p.DesignFor(_zones[k].Zone), master, ScreenLevel);
            for (int d = 0; d < _devs.Length; d++) levels[d] = LevelOf(_devs[d], lit, master, out wholes[d]);
            for (int k = 0; k < _zoneCount; k++)
            {
                if (!HasMemory(_devs[_devOfZone[k]])) continue;
                DeviceDesign d = InItsColor(k, p.DesignFor(_zones[k].Zone));
                var c = new Compositor(_zones[k].Zone, _resolveOf[k]);
                c.ActiveGroups = activeGroups;
                c.HardwareSimulation = true;
                if (d != null) c.SetDesign(d);
                double b = lit[k] / wholes[_devOfZone[k]];
                // a zone without light (off, brightness 0) is dark: static black, no programs
                zoneStill[k] = b > 0 ? StillBuilder.Build(c, new Dimmer(b, _dimmest[k], whole[k]), gain[k], true) : StillBuilder.Dark(_zones[k].Zone);
                string err = c.LastError;   // an effect that threw is left out of the picture: say so (NoteEffectErrors)
                if (err != null) Report(_zones[k].Zone.Id + "|" + err, _zones[k].Zone.Id + " (the lights before the app runs): " + err);
            }
            var stills = new StillDescription[_devs.Length];
            var log = new List<string>();
            for (int d = 0; d < _devs.Length; d++)
            {
                if (!HasMemory(_devs[d])) { log.Add(_devs[d].Label + " nothing (it only takes frames)"); continue; }
                var s = new StillDescription();
                int programs = 0;
                foreach (int k in _devs[d].Zones) { s.Zones.Add(zoneStill[k]); programs += zoneStill[k].Programs.Count; }
                stills[d] = s;
                log.Add(_devs[d].Label + " " + programs + (programs == 1 ? " program" : " programs"));
            }
            lock (_cfg) { _leaveStills = stills; _leaveLevels = levels; }
            return string.Join(", ", log.ToArray());
        }

        // no ActiveGroups / GetDesign / GetProfile here: the app keeps the profile, its designs and
        // the active triggers itself (AppContext), and nothing asked the loop for its copies

        public double MasterBrightness { get { lock (_cfg) return _master; } }

        public void SetMasterBrightness(double b) { SetMasterBrightness(b, false); }

        /// <summary>
        /// atOnce: the value someone set - a press of the light key, the sun, a slider let go -, not one on the way there: a
        /// memory write it needs (DimByScale says when it needs none) goes out without the settle time, every device's together.
        /// byKey: a press of the laptop's light key, which has changed the lights already (ILightKey): off, on or another
        /// level, they are there - the layers' exits and entrances would bring them back for a moment.
        /// </summary>
        public void SetMasterBrightness(double b, bool atOnce, bool byKey = false)
        {
            if (double.IsNaN(b)) b = 0;
            if (b < 0) b = 0; if (b > 1) b = 1;
            lock (_cfg) { _master = b; if (atOnce) _brightnessAtOnce = true; if (byKey) _brightnessByKey = true; }
            Kick();
        }

        /// <summary>true: edit designs drive the devices while editing; false: the devices keep the applied design until Save.</summary>
        public bool LivePreview { get { lock (_cfg) return _live; } }

        public void SetLivePreview(bool on) { lock (_cfg) _live = on; Kick(); }

        readonly DeviceDesign[] _test;   // under _cfg: a zone's test design - the test color's, a check's or a bench test's, a picture by LED id's black -, null = none
        DeviceFrame[] _devFrames;        // under _cfg: a picture by LED id per device (SetDeviceFrame), null = none
        long _devFrameVersion;           // under _cfg
        long _testVersion;               // under _cfg

        /// <summary>
        /// One color on every zone, streamed, until null is passed (Settings › Color correction: the zones
        /// are matched by eye while the sliders move). Streamed on purpose: a frame shows a changed correction at
        /// once and writes nothing to the device's memory, while a zone that plays from its memory would need a
        /// memory write for every try. It takes the zones over whatever Live Preview says, the pictures too; when it
        /// ends the applied designs come back the way a profile does. A zone of a device that
        /// takes no frames (LightCaps without Stream) keeps its design: there the color went into the device's memory -
        /// a write for every try, and the applied design written back afterwards. Any thread.
        /// </summary>
        public void SetTestColor(int[] rgb)
        {
            lock (_cfg)
            {
                for (int k = 0; k < _zoneCount; k++)
                {
                    if (OwnedByDeviceFrame(k)) continue;   // a picture by LED id keeps its zones until it ends
                    if (rgb == null || rgb.Length < 3 || !TakesFrames(k)) { _test[k] = null; continue; }
                    var prm = new Dictionary<string, object>(); prm["color"] = EffectParams.ToHex(rgb);
                    DeviceDesign d = DeviceDesign.Single("static", prm);
                    d.Mode = RenderMode.Software;
                    AppStore.NormalizeDesign(d);
                    _test[k] = d;
                }
                _testVersion++;
            }
            Kick();
        }

        /// <summary>
        /// Test designs for some zones - a device package's check (PackageCheck: its check LEDs green, the
        /// rest dark) -, by zone id: each given zone shows its design, streamed like the test color (SetTestColor):
        /// only volatile frames carry it, the pattern is never written into a device's memory (a zone that was playing
        /// from its memory gets the dark table any stream needs, and its design back afterwards) - so a zone of a device
        /// that takes no frames keeps its design (the pattern was written into its memory). The
        /// other zones go on as they are. null or an empty map ends it; a test color and a check replace each other.
        /// Any thread.
        /// </summary>
        public void SetTestDesigns(IDictionary<string, DeviceDesign> designs) { SetTestDesigns(designs, false); }

        /// <summary>
        /// The same, and with inMemory the designs keep their mode: a design in Hardware mode is written into
        /// the device's memory and played from there - the driver test bench's tests of the persistent table, of the
        /// in-device programs and of the key reaction (the bench asks the user first: they write the controller's
        /// memory). Ending it (null) brings the applied designs back, written into the memory again where they play from it.
        /// </summary>
        public void SetTestDesigns(IDictionary<string, DeviceDesign> designs, bool inMemory)
        {
            lock (_cfg)
            {
                for (int k = 0; k < _zoneCount; k++)
                {
                    if (OwnedByDeviceFrame(k)) continue;   // a picture by LED id keeps its zones until it ends
                    DeviceDesign d = null;
                    if (designs != null && designs.TryGetValue(_zones[k].Zone.Id, out d) && d != null)
                    {
                        if (!inMemory && !TakesFrames(k)) d = null;   // (frames only, and this device takes none)
                        else
                        {
                            d = d.Clone();   // (IgnoresMaster goes with it)
                            if (!inMemory) d.Mode = RenderMode.Software;
                            AppStore.NormalizeDesign(d);
                        }
                    }
                    _test[k] = d;
                }
                _testVersion++;
            }
            Kick();
        }

        /// <summary>
        /// A picture for one device by LED id - any id its driver takes, whether a zone of this laptop has it
        /// or not: the LED mapping tool lights the candidate ids one by one, the driver test bench sends its patterns.
        /// While it is set, the device's zones stream (each with a black test design: nothing of the memory shows
        /// through, the lights-off state included) and every frame of the device is this picture - volatile frames only,
        /// nothing of it is written into the device's memory. A new picture goes out with the next frame; the same one
        /// again after the device's keep-alive. null ends it: its LEDs get one black frame, then the zones show their
        /// designs again. false: no device with that key, or one that takes no frames - its zones
        /// would play their black test designs from its memory, a write, and the picture would never reach it. Any thread.
        /// </summary>
        public bool SetDeviceFrame(string deviceKey, int[] ledIds, byte[] rgb)
        {
            int d = -1;
            for (int i = 0; i < _devs.Length; i++) if (string.Equals(_devs[i].Key, deviceKey, StringComparison.Ordinal)) d = i;
            if (d < 0 || (CapsOf(_devs[d]) & LightCaps.Stream) == 0) return false;
            DeviceFrame frame = null;
            if (ledIds != null)
            {
                frame = new DeviceFrame((int[])ledIds.Clone());
                if (rgb != null) Buffer.BlockCopy(rgb, 0, frame.Rgb, 0, Math.Min(rgb.Length, frame.Rgb.Length));
            }
            lock (_cfg)
            {
                if (_devFrames == null) _devFrames = new DeviceFrame[_devs.Length];
                bool had = _devFrames[d] != null;
                _devFrames[d] = frame;
                _devFrameVersion++;
                // the zones stream while the device has a picture, and get their designs back when it ends
                if (frame != null && !had)
                    foreach (int k in _devs[d].Zones)
                    {
                        var prm = new Dictionary<string, object>(); prm["color"] = "#000000";
                        DeviceDesign black = DeviceDesign.Single("static", prm);
                        black.Mode = RenderMode.Software;
                        black.IgnoresMaster = true;
                        AppStore.NormalizeDesign(black);
                        _test[k] = black;
                    }
                else if (frame == null && had)
                    foreach (int k in _devs[d].Zones) _test[k] = null;
                _testVersion++;
            }
            Kick();
            return true;
        }

        /// <summary>Under _cfg: the zone's device shows a picture by LED id (SetDeviceFrame), which owns the zone's test design.</summary>
        bool OwnedByDeviceFrame(int k) { return _devFrames != null && _devFrames[_devOfZone[k]] != null; }

        /// <summary>The zone's device takes volatile frames (LightCaps.Stream): a test shown "in frames only" can show there.</summary>
        bool TakesFrames(int k) { return (CapsOf(_zones[k].Device) & LightCaps.Stream) != 0; }

        /// <summary>
        /// How long each picture by LED id (SetDeviceFrame) took to hand over to the device since the last call,
        /// in ms, in the order they went out; -1 for one the device did not take. Taken while the pictures are on: when
        /// they end (null) the times nobody took go. Any thread.
        /// </summary>
        public double[] TakeDeviceFrameTimes(string deviceKey)
        {
            foreach (DeviceRun r in _devs)
            {
                if (!string.Equals(r.Key, deviceKey, StringComparison.Ordinal)) continue;
                lock (r.OverrideTimes)
                {
                    double[] times = r.OverrideTimes.ToArray();
                    r.OverrideTimes.Clear();
                    return times;
                }
            }
            return new double[0];
        }

        /// <summary>true while SetTestColor shows a color or SetTestDesigns a check (on any zone).</summary>
        public bool TestColorActive
        {
            get
            {
                lock (_cfg)
                {
                    for (int k = 0; k < _zoneCount; k++) if (_test[k] != null) return true;
                    return false;
                }
            }
        }

        /// <summary>false while the window is hidden: preview copies (and hardware-mode preview renders) are skipped.</summary>
        public void SetPreviewEnabled(bool enabled)
        {
            bool changed;
            lock (_cfg) { changed = _previewEnabled != enabled; _previewEnabled = enabled; }
            if (changed) Kick();
        }

        /// <summary>
        /// UI thread. Returns the newest complete frame of a zone. The returned object stays valid (never written
        /// by the loop) until the next GetPreview() call for the same zone — do not cache it across calls.
        /// </summary>
        public PreviewFrame GetPreview(string zoneId)
        {
            int k = Z(zoneId);
            if (k < 0) return null;
            PreviewSlot ps = _preview[k];
            lock (ps.Lock)
            {
                if (ps.ReadyNew)
                {
                    PreviewFrame t = ps.Display; ps.Display = ps.Ready; ps.Ready = t;
                    ps.ReadyNew = false;
                }
                return ps.Display;
            }
        }

        /// <summary>
        /// Every device the loop drives gets its last state again, once, whatever the dedups say (ReapplyAll, carried out
        /// by the next frame - after a memory-write hold, if one runs). The app asks for it 2 s after
        /// a resume when "Re-apply lighting after sleep" is on, and when the user asks for a rescan (Settings' Rescan
        /// devices, the device strip's Retry): a controller that kept its connection but lost what it showed gets it
        /// back. And after each run of MSI's LEDKeeper when "Follow the LEDKeeper app" is on (LedKeeperWatch):
        /// a run left the reference machine's lights dark. Never on its own and never on a timer - once for each ask.
        /// It had no caller until then, and the switch only looked for the controllers again. sinceUtc:
        /// the moment the need began - the wake-up, the user's ask -: a device whose memory was written after it (the
        /// display's wake write, its driver's own write after a reconnect, a new state) has what it needs and is left
        /// out, so each device gets one write. Two asks before the frame takes them are one re-apply, from the newer
        /// moment. The moment is put on the loop's own clock here, at the ask - how long ago it was
        /// by the wall clock -, and every write after it is judged on that clock: a wall clock set back later (a time
        /// sync's step) no longer makes an old write look newer than the ask. told,
        /// when given, gets what the re-apply did, device by device (ReapplyAll's report), on the render thread from the
        /// frame that carries it out - its handler must return at once; null = nobody asks. Any thread.
        ///
        /// memoryReplaced: another program may have written the controllers' memory - a run of MSI's LEDKeeper
        /// that came with a sign-in or an unlock (RgbAppContext.LedKeeperResetsStreams decides); the user asks
        /// for a rescan when the lights are wrong -, and a device streamed over its memory gets that memory written now as
        /// well, under its stream, where it waited for the stream's end. Seen on the reference machine: LEDKeeper's
        /// resets came 4 s after the start-up animation, the app's re-apply sent the keyboard its next frame alone, and the
        /// keyboard showed none of the animation the app went on streaming to it without an error - a design that animates
        /// all the time never ends its stream, so the memory was never written; a start of the app, which writes the memory
        /// first, brings the stream back. The write blanks the stream for a moment (a blink: the commit renders the
        /// table), once for such an ask. After a wake-up and after LEDKeeper's other runs (false) the memory waits for the
        /// stream's end: once it was asked of every run of LEDKeeper, and its runs at other times (a USB drive plugged in or
        /// out) had left the streams as they were - the write blinked the lights at each one.
        /// </summary>
        public void Reapply(DateTime sinceUtc, bool memoryReplaced, Action<string> told)
        {
            double ago = (UtcNow() - AsUtc(sinceUtc)).TotalSeconds;
            double at = Now() - (ago > 0 ? ago : 0);
            lock (_cfg)
            {
                AskReapply(at, memoryReplaced);
                if (told != null) _reapplyTold.Add(told);
            }
            Kick();
        }

        // under _cfg: a re-apply from this moment on (the loop's clock; the newer of two asks: a device written in between
        // answered the older one only), under the streams where one of the asks says so
        void AskReapply(double since, bool underStream)
        {
            if (!_reapplyRequested || since > _reapplySince) _reapplySince = since;
            _reapplyRequested = true;
            if (underStream) _reapplyUnderStream = true;
        }

        /// <summary>The next memory state of every device is written as soon as it is compiled (no settle delay): a situation switch must reach the devices at once. Any thread.</summary>
        public void ForceNext() { lock (_cfg) _immediateRequested = true; Kick(); }

        /// <summary>
        /// Something the layers show changed at once (a signal driver's SignalEvent - the Fn lock toggled):
        /// render now instead of at the next paced frame (a stack that rarely changes is paced at a few frames a second).
        /// Any thread (the app calls it on the thread the signal driver raised its event on).
        /// </summary>
        public void Wake() { Kick(); }

        /// <summary>
        /// Holds every memory write for the given seconds (0 = release now). Used when the Screen off situation
        /// starts on a machine with a device the platform blanks shortly after the display goes off
        /// (DeviceTiming.BlankedWithDisplay): the new states of the devices are written together once that has
        /// happened, the blanked ones forced; the seconds are the drivers' (DeviceTiming.BlankedHoldSeconds, see AppContext).
        /// Any thread.
        /// </summary>
        public void HoldHardwareWrites(double seconds) { lock (_cfg) _holdRequest = seconds < 0 ? 0 : seconds; Kick(); }

        /// <summary>
        /// The start-up hold: while it is on, every STREAMED frame goes out black. The start-up triggers
        /// drive the first frames, but their clocks only start once the devices are there and their first states
        /// are written (AppContext.BeginStartup) - about half a second during which the layers were already running.
        /// The frame that went out between the end of that write and the restart showed them half a second in: a
        /// welcome sweep flashed at the W column and then began again from the left edge. Now the streamed zones stay
        /// dark until the restart, and the first picture anyone sees is the one at T = 0. Let go by AppContext.ArmStartup;
        /// the loop lets go by itself after StartupHoldCapSeconds (or the cap its caller gives), so nothing can keep the
        /// lights dark. Any thread.
        /// </summary>
        public void SetStartupHold(bool on) { SetStartupHold(on, StartupHoldCapSeconds); }

        /// <summary>
        /// The start-up hold with the caller's cap: the loop lets go by itself capSeconds after
        /// the first held frame (none above 0, or one that is not a number: StartupHoldCapSeconds). The app gives its own
        /// longest start-up wait (RgbAppContext.StartupHoldSeconds): the loop's 25 s were shorter than it (about 34.5 s), and
        /// at a late controller with restless streams the start-up layers showed from half-way through until the app's
        /// clock started them again from T = 0. Any thread.
        /// </summary>
        public void SetStartupHold(bool on, double capSeconds)
        {
            lock (_cfg)
            {
                _startupHold = on; _startupHoldSince = -1;
                _startupHoldCap = capSeconds > 0 && capSeconds < double.PositiveInfinity ? capSeconds : StartupHoldCapSeconds;
            }
            Kick();
        }
        bool _startupHold;             // under _cfg
        double _startupHoldCap = StartupHoldCapSeconds;   // under _cfg: seconds after the first held frame at which the loop lets go by itself
        double _startupHoldSince = -1; // loop clock at the first held frame (render thread)
        const double StartupHoldCapSeconds = 25.0;

        /// <summary>Render thread: true while streamed frames must stay black (see SetStartupHold).</summary>
        bool StartupHeld(double now)
        {
            bool held; double cap;
            lock (_cfg) { held = _startupHold; cap = _startupHoldCap; }
            if (!held) return false;
            if (_startupHoldSince < 0) _startupHoldSince = now;
            if (now - _startupHoldSince <= cap) return true;
            lock (_cfg) _startupHold = false;
            return false;
        }

        /// <summary>
        /// The display is back: releases a hold and rewrites the memory of the devices the display blanked
        /// (DeviceTiming.BlankedWithDisplay - e.g. the reference machine's keyboard) at once, even when it equals what
        /// was written last: a commit lights them again after the platform blanked them (wake from Screen off). Any thread.
        /// </summary>
        public void ForceWakeRewrite() { lock (_cfg) { _holdRequest = 0; _forceWakeRequested = true; } Kick(); }

        // ------------------------------------------------------------------ render thread

        double Now() { Func<double> c = TestClock; return c != null ? c() : _clock.ElapsedTicks / (double)Stopwatch.Frequency; }

        // ---- test harness hooks (tools/golden-trace): virtual time, one frame at a time, no thread ----
        // The golden traces (tests\golden) hold what this loop hands to the devices in fixed scenarios, byte for byte,
        // and every build is compared with them: a lock against changes nobody meant. They began as an earlier version's output and
        // were recorded again where a change was meant - the commit that did says what changed.
        // That needs a loop that runs on a virtual clock: these hooks are only set by the
        // harness; the app never touches them and they change nothing while they are null.

        /// <summary>Test harness only: the loop's clock in seconds (null = the real one).</summary>
        public Func<double> TestClock;

        /// <summary>Test harness only: the wall clock ("now", UTC) the devices' commit times and a re-apply's moment are read against, to put them on the loop's clock (null = the real one).</summary>
        public Func<DateTime> TestUtcNow;

        volatile bool _kicked;

        /// <summary>Test harness only: a change asked for a frame at once (the real thread wakes up); cleared by TestStep.</summary>
        public bool TestKicked { get { return _kicked; } }

        /// <summary>Test harness only: one pass of the render thread at virtual time now; returns the seconds until the next pass.</summary>
        public double TestStep(double now)
        {
            _kicked = false;
            lock (_frameLock) Frame(now);
            _published = false;
            return PeriodAfterFrame();
        }

        /// <summary>Test harness only: what Stop(mode) does once the thread has ended - for a loop that never had one.</summary>
        public void TestLeave(StopMode mode) { lock (_frameLock) LeaveDevices(mode); }

        const double IdlePeriod = 0.25;   // loop pace while nothing is streamed and no window shows a preview
        const double InputIdleSeconds = 6.0;   // a reactive-only stack has finished its afterglow this long after the last key event…
        const double InputIdleFps = 10;        // …and is then rendered at this rate until the next key event wakes the loop

        void Run()
        {
            bool periodSet = false;
            try
            {
                double next = Now();
                double statStart = next;
                int frames = 0;
                double work = 0;
                double planned = -1;   // when this frame was meant to start (-1 = no plan: the first frame, a wake)
                while (_running)
                {
                    double t0 = Now();
                    // the loop's own lateness: a frame that starts well after its planned time is a
                    // pause of the render thread (a starved machine at logon), not a slow controller - the start-up
                    // streams line tells the two apart
                    if (planned >= 0)
                    {
                        long lateUs = (long)((t0 - planned) * 1e6);
                        if (lateUs > Interlocked.Read(ref _loopLateMaxUs)) Interlocked.Exchange(ref _loopLateMaxUs, lateUs);
                    }

                    try { lock (_frameLock) Frame(t0); }
                    catch (Exception ex) { Report("frame", "frame: " + ex.Message); }

                    // the rest of the pass has a guard of its own. It sat in the try around the whole
                    // loop, and one exception here ended the render thread for good while IsRunning stayed true - every
                    // stream and preview stopped for the session (an effect's BurstFps that threw, asked by PeriodAfterFrame)
                    try
                    {
                        if (_published)
                        {
                            _published = false;
                            Action ph = PreviewPublished;
                            if (ph != null) { try { ph(); } catch (Exception ex) { Report("preview", "preview handler: " + ex.Message); } }
                        }

                        double period = PeriodAfterFrame();
                        // the 1 ms system timer is only needed where the high-resolution timer does not exist (FramePacer),
                        // and only worth its power cost while frames go out at a real rate
                        bool wantFine = period < 0.1 && !_pacer.HighResolution;
                        if (wantFine != periodSet)
                        {
                            try { if (wantFine) TimeBeginPeriod(1); else TimeEndPeriod(1); periodSet = wantFine; } catch { }
                        }

                        double t1 = Now();
                        frames++;
                        work += t1 - t0;
                        if (t1 - statStart >= 1.0)
                        {
                            PublishStats(frames / (t1 - statStart), frames > 0 ? work / frames * 1000.0 : 0);
                            frames = 0; work = 0; statStart = t1;
                        }

                        next += period;
                        double remain = next - Now();
                        planned = next;
                        if (remain <= 0)
                        {
                            next = Now();          // we are late: resynchronise instead of catching up
                            planned = -1;          // (the lateness of the work itself is not a pause of the loop)
                            Thread.Sleep(0);
                        }
                        // a change (a design, the brightness, ForceNext, a key stroke…) sets the event and ends the wait early
                        else if (_pacer.Wait(remain, _wake))
                        {
                            // Woken at a slower pace than the full rate (a still or slow stack, a key
                            // reaction resting at its idle pace, nothing streamed): the change is drawn now, and the frames go
                            // on from here. At the full rate the next frame of the beat is at most a frame away: the change
                            // waits for it, and the beat stays. Every key stroke (InputState.Wake) and every edit of a dragged
                            // slider moved the beat to its own moment and drew a frame at once; the device took that frame
                            // too soon after the one before (TooSoon) and kept it back, and the next went out a whole period
                            // after the wake - gaps of 17-31 ms on the keyboard while typing over Rainbow wave, 50 frames a
                            // second at 60 (measured)
                            if (period > 1.0 / FullFps() * 1.001) { next = Now(); planned = -1; }
                            else { double left = next - Now(); if (left > 0) _pacer.Wait(left, null); }
                        }
                    }
                    catch (Exception ex)
                    {
                        Report("pass", "render thread: " + ex.Message);
                        Thread.Sleep(16);                            // a frame's time, not a busy spin while the fault lasts
                        next = Now(); planned = -1;
                    }
                }
            }
            catch (Exception ex) { Report("thread", "render thread ended: " + ex.Message); }
            finally
            {
                if (periodSet) { try { TimeEndPeriod(1); } catch { } }
            }
        }

        /// <summary>
        /// Seconds until the next frame, decided from what the frame just rendered actually needs: the configured
        /// rate while a zone is streamed (lowered to the layers' IFrameRateHint when every animated layer has one),
        /// the preview rate while only a window watches the zones, and a quarter second when neither is the case
        /// (hardware designs in the tray) — the settle timers and the dynamic refresh work at that pace.
        /// </summary>
        double PeriodAfterFrame()
        {
            int fps = FullFps();
            bool preview; lock (_cfg) preview = _previewEnabled;
            // a stack that only moves on key presses idles once the keys have been quiet (InputState.Wake = Kick
            // ends the wait the moment a key goes down, so the first ripple is not late) - each keyboard zone by its
            // own bus (there was one bus, and a streamed stack idled so on the first keyboard
            // zone only; the preview idled any zone by that bus)
            double want = 0;
            for (int k = 0; k < _zoneCount; k++)
            {
                if (_mode[k] != "software") continue;
                double h = _comp[k].MaxFpsHint;
                if (h > InputIdleFps && KeysQuiet(k) && _comp[k].InputDrivenOnly) h = InputIdleFps;
                if (h > want) want = h;
            }
            for (int k = 0; k < _zoneCount; k++) if (_fadeStart[k] >= 0) want = double.PositiveInfinity;
            if (preview)
            {
                int pfps = _settings.PreviewFps; if (pfps < AppSettings.PreviewFpsMin) pfps = AppSettings.PreviewFpsMin; if (pfps > AppSettings.PreviewFpsMax) pfps = AppSettings.PreviewFpsMax;
                for (int k = 0; k < _zoneCount; k++)
                {
                    Compositor sc = _showComp[k];
                    if (sc == null || !DevOf(k).Present) continue;   // nobody watches the zones of a device this laptop does not have
                    double h = sc.MaxFpsHint;
                    if (h > pfps) h = pfps;
                    if (h > InputIdleFps && KeysQuiet(k) && sc.InputDrivenOnly) h = InputIdleFps;
                    if (h > want) want = h;
                }
            }
            for (int d = 0; d < _devs.Length; d++)
                if ((_devs[d].EndFrameDue || _devs[d].OverrideEndTries > 0) && _devs[d].Present && Connected(_devs[d])) want = double.PositiveInfinity;   // a picture that has not reached its LEDs: not left to the idle pace
            if (want <= 0) return IdlePeriod;
            double f = Math.Min(fps, want);
            if (f < 1) f = 1;
            return 1.0 / f;
        }

        /// <summary>The configured frame rate within its bounds (AppSettings.FpsMin..FpsMax): the loop's full rate.</summary>
        int FullFps()
        {
            int fps = _settings.Fps;
            if (fps < AppSettings.FpsMin) fps = AppSettings.FpsMin; if (fps > AppSettings.FpsMax) fps = AppSettings.FpsMax;
            return fps;
        }

        /// <summary>
        /// The zone's keys have been quiet for InputIdleSeconds (its own bus); false for a zone that is no keyboard -
        /// no stack there moves on key presses (an effect that reacts to keys is not drawn on it).
        /// </summary>
        bool KeysQuiet(int k)
        {
            InputState bus = _inputOf[k];
            return bus != null && bus.SecondsSinceLastEvent > InputIdleSeconds;
        }

        void PublishStats(double fps, double frameMs)
        {
            var s = new RenderStats();
            s.Fps = fps;
            s.FrameMs = frameMs;
            s.FramesHeld = _framesHeld;
            // every device, whatever it is
            var devs = new DeviceStats[_devs.Length];
            for (int d = 0; d < _devs.Length; d++)
            {
                DeviceRun r = _devs[d];
                var ds = new DeviceStats();
                ds.Label = r.Label ?? "";
                ds.ZoneIds = new string[r.Zones.Length]; ds.Modes = new string[r.Zones.Length];
                for (int i = 0; i < r.Zones.Length; i++) { ds.ZoneIds[i] = _zones[r.Zones[i]].Zone.Id; ds.Modes[i] = _mode[r.Zones[i]] ?? "off"; }
                ds.Streaming = r.Streaming;
                ds.FramesSent = Interlocked.Read(ref r.FramesSent); ds.FramesSkipped = Interlocked.Read(ref r.FramesSkipped); ds.FramesFailed = Interlocked.Read(ref r.FramesFailed);
                ds.GapMs = r.GapMsMax; ds.WriteMs = r.WriteMsMax;
                devs[d] = ds;
            }
            s.Devices = devs;
            foreach (DeviceRun r in _devs) { r.GapMsMax = 0; r.WriteMsMax = 0; }
            _stats = s;
        }

        void Frame(double now)
        {
            double master, holdReq, reapplySince; bool preview, reapply, reapplyUnder, live, immediate, atOnce, byKey, forceWake, screenOff;
            Action<string>[] reapplyTold = null;   // who is told what this frame's re-apply did (only when one was asked with a handler)
            DeviceDesign[] drive = _fDrive, show = _fShow;
            long[] driveKey = _fDriveKey, showKey = _fShowKey;
            long groupsVer, urgentVer, sessionVer; HashSet<string> groups;
            bool waitForDevice, playExit, sessionDark; int playZone; string playLayer;
            lock (_cfg)
            {
                master = _master; preview = _previewEnabled; live = _live;
                groupsVer = _groupsVersion; groups = _groups; screenOff = _screenOffMode;
                urgentVer = _urgentGroupsVersion; waitForDevice = _transitionsWaitForDevice;
                sessionDark = _sessionDark; sessionVer = _sessionVersion;
                playZone = _playZone; playLayer = _playLayer; playExit = _playExit; _playZone = -1; _playLayer = null;
                reapply = _reapplyRequested; reapplySince = _reapplySince; reapplyUnder = _reapplyUnderStream; _reapplyRequested = false; _reapplyUnderStream = false;
                if (reapply && _reapplyTold.Count > 0) { reapplyTold = _reapplyTold.ToArray(); _reapplyTold.Clear(); }
                immediate = _immediateRequested; _immediateRequested = false;
                atOnce = _brightnessAtOnce; _brightnessAtOnce = false; byKey = _brightnessByKey; _brightnessByKey = false;
                holdReq = _holdRequest; _holdRequest = -1;
                forceWake = _forceWakeRequested; _forceWakeRequested = false;
                // (a picture by LED id is nothing to show while a session ends dark either: its LEDs get their black frame)
                if (_devFrames != null)
                    for (int d = 0; d < _devs.Length; d++) { _devs[d].Override = sessionDark ? null : _devFrames[d]; _devs[d].OverrideVersion = _devFrameVersion; }
                for (int k = 0; k < _zoneCount; k++)
                {
                    DeviceDesign applied = _designs[k], edit = _edits[k];
                    bool useEdit = live && edit != null;
                    drive[k] = useEdit ? edit : applied;
                    driveKey[k] = useEdit ? (EditKeyFlag | _editVersion[k]) : _designVersion[k];
                    show[k] = edit != null ? edit : applied;
                    showKey[k] = edit != null ? (EditKeyFlag | _editVersion[k]) : _designVersion[k];
                    _fEditExtra[k] = edit != null ? _editExtra[k] : null;
                    _fEditExtraVersion[k] = edit != null ? _editExtraVersion[k] : 0;
                    _fEditTop[k] = edit != null ? _editTop[k] : -1;
                    _fEditAnimate[k] = edit != null && _editAnimate[k];
                    _editAnimate[k] = false;
                    if (_test[k] != null)
                    {
                        // the test color (SetTestColor) takes the zone over - the device and the pictures, edits or not
                        drive[k] = _test[k]; driveKey[k] = TestKeyFlag | _testVersion;
                        show[k] = _test[k]; showKey[k] = driveKey[k];
                        _fEditExtra[k] = null; _fEditExtraVersion[k] = 0; _fEditTop[k] = -1; _fEditAnimate[k] = false;
                    }
                    ChannelGain here = GainHere(k);
                    if (!_fGain[k].SameAs(here) || !_fWhole[k].SameAs(_gain[k])) { _fGain[k] = here; _fWhole[k] = _gain[k]; _dirty[k] = true; }
                }
            }
            // the end of a Windows session (BeginSessionEnd): once its shutdown triggers are
            // over every zone with a design shows its black - made once, when the lights go dark, the way the zone plays
            // then (BlackDesign) - in place of whatever it would show; a change of it (the black in, the designs back) is a
            // real change: what leaves plays its exit, a streamed zone cross-fades. The dark leave state of a dark before is
            // forgotten with it: the devices get theirs again when the lights go dark again
            if (sessionVer != _fSessionVersion)
            {
                _fSessionVersion = sessionVer;
                foreach (DeviceRun r in _devs) { r.SessionLeave = null; r.SessionDone = false; }
                for (int k = 0; k < _zoneCount; k++) _black[k] = sessionDark && drive[k] != null ? BlackDesign(_mode[k]) : null;
            }
            if (sessionDark)
                for (int k = 0; k < _zoneCount; k++)
                {
                    if (_black[k] == null) continue;
                    drive[k] = _black[k]; driveKey[k] = SessionKeyFlag | sessionVer;
                    show[k] = _black[k]; showKey[k] = driveKey[k];
                    _fEditExtra[k] = null; _fEditExtraVersion[k] = 0; _fEditTop[k] = -1; _fEditAnimate[k] = false;
                }
            if (holdReq >= 0) _hwHoldUntil = holdReq > 0 ? now + holdReq : -1;
            // the screen's brightness, while a design in use or on a page follows it (FollowScreen, FollowMaster
            // not on: that one wins)
            for (int k = 0; k < _zoneCount; k++)
            {
                DeviceDesign fd = drive[k], sd = show[k];
                if ((fd != null && fd.FollowScreen && !fd.FollowMaster) || (sd != null && sd.FollowScreen && !sd.FollowMaster))
                {
                    double level = SystemLevels.ScreenBrightnessRounded;
                    _screenPercent = level < 0 ? -1 : (int)Math.Round(level * 100);
                    break;
                }
            }
            bool keepAlive = screenOff;
            // the screen is back on: the first frame of a device the display blanked goes out whatever the dedup says
            // (it may have dropped the volatile frame while the panel was dark, and a static design would otherwise
            // wait for the 2 s keep-alive)
            if (_fKeepAlive && !keepAlive)
                foreach (DeviceRun r in _devs) if (TimingOf(r).BlankedWithDisplay) r.LastValid = false;
            // the keep-alive rewrite is part of what a zone's memory holds: a zone that plays from its memory
            // before and after the switch (an effect the device plays completely) changed neither its mode nor its
            // layers, and kept the state it had. The app changes the trigger set in the same breath, which marks the
            // zones anyway - the loop's own self-test does not, and found it when "Breathing" became such an effect.
            if (_fKeepAlive != keepAlive) for (int k = 0; k < _zoneCount; k++) _dirty[k] = true;
            _fKeepAlive = keepAlive;
            for (int k = 0; k < _zoneCount; k++)
            {
                // the design in use drives the device; when the active triggers change the same design is re-read
                // with the new set (the layers inside a trigger enter or leave; the others keep their state)
                bool designChanged = driveKey[k] != _driveKey[k];
                bool editing = (driveKey[k] & EditKeyFlag) != 0;
                long driveExtraVer = editing ? _fEditExtraVersion[k] : 0;
                int driveTop = editing ? _fEditTop[k] : -1;
                bool maskChanged = groupsVer != _compGroupsVer[k] || driveExtraVer != _compExtraVer[k];
                bool topChanged = driveTop != _compTop[k];
                // Entrance / exit animations are for real changes of what the zone shows: another applied design (a
                // profile switch - the first design of the session too: the app starting is the layers arriving), the
                // triggers changing under the same design, and a page that asks for it (a trigger's test run). Edits
                // are never animated, nor is a page taking over or handing back. They are off altogether where the
                // device plays by itself: Hardware mode, the screen-off keep-alive, and a device that
                // takes no frames (LightCaps without Stream) - its zones are never rendered frame by frame, and only a
                // rendered frame moves a transition on: a layer's exit held a profile switch and the lights going off
                // back for good, the device kept the old picture lit
                DeviceDesign dd = drive[k];
                _comp[k].TransitionsEnabled = dd != null && dd.Mode != RenderMode.Hardware && !keepAlive && (CapsOf(DevOf(k)) & LightCaps.Stream) != 0;
                if (designChanged || maskChanged || topChanged)
                {
                    bool fromApplied = _driveKey[k] < 0 || (_driveKey[k] & EditKeyFlag) == 0;
                    bool animate = editing ? _fEditAnimate[k]
                                           : ((designChanged && fromApplied) || (!designChanged && groupsVer != _compGroupsVer[k]));
                    bool skipExits = groupsVer != _compGroupsVer[k] && groupsVer == urgentVer;
                    // a switch between two APPLIED designs of a zone (profile) or of the triggers cross-fades while the
                    // zone is streamed; edits (slider drags push a new edit version every tick) never do.
                    // Nor does a new set of triggers while a session ends dark: the black stays as it is - a fade from
                    // black into black would only hold the dark leave state back (WriteSessionLeave waits for the fades)
                    bool applied = (driveKey[k] & EditKeyFlag) == 0 && (_driveKey[k] & EditKeyFlag) == 0;
                    bool crossFade = CrossFades(k) && _mode[k] == "software" && _lastRenderValid[k] && _settings.TransitionMs > 0
                                     && _driveKey[k] >= 0 && (applied || (!designChanged && maskChanged)) && !(sessionDark && !designChanged);
                    _driveKey[k] = driveKey[k];
                    _driveDesign[k] = drive[k];
                    _compGroupsVer[k] = groupsVer;
                    _compExtraVer[k] = driveExtraVer;
                    _compTop[k] = driveTop;
                    _dirty[k] = true;
                    try { _comp[k].ActiveGroups = Union(groups, editing ? _fEditExtra[k] : null); _comp[k].TopLayer = driveTop; _comp[k].SetDesign(drive[k], animate, skipExits); }
                    catch (Exception ex) { Report(_zones[k].Zone.Id + "|design", _zones[k].Zone.Id + ": the design: " + ex.Message); }
                    // the new stack is what renders from this frame on - its arriving layers
                    // entering while the leaving ones play their exits -, so the cross-fade into it starts now. It waited
                    // for the end of the exits while the old stack rendered them first and the new one appeared after
                    if (crossFade) { Buffer.BlockCopy(_lastRender[k], 0, _fadeFrom[k], 0, _fadeFrom[k].Length); _fadeStart[k] = now; }
                }
                // the transition clock stands still while nobody could see it: the device is not there yet (boot),
                // or a memory write holds the frames back
                {
                    DeviceRun r = DevOf(k);
                    _comp[k].TransitionsPaused = Busy(r) || (waitForDevice && !Connected(r));
                }
                if (showKey[k] != _showKey[k])
                {
                    _showKey[k] = showKey[k];
                    _showDesign[k] = show[k];
                }
                // The on-screen design needs a second compositor only while it differs from the one driving the
                // device (Live Preview off with unsaved edits). This is keyed on _editKey, not on showKey:
                // toggling Live Preview changes driveKey while showKey stays put, so keying it off showKey alone
                // left _editComp null or holding a stale design and the live view fell back to the saved one.
                if (showKey[k] != driveKey[k])
                {
                    if (_editComp[k] == null)
                    {
                        _editComp[k] = new Compositor(_zones[k].Zone, _resolveOf[k]); _editComp[k].Input = _inputOf[k];
                        if (_deck != null && _deck.Has(_zones[k].Zone.Id)) _editComp[k].Deck = _deck;   // (a page's picture plays the deck's links too)
                    }
                    int showTop = _fEditTop[k];
                    if (_editKey[k] != showKey[k] || _editGroupsVer[k] != groupsVer || _editExtraVer[k] != _fEditExtraVersion[k] || _editCompTop[k] != showTop)
                    {
                        _editKey[k] = showKey[k];
                        _editGroupsVer[k] = groupsVer;
                        _editExtraVer[k] = _fEditExtraVersion[k];
                        _editCompTop[k] = showTop;
                        try
                        {
                            _editComp[k].ActiveGroups = Union(groups, _fEditExtra[k]); _editComp[k].TopLayer = showTop;
                            // as the driving compositor has it: not in Hardware mode, and not on a
                            // device that takes no stream - the page's picture played entrances and exits there that the
                            // device never shows
                            _editComp[k].TransitionsEnabled = show[k] != null && show[k].Mode != RenderMode.Hardware && (CapsOf(DevOf(k)) & LightCaps.Stream) != 0;
                            _editComp[k].SetDesign(show[k], _fEditAnimate[k], false);
                        }
                        catch (Exception ex) { Report(_zones[k].Zone.Id + "|edit design", _zones[k].Zone.Id + ": the page's design: " + ex.Message); _editKey[k] = -1; }
                    }
                    _showComp[k] = _editComp[k];
                }
                else _showComp[k] = _comp[k];
            }
            // the deck's links follow the designs its zones use now
            if (_deck != null) UpdateDeck();
            // a page's "play this entrance / exit": now that the compositors hold the design it was asked for - on the page's
            // picture, and on the device when that design drives it. With Live Preview off and an
            // unsaved edit the device shows the applied design, and the request played that design's layer there all the
            // same - its old transition, when the page had just changed it
            if (playZone >= 0 && playZone < _zoneCount && playLayer != null)
            {
                try
                {
                    Compositor sc = _showComp[playZone] ?? _comp[playZone];
                    sc.PlayTransition(playLayer, playExit);
                }
                catch (Exception ex) { Report("play transition", _zones[playZone].Zone.Id + ": play transition: " + ex.Message); }
            }
            // RawInput is only registered while a keyboard stack in use reacts to key presses - on any keyboard zone
            // (only the first keyboard zone's stacks were asked)
            if (_keyZones.Length > 0)
            {
                bool want = false;
                foreach (int kb in _keyZones)
                    if (_comp[kb].WantsInput || (_showComp[kb] != null && _showComp[kb].WantsInput)) { want = true; break; }
                if (want != _inputWanted)
                {
                    _inputWanted = want;
                    if (!want)
                    {
                        // (no key comes up any more once the listener is off: none stays "down")
                        foreach (int kb in _keyZones) _inputOf[kb].ReleaseAll();
                        lock (_unplacedHeld) _unplacedHeld.Clear();
                    }
                    Action<bool> h = InputWantedChanged;
                    if (h != null) { try { h(want); } catch (Exception ex) { Report("input handler", "key listener handler: " + ex.Message); } }
                }
            }
            if (immediate) foreach (DeviceRun r in _devs) r.Pending.Force = true;

            // every device: its zones' modes, its memory state, its frame. A device that is optional and has not been
            // seen (e.g. the reference machine's bar + logo controller) is not rendered nor streamed nor written -
            // as if it did not exist
            for (int d = 0; d < _devs.Length; d++)
            {
                DeviceRun run = _devs[d];
                run.Present = IsPresent(run);
                if (!run.Present) continue;
                try { NoteCommit(run, now); DeviceStep(run, now, master, preview, atOnce, byKey); }
                catch (Exception ex) { Report(run.Label + "|step", run.Label + ": " + ex.Message); }
            }
            // memory hand-over: held while a hold runs (Screen off start); when the hold ends the devices the display
            // blanked are rewritten whatever the dedups say, and the due states of a write group go out together
            bool held = _hwHoldUntil >= 0 && now < _hwHoldUntil;
            if (_hwHoldUntil >= 0 && !held) { _hwHoldUntil = -1; forceWake = true; }
            try
            {
                if (forceWake) foreach (DeviceRun r in _devs) if (TimingOf(r).BlankedWithDisplay) ForceRewrite(r);
                // while a session ends dark its dark leave state is the one memory write: the
                // states the black offers (and a forced rewrite of an older one) wait - they go out if Windows changes its
                // mind (CancelSessionEnd), and Stop(StopMode.Dark) never writes them
                if (!held) { if (sessionDark) WriteSessionLeave(now, sessionVer); else TickPending(now); }
            }
            catch (Exception ex) { Report("hand-over", "hand-over: " + ex.Message); }
            // a re-apply is a memory write like the others: it waits for the hold (the display's cut would undo it). It
            // comes after this frame's hand-overs: a device they wrote - the blanked ones the end of a
            // hold forces - is left out instead of being written twice in one frame. One asked
            // while a session ends dark is dropped: the devices keep its dark leave state. Who
            // asked to be told hears what it did once it is done (held: they wait with it; dropped: they hear that)
            if (reapply)
            {
                if (held) lock (_cfg) { AskReapply(reapplySince, reapplyUnder); if (reapplyTold != null) _reapplyTold.InsertRange(0, reapplyTold); }
                else if (!sessionDark) TellReapplied(reapplyTold, ReapplyAll(reapplySince, reapplyUnder));
                else TellReapplied(reapplyTold, "nothing written: the session is ending dark");
            }
            NoteEffectErrors();
        }

        /// <summary>Render thread: a re-apply's report (ReapplyAll) to those who asked for it (Reapply's told).</summary>
        void TellReapplied(Action<string>[] told, string report)
        {
            if (told == null) return;
            foreach (Action<string> h in told)
            {
                try { h(report); }
                catch (Exception ex) { Report("reapply report", "re-apply report: " + ex.Message); }
            }
        }

        /// <summary>
        /// Render thread, once a frame: the deck's links (DeckScenes.Update) are worked out
        /// again when the design a zone of the deck uses changed. By the designs alone, whether the zones' devices are
        /// there or not: the reference bar's controller can come seconds after the keyboard (WatchArrivals), and a link
        /// made only then would start the keyboard's rain over in front of the user; the keyboard's part of a picture whose
        /// bar is not there yet is the same rain.
        /// </summary>
        void UpdateDeck()
        {
            bool changed = false;
            for (int k = 0; k < _zoneCount; k++)
            {
                if (!_deck.Has(_zones[k].Zone.Id) || _deckKey[k] == _driveKey[k]) continue;
                _deckKey[k] = _driveKey[k];
                changed = true;
            }
            if (!changed) return;
            try
            {
                _deck.Update(delegate(string id) { int k = Z(id); return k >= 0 ? _driveDesign[k] : null; },
                             delegate(string id) { int k = Z(id); return k >= 0 ? _resolveOf[k] : null; });
            }
            catch (Exception ex) { Report("deck", "the keyboard and front strip's links: " + ex.Message); }
        }

        /// <summary>
        /// Render thread, once a frame, and Stop's after the keep-running exit's pictures: an effect or
        /// the effect lookup that threw in a zone's stack is kept by its compositor (Compositor.LastError), which nobody
        /// read - the layer was simply left out, and Diagnostics said "Render error: none". A new message becomes LastError
        /// and, the first time, a line for the log; the deck's too (DeckScenes.LastError).
        /// </summary>
        void NoteEffectErrors()
        {
            for (int k = 0; k < _zoneCount; k++)
            {
                NoteEffectError(k, _comp[k].LastError, _effectError, "");
                Compositor e = _editComp[k];
                if (e != null) NoteEffectError(k, e.LastError, _editEffectError, " (the page's picture)");
            }
            // an effect that threw on the keyboard and front strip's shared picture: the zones went
            // back to their own copies without a word
            string deck = _deck != null ? _deck.LastError : null;
            if (deck != null && deck != _deckError) { _deckError = deck; Report("deck|" + deck, deck); }
        }

        void NoteEffectError(int k, string error, string[] seen, string where)
        {
            if (error == null || error == seen[k]) return;
            seen[k] = error;
            string zone = _zones[k].Zone.Id;
            Report(zone + "|" + error, zone + where + ": " + error);
        }

        /// <summary>
        /// Render thread, once per Reapply(): every device the loop drives gets its last state again, one time. A device
        /// with a memory writes the state it was last handed again, whatever its dedup says (ILightingDevice.Reapply; the
        /// devices of a write group all at once, IWriteGroup.ReapplyAll, as their writes go together, when every one of
        /// them the loop drives is re-applied - else each alone, so that a device of the group left out here is not
        /// written); a device that is streamed gets its next frame even when the picture is unchanged (a static picture
        /// is not sent again by itself on a device without a keep-alive). A device that is not there, or that no zone
        /// configures, is left alone as everywhere else. The zones are no longer marked dirty and the
        /// pending hand-overs no longer forced here: that handed each memory device the same state a second time, beside
        /// the device's own re-write.
        ///
        /// Once means once. Left out, besides: a memory written after since - its LastCommit (CommitAt),
        /// or a hand-over of the loop it has to write (HandedAt: the display's wake write, a new state, this frame's forced
        /// rewrite at the end of a hold) - and a device the loop has handed nothing yet (its first state is on its way).
        /// And the rule of TakePending holds here too: a device that streams over a memory without programs on a
        /// controller whose memory write disturbs the stream (TableWriteInterruptsStream) gets the frame only, and its
        /// memory is written once when the stream ends (DeferredReapply, DeviceStep) - written under the stream, it
        /// blanked the stream for a moment. since and the moments it is held against
        /// are the loop's clock (Reapply).
        ///
        /// Returns what it did, device by device, for the log ("keyboard: next frame
        /// (streaming), its memory once the stream ends; bar + logo: its memory written again"): a device left out says
        /// why. The app's line after a run of LEDKeeper said "the lighting written again once" whatever was done - on a
        /// design that streams all the time (Plasma) only the next frame went out, the memory waiting for the stream's end.
        ///
        /// underStream (Reapply's memoryReplaced): another program may have written the memory, and the
        /// streamed device's memory is written now, under its stream ("its memory written again under its stream"); its
        /// frame goes out again after the commit (DeviceStep: a memory write wiped the volatile frame), and a re-apply an
        /// earlier ask had held back for the stream's end finds the memory written after it (CommitAt) and writes nothing.
        /// </summary>
        string ReapplyAll(double since, bool underStream)
        {
            var memory = new List<DeviceRun>();
            var frame = new string[_devs.Length];   // per device: what its stream gets (null = none)
            var kept = new string[_devs.Length];    // ...and its memory (null = it has none)
            for (int d = 0; d < _devs.Length; d++)
            {
                DeviceRun r = _devs[d];
                if (!r.Present) { kept[d] = "not there"; continue; }
                bool configured = false;
                foreach (int k in r.Zones) if (_driveDesign[k] != null) configured = true;
                if (!configured) { kept[d] = "no design, left alone"; continue; }
                r.LastValid = false;
                if (r.Streaming) frame[d] = "next frame (streaming)";
                if (!HasMemory(r)) continue;
                DeviceState sent;
                lock (r.PendingLock) sent = r.Pending.Sent;
                if (sent == null) { kept[d] = "its first state still on its way"; continue; }
                if (r.HandedAt >= since || r.CommitAt >= since) { kept[d] = "its memory written since"; continue; }
                bool disturbs = r.Streaming && !RunsPrograms(r, sent) && TimingOf(r).TableWriteInterruptsStream;
                if (disturbs && !underStream)
                {
                    if (!r.ReapplyDeferred || since > r.DeferredReapply) { r.DeferredReapply = since; r.ReapplyDeferred = true; }
                    kept[d] = "its memory once the stream ends";
                    continue;
                }
                memory.Add(r);
                kept[d] = disturbs ? "its memory written again under its stream" : "its memory written again";
            }
            var done = new List<IWriteGroup>();
            foreach (DeviceRun r in memory)
            {
                IWriteGroup g = WriteGroupOf(r);
                bool whole = g != null && WholeGroup(g, memory);
                try
                {
                    if (!whole) r.Device.Reapply();
                    else if (!done.Contains(g)) { done.Add(g); g.ReapplyAll(); }
                }
                catch (Exception ex)
                {
                    DriverFault(r, whole ? "ReapplyAll (write group)" : "Reapply", ex);   // (the member that threw: a device of a group re-applied alone is asked its own)
                    // the write that failed is this device's, or its whole group's
                    for (int d = 0; d < _devs.Length; d++)
                        if (ReferenceEquals(_devs[d], r) || (whole && memory.Contains(_devs[d]) && ReferenceEquals(WriteGroupOf(_devs[d]), g))) kept[d] = "its memory write failed";
                }
            }
            var said = new System.Text.StringBuilder();
            for (int d = 0; d < _devs.Length; d++)
            {
                string what = frame[d] != null && kept[d] != null ? frame[d] + ", " + kept[d] : frame[d] ?? kept[d] ?? "nothing to write";
                said.Append(d > 0 ? "; " : "").Append(_devs[d].Label ?? "").Append(": ").Append(what);
            }
            return said.ToString();
        }

        /// <summary>Every device of the write group that the loop drives is in the list.</summary>
        bool WholeGroup(IWriteGroup g, List<DeviceRun> list)
        {
            foreach (DeviceRun r in _devs)
                if (ReferenceEquals(WriteGroupOf(r), g) && !list.Contains(r)) return false;
            return true;
        }

        /// <summary>The active triggers plus a page's extra ones (the set itself when there are none: no allocation on the common path).</summary>
        static ICollection<string> Union(HashSet<string> groups, HashSet<string> extra)
        {
            if (extra == null || extra.Count == 0) return groups;
            var u = new HashSet<string>(groups);
            u.UnionWith(extra);
            return u;
        }

        /// <summary>
        /// A zone's brightness: the main brightness as it is (FollowMaster), the built-in screen's brightness as it is
        /// (FollowScreen; screen = SystemLevels.ScreenBrightnessRounded, below 0 while it is not known: the
        /// zone's own brightness then), or its own brightness. "Lights off" (main brightness 0) darkens every zone, whatever
        /// it follows - but not a package's check: the user asked to see it now.
        /// A zone that follows takes the followed brightness itself: its page shows that value
        /// on the zone's slider and does not let it be moved, as the header's slider shows the screen's while the main
        /// brightness follows the screen. Until then the zone's own brightness was a share of what it followed (a zone at
        /// 50 % with the main at 80 % was at 40 %), and the header asked about such a zone at every move of its slider.
        /// </summary>
        static double Effective(DeviceDesign d, double master, double screen)
        {
            if (d == null || !d.Enabled) return 0;
            double b;
            if (d.IgnoresMaster) b = d.Brightness;
            else if (master <= 0.005) b = 0;
            else if (d.FollowMaster) b = master;
            else if (d.FollowScreen) b = screen >= 0 ? screen : d.Brightness;
            else b = d.Brightness;
            if (double.IsNaN(b) || b < 0) b = 0; if (b > 1) b = 1;
            return b;
        }

        // ------------------------------------------------------------------ one device per frame

        /// <summary>
        /// off / hardware / software for one zone: Auto lets the device play exact hardware effects and statics and
        /// streams everything else; Hardware accepts approximations too; Screen off, on a device with StandbyPrograms,
        /// plays whatever the device can.
        ///
        /// Screen off (on the reference machine Modern Standby: Kernel-Power event 506 at every display-off): on a device
        /// with StandbyPrograms - one whose LEDs only a running program keeps lit with the display off (e.g. the reference
        /// machine's controllers) - the zones play from its memory when they can (hold programs, loops rotated to end on
        /// their peak): a program keeps running even if the app is frozen. A device without that flag keeps the mode its
        /// design gives it. A platform may blank a device shortly after the display goes off
        /// (e.g. the reference machine's keyboard, about 1 s after: DeviceTiming.BlankedWithDisplay); the writes are then
        /// held and the devices are rewritten together once that is over (its driver's BlankedHoldSeconds, 1.5 s there;
        /// AppContext), which lights it again. A design the device cannot play is streamed after that write, like on the
        /// desktop.
        /// </summary>
        string ZoneMode(DeviceDesign d, Compositor c, double brightness, LightCaps caps)
        {
            if (d == null || brightness <= 0) return "off";
            // what the device can do decides first: a device that takes no frames plays everything from its memory
            // (as far as it can: programs it cannot hold show their colors), one without a memory only takes frames
            bool stream = (caps & LightCaps.Stream) != 0;
            bool programs = (caps & LightCaps.DevicePrograms) != 0;
            bool memory = programs || (caps & LightCaps.PersistentTable) != 0;
            if (!stream) return "hardware";
            if (!memory) return "software";
            bool hw;
            if (_fKeepAlive && (caps & LightCaps.StandbyPrograms) != 0) hw = c.IsHardwareCompilable;
            else
                switch (d.Mode)
                {
                    case RenderMode.Software: hw = false; break;
                    case RenderMode.Hardware: hw = c.IsHardwareCompilable; break;
                    // static or exact hardware effects, mixed as the memory can hold them (IsExactHardware):
                    // the device plays them itself — unless a static layer follows
                    // outside state (battery, clock): streaming it costs nothing, a table would be a memory write per
                    // change — or a layer has an entrance / exit animation: those need frames, and going from
                    // the device's own programs to a stream costs a dark table write, a black blink where a fade should
                    // begin — or something changes often (a key held down, a timer): every change would be a memory write
                    default: hw = c.IsExactHardware && !c.HasDynamicStatic && !c.HasTransitions && !c.ChangesOften; break;
                }
            // a device that keeps colors but plays no programs: only a still stack stays in its memory, anything that moves is streamed
            if (hw && !programs && !c.IsStatic) hw = false;
            return hw ? "hardware" : "software";
        }

        /// <summary>
        /// Lights off and on with the layers' own exits and entrances. b = the zone's brightness as the
        /// settings say; returns the brightness to render with. When the lights go off (main brightness 0, the zone switched
        /// off) the showing layers play their exit animations at the brightness from before, and the zone goes dark
        /// when the last of them is done; when the lights come back, the layers that show play their entrances.
        /// A stack with nothing to play when the lights go off - no layer with an exit -, and one
        /// whose zone is dark from its first frame (the app started with the main brightness at 0), goes into its leave
        /// all the same, dark at once (Compositor.BeginLeave): the lights coming back end it, and its layers arrive with
        /// their entrances. There was no leave to end then, and a layer with an entrance but no exit was simply there.
        /// byKey: the light key has darkened or lit them already - neither exits nor entrances (SetMasterBrightness).
        /// </summary>
        double LeaveGate(int k, Compositor c, double b, bool byKey)
        {
            double was = _lit[k];
            if (b <= 0)
            {
                if (!_leaving[k] && !_dark[k])
                {
                    // the exits play only where the lights were on (was is -1 before the zone's first frame)
                    if (c.BeginLeave(was > 0 && !byKey)) { _leaving[k] = true; _leaveBrightness[k] = was; }
                    else _dark[k] = true;
                }
                if (_leaving[k])
                {
                    if (c.Leaving) return _leaveBrightness[k];
                    _leaving[k] = false; _dark[k] = true;
                }
                return b;
            }
            // back on - before the exits were over, or once the zone was dark: the layers arrive
            if (_leaving[k] || _dark[k]) { _leaving[k] = false; _dark[k] = false; c.EndLeave(); if (byKey) c.FinishTransitions(); }
            return b;
        }

        /// <summary>
        /// One device in one frame. Every zone gets its brightness and its mode; what the device's memory should hold
        /// is offered when a zone changed (the device's own zones as their still pictures, a streamed or dark zone as
        /// static black, so nothing in the memory fights the stream); and while any zone of the device is streamed,
        /// one frame carries all of its zones - a zone that is not streamed rides along with the picture the device
        /// itself would show (its programs' emulation, phased like the device), an off zone as black.
        /// </summary>
        void DeviceStep(DeviceRun run, double now, double master, bool preview, bool atOnce, bool byKey)
        {
            ILightingDevice dev = run.Device;
            int[] zs = run.Zones;
            bool configured = false;
            for (int i = 0; i < zs.Length; i++) if (_driveDesign[zs[i]] != null) configured = true;
            if (!configured) return;   // never configured → leave the device alone
            LightCaps caps = CapsOf(run);
            bool memory = (caps & (LightCaps.PersistentTable | LightCaps.DevicePrograms)) != 0;
            // a picture by LED id ended: its LEDs get one black frame before the zones' pictures come back - a
            // volatile frame stays on the LEDs, and the picture's ids may be LEDs that no zone has
            if (run.Override == null && run.OverrideWas != null)
            {
                bool dark = false;
                try { dark = dev.SendFrame(new DeviceFrame(run.OverrideWas.LedIds)); } catch (Exception ex) { DriverFault(run, "SendFrame", ex); }
                // a busy device did not take it (EndFrame): again at the next steps, a second at the most - a device
                // that is gone holds nothing back
                if (!dark && ++run.OverrideEndTries < 60 && Connected(run)) return;
                run.OverrideEndTries = 0;
                run.OverrideWas = null; run.OverrideSentVersion = -1; run.LastValid = false;
                // and its hand-over times go: a reader takes them while its pictures are on (the
                // driver test bench, the UI tour); the LED mapping tool never takes them, and they stayed for the session
                lock (run.OverrideTimes) run.OverrideTimes.Clear();
            }

            foreach (int k in zs) _lit[k] = LeaveGate(k, _comp[k], Effective(_driveDesign[k], master, ScreenLevel), byKey);
            ShareBrightness(run, master);
            // the controller has gone dark itself: what its memory holds stays there, and shows again as the lights come back
            bool off = run.Level <= 0;
            bool streaming = false;
            for (int i = 0; i < zs.Length; i++)
            {
                int k = zs[i];
                Compositor c = _comp[k];
                string mode = ZoneMode(_driveDesign[k], c, _loopBrightness[k], caps);
                // nothing is rendered for a dark zone: what was entering there is simply there when its lights return, and
                // what was leaving is gone
                if (mode == "off" && c.InTransition) c.FinishTransitions();
                if (mode != _mode[k])
                {
                    if (_mode[k] == "hardware" && mode == "software") run.Pending.Force = true;   // the dark table is committed before the stream starts
                    _mode[k] = mode; _dirty[k] = true; RaiseMode(k, mode);
                }
                c.HardwareSimulation = mode != "software";
                if (mode != "software" && CrossFades(k)) { _lastRenderValid[k] = false; _fadeStart[k] = -1; }
                if (mode == "hardware") DynamicRefresh(k, c, now);
                if (mode == "software") streaming = true;
            }
            // a device whose frames time out (DeviceTiming.FramesTimeOut: it shows an effect of its own when the
            // host stops sending) keeps getting frames while the app runs - black ones for its zones that are off -, unless
            // a zone plays from its memory. Until then it lit up in its own effect a few seconds after the lights went off.
            if (!streaming && (caps & LightCaps.Stream) != 0 && TimingOf(run).FramesTimeOut)
            {
                bool fromMemory = false;
                for (int i = 0; i < zs.Length; i++) if (_mode[zs[i]] == "hardware") fromMemory = true;
                if (!fromMemory) streaming = true;
            }

            bool dirty = false;
            for (int i = 0; i < zs.Length; i++) if (_dirty[zs[i]]) dirty = true;
            double dim = DimmedBy(run) != null ? 0 : DimByScale(run, streaming);
            if (dim > 0) SetDim(run, dim);
            else if (run.Dim != 1 && !streaming && run.Pending.Candidate == null) dirty = true;   // the memory is written at the brightness itself again, and the scale goes back to full with it
            if (dirty && !off)
            {
                for (int i = 0; i < zs.Length; i++) _dirty[zs[i]] = false;
                // a device without a memory has nothing to write: its zones only ever stream
                if (memory)
                {
                    // the picture (the effects' code) and the driver's compile each under a guard of their own, so that the
                    // line says whose error it is
                    // while the controller's scale does the brightness the memory keeps the one it was written at
                    double[] at = new double[zs.Length];
                    if (dim > 0) lock (run.PendingLock) Array.Copy(run.Pending.Sent.Brightness, at, at.Length);
                    else for (int i = 0; i < zs.Length; i++) at[i] = MemoryBrightness(zs[i]);
                    StillDescription still = null;
                    try { still = Still(run, at, _fKeepAlive && (caps & LightCaps.StandbyPrograms) != 0); }
                    catch (Exception ex) { Report(run.Label + "|still", run.Label + ": its still picture: " + ex.Message); }
                    DeviceState state = null;
                    if (still != null)
                    {
                        try { state = dev.Compile(still); }
                        catch (Exception ex) { DriverFault(run, "Compile", ex); }
                    }
                    if (state != null) { state.Brightness = at; state.Dim = dim > 0 ? dim : 1; }
                    if (atOnce && dim <= 0 && !streaming && !Holds(run, state)) run.Pending.Force = true;
                    Offer(run, state, now);
                }
            }
            if (run.EndedDark && !off) { run.EndedDark = false; if (!streaming) ForceRewrite(run); }

            if (run.Streaming && !streaming && TimingOf(run).FrameStaysUntilCommit)
            {
                // The stream ended. The last volatile frame stays on the LEDs until a memory write re-renders the table,
                // and an unchanged table is never written (both dedups skip it): a Startup sweep previewed on a dark
                // design froze mid-wave when the window closed. One last frame replaces it at once (no
                // memory write): black where a zone is off, and the picture the device's own design
                // starts with (its programs at time 0) where it plays by itself. Writing that design into the memory
                // takes a few hundred ms; the LEDs used to be black for that long and the programs then started from
                // another picture. Now they hold the first picture and the commit continues it. AfterStreamEnd forces
                // the hand-over when programs must come back through a commit.
                for (int i = 0; i < zs.Length; i++) AppendZone(run, i, false, now, master, false, true, false);
                EndFrame(run, now);
                AfterStreamEnd(run);
                run.EndedDark = off;
                run.LastValid = false;
            }
            else if (run.EndFrameDue && !streaming) EndFrame(run, now);
            else run.EndFrameDue = false;   // streamed again: the stream's frames take the LEDs
            if (run.Streaming && !streaming && run.ReapplyDeferred)
            {
                // a re-apply the stream held back (ReapplyAll): the memory is written now,
                // once - the new state, or the last one again -, unless it was written after the ask meanwhile
                if (run.CommitAt < run.DeferredReapply) ForceRewrite(run);
                run.ReapplyDeferred = false;
            }
            run.Streaming = streaming;
            run.Stepped = true;   // (after Streaming: StreamCalmSeconds reads this first)

            if (streaming)
            {
                DateTime lct = LastCommit(run);
                if (lct != run.LastSeenCommit) { run.LastSeenCommit = lct; run.LastValid = false; }   // a memory write wiped the volatile frame: re-send it
                if (run.Override != null) { SendOverride(run, now); if (run.LastValid) SetDim(run, 1); return; }   // a picture by LED id instead of the zones'
                bool held = StartupHeld(now);
                for (int i = 0; i < zs.Length; i++) AppendZone(run, i, _mode[zs[i]] == "software", now, master, preview, false, held);
                // held: the dark frames go out one by one although they are all alike - they are what the stream watch
                // measures, and the start-up clock waits for their calm (StreamCalmSeconds)
                SendFrame(run, now, held);
                if (run.LastValid) SetDim(run, 1);   // the frames carry the brightness themselves: the controller's part of it ends once one covers the memory's picture
                return;
            }
            run.LastValid = false;

            if (!preview) return;
            for (int i = 0; i < zs.Length; i++) PublishPreview(zs[i], now, master, true);
        }

        /// <summary>
        /// What the device's memory should hold: every zone that plays by itself as its still picture (in-device
        /// approximations allowed) at the brightness given for it, a streamed or dark zone static black. standby = the display is off.
        /// </summary>
        StillDescription Still(DeviceRun run, double[] brightness, bool standby)
        {
            var s = new StillDescription();
            s.Standby = standby;
            for (int i = 0; i < run.Zones.Length; i++)
            {
                int k = run.Zones[i];
                s.Zones.Add(_mode[k] == "hardware" ? StillBuilder.Build(_comp[k], new Dimmer(brightness[i], _dimmest[k], _fWhole[k]), _fGain[k], true) : StillBuilder.Dark(_zones[k].Zone));
            }
            return s;
        }

        /// <summary>
        /// Renders one zone of a device's frame (streamed: its design; not streamed: the emulation of what the device
        /// plays, phased like the device's programs - or at program time 0 with programStart, the picture a commit is
        /// about to start from), publishes its preview and copies it into the device frame through the zone's color
        /// correction. held = the start-up hold: a streamed zone stays dark.
        /// </summary>
        void AppendZone(DeviceRun run, int i, bool streamed, double now, double master, bool preview, bool programStart, bool held)
        {
            int k = run.Zones[i];
            Compositor c = _comp[k];
            byte[] scaled = _scaled[k], whole = null;   // (whole: before the brightness; null = dark)
            double b = _loopBrightness[k];
            if (streamed)
            {
                byte[] src = c.Render(now);
                // the start-up layers run underneath; nothing of them shows before their clock starts.
                // Black in the loop's own buffer: the one Render returns is the compositor's own, not to be written
                // into (its class summary), and it was cleared here
                if (held) { Array.Clear(scaled, 0, scaled.Length); src = scaled; }
                if (CrossFades(k))
                {
                    if (_fadeStart[k] >= 0)
                    {
                        // cross-fade from the previous design's last frame into the new one
                        double f = (now - _fadeStart[k]) * 1000.0 / Math.Max(50, _settings.TransitionMs);
                        if (f >= 1.0) _fadeStart[k] = -1;
                        else
                        {
                            int q = (int)(f * 256);
                            byte[] fb = _fadeBuf[k], from = _fadeFrom[k];
                            for (int j = 0; j < fb.Length; j++) fb[j] = (byte)(from[j] + (((src[j] - from[j]) * q) >> 8));
                            src = fb;
                        }
                    }
                    Buffer.BlockCopy(src, 0, _lastRender[k], 0, _lastRender[k].Length);
                    _lastRenderValid[k] = true;
                }
                whole = src;
            }
            else if (b > 0) whole = c.RenderFrom(now, programStart ? now : CommitStart(run, now));
            // the picture on the screen has the whole brightness, the device's own part too (first: whole may be the loop's own buffer)
            bool apart = preview && ReferenceEquals(_showComp[k], c) && _lit[k] != b;
            if (apart) Dim(_shown[k], whole, DimmerOf(_shownDimmer, k, _lit[k]));
            Dim(scaled, whole, DimmerOf(_dimmer, k, b));
            // the preview shows the intended colors; the device gets them through the zone's color correction - as its
            // memory gets them (ChannelGain.Scale, StillBuilder: one rounding)
            if (preview)
            {
                if (ReferenceEquals(_showComp[k], c)) Publish(k, apart ? _shown[k] : scaled);
                else PublishPreview(k, now, master, !streamed);
            }
            ChannelGain g = _fGain[k];
            byte[] dst = run.Frame.Rgb;
            int o = run.Offsets[i] * 3, n = scaled.Length;
            if (g.IsOne) Buffer.BlockCopy(scaled, 0, dst, o, n);
            else
            {
                int qr = g.QOf(0), qg = g.QOf(1), qb = g.QOf(2);
                for (int j = 0; j + 2 < n; j += 3)
                {
                    dst[o + j] = ChannelGain.Scale(scaled[j], qr); dst[o + j + 1] = ChannelGain.Scale(scaled[j + 1], qg); dst[o + j + 2] = ChannelGain.Scale(scaled[j + 2], qb);
                }
            }
        }

        static void Dim(byte[] dst, byte[] whole, Dimmer dimmer)
        {
            if (whole == null) Array.Clear(dst, 0, dst.Length); else dimmer.Apply(dst, whole);
        }

        /// <summary>
        /// The last frame of a stream, which the device's picture stays at (DeviceStep): handed over at once, not held back by
        /// MaxFps - and again at every step until the device took it. Nothing else would send it: the light key's
        /// last press, which switches the lights off, came as the hub was sending the keyboard controller its full brightness, the one black
        /// frame was left out for that, and the keyboard stayed at the quarter it had before while the bar and the logo were dark.
        /// A memory write meanwhile shows the memory, which holds what this frame shows: it is not due any more.
        /// </summary>
        void EndFrame(DeviceRun run, double now)
        {
            DateTime commit = LastCommit(run);
            if (run.EndFrameDue && commit != run.LastSeenCommit) { run.EndFrameDue = false; run.LastSeenCommit = commit; return; }
            run.LastSeenCommit = commit;
            SendFrame(run, now, true, true);
            run.EndFrameDue = !run.LastValid;
        }

        /// <summary>
        /// Render thread, after the last frame of a stream went out and the device's new state was offered. The frame
        /// just sent shows what the device should hold now - unless the state is unchanged (so it will never be
        /// written) AND it runs programs, which only a memory write brings back to the LEDs: then the hand-over is
        /// forced whatever the dedups say. A changed state is written by the normal hand-over, and its commit wipes the frame.
        /// </summary>
        void AfterStreamEnd(DeviceRun run)
        {
            Pending p = run.Pending;
            bool unchangedPrograms;
            lock (run.PendingLock)
                unchangedPrograms = p.Candidate != null && p.Sent != null && RunsPrograms(run, p.Sent) && SameState(run, p.Candidate, p.Sent);
            if (unchangedPrograms) ForceRewrite(run);
        }

        /// <summary>Marks a zone dirty when its IDynamicStatic layers are due for a re-evaluation (the device skips an unchanged state).</summary>
        void DynamicRefresh(int k, Compositor c, double now)
        {
            double refresh = c.DynamicRefreshSeconds;
            if (refresh <= 0) return;
            if (now - _dynAt[k] >= refresh) { _dynAt[k] = now; _dirty[k] = true; }
        }

        /// <summary>
        /// Hands the device's frame over when it changed, as keep-alive (DeviceTiming.FrameKeepAliveSeconds), or
        /// always (the start-up hold's dark frames, the last frame of a stream) - at most DeviceTiming.MaxFps times a
        /// second, but for the last frame of a stream (atOnce).
        /// </summary>
        void SendFrame(DeviceRun run, double now, bool always) { SendFrame(run, now, always, false); }

        void SendFrame(DeviceRun run, double now, bool always, bool atOnce)
        {
            ILightingDevice dev = run.Device;
            byte[] rgb = run.Frame.Rgb;
            bool same = !always && run.LastValid && Bytes.Same(rgb, run.LastRgb);   // the one byte comparison (RgbManagerForMsiLaptops.Core)
            DeviceTiming timing = TimingOf(run);
            double keepAlive = timing.FrameKeepAliveSeconds;
            if (!same || (keepAlive > 0 && now - run.LastSendTime >= keepAlive))
            {
                if (!atOnce && TooSoon(run, timing, now)) return;   // a later tick sends the newest picture
                if (HeldByWriter(run)) { run.LastValid = false; return; }
                bool ok = false;
                // evidence for "the keys stutter": how evenly the frames go out and how long the device takes
                // to accept one - the worst of each second is shown in Settings › Developers › Diagnostics
                if (run.LastValid && !always) { double gap = (now - run.LastSendTime) * 1000.0; if (gap > run.GapMsMax) run.GapMsMax = gap; }
                long w0 = Stopwatch.GetTimestamp();
                Interlocked.Exchange(ref run.SendStart, StreamTicks());
                try { ok = dev.SendFrame(run.Frame); }
                catch (Exception ex) { DriverFault(run, "SendFrame", ex); }
                Interlocked.Exchange(ref run.SendStart, 0);
                double wms = (Stopwatch.GetTimestamp() - w0) * 1000.0 / Stopwatch.Frequency;
                if (wms > run.WriteMsMax) run.WriteMsMax = wms;
                NoteSend(run, now, ok, wms);
                Buffer.BlockCopy(rgb, 0, run.LastRgb, 0, rgb.Length);
                run.LastValid = ok;
                run.LastSendTime = now;
                Interlocked.Exchange(ref run.LastSendUtcTicks, DateTime.UtcNow.Ticks);
                run.FramesSent++;
                if (!ok) run.FramesFailed++;   // counted apart: "sent" alone said nothing about whether the device took the frame
            }
            else run.FramesSkipped++;
        }

        /// <summary>
        /// The device takes at most DeviceTiming.MaxFps frames a second: a frame that comes sooner after the last
        /// one waits - it is not lost, a later tick sends the newest picture. A tenth of the period is given away, so that a
        /// loop running at the device's own rate is not halved by its jitter. Until then MaxFps was only shown by the bench,
        /// and a device got as many frames as the loop made (up to 60 a second).
        /// </summary>
        static bool TooSoon(DeviceRun run, DeviceTiming timing, double now)
        {
            int maxFps = timing.MaxFps;
            return maxFps > 0 && run.LastSendTime > 0 && now - run.LastSendTime < 0.9 / maxFps;
        }

        /// <summary>
        /// Sends the device's picture by LED id (SetDeviceFrame) when it is new, when the device lost the last
        /// one (a memory write, a failed send) or when the keep-alive is due; notes how long the hand-over took.
        /// </summary>
        void SendOverride(DeviceRun run, double now)
        {
            ILightingDevice dev = run.Device;
            DeviceTiming timing = TimingOf(run);
            double keepAlive = timing.FrameKeepAliveSeconds;
            bool due = run.OverrideSentVersion != run.OverrideVersion || !run.LastValid || (keepAlive > 0 && now - run.LastSendTime >= keepAlive);
            if (!due) { run.FramesSkipped++; return; }
            if (TooSoon(run, timing, now)) return;   // the newest picture goes at a later tick
            if (HeldByWriter(run)) { run.LastValid = false; return; }
            bool ok = false;
            long w0 = Stopwatch.GetTimestamp();
            Interlocked.Exchange(ref run.SendStart, StreamTicks());
            try { ok = dev.SendFrame(run.Override); }
            catch (Exception ex) { DriverFault(run, "SendFrame", ex); }
            Interlocked.Exchange(ref run.SendStart, 0);
            double wms = (Stopwatch.GetTimestamp() - w0) * 1000.0 / Stopwatch.Frequency;
            if (wms > run.WriteMsMax) run.WriteMsMax = wms;
            lock (run.OverrideTimes) { if (run.OverrideTimes.Count < 100000) run.OverrideTimes.Add(ok ? wms : -1); }
            NoteSend(run, now, ok, wms);
            run.LastValid = ok;
            run.LastSendTime = now;
            Interlocked.Exchange(ref run.LastSendUtcTicks, DateTime.UtcNow.Ticks);
            run.FramesSent++;
            if (!ok) run.FramesFailed++;
            run.OverrideSentVersion = run.OverrideVersion;
            run.OverrideWas = run.Override;
        }

        /// <summary>
        /// true while the device writes its memory (packets, commit, the rest after it): the frame is held back - the
        /// next one goes out whatever the dedup says - instead of the render thread waiting for the device. Waiting
        /// froze EVERY stream for the length of a write of any device (up to half a second on the reference machine).
        /// </summary>
        bool HeldByWriter(DeviceRun run)
        {
            bool writing = Busy(run);
            if (writing) _framesHeld++;
            return writing;
        }

        // ------------------------------------------------------------------ previews

        /// <summary>
        /// Publishes the on-screen frame of a zone from its SHOW compositor: the driving compositor (in hardware
        /// mode rendered from the commit instant so the simulation matches the device) or the edit compositor
        /// (exact software rendering with its own clocks).
        /// </summary>
        void PublishPreview(int k, double now, double master, bool hardwareMode)
        {
            Compositor sc = _showComp[k] ?? _comp[k];
            DeviceDesign sd = _showDesign[k] ?? _driveDesign[k];
            double b = Effective(sd, master, ScreenLevel);
            byte[] scaled = _shown[k];   // never _scaled: the caller may still make the device's frame from that
            if (b <= 0) Array.Clear(scaled, 0, scaled.Length);
            else
            {
                byte[] rgb;
                if (ReferenceEquals(sc, _comp[k]) && hardwareMode) rgb = sc.RenderFrom(now, CommitStart(DevOf(k), now));
                else rgb = sc.Render(now);
                DimmerOf(_shownDimmer, k, b).Apply(scaled, rgb);
            }
            Publish(k, scaled);
        }

        /// <summary>
        /// A zone's brightness as its colors get it (Dimmer), made anew when the brightness or the zone's color correction changed.
        /// kept: the devices' (_dimmer) or the previews' (_shownDimmer), whose brightness may be an edited design's. Render thread,
        /// and Stop's once it has ended.
        /// </summary>
        Dimmer DimmerOf(Dimmer[] kept, int k, double b)
        {
            Dimmer d = kept[k];
            if (d == null || d.Brightness != b || !d.Correction.SameAs(_fWhole[k])) kept[k] = d = new Dimmer(b, _dimmest[k], _fWhole[k]);
            return d;
        }

        void Publish(int k, byte[] rgb)
        {
            PreviewSlot ps = _preview[k];
            PreviewFrame f = ps.Write;
            Buffer.BlockCopy(rgb, 0, f.Rgb, 0, f.Rgb.Length);
            f.FrameNo = ++ps.FrameNo;
            _published = true;
            lock (ps.Lock)
            {
                PreviewFrame t = ps.Ready; ps.Ready = ps.Write; ps.Write = t;
                ps.ReadyNew = true;
            }
        }

        // ---- a driver's members as the loop asks them. The contract says they must not throw; each guard has its fallback,
        //      and reports what it caught - the first failure of each member of each device goes to the
        //      log (Fault), the message is LastError. Until then these guards kept nothing at all ----

        /// <summary>The device's IsPresent; true when it throws (the device is driven, and its status says what is wrong).</summary>
        bool IsPresent(DeviceRun run)
        {
            try { return run.Device.IsPresent; }
            catch (Exception ex) { DriverFault(run, "IsPresent", ex); return true; }
        }

        /// <summary>The device's IsBusy; false when it throws (its frames are not held back).</summary>
        bool Busy(DeviceRun run)
        {
            try { return run.Device.IsBusy; }
            catch (Exception ex) { DriverFault(run, "IsBusy", ex); return false; }
        }

        /// <summary>The device's IsConnected; true when it throws (the transitions do not wait for it).</summary>
        bool Connected(DeviceRun run)
        {
            try { return run.Device.IsConnected; }
            catch (Exception ex) { DriverFault(run, "IsConnected", ex); return true; }
        }

        /// <summary>The device's Caps; frames only when it throws (it is streamed, nothing goes into a memory of its own).</summary>
        LightCaps CapsOf(DeviceRun run) { return CapsOf(run.Device, run); }

        /// <summary>CapsOf for a device of the loop's zones, before its run is made too (the constructor).</summary>
        LightCaps CapsOf(ILightingDevice dev) { return CapsOf(dev, RunOf(dev)); }

        LightCaps CapsOf(ILightingDevice dev, DeviceRun run)
        {
            try { return dev.Caps; }
            catch (Exception ex) { DriverFault(run, "Caps", ex); return LightCaps.Stream; }
        }

        static readonly DeviceTiming DefaultTiming = new DeviceTiming();

        /// <summary>
        /// The device's timing - the defaults when its driver gives none or throws (the contract says
        /// the engine guards every call to a driver; a null Timing failed every frame of that device).
        /// </summary>
        DeviceTiming TimingOf(DeviceRun run)
        {
            DeviceTiming t;
            try { t = run.Device.Timing; }
            catch (Exception ex) { DriverFault(run, "Timing", ex); return DefaultTiming; }
            if (t == null) Report(run.Label + "|Timing", run.Label + ": Timing: none given - the defaults are used");
            return t ?? DefaultTiming;
        }

        /// <summary>The device keeps something in a memory of its own (colors or programs): what it gets there outlives a frame, and the app.</summary>
        bool HasMemory(DeviceRun run) { return (CapsOf(run) & (LightCaps.PersistentTable | LightCaps.DevicePrograms)) != 0; }

        /// <summary>The device's LastCommit; "never" when it throws.</summary>
        DateTime LastCommit(DeviceRun run)
        {
            try { return run.Device.LastCommit; }
            catch (Exception ex) { DriverFault(run, "LastCommit", ex); return DateTime.MinValue; }
        }

        /// <summary>The device's write group, or null (also when its driver throws: it is written alone).</summary>
        IWriteGroup WriteGroupOf(DeviceRun run)
        {
            try { return run.Device.WriteGroup; }
            catch (Exception ex) { DriverFault(run, "WriteGroup", ex); return null; }
        }

        /// <summary>
        /// The driver's SameAs: the two states write the same bytes. One that throws counts as "not the same": the state is
        /// handed over (the device's own check skips an image it holds already). It was asked bare,
        /// and one device's throwing SameAs cost every device its memory write (TickPending) and its leave state (Stop).
        /// </summary>
        bool SameState(DeviceRun run, DeviceState a, DeviceState b)
        {
            try { return a.SameAs(b); }
            catch (Exception ex) { DriverFault(run, "SameAs", ex); return false; }
        }

        /// <summary>The state runs programs; a HasPrograms that throws counts as yes (the state is written).</summary>
        bool RunsPrograms(DeviceRun run, DeviceState s)
        {
            try { return s.HasPrograms; }
            catch (Exception ex) { DriverFault(run, "HasPrograms", ex); return true; }
        }

        /// <summary>UTC now, the test harness's (TestUtcNow) when it sets one: the clock the devices' LastCommit and a re-apply's moment are on.</summary>
        DateTime UtcNow()
        {
            Func<DateTime> testNow = TestUtcNow;
            return testNow != null ? testNow() : DateTime.UtcNow;
        }

        /// <summary>
        /// A device's LastCommit, or a re-apply's moment, as UTC: the guide defines LastCommit as UTC,
        /// so a Kind of Unspecified (a DateTime made from ticks alone) is taken as UTC, and a Local one is converted. The
        /// re-apply took Unspecified as UTC and the programs' clock (CommitStart) as local time - three hours apart on a
        /// Turkish Windows.
        /// </summary>
        static DateTime AsUtc(DateTime t)
        {
            if (t.Kind == DateTimeKind.Local) return t.ToUniversalTime();
            return t.Kind == DateTimeKind.Utc ? t : DateTime.SpecifyKind(t, DateTimeKind.Utc);
        }

        /// <summary>
        /// Render thread, once a frame for each device that is there: when its LastCommit changed since
        /// the last look, its memory was written - CommitAt is that write's moment on the loop's clock, worked out from the
        /// wall clock but never before the last look (it was not written then), so a wall clock set back afterwards cannot
        /// make it look newer than a re-apply's moment (ReapplyAll, DeviceStep's held-back re-apply).
        /// </summary>
        void NoteCommit(DeviceRun run, double now)
        {
            DateTime lc = LastCommit(run);
            if (lc != run.CommitSeen)
            {
                run.CommitSeen = lc;
                if (lc.Year < 2000) run.CommitAt = double.NegativeInfinity;   // never written (or a driver that forgot it)
                else
                {
                    double ago = (UtcNow() - AsUtc(lc)).TotalSeconds;
                    double at = now - (ago > 0 ? ago : 0);
                    run.CommitAt = at > run.LookedAt ? at : run.LookedAt;
                }
            }
            run.LookedAt = now;
        }

        /// <summary>Loop-clock seconds at which the device's programs (re)started: its last memory write, else our last hand-over.</summary>
        double CommitStart(DeviceRun run, double now)
        {
            DateTime lct = LastCommit(run);
            if (lct.Year < 2000)
            {
                Pending p = run.Pending;
                return p.Sent != null ? p.SentAt : 0.0;
            }
            double ago = (UtcNow() - AsUtc(lct)).TotalSeconds;
            if (ago < 0) ago = 0;
            return now - ago;
        }

        void RaiseMode(int k, string mode)
        {
            Action<string, string> h = ModeChanged;
            if (h == null) return;
            try { h(_zones[k].Zone.Id, mode); } catch (Exception ex) { Report("mode handler", "mode handler: " + ex.Message); }
        }

        // ------------------------------------------------------------------ debounced memory path

        /// <summary>Render thread. Proposes a desired state; it is written once it has been unchanged for the device's settle time.</summary>
        void Offer(DeviceRun run, DeviceState state, double now)
        {
            if (state == null) return;
            Pending p = run.Pending;
            lock (run.PendingLock)
            {
                if (p.Candidate != null && SameState(run, p.Candidate, state)) { p.Candidate.Dim = state.Dim; p.Candidate.Brightness = state.Brightness; return; }   // still the same wish: keep the settle timer
                p.Candidate = state;
                p.Since = now;
                p.Settle = TimingOf(run).SettleSeconds;
            }
        }

        /// <summary>
        /// Render thread. The device's next hand-over ignores the settle time and both dedups (loop and device); with
        /// nothing new pending, the last state goes out again. A memory write re-renders the table and, on a device the
        /// display blanks (e.g. the reference machine's keyboard), lights the LEDs the platform blanked.
        /// </summary>
        void ForceRewrite(DeviceRun run)
        {
            Pending p = run.Pending;
            lock (run.PendingLock)
            {
                p.Force = true; p.ForceWrite = true;
                if (p.Candidate == null && p.Sent != null) p.Candidate = p.Sent;
            }
        }

        /// <summary>
        /// Render thread. Hands every due state to its device - the due states of the devices of one write group
        /// together (e.g. the reference machine's keyboard and bar controllers: every packet of both first, then the
        /// commits back to back).
        /// </summary>
        void TickPending(double now)
        {
            int due = 0;
            for (int d = 0; d < _devs.Length; d++)
            {
                bool f = false;
                DeviceState s = null;
                // one device at a time here too: its driver's code runs in TakePending (SameAs,
                // HasPrograms - guarded there now as well), and a throw left TickPending - the devices after it lost that
                // frame's hand-over, the ones before it had theirs marked sent without the hand-over below
                try { s = TakePending(_devs[d], now, out f); }
                catch (Exception ex) { DriverFault(_devs[d], "hand-over", ex); }
                _dueState[d] = s; _dueForce[d] = f;
                if (s != null) due++;
            }
            if (due == 0) return;
            for (int d = 0; d < _devs.Length; d++)
            {
                DeviceState s = _dueState[d];
                if (s == null) continue;
                // one device (or write group) at a time: a driver that throws loses its own hand-over, not the others'
                DeviceRun run = _devs[d];
                IWriteGroup g = WriteGroupOf(run);
                int together = 0;
                if (g != null) for (int e = d; e < _devs.Length; e++) if (_dueState[e] != null && ReferenceEquals(WriteGroupOf(_devs[e]), g)) together++;
                if (together >= 2)
                {
                    var runs = new DeviceRun[together];
                    var devices = new ILightingDevice[together];
                    var states = new DeviceState[together];
                    var forces = new bool[together];
                    int n = 0;
                    for (int e = d; e < _devs.Length; e++)
                    {
                        if (_dueState[e] == null || !ReferenceEquals(WriteGroupOf(_devs[e]), g)) continue;
                        runs[n] = _devs[e]; devices[n] = _devs[e].Device; states[n] = _dueState[e]; forces[n] = _dueForce[e]; n++;
                        _dueState[e] = null;
                    }
                    try
                    {
                        for (int i = 0; i < n; i++) ScaleWith(runs[i], states[i]);
                        g.Queue(devices, states, forces);
                        for (int i = 0; i < n; i++) Delivered(runs[i], states[i], now);
                    }
                    catch (Exception ex) { for (int i = 0; i < n; i++) Undelivered(runs[i]); DriverFault(run, "Queue (write group)", ex); }
                }
                else
                {
                    _dueState[d] = null;
                    try { ScaleWith(run, s); run.Device.Queue(s, _dueForce[d]); Delivered(run, s, now); }
                    catch (Exception ex) { Undelivered(run); DriverFault(run, "Queue", ex); }
                }
            }
        }

        /// <summary>
        /// Render thread (Stop's at the exit). The driver took the state: it is what the device holds now, and the candidate
        /// it was is settled - unless a newer one came meanwhile (none can on the render thread).
        /// </summary>
        void Delivered(DeviceRun run, DeviceState s, double now)
        {
            Pending p = run.Pending;
            lock (run.PendingLock)
            {
                if (ReferenceEquals(p.Candidate, s)) { p.Candidate = null; p.Force = false; p.ForceWrite = false; }
                p.Sent = s;
                p.SentAt = now;
                Volatile.Write(ref run.Dim, s.Dim);   // (the state brought its scale: ScaleWith)
            }
        }

        /// <summary>
        /// Render thread. The driver's Queue threw: the state stays the candidate and goes out again at the next frame
        /// (Force: no settle time, and not dropped as "what the device holds" - that is not known now; the driver's own
        /// check stays, it knows what it wrote). Sent stays what the driver took last (CompileLeave blacks out the program
        /// slots that one used). The state counted as sent before Queue ran: one failed hand-over and
        /// an unchanged design was never written until it changed.
        /// </summary>
        void Undelivered(DeviceRun run)
        {
            lock (run.PendingLock) run.Pending.Force = true;
        }

        /// <summary>
        /// Render thread. The device's candidate once it is due (settled, or forced), else null. forceWrite: the device must
        /// write it even when its image is unchanged. The candidate stays pending until the driver took it (Delivered).
        /// </summary>
        DeviceState TakePending(DeviceRun run, double now, out bool forceWrite)
        {
            Pending p = run.Pending;
            forceWrite = false;
            lock (run.PendingLock)
            {
                if (p.Candidate == null) return null;
                // While the device streams, its LEDs show the volatile frames; the table only matters again
                // when the stream ends. And on a device whose commit re-renders the table (TableWriteInterruptsStream)
                // every table write costs the stream: black under a streamed zone - and the reference machine's
                // controllers must then be left alone for 250 ms, so the zone went dark for a quarter of a second
                // there. A profile in Auto mode showed it after every start-up animation: the logo went from
                // "streamed" to a static color, the bar controller's table was rewritten for that one record, and the
                // streamed bar blinked. A table WITHOUT programs cannot fight a stream (nothing in it moves), so
                // while that is what the device holds, the new table waits - keeping its Force and its age - until the
                // stream is over; a zone that is not streamed rides along in the frames with its real colors anyway
                // (AppendZone). Programs in the device DO run under the stream: then the table is written as before.
                // An explicit rewrite (ForceRewrite: the devices the display blanks when a screen-off hold ends and at the
                // wake, a re-apply the stream held back, AfterStreamEnd) always goes out.
                if (!p.ForceWrite && p.Sent != null && !RunsPrograms(run, p.Sent) && run.Streaming && TimingOf(run).TableWriteInterruptsStream)
                {
                    // deferred; a candidate that only asks for what the device holds anyway is dropped here, Force
                    // included (the mode switch set it), so nothing stale goes out when the stream ends
                    if (SameState(run, p.Candidate, p.Sent)) { p.Candidate = null; p.Force = false; }
                    return null;
                }
                bool immediate = p.Force || p.Sent == null;
                if (!immediate && now - p.Since < p.Settle) return null;
                if (!p.Force && p.Sent != null && SameState(run, p.Candidate, p.Sent))
                {
                    SetDim(run, p.Candidate.Dim);
                    p.Candidate = null;   // the user came back to what the device already shows
                    return null;
                }
                forceWrite = p.ForceWrite;
                // a state the device has to write - forced past its dedup, or not the one it
                // holds - is a memory write after any re-apply asked before it (ReapplyAll leaves the device out; a re-apply the
                // stream held back is answered by it). A hand-over whose Queue throws goes out again next frame (Undelivered).
                bool same = !forceWrite && p.Sent != null && SameState(run, p.Candidate, p.Sent);
                if (!same) { run.HandedAt = now; run.ReapplyDeferred = false; }
                p.Candidate.Version = ++_stateVersion;
                return p.Candidate;
            }
        }

        /// <summary>
        /// Stop(): the still-pending candidate of every device, so the last edit is not lost at the exits that keep it
        /// (KeepRunning, None) - one that asks for what the device holds already is left out; the caller hands them over
        /// (HandOver). The driver's SameAs is asked through its guard: asked bare, one that threw left
        /// LeaveDevices before its switch, and every device lost its dark or leave-behind state at that exit (and at every
        /// later one of the session). It handed them over itself, one device after the
        /// other, before every exit - Dark and LeaveBehind too, which write their own state over them at once.
        /// </summary>
        DeviceState[] PendingStates()
        {
            var states = new DeviceState[_devs.Length];
            for (int d = 0; d < _devs.Length; d++)
            {
                DeviceRun run = _devs[d];
                Pending p = run.Pending;
                lock (run.PendingLock)
                {
                    DeviceState s = p.Candidate;
                    if (s == null) continue;
                    if (p.Sent != null && SameState(run, s, p.Sent)) { p.Candidate = null; continue; }
                    s.Version = ++_stateVersion;
                    states[d] = s;
                }
            }
            return states;
        }

        /// <summary>
        /// Stop(), the thread is gone: a test color (SetTestColor) is nothing to leave behind. The app closed from
        /// the tray while Settings showed one would have written THAT color into the keyboard as its "keep running"
        /// design. The zones get their applied designs back before anything is compiled.
        /// </summary>
        void DropTestColor()
        {
            double master; bool any = false;
            var applied = new DeviceDesign[_zoneCount];
            lock (_cfg)
            {
                master = _master;
                for (int k = 0; k < _zoneCount; k++) { if (_test[k] != null) any = true; _test[k] = null; applied[k] = _designs[k]; }
                _devFrames = null;   // a picture by LED id is nothing to leave behind either
            }
            if (!any) return;
            for (int k = 0; k < _zoneCount; k++)
            {
                try { _comp[k].TransitionsEnabled = false; _comp[k].SetDesign(applied[k]); } catch (Exception ex) { Report(_zones[k].Zone.Id + "|design", _zones[k].Zone.Id + ": the design (at the exit): " + ex.Message); }
                _driveDesign[k] = applied[k];
                _lit[k] = Effective(applied[k], master, ScreenLevel);
            }
            foreach (DeviceRun run in _devs) { run.Override = null; ShareBrightness(run, master); }
        }

        /// <summary>
        /// After the thread stopped (Stop; the harness's TestLeave): every device's leave state, all of them made first and
        /// then handed over together (HandOver: the devices of a write group as one pair of writes) - KeepRunning: a device
        /// with a streamed zone gets programs approximating its design (KeepRunningStates); Dark: black (DarkStates);
        /// LeaveBehind: what SetLeaveBehind prepared - black when nothing was; None: nothing more. KeepRunning and None
        /// hand over the states still pending as well, so the last edit is not lost (PendingStates).
        /// Dark and LeaveBehind do not: their state is written over it at once, and handing it first wrote a
        /// pending design - a table the stream had kept back all session (TakePending), the normal design offered when the
        /// shutdown triggers ended - into the controller's flash for nothing: a second write of ~0.45 s within the
        /// session's few seconds (seen in a log: the same bytes committed twice), shown for a moment.
        /// </summary>
        void LeaveDevices(StopMode mode)
        {
            DropTestColor();
            DeviceState[] states;
            switch (mode)
            {
                case StopMode.KeepRunning: states = KeepRunningStates(true); break;
                case StopMode.Dark: states = DarkStates(); break;
                case StopMode.LeaveBehind: states = LeaveBehindStates() ?? DarkStates(); break;   // nothing prepared: dark
                default: states = KeepRunningStates(false); break;
            }
            // forced at Dark and LeaveBehind: while a zone streams, its table is black already and only the last frame is
            // lit — the dedup skipped the "unchanged" dark table and the reference machine's keyboard kept that frame until
            // the power went. A memory write wipes the frame.
            HandOver(states, mode == StopMode.Dark || mode == StopMode.LeaveBehind, "at the exit");
            // an effect whose program or key reaction threw while the keep-running pictures were
            // made (StillBuilder: Compositor.NoteError) is said here - the render thread that says it at a frame has ended
            if (mode == StopMode.KeepRunning) NoteEffectErrors();
        }

        /// <summary>
        /// The keep-running exit's states: a device with a streamed zone gets programs so it keeps animating without the
        /// app (as vendor lighting software does) - its zones that play by themselves already run theirs, and are in the
        /// new state as they are -; every other device its state still pending, if any (PendingStates).
        /// Made first and handed over together by the caller: each device was handed its own as soon as it
        /// was made, and the reference machine's two controllers were written one after the other when the writer had
        /// begun the first before the second came (two commits, ~0.8 s, their programs starting ~0.3 s apart - seen in
        /// three logs), else as a pair (~0.45 s). A streamed device's pending state is
        /// left out: its new one is written over it. streams = false (StopMode.None): what streamed is left as it is.
        /// </summary>
        DeviceState[] KeepRunningStates(bool streams)
        {
            DeviceState[] states = PendingStates();
            for (int d = 0; d < _devs.Length; d++)
            {
                DeviceRun run = _devs[d];
                if (!HasMemory(run)) continue;   // nothing of a device that only takes frames outlives the app
                bool streamed = false;
                foreach (int k in run.Zones) if (streams && _mode[k] == "software") streamed = true;
                // nor does the controller's part of the brightness (DimByScale): what stays behind has the brightness in
                // its own colors and the scale at full - the next power-on, and other lighting software, get no dimmed controller
                // a controller that dims itself keeps its level with the picture it is written with: its picture goes to
                // the driver once more, which writes it only if the level is another one than then
                if (!streamed && run.Dim == 1)
                {
                    if (states[d] == null && DimmedBy(run) != null) lock (run.PendingLock) states[d] = run.Pending.Sent;
                    continue;
                }
                // one device at a time: a driver that throws must not cost the others their leave
                // state - the picture (the effects) and each call to the driver under a guard of its own
                var still = new StillDescription();
                try
                {
                    foreach (int k in run.Zones)
                    {
                        // a zone whose lights are going off with its layers' exits (LeaveGate) is
                        // rendered at the brightness from before until they end - it is off all the same: the app closed
                        // within those seconds wrote the old picture, at full brightness, and the lights stayed on after the
                        // app was gone
                        double b = _leaving[k] ? 0 : _loopBrightness[k];
                        // a zone whose old layers still play their exits (a profile switch, a trigger
                        // firing or ending) held the OLD stack until they ended, the new design waiting, and the still was
                        // built from that - the keyboard kept the profile it had just left. The new
                        // stack is there at once now, the leaving layers beside it: the still is built from the stack as it
                        // settles (StillBuilder: ActiveLayers, EvaluateStatic), which leaves them out
                        still.Zones.Add(b > 0 && _driveDesign[k] != null ? StillBuilder.Build(_comp[k], DimmerOf(_dimmer, k, b), _fGain[k], true) : StillBuilder.Dark(_zones[k].Zone));
                    }
                }
                catch (Exception ex) { Report(run.Label + "|still", run.Label + ": its still picture (at the exit): " + ex.Message); continue; }
                DeviceState state;
                try { state = run.Device.Compile(still); }
                catch (Exception ex) { DriverFault(run, "Compile (at the exit)", ex); continue; }
                if (state == null) continue;
                state.Version = ++_stateVersion;
                states[d] = state;
            }
            return states;
        }

        /// <summary>
        /// The dark exit's states (Windows shutdown / log-off): every device that keeps a memory gets its dark leave state
        /// (DarkLeave) - but one that took it while the session ended dark (WriteSessionLeave)
        /// and has been handed nothing since: it holds that very state, and the same write again would be a second write
        /// of its flash for nothing.
        /// </summary>
        DeviceState[] DarkStates()
        {
            var states = new DeviceState[_devs.Length];
            for (int d = 0; d < _devs.Length; d++)
            {
                DeviceRun run = _devs[d];
                if (!HasMemory(run)) continue;
                DeviceState sent;
                lock (run.PendingLock) sent = run.Pending.Sent;
                if (run.SessionLeave != null && ReferenceEquals(sent, run.SessionLeave)) continue;
                states[d] = DarkLeave(run);
            }
            return states;
        }

        /// <summary>
        /// The leave-behind exit's states: the chosen power-on lighting (SetLeaveBehind), with black programs in the slots
        /// the last states used beyond it, so the device has no old animation to show at boot; null when nothing was
        /// prepared (the caller leaves the devices dark).
        /// </summary>
        DeviceState[] LeaveBehindStates()
        {
            StillDescription[] stills; double[] levels;
            lock (_cfg) { stills = _leaveStills; levels = _leaveLevels; }
            if (stills == null || stills.Length != _devs.Length) return null;
            var states = new DeviceState[_devs.Length];
            for (int d = 0; d < _devs.Length; d++) if (HasMemory(_devs[d])) { SetLevel(_devs[d], levels[d]); states[d] = CompileLeave(_devs[d], stills[d]); }
            return states;
        }

        /// <summary>
        /// A device's dark leave state: black tables, plus black programs in every slot its last states used (CompileLeave),
        /// so the next power-on shows nothing until the app is back (a controller plays its stored programs at boot); null
        /// when its driver gives none or throws.
        /// </summary>
        DeviceState DarkLeave(DeviceRun run)
        {
            var still = new StillDescription();
            foreach (int k in run.Zones) still.Zones.Add(StillBuilder.Dark(_zones[k].Zone));
            return CompileLeave(run, still);
        }

        /// <summary>
        /// The black a zone shows while a session ends dark (BeginSessionEnd): one static black
        /// layer, played the way the zone played when the lights went dark - from the device's memory where it did (Hardware
        /// mode: no stream starts over the programs that memory holds, and the dark leave state ends them), streamed
        /// everywhere else, so that the layers that leave play their exits over it and the zone cross-fades into it.
        /// </summary>
        static DeviceDesign BlackDesign(string mode)
        {
            var prm = new Dictionary<string, object>();
            prm["color"] = "#000000";
            DeviceDesign d = DeviceDesign.Single("static", prm);
            d.Mode = mode == "hardware" ? RenderMode.Hardware : RenderMode.Software;
            AppStore.NormalizeDesign(d);
            return d;
        }

        /// <summary>
        /// Render thread: every zone of the device shows black for the end of the session - its
        /// black in place (BlackDesign), no layer still leaving or entering, no cross-fade under way, no lights-off exits -,
        /// or the device is not connected (its transitions stand still until it is, and nothing shows on it). A zone
        /// without a design shows nothing.
        /// </summary>
        bool ShowsBlack(DeviceRun run)
        {
            if (!Connected(run)) return true;
            foreach (int k in run.Zones)
            {
                if (_black[k] == null) continue;
                if (!ReferenceEquals(_driveDesign[k], _black[k]) || _comp[k].InTransition || _fadeStart[k] >= 0 || _leaving[k]) return false;
            }
            return true;
        }

        /// <summary>Render thread: the other devices of the device's write group that are there show black too (ShowsBlack) - true for a device written alone.</summary>
        bool GroupShowsBlack(DeviceRun run)
        {
            IWriteGroup g = WriteGroupOf(run);
            if (g == null) return true;
            foreach (DeviceRun other in _devs)
                if (!ReferenceEquals(other, run) && other.Present && ReferenceEquals(WriteGroupOf(other), g) && !ShowsBlack(other)) return false;
            return true;
        }

        /// <summary>
        /// Render thread, while a session ends dark, in place of the frame's other memory hand-overs:
        /// a device whose zones all show black now - with the other devices of its write group,
        /// written as a pair - gets its dark leave state at once, forced: what Stop(StopMode.Dark) writes, so the next
        /// power-on starts dark even when Windows ends the app before it stops the loop, and that Stop has nothing more to
        /// write (DeviceRun.SessionLeave). A device whose zones still play exits or the cross-fade waits for them - a memory
        /// write under the stream would blank it for a moment. The state is made once for a dark (SessionDone): a driver
        /// that gives none, or throws, is tried again by Stop. SessionEndWritten once every device that is there shows black
        /// and every one of them that keeps a memory has been handed its state.
        /// </summary>
        void WriteSessionLeave(double now, long version)
        {
            var states = new DeviceState[_devs.Length];
            bool any = false, all = true;
            for (int d = 0; d < _devs.Length; d++)
            {
                DeviceRun run = _devs[d];
                if (!run.Present) continue;
                if (!ShowsBlack(run)) { all = false; continue; }
                if (run.SessionDone || !HasMemory(run)) continue;
                if (!GroupShowsBlack(run)) { all = false; continue; }
                run.SessionDone = true;   // (handed in this frame below: it counts as written from this frame on)
                states[d] = DarkLeave(run);
                if (states[d] != null) any = true;
            }
            if (any)
            {
                bool[] handed = HandOver(states, true, "at the end of the session");
                for (int d = 0; d < _devs.Length; d++)
                {
                    if (!handed[d]) continue;
                    DeviceRun run = _devs[d];
                    run.SessionLeave = states[d];
                    run.HandedAt = now; run.ReapplyDeferred = false;
                    // what the black offered meanwhile is in the memory now: nothing of it is pending any more
                    lock (run.PendingLock) { run.Pending.Candidate = null; run.Pending.Force = false; run.Pending.ForceWrite = false; }
                }
            }
            if (all) Interlocked.Exchange(ref _sessionWrittenVersion, version);
        }

        /// <summary>A device's leave state (CompileLeave), or null when its driver gives none or throws (one device at a time).</summary>
        DeviceState CompileLeave(DeviceRun run, StillDescription still)
        {
            try
            {
                DeviceState s = run.Device.CompileLeave(still, run.Pending.Sent);
                if (s != null) s.Version = ++_stateVersion;
                return s;
            }
            catch (Exception ex) { DriverFault(run, "CompileLeave", ex); return null; }
        }

        /// <summary>
        /// Hands states (null = none for that device) to the devices that are there, forced or not - the devices of a write
        /// group together, as one sequence of writes (every packet first, then the commits back to back) -, and returns
        /// which devices took theirs (Delivered: it is what they hold now). One device (or write group) at a time: a
        /// driver that throws must not cost the others their state (when: the moment, for its line).
        /// The leave states of Dark and LeaveBehind went out this way alone; the keep-running exit and the pending
        /// states handed each device its own.
        /// </summary>
        bool[] HandOver(DeviceState[] states, bool force, string when)
        {
            var handed = new bool[_devs.Length];
            var done = new List<IWriteGroup>();
            double now = Now();
            for (int d = 0; d < _devs.Length; d++)
            {
                DeviceRun run = _devs[d];
                if (states[d] == null || !IsPresent(run)) continue;
                IWriteGroup g = WriteGroupOf(run);
                if (g != null && done.Contains(g)) continue;
                try
                {
                    if (g == null)
                    {
                        ScaleWith(run, states[d]);
                        run.Device.Queue(states[d], force);
                        handed[d] = true;
                        Delivered(run, states[d], now);
                        continue;
                    }
                    done.Add(g);
                    var members = new List<int>();
                    for (int e = d; e < _devs.Length; e++)
                        if (states[e] != null && ReferenceEquals(WriteGroupOf(_devs[e]), g) && IsPresent(_devs[e])) members.Add(e);
                    var devices = new ILightingDevice[members.Count];
                    var list = new DeviceState[members.Count];
                    var forces = new bool[members.Count];
                    for (int i = 0; i < members.Count; i++) { devices[i] = _devs[members[i]].Device; list[i] = states[members[i]]; forces[i] = force; ScaleWith(_devs[members[i]], list[i]); }
                    g.Queue(devices, list, forces);
                    foreach (int e in members) { handed[e] = true; Delivered(_devs[e], states[e], now); }
                }
                catch (Exception ex) { DriverFault(run, (g == null ? "Queue (" : "Queue (write group, ") + when + ")", ex); }
            }
            return handed;
        }
    }
}
