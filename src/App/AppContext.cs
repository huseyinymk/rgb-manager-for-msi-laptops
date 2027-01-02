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
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32;
using RgbManagerForMsiLaptops.Core;
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// Composition root of the application: owns the store, the packages, the lighting devices (recognised at the
    /// start, looked at by the device watch) and the render loop, and exposes the profile / design / animation
    /// operations that pages, the tray icon, the hotkeys and the command server share.
    ///
    /// Designs: a device page edits a working copy of its zone's design and pushes it as that zone's EDIT design
    /// (SetEditDesign(zoneId, …)) — shown on screen, sent to the hardware only while live preview is on. CommitDesign
    /// applies it (the loop drives the hardware with it, the profile file is written) and DiscardEdit drops it.
    ///
    /// Triggers: the designs hold trigger layers (Layer.IsTrigger) whose children show while the trigger
    /// is active. This class feeds the TriggerEngine with the machine's state (power, battery, screen, session,
    /// idle time, the foreground and the running programs, the network, the CPU load, the clock) and with the
    /// events that happen (the start, a shutdown, the charger, the brightness keys, an unlock…), and hands the
    /// loop the ids of the active triggers whenever they change. Every change of a flag, of a design or of the
    /// profile re-evaluates; a run that ends by itself is re-evaluated by a timer armed for that moment.
    ///
    /// Threading: construct and call the public methods on the UI thread. The timers (auto-save, resume, due, idle, the network,
    /// battery, processes, clock and sensors, attention, the start-up poll and its report, the screen-off heartbeat,
    /// the rescan and the start's look for late controllers, the schedule's, the shuffle, the look at the screen's
    /// brightness, the session end's safety time) run on thread-pool threads. The three that act for the user - the
    /// schedule's entries and the shuffle, which apply profiles and settings, and the main brightness that follows the
    /// screen - run that work on the UI thread through OnUi, that is UiInvoke (set by MainForm); before MainForm sets it
    /// they run inline, and from then until the window has its handle MainForm keeps them and runs them once it has one.
    /// The others do their work on their own thread: auto-save saves, resume and the rescan look for the devices again,
    /// the heartbeat and the report write log lines; the ones that watch a condition (due, idle, the network, battery,
    /// processes, clock and sensors, attention) re-evaluate the triggers there, and the start-up poll starts the start-up
    /// triggers' clocks there; the session end's safety time - no WM_ENDSESSION came within a
    /// minute of the query (OnSessionSafety) - gives the normal lighting back there (CancelSessionEnd: the loop takes it
    /// from any thread) and hands the automation's catch-up to the UI thread (OnUi: CatchUpAutomation). So
    /// TriggersChanged comes on any thread, as DevicesChanged comes on the device watch's (or a rescan's): their
    /// subscribers marshal to the UI thread themselves.
    /// </summary>
    public class RgbAppContext : IDisposable
    {
        // the Run value is the app's name, from its one constant
        public const string AutostartValueName = Installer.AppName;
        const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";

        readonly AppStore _store;
        readonly IList<string> _startPaths;                 // the HID interfaces of the start's enumeration (the drivers get them: DriverHost.HidPaths)
        readonly DeviceWatch _watch;                        // the devices' presence and status, looked at every quarter second (OnDeviceChanged)
        Timer _rescanTimer;                        // ScheduleRescan: one rescan after a storm of device changes
        Timer _arrivalTimer;                       // WatchArrivals: the first minute, a rescan every 2 s while a controller of the zones is missing
        System.Diagnostics.Stopwatch _arrivalWatch;
        const int ArrivalPollMs = 2000, ArrivalWatchMs = 60000;
        bool _rescanReapply;                       // ...and a re-apply after it: the user asked for the rescan (under _lock)
        DateTime _rescanAskedAt;                   // ...the first of those asks (UTC, under _lock): RenderLoop.Reapply's moment
        readonly RenderLoop _loop;
        readonly object _lock = new object();
        string _profileName;
        Profile _profile;                          // the active profile (designs with their triggers): what gets saved
        readonly TriggerEngine _triggers;          // decides which triggers are active (under _lock)
        readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();   // the triggers' monotonic clock
        HashSet<string> _activeGroups = new HashSet<string>();   // ids of the triggers the loop is driving with right now
        List<string> _activeNames = new List<string>();          // their labels, for the status texts
        bool _screenOffActive;                     // a screen-off trigger is active (the keep-alive mode, the heartbeat)
        bool _screenOff, _locked;                  // condition flags fed to the trigger snapshot
        DateTime _unlockedUtc = DateTime.MinValue; // the session's last unlock (UTC; MinValue = none since the app started): AfterLedKeeper
        bool _lidClosed;                           // lid switch (logged with the screen-off lines: a closed lid switches the lighting off by itself)
        bool _onAc = true;                         // last known power source (PBT_APMPOWERSTATUSCHANGE)
        int _batteryPercent = -1;                  // last known charge (-1 = no battery / unknown)
        bool _charging, _fullFired;                // the battery is being charged; "battery full" was raised for this charge
        // the windows whose taskbar button flashes and has not been answered yet, with the bare name of their
        // program and the tick they were first seen at - told by the main window's shell hook (NoteAttention)
        readonly Dictionary<IntPtr, KeyValuePair<string, long>> _attention = new Dictionary<IntPtr, KeyValuePair<string, long>>();
        Timer _attentionTimer;
        const int AttentionMaxMs = 30 * 60 * 1000;   // a flash nobody answered is forgotten after half an hour
        string _foregroundExe;                     // exe name of the foreground window (ForegroundWatcher); null = not known, or nothing listens
        HashSet<string> _running;                  // bare names of the running processes (polled while a trigger names a program), null = not watched
        bool _wifiUp, _networkUp;                  // network state: read at the start, at NetworkChange's events, when a profile asks for it and every 30 s while it does (_networkTimer) - not at every evaluation
        readonly HashSet<string> _pendingEvents = new HashSet<string>();   // events since the last evaluation
        bool _startupPending;                      // the start-up event fired, its clock waits for the zones' devices (PollStartup)
        // the app's start (under _lock): the constructor - the schedule's catch-up runs in it - and
        // what RunAsStart runs (the start's commands, the first look at the program in front). A profile applied then is
        // the profile the app starts with, and its start-up triggers fire (ApplyProfile)
        bool _inStart;
        bool _idleFast;                            // the idle watch ticks every second (an idle trigger is active)
        Timer _batteryTimer;                       // polls the charge while a trigger asks about the battery
        readonly PowerAwake _awake = new PowerAwake();   // keeps the laptop awake with the screen dark for the screen-off triggers
        Timer _screenOffTimer;                     // heartbeat log while a screen-off trigger plays
        long _screenOffStart;                      // Ticks.Now when the screen went off
        long _screenOffFrames0, _screenOffFailed0; // the main device's frames sent / refused up to that moment
        DateTime _screenOffUtc;                    // when the screen-off layers were applied (timing of frames / commits in the heartbeat)
        int _screenOffTicks;                       // heartbeat ticks (1 s each) since then
        double _shutdownEndsAt = -1;               // the triggers' clock (Clock) when the shutdown layers are over and the lights dark (BeginShutdownTriggers), -1 = none
        bool _sessionEnding;                       // (under _lock) shutdown triggers play for the end of a Windows session: the loop knows them (RenderLoop.BeginSessionEnd)
        Timer _sessionSafety;                      // (under _lock) …and the normal lighting comes back when no WM_ENDSESSION came within SessionEndSafetyMs (OnSessionSafety)
        bool _dirty;
        Timer _saveTimer;
        // The writes of the active profile (SaveCurrentProfile - the autosave's on a pool thread
        // among them: AutoSave) and a profile's delete and rename, one at a time; taken before _lock, never inside it. An
        // autosave that had looked at _dirty a moment before wrote the profile just deleted back into its file - it was on
        // the lists again -, or the one just renamed under its old name: a second file of the same profile.
        readonly object _saveGate = new object();
        Timer _resumeTimer;
        DateTime _wokeAt = DateTime.MinValue;      // the wake-up the resume timer's work is for: its first sign (UTC, WakeMoment; under _lock), MinValue = none
        DateTime _suspendedAt = DateTime.MinValue, _displayOnAt = DateTime.MinValue;   // the last suspend and display-on notifications (UTC, under _lock): WakeMoment
        Timer _dueTimer;                           // re-evaluates the triggers when a run ends or the next pass starts
        Timer _startupCapTimer;                    // polls (30 ms) until the start-up clock can start: the devices there, a memory write, calm streams - or a cap
        const int StartupCapMs = 20000;            // a controller that never comes
        const int StartupWriteCapMs = 2500;        // the devices are there but no memory write was seen
        System.Diagnostics.Stopwatch _startupWatch;   // the start-up wait's clock (what it has seen: _startupWait)
        // ... AND the streams calm: the first seconds of the machine's start-up (a boot, a sign-in: SignInClock) are
        // restless - at one boot the start-up sweep played and was never seen -, and a lighting program of the
        // packages' lists that has just started may talk to the controllers for a while (OtherLightingSoftware);
        // RenderLoop's stream watch tells when the frames get through quickly again. The values below were chosen at that
        // boot, and stay as they are. They were chosen against the retries half a second apart in MSI Center's Mystic Light
        // log (0.96 s the longest pause between two). Its LEDKeeper was then shown to write the keyboard
        // controller at every sign-in - whether it cost that sweep is not known -; the app follows it
        // (ConfigureLedKeeper).
        const int StartupCalmMs = 150;             // a normal start: a handful of frames that went out fast
        const int StartupCalmBootMs = 1500;        // the machine or a lighting program is starting too
        const int StartupCalmCapMs = 12000;        // streams that never calm down at such a start
        const int StartupCalmCapShortMs = 1500;    // ...and at a normal start
        // the render loop's start-up hold lets go by itself only after the app's longest wait -
        // a controller connected at the last moment of StartupCapMs, its first memory write's cap, the streams' longer calm
        // cap - and a second to spare: the loop's own 25 s were shorter, and at a controller that came late to restless
        // streams the start-up layers showed from half-way through until ArmStartup started them from T = 0
        const double StartupHoldSeconds = (StartupCapMs + StartupWriteCapMs + StartupCalmCapMs + 1000) / 1000.0;
        volatile int _startupCalmNeedMs = -1;      // -1 = not known yet (the constructor asks once): the longer one
        Timer _idleTimer;                          // looks at the seconds since the last input while a trigger asks about idleness
        Timer _processTimer;                       // polls the process list while a trigger names a program
        Timer _clockTimer;                         // re-evaluates every 5 s while a trigger has a time range or a CPU threshold
        Timer _networkTimer;                       // reads the network state every 30 s while a trigger asks about it: a change NetworkChange did not tell
        Timer _sensorTimer;                        // re-evaluates every 2 s while a trigger asks about the microphone, the camera, the GPU or a signal driver's readings (temperatures, fans, the fan boost, the performance mode)
        int _modifiers;                            // the modifier keys held down right now (TriggerKinds.Mod* bits), from the window's key listener
        double _lastBrightnessEvent = -1;          // main brightness at the last brightness event (-1 = none yet)
        Timer _shuffleTimer;                       // profile shuffle
        readonly Scheduler _scheduler;
        bool _shutdown;
        readonly PackageStore _packages;                    // the packages in use: built in and the user's

        /// <summary>The packages in use: the ones built into the exe and the user's (validated).</summary>
        public PackageStore Packages { get { return _packages; } }
        Profile _triggerView, _triggerSource;      // TriggerProfile(): the active profile without the zones this laptop does not have
        List<DeviceDesign> _triggerDesigns;         // …and the designs it was made of (a committed design is a new object)
        readonly NetworkAvailabilityChangedEventHandler _netAvailHandler;
        readonly NetworkAddressChangedEventHandler _netAddressHandler;
        double _lastBrightness = 1.0;              // brightness to come back to after "lights off"
        // automation
        readonly HashSet<object> _dirtyPages = new HashSet<object>();
        string _userProfile;                       // the profile the user chose (restored when an app rule ends)
        string _autoProfile;                       // profile applied by an app rule, or null
        string _lastForeground;                    // the last program told, also when nothing listens any more (LastForegroundApp)
        string _missingRuleLogged;                 // the missing profile of an app rule that was reported in the log (once per name, not per window switch)
        Random _shuffleRnd;

        /// <summary>Raised after the active profile changed (applied, saved as, renamed, deleted).</summary>
        public event Action ProfileChanged;
        /// <summary>Raised after the main brightness changed (live and on commit).</summary>
        public event Action BrightnessChanged;
        /// <summary>Raised after CommitDesign stored a device design (pages that show it refresh).</summary>
        public event Action<string> DesignChanged;   // the zone id
        /// <summary>Raised after the set of active triggers changed (a run ended, the screen went off, a game started…) - or a sequence moved to its next step or ended (the pages' texts of what plays now). Any thread.</summary>
        public event Action TriggersChanged;
        /// <summary>Raised after a custom animation was saved or deleted.</summary>
        public event Action AnimationsChanged;
        /// <summary>Raised after a settings change made by the app itself (hotkey / command / schedule), so the pages refresh.</summary>
        public event Action SettingsChanged;
        /// <summary>What the system refused of the hotkeys, in words for the user ("" for nothing): SystemWatch's.</summary>
        public Func<string> HotkeyNote = () => "";

        /// <summary>Marshals an action to the UI thread (set by MainForm; one that comes before the window's handle waits for it). Null before the window is made: the action runs inline.</summary>
        public Action<Action> UiInvoke;

        public RgbAppContext()
        {
            _inStart = true;   // until the end of the constructor: see _inStart
            // the data lives in %LOCALAPPDATA%\<app name> (AppStore.DefaultDataDir); only the installed copy gets this far (no portable mode;
            // a test copy = --ui-shots, with temporary data; a development run = --dev, with a folder of its own beside the installed copy's)
            _store = new AppStore(UiTest.Enabled ? UiTest.DataDir : DevRun.Enabled ? DevRun.DataDir : null);
            ShortcutGuideEffect.KeyOfLetter = KeyLayouts.KeyOfLetter; ShortcutGuideEffect.Layout = KeyLayouts.InFront;
            _store.NameOrder = L.Compare;   // the lists of profiles and animations in the language's order, as the effect list
            if (UiTest.Enabled) { if (!UiTest.InTerminal) _store.Settings.SetupDone = true; _store.Settings.LivePreview = true; }   // --ui-shots: fresh temporary data, straight to the pages
            _store.Log("---- application start ---- (" + (DevRun.Enabled ? "development run (--dev)" : Updates.Installed ? "installed copy" : "test copy") + ", v" + Installer.Version + ", data: " + _store.DataDir + ", language: " + (L.Code.Length == 0 ? "en" : L.Code) + ")");

            // no effect plug-ins any more: until then every *.dll in the data folder's plugins folder was loaded
            // here as effects - a second, undocumented way of bringing code into the app beside the drivers, which come
            // compiled into the exe (the modular design's rule), and the security point (an elevated app, a
            // folder the user can write to). A new effect comes compiled into the exe, as a driver does.
            if (!string.IsNullOrEmpty(EffectRegistry.DiscoveryError)) _store.Log("Effects: " + EffectRegistry.DiscoveryError);

            AppSettings s = _store.Settings;

            // the packages: the ones built into the exe and the user's in the data folder (data only, validated;
            // a broken one is left out and the log says why)
            _packages = PackageStore.Load(System.IO.Path.Combine(_store.DataDir, "packages"));
            foreach (Sentence err in _packages.Errors) _store.Log("Packages: " + err.Text);   // the log in English (the page shows them translated)
            _store.Log("Packages: " + _packages.All.Count + " (" + string.Join(", ", _packages.All.Select(pk => pk.Id + " " + pk.Version + (pk.Source == PackageSource.User ? " user" : "")).ToArray()) + ")");
            Readings.Use(_packages);   // the readings they bring beside the standard ones, before a driver, a trigger or a page asks for one
            CarryOverFormerIds(_store.Settings);

            // the signal sources: Windows' own readings (built into the engine), then the signal drivers of the packages -
            // found in the exe like the light drivers (SignalDrivers), read-only
            SignalBus.Register(new SystemSignals());
            // a made-up machine of the shots (--ui-machine) has none of this machine's signal sources: their
            // readings are not there, and the pages show what they offer without them - but for the signal drivers
            // --ui-machine driver:<id> names (a signal driver's author had no run that made theirs)
            string[] namedSignals = UiTest.Enabled && UiTest.Machine.Length > 0 ? UiTestDrivers() : null;
            if (!(UiTest.Enabled && UiTest.Machine.Length > 0) || namedSignals != null)
            {
                foreach (ISignalDriver d in SignalDrivers.Load(_packages, delegate(string line) { _store.Log("Signal drivers: " + line); }))
                {
                    // its id read once, guarded: the line of a driver whose member threw asked it bare,
                    // in the catch below - one whose Id threw too ended the app's start
                    string id = SignalDrivers.SafeId(d);
                    if (namedSignals != null && Array.IndexOf(namedSignals, id) < 0)
                    {
                        var unused = d as IDisposable;
                        if (unused != null) { try { unused.Dispose(); } catch { } }
                        continue;
                    }
                    SignalBus.Register(d);
                    // what a driver has to say at the start (an EC map it could not read), and the options
                    // the settings keep for it (e.g. the msi-ec driver: the Fn lock register the old indicator probe
                    // learned) - by the optional interfaces, never by the driver's type
                    try
                    {
                        // the options first: a driver's notes may be about them (msi-ec: a Fn lock bit
                        // out of 0..7, which it does not take)
                        var options = d as IDriverOptions;
                        if (options != null)
                        {
                            Dictionary<string, object> mine;
                            options.SetOptions(s.DriverOptions != null && s.DriverOptions.TryGetValue(id, out mine) && mine != null
                                ? new Dictionary<string, object>(mine, StringComparer.Ordinal) : new Dictionary<string, object>(StringComparer.Ordinal));
                        }
                        var notes = d as IStartNotes;
                        if (notes != null && notes.StartNotes != null) foreach (string n in notes.StartNotes) _store.Log("Signal drivers: " + id + ": " + n);
                    }
                    catch (Exception ex) { _store.Log("Signal drivers: " + id + ": " + ex.Message); }
                }
            }

            // which controllers this laptop has, known before the first page, the first trigger evaluation and
            // the first frame: one enumeration, nothing is opened. The drivers get it with their host (HidPaths: e.g.
            // the SteelSeries drivers' hub marks its controllers present from it and its writer thread connects them
            // right after)
            List<HidInfo> hids = new List<HidInfo>();
            MachineIdentity machine;
            if (!UiTest.Enabled)
            {
                try
                {
                    List<string> paths = HidDevice.EnumeratePaths();
                    _startPaths = paths;
                    // what the HID interfaces are - read-only queries, a few ms in all (29 interfaces: 5 ms)
                    hids = HidInfo.Scan(paths);
                }
                catch (Exception ex) { _store.Log("Device enumeration: " + ex.Message); }
                machine = MachineIdentity.Read();
            }
            else
            {
                // the UI shots touch no hardware. Without --ui-machine they picture the reference machine: the laptop the
                // built-in device packages were made on (UiTestReferenceMachine) - its controllers, as their drivers'
                // match lists describe them, and its board code - and recognition takes the very path it takes on it.
                // --ui-machine keyboard-only: a laptop with the reference machine's keyboard controller alone, on a board
                // no package names (a laptop without the bar and logo controller)
                // --ui-machine simulator: no HID controller at all - its one lighting device is the simulator, known by its
                // device key (BuildZones expects it), on a board no package names
                // --ui-machine none: a laptop with no controller the app knows - no HID interface a driver takes
                // --ui-machine unknown: the same, with an interface of a maker's own making that is nobody's here
                // --ui-machine partly-known: that interface beside the reference machine's keyboard controller
                // --ui-machine driver:<id>[,<id>…]: a development machine with a controller of each named light
                // driver - the interface its first match entry describes, or, for a driver without a match list (one
                // that simulates its device), its device key (UiTestDrivers) - on a board no package names: the pages,
                // the Hardware tab, the LED mapping tool and the test bench of a new driver, without its hardware
                bool keyboardOnly = UiTest.Machine == "keyboard-only";
                bool simulator = UiTest.Machine == "simulator", none = UiTest.Machine == "none", unknown = UiTest.Machine == "unknown", partly = UiTest.Machine == "partly-known";
                string[] named = UiTestDrivers();
                MachineIdentity reference;
                List<string> referenceDrivers = UiTestReferenceMachine(out reference);
                List<string> drivers = named != null ? new List<string>(named) : simulator || none || unknown ? new List<string>()
                    : keyboardOnly || partly ? referenceDrivers.GetRange(0, Math.Min(1, referenceDrivers.Count)) : referenceDrivers;
                foreach (string id in drivers)
                {
                    Package dp = _packages.Find(id);
                    if (dp != null && dp.Type == PackageTypes.SignalDriver) continue;   // made with the signal sources
                    if (dp == null || dp.Type != PackageTypes.LightDriver) { _store.Log("UI shots: --ui-machine names \"" + id + "\", which is neither a light driver nor a signal driver package"); continue; }
                    HidInfo h = DeviceManager.HidOf(dp);
                    if (h != null) hids.Add(h);
                    else _uiMadeUpDrivers.Add(dp);   // no match list (simulated, or it finds its own): a made-up controller (BuildZones)
                }
                if (unknown || partly)
                {
                    var h = new HidInfo { Path = "made-up:unknown", Interface = 1 };
                    h.SetIds(0xF055, 0x0001, 0x0100); h.SetCaps(0xFF89, 0x0010, 0, 65, 65);
                    hids.Add(h);
                }
                machine = named != null ? UiTest.Answering && LaptopOf(named[0]) is MachineIdentity laptop ? laptop : MachineIdentity.Of("DEV-0001", "Development machine", "DEV")
                        : simulator ? MachineIdentity.Of("SIM-0001", "Simulated machine", "SIM")
                        : none || unknown ? MachineIdentity.Of("NB-0000", "Some other laptop", "")
                        : keyboardOnly ? MachineIdentity.Of("NB-0001", "A laptop with a keyboard controller only", "NB") : reference;
            }
            // which controllers the next boot waits for: recognition below adds every controller found now to
            // SeenDevices (a controller there from the first enumeration counts too - once it noted only the ones that came
            // later), and the device watch adds the ones that come later (OnDeviceChanged)

            List<LightingZone> zones = BuildZones(hids, machine, s);
            // the other programs known to drive the same controllers, as the driver packages list them -
            // of this machine's controllers only, now that recognition knows them (OtherSoftwareOf) -,
            // and the ones that read the same sources as the signal drivers in use, named apart (ReadersOf)
            OtherLightingSoftware.Configure(OtherSoftwareOf(_setup != null ? _setup.Choices : null), ReadersOf(SignalBus.Drivers));
            // only now, after recognition (BuildZones -> ZoneInfo.SetCurrent): the profile a fresh installation gets depends on
            // this machine's zones (DefaultProfile) - LoadProfileOrFallback below makes it
            _store.TakeOverStarter();
            // the devices' presence and status as they are now: the watch started at the end of the constructor
            // reports whatever changed since (a controller that shows up while the app is still being made is not missed)
            _watch = new DeviceWatch(zones.ConvertAll(lz => lz.Device));
            // a zone shown for the first time gets the color correction of its device package (its maker's values, e.g.
            // the reference keyboard's: red 40 %, green 63 %, blue 100 %); after that the user's value stays
            bool newZone = false;
            foreach (LightingZone lz in zones) if (s.SeeZone(lz.Zone)) newZone = true;
            if (newZone) _store.SaveSettings();   // (it never throws: AppStore.SaveSettings, as at every call here)
            // Get, not GetOrDefault (here and for the trigger engine below): an unresolved effect id must leave the layer
            // out (the Compositor skips a null and the device page says so). GetOrDefault substitutes the static red
            // default, which would paint a profile made by another version of the app (an effect this one does not have)
            // solid red and flash-commit it as a hardware design.
            _loop = new RenderLoop(zones, s, EffectRegistry.Get);
            if (UiTest.Enabled) _loop.TransitionsWaitForDevice = false;   // no hardware in the shots: entrance / exit animations must not wait for a device
            // the stream watch's lines; raised on the render thread, and naming the other programs lists the processes: not there
            _loop.Note += delegate(string line) { ThreadPool.QueueUserWorkItem(delegate { try { _store.Log(line + " (other lighting software: " + OtherLightingSoftware.Running() + ")"); } catch { } }); };
            // what the loop catches - the first failure of each member of each device's driver, an effect
            // that throws - goes into the log too (Diagnostics shows the last one as "Render error"); the loop's thread does
            // not wait for the file
            _loop.Fault += delegate(string line) { ThreadPool.QueueUserWorkItem(delegate { try { _store.Log("Render loop: " + line); } catch { } }); };
            _deviceFaultLog = delegate(string line) { ThreadPool.QueueUserWorkItem(delegate { try { _store.Log("Devices: " + line); } catch { } }); };   // (the app's own guards: DeviceFault)
            _triggers = new TriggerEngine(EffectRegistry.Get);
            _triggers.ZoneResolver = _loop.ResolverOf;   // what a zone cannot show has no exit to play and no pass to wait for
            // a zone whose device takes no stream plays everything from its memory: there a sequence
            // stands on its first step and an "every…" trigger does not tick, as in Hardware mode - each step or tick would be
            // a write to that memory. The answer is for the design the engine walks, on every zone that shows it
            // (StreamsWhereShown: a design two zones show is walked once).
            _triggers.ZoneStreams = StreamsWhereShown;
            ApplyColorCorrection();

            Profile p = LoadProfileOrFallback(s.ActiveProfile);
            _profile = p;
            _profileName = p.Name;
            _userProfile = p.Name;
            if (!string.Equals(s.ActiveProfile, p.Name, StringComparison.Ordinal)) { s.ActiveProfile = p.Name; _store.SaveSettings(); }
            _loop.SetProfile(p);
            _loop.SetMasterBrightness(p.MasterBrightness);
            if (p.MasterBrightness > 0.05) _lastBrightness = p.MasterBrightness;
            _lightsOff = p.MasterBrightness <= 0.005;
            _lastBrightnessEvent = p.MasterBrightness;
            _loop.SetLivePreview(s.LivePreview);
            // the engine's one battery reader; refused, its answer is the start's guess: on the mains, no charge known
            if (!SystemStats.ReadPower(out _onAc, out _batteryPercent, out _charging)) _store.Log("Power: Windows did not report the power status at the start (taken as on the mains)");
            _fullFired = _onAc && !_charging;   // already full at the start: no "battery full" event for it
            ReadNetwork(false);
            // the machine's own start-up - a boot, or a sign-in a moment ago (SignInClock) - or a lighting program
            // of the packages' lists that has just started: the start-up clock then waits longer for calm streams (PollStartup).
            // Asked before the first frame. Until then only a start with a lighting program running counted - MSI's on the
            // reference machine, which the log said "may write its own effect to the controllers" (OtherLightingSoftware).
            // (Once the loop wrote the controllers' memory again 10 s and 45 s after a start like this; that was taken
            // out: a fixed time does not know when the program that darkens them runs - MSI's LEDKeeper, which
            // the app follows instead: ConfigureLedKeeper)
            string machineWhy = null, programWhy = null;
            bool machineStarting = !UiTest.Enabled && SignInClock.StartingUp(out machineWhy);
            bool programStarting = !machineStarting && OtherLightingSoftware.StartedRecently(out programWhy);
            _startupCalmNeedMs = machineStarting || programStarting ? StartupCalmBootMs : StartupCalmMs;
            // the start-up triggers fire first; they are evaluated BEFORE the first frame so a device's first memory
            // write already is the start-up design and the normal lighting follows once they end. A trigger in the
            // design is reason enough: the separate "play the start-up animation" setting is gone - whoever
            // does not want it switches the trigger layer off or removes it
            if (TriggerProfile().HasCondition(TriggerKinds.Startup)) BeginStartup();
            ConfigureWatches();
            ConfigureLightKey();       // the keyboard's light key taken when the setting says so; before the first frame, which knows then who dims
            _loop.Start();

            _netAvailHandler = OnNetworkAvailabilityChanged;
            _netAddressHandler = OnNetworkAddressChanged;
            try { NetworkChange.NetworkAvailabilityChanged += _netAvailHandler; NetworkChange.NetworkAddressChanged += _netAddressHandler; }
            catch (Exception ex) { _store.Log("NetworkChange: " + ex.Message); }
            UpdateAwake();
            _scheduler = new Scheduler(this);
            _scheduler.Rearm(true);
            RearmShuffle();
            ApplyProcessPriority();
            if (!UiTest.Enabled) SyncAutostartMode();
            _store.Log("Rights: " + (Installer.IsElevated ? "administrator" : "normal") + (s.RunAsAdmin ? " (run as administrator is on)" : "") + ", priority " + (s.HighPriority ? "high" : "normal"));
            string others = OtherLightingSoftware.Running();
            if (others != "none")
                _store.Log("Other lighting software running: " + others + " (the driver packages name it as a program that drives the same controllers; this app does not interfere with it)");
            if (machineStarting || programStarting)
                _store.Log("Start-up: " + (machineStarting ? machineWhy : programWhy) + " - the start-up animation waits until the streams have been calm for " + (StartupCalmBootMs / 1000.0).ToString("0.0", CultureInfo.InvariantCulture) + " s");
            // the programs the signal drivers' packages name: named, not waited for
            string readers = OtherLightingSoftware.RunningReaders();
            if (readers != "none") _store.Log("Other software reading the same sources running: " + readers + " (named by the signal drivers' packages; it does not drive the lighting controllers, and the start-up animation does not wait for it)");
            // the devices' presence and status for the window and the triggers (OnDeviceChanged), every quarter second through
            // the contract's own members - at first the SteelSeries hub's event, which reached the app for its two
            // controllers only
            _watch.Changed += OnDeviceChanged;
            _watch.Start();
            WatchArrivals();
            ConfigureScreenFollow();   // the main brightness follows the screen when the setting says so
            ConfigureLedKeeper();      // MSI's LEDKeeper followed when the setting says so
            SignalBus.SignalEvent += OnSignalEvent;   // a driver's "changed at once" reaches the triggers and the loop
            lock (_lock) _inStart = false;   // the rest of the start goes through RunAsStart
        }

        /// <summary>
        /// Runs a as part of the app's start - Program's start commands ("--profile" given to a
        /// fresh start), the window's first look at the program in front (an app rule for it): a profile it applies is the
        /// profile the app starts with, and its start-up triggers fire (ApplyProfile) - the same profile as the one in
        /// effect too. The start event was taken by the first evaluation and a switch reset the engine: a profile applied
        /// then never played its start-up animation (seen: "Profile applied: Rainbow", then "0 trigger(s)
        /// started" - with the schedule's catch-up, which runs in the constructor, as well). UI thread.
        /// </summary>
        public void RunAsStart(Action a)
        {
            if (a == null) return;
            bool was;
            lock (_lock) { was = _inStart; _inStart = true; }
            try { a(); }
            finally { lock (_lock) _inStart = was; }
        }

        /// <summary>Process priority class from the settings (High keeps the lighting smooth while a game loads every core). Any thread.</summary>
        public void ApplyProcessPriority()
        {
            if (!OperatingSystem.IsWindows()) return;   // (Linux: a higher priority is the administrator's; the switch is Windows' alone)
            try
            {
                var pc = Settings.HighPriority ? System.Diagnostics.ProcessPriorityClass.High : System.Diagnostics.ProcessPriorityClass.Normal;
                using (var p = System.Diagnostics.Process.GetCurrentProcess()) if (p.PriorityClass != pc) p.PriorityClass = pc;
            }
            catch (Exception ex) { _store.Log("Process priority: " + ex.Message); }
        }

        /// <summary>
        /// Installed copy: keeps the autostart entries in the shape "Run as administrator" asks for — with autostart
        /// on, the Run entry and the logon task in both modes, the task at the highest run level in that
        /// mode (registering it needs this process to be elevated, which the setting's restart takes care of); the
        /// elevated launch task in that mode alone. Logged when it fails. The tasks are this
        /// account's own (Installer.AccountTaskName).
        /// </summary>
        public void SyncAutostartMode()
        {
            try
            {
                if (!Installer.IsInstalled) return;
                // the entries and the launch tasks start the installed copy: a development run leaves them alone
                if (DevRun.Enabled) return;
                bool admin = Settings.RunAsAdmin;
                // the Run entry exists in both modes now, so the app shows on Task Manager's "Startup apps"
                // page and can be switched off there; this sync writes the entries without touching that switch
                // "Run as administrator" on: the elevated launch task lets every later start (by hand, a --wait
                // restart) elevate without a prompt. Only an elevated process can register it — that is what the
                // one UAC prompt of the first elevated start is for. Off: the launch tasks go (an elevated instance
                // can delete them; an unelevated one may not be allowed to — harmless, nothing runs them in normal mode).
                if (admin)
                {
                    // the exe in Program Files\<app name> alone (Installer.MayRunElevatedTask): any folder
                    // under Program Files qualified until then, and some of them users may write to. A launch task made
                    // before for another exe goes (an elevated start may remove it; an unelevated one may not be allowed)
                    if (!Installer.MayRunElevatedTask(ExePath))
                    {
                        Installer.DeleteLaunchTasks();
                        _store.Log("Run as administrator: no prompt-free launch task for a copy outside " + Installer.DefaultInstallDir + " (a start by hand asks for permission every time; install the app there to avoid that)");
                    }
                    else if (Installer.IsElevated && !Installer.CreateLaunchTask(true)) _store.Log("Run as administrator: the elevated launch task could not be registered (later launches will prompt)");
                }
                else Installer.DeleteLaunchTasks();
                // an installed copy is always on that page: switched off by a version before, its entry had gone
                if (!RgbAppContext.GetAutostart() && !Installer.LogonTaskExists() && !RgbAppContext.DisapproveAutostart()) return;
                if (admin && !Installer.IsElevated) return;   // cannot register a highest-level task without elevation: left as is
                if (!Installer.RefreshAutostartEntries(admin)) _store.Log("Autostart: the entries could not be updated for " + (admin ? "administrator" : "normal") + " mode");
            }
            catch (Exception ex) { _store.Log("Autostart: " + ex.Message); }
        }

        // ------------------------------------------------------------------ accessors

        /// <summary>
        /// true when the zone is on this laptop: its device has been seen in this session. A device that has not shown up
        /// is not there (a laptop without a bar controller is not a laptop with a broken bar - no zone on any page,
        /// no warning; its designs stay in the profiles untouched, a profile moves between laptops as it is); one that was
        /// seen and dropped off stays, and its page says it is missing.
        /// </summary>
        public bool ZonePresent(string zoneId)
        {
            ILightingDevice d = _loop.DeviceOf(zoneId);
            return d != null && PresentOf(d);
        }

        /// <summary>
        /// The device of the loop's first zone - the keyboard on a laptop that has one - was found by the scan at
        /// start-up (the window starts on the setup check when it was not: at boot a controller can come seconds later).
        /// </summary>
        public bool FirstZoneFoundAtStart { get; private set; }

        // ---- a device's members as the app asks them. The contract says they must not throw and the
        //      engine guards every call anyway (RenderLoop); the start-up poll (every 30 ms), the banner and the pages
        //      (every second) asked them bare: a driver that broke the rule wrote the log full and showed an error box.
        //      The first failure of each member of each device is a line in the log, as the render
        //      loop's are (RenderLoop.Fault): Status and Disclosure only the app asks, and a throwing one went unsaid ----

        const int DeviceFaultsMax = 100;   // lines a session
        static readonly HashSet<string> _deviceFaults = new HashSet<string>(StringComparer.Ordinal);   // "key|member" told so far (lock it)
        static Action<string> _deviceFaultLog;   // the app's log, set by the constructor (null before: nothing is told, and nothing counts as told)

        /// <summary>A member of a device's driver threw where the app asked it: the first time per device and member, a line for the log. Any thread.</summary>
        static void DeviceFault(ILightingDevice d, string member, Exception ex)
        {
            Action<string> log = _deviceFaultLog;
            if (log == null) return;
            string key = KeyOf(d);
            lock (_deviceFaults) { if (_deviceFaults.Count >= DeviceFaultsMax || !_deviceFaults.Add(key + "|" + member)) return; }
            try { log(key + ": " + member + ": " + ex.Message); } catch { }
        }

        /// <summary>The device's Status; Error when it throws.</summary>
        public static DeviceStatus StatusOf(ILightingDevice d) { if (UiTest.Answering && PresentOf(d)) return DeviceStatus.Connected; try { return d.Status; } catch (Exception ex) { DeviceFault(d, "Status", ex); return DeviceStatus.Error; } }
        /// <summary>Why the device does not answer without administrator rights (INeedsRights), in the app's language (the driver's package, "reasons"); "" when that is not why.</summary>
        public static string RightsOf(ILightingDevice d)
        {
            var n = d as INeedsRights;
            string why = "";
            try { if (n != null) why = n.RightsReason ?? ""; }
            catch (Exception ex) { DeviceFault(d, "RightsReason", ex); }
            if (why.Length == 0) return "";
            string key = KeyOf(d);
            int at = key.IndexOf('@');
            Package driver = at > 0 ? PackageStore.BuiltIn.Find(key.Substring(0, at)) : null;
            return driver != null ? driver.ReasonIn(why, L.Code) ?? why : why;
        }
        /// <summary>The device's IsPresent; true when it throws (as the render loop reads it: the device is shown, and its status says what is wrong). The UI shots may pretend it is not there (TestSetPresent).</summary>
        public static bool PresentOf(ILightingDevice d)
        {
            if (UiTest.Enabled && d != null && Array.IndexOf(_testAbsent, KeyOf(d)) >= 0) return false;
            try { return d.IsPresent; } catch (Exception ex) { DeviceFault(d, "IsPresent", ex); return true; }
        }
        /// <summary>
        /// The device's key as recognition gave it (DeviceManager.KeyOf), else its own Key; "" when that throws.
        /// The device's own Key alone: one that threw lost its controller's card, check and pictures by LED id.
        /// </summary>
        public static string KeyOf(ILightingDevice d) { return DeviceManager.KeyOf(d); }
        /// <summary>The device's Name; "?" when it throws.</summary>
        public static string NameOf(ILightingDevice d) { try { return d.Name ?? "?"; } catch (Exception ex) { DeviceFault(d, "Name", ex); return "?"; } }
        /// <summary>The device's Caps; frames only when it throws (as the render loop reads it).</summary>
        public static LightCaps CapsOf(ILightingDevice d) { try { return d.Caps; } catch (Exception ex) { DeviceFault(d, "Caps", ex); return LightCaps.Stream; } }
        /// <summary>
        /// The device's Disclosure; null when it throws - not known. It read as none, and the Hardware card
        /// then told the user "does nothing to the machine" of a driver whose declaration had failed: a promise the app
        /// cannot make (the card says it does not know, in the warning color).
        /// </summary>
        public static Disclosure? DisclosureOf(ILightingDevice d) { try { return d.Disclosure; } catch (Exception ex) { DeviceFault(d, "Disclosure", ex); return null; } }
        /// <summary>The device's Timing; null when it throws, as when the driver gives none (the engine then takes DeviceTiming's defaults).</summary>
        public static DeviceTiming TimingOf(ILightingDevice d) { try { return d.Timing; } catch (Exception ex) { DeviceFault(d, "Timing", ex); return null; } }
        /// <summary>The device's LastCommit; "never written" (DateTime.MinValue) when it throws (as the render loop reads it).</summary>
        static DateTime LastCommitOf(ILightingDevice d) { try { return d.LastCommit; } catch (Exception ex) { DeviceFault(d, "LastCommit", ex); return DateTime.MinValue; } }
        /// <summary>The device's IsBusy; false when it throws (as the render loop reads it).</summary>
        public static bool BusyOf(ILightingDevice d) { try { return d.IsBusy; } catch (Exception ex) { DeviceFault(d, "IsBusy", ex); return false; } }

        readonly List<ILightingDevice> _toolDevices = new List<ILightingDevice>();   // opened for the developer tools (OpenController)

        /// <summary>The devices of the loop's zones, each once, in the zones' order.</summary>
        public List<ILightingDevice> ZoneDevices()
        {
            var list = new List<ILightingDevice>();
            foreach (ZoneInfo z in _loop.Zones) { ILightingDevice d = _loop.DeviceOf(z.Id); if (d != null && !list.Contains(d)) list.Add(d); }
            return list;
        }

        /// <summary>The connection of the device that drives a zone (Missing for a zone the loop does not have).</summary>
        public DeviceStatus ZoneStatus(string zoneId)
        {
            ILightingDevice d = _loop.DeviceOf(zoneId);
            return d != null ? StatusOf(d) : DeviceStatus.Missing;
        }

        /// <summary>
        /// Every controller the lighting waits for is connected: the devices of the loop's zones - the ones found, and
        /// the ones seen on this machine before (DeviceManager: at boot a controller may enumerate seconds after the
        /// others - the reference machine's bar + logo controller after its keyboard -, and the start-up animation of
        /// its zones should not be over by then).
        /// </summary>
        bool ControllersReady { get { return AllConnected(ZoneDevices(), null, DateTime.MinValue); } }

        /// <summary>
        /// ControllersReady's rule over a list of devices: every one connected. away (may be
        /// null) gets nowUtc for each that is not - the start-up wait counts a memory write of a device only after it came
        /// (StartupWhy).
        /// </summary>
        static bool AllConnected(List<ILightingDevice> devices, Dictionary<ILightingDevice, DateTime> away, DateTime nowUtc)
        {
            bool all = true;
            foreach (ILightingDevice d in devices)
            {
                if (StatusOf(d) == DeviceStatus.Connected) continue;
                all = false;
                if (away != null) away[d] = nowUtc;
            }
            return all;
        }

        /// <summary>
        /// The active profile as the triggers see it (under _lock): the designs of zones this laptop does not have are
        /// left out - a screen-off trigger in a bar design must not keep a laptop awake that has no bar. The
        /// loop's zones are the ones found and the ones expected ("seen here before, not there yet": boot), so the
        /// start-up triggers of a zone whose controller comes late (the reference machine's bar) fire with the others'.
        /// The view shares the designs with the profile; it is rebuilt when the profile or one of those designs is
        /// replaced.
        ///
        /// The view holds what each of the loop's zones SHOWS, under that zone's id: its own design,
        /// or the one it borrows from the standard zone of its shape (Profile.DesignFor - the render loop draws that one).
        /// It used to keep the profile's designs whose id is a loop zone's: a matrix zone showing the bar's design had
        /// none of that design's triggers evaluated - the start-up sweep of the default profiles never played there, a
        /// screen-off trigger never fired. A design two zones borrow is walked once (the first of them, in the loop's
        /// order): the triggers are known by their ids, and a second walk would step the same triggers twice.
        /// </summary>
        Profile TriggerProfile()
        {
            List<ZoneInfo> loopZones = _loop.Zones;
            var shown = new List<KeyValuePair<string, DeviceDesign>>(loopZones.Count);
            foreach (ZoneInfo z in loopZones)
            {
                DeviceDesign d = _profile.DesignFor(z);
                if (d == null) continue;
                bool twice = false;
                foreach (KeyValuePair<string, DeviceDesign> s in shown) if (ReferenceEquals(s.Value, d)) { twice = true; break; }
                if (!twice) shown.Add(new KeyValuePair<string, DeviceDesign>(z.Id, d));
            }
            // every design of the profile is shown by the zone of its own id, and nothing else is shown: the profile itself
            bool all = _profile.Zones != null && shown.Count == _profile.Zones.Count;
            for (int i = 0; all && i < shown.Count; i++) all = ReferenceEquals(_profile.ZoneDesign(shown[i].Key), shown[i].Value);
            if (all) return _profile;
            bool same = _triggerView != null && ReferenceEquals(_triggerSource, _profile) && _triggerDesigns != null && _triggerDesigns.Count == shown.Count;
            for (int i = 0; same && i < shown.Count; i++) same = ReferenceEquals(_triggerDesigns[i], shown[i].Value);
            if (!same)
            {
                var v = new Profile();
                v.Name = _profile.Name; v.MasterBrightness = _profile.MasterBrightness;
                var designs = new List<DeviceDesign>(shown.Count);
                foreach (KeyValuePair<string, DeviceDesign> s in shown) { v.SetZoneDesign(s.Key, s.Value); designs.Add(s.Value); }
                _triggerView = v; _triggerSource = _profile; _triggerDesigns = designs;
            }
            return _triggerView;
        }

        /// <summary>
        /// The trigger engine's ZoneStreams, asked inside Evaluate and RestartEvent - under
        /// _lock: whether the design the engine walks under this zone id is shown on devices that take a stream
        /// alone (StreamedWhereShown, with the active profile and the loop's zones and caps).
        /// </summary>
        bool StreamsWhereShown(string zoneId) { return StreamedWhereShown(_profile, _loop.Zones, _loop.CapsOf, zoneId); }

        /// <summary>
        /// Whether the design a zone shows - its own, or the one it borrows from
        /// the standard zone of its shape (Profile.DesignFor) - is shown only by zones whose devices take a stream.
        /// A design two zones show is walked once, under the first of them (TriggerProfile), and its sequence's
        /// steps, "every…" ticks and "key held down" changes are the same on both: where one of them plays
        /// everything from its memory, each would be a write to that memory, so the design stands on every zone
        /// that shows it, as in Hardware mode (and a run lets go early for its layers' exits only when this is
        /// true). The engine was told the first zone's device alone: a strip or a matrix that borrows the bar's
        /// design from a streaming bar, or a second keyboard the keyboard's, stepped with it - each step written
        /// into its memory. false for a zone the loop does not have (nothing shows it).
        /// </summary>
        static bool StreamedWhereShown(Profile p, List<ZoneInfo> zones, Func<string, LightCaps> capsOf, string zoneId)
        {
            ZoneInfo self = null;
            foreach (ZoneInfo z in zones) if (z.Id == zoneId) { self = z; break; }
            if (self == null || (capsOf(zoneId) & LightCaps.Stream) == 0) return false;
            DeviceDesign d = p != null ? p.DesignFor(self) : null;
            if (d == null) return true;   // (nothing to walk)
            foreach (ZoneInfo z in zones)
                if (!ReferenceEquals(z, self) && ReferenceEquals(p.DesignFor(z), d) && (capsOf(z.Id) & LightCaps.Stream) == 0) return false;
            return true;
        }

        /// <summary>
        /// A device's presence or status changed (the device watch's thread, a quarter second at most after it happened
        /// - or the thread of a rescan, whose look at the devices comes at once: RescanDevices): the window's status
        /// strip and pages follow it. Subscribers marshal to the UI thread themselves.
        /// </summary>
        public event Action DevicesChanged;

        /// <summary>
        /// A signal driver says a reading changed at once (SignalBus.SignalEvent - the msi-ec driver when the Fn lock is
        /// toggled): the triggers that read that signal are evaluated now, and the loop renders now, instead of at the
        /// next sampling or paced frame. Until then the event reached nobody: the guide asked drivers to raise
        /// it, and nothing changed when they did. Any thread.
        /// </summary>
        void OnSignalEvent(string signal)
        {
            try
            {
                bool read;
                lock (_lock) { if (_shutdown) return; read = ReadsSignal(TriggerProfile(), signal); }
                if (read) Reevaluate();
                RenderLoop loop = _loop;
                if (loop != null) loop.Wake();
            }
            catch (Exception ex) { _store.Log("Signal event: " + ex.Message); }
        }

        /// <summary>true when a trigger of the profile has a condition that reads this signal (TriggerKinds.Signals).</summary>
        static bool ReadsSignal(Profile p, string signal)
        {
            if (p == null || string.IsNullOrEmpty(signal)) return false;
            foreach (string kind in TriggerKinds.All)
            {
                string[] signals = TriggerKinds.Signals(kind);
                if (signals != null && Array.IndexOf(signals, signal) >= 0 && p.HasCondition(kind)) return true;
            }
            return p.LiveReadings().Contains(signal);   // a package's own reading
        }

        // the device watch's thread: a device showed up after the start (at boot a controller can enumerate seconds after
        // the others), went missing, failed or came back. At first the SteelSeries hub's own event, and only the
        // bar + logo controller's showing up was acted on; now any device's
        void OnDeviceChanged(ILightingDevice d, bool wasPresent, DeviceStatus wasStatus)
        {
            try
            {
                lock (_lock) { if (_shutdown) return; }
                bool present = PresentOf(d);
                if (present != wasPresent)
                {
                    _store.Log("Devices: " + NameOf(d) + " is " + (present ? "present - its zones are shown" : "gone"));
                    // a controller seen now is expected from now on: the next boot waits for it (it may come late again).
                    // On the UI thread, as every change of the settings (AppStore: the settings are
                    // changed there alone): from this thread the list was changed and the whole settings serialised while a
                    // page edited the rules or the schedule - a "collection was modified" lost that save, or broke the page's loop.
                    // And a row of sessions that missed it is broken (ForgetDevicesNotSeen)
                    string key = KeyOf(d);
                    if (present && !UiTest.Enabled && key.Length > 0)
                        OnUi(delegate
                        {
                            // (never null, either list: AppStore.SanitizeSettings makes them)
                            bool changed = Settings.MissedSessions.Remove(key);
                            if (!Settings.SeenDevices.Contains(key)) { Settings.SeenDevices.Add(key); changed = true; }
                            if (changed) _store.SaveSettings();
                        });
                    ConfigureWatches();   // its designs' triggers count from now on (and the first evaluation with them)
                    UpdateAwake();
                }
                Action h = DevicesChanged;
                if (h != null) h();
            }
            catch (Exception ex) { _store.Log("Device status: " + ex.Message); }
        }

        // UI shots: the devices the shots pretend are not there (TestSetPresent), by device key
        static volatile string[] _testAbsent = new string[0];

        /// <summary>
        /// UI shots only: pretends the device is (not) there - to look at the pages of a laptop without it (without
        /// the bar + logo controller) - and tells the window as a real change would. Its driver is not asked.
        /// </summary>
        public void TestSetPresent(ILightingDevice d, bool present)
        {
            if (!UiTest.Enabled || d == null) return;
            string key = KeyOf(d);
            var list = new List<string>(_testAbsent);
            list.Remove(key);
            if (!present) list.Add(key);
            _testAbsent = list.ToArray();
            Action h = DevicesChanged;
            if (h != null) h();
        }

        public AppStore Store { get { return _store; } }
        public RenderLoop Loop { get { return _loop; } }
        public AppSettings Settings { get { return _store.Settings; } }

        /// <summary>Name of the active profile.</summary>
        public string CurrentProfileName { get { lock (_lock) return _profileName; } }

        public double MasterBrightness { get { return _loop.MasterBrightness; } }

        /// <summary>true: device pages send their edits to the hardware while editing.</summary>
        public bool LivePreview { get { return _loop.LivePreview; } }

        /// <summary>true while an app rule decides the profile (the user's own choice is restored when the app leaves the foreground).</summary>
        public bool IsAutoProfile { get { lock (_lock) return _autoProfile != null; } }

        public void SetLivePreview(bool on)
        {
            _loop.SetLivePreview(on);
            if (Settings.LivePreview != on) { Settings.LivePreview = on; _store.SaveSettings(); }
        }

        /// <summary>
        /// Runs a on the UI thread through UiInvoke once the window is made (before its handle, the window keeps it until
        /// then), else inline. Any thread. An action UiInvoke could not take is logged and left
        /// out: it ran inline then, on the caller's thread - a timer's -, and its work touches the window (a profile, the
        /// brightness and their events). UiInvoke as the window gives it does not throw today.
        /// </summary>
        public void OnUi(Action a)
        {
            if (a == null) return;
            Action<Action> inv = UiInvoke;
            if (inv != null)
            {
                try { inv(a); }
                catch (Exception ex) { _store.Log("UI action: it could not be handed to the window, and is left out (" + ex.Message + ")"); }
                return;
            }
            try { a(); } catch (Exception ex) { _store.Log("UI action: " + ex.Message); }
        }

        /// <summary>Settings were changed without their page (a hotkey, a command): whoever shows them reads them again.</summary>
        public void SettingsWereChanged() { Action h = SettingsChanged; if (h != null) h(); }

        /// <summary>The start with the system can be switched from here: the installed copy's entries on Windows, the login's file on Linux.</summary>
        public bool KnowsAutostart { get { return OperatingSystem.IsWindows() ? Installer.RunningInstalled : OperatingSystem.IsLinux(); } }
        bool _madeUpAutostart;   // a made-up laptop's: the account's own startup apps stay as they are
        public bool AutostartIsOn() { return UiTest.Enabled ? _madeUpAutostart : OperatingSystem.IsWindows() ? Installer.AutostartOn(Settings.RunAsAdmin) : LinuxAutostart.IsOn; }
        public bool SwitchAutostart(bool on) { if (UiTest.Enabled) { _madeUpAutostart = on; return true; } return OperatingSystem.IsWindows() ? Installer.ApplyAutostart(on, Settings.RunAsAdmin) : LinuxAutostart.Switch(on); }

        // ------------------------------------------------------------------ profiles

        Profile LoadProfileOrFallback(string name)
        {
            Profile p = null;
            try { if (!string.IsNullOrEmpty(name)) p = _store.LoadProfile(name); } catch (Exception ex) { _store.Log("Profile load failed: " + ex.Message); }
            if (p == null)
            {
                string first = _store.FirstProfile();   // a missing or unreadable profile: the first of the list
                p = _store.LoadProfile(first);
                if (p == null) { p = DefaultProfile.Build(); p.Name = first; }   // (the data folder cannot be written)
            }
            AppStore.NormalizeProfile(p);
            return p;
        }

        /// <summary>Loads and activates a profile chosen by the user (saving pending brightness edits of the previous one first). Pending design edits are dropped.</summary>
        public void ApplyProfile(string name) { ApplyProfile(name, true); }

        /// <summary>
        /// Loads and activates a profile. persist = true records it as the user's choice (settings file, ends an
        /// app-rule override) - the user's own choices, the schedule's and the shuffle's; false is used by the app
        /// rules alone, so the user's own choice survives and comes back when the rule's program leaves the front.
        /// true when it was applied; false for no name, and while Windows is ending the
        /// session (below) - the callers keep what they meant to do for the catch-up instead of counting it as done.
        /// </summary>
        bool ApplyProfile(string name, bool persist)
        {
            if (string.IsNullOrEmpty(name)) return false;
            // Windows is ending the session and its shutdown triggers play - or have played, and
            // the lights are dark (RenderLoop.BeginSessionEnd): another profile now would put its normal lighting on the
            // devices - an app rule that ends as the front window goes to Windows' shutdown screen, the schedule, the
            // shuffle. It is left out. And the callers learn it (false): it returned nothing,
            // and they counted it as applied - the app rule was in charge of a profile that did not show (or no longer in
            // charge of the one that did), the timed change was gone, the command answered "OK", the deleted active profile
            // stayed active. They keep it now - the rule's state as it was, the timed change waiting (as for a page's
            // edits), the command an "ERR" -, and should Windows call the end off (CancelSessionEnd) the automation catches
            // up at once (CatchUpAutomation): its "next turn" may not come for hours (the same program in front, the
            // schedule's next entry)
            if (SessionEnding) { _store.Log("Profile: " + name + " is not applied - " + SessionEndingText); return false; }
            FlushPendingSave();
            Profile p = LoadProfileOrFallback(name);
            bool startEvent, beginStartup = false;
            lock (_lock)
            {
                // the old profile's layers leave with their exits while the new profile's enter,
                // from the same frame: the new profile's triggers that fire at once start at once (they started later by
                // the length of those exits, and the engine was told what the zones showed before for it)
                _profile = p; _profileName = p.Name; _dirty = false;
                if (persist) { _userProfile = p.Name; _autoProfile = null; }
                _triggers.Reset();   // the new profile's triggers start afresh: its state triggers fire when their states hold
                // a profile applied while the app starts is the one it starts with: the start event,
                // taken by the evaluation before, comes again for its triggers - queued while the start-up clock still waits
                // for the devices (ArmStartup starts the new profile's start-up triggers from T = 0 then), and with the
                // start-up wait of its own when none was begun (the profile in effect at the constructor had no start-up
                // trigger) or it is over already (BeginStartup: dark until the LEDs can show it)
                bool hasStart = TriggerProfile().HasCondition(TriggerKinds.Startup);
                if (_startupPending) _pendingEvents.Add(TriggerKinds.Startup);
                else if (_inStart && hasStart) beginStartup = true;
                startEvent = hasStart && (_startupPending || _inStart);   // (the log line's)
            }
            if (beginStartup) BeginStartup();           // before the new designs reach the loop: its hold keeps them dark until then
            _loop.SetProfile(p);                        // the new profile's designs (pending edits are dropped)
            ConfigureWatches();                         // which watches it needs, and the first evaluation of its triggers
            UpdateAwake();                              // the new profile's screen-off triggers decide the keep-awake request
            _loop.SetMasterBrightness(p.MasterBrightness);
            if (p.MasterBrightness > 0.05) _lastBrightness = p.MasterBrightness;
            _lightsOff = p.MasterBrightness <= 0.005;   // a profile saved with the lights off comes dark: the screen does not bring them on (OnScreenTimer)
            lock (_lock) _lastBrightnessEvent = p.MasterBrightness;
            if (persist && !string.Equals(Settings.ActiveProfile, p.Name, StringComparison.Ordinal)) { Settings.ActiveProfile = p.Name; _store.SaveSettings(); }
            _store.Log("Profile applied: " + p.Name + (persist ? "" : " (automatic)") + (startEvent ? " - at the app's start: its start-up triggers fire" : ""));
            RaiseProfileChanged();
            return true;
        }

        /// <summary>
        /// true while Windows is ending the session and its shutdown triggers play or have
        /// played (BeginShutdownTriggers, until CancelSessionEnd): no other profile is applied meanwhile (ApplyProfile), and
        /// the active one is not deleted (DeleteProfile) - the page that asked says why. Any thread.
        /// </summary>
        public bool SessionEnding { get { lock (_lock) return _sessionEnding; } }

        /// <summary>The words of a refusal while the session ends, for the log and the command's "ERR" reply (English, as both are).</summary>
        static readonly string SessionEndingText = OperatingSystem.IsWindows() ? "Windows is ending the session" : "the computer is shutting down";

        /// <summary>
        /// Applies the next / previous profile in list order (hotkeys, tray, command line). false
        /// when none was applied: Windows is ending the session (ApplyProfile) - the list is never empty (the store lists the
        /// default profiles after the user's own).
        /// </summary>
        public bool StepProfile(int direction)
        {
            List<string> names = _store.ListProfiles();
            if (names.Count == 0) return false;
            string cur = CurrentProfileName;
            int idx = -1;
            for (int i = 0; i < names.Count; i++) if (string.Equals(names[i], cur, StringComparison.OrdinalIgnoreCase)) { idx = i; break; }
            int next = idx < 0 ? 0 : ((idx + (direction >= 0 ? 1 : -1)) % names.Count + names.Count) % names.Count;
            return ApplyProfile(names[next], true);
        }

        /// <summary>Snapshot of the active profile (designs) with the current main brightness.</summary>
        Profile SnapshotProfile()
        {
            Profile p;
            lock (_lock) { p = _profile.Clone(); p.Name = _profileName; }
            p.MasterBrightness = _loop.MasterBrightness;
            return p;
        }

        /// <summary>
        /// Writes the active profile (designs, main brightness) to its file now. false when it was not
        /// written - the store logs it and the window's warning strip shows it (AppStore.Notice) -, and the profile stays
        /// marked as changed, so the next save (the one when the app leaves among them) tries again.
        /// Inside the save gate (_saveGate): a delete or a rename of the profile waits for it, and it for them.
        /// </summary>
        public bool SaveCurrentProfile()
        {
            lock (_saveGate)
            {
                // the mark first: a change that came between the copy and the mark's end was in neither this save nor the next
                lock (_lock) _dirty = false;
                Profile p = SnapshotProfile();
                bool ok = _store.SaveProfile(p);
                if (!ok) lock (_lock) _dirty = true;
                return ok;
            }
        }

        /// <summary>
        /// Saves the active profile under a new name and makes that the active profile. False for an empty name and
        /// when the file could not be written (error: the
        /// system's message; null without one): the active profile then stays what it was. It switched to the new name
        /// whatever the save did, and with no file of that name the next start fell back to another profile - the design gone.
        /// </summary>
        public bool SaveProfileAs(string name, out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(name)) return false;
            name = name.Trim();
            if (name.Length == 0) return false;
            Profile p = SnapshotProfile();
            p.Name = name;
            if (!_store.SaveProfile(p, out error)) return false;
            lock (_lock) { _profileName = name; _dirty = false; _userProfile = name; _autoProfile = null; }
            Settings.ActiveProfile = name;
            _store.SaveSettings();
            _store.Log("Profile saved as: " + name);
            RaiseProfileChanged();
            return true;
        }

        /// <summary>
        /// Deletes a profile file. When it was the active one the first remaining profile is applied
        /// - or, when it was an app rule's while the rule was in charge, the user's own profile comes back.
        /// false when nothing was deleted, error the system's message (null without
        /// one): the page says so. Not the active profile while Windows is ending the session
        /// (SessionEnding, error null: the page says why) - no other profile is applied then.
        /// </summary>
        public bool DeleteProfile(string name, out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(name)) return false;
            bool wasActive, ok;
            // inside the save gate, which the autosave's write holds too (AutoSave): the active
            // profile's pending autosave is called off under the lock before its file goes - a write running now has
            // finished (its file is deleted after it), and the autosave that comes later finds nothing to write. The
            // timer could fire between the file's delete and the _dirty = false that came after it, and the deleted
            // profile was written back: it was on the lists again. A delete that fails puts the pending save back.
            lock (_saveGate)
            {
                bool wasDirty = false, ending;
                lock (_lock)
                {
                    wasActive = string.Equals(_profileName, name, StringComparison.OrdinalIgnoreCase);
                    // the active profile while Windows is ending the session: the first of the
                    // list could not take its place (ApplyProfile refuses then), and the deleted profile stayed the active
                    // one - a change of it afterwards (the brightness) and the save that follows (the app's end saves a
                    // changed profile) wrote its file back. Refused before anything is touched
                    ending = wasActive && _sessionEnding;
                    if (wasActive && !ending) { wasDirty = _dirty; _dirty = false; }
                }
                if (ending)
                {
                    _store.Log("Profile: " + name + " is not deleted - it is the active profile, and " + SessionEndingText + " (no other profile is applied meanwhile)");
                    return false;
                }
                ok = _store.DeleteProfile(name, out error);
                if (!ok && wasDirty) MarkDirty();   // the profile is still there: its change is saved as it was going to be
            }
            if (!ok) return false;
            // a file that disappears leaves a trace: without this line the log cannot say whether the user or the app has removed a profile
            _store.Log("Profile deleted: " + name + (wasActive ? " (it was the active one)" : ""));
            string first = _store.FirstProfile();   // (the last one deleted: "Default" as it came with the app)
            // a timed change that waits to apply this profile (it waits for a page's unsaved
            // edits: SetPageDirty - or for Windows' end of the session to be called off:
            // CatchUpAutomation) applies the profile the app applies in its place - the first of the list, as for the
            // active one and the user's own below. It kept the deleted name, which the schedule then skipped as a profile
            // that is not there (ApplyScheduledProfile)
            bool waited = false;
            string waitedAt = null;
            lock (_lock)
                if (string.Equals(_scheduledProfile, name, StringComparison.OrdinalIgnoreCase)) { waited = true; waitedAt = _scheduledProfileAt; _scheduledProfile = first; }
            if (waited) _store.Log("Schedule " + waitedAt + ": the profile \"" + name + "\" that waited to be applied was deleted - \"" + first + "\" (the first of the list) waits in its place");
            if (wasActive)
            {
                // the active profile deleted while an
                // app rule is in charge is the rule's own: the user's own profile comes back, as at the rule's end
                // (OnForegroundApp), and the settings' active profile - the user's choice - stays as it is; the rule, whose
                // profile is no more, does nothing from then on. Only when the user's own profile is the deleted one or is
                // gone is the first of the list applied, as for the active profile without a rule. The first of the list was
                // applied as the user's choice: the user's own profile was lost for the session and for the next start
                string ruledBy, own;
                lock (_lock) { ruledBy = _autoProfile; own = _userProfile; }
                bool backToOwn = ruledBy != null && !string.IsNullOrEmpty(own) && !string.Equals(own, name, StringComparison.OrdinalIgnoreCase) && ProfileExists(own);
                if (backToOwn)
                {
                    ApplyProfile(own, false);
                    lock (_lock) _autoProfile = null;   // (persist false leaves it: the rule's end clears it, as here)
                    _store.Log("Profile deleted while its app rule was in charge: back to " + own + " (the user's own profile)");
                }
                else ApplyProfile(first);
            }
            else
            {
                // while an app rule is in charge the profile the user chose is not the active
                // one: deleted, it is the profile the app would apply in its place - the first of the list, as when the
                // active profile is deleted - both as the one the rule's end comes back to (_userProfile) and as the
                // settings' active profile, which the next start loads. They kept the deleted name: the rule's end fell back
                // to the first of the list all the same (LoadProfileOrFallback) while its log line said "back to <the
                // deleted name>", and the settings named a profile that was no more until the next start.
                bool user;
                lock (_lock) { user = string.Equals(_userProfile, name, StringComparison.OrdinalIgnoreCase); if (user) _userProfile = first; }
                if (string.Equals(Settings.ActiveProfile, name, StringComparison.OrdinalIgnoreCase)) { Settings.ActiveProfile = first; _store.SaveSettings(); }
                if (user) _store.Log("Profile deleted while an app rule is in charge: the rule's end comes back to \"" + first + "\" (the first of the list)");
                RaiseProfileChanged();
            }
            return true;
        }

        public bool RenameProfile(string oldName, string newName)
        {
            // the name as the store writes it: it trims, and an untrimmed name kept here went into
            // the settings and the next save of the profile ("Name ": a name no list entry and no rule matched)
            if (newName != null) newName = newName.Trim();   // the one trim: the name is used as it is from here on
            bool ok;
            // inside the save gate: the pending autosave is finished first (FlushPendingSave,
            // which waits for one that is writing now), and none writes under the old name until _profileName follows the
            // rename - FlushPendingSave stopped the timer, but an autosave already under way wrote after the rename, under
            // the old name: a second file of the same profile
            lock (_saveGate)
            {
                FlushPendingSave();
                ok = _store.RenameProfile(oldName, newName);
                if (ok)
                    lock (_lock)
                    {
                        if (string.Equals(_profileName, oldName, StringComparison.OrdinalIgnoreCase)) _profileName = newName;
                        if (string.Equals(_userProfile, oldName, StringComparison.OrdinalIgnoreCase)) _userProfile = newName;
                    }
            }
            if (!ok) return false;
            _store.Log("Profile renamed: " + oldName + " -> " + newName);
            // the per-app rules and the schedule name their profile: they follow the rename (they kept
            // the old name, which no longer existed, and "a profile that cannot be loaded" meant the first profile
            // of the list: a rule then switched to some other lighting)
            AppSettings s = Settings;
            bool settingsChanged = _store.RenameUses(oldName, newName);
            lock (_lock)
            {
                if (string.Equals(_autoProfile, oldName, StringComparison.OrdinalIgnoreCase)) _autoProfile = newName;
                if (string.Equals(_scheduledProfile, oldName, StringComparison.OrdinalIgnoreCase)) _scheduledProfile = newName;   // a timed change that waits for the pages
            }
            // the settings' active profile is the user's own choice - _userProfile, which follows
            // the rename above (the store's rename turned the settings' name already). It was set to the profile shown
            // (CurrentProfileName), which is the rule's while an app rule is in charge: the rename of any profile then wrote
            // the rule's profile into the settings, and the next start loaded it as the user's own
            string user;
            lock (_lock) user = _userProfile;
            if (!string.IsNullOrEmpty(user) && !string.Equals(s.ActiveProfile, user, StringComparison.Ordinal)) { s.ActiveProfile = user; settingsChanged = true; }
            if (settingsChanged) _store.SaveSettings();
            RaiseProfileChanged();
            if (settingsChanged) SettingsWereChanged();
            return true;
        }

        /// <summary>
        /// true when there is a profile of that name.
        /// The Settings page asks it too: a per-app rule or a timed action whose profile was deleted is marked there.
        /// </summary>
        public bool ProfileExists(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            return _store.ListProfiles().Exists(n => string.Equals(n, name.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// Imports a profile file, saves it and returns its name, or null on failure. The name is one no profile uses and
        /// no profile's file stands for (AppStore.UniqueProfileName: trimmed, "Name 2" after a taken one).
        /// Display names were compared untrimmed and only with each other: an
        /// imported "Gaming*" replaced the user's "Gaming?" (one file, Gaming_.json), "Work " replaced "Work". null
        /// with error null: the file holds no profile; null with error set: it could not be saved ("" without the system's
        /// message) - the page said "Imported", and the profile was nowhere.
        /// </summary>
        public string ImportProfile(string path, out string error)
        {
            error = null;
            Profile p = _store.ImportProfileFromFile(path);
            if (p == null) return null;
            string name = _store.UniqueProfileName(string.IsNullOrEmpty(p.Name) || p.Name.Trim().Length == 0 ? "Imported" : p.Name.Trim());
            p.Name = name;
            if (!_store.SaveProfile(p, out error)) { if (error == null) error = ""; return null; }
            RaiseProfileChanged();
            return name;
        }

        /// <summary>
        /// Writes a profile into a file of the user's choice. false when nothing was written: error is
        /// the system's message, or null when the profile itself could not be read - the page says either; it said nothing.
        /// </summary>
        public bool ExportProfile(string name, string path, out string error)
        {
            error = null;
            Profile p;
            if (string.Equals(name, CurrentProfileName, StringComparison.OrdinalIgnoreCase)) p = SnapshotProfile();
            else p = _store.LoadProfile(name);
            if (p == null) return false;
            return _store.ExportProfileToFile(p, path, out error);
        }

        void RaiseProfileChanged() { Action h = ProfileChanged; if (h != null) h(); }

        // ------------------------------------------------------------------ brightness / lights

        /// <summary>
        /// Sets the main brightness (0..1; 0 = every zone dark). commit = true persists it to the active profile
        /// (debounced), counts as a "brightness raised / lowered" event for the triggers (a drag fires once, on release) and
        /// reaches the lights at once (RenderLoop.SetMasterBrightness). byKey: a press of the laptop's light key asks for it.
        /// </summary>
        public void SetMasterBrightness(double value, bool commit, bool byKey = false)
        {
            if (double.IsNaN(value)) value = 0;
            if (value < 0) value = 0; if (value > 1) value = 1;
            _loop.SetMasterBrightness(value, commit, byKey);
            if (value > 0.05) _lastBrightness = value;
            if (value > 0.005) _beforeOff = -1;   // the lights are on: what was switched off before is no longer what comes back
            // a value someone set is the lights' state: at 0 they are off, and the screen's brightness does not
            // bring them back on (OnScreenTimer) - a live value of a drag or of the screen itself leaves it as it is
            if (commit) { _lightsOff = value <= 0.005; MarkDirty(); BrightnessEvent(value); }
            Action h = BrightnessChanged; if (h != null) h();
        }

        /// <summary>
        /// Lights off = main brightness 0; on = the brightness in use before the lights went off - or, while
        /// the main brightness follows the screen, the screen's brightness now (OnScreenTimer). The
        /// very value the lights were switched off at (_beforeOff), as the sun's explanation promises ("exactly as they
        /// were"): a brightness of 5 % or less came back as the last one above 5 % (_lastBrightness) or as 100 %. The last
        /// one above 5 % still brings the lights back when they went off another way (the slider dragged to 0: the values
        /// it passed on the way down are not the brightness that was set).
        /// </summary>
        public void SwitchLights(bool on, bool byKey = false)
        {
            double cur = MasterBrightness;
            if (on)
            {
                if (cur > 0.005) return;
                double screen = Settings.MasterFollowsScreen ? SystemLevels.ScreenBrightnessRounded : -1;
                // a screen at 0 %: the lights are on and as dark as it, and come up with it. They flashed for a quarter second
                if (screen >= 0 && screen <= 0.005) { _lightsOff = false; return; }
                SetMasterBrightness(screen > 0.005 ? screen : _beforeOff > 0.005 ? _beforeOff : _lastBrightness > 0.05 ? _lastBrightness : 1.0, true, byKey);
            }
            else if (cur > 0.005) { _beforeOff = cur; SetMasterBrightness(0, true, byKey); }
        }

        double _beforeOff = -1;   // (UI thread) the main brightness the lights were switched off at (SwitchLights), -1 = none since they came on

        volatile bool _lightsOff;                  // the lights were switched off (a main brightness of 0 someone set, or the profile's): the screen does not bring them back on
        Timer _screenTimer;                        // OnScreenTimer: the look at the screen's brightness, four times a second while the main brightness follows it
        const int ScreenFollowMs = 250;

        /// <summary>The main brightness follows the screen's from now on, or stays where it is: the one way to switch it (the settings' switch, the sun of the header, the command line).</summary>
        public void SetScreenFollow(bool on)
        {
            if (Settings.MasterFollowsScreen == on) return;
            Settings.MasterFollowsScreen = on;
            _store.SaveSettings();
            ConfigureScreenFollow();
            SettingsWereChanged();
        }

        /// <summary>
        /// Settings › General "The main brightness follows the screen brightness"
        /// (AppSettings.MasterFollowsScreen): four times a second the main brightness takes the built-in screen's brightness
        /// to the whole percent (SystemLevels.ScreenBrightnessRounded - its reader gets the value with Windows' own change event and
        /// lives while it is asked) - not while the lights are off (switched on, they come back at the screen's brightness:
        /// SwitchLights), and nothing while the screen's brightness is not known (an external screen alone). A live value
        /// (SetMasterBrightness without a commit): no "brightness raised / lowered" event for the triggers, and the profile
        /// keeps it when it is saved next. A brightness set otherwise meanwhile - a hotkey, a command, the schedule, another
        /// profile - is taken back to the screen's at the next look; the header's and the tray's sliders cannot be moved
        /// (MainForm, TrayIcon). Called at the start and when the setting changes (SetScreenFollow), on the UI thread (it raises
        /// BrightnessChanged, whose handlers touch the window).
        /// </summary>
        void ConfigureScreenFollow()
        {
            bool on = Settings.MasterFollowsScreen;
            lock (_lock)
            {
                if (_shutdown) return;
                if (on && _screenTimer == null) _screenTimer = new Timer(OnScreenTimer, null, 0, ScreenFollowMs);
                else if (!on && _screenTimer != null) { _screenTimer.Dispose(); _screenTimer = null; }
            }
            Action h = BrightnessChanged; if (h != null) h();   // the sliders show whether they can be moved
        }

        // thread-pool thread, four times a second while the main brightness follows the screen (ConfigureScreenFollow)
        void OnScreenTimer(object state)
        {
            try
            {
                lock (_lock) { if (_shutdown || _screenTimer == null) return; }
                if (_lightsOff) return;
                double b = SystemLevels.ScreenBrightnessRounded;
                if (b < 0 || Math.Abs(b - MasterBrightness) < 0.004) return;
                // it acts for the user, as the schedule does: on the UI thread (the sliders follow BrightnessChanged there),
                // asked again there - the lights may have gone off, or the setting, meanwhile
                OnUi(delegate
                {
                    if (_lightsOff || !Settings.MasterFollowsScreen) return;
                    if (Math.Abs(b - MasterBrightness) >= 0.004) SetMasterBrightness(b, false);
                });
            }
            catch (Exception ex) { _store.Log("Screen brightness: " + ex.Message); }
        }

        /// <summary>The keyboard has a light key of its own that its driver can take (ILightKey): Settings › General shows the switch for it.</summary>
        public bool HasLightKey { get { return LightKeys().Count > 0 || LightKeySetsLevels; } }

        /// <summary>The key sets the light itself, in levels of its own, and the main brightness follows (ILightLevel).</summary>
        public bool LightKeySetsLevels { get { return ZoneDevices().Exists(d => d is ILightLevel); } }

        List<ILightKey> LightKeys()
        {
            var keys = new List<ILightKey>();
            foreach (ILightingDevice d in ZoneDevices())
            {
                var k = d as ILightKey;
                try { if (k != null && k.HasLightKey) keys.Add(k); }
                catch (Exception ex) { DeviceFault(d, "HasLightKey", ex); }
            }
            return keys;
        }

        /// <summary>
        /// Settings › General "The keyboard's light key changes the main brightness"
        /// (AppSettings.LightKeyIsMain, on by default): the key dimmed the controllers under whatever the app sent, the app did
        /// not see it, and the slider said 100% over lights at a quarter. While it is on the main brightness is the
        /// controllers' own, the one the key changes (IDimsItself). Called at the start and when the setting changes. The
        /// drivers give the key back as the app ends.
        /// </summary>
        public void ConfigureLightKey()
        {
            Action<LightKeyPress> pressed = null;
            if (Settings.LightKeyIsMain) pressed = OnLightKey;
            foreach (ILightKey k in LightKeys())
            {
                try { k.TakeLightKey(pressed); }
                catch (Exception ex) { DeviceFault((ILightingDevice)k, "TakeLightKey", ex); }
            }
            Action<double> moved = null;
            if (Settings.LightKeyIsMain) moved = OnLightLevel;
            foreach (ILightingDevice d in ZoneDevices())
            {
                var l = d as ILightLevel;
                try { if (l != null) l.TellLevel(moved); }
                catch (Exception ex) { DeviceFault(d, "TellLevel", ex); }
            }
        }

        // a driver's thread, as OnLightKey
        void OnLightLevel(double level)
        {
            lock (_lock) { if (_shutdown) return; }
            OnUi(delegate { FollowLight(level); });
        }

        /// <summary>
        /// The light key has set the light to this brightness itself: the main brightness is that one now. While it follows the
        /// screen the key switches the lights off and on, as in PressLightKey. UI thread.
        /// </summary>
        void FollowLight(double level)
        {
            if (level <= 0.005 || Settings.MasterFollowsScreen) SwitchLights(level > 0.005, true);
            else SetMasterBrightness(level, true, true);
            _store.Log("Light key: the main brightness is " + Math.Round(MasterBrightness * 100).ToString(CultureInfo.InvariantCulture) + "%");
        }

        // a driver's thread: the page, the header and the tray follow the brightness on the UI thread
        void OnLightKey(LightKeyPress press)
        {
            lock (_lock) { if (_shutdown) return; }
            OnUi(delegate { PressLightKey(press); });
        }

        /// <summary>
        /// A press of the keyboard's light key: the main brightness goes to the next of 100, 75, 50, 25 and 0%, and from 0 to 100
        /// again. While it follows the screen its value is the screen's, so the key switches the lights off and back on, as
        /// the sun does. UI thread.
        /// </summary>
        void PressLightKey(LightKeyPress press)
        {
            bool one = press == LightKeyPress.Next;
            if (press == LightKeyPress.Off || press == LightKeyPress.On) SwitchLights(press == LightKeyPress.On, true);
            else if (Settings.MasterFollowsScreen) { if (one) SwitchLights(MasterBrightness <= 0.005, true); }
            else SetMasterBrightness(LightKeyStep(MasterBrightness, press), true, true);
            _store.Log("Light key: the main brightness is " + Math.Round(MasterBrightness * 100).ToString(CultureInfo.InvariantCulture) + "%");
        }

        /// <summary>The main brightness a press of the light key asks for (PressLightKey); a value between two steps goes to the nearest one on the way.</summary>
        static double LightKeyStep(double now, LightKeyPress press)
        {
            const double near = 0.005;
            if (press == LightKeyPress.Next && now <= near) return 1;
            double quarters = now * 4;
            return press == LightKeyPress.Brighter ? Math.Min(4, Math.Floor(quarters + 4 * near) + 1) / 4 : Math.Max(0, Math.Ceiling(quarters - 4 * near) - 1) / 4;
        }

        LedKeeperWatch _ledKeeper;                 // under _lock: the follow of MSI's LEDKeeper while Settings.FollowLedKeeper is on

        /// <summary>
        /// Settings › General "Follow the LEDKeeper app" (AppSettings.FollowLedKeeper; off by
        /// default, for the laptops whose lights do go dark): after each run of MSI's LEDKeeper - at every sign-in, unlock and some device changes it ends with a
        /// "Reset Effect", which left the reference machine's keyboard and light bar dark - the render loop hands every
        /// device its last state once more (AfterLedKeeper; how the end of a run is learnt: LedKeeperWatch). MSI's software
        /// is neither stopped nor changed. Called at the start and when the setting changes; nothing in the UI shots, where
        /// no controller is real.
        /// </summary>
        public void ConfigureLedKeeper()
        {
            LedKeeperWatch started = null, stopped = null;
            lock (_lock)
            {
                if (_shutdown) return;
                bool on = Settings.FollowLedKeeper && !UiTest.Enabled;
                // with the log for its own lines: its notification stopped, or works again
                if (on && _ledKeeper == null) _ledKeeper = started = new LedKeeperWatch(AfterLedKeeper, null, delegate(string line) { _store.Log("LEDKeeper: " + line); });
                else if (!on && _ledKeeper != null) { stopped = _ledKeeper; _ledKeeper = null; }
            }
            if (stopped != null) { stopped.Dispose(); _store.Log("LEDKeeper: no longer followed (switched off)"); }
            if (started != null)
            {
                started.Start();
                _store.Log("LEDKeeper: followed through " + (started.How ?? "nothing (the app is closing)") + " - after each of its runs the lighting is written again once");
            }
        }

        // thread-pool thread (LedKeeperWatch's settle time): a run of LEDKeeper that started at startedUtc (MinValue: its start
        // was not seen) finished at finishedUtc
        void AfterLedKeeper(DateTime startedUtc, DateTime finishedUtc)
        {
            string where;
            DateTime unlocked;
            lock (_lock)
            {
                if (_shutdown) return;
                // where the run fell beside the start-up animation - did its reset come while
                // the animation played (sometimes the bar plays none)? It is said, nothing is played again;
                // the line said when the run finished and nothing more
                where = LedKeeperOverlap(startedUtc, finishedUtc, _startupArmedUtc, _startupEndedUtc, _startupPending);
                unlocked = _unlockedUtc;
            }
            // from the moment it finished: a device written since - a new state, an edit - is left alone (RenderLoop.Reapply).
            // The line says what each device got, from the loop's report once it is done: it
            // said "the lighting written again once where it was not written since" whatever was done
            string run = "LEDKeeper: a run " + (startedUtc != DateTime.MinValue ? "from " + startedUtc.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture) + " to " : "that finished at ")
                         + finishedUtc.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture) + " (" + where + ")";
            // a streamed device's memory is written now, under its stream, only after a run
            // that came with a sign-in or an unlock (LedKeeperResetsStreams says why, and the line with it); after any other
            // run its stream goes on, and its memory waits for the stream's end - the write under the stream
            // blinked the lights at every run of LEDKeeper, whose runs at other times left the streams as they were
            string why = LedKeeperResetsStreams(startedUtc, finishedUtc, SignInClock.SignedInUtc(), unlocked);
            if (why != null) run += " - " + why;
            _loop.Reapply(finishedUtc, why != null, delegate(string done) { LogOffLoop(run + " - re-applied: " + done); });
        }

        /// <summary>A run of LEDKeeper that began at most this long after an unlock (seconds) came with it: LedKeeperResetsStreams.</summary>
        const double LedKeeperUnlockSeconds = 60;

        /// <summary>
        /// Whether MSI's reset in a run of LEDKeeper may have taken the streams off the
        /// lights, so that a streamed device's memory is written at once, under its stream (RenderLoop.Reapply's
        /// memoryReplaced; the commit shows the memory - black under a streamed zone - for a quarter of a second): the
        /// reason, for the log, or null when not. Yes for a run that came with a sign-in - it began less than
        /// SignInClock.StartUpSeconds after it, or before it - and for one that came with an unlock - it began at most
        /// LedKeeperUnlockSeconds after it, or before it and ended after it. Why these: on the reference machine on
        /// one day the keyboard showed none of its stream after the three runs of the sign-in (2, 18 and 65 s after it),
        /// on another the lights stayed dark after the run of an unlock, and once that run began 1 s after the
        /// unlock. The runs at other times - a USB drive plugged in or out; on some days one every few minutes - left the
        /// streams as they were (five runs with the follow switched off, measured), and the write
        /// under the streams after every run blinked the lights at each one of them. MSI's own log is the
        /// same line for line for both kinds of run; only the moment tells them apart. The moments are records of the wall
        /// clock (Windows' logon time, the run's process times, OnSessionLock's unlock): a clock set between two of them
        /// shifts the answer by its step, which the windows' width takes for steps of seconds. started = the run's start (UTC;
        /// MinValue = not seen: its end stands for it), finished = its end, signedIn = the session's sign-in (UTC;
        /// MinValue = not known), unlocked = its last unlock (UTC; MinValue = none since the app started). Static: the loop
        /// self-test reads its answers.
        /// </summary>
        static string LedKeeperResetsStreams(DateTime started, DateTime finished, DateTime signedIn, DateTime unlocked)
        {
            DateTime from = started != DateTime.MinValue ? started : finished;
            Func<TimeSpan, string> after = delegate(TimeSpan t) { return t.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture) + " s after"; };
            if (signedIn != DateTime.MinValue && (from - signedIn).TotalSeconds < SignInClock.StartUpSeconds)
                return "it came with the sign-in (" + (from >= signedIn ? after(from - signedIn) + " it" : "before it") + ")";
            if (unlocked != DateTime.MinValue && finished >= unlocked && (from - unlocked).TotalSeconds <= LedKeeperUnlockSeconds)
                return "it came with the unlock (" + (from >= unlocked ? after(from - unlocked) + " it" : "it ran over it") + ")";
            return null;
        }

        /// <summary>
        /// Where a run of LEDKeeper fell beside the start-up animation, on the start-up clock
        /// (0 = the moment it started the start-up triggers' clocks: ArmStartup), for AfterLedKeeper's line - e.g. "at 1.2 s to
        /// 9.3 s on the start-up clock; the start-up animation played until 3.0 s - they overlapped from 1.2 s to 3.0 s".
        /// started = the run's start (UTC; MinValue = not seen), finished = its end; clock = when the start-up clock started
        /// (UTC; MinValue = no start-up animation in this session), ended = when the start-up triggers let go (UTC; MinValue =
        /// still playing), waiting = the clock still waits for the controllers. Static: the loop self-test reads its sentences.
        /// </summary>
        static string LedKeeperOverlap(DateTime started, DateTime finished, DateTime clock, DateTime ended, bool waiting)
        {
            if (clock == DateTime.MinValue) return waiting ? "the start-up clock had not started yet" : "no start-up animation in this session";
            Func<double, string> at = delegate(double seconds) { return seconds.ToString("0.0", CultureInfo.InvariantCulture) + " s"; };
            bool startSeen = started != DateTime.MinValue;
            double s = startSeen ? (started - clock).TotalSeconds : 0, f = (finished - clock).TotalSeconds;
            double e = ended != DateTime.MinValue ? (ended - clock).TotalSeconds : double.PositiveInfinity;
            string text = (startSeen ? "at " + at(s) + " to " + at(f) : "its start not seen, its end at " + at(f)) + " on the start-up clock; the start-up animation "
                        + (ended != DateTime.MinValue ? "played until " + at(e) : "still plays");
            if (f <= 0) return text + " - the run was over before it began";
            if (!startSeen) return text + (f <= e ? " - the run ended while it played" : " - whether they overlapped is not known");
            if (s >= e) return text + " - the run came after it";
            return text + " - they overlapped from " + at(Math.Max(0, s)) + " to " + at(Math.Min(f, e));
        }

        /// <summary>
        /// A line for the log from the render thread - a re-apply's report (RenderLoop.Reapply's
        /// told) -: written on a pool thread, so that the loop does not wait for the file.
        /// </summary>
        void LogOffLoop(string line) { ThreadPool.QueueUserWorkItem(delegate { try { _store.Log(line); } catch { } }); }

        public void ToggleLights() { SwitchLights(MasterBrightness <= 0.005); }

        /// <summary>
        /// Nudges the main brightness by delta (hotkeys), clamped to 0..1 - not while it follows the
        /// screen (MasterFollowsScreen): the value went to the lights for a quarter second, was written into the profile and
        /// fired the "brightness raised / lowered" triggers, and the next look at the screen took it back (OnScreenTimer).
        /// The command and the schedule leave it alone then too (RunCommand, RunScheduleEntry).
        /// </summary>
        public void NudgeBrightness(double delta)
        {
            if (Settings.MasterFollowsScreen) { _store.Log("Brightness hotkey: the main brightness follows the screen - left as it is"); return; }
            SetMasterBrightness(Math.Max(0, Math.Min(1, MasterBrightness + delta)), true);
        }

        /// <summary>UI shots: the light drivers of the pictured machine that have no match list (a made-up controller each: BuildZones).</summary>
        readonly List<Package> _uiMadeUpDrivers = new List<Package>();

        /// <summary>
        /// UI shots without --ui-machine: the reference machine - the laptop the built-in device packages were
        /// made on, found in their data, not named here: the first board a built-in device package names ("boards"). It
        /// has the controllers of every built-in package that names that board - a keyboard's first, so the keyboard is the
        /// first zone -, its board code and the first product those packages name (recognition matches by either, as on
        /// the laptop). Returns the drivers of its controllers; no such board: none, and a laptop no package names.
        /// </summary>
        List<string> UiTestReferenceMachine(out MachineIdentity machine)
        {
            var drivers = new List<string>();
            string board = null, product = "";
            List<Package> devices = _packages.OfType(PackageTypes.Device);
            // the board most built-in packages name - a laptop with several controllers is named by each of
            // their packages -, at a tie the one a keyboard's package names, then the store's order. Until then it was the
            // first board of the store's order: a single new package that named its laptop, with an id coming first, took
            // the pictures over (and with a driver that finds its own controllers the run stopped).
            var named = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var withKeyboard = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var order = new List<string>();
            foreach (Package p in devices)
            {
                if (p.IsDesign || p.Source != PackageSource.Embedded) continue;
                List<object> boards = PackageJson.GetArray(p.Manifest, "boards");
                if (boards == null) continue;
                bool keyboardZone = DevicePackages.KeyboardZoneId(p) != null;
                foreach (object b in boards)
                {
                    string code = Convert.ToString(b, CultureInfo.InvariantCulture);
                    if (string.IsNullOrEmpty(code)) continue;
                    int n;
                    named[code] = named.TryGetValue(code, out n) ? n + 1 : 1;
                    if (!order.Exists(o => string.Equals(o, code, StringComparison.OrdinalIgnoreCase))) order.Add(code);
                    if (keyboardZone) withKeyboard.Add(code);
                }
            }
            foreach (string code in order)
                if (board == null || named[code] > named[board] || (named[code] == named[board] && withKeyboard.Contains(code) && !withKeyboard.Contains(board))) board = code;
            if (board == null) { machine = MachineIdentity.Of("NB-0000", "Some other laptop", ""); return drivers; }
            var ofBoard = new List<Package>();
            int keyboards = 0;
            foreach (Package p in devices)
            {
                if (p.IsDesign || p.Source != PackageSource.Embedded) continue;
                List<object> boards = PackageJson.GetArray(p.Manifest, "boards");
                bool names = false;
                if (boards != null) foreach (object b in boards) if (string.Equals(Convert.ToString(b, CultureInfo.InvariantCulture), board, StringComparison.OrdinalIgnoreCase)) names = true;
                if (!names) continue;
                if (DevicePackages.KeyboardZoneId(p) != null) ofBoard.Insert(keyboards++, p); else ofBoard.Add(p);
            }
            foreach (Package p in ofBoard)
            {
                if (product.Length == 0)
                {
                    List<object> products = PackageJson.GetArray(p.Manifest, "products");
                    if (products != null && products.Count > 0) product = Convert.ToString(products[0], CultureInfo.InvariantCulture).Replace("*", "").Replace("?", "").Trim();
                }
                if (p.RequiresDriver.Length > 0 && !drivers.Contains(p.RequiresDriver)) drivers.Add(p.RequiresDriver);
            }
            machine = MachineIdentity.Of(board, product, "");
            return drivers;
        }

        /// <summary>The light drivers "--ui-machine driver:&lt;id&gt;[,&lt;id&gt;…]" names, or null for any other machine (or outside the shots).</summary>
        static string[] UiTestDrivers()
        {
            if (!UiTest.Enabled || !UiTest.Machine.StartsWith("driver:", StringComparison.Ordinal)) return null;
            var ids = new List<string>();
            foreach (string part in UiTest.Machine.Substring("driver:".Length).Split(',')) if (part.Trim().Length > 0) ids.Add(part.Trim());
            return ids.ToArray();
        }

        /// <summary>A laptop a device package for this driver names: a first start is tried on it as its owner has it, with nothing chosen before. null when none names one.</summary>
        MachineIdentity LaptopOf(string driver)
        {
            foreach (Package p in _packages.OfType(PackageTypes.Device))
            {
                List<object> products = PackageJson.GetArray(p.Manifest, "products");
                if (!p.IsDesign && p.RequiresDriver == driver && products != null && products.Count > 0)
                    return MachineIdentity.Of("", ((string)products[0]).Replace("*", "").Trim(), "");
            }
            return null;
        }

        /// <summary>
        /// The development machine names no board, so recognition would ask which package to use: the shots
        /// take, for each named driver's controller, its first device package that is not a design (the one a developer
        /// is making - the store's order, by id).
        /// </summary>
        Dictionary<string, string> DevMachineChoices(string[] drivers)
        {
            var choices = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string id in drivers)
            {
                Package dp = _packages.Find(id);
                if (dp == null || dp.Type != PackageTypes.LightDriver) continue;
                HidInfo h = DeviceManager.HidOf(dp);
                var c = new FoundController();
                c.Driver = dp; c.Hid = h; c.Key = h != null ? DeviceKeys.Make(id, h.Vid, h.Pid, Math.Max(0, h.Interface)) : DeviceKeys.Make(id, 0, 0, 0);
                foreach (Package p in _packages.OfType(PackageTypes.Device))
                    if (!p.IsDesign && Recognition.Fits(p, c)) { choices[c.Key] = p.Id; break; }
            }
            return choices;
        }

        /// <summary>
        /// The host the drivers open their devices on: whether they may touch hardware, the app's log, the start's HID
        /// enumeration, and the objects their drivers share - made by the drivers, disposed at the app's exit.
        /// </summary>
        DriverHost NewDriverHost()
        {
            var host = new DriverHost(Settings);   // with the options the settings keep for the drivers (OptionsOf)
            host.NoHardware = UiTest.Enabled;
            host.Log = delegate(string line) { _store.Log("Device: " + line); };
            host.HidPaths = _startPaths;
            return host;
        }

        /// <summary>
        /// The machine's zones from recognition (DeviceManager): the controllers found, and the ones seen on
        /// this machine before - they can enumerate seconds after the start. The drivers open their devices on one host
        /// (the objects they share live there: e.g. the SteelSeries drivers' hub). The pages are built from these
        /// zones: a laptop with the keyboard controller alone has the keyboard alone; a machine where no controller is
        /// known has no zones (the setup page says so).
        /// </summary>
        List<LightingZone> BuildZones(List<HidInfo> hids, MachineIdentity machine, AppSettings s)
        {
            DriverHost host = NewDriverHost();
            _driverHost = host;   // the developer tools open a controller without a device package on it (OpenController)
            var expected = new List<string>(s.SeenDevices);
            var madeUp = new List<FoundController>();
            if (UiTest.Enabled)
            {
                // a made-up machine has what it is said to have, whatever the shots' settings saw before
                if (UiTest.Machine.Length > 0) expected.Clear();
                if (UiTest.Machine == "simulator") madeUp.Add(DeviceManager.MadeUp(_packages.Find("simulator")));
                // a driver of the pictured machine without a match list has no interface to be found by: its
                // controller is made up, found, with a locator (at first it was only expected, without one - see
                // DeviceManager.MadeUp) - a named driver's (--ui-machine driver:<id>) and the reference machine's alike
                foreach (Package dp in _uiMadeUpDrivers) madeUp.Add(DeviceManager.MadeUp(dp));
            }
            // nothing found and nothing seen before is a machine without a controller the app knows: no zones (the
            // setup page says so and lists what Windows has); at first the app expected one keyboard controller
            // here
            _seenBefore = new HashSet<string>(expected, StringComparer.Ordinal);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            IDictionary<string, string> choices = s.DeviceChoices;
            string[] devDrivers = UiTestDrivers();
            if (devDrivers != null && !(UiTest.Answering && LaptopOf(devDrivers[0]) != null)) choices = DevMachineChoices(devDrivers);
            ZoneSetup setup = DeviceManager.Build(hids, madeUp, machine, expected, choices, _packages, host, s.UnusedLights);
            _unusedAtStart = new HashSet<string>(s.UnusedLights, StringComparer.Ordinal);
            var sb = new StringBuilder();
            sb.Append("Recognition: machine ").Append(machine).Append("; ").Append(hids.Count).Append(" HID interfaces; ").Append(setup.Present.Count).Append(" controller(s) found");
            foreach (PackageChoice ch in setup.Choices) sb.Append("\r\n    ").Append(ch.Describe());
            foreach (string note in setup.Notes) sb.Append("\r\n    ").Append(note);
            sb.Append("\r\n    zones: ");
            for (int i = 0; i < setup.Zones.Count; i++) sb.Append(i > 0 ? ", " : "").Append(setup.Zones[i].Zone.Id).Append(" (").Append(setup.Zones[i].Zone.Package != null ? setup.Zones[i].Zone.Package.Id : "-").Append(")");
            sb.Append(" [").Append(sw.ElapsedMilliseconds).Append(" ms]");
            _store.Log(sb.ToString());
            // a controller seen now is expected from now on (a boot where it enumerates late still has its zones), and
            // a row of sessions that missed it is broken (ForgetDevicesNotSeen)
            if (!UiTest.Enabled)
            {
                bool changed = false;
                foreach (FoundController c in setup.Present)
                {
                    if (!s.SeenDevices.Contains(c.Key)) { s.SeenDevices.Add(c.Key); changed = true; }
                    if (s.MissedSessions.Remove(c.Key)) changed = true;
                }
                if (changed) _store.SaveSettings();   // (it never throws: AppStore.SaveSettings)
            }
            FirstZoneFoundAtStart = setup.Zones.Count > 0 && setup.Present.Exists(c => c.Key == KeyOf(setup.Zones[0].Device));
            // with the zones whose device takes no frames: the default profile's start-up sweep
            // waits for a bar that plays it as a device program alone (DefaultProfile.KeyboardWaitsForBar)
            var noFrames = new List<string>();
            foreach (LightingZone lz in setup.Zones) if ((CapsOf(lz.Device) & LightCaps.Stream) == 0) noFrames.Add(lz.Zone.Id);
            ZoneInfo.SetCurrent(setup.Zones.ConvertAll(lz => lz.Zone), noFrames);
            _setup = setup;
            _machine = machine;
            _hids = hids;
            return setup.Zones;
        }

        // ------------------------------------------------------------------ hardware: the controllers and their packages

        ZoneSetup _setup;              // what recognition made of this machine at the start
        MachineIdentity _machine;      // …and the machine it made it of
        DriverHost _driverHost;        // …and the host its drivers opened their devices on (the objects they share: a writer thread, a write group)
        HashSet<string> _seenBefore = new HashSet<string>(StringComparer.Ordinal);   // the device keys seen on this machine before this start

        /// <summary>
        /// The controllers whose device package wants the user's word (the setup page asks again), in zone order: one
        /// recognition could not choose for (several fit, or none names this laptop), one found for the first time on
        /// this machine, and one whose remembered package is gone. A choice the user made (Remembered) is never asked
        /// about again; a controller seen before whose package recognition chose is used as it is. The setup page asks.
        /// </summary>
        public List<PackageChoice> ControllersToAsk()
        {
            var list = new List<PackageChoice>();
            Dictionary<string, string> choices = Settings.DeviceChoices;
            foreach (PackageChoice ch in ControllersInZoneOrder())
            {
                if (ch.Controller == null || ch.Reason == ChoiceReason.Remembered || ch.Unused) continue;
                string key = ch.Controller.Key;
                bool present = _setup != null && _setup.Present.Exists(c => c.Key == key);
                if (!present) continue;   // not here now: nothing to show it on (it is asked about when it comes)
                // a choice recognition did not keep at the start: its package is gone (or fits the driver no more) - unless the
                // user chose one in this session (Change package with "Later"): that one takes effect with the next start
                string remembered = null;
                bool hasChoice = choices != null && choices.TryGetValue(key, out remembered) && remembered != null;
                bool pending = hasChoice && ch.Candidates.Exists(p => p.Id == remembered);
                if (pending) continue;
                bool none = ch.Package == null && ch.Candidates.Count > 0;
                bool isNew = !_seenBefore.Contains(key);
                bool gone = hasChoice;
                if (none || isNew || gone) list.Add(ch);
            }
            return list;
        }

        /// <summary>The setup page has something to ask (ControllersToAsk is not empty).</summary>
        public bool NeedsAsking { get { return ControllersToAsk().Count > 0; } }

        /// <summary>
        /// The controllers a light driver takes now that this session has no zones for - plugged in (or enabled)
        /// after the start, never seen on this machine: their zones come with a restart. A read-only look at the HID
        /// interfaces (their attributes and report sizes; nothing is sent) and at what the drivers that find their own
        /// controllers report (IControllerFinder). The shots have none.
        /// </summary>
        public List<FoundController> NewControllers()
        {
            var list = new List<FoundController>();
            if (UiTest.Enabled || _setup == null) return list;
            List<HidInfo> hids;
            try { hids = HidInfo.Scan(); } catch { return list; }
            var known = new HashSet<string>(StringComparer.Ordinal);
            foreach (PackageChoice ch in _setup.Choices) if (ch.Controller != null) known.Add(ch.Controller.Key);
            foreach (FoundController c in DeviceManager.FindControllers(hids, _packages, _driverHost ?? NewDriverHost(), null))
                if (!known.Contains(c.Key)) list.Add(c);
            return list;
        }
        List<HidInfo> _hids = new List<HidInfo>();   // …and the HID interfaces it looked at (the start's scan; the shots: the made-up ones)

        /// <summary>A copy of the HID interfaces the start looked at (the shots: their made-up ones): the shots' installer window lists their controllers.</summary>
        public List<HidInfo> StartHids { get { return new List<HidInfo>(_hids ?? new List<HidInfo>()); } }

        /// <summary>
        /// The lighting part of the reports (Diagnostics, "Copy diagnostics"): this machine, every controller
        /// recognition found or expects - its driver, its device package and why, its zones, its device's own state -, and
        /// the render loop device by device. Any thread; cheap.
        /// </summary>
        public string DevicesText()
        {
            var sb = new StringBuilder();
            MachineIdentity m = _machine;
            if (m != null) sb.AppendLine("Machine: " + m);
            ZoneSetup setup = _setup;
            if (setup != null)
            {
                if (setup.Choices.Count == 0) sb.AppendLine("Lighting controllers: none found");
                foreach (PackageChoice ch in ControllersInZoneOrder())
                {
                    // short lines: the box does not wrap, and "Copy diagnostics" pastes into narrow message windows
                    string key = ch.Controller != null ? ch.Controller.Key : "?";
                    sb.AppendLine("Controller " + key + " - " + (ch.Controller != null && ch.Controller.Driver != null ? ch.Controller.Driver.Name : "?"));
                    if (ch.Package != null) sb.Append("    package ").Append(ch.Package.Id).Append(' ').Append(ch.Package.Version).Append(" (").Append(ch.Reason).Append(')');
                    else sb.Append("    no device package (").Append(ch.Reason).Append(", ").Append(ch.Candidates.Count).Append(" fit the driver)");
                    List<ZoneInfo> zs = ZonesOfDevice(key);
                    if (zs.Count > 0) sb.Append(", zones ").Append(string.Join(", ", zs.ConvertAll(z => z.Id + " (" + z.Leds.Length + (z.Leds.Length == 1 ? " LED)" : " LEDs)")).ToArray()));
                    sb.AppendLine();
                    ILightingDevice d = DeviceOfKey(key);
                    if (d != null)
                    {
                        string diag;
                        try { diag = d.Diagnostics(); } catch (Exception ex) { diag = "diagnostics failed: " + ex.Message; }
                        sb.AppendLine("    " + StatusOf(d) + (PresentOf(d) ? "" : " (not seen yet in this session)") + "; caps " + CapsOf(d));
                        foreach (string part in (diag ?? "").Split(new[] { "; " }, StringSplitOptions.RemoveEmptyEntries)) sb.AppendLine("    " + part);
                    }
                }
            }
            RenderStats st = _loop.Stats;
            if (st != null)
            {
                sb.AppendLine("Render: " + st.Fps.ToString("0.0", CultureInfo.InvariantCulture) + " fps, " + st.FrameMs.ToString("0.00", CultureInfo.InvariantCulture) + " ms/frame, " + st.FramesHeld + " frame(s) held back while a memory was written");
                foreach (DeviceStats ds in st.Devices)
                {
                    sb.Append("    ").Append(ds.Label).Append(':');
                    for (int i = 0; i < ds.ZoneIds.Length; i++) sb.Append(' ').Append(ds.ZoneIds[i]).Append(' ').Append(ds.Modes[i]).Append(i < ds.ZoneIds.Length - 1 ? "," : "");
                    sb.Append("; frames ").Append(ds.FramesSent).Append(" sent, ").Append(ds.FramesSkipped).Append(" unchanged, ").Append(ds.FramesFailed).Append(" failed");
                    if (ds.Streaming) sb.Append("; last second: longest gap ").Append(ds.GapMs.ToString("0.0", CultureInfo.InvariantCulture)).Append(" ms, slowest hand-over ").Append(ds.WriteMs.ToString("0.0", CultureInfo.InvariantCulture)).Append(" ms");
                    sb.AppendLine();
                }
            }
            sb.Append("Render error: " + (_loop.LastError ?? "none"));
            return sb.ToString();
        }

        /// <summary>
        /// The Developers tab's hardware information: this machine as recognition sees it, the light drivers of
        /// the exe with what each matches, the HID interfaces Windows has now - read-only: ids, usage, report sizes, and the
        /// driver that takes each -, the device packages chosen and the reading sources. The shots list their made-up machine.
        /// </summary>
        public string HardwareInfo()
        {
            var sb = new StringBuilder();
            MachineIdentity m = UiTest.Enabled ? _machine : MachineIdentity.Read();
            if (m != null)
            {
                // the fields Windows has (a made-up machine of the shots names three of them)
                var parts = new List<string>();
                if (m.Board.Length > 0) parts.Add("board " + m.Board);
                if (m.Product.Length > 0) parts.Add("product " + m.Product);
                if (m.Family.Length > 0) parts.Add("family " + m.Family);
                if (m.Sku.Length > 0) parts.Add("SKU " + m.Sku);
                if (m.Manufacturer.Length > 0) parts.Add("maker " + m.Manufacturer);
                sb.AppendLine("Machine");
                sb.AppendLine("  " + (parts.Count > 0 ? string.Join(", ", parts.ToArray()) : "the system names nothing"));
                sb.AppendLine();
            }
            sb.AppendLine("Light drivers in this app");
            foreach (string id in DeviceManager.DriverIds())
            {
                Package p = _packages.Find(id);
                sb.Append("  ").Append(id).Append(p != null ? " " + p.Version + " - " + p.Name : " (its package is missing)");
                List<DriverMatch> ms = p != null ? Recognition.MatchesOf(p) : new List<DriverMatch>();
                sb.Append(ms.Count > 0 ? "; matches " + string.Join("; ", ms.ConvertAll(x => x.ToString()).ToArray())
                          : DeviceManager.Driver(id) is IControllerFinder ? "; finds its controllers itself" : "; matches no HID interface");
                sb.AppendLine();
            }
            sb.AppendLine();
            List<HidInfo> hids;
            if (UiTest.Enabled) hids = _hids ?? new List<HidInfo>();
            else { try { hids = HidInfo.Scan(); } catch (Exception ex) { hids = new List<HidInfo>(); sb.AppendLine("HID scan failed: " + ex.Message); } }
            sb.AppendLine("HID interfaces now: " + hids.Count + (UiTest.Enabled ? " (made up for the shots)" : ""));
            AppendHidList(sb, hids, _packages, true);
            // the controllers the drivers that find their own report now (IControllerFinder; the shots ask none)
            if (!UiTest.Enabled)
            {
                List<FoundController> own = DeviceManager.FindControllers(new List<HidInfo>(), _packages, _driverHost ?? NewDriverHost(), null);
                if (own.Count > 0)
                {
                    sb.AppendLine();
                    sb.AppendLine("Found by their drivers now: " + own.Count);
                    foreach (FoundController c in own) sb.AppendLine("  " + c.Key + (c.Hid != null && !string.IsNullOrEmpty(c.Hid.Path) ? " (" + c.Hid.Path + ")" : ""));
                }
            }
            sb.AppendLine();
            sb.AppendLine("Device packages chosen");
            foreach (PackageChoice ch in ControllersInZoneOrder())
                sb.AppendLine("  " + (ch.Controller != null ? ch.Controller.Key : "?") + " -> " + (ch.Package != null ? ch.Package.Id + " " + ch.Package.Version : "none") + " (" + ch.Reason + ")");
            sb.AppendLine();
            sb.AppendLine("Reading sources");
            sb.Append(SignalBus.Diagnostics());
            return sb.ToString().TrimEnd();
        }

        /// <summary>
        /// The HID interfaces the start looked at (read-only facts: ids, usage, report sizes - nothing was
        /// sent): the ones a light driver's match list took, then the vendor-defined ones no driver took - where no controller
        /// was found, every one: the laptop's controller is one of them, and need not be vendor-defined -, then
        /// the notes the drivers left (AppendHidList). The diagnostics card (Settings › Developers), the Setup page and the copied report show it. The shots
        /// instance lists its made-up interfaces.
        /// </summary>
        public string HidReport()
        {
            var sb = new StringBuilder();
            List<HidInfo> hids = _hids ?? new List<HidInfo>();
            sb.AppendLine("HID interfaces at the start: " + hids.Count + (UiTest.Enabled ? " (made up for the shots)" : ""));
            AppendHidList(sb, hids, _packages, _setup != null && _setup.Choices.Count == 0);
            return sb.ToString().TrimEnd();
        }

        /// <summary>
        /// The one builder of a list of HID interfaces for the reports: the ones a light driver's
        /// match list takes ("  &lt;interface&gt; → &lt;driver&gt;"), then those no driver takes - every one (everyInterface: the
        /// Developers tab's hardware information, a report without a controller) or only the vendor-defined ones (usage page 0xFF00 and up; keyboards, mice
        /// and consumer keys are no lighting controllers) -, then a line for each note the drivers left, e.g. a second
        /// controller with the same ids (only the first is driven). HidReport and HardwareInfo each had a list of
        /// their own, and only HardwareInfo's had the notes - the diagnostics card, the Setup page and the copied report never
        /// said that a second identical controller was left out. Read-only: no driver's finder is asked, nothing is sent.
        /// </summary>
        static void AppendHidList(StringBuilder sb, List<HidInfo> hids, PackageStore packages, bool everyInterface)
        {
            var taken = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var notes = new List<string>();
            foreach (FoundController c in DeviceManager.FindControllers(hids, packages, null, notes))
                if (c.Hid != null && c.Hid.Path != null) taken[c.Hid.Path] = c.DriverId;
            foreach (HidInfo h in hids)
            {
                string drv;
                if (h.Path != null && taken.TryGetValue(h.Path, out drv)) sb.AppendLine("  " + h + " → " + drv);
            }
            int other = 0;
            foreach (HidInfo h in hids)
            {
                if (h.Path != null && taken.ContainsKey(h.Path)) continue;
                if (!everyInterface && h.UsagePage < 0xFF00) continue;
                if (other++ == 0) sb.AppendLine(everyInterface ? "  no driver takes them:" : "  vendor-defined, no driver takes them:");
                sb.AppendLine("    " + h);
            }
            foreach (string n in notes) sb.AppendLine("  note: " + n);
        }

        /// <summary>This machine as the start read it (board, product, family); the shots: the made-up machine.</summary>
        public MachineIdentity Machine { get { return _machine; } }

        /// <summary>
        /// The controllers recognition found or expects, in the order of their zones (the loop's: a keyboard's first on
        /// a laptop that has one, as the pages and the start page have them); a controller without zones here - no
        /// package chosen - comes last.
        /// </summary>
        public List<PackageChoice> ControllersInZoneOrder()
        {
            var list = new List<PackageChoice>();
            ZoneSetup setup = _setup;
            if (setup == null) return list;
            List<ZoneInfo> loopZones = _loop.Zones;
            var rank = new Dictionary<PackageChoice, int>();
            for (int i = 0; i < setup.Choices.Count; i++)
            {
                PackageChoice ch = setup.Choices[i];
                List<ZoneInfo> zs = ZonesOfDevice(ch.Controller != null ? ch.Controller.Key : "");
                int first = zs.Count > 0 ? loopZones.FindIndex(z => z.Id == zs[0].Id) : -1;
                rank[ch] = (first >= 0 ? first : 100000) * 1000 + i;   // the zone's place first, then recognition's order
                list.Add(ch);
            }
            list.Sort((a, b) => rank[a].CompareTo(rank[b]));
            return list;
        }

        /// <summary>The device the loop drives for a controller (by the device key recognition gave it: KeyOf), or null: no package was chosen for it, or its driver could not open it.</summary>
        public ILightingDevice DeviceOfKey(string deviceKey)
        {
            foreach (ZoneInfo z in _loop.Zones)
            {
                ILightingDevice d = _loop.DeviceOf(z.Id);
                if (d != null && string.Equals(KeyOf(d), deviceKey, StringComparison.Ordinal)) return d;
            }
            return null;
        }

        /// <summary>
        /// The other programs known to drive this machine's lighting controllers
        /// (OtherLightingSoftware): the "otherSoftware" of the packages of their light drivers and of the code those
        /// drivers share (a driver's "requires": { "library" }), for the controllers recognition found now or knows from an
        /// earlier start (its choices). Every package the app has counted until then: on a laptop without one controller
        /// of those drivers, a program of their lists running was still logged as lighting software of its controllers,
        /// and a young boot waited for it; a signal driver's program counted as lighting software too
        /// (its programs are ReadersOf's now).
        /// </summary>
        List<string> OtherSoftwareOf(IEnumerable<PackageChoice> choices)
        {
            var drivers = new List<Package>();
            if (choices != null)
                foreach (PackageChoice ch in choices)
                    if (ch != null && ch.Controller != null && ch.Controller.Driver != null) drivers.Add(ch.Controller.Driver);
            return ListedBy(drivers, _packages.Find);
        }

        /// <summary>
        /// The other programs that use the same sources as the signal drivers in use (the
        /// SignalBus's: this machine's, or the ones a made-up machine of the shots names): the "otherSoftware" of their
        /// packages and of the code they share. The app names the running ones in its log and diagnostics, apart from the
        /// lighting software (OtherLightingSoftware), as the guide for signal drivers says; the first change
        /// (OtherSoftwareOf) left them read nowhere.
        /// </summary>
        List<string> ReadersOf(IEnumerable<ISignalDriver> sources)
        {
            var drivers = new List<Package>();
            if (sources != null)
                foreach (ISignalDriver d in sources)
                {
                    Package p = _packages.Find(SignalDrivers.SafeId(d));   // the built-in "windows" source has no package
                    if (p != null && p.Type == PackageTypes.SignalDriver) drivers.Add(p);
                }
            return ListedBy(drivers, _packages.Find);
        }

        /// <summary>The "otherSoftware" of these driver packages and of the libraries they require (find: the package store's lookup), each package read once.</summary>
        static List<string> ListedBy(IEnumerable<Package> drivers, Func<string, Package> find)
        {
            var names = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (Package driver in drivers)
            {
                foreach (Package pk in new[] { driver, driver.RequiresLibrary.Length > 0 ? find(driver.RequiresLibrary) : null })
                {
                    if (pk == null || !seen.Add(pk.Id)) continue;
                    List<object> listed = PackageJson.GetArray(pk.Manifest, "otherSoftware");
                    if (listed != null) foreach (object o in listed) { string n = o as string; if (!string.IsNullOrEmpty(n)) names.Add(n); }
                }
            }
            return names;
        }

        /// <summary>
        /// The packages are named after what they light since then, not after a laptop (the built-in
        /// keyboard and bar + logo packages had a laptop's name in their ids before): a controller's package the
        /// settings remember by an old id is remembered by the new one - recognition keeps the user's choice, and the
        /// setup page does not ask again. Before the zones are built.
        /// </summary>
        void CarryOverFormerIds(AppSettings s)
        {
            if (s == null) return;
            List<string> lines = _packages.CarryOverFormerIds(s.DeviceChoices);
            foreach (string line in lines) _store.Log("Packages: " + line);
            if (lines.Count > 0 && !UiTest.Enabled) _store.SaveSettings();
        }

        /// <summary>
        /// The controllers the LED mapping tool can light, in zone order: the ones the loop drives, and the ones
        /// found now whose driver is in the app but for which no device package was chosen (the tool opens those itself).
        /// </summary>
        public List<PackageChoice> MappableControllers()
        {
            var list = new List<PackageChoice>();
            ZoneSetup setup = _setup;
            foreach (PackageChoice ch in ControllersInZoneOrder())
            {
                if (ch.Controller == null) continue;
                string key = ch.Controller.Key;
                bool present = setup != null && setup.Present.Exists(c => c.Key == key);
                if (DeviceOfKey(key) != null || (present && DeviceManager.Driver(ch.Controller.DriverId) != null)) list.Add(ch);
            }
            return list;
        }

        /// <summary>
        /// A device for a controller the loop does not drive (no device package was chosen for it), opened
        /// by its driver on the host the start used (where its driver's shared objects are, e.g. the SteelSeries hub),
        /// for the developer tools' volatile frames only: nothing queues a memory state on it. null, with the reason,
        /// when it cannot be opened - a Sentence: the tools show it in the user's language, the log
        /// in English.
        /// </summary>
        public ILightingDevice OpenController(FoundController c, out Sentence error)
        {
            error = null;
            if (c == null) { error = new Sentence("no controller was given"); return null; }
            ILightingDriver d = DeviceManager.Driver(c.DriverId);
            if (d == null) { error = new Sentence("the driver {0} is not part of this app", c.DriverId); return null; }
            DriverHost host = _driverHost;
            if (host == null) { host = NewDriverHost(); _driverHost = host; }
            try
            {
                ILightingDevice dev = d.Open(c, host);
                if (dev == null) error = new Sentence("{0} cannot drive this controller", c.DriverId);
                else lock (_lock) _toolDevices.Add(dev);   // disposed at the exit like the loop's devices
                // the log line outside _lock, here and in the tools' lines below: the log has its own
                // lock (AppStore.Log), and _lock held through the file write kept the trigger timers, the device watch and
                // the pages' reads of the profile waiting for nothing
                _store.Log("Hardware: " + c.Key + " opened for the developer tools" + (dev == null ? " - failed: " + error : " (its driver's frames only)"));
                return dev;
            }
            catch (Exception ex)
            {
                error = Sentence.Plain(L.Why(ex));
                _store.Log("Hardware: " + c.Key + " could not be opened for the developer tools: " + ex.Message);
                return null;
            }
        }

        /// <summary>The loop's zones a controller's device drives (by the device key recognition gave it: KeyOf), in the loop's order.</summary>
        public List<ZoneInfo> ZonesOfDevice(string deviceKey)
        {
            var list = new List<ZoneInfo>();
            foreach (ZoneInfo z in _loop.Zones)
            {
                ILightingDevice d = _loop.DeviceOf(z.Id);
                if (d != null && string.Equals(KeyOf(d), deviceKey, StringComparison.Ordinal)) list.Add(z);
            }
            return list;
        }

        /// <summary>
        /// Shows the check of a controller's device package (PackageCheck): on the zones its device drives, the
        /// LEDs the package names light green and the rest go dark, whatever the main brightness, until StopCheck -
        /// streamed where the device takes pictures (RenderLoop.SetTestDesigns: a zone that plays from its memory gets the
        /// dark table a stream needs written there, and its design back afterwards; a device that takes no pictures is left
        /// as it is: nothing of a check goes into its memory, and HardwareFlows.Check says so). Returns the check
        /// LEDs by zone id (empty: the controller has no zones here). (it said "in volatile frames
        /// only", which the memory's dark table is not.)
        /// </summary>
        public Dictionary<string, List<int>> StartCheck(PackageChoice choice)
        {
            var result = new Dictionary<string, List<int>>(StringComparer.Ordinal);
            if (choice == null || choice.Controller == null || choice.Package == null) return result;
            List<ZoneInfo> zones = ZonesOfDevice(choice.Controller.Key);
            result = PackageCheck.CheckLeds(choice.Package, zones);
            var designs = new Dictionary<string, DeviceDesign>(StringComparer.Ordinal);
            foreach (ZoneInfo z in zones)
            {
                List<int> leds;
                if (result.TryGetValue(z.Id, out leds)) designs[z.Id] = PackageCheck.Design(leds);
            }
            _loop.SetTestDesigns(designs);
            var sb = new StringBuilder();
            foreach (KeyValuePair<string, List<int>> kv in result)
            {
                if (sb.Length > 0) sb.Append("; ");
                sb.Append(kv.Key).Append(':');
                foreach (int id in kv.Value) sb.Append(" 0x").Append(id.ToString("X2", CultureInfo.InvariantCulture));
            }
            _store.Log("Hardware: check of " + choice.Package.Id + " on " + choice.Controller.Key + " - green: " + sb);
            return result;
        }

        /// <summary>
        /// The welcome's check of one zone (WelcomePage): these LEDs of it green, the rest of it and every other zone dark, until
        /// StopCheck - in frames, as StartCheck's. inMemory: the zone's controller takes no frames and its user allowed the
        /// write: the green goes into its memory, as any lighting of that zone does, and StopCheck writes its design back; the
        /// other zones go on as they are.
        /// </summary>
        public void LightOnly(ZoneInfo zone, ICollection<int> leds, bool inMemory)
        {
            var designs = new Dictionary<string, DeviceDesign>(StringComparer.Ordinal);
            if (inMemory)
            {
                DeviceDesign d = leds.Count > 0 ? PackageCheck.AllGreen() : PackageCheck.Design(null);   // (none: a keyboard of one color, asked whether it is dark)
                d.Mode = RenderMode.Hardware;
                designs[zone.Id] = d;
            }
            else foreach (ZoneInfo z in _loop.Zones) designs[z.Id] = PackageCheck.Design(z.Id == zone.Id ? leds : null);
            _loop.SetTestDesigns(designs, inMemory);
            _store.Log("Welcome: " + zone.Id + " - " + leds.Count + " of its " + zone.Leds.Length + " LEDs lit" + (inMemory ? ", written into the controller's memory (allowed by the user)" : ""));
        }

        /// <summary>Ends a check (StartCheck, LightOnly): the zones show their designs again.</summary>
        public void StopCheck()
        {
            _loop.SetTestDesigns(null);
            _store.Log("Hardware: check ended");
        }

        /// <summary>
        /// Remembers the user's device package for a controller (AppSettings.DeviceChoices): recognition keeps it on
        /// this machine from the next start on, while the package is there and still fits the controller's driver.
        /// </summary>
        public void RememberChoice(string deviceKey, string packageId)
        {
            if (string.IsNullOrEmpty(deviceKey) || string.IsNullOrEmpty(packageId)) return;
            AppSettings s = Settings;
            if (s.DeviceChoices == null) s.DeviceChoices = new Dictionary<string, string>(StringComparer.Ordinal);
            string had;
            if (s.DeviceChoices.TryGetValue(deviceKey, out had) && had == packageId) return;
            s.DeviceChoices[deviceKey] = packageId;
            _store.SaveSettings();
            _store.Log("Hardware: " + deviceKey + " → " + packageId + " (the user's choice; used from the next start)");
        }

        HashSet<string> _unusedAtStart = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>The user does not use these lights: all of a controller's, or with zoneId (the app's) those of one zone.</summary>
        public bool IsUnused(string deviceKey, string zoneId = null)
        {
            List<string> all = Settings.UnusedLights;
            return all.Contains(deviceKey) || zoneId != null && all.Contains(deviceKey + "/" + ZoneIds.PackageZoneId(zoneId));
        }

        /// <summary>"Not mine": from the next start on these lights have no zone - not tested, not shown, not lit by the app. zoneId null: all of the controller's.</summary>
        public void LeaveLights(string deviceKey, string zoneId = null)
        {
            string what = zoneId != null ? deviceKey + "/" + ZoneIds.PackageZoneId(zoneId) : deviceKey;
            if (Settings.UnusedLights.Contains(what)) return;
            Settings.UnusedLights.Add(what);
            _store.SaveSettings();
            _store.Log("Hardware: " + what + " is not used (the user's word; from the next start)");
        }

        /// <summary>All of a controller's lights are the user's again: a package was chosen for it.</summary>
        public void UseLights(string deviceKey)
        {
            if (Settings.UnusedLights.RemoveAll(u => u == deviceKey || u.StartsWith(deviceKey + "/", StringComparison.Ordinal)) == 0) return;
            _store.SaveSettings();
            _store.Log("Hardware: " + deviceKey + " is used again (from the next start)");
        }

        /// <summary>Which lights are used was changed since the start: their zones come and go with the next one.</summary>
        public bool UsedLightsChanged { get { return !_unusedAtStart.SetEquals(Settings.UnusedLights); } }

        /// <summary>The folder the user's packages live in (the data folder's packages folder).</summary>
        public string UserPackagesFolder { get { return System.IO.Path.Combine(_store.DataDir, "packages"); } }

        /// <summary>The package of the user's with this id as it is in their packages folder - one installed a moment ago is in use only after a restart -, or null.</summary>
        public Package UserPackage(string id)
        {
            try { return Package.FromFolder(System.IO.Path.Combine(UserPackagesFolder, id), PackageSource.User); }
            catch (Exception ex) { _store.Log("Packages: " + id + " cannot be read: " + ex.Message); return null; }
        }

        /// <summary>Reads a package to import (PackageImport.Read) against the packages in use; the page shows what it found, then Install.</summary>
        public PackageImport ReadImport(string source)
        {
            PackageImport r = PackageImport.Read(source, _packages);
            _store.Log("Packages: import of " + source + " - " + (r.Package != null ? r.Package.Id + " " + r.Package.Version : "not read") + (r.Error != null ? ": " + r.Error : r.Replaces != null ? " (replaces the user's " + r.Replaces.Version + ")" : ""));
            return r;
        }

        /// <summary>Installs a package read by ReadImport into the user's packages folder (used from the next start). null or why it failed (a Sentence: shown in the user's language).</summary>
        public Sentence InstallImport(PackageImport import)
        {
            Sentence err = import != null ? import.Install(UserPackagesFolder) : new Sentence("Nothing was read.");
            _store.Log("Packages: " + (import != null && import.Package != null ? import.Package.Id : "?") + (err == null ? " imported into " + UserPackagesFolder : " not imported: " + err));
            return err;
        }

        /// <summary>Hands every zone's color correction from the settings to the loop (device output only).</summary>
        public void ApplyColorCorrection()
        {
            AppSettings s = Settings;
            foreach (ZoneInfo z in _loop.Zones)
            {
                ZoneGain g = s.GainOr(z.Id);
                _loop.SetColorCorrection(z.Id, new ChannelGain(g.R, g.G, g.B));
            }
        }

        /// <summary>
        /// One color on every zone while Settings › Color correction is being set by eye; null ends it (RenderLoop.SetTestColor):
        /// streamed where the device takes pictures; a device that takes none is left as it is (the test color
        /// writes nothing into a device's memory). (it said "streamed" of every device.)
        /// </summary>
        public void SetTestColor(int[] rgb)
        {
            _loop.SetTestColor(rgb);
            _store.Log(rgb == null ? "Color correction: test color off" : "Color correction: test color " + EffectParams.ToHex(rgb) + " on all zones");
        }

        // ------------------------------------------------------------------ designs

        /// <summary>Clone of the design a zone shows (all its layers, triggers included): its own, or the standard zone's of its shape (Profile.DesignFor).</summary>
        public DeviceDesign GetDesign(string zoneId)
        {
            ZoneInfo z = ZoneInfo.Current(zoneId);
            lock (_lock)
            {
                DeviceDesign d = z != null ? _profile.DesignFor(z) : _profile.ZoneDesign(zoneId);
                return d != null ? d.Clone() : new DeviceDesign();
            }
        }

        /// <summary>
        /// The trigger of the active profile with this id - its name and its conditions, copied
        /// under the lock: what a label is made of (TrayIcon.TriggerText, the zone page's strip), not its layers -, or null
        /// when no zone's design has a trigger of that id: an entry of the active set that names a sequence's step
        /// (Layer.StepKey) or a pinned step (Layer.PinKey) is none, and is not looked for. The tray's text and the strip
        /// took a clone of every zone's whole design for each entry of the active set (GetDesign), the step entries too.
        /// </summary>
        public Layer TriggerOf(string id)
        {
            if (string.IsNullOrEmpty(id) || id.StartsWith(Layer.StepKey(""), StringComparison.Ordinal) || id.StartsWith(Layer.PinKey(""), StringComparison.Ordinal)) return null;
            lock (_lock)
            {
                foreach (ZoneInfo z in _loop.Zones)
                {
                    ZoneInfo current = ZoneInfo.Current(z.Id);
                    DeviceDesign d = current != null ? _profile.DesignFor(current) : _profile.ZoneDesign(z.Id);   // (the design the zone shows, as GetDesign)
                    Layer t = d != null ? d.FindLayer(id) : null;
                    if (t == null) continue;
                    if (!t.IsTrigger) return null;
                    Layer label = Layer.NewTrigger(null);
                    label.Id = t.Id; label.Name = t.Name;
                    if (t.Conditions != null) foreach (TriggerCondition c in t.Conditions) if (c != null) label.Conditions.Add(c.Clone());
                    return label;
                }
            }
            return null;
        }

        /// <summary>Pushes a device page's working copy (the loop clones it): shown on screen, on the hardware only with live preview.</summary>
        public void SetEditDesign(string zoneId, DeviceDesign design) { _loop.SetEditDesign(zoneId, design); }

        /// <summary>
        /// Like SetEditDesign(zoneId, design), with the triggers the edited layer sits inside treated as active for the
        /// on-screen copy (their ids), so a layer inside an idle trigger can be seen while the keys are anything but idle;
        /// and with a layer focus: the layers above topLayer (index into the flattened stack, bottom = 0) are left out, so
        /// the layer being edited is seen whatever covers it (-1 = the whole stack).
        /// </summary>
        public void SetEditDesign(string zoneId, DeviceDesign design, ICollection<string> extraGroups, int topLayer) { _loop.SetEditDesign(zoneId, design, extraGroups, topLayer); }

        /// <summary>Drops the edit design; the hardware and the screen return to the applied design.</summary>
        public void DiscardEdit(string zoneId) { _loop.SetEditDesign(zoneId, null); }

        /// <summary>The layers inside these triggers start again from T = 0 (a device page's "Test run" of a trigger).</summary>
        public void RestartGroups(IEnumerable<string> triggerIds) { _loop.RestartGroups(triggerIds); }

        /// <summary>Like SetEditDesign(zoneId, design, extraGroups, topLayer); animate = shown like a real change, with the layers' exit and entrance animations (a trigger's test run).</summary>
        public void SetEditDesign(string zoneId, DeviceDesign design, ICollection<string> extraGroups, int topLayer, bool animate) { _loop.SetEditDesign(zoneId, design, extraGroups, topLayer, animate); }

        /// <summary>A device page plays a layer's entrance (or its exit, after which the layer comes back) in the next frame.</summary>
        public void PlayTransition(string zoneId, string layerId, bool exit) { _loop.PlayTransition(zoneId, layerId, exit); }

        /// <summary>
        /// Stores a device design in the active profile, drives the hardware with it at once and writes the profile
        /// file. The triggers are re-evaluated afterwards: the design may have gained or lost triggers, which
        /// decides the watches (idle, battery, processes…), the keep-awake request and what is active now.
        /// </summary>
        public void CommitDesign(string zoneId, DeviceDesign design)
        {
            if (design == null) return;
            lock (_lock) _profile.SetZoneDesign(zoneId, design.Clone());
            _loop.SetDesign(zoneId, design);
            // "saved" only when it was: the line said so whatever the save did
            _store.Log(SaveCurrentProfile() ? "Design saved: " + zoneId : "Design of " + zoneId + " applied, its profile NOT saved (the line before says why)");
            Action<string> h = DesignChanged; if (h != null) h(zoneId);
            ConfigureWatches();
            UpdateAwake();
        }

        /// <summary>
        /// Device pages report whether they hold unsaved edits. Automation (app rules, schedule, shuffle) never
        /// switches the profile while a page is dirty — a switch would throw the edits away. A
        /// timed profile change waits for the pages (RunScheduleEntry) and is applied here once every page is clean, before
        /// the app rules are looked at again - as a rule deferred meanwhile is.
        /// </summary>
        public void SetPageDirty(object page, bool dirty)
        {
            bool nowClean;
            string waiting = null, waitingAt = null;
            lock (_lock)
            {
                if (dirty) _dirtyPages.Add(page); else _dirtyPages.Remove(page);
                nowClean = _dirtyPages.Count == 0;
                if (nowClean && !dirty && _scheduledProfile != null) { waiting = _scheduledProfile; waitingAt = _scheduledProfileAt; _scheduledProfile = null; _scheduledProfileAt = null; }
            }
            if (waiting != null) ApplyScheduledProfile(waiting, waitingAt, "a page's unsaved edits");
            // a deferred rule may apply now - or, the rules switched off meanwhile, the rule's
            // profile give way to the user's (CatchUpAppRules)
            if (nowClean && !dirty) CatchUpAppRules();
        }

        // the profile of a timed action that came while a page had unsaved edits, and its time (under
        // _lock): applied once every page is clean (SetPageDirty). One that came while Windows
        // was ending the session waits here too (ApplyProfile refused it), and is applied when the end is called off
        // (CatchUpAutomation). A later one replaces it, as it would have replaced it applied; null = none waits
        string _scheduledProfile, _scheduledProfileAt;

        public bool AutomationBlocked { get { lock (_lock) return _dirtyPages.Count > 0; } }

        // ------------------------------------------------------------------ triggers

        /// <summary>Ids of the triggers the loop is driving with right now (a copy).</summary>
        public ICollection<string> ActiveGroups { get { lock (_lock) return new List<string>(_activeGroups); } }

        /// <summary>"none" or the labels of the active triggers (their name, else their conditions) in evaluation order, comma-separated - the reports' one wording (the diagnostics card wrote its own).</summary>
        public string ActiveTriggersText { get { lock (_lock) return DescribeActive(); } }

        /// <summary>The profile in use as the reports name it: " (app rule)" after one a per-app rule chose.</summary>
        public string ReportedProfile { get { return CurrentProfileName + (IsAutoProfile ? " (app rule)" : ""); } }

        /// <summary>true when any zone of the active profile has an enabled trigger with this condition kind.</summary>
        bool HasCondition(string kind) { lock (_lock) return TriggerProfile().HasCondition(kind); }

        /// <summary>true while a trigger of the active profile, or an effect of it, asks which program is in front (the window keeps the foreground hook for it).</summary>
        public bool NeedsForegroundWatch { get { lock (_lock) { Profile p = TriggerProfile(); return p.HasCondition(TriggerKinds.ProgramInFront) || p.FollowsProgram(); } } }

        /// <summary>true while a trigger of the active profile asks whether the screen is on: where the system does not tell it by itself, it is looked at (LinuxWatch).</summary>
        public bool NeedsScreenWatch { get { return HasCondition(TriggerKinds.ScreenOff) || HasCondition(TriggerKinds.ScreenOn); } }

        /// <summary>true while a trigger of the active profile asks whether a program wants attention (the window keeps its shell hook for it).</summary>
        public bool NeedsAttentionWatch { get { return HasCondition(TriggerKinds.Attention); } }

        /// <summary>
        /// UI thread (the window's shell hook): a window's taskbar button flashes (flashing = true) - or the window
        /// was activated, closed, or stopped flashing (false). exe = its program's name, only needed for a flash.
        /// </summary>
        public void NoteAttention(IntPtr window, bool flashing, string exe)
        {
            bool changed = false;
            lock (_lock)
            {
                if (_shutdown) return;   // the timer is disposed then: see OnAttentionTimer
                if (flashing)
                {
                    if (!_attention.ContainsKey(window))
                    {
                        _attention[window] = new KeyValuePair<string, long>(TriggerKinds.BareProcess(exe), Ticks.Now);
                        changed = true;
                    }
                }
                else changed = _attention.Remove(window);
                SetPeriodic(ref _attentionTimer, OnAttentionTimer, _attention.Count > 0 ? 2000 : Timeout.Infinite);
            }
            if (!changed) return;
            try { Reevaluate(); }
            catch (Exception ex) { _store.Log("Attention watch: " + ex.Message); }
        }

        /// <summary>For Settings › Developers › Diagnostics (its Levels line): the programs whose taskbar button flashes and has not been answered ("watch off" while no trigger asks).</summary>
        public string AttentionText
        {
            get
            {
                lock (_lock)
                {
                    if (!TriggerProfile().HasCondition(TriggerKinds.Attention)) return "watch off (no trigger asks)";
                    if (_attention.Count == 0) return "nobody";
                    var names = new List<string>();
                    foreach (KeyValuePair<string, long> v in _attention.Values) if (!names.Contains(v.Key)) names.Add(v.Key);
                    return string.Join(", ", names.ToArray());
                }
            }
        }

        /// <summary>true when this window's flash is already waiting for an answer (the shell repeats its message with every blink).</summary>
        public bool IsAttentionWindow(IntPtr window) { lock (_lock) return _attention.ContainsKey(window); }

        /// <summary>Forgets every flash (the watch ended, the session was locked).</summary>
        public void ClearAttention()
        {
            bool changed;
            lock (_lock) { if (_shutdown) return; changed = _attention.Count > 0; _attention.Clear(); SetPeriodic(ref _attentionTimer, OnAttentionTimer, Timeout.Infinite); }   // (see OnAttentionTimer)
            if (changed) { try { Reevaluate(); } catch { } }
        }

        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr hWnd);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();

        // thread-pool thread, every 2 s while a flash is waiting: a window that went away, came to the front or waited
        // too long is dropped even when the shell's own message about it was missed. The exit is
        // asked again under the lock, where Shutdown sets it before it disposes the timer outside the lock: a tick that
        // read "not shutting down" first and took the lock after the disposal changed a disposed timer ("Attention watch:
        // Cannot access a disposed object" in the log). NoteAttention and ClearAttention ask there too.
        void OnAttentionTimer(object state)
        {
            try
            {
                if (_shutdown) return;
                bool windows = OperatingSystem.IsWindows();   // (a desktop on an X display says so when a window is gone: X11Desktop)
                IntPtr front = windows ? GetForegroundWindow() : IntPtr.Zero;
                bool changed = false;
                lock (_lock)
                {
                    if (_shutdown) return;
                    var gone = new List<IntPtr>();
                    long now = Ticks.Now;
                    foreach (KeyValuePair<IntPtr, KeyValuePair<string, long>> kv in _attention)
                        if (kv.Key == front || windows && !IsWindow(kv.Key) || Ticks.Since(kv.Value.Value, now) > AttentionMaxMs) gone.Add(kv.Key);   // Ticks.Since: after a sleep of weeks the flash is old, not new
                    foreach (IntPtr w in gone) _attention.Remove(w);
                    changed = gone.Count > 0;
                    if (_attention.Count == 0) SetPeriodic(ref _attentionTimer, OnAttentionTimer, Timeout.Infinite);
                }
                if (changed) Reevaluate();
            }
            catch (Exception ex) { _store.Log("Attention watch: " + ex.Message); }
        }

        /// <summary>
        /// Under _lock: takes the new charging state. The charge that stops with the charger still in is a full
        /// battery - at 100 %, or at a charge limit the laptop's own software sets (e.g. MSI Center's) - and raises
        /// "battery full" once per charge.
        /// Returns true when the triggers should be looked at again.
        /// </summary>
        bool NoteCharge(bool ac, bool charging, int pct)
        {
            bool changed = charging != _charging;
            bool full = ac && !charging && pct >= 0 && (_charging || (pct >= 100 && _batteryPercent >= 0 && _batteryPercent < 100));
            if (charging || !ac) _fullFired = false;
            if (full && !_fullFired) { _fullFired = true; _pendingEvents.Add(TriggerKinds.BatteryFull); changed = true; }
            _charging = charging;
            return changed;
        }

        /// <summary>true while a trigger of the active profile asks which modifier keys are held down (the window keeps its key listener for it).</summary>
        public bool NeedsKeyWatch { get { return HasCondition(TriggerKinds.KeyHeld); } }

        /// <summary>UI thread (the window's key listener): the modifier keys held down right now (TriggerKinds.Mod* bits). Evaluates the triggers when the set changed.</summary>
        public void SetModifiers(int mask)
        {
            bool changed;
            lock (_lock) { changed = _modifiers != mask; _modifiers = mask; }
            if (!changed) return;
            try { Reevaluate(); }
            catch (Exception ex) { _store.Log("Key watch: " + ex.Message); }
        }

        double Clock { get { return _clock.ElapsedTicks / (double)System.Diagnostics.Stopwatch.Frequency; } }

        /// <summary>
        /// English label of a trigger for logs and status lines: its name, else its conditions joined with " + ".
        /// The engine's one label (TriggerKinds.Label) in English; the home page asks it in the app's words.
        /// </summary>
        static string TriggerLabel(Layer t) { return TriggerKinds.Label(t, null, null, null, ""); }

        /// <summary>"none" or the labels of the active triggers, comma-separated (under _lock).</summary>
        string DescribeActive() { return _activeNames.Count == 0 ? "none" : string.Join(", ", _activeNames.ToArray()); }

        /// <summary>true when two active sets hold the same TRIGGERS - they may differ in the steps of their sequences (the entries with a ':', Layer.StepKey / PinKey).</summary>
        static bool SameTriggers(ICollection<string> a, ICollection<string> b)
        {
            int na = 0, nb = 0;
            foreach (string id in a) { if (id.IndexOf(':') >= 0) continue; na++; if (!b.Contains(id)) return false; }
            foreach (string id in b) if (id.IndexOf(':') < 0) nb++;
            return na == nb;
        }

        static bool SameNames(List<string> a, List<string> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++) if (!string.Equals(a[i], b[i], StringComparison.Ordinal)) return false;
            return true;
        }

        /// <summary>The snapshot of the machine and the pending events for one evaluation (under _lock; the events are consumed).</summary>
        TriggerSnapshot BuildSnapshot()
        {
            var s = new TriggerSnapshot();
            s.OnAc = _onAc; s.BatteryPercent = _batteryPercent; s.ScreenOff = _screenOff; s.Locked = _locked;
            s.ForegroundExe = _foregroundExe; s.Running = _running;
            s.WifiUp = _wifiUp; s.NetworkUp = _networkUp;
            s.Modifiers = _modifiers;
            s.Charging = _charging;
            if (_attention.Count > 0)
            {
                s.Attention = new HashSet<string>();
                foreach (KeyValuePair<string, long> v in _attention.Values) s.Attention.Add(v.Key);
            }
            s.StartupPending = _startupPending;
            s.Now = DateTime.Now;
            foreach (string e in _pendingEvents) s.Events.Add(e);
            _pendingEvents.Clear();
            return s;
        }

        /// <summary>
        /// Seconds after the display goes off at which the new states of the devices are written, together; 0 = at once.
        /// A platform may switch a device's LEDs off shortly after the display goes off (DeviceTiming.BlankedWithDisplay;
        /// a memory write after that cut lights them again): the writes are then held until the cut is over, and the
        /// devices get their screen-off states together, the blanked ones forced even when their state is unchanged
        /// (RenderLoop.HoldHardwareWrites). How long is the drivers' - the longest DeviceTiming.BlankedHoldSeconds of the
        /// blanked devices. It was a constant 1.5 s for every machine - the reference machine's keyboard
        /// blanks about 1 s after the display (its SteelSeries driver now gives the 1.5 s) -, so a machine whose devices
        /// the platform leaves alone had its screen-off lighting held back 1.5 s for nothing. A driver's time of 0, less
        /// or not a number holds nothing ("> hold" is false for it); a longer one than MaxScreenOffHoldSeconds is cut to it
        /// (both said in DeviceTiming.BlankedHoldSeconds and in the light-drivers guide).
        /// </summary>
        double ScreenOffWriteDelaySeconds()
        {
            double hold = 0;
            foreach (ILightingDevice d in ZoneDevices())
            {
                DeviceTiming t = TimingOf(d);   // none given, or thrown: no hold for that device (the engine's default timing has none)
                if (t != null && t.BlankedWithDisplay && t.BlankedHoldSeconds > hold) hold = t.BlankedHoldSeconds;
            }
            return Math.Min(hold, MaxScreenOffHoldSeconds);
        }

        /// <summary>
        /// The longest screen-off hold, whatever a driver
        /// says: the hold keeps every device's screen-off lighting back, and the one cut measured came about a second
        /// after the display went off.
        /// </summary>
        const double MaxScreenOffHoldSeconds = 10.0;

        /// <summary>
        /// Re-evaluates every trigger against the machine's state and the events since the last time, and hands the
        /// loop the new set of active triggers when it changed (written without the settle delay). Any thread.
        /// </summary>
        void Reevaluate()
        {
            bool needIdle, needCpu, needMic, needCam, needGpu, needSignals;
            HashSet<string> ownReadings;
            lock (_lock)
            {
                if (_shutdown) return;
                Profile tp = TriggerProfile();
                needIdle = tp.HasCondition(TriggerKinds.Idle);
                needCpu = tp.HasCondition(TriggerKinds.CpuAbove);
                needMic = tp.HasCondition(TriggerKinds.MicInUse);
                needCam = tp.HasCondition(TriggerKinds.CameraInUse);
                needGpu = tp.HasCondition(TriggerKinds.GpuAbove);
                needSignals = NeedsStandardReadings(tp);
                ownReadings = tp.LiveReadings();
            }
            // the readings, each only when a trigger asks, through the signal bus from whichever driver gives them -
            // Windows' own for the microphone, the camera and the loads (-1 / "" = unknown: such a condition does not hold).
            // The microphone, the camera, the GPU load and the CPU load (below) were read from Windows'
            // samplers past the bus, while the pages offer a condition by the bus's drivers
            bool mic = false, cam = false, boost = false; double gpu = -1; int cpuT = -1, gpuT = -1, fan = -1; string scenario = "";
            Dictionary<string, double> readings = null; Dictionary<string, string> choices = null;
            try
            {
                if (needMic) mic = SignalBus.IsOn(SignalNames.MicInUse);
                if (needCam) cam = SignalBus.IsOn(SignalNames.CameraInUse);
                if (needGpu) { double g; if (SignalBus.TryGet(SignalNames.GpuLoad, out g) && g >= 0) gpu = g; }   // per cent, as the condition's threshold
                if (needSignals)
                {
                    // the readings through the signal bus, from the signal driver that gives them (e.g. the msi-ec
                    // driver's, from the embedded controller of MSI laptops)
                    cpuT = SignalBus.GetInt(SignalNames.CpuTemp, -1); gpuT = SignalBus.GetInt(SignalNames.GpuTemp, -1);
                    fan = Math.Max(SignalBus.GetInt(SignalNames.CpuFan, -1), SignalBus.GetInt(SignalNames.GpuFan, -1));
                    boost = SignalBus.IsOn(SignalNames.CoolerBoost); scenario = SignalBus.GetChoice(SignalNames.Scenario);
                }
                // the readings the packages bring that a trigger asks for, through the bus as every other
                if (ownReadings.Count > 0)
                {
                    readings = new Dictionary<string, double>(StringComparer.Ordinal); choices = new Dictionary<string, string>(StringComparer.Ordinal);
                    foreach (string id in ownReadings)
                    {
                        double v;
                        if (Readings.IsChoice(id)) choices[id] = SignalBus.GetChoice(id);
                        else if (SignalBus.TryGet(id, out v)) readings[id] = v;
                    }
                }
            }
            catch (Exception ex) { _store.Log("Sensor watch: " + ex.Message); }
            double idle = needIdle ? SystemPort.Current.SecondsSinceInput() : 0;
            double cpu = 0;
            // the cpuLoad signal is a percentage, as the trigger's threshold is (TriggerSnapshot.CpuLoad: 0..100). Once
            // the sampler's fraction went in as it was, so "CPU load above 80 %" compared 0.93 with 80 and never fired
            if (needCpu) { double c; if (SignalBus.TryGet(SignalNames.CpuLoad, out c) && c >= 0) cpu = c; }
            // the network state is the one read last (_wifiUp, _networkUp: ReadNetwork at NetworkChange's
            // events, the watches' configuration and _networkTimer) - every evaluation read every network adapter (some 6 ms,
            // measured), the UI thread's too (each Ctrl / Shift / Alt with a "key held down" trigger)
            HashSet<string> active; List<string> restarted;
            bool changed, textChanged, wasOff, isOff, idleActive = false, urgent;
            lock (_lock)
            {
                if (_shutdown) return;
                TriggerSnapshot snap = BuildSnapshot();
                snap.IdleSeconds = idle; snap.CpuLoad = cpu;
                snap.MicInUse = mic; snap.CameraInUse = cam; snap.GpuLoad = gpu;
                snap.CpuTemp = cpuT; snap.GpuTemp = gpuT; snap.Fan = fan; snap.CoolerBoost = boost; snap.Scenario = scenario;
                snap.Readings = readings; snap.Choices = choices;
                urgent = snap.Events.Contains(TriggerKinds.Shutdown);   // Windows is shutting down: the leaving layers go without their exit animations
                double now = Clock;
                // no head start: the runs that start here start now - what they replace plays its
                // exits while their layers enter. The engine was told what the zones showed before (nothing before the
                // first evaluation, the old profile after a switch) to start them later by those exits
                _triggers.Evaluate(TriggerProfile(), snap, now);
                active = _triggers.Active;
                restarted = new List<string>(_triggers.Restarted);
                wasOff = _screenOffActive;
                isOff = false;
                var names = new List<string>();
                foreach (string id in active)
                {
                    Layer t = _profile.FindTrigger(id);
                    if (t == null) continue;
                    if (t.HasCondition(TriggerKinds.ScreenOff)) isOff = true;
                    if (t.HasCondition(TriggerKinds.Idle)) idleActive = true;
                    string n = TriggerLabel(t);
                    if (!names.Contains(n)) names.Add(n);
                }
                // compared with what the LOOP is driving with, not with the engine's previous set: after a profile
                // switch the engine starts from an empty set (Reset) while the loop still holds the old profile's
                // triggers, and an edited design can change a trigger's conditions without changing the set
                changed = !active.SetEquals(_activeGroups) || isOff != wasOff;
                textChanged = !SameNames(names, _activeNames);
                _activeGroups = active; _activeNames = names;
                // the start-up animation is over once none of the triggers its clock started is
                // active (the line after a run of LEDKeeper says where the run fell beside it)
                if (_startupIds != null && _startupEndedUtc == DateTime.MinValue && !_startupIds.Overlaps(active)) _startupEndedUtc = DateTime.UtcNow;
                _screenOffActive = isOff;
                if (urgent && changed) _urgentPending = true;   // the hand-over of this change lets the leaving layers go at once (ApplyActive)
                ArmDueTimer(_triggers.NextDue, now);
                // the idle watch ticks every second while an idle trigger plays, so a key press ends it at once
                if (_idleTimer != null && needIdle && idleActive != _idleFast) { _idleFast = idleActive; _idleTimer.Change(idleActive ? 1000 : 5000, idleActive ? 1000 : 5000); }
            }
            if (restarted.Count > 0) _loop.RestartGroups(restarted);
            if (!changed)
            {
                if (textChanged) { Action hs = TriggersChanged; if (hs != null) hs(); }   // the same set under other labels (an edited trigger): the status texts
                return;
            }
            // 0 = a later evaluation has handed over the newest set already (and told about it); 1 = a sequence step only
            // (the loop must hear of it, but it is no news about the triggers - no log line every few seconds).
            // The pages hear of a step all the same: the start page's card names
            // what plays now, and the zone page's strip says a sequence has played once - whose end is a step entry gone,
            // no trigger changed. They heard of news about the triggers alone, and their texts stayed on the last step - the
            // dark zone's card on its effect, the strip on "Normal lighting" - until the page was shown again
            if (ApplyActive() == 0) return;
            Action h = TriggersChanged; if (h != null) h();
        }

        readonly object _applyLock = new object();                  // serialises the hand-over of the active set to the loop (ApplyActive)
        HashSet<string> _appliedGroups = new HashSet<string>();     // (under _applyLock) the set the loop was last given
        bool _appliedOff;                                           // ...a screen-off one
        List<string> _announcedNames = new List<string>();          // ...and the labels the log and the pages were last told
        bool _urgentPending;                                        // (under _lock) an evaluation saw Windows shut down: the next hand-over lets the leaving layers go without their exits

        /// <summary>
        /// Hands the loop the NEWEST active set - whichever evaluation gets here last - with what goes with it: the held
        /// memory writes and the heartbeat of a screen-off, the wake rewrite, the log line.
        /// Evaluations run on several threads (the window, the timers, the power and network events), and each handed
        /// the loop the set IT had computed, after leaving the lock: an older one that came second left the loop with a
        /// set the engine had replaced - for good, since the next evaluations compared with the engine's set and found
        /// nothing changed. Everything here is decided against what the loop was given before. Never called under _lock.
        /// Returns 0 when the newest set is on the loop already, 1 for a sequence step only, 2 for news about the triggers.
        /// </summary>
        int ApplyActive()
        {
            lock (_applyLock)
            {
                HashSet<string> active; bool isOff, urgent; List<string> names;
                lock (_lock) { active = _activeGroups; isOff = _screenOffActive; names = _activeNames; urgent = _urgentPending; _urgentPending = false; }
                if (active.SetEquals(_appliedGroups) && isOff == _appliedOff) return 0;
                bool enterOff = isOff && !_appliedOff, leaveOff = !isOff && _appliedOff;
                if (enterOff)
                {
                    // before the loop sees the new set; no hold when no device is blanked with the display
                    double hold = ScreenOffWriteDelaySeconds();
                    if (hold > 0) _loop.HoldHardwareWrites(hold);
                }
                _loop.SetScreenOffMode(isOff);
                _loop.SetActiveGroups(active, urgent);
                _loop.ForceNext();
                if (leaveOff) _loop.ForceWakeRewrite();   // the wake write goes out at once, to the devices the display blanked whatever the dedup says
                // a sequence that moves on to its next step changes the set as well (Layer.StepKey): no news about the triggers
                bool news = enterOff || leaveOff || !SameTriggers(active, _appliedGroups) || !SameNames(names, _announcedNames);
                _appliedGroups = active; _appliedOff = isOff;
                if (!news) return 1;
                _announcedNames = names;
                // the labels of the set handed over here, not of the newest one.
                // A set without the shutdown triggers at the end of a Windows session leaves the lights dark
                // (RenderLoop.BeginSessionEnd): the line says so - "Triggers: none" read as the normal lighting being back
                _store.Log("Triggers: " + (names.Count == 0 ? "none" : string.Join(", ", names.ToArray())) + (_loop.SessionEndDark ? " - " + SessionEndingText + ": the lights stay dark" : ""));
                if (enterOff) StartScreenOffHeartbeat();
                else if (leaveOff) StopScreenOffHeartbeat();
                return 2;
            }
        }

        /// <summary>Queues an event for the next evaluation and evaluates at once. Any thread.</summary>
        void Fire(string ev)
        {
            lock (_lock) _pendingEvents.Add(ev);
            Reevaluate();
        }

        /// <summary>Arms the one-shot timer for the moment a run ends or the next pass starts (under _lock).</summary>
        void ArmDueTimer(double due, double now)
        {
            if (_shutdown) return;
            if (due < 0) { if (_dueTimer != null) _dueTimer.Change(Timeout.Infinite, Timeout.Infinite); return; }
            // at most an hour ahead: "every 999 hours" is 3.6e9 ms, more than an int holds - the cast went negative
            // and Timer.Change threw. An early tick only evaluates once more and arms the timer again.
            int ms = (int)Math.Max(20, Math.Min(3600000.0, Math.Ceiling((due - now) * 1000.0) + 5));
            if (_dueTimer == null) _dueTimer = new Timer(OnDueTimer, null, ms, Timeout.Infinite);
            else _dueTimer.Change(ms, Timeout.Infinite);
        }

        // thread-pool thread: a run ended or the next pass of a "times" run is due
        void OnDueTimer(object state)
        {
            try { Reevaluate(); }
            catch (Exception ex) { _store.Log("Trigger timer: " + ex.Message); }
        }

        /// <summary>
        /// Fires the start-up event at once (the start-up triggers drive the first frames and the first memory write)
        /// but starts their clocks only when the LEDs can show them: every device of the loop's zones reachable
        /// (ControllersReady) - at boot a controller can enumerate a second or two after the app: on the reference
        /// machine the sweep had passed before its keyboard was there - AND, where a device keeps a
        /// memory, a first memory write (MemoryWrites: of EVERY one of those devices
        /// since it came, none of them writing now - it was one write of any of them) - AND the streams calm
        /// (RenderLoop.StreamCalmSeconds against _startupCalmNeedMs: another lighting program that starts too may keep the
        /// controllers busy for seconds: a device the loop has not stepped yet is not calm, so every streamed
        /// device has sent its first frame). On the reference machine that first write takes about 0.4 s (packets, commits,
        /// the 250 ms its controllers must be left alone) during which no frame goes out: with the controllers already
        /// there the clock used to start at once, before the first evaluation even ("0 trigger(s) started" in the log),
        /// and the first fifth of a 2 s sweep was never seen. A controller that never comes gets a 20 s cap, a write that
        /// never shows 2.5 s, streams that do not calm down 12 s while another lighting program is starting too and 1.5 s
        /// otherwise, so the triggers cannot stay open for good. The decision is StartupWhy's.
        /// </summary>
        void BeginStartup()
        {
            lock (_lock)
            {
                _startupPending = true; _pendingEvents.Add(TriggerKinds.Startup);
                if (_shutdown) return;
                // dark until the start-up clock starts: the frame between the first memory write and the restart
                // showed the start-up layers half a second in - a sweep flashed at the W column before it began.
                // For as long as this wait can last at the most (StartupHoldSeconds)
                try { _loop.SetStartupHold(true, StartupHoldSeconds); } catch { }
                _startupWatch = System.Diagnostics.Stopwatch.StartNew();
                _startupWait = new StartupWait();   // a profile applied at the start may begin a second start-up wait (ApplyProfile): its own times
                _startupCapTimer = new Timer(delegate { PollStartup(); }, null, 30, 30);
            }
        }

        // thread-pool thread, every 30 ms while the start-up clock waits
        void PollStartup()
        {
            try
            {
                string why;
                lock (_lock)
                {
                    if (_shutdown || !_startupPending || _startupWatch == null) return;   // ArmStartup disposes the timer
                    int need = _startupCalmNeedMs; if (need < 0) need = StartupCalmBootMs;
                    why = StartupWhy(_startupWait, _startupWatch.ElapsedMilliseconds, DateTime.UtcNow, ZoneDevices(), _loop.StreamCalmSeconds, need, UiTest.Enabled);
                }
                if (why != null) ArmStartup(why);
            }
            catch (Exception ex) { _store.Log("Startup poll: " + ex.Message); }
        }

        /// <summary>
        /// What one start-up wait has seen so far (StartupWhy): when every device was
        /// seen connected, when every one with a memory had written it since it came (none writing then), and the last
        /// moment each device was seen not connected - a memory write before that moment is no write of this arrival.
        /// The first two count from the last arrival: a device seen not connected sets both
        /// back - they were the first ones of the wait.
        /// </summary>
        sealed class StartupWait
        {
            public long ConnectedMs = -1;   // the wait's time at which every zone's device was seen connected, from the last one's arrival (-1: one is not)
            public long WrittenMs = -1;     // ...and at which each one with a memory had written it since it came (or there was none to write)
            public readonly Dictionary<ILightingDevice, DateTime> Away = new Dictionary<ILightingDevice, DateTime>();   // per device: when it was last seen not connected (the commit clock, UTC)
        }
        StartupWait _startupWait = new StartupWait();   // (under _lock) the wait that runs, or the last one

        /// <summary>
        /// The start-up wait's decision at one poll (PollStartup; the rules: BeginStartup):
        /// why the start-up clock starts now - the words of the log's "Startup triggers:" line -, or null to wait on. ms = the
        /// wait's time; nowUtc = now on the devices' commit clock (their LastCommit); devices = the loop's zone devices; calm
        /// = the loop's StreamCalmSeconds; needMs = the calm the streams must have; testCopy = the UI shots' copy, whose
        /// controllers are never connected. Static: the loop self-test and the golden traces run it over fake devices on a
        /// virtual clock (no test reached the app's wait until then).
        /// </summary>
        static string StartupWhy(StartupWait w, long ms, DateTime nowUtc, List<ILightingDevice> devices, Func<double> calm, int needMs, bool testCopy)
        {
            string who = ControllersText(devices.Count);
            if (!AllConnected(devices, w.Away, nowUtc))
            {
                // a device that drops off - on the reference machine a failed
                // write puts a controller in Error, and its driver connects it again 2 s later and writes its memory again -
                // begins the wait for its arrival anew: the memory write's cap counts from its return, the calm from its
                // new write. Both counted from the first "all connected" and the first write: back after 2.5 s, the clock
                // started at its return, before its new write and its first frame, and the controller missed the start
                // of the animation. After the 20 s cap a poll that sees one not connected ends the wait (below): the
                // longest wait - back at the last poll before the cap, its write's cap, the long calm cap - stays within
                // StartupHoldSeconds
                w.ConnectedMs = -1; w.WrittenMs = -1;
                // the shots' copy: else a profile with a start-up trigger keeps the hardware-free instance in its start-up hold
                // for 20 s - and everything recorded meanwhile shows that hold, not the app
                if (testCopy) return "test copy: no controllers to wait for";
                return ms >= StartupCapMs ? StartupCapMs / 1000 + " s without " + who + " connected" : null;   // the constant's own number
            }
            if (w.ConnectedMs < 0) w.ConnectedMs = ms;
            // the devices say it, not the SteelSeries hub: a machine whose devices have no memory (frames
            // only) has no memory write to wait for - it waited the 2.5 s cap in the dark
            bool memory, written, busy;
            MemoryWrites(w, devices, out memory, out written, out busy);
            if (memory && (!written || busy))
                return ms - w.ConnectedMs >= StartupWriteCapMs ? who + " connected, the memory writes not all seen within " + StartupWriteCapMs + " ms" : null;
            if (w.WrittenMs < 0) w.WrittenMs = ms;
            int cap = needMs >= StartupCalmBootMs ? StartupCalmCapMs : StartupCalmCapShortMs;   // a normal start never waits long, whatever the controllers do
            long waited = ms - w.WrittenMs;
            string state = who + " connected, " + (!memory ? "no memory to write" : devices.Count == 1 ? "its first memory write done" : "the first memory write of each done") + " after " + w.WrittenMs + " ms";
            if (calm() * 1000.0 >= needMs) return state + (waited >= 400 ? ", the streams were calm " + waited + " ms later" : "");
            if (waited >= cap) return state + ", the streams did not calm down within " + (cap / 1000.0).ToString("0.#", CultureInfo.InvariantCulture) + " s (frames kept taking long to reach the controllers)";
            return null;
        }

        /// <summary>
        /// The memory writes of the loop's devices (StartupWhy): memory = a device keeps a table or programs; written =
        /// EVERY one of those has written its memory since it came - a LastCommit not before
        /// the last moment the wait saw it not connected (w.Away), any of this session for one connected from the first
        /// poll on; busy = one is writing now. It was "one of those has written it" (what the SteelSeries hub's write count
        /// said for its two controllers at first): the keyboard's write did for a bar + logo controller that had just
        /// come, whose own first write - about 0.4 s, its frames held back meanwhile - may not even have begun (a write in the
        /// queue is not "busy"). A member that throws takes the engine's fallback (CapsOf, LastCommitOf,
        /// BusyOf - frames only, never written, not busy - and a line in the log).
        /// </summary>
        static void MemoryWrites(StartupWait w, List<ILightingDevice> devices, out bool memory, out bool written, out bool busy)
        {
            memory = false; written = true; busy = false;
            foreach (ILightingDevice d in devices)
            {
                if ((CapsOf(d) & (LightCaps.PersistentTable | LightCaps.DevicePrograms)) == 0) continue;
                memory = true;
                DateTime commit = LastCommitOf(d), away;
                if (commit == DateTime.MinValue || (w.Away.TryGetValue(d, out away) && commit < away)) written = false;
                if (BusyOf(d)) busy = true;
            }
        }

        /// <summary>"both controllers" / "the controller" / "3 controllers": the devices of the loop's zones, for the start-up log lines.</summary>
        string ControllersText() { return ControllersText(ZoneDevices().Count); }

        /// <summary>"both controllers" / "the controller" / "3 controllers" for n devices.</summary>
        static string ControllersText(int n) { return n == 2 ? "both controllers" : n == 1 ? "the controller" : n + " controllers"; }

        /// <summary>Starts the clocks of the start-up triggers (layers from T = 0, runs from now). Any thread, once per start-up wait (BeginStartup).</summary>
        void ArmStartup(string why)
        {
            List<string> ids;
            lock (_lock)
            {
                if (!_startupPending) return;
                _startupPending = false;
                if (_startupCapTimer != null) { try { _startupCapTimer.Dispose(); } catch { } _startupCapTimer = null; }
                double now = Clock;
                ids = _triggers.RestartEvent(TriggerProfile(), TriggerKinds.Startup, now);
                ArmDueTimer(_triggers.NextDue, now);
                // the animation's place in time, for the line after a run of LEDKeeper
                _startupArmedUtc = ids.Count > 0 ? DateTime.UtcNow : DateTime.MinValue;
                _startupIds = ids.Count > 0 ? new HashSet<string>(ids) : null;
                _startupEndedUtc = DateTime.MinValue;
            }
            if (ids.Count > 0) { try { _loop.RestartGroups(ids, true); } catch (Exception ex) { _store.Log("Startup restart: " + ex.Message); } }   // with their entrance animations: they were playing while the LEDs could not show them
            try { _loop.SetStartupHold(false); } catch { }   // after the restart: the first frame that shows is the one at T = 0
            _store.Log("Startup triggers: " + why + ", " + ids.Count + " trigger(s) started");
            if (ids.Count == 0 || UiTest.Enabled) return;
            // what the log could not tell: did the frames of the start-up animation reach the
            // controllers, and how fast? The counters when the clock started and a while later, in one line.
            string before = null;
            try { before = _loop.StreamCounters(true); } catch { }
            lock (_lock)
            {
                if (_shutdown) return;
                // a second start-up wait (a profile applied at the start) reports for itself: the first one's report is let go
                if (_startupReportTimer != null) { try { _startupReportTimer.Dispose(); } catch { } }
                _startupReportTimer = new Timer(delegate
                {
                    try { _store.Log("Start-up streams: when the clock started - " + before + "; " + StartupReportSeconds + " s later - " + _loop.StreamCounters(false)); } catch { }
                }, null, StartupReportSeconds * 1000, Timeout.Infinite);
            }
        }
        Timer _startupReportTimer;                 // kept so that it is not collected before it fires; Shutdown disposes it (an exit within its 6 s logged the line after the loop had stopped)
        const int StartupReportSeconds = 6;
        // (under _lock) the start-up animation of this session, for the line after a run of
        // LEDKeeper (LedKeeperOverlap): when its clock started (UTC; MinValue = none started), the triggers it started (null =
        // none), and when the last of them let go (UTC; MinValue = not yet - Reevaluate notes it)
        DateTime _startupArmedUtc = DateTime.MinValue, _startupEndedUtc = DateTime.MinValue;
        HashSet<string> _startupIds;

        /// <summary>UI thread (power setting notification): the display was switched off / on by power saving.</summary>
        public void OnDisplayState(bool on)
        {
            try
            {
                if (on) lock (_lock) _displayOnAt = DateTime.UtcNow;   // the resume's re-apply may date the wake-up from it (WakeMoment)
                bool has = HasCondition(TriggerKinds.ScreenOff);
                lock (_lock) { if (ScreenCameBack(ref _screenOff, on)) _pendingEvents.Add(TriggerKinds.ScreenOn); }
                if (!on)
                {
                    if (!has) _store.Log("Screen off: the profile has no screen-off trigger, normal lighting kept");
                    else UpdateAwake();   // normally held already; makes sure before the desktop is frozen
                }
                Reevaluate();
                bool off; lock (_lock) off = _screenOffActive;
                if (!on && off)
                {
                    // the hold is the devices' own (ScreenOffWriteDelaySeconds): "at once" when none is blanked
                    double hold = ScreenOffWriteDelaySeconds();
                    _store.Log("Screen off: layers applied, " + ControllersText() + (ZoneDevices().Count == 1 ? " is written " : " are written together ") +
                               (hold > 0 ? hold.ToString("0.0", CultureInfo.InvariantCulture) + " s after the display went off" : "at once") + ", keep-awake " +
                               (_awake.Active ? "held" : "NOT held") + ", " + LidText + ", other lighting software: " + OtherLightingSoftware.Running());
                }
                else if (!on && has)
                    _store.Log("Screen off: no screen-off trigger fired (on battery with \"also on battery\" off, or its other conditions do not hold), normal lighting kept (standby will switch the zones off)");
            }
            catch (Exception ex) { _store.Log("Display state: " + ex.Message); }
        }

        /// <summary>
        /// Keeps the display's state (screenOff) and says whether this report is "Screen back on":
        /// the change from off to on. The event came with every "on" report - and Windows answers the registration of the
        /// notification with the current state (at every start of the app) and reports "dimmed" (on, for this) before
        /// "off" -, so a "Screen back on" trigger played at every start and at every dim; the lock notification had it
        /// right (the change only).
        /// </summary>
        static bool ScreenCameBack(ref bool screenOff, bool on)
        {
            bool was = screenOff;
            screenOff = !on;
            return on && was;
        }

        /// <summary>UI thread (power setting notification): the lid was closed / opened. Only remembered for the log.</summary>
        public void OnLidState(bool closed) { lock (_lock) _lidClosed = closed; }

        string LidText { get { bool c; lock (_lock) c = _lidClosed; return c ? "lid closed" : "lid open"; } }

        /// <summary>UI thread (WM_WTSSESSION_CHANGE): the session was locked / unlocked.</summary>
        public void OnSessionLock(bool locked)
        {
            try
            {
                bool changed;
                lock (_lock)
                {
                    changed = _locked != locked; _locked = locked;
                    if (changed && !locked) { _pendingEvents.Add(TriggerKinds.Unlocked); _unlockedUtc = DateTime.UtcNow; }
                }
                if (changed) _store.Log("Session: " + (locked ? "locked" : "unlocked"));
                Reevaluate();
            }
            catch (Exception ex) { _store.Log("Session lock: " + ex.Message); }
        }

        // ---- the watches: each polls only while a trigger of the active profile asks for it ----

        /// <summary>
        /// Starts / stops the watches the active profile's triggers need (idle time, battery charge, running
        /// programs, the clock and the CPU load, the sensors) and evaluates the triggers once. UI thread or any thread.
        /// </summary>
        void ConfigureWatches()
        {
            bool programs, net;
            lock (_lock)
            {
                if (_shutdown) return;
                Profile p = TriggerProfile();
                bool idle = p.HasCondition(TriggerKinds.Idle);
                bool charge = p.HasCondition(TriggerKinds.Charging) || p.HasCondition(TriggerKinds.BatteryFull);   // the broadcast tells; the poll is the backstop
                bool battery = charge || p.HasCondition(TriggerKinds.BatteryBelow) || p.HasCondition(TriggerKinds.BatteryAbove);
                programs = p.HasCondition(TriggerKinds.ProgramRunning) || p.HasCondition(TriggerKinds.ProgramNotRunning) || p.HasCondition(TriggerKinds.ProgramStarted);
                bool clock = p.HasCondition(TriggerKinds.TimeBetween) || p.HasCondition(TriggerKinds.CpuAbove);
                SetPeriodic(ref _idleTimer, OnIdleTimer, idle ? (_idleFast ? 1000 : 5000) : Timeout.Infinite);
                SetPeriodic(ref _batteryTimer, OnBatteryTimer, battery ? (charge ? 10000 : 30000) : Timeout.Infinite);
                SetPeriodic(ref _processTimer, OnProcessTimer, programs ? 2000 : Timeout.Infinite);
                SetPeriodic(ref _clockTimer, OnClockTimer, clock ? 5000 : Timeout.Infinite);
                bool sensors = p.HasCondition(TriggerKinds.MicInUse) || p.HasCondition(TriggerKinds.CameraInUse) || p.HasCondition(TriggerKinds.GpuAbove) || NeedsSignalReadings(p);
                SetPeriodic(ref _sensorTimer, OnClockTimer, sensors ? 2000 : Timeout.Infinite);   // the same tick as the clock's: read at evaluation
                net = NeedsNetwork();
                SetPeriodic(ref _networkTimer, OnNetworkTimer, net ? 30000 : Timeout.Infinite);   // the backstop of NetworkChange's events
                if (!programs) _running = null;
                if (!idle) _idleFast = false;
            }
            // the first poll at once, so a game that is already running is seen - and then ALWAYS an evaluation: the
            // trigger set may have changed (a new profile, an edited design) while the running programs did not
            if (programs) { try { PollProcesses(); } catch (Exception ex) { _store.Log("Process watch: " + ex.Message); } }
            if (net) ReadNetwork(true);   // the state the evaluations read, fresh for a profile that asks for it
            Reevaluate();
        }

        static void SetPeriodic(ref Timer t, TimerCallback cb, int periodMs)
        {
            if (periodMs == Timeout.Infinite) { if (t != null) t.Change(Timeout.Infinite, Timeout.Infinite); return; }
            if (t == null) t = new Timer(cb, null, periodMs, periodMs);
            else t.Change(periodMs, periodMs);
        }

        // thread-pool thread: the idle triggers follow the seconds since the last input
        void OnIdleTimer(object state)
        {
            try { if (!_shutdown) Reevaluate(); }
            catch (Exception ex) { _store.Log("Idle watch: " + ex.Message); }
        }

        // thread-pool thread, every 30 s (10 s while a charging / battery-full condition asks): the charge (the power
        // status broadcast does not arrive for every percent)
        void OnBatteryTimer(object state)
        {
            try
            {
                if (_shutdown) return;
                int pct; bool ac, charging;
                // the engine's one battery reader. A refused call keeps the last
                // reading, as the engine's sampler does: its answer (on the mains, no charge) queued "plugged in" on battery,
                // dropped the charge to unknown, and the next good reading queued "unplugged"
                if (!SystemStats.ReadPower(out ac, out pct, out charging)) return;
                bool changed;
                lock (_lock)
                {
                    changed = pct != _batteryPercent || ac != _onAc;
                    if (ac != _onAc) _pendingEvents.Add(ac ? TriggerKinds.Plugged : TriggerKinds.Unplugged);   // a missed broadcast
                    if (NoteCharge(ac, charging, pct)) changed = true;
                    _batteryPercent = pct; _onAc = ac;
                }
                if (changed) Reevaluate();
            }
            catch (Exception ex) { _store.Log("Battery watch: " + ex.Message); }
        }

        // thread-pool thread, every 2 s: the running programs (bare names), and which ones appeared
        void OnProcessTimer(object state)
        {
            try { if (!_shutdown && PollProcesses()) Reevaluate(); }
            catch (Exception ex) { _store.Log("Process watch: " + ex.Message); }
        }

        /// <summary>
        /// Reads the running programs (bare names) and queues a "program started" event for each one that was not
        /// running at the previous poll. Returns whether the set differs from the previous poll (always true for the
        /// first one). Any thread.
        /// </summary>
        bool PollProcesses()
        {
            var now = new HashSet<string>();
            System.Diagnostics.Process[] procs = System.Diagnostics.Process.GetProcesses();
            foreach (System.Diagnostics.Process pr in procs)
            {
                try { now.Add(TriggerKinds.BareProcess(pr.ProcessName)); } catch { }
                finally { try { pr.Dispose(); } catch { } }
            }
            lock (_lock)
            {
                HashSet<string> old = _running;
                bool changed = old == null || !old.SetEquals(now);
                if (old != null && changed)
                    foreach (string n in now)
                        if (!old.Contains(n)) { _pendingEvents.Add(TriggerKinds.ProgramStarted); _pendingEvents.Add(TriggerKinds.ProgramStarted + ":" + n); }
                _running = now;
                return changed;
            }
        }

        // thread-pool thread, every 5 s: the clock and the CPU load are read at evaluation
        void OnClockTimer(object state)
        {
            try { if (!_shutdown) Reevaluate(); }
            catch (Exception ex) { _store.Log("Clock watch: " + ex.Message); }
        }

        /// <summary>
        /// true when a trigger of the profile asks for a signal driver's readings (temperatures, fan speed, the fan boost,
        /// the performance mode - e.g. the msi-ec driver's, from an embedded controller): the sensor timer reads them.
        /// Its name said "the embedded controller": any signal driver may give them.
        /// </summary>
        static bool NeedsStandardReadings(Profile p)
        {
            return p.HasCondition(TriggerKinds.CpuTempAbove) || p.HasCondition(TriggerKinds.GpuTempAbove) || p.HasCondition(TriggerKinds.FanAbove)
                   || p.HasCondition(TriggerKinds.CoolerBoost) || p.HasCondition(TriggerKinds.Scenario);
        }

        /// <summary>The same, or a reading a package brings (Profile.LiveReadings): the sensor timer runs for either.</summary>
        static bool NeedsSignalReadings(Profile p) { return NeedsStandardReadings(p) || p.LiveReadings().Count > 0; }

        bool NeedsNetwork()
        {
            Profile p = TriggerProfile();
            return p.HasCondition(TriggerKinds.WifiOn) || p.HasCondition(TriggerKinds.WifiOff) || p.HasCondition(TriggerKinds.NetworkOn)
                   || p.HasCondition(TriggerKinds.NetworkOff) || p.HasCondition(TriggerKinds.NetworkConnected);
        }

        /// <summary>Reads whether any network and a Wi-Fi adapter are up (no traffic, no name resolution). fireEvents: a connection that came up queues the event. Returns whether either changed.</summary>
        bool ReadNetwork(bool fireEvents)
        {
            bool wifi = false, net = false;
            try
            {
                foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (SystemPort.Current.IsWireless(ni)) wifi = true;
                    if (Connects(ni.NetworkInterfaceType, SystemPort.Current.AdapterKind(ni), () => ni.GetIPProperties().GatewayAddresses.Count)) net = true;
                }
            }
            // what was read last stays: an unread network read as down, and the next reading as a connection that came up
            catch (Exception ex) { _store.Log("Network: " + ex.Message); return false; }
            lock (_lock)
            {
                if (fireEvents && net && !_networkUp) _pendingEvents.Add(TriggerKinds.NetworkConnected);
                bool changed = wifi != _wifiUp || net != _networkUp;
                _wifiUp = wifi; _networkUp = net;
                return changed;
            }
        }

        /// <summary>
        /// An adapter that is up is a connection: a device (SystemPort.AdapterKind), or one with a gateway (a phone over
        /// Bluetooth). .NET's own answer (GetIsNetworkAvailable) takes any adapter but a loopback or a tunnel, and Windows has
        /// software ones that are always up ("WAN Miniport (IP)", a virtual switch): the network was never seen to go.
        /// </summary>
        static bool Connects(NetworkInterfaceType type, int kind, Func<int> gateways)
        {
            return type != NetworkInterfaceType.Loopback && (kind == 2 || gateways() > 0);
        }

        // NetworkChange threads: only a profile with network triggers cares - the state is read here,
        // and the evaluation reads what was read
        void OnNetworkAvailabilityChanged(object sender, NetworkAvailabilityEventArgs e)
        {
            try { bool want; lock (_lock) want = !_shutdown && NeedsNetwork(); if (want) { ReadNetwork(true); Reevaluate(); } }
            catch (Exception ex) { _store.Log("Network change: " + ex.Message); }
        }

        // thread-pool thread, every 30 s while a trigger asks about the network (ConfigureWatches): a change
        // NetworkChange did not tell is seen here, and "connected" queued for it (ReadNetwork)
        void OnNetworkTimer(object state)
        {
            try { if (!_shutdown && ReadNetwork(true)) Reevaluate(); }
            catch (Exception ex) { _store.Log("Network watch: " + ex.Message); }
        }

        void OnNetworkAddressChanged(object sender, EventArgs e) { OnNetworkAvailabilityChanged(sender, null); }

        /// <summary>A committed brightness change: "raised" or "lowered" for the triggers that ask (compared with the last committed value).</summary>
        void BrightnessEvent(double value)
        {
            string ev = null;
            lock (_lock)
            {
                if (_lastBrightnessEvent < 0) _lastBrightnessEvent = value;
                else if (value > _lastBrightnessEvent + 0.001) ev = TriggerKinds.BrightnessUp;
                else if (value < _lastBrightnessEvent - 0.001) ev = TriggerKinds.BrightnessDown;
                _lastBrightnessEvent = value;
                if (ev != null && !TriggerProfile().HasCondition(ev)) ev = null;
            }
            if (ev != null) Fire(ev);
        }

        // While the screen is off a heartbeat line (every second at first, then every 5 s, then every minute) shows
        // whether the process kept running (a frozen process logs late or not at all), what went to the main device and
        // every device's own line (DevicesForLog) — the only way to tell afterwards why a zone went dark.
        void StartScreenOffHeartbeat()
        {
            lock (_lock)
            {
                if (_shutdown) return;
                _screenOffStart = Ticks.Now;
                _screenOffUtc = DateTime.UtcNow;
                _screenOffTicks = 0;
                // the main device's frames (the first zone's: the keyboard's on a laptop that has one)
                DeviceStats main0 = _loop.Stats != null ? _loop.Stats.Main : null;
                _screenOffFrames0 = main0 != null ? main0.FramesSent : 0;
                _screenOffFailed0 = main0 != null ? main0.FramesFailed : 0;
                if (_screenOffTimer == null) _screenOffTimer = new Timer(OnScreenOffHeartbeat, null, 1000, 1000);
                else _screenOffTimer.Change(1000, 1000);
            }
        }

        void StopScreenOffHeartbeat()
        {
            long frames = 0; int secs = 0;
            lock (_lock)
            {
                if (_shutdown) return;   // Shutdown disposes the timer: a hand-over to the loop that came after it changed a disposed one
                if (_screenOffTimer != null) _screenOffTimer.Change(Timeout.Infinite, Timeout.Infinite);
                RenderStats st = _loop.Stats;
                if (st != null && st.Main != null) frames = st.Main.FramesSent - _screenOffFrames0;
                secs = Ticks.Since(_screenOffStart) / 1000;   // (Ticks.Since for a stamp that may be old)
            }
            _store.Log("Screen off ended after " + secs + " s: " + frames + " frames sent to the main device meanwhile, keep-awake " + (_awake.Active ? "held" : "not held") +
                       "; devices at wake: " + DevicesForLog());
        }

        /// <summary>
        /// Every device as its driver describes it in one line (Diagnostics: its connection, last memory write, power
        /// state, last error - what the driver knows), for the screen-off and wake lines of the log. At first
        /// these lines asked the SteelSeries hub for its two controllers.
        /// </summary>
        string DevicesForLog()
        {
            var parts = new List<string>();
            foreach (ILightingDevice d in ZoneDevices())
            {
                string line;
                try { line = d.Diagnostics(); } catch (Exception ex) { line = NameOf(d) + ": diagnostics failed: " + ex.Message; }
                parts.Add((line ?? "").Replace("\r", " ").Replace("\n", " "));
            }
            return parts.Count == 0 ? "none" : string.Join(" | ", parts.ToArray());
        }

        // "+0.48 s" after the screen-off layers were applied, "before display off", or "none"
        string SinceScreenOff(DateTime utc)
        {
            if (utc == DateTime.MinValue) return "none";
            double s = (utc - _screenOffUtc).TotalSeconds;
            if (s < 0) return "before display off";
            return "+" + s.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " s";
        }

        // Thread-pool thread, every second. A line at 1-5 s, then every 5 s up to a minute, then every minute, each
        // with every device's own line (e.g. the SteelSeries drivers give the Windows power state: D0 = on, D2 / D3 =
        // USB selective suspend); the first lines carry the time of the last frame and of every device's last memory
        // write relative to the display-off (a device the platform blanks with the display should read about
        // +ScreenOffWriteDelaySeconds(): that is the paired write after the cut).
        void OnScreenOffHeartbeat(object state)
        {
            try
            {
                bool off; lock (_lock) off = _screenOffActive && !_shutdown;
                if (!off) return;
                int tick = Interlocked.Increment(ref _screenOffTicks);
                if (tick > 5 && tick % 5 != 0) return;
                if (tick > 60 && tick % 60 != 0) return;
                RenderStats st = _loop.Stats;
                DeviceStats main = st != null ? st.Main : null;
                long frames = main != null ? main.FramesSent - _screenOffFrames0 : 0;
                long failed = main != null ? main.FramesFailed - _screenOffFailed0 : 0;
                int secs = Ticks.Since(_screenOffStart) / 1000;   // (Ticks.Since for a stamp that may be old)
                string timing = "";
                if (tick <= 5)
                {
                    // the last frame and every device's last memory write, from the display-off (with a device blanked with
                    // the display, the commits should read about +ScreenOffWriteDelaySeconds())
                    var commits = new List<string>();
                    foreach (ILightingDevice d in ZoneDevices()) commits.Add(NameOf(d) + " " + SinceScreenOff(LastCommitOf(d)));
                    timing = ", last frame " + SinceScreenOff(_loop.LastFrameUtc) + ", memory writes " + string.Join(", ", commits.ToArray());
                }
                _store.Log("Screen off: alive at " + secs + " s, frames sent to the main device " + frames + " (refused " + failed + "), modes " + (st != null ? st.ModesText() : "?") +
                           timing + ", keep-awake " + (_awake.Active ? "held" : "not held") + ", " + LidText + "; devices: " + DevicesForLog());
            }
            catch (Exception ex) { _store.Log("Screen off heartbeat: " + ex.Message); }
        }

        /// <summary>UI thread (PBT_APMPOWERSTATUSCHANGE): mains / battery changed — the battery triggers, the charger events and the screen-off keep-awake follow.</summary>
        public void OnPowerStatusChanged()
        {
            try
            {
                int pct; bool ac, charging;
                if (!SystemStats.ReadPower(out ac, out pct, out charging)) return;   // the engine's one battery reader; refused: the last reading stands (OnBatteryTimer)
                bool changed;
                lock (_lock)
                {
                    changed = ac != _onAc;
                    if (changed) _pendingEvents.Add(ac ? TriggerKinds.Plugged : TriggerKinds.Unplugged);
                    NoteCharge(ac, charging, pct);
                    _onAc = ac; _batteryPercent = pct;
                }
                if (changed) _store.Log("Power: " + (ac ? "plugged in" : "on battery") + (pct >= 0 ? " (" + pct + "%)" : ""));
                UpdateAwake();
                Reevaluate();   // the power source and the charge both matter; a no-op when nothing changed
            }
            catch (Exception ex) { _store.Log("Power status: " + ex.Message); }
        }

        /// <summary>
        /// Holds the awake requests (PowerAwake) exactly while the profile has a screen-off trigger and the power
        /// source allows it (plugged in, or the trigger's "also on battery"): the laptop then keeps running with the
        /// display dark instead of entering standby, and the layers stay on the devices. Any thread; logged on every change.
        /// </summary>
        void UpdateAwake()
        {
            // one at a time, deciding and setting together: the device watch's thread (a
            // controller that shows up) and the window could each decide under the lock and set the request after
            // leaving it - the older decision coming second held (or dropped) the keep-awake request against the
            // profile until the next change. Never called under _lock.
            lock (_awakeLock)
            {
                bool want; string why;
                lock (_lock)
                {
                    if (_shutdown) return;
                    bool on = false, battery = false;
                    foreach (Layer t in TriggerProfile().TriggersWith(TriggerKinds.ScreenOff))
                    {
                        on = true;
                        TriggerCondition c = t.Condition(TriggerKinds.ScreenOff);
                        if (c != null && c.Value >= 0.5) battery = true;
                    }
                    want = on && (_onAc || battery);
                    why = !on ? "no screen-off trigger" : (want ? (_onAc ? "screen-off trigger, plugged in" : "screen-off trigger, battery allowed") : "screen-off trigger, but on battery (\"also on battery\" is off)");
                }
                bool was = _awake.Active;
                bool ok = _awake.Set(want, Installer.AppName + ": lighting while the screen is off");   // what "powercfg /requests" shows (it still carried an earlier name of the app)
                // a refusal holds nothing (PowerAwake.Set): "NOT held", and the next change asks again
                if (was != _awake.Active || !ok)
                    _store.Log("Power: keep-awake request " + (_awake.Active ? "held" : ok ? "released" : "NOT held") + " (" + why + ")" + (ok ? "" : " — " + _awake.LastError));
            }
        }
        readonly object _awakeLock = new object();   // UpdateAwake: one decision and its setting at a time

        /// <summary>
        /// UI thread (PBT_APMRESUME*): with "Re-apply lighting after sleep" on, the resume's work 2 s later
        /// (AfterResume) reconnects a handle the USB resume left stale and hands every device its last state once more;
        /// the display-on notification ends a screen-off trigger (before or after this one: WakeMoment). Called twice on
        /// a user-triggered wake (automatic + suspend resume); harmless: the 2 s start again, the work runs once, for the
        /// first. The schedule is re-armed as well (a due time may have passed during standby).
        /// </summary>
        public void OnResumed()
        {
            try { ScheduleResumeRescan(); if (_scheduler != null) _scheduler.OnResume(); }
            catch (Exception ex) { _store.Log("Resume: " + ex.Message); }
        }

        /// <summary>
        /// The computer goes to sleep at this moment (UTC) - or went, where it is known afterwards alone (LinuxWatch): the
        /// schedule notes it, so that the resume knows which timed actions passed meanwhile (Scheduler.OnSuspend); so does the
        /// resume's re-apply (WakeMoment). Any thread.
        /// </summary>
        public void OnSuspending(DateTime at)
        {
            lock (_lock) _suspendedAt = at;
            if (_scheduler != null) _scheduler.OnSuspend(at);
        }

        /// <summary>
        /// Windows is ending the session (WM_QUERYENDSESSION): fires the shutdown event and returns at once, with a line for
        /// the log (query = the message's flags in words; the shutdown triggers, how many play,
        /// the planned wait). Returns the seconds the app will wait for the shutdown triggers at WM_ENDSESSION
        /// (WaitShutdownTriggers; 0 = none plays): until the trigger engine's runs of the ones
        /// that play now let go and their exits are over (TriggerEngine.RunEndsAt) - and a streamed zone's cross-fade into
        /// the dark (TransitionMs) -, TriggerKinds.ShutdownMaxSeconds at the most (the condition's explanation names it):
        /// Windows kills an app about five seconds after WM_ENDSESSION, and the rest is for writing what the devices keep
        /// until the app runs again (dark, or PrepareLeaveBehind's lighting). It took 2.5 s for every run but a "seconds"
        /// one (that one's seconds) whatever the run was: a pass of 1.3 s kept Windows waiting 2.5 s, an exit animation let a
        /// "seconds" run go before the wait was over, and a trigger whose states did not hold kept Windows waiting for
        /// nothing. The loop is told which of them play (RenderLoop.BeginSessionEnd): once their runs are over the lights go
        /// dark and stay dark - the normal lighting came back between their end and the Stop at WM_ENDSESSION
        /// - until Windows ends the session or changes its mind (CancelSessionEnd: WM_ENDSESSION with FALSE, or
        /// none within SessionEndSafetyMs). The writing gets the rest of SessionEndMs
        /// (BeginSessionEnd, Shutdown): it had a budget of its own, 3 s and at least 200 ms a device, which with the 2.5 s
        /// here went past the five seconds.
        /// </summary>
        public double BeginShutdownTriggers(string query)
        {
            string head = "Session: " + (OperatingSystem.IsWindows() ? "Windows asks to end the session" : "the computer is shutting down") + " (" + query + "): ";
            try
            {
                int count; bool again = false; double left = 0;
                lock (_lock)
                {
                    if (_shutdown) return 0;
                    count = TriggerProfile().TriggersWith(TriggerKinds.Shutdown).Count;
                    if (count > 0 && _sessionEnding) { again = true; left = Math.Max(0, _shutdownEndsAt - Clock); }
                    else if (count > 0) _pendingEvents.Add(TriggerKinds.Shutdown);
                }
                if (count == 0) { _store.Log(head + "no shutdown trigger"); return 0; }
                // asked again before Windows answered the first: the end under way goes on (its triggers play, or the lights are dark)
                if (again) { _store.Log(head + "asked again - its shutdown triggers play already, " + left.ToString("0.00", CultureInfo.InvariantCulture) + " s left to wait"); return left; }
                Reevaluate();   // the shutdown triggers fire: the hand-over lets the leaving layers go at once (urgent)
                var playing = new List<string>();
                double secs = 0;
                lock (_lock)
                {
                    if (_shutdown) return 0;
                    double now = Clock, end = -1;
                    double fade = Settings.TransitionMs > 0 ? Settings.TransitionMs / 1000.0 : 0;
                    foreach (Layer t in TriggerProfile().TriggersWith(TriggerKinds.Shutdown))
                    {
                        double exits, letGo = _triggers.RunEndsAt(t.Id, out exits);
                        if (letGo < 0) continue;   // its states do not hold: it plays nothing
                        playing.Add(t.Id);
                        // over when its exits are over and a streamed zone has cross-faded into the dark - both from the moment it lets go
                        double over = letGo + Math.Max(exits, fade);
                        if (over > end) end = over;
                    }
                    if (playing.Count > 0)
                    {
                        secs = Math.Min(TriggerKinds.ShutdownMaxSeconds, Math.Max(0, end - now));
                        _shutdownEndsAt = now + secs;
                        _sessionEnding = true;
                        if (_sessionSafety == null) _sessionSafety = new Timer(OnSessionSafety, null, SessionEndSafetyMs, Timeout.Infinite);
                    }
                }
                if (playing.Count == 0) { _store.Log(head + count + " shutdown trigger(s), none plays (their conditions do not hold)"); return 0; }
                _loop.BeginSessionEnd(playing);
                _store.Log(head + count + " shutdown trigger(s), " + playing.Count + " playing - the app waits up to " + secs.ToString("0.00", CultureInfo.InvariantCulture) + " s for them at its end");
                return secs;
            }
            catch (Exception ex) { _store.Log("Shutdown triggers: " + ex.Message); return 0; }
        }

        /// <summary>
        /// Windows shutdown / log-off: compiles the lighting the controllers keep until the app runs again
        /// (Settings › "Lights before the app runs": the start-up triggers' layers or the normal lighting, as
        /// in-device versions) and hands it to the loop for Stop(StopMode.LeaveBehind). Returns false for "dark" or
        /// when nothing could be compiled — the caller then leaves the controllers dark as before.
        /// </summary>
        public bool PrepareLeaveBehind()
        {
            try
            {
                int choice = Settings.PowerOnLighting;
                if (choice <= 0) return false;
                Profile p;
                lock (_lock) p = _profile;
                if (p == null) return false;
                var groups = new List<string>();
                if (choice == 1) foreach (Layer t in p.TriggersWith(TriggerKinds.Startup)) groups.Add(t.Id);
                string what = _loop.SetLeaveBehind(p, groups);
                if (what == null) return false;
                _store.Log("Leave-behind: " + (groups.Count > 0 ? "start-up triggers" : "normal lighting") + " (" + what + ")");
                return true;
            }
            catch (Exception ex) { _store.Log("Leave-behind: " + ex.Message); return false; }
        }

        /// <summary>
        /// The time the whole end of a Windows session takes in the app, from WM_ENDSESSION: the
        /// shutdown triggers that still play (WaitShutdownTriggers), the leave-behind lighting compiled, the devices written
        /// (their flush gets what is left of it: Shutdown) and let go, the settings saved - within the five seconds Windows
        /// gives an app (BeginShutdownTriggers), with half a second to spare. Not measured on a real session end.
        /// </summary>
        const int SessionEndMs = 4500;
        /// <summary>
        /// Of SessionEndMs, what is kept for the work after the flush: the devices let go, the drivers'
        /// shared objects, the settings saved. The slow clean-ups come after the flush too now (the
        /// LEDKeeper watch, the signal drivers, the profile's save: Shutdown) and may run past the session's time - what the
        /// devices keep is written before them, and the settings were saved at WM_QUERYENDSESSION.
        /// </summary>
        const int SessionEndAfterFlushMs = 300;
        System.Diagnostics.Stopwatch _sessionEnd;   // (under _lock) started at WM_ENDSESSION (BeginSessionEnd); null = no session end

        /// <summary>
        /// Windows ends the session (WM_ENDSESSION, before anything else of it): from now the app's end
        /// keeps to SessionEndMs (Shutdown). The end is no longer called off by the safety time
        /// (OnSessionSafety), nor by CancelSessionEnd.
        /// </summary>
        public void BeginSessionEnd()
        {
            Timer safety;
            lock (_lock) { if (_sessionEnd == null) _sessionEnd = System.Diagnostics.Stopwatch.StartNew(); safety = _sessionSafety; _sessionSafety = null; }
            if (safety != null) { try { safety.Dispose(); } catch { } }
        }

        /// <summary>
        /// Blocks (WM_ENDSESSION) until the shutdown triggers' layers are over and the lights dark - the moment
        /// BeginShutdownTriggers worked out from the trigger engine's runs - or until the
        /// loop has the lights dark and their dark leave state handed to the devices already (RenderLoop.SessionEndWritten),
        /// whichever comes first; returns at once when none was started.
        /// </summary>
        public void WaitShutdownTriggers()
        {
            double end; lock (_lock) end = _shutdownEndsAt;
            if (end < 0) return;
            RenderLoop loop = _loop;   // (an app made without its constructor - a self-test's - has none)
            // on the triggers' monotonic clock (a Stopwatch): the wall clock waited longer when the
            // clock was set back meanwhile, inside WM_ENDSESSION on the UI thread. (Its comment said Environment.TickCount
            // was avoided because it wraps after 24.9 days; a span measured from a stamp does not mind the wrap, Ticks.Since.)
            while (Clock < end && (loop == null || !loop.SessionEndWritten)) Thread.Sleep(25);
        }

        /// <summary>
        /// How long the lights stay dark for the end of a Windows session that no WM_ENDSESSION
        /// follows: Windows sends one with FALSE when it calls the end off (CancelSessionEnd), and this is for an end that
        /// never comes - the normal lighting comes back after it (OnSessionSafety). A minute: Windows' screen of the programs
        /// that keep it from shutting down may stand a while before the user chooses.
        /// </summary>
        const int SessionEndSafetyMs = 60000;

        /// <summary>
        /// Windows did not end the session after all: WM_ENDSESSION with FALSE (MainForm),
        /// or none came within SessionEndSafetyMs of the query (OnSessionSafety). The lights the shutdown triggers left dark
        /// give way to the normal lighting (RenderLoop.CancelSessionEnd: the designs come back, their memory is written
        /// again); shutdown triggers that still play end by their own run, and the normal lighting comes after them as ever.
        /// Nothing once WM_ENDSESSION with TRUE came (BeginSessionEnd) or the app has shut down. reason: what happened, for
        /// the log's "Session end canceled" line. Any thread. The normal lighting is what the
        /// app shows now - the automation's choice included: what it could not do meanwhile (ApplyProfile refused the
        /// profiles) is done at once on the UI thread (CatchUpAutomation) - a rule's profile for the program in front, the
        /// user's back after a rule whose program left the front, a timed change that waited. The lights showed the profile
        /// of before until the automation's next turn, which the same program in front never brought.
        /// </summary>
        public void CancelSessionEnd(string reason)
        {
            Timer safety; bool armed;
            lock (_lock)
            {
                if (_shutdown || _sessionEnd != null) return;
                armed = _sessionEnding;
                _sessionEnding = false; _shutdownEndsAt = -1;
                safety = _sessionSafety; _sessionSafety = null;
            }
            if (safety != null) { try { safety.Dispose(); } catch { } }
            if (armed) { try { _loop.CancelSessionEnd(); } catch (Exception ex) { _store.Log("Session end: " + ex.Message); } }
            _store.Log("Session end canceled: " + reason + (armed ? " - the normal lighting comes back" : ""));
            if (armed) OnUi(CatchUpAutomation);   // (only an armed end refused anything: ApplyProfile asks _sessionEnding)
        }

        // thread-pool thread: no WM_ENDSESSION came within SessionEndSafetyMs of the query
        void OnSessionSafety(object state)
        {
            try { CancelSessionEnd("no WM_ENDSESSION came within " + (SessionEndSafetyMs / 1000) + " s of the query"); }
            catch (Exception ex) { _store.Log("Session end: " + ex.Message); }
        }

        void MarkDirty()
        {
            lock (_lock)
            {
                _dirty = true;
                if (_shutdown) return;
                if (_saveTimer == null) _saveTimer = new Timer(OnSaveTimer, null, 1000, Timeout.Infinite);
                else _saveTimer.Change(1000, Timeout.Infinite);
            }
        }

        // thread-pool thread: only thread-safe objects are touched - the profile is its own file (a write the UI need not wait for)
        void OnSaveTimer(object state)
        {
            try
            {
                bool dirty;
                lock (_lock) dirty = _dirty && !_shutdown;
                if (!dirty) return;
                AutoSave();
            }
            catch (Exception ex) { _store.Log("Auto-save failed: " + ex.Message); }
        }

        /// <summary>
        /// The autosave's write (OnSaveTimer): the active profile, only while it is still marked
        /// as changed and still there under its name - both asked inside the save gate (_saveGate), which a delete and a
        /// rename hold through their work, so the answer holds until the write is done. The timer's callback had asked
        /// _dirty alone, a moment before: a profile deleted or renamed just then was written again under the name it had.
        /// (A profile that is not there under its name stays marked as changed: the next save - the exit's among them -
        /// writes it, as a save that fails is tried again.)
        /// </summary>
        void AutoSave()
        {
            lock (_saveGate)
            {
                string name;
                lock (_lock) { if (!_dirty || _shutdown) return; name = _profileName; }
                if (!ProfileExists(name)) { _store.Log("Auto-save: the profile \"" + name + "\" is not there under that name now - nothing is written"); return; }
                SaveCurrentProfile();
            }
        }

        /// <summary>
        /// Saves immediately when an auto-save is pending. Nothing once the app is shut down: Shutdown
        /// saved what was pending and disposed the auto-save timer, which this changed then.
        /// Inside the save gate: an autosave that is writing now is waited for, so that what follows - a profile applied,
        /// renamed - comes after it.
        /// </summary>
        public void FlushPendingSave()
        {
            lock (_saveGate)
            {
                bool dirty;
                lock (_lock) { if (_shutdown) return; dirty = _dirty; if (_saveTimer != null) _saveTimer.Change(Timeout.Infinite, Timeout.Infinite); }
                if (dirty) { try { SaveCurrentProfile(); } catch (Exception ex) { _store.Log("Save failed: " + ex.Message); } }
            }
        }

        // ------------------------------------------------------------------ automation: app rules

        /// <summary>
        /// UI thread (ForegroundWatcher): a window of process exeName came to the front. The "program in front"
        /// triggers follow it; a matching app rule applies its profile (without recording it as the user's choice);
        /// when no rule matches and a rule was active, the user's profile comes back. Rules are deferred while a
        /// device page holds unsaved edits.
        /// </summary>
        public void OnForegroundApp(string exeName)
        {
            try
            {
                if (string.IsNullOrEmpty(exeName)) return;
                _lastForeground = ShortcutGuideEffect.ProgramInFront = exeName;
                bool triggers;
                lock (_lock) { _foregroundExe = exeName; triggers = TriggerProfile().HasCondition(TriggerKinds.ProgramInFront); }
                if (triggers) Reevaluate();
                AppSettings s = Settings;
                if (!s.AppRulesEnabled) return;
                AppRule rule = FindRule(exeName);
                if (rule != null && !ProfileExists(rule.Profile))
                {
                    // a rule whose profile was deleted does nothing (it used to apply "the first profile of the list")
                    if (!string.Equals(_missingRuleLogged, rule.Profile, StringComparison.OrdinalIgnoreCase)) { _missingRuleLogged = rule.Profile; _store.Log("App rule for " + exeName + " skipped: the profile \"" + rule.Profile + "\" does not exist"); }
                    rule = null;
                }
                string auto; lock (_lock) auto = _autoProfile;
                if (rule != null)
                {
                    if (auto != null && string.Equals(auto, rule.Profile, StringComparison.OrdinalIgnoreCase)) return;
                    if (string.Equals(CurrentProfileName, rule.Profile, StringComparison.OrdinalIgnoreCase) && auto == null)
                    {
                        lock (_lock) _autoProfile = rule.Profile;   // already showing it: just remember the rule is in charge
                        return;
                    }
                    if (AutomationBlocked) { _store.Log("App rule for " + exeName + " deferred: a page has unsaved edits"); return; }
                    string user = CurrentProfileName;
                    // refused - Windows is ending the session (ApplyProfile; its line says so):
                    // nothing of the rule is noted, so the catch-up after a canceled end (CatchUpAutomation) applies it. The
                    // rule was noted as in charge of a profile that did not show, and the same program in front did nothing more
                    if (!ApplyProfile(rule.Profile, false)) return;
                    lock (_lock) { if (_userProfile == null || auto == null) _userProfile = user; _autoProfile = rule.Profile; }
                    _store.Log("App rule: " + exeName + " → " + rule.Profile);
                }
                else if (auto != null)
                {
                    string back; lock (_lock) back = _userProfile;
                    if (EndAppRuleOverride()) _store.Log("App rule ended (" + exeName + "): back to " + back);
                }
            }
            catch (Exception ex) { _store.Log("App rule: " + ex.Message); }
        }

        /// <summary>
        /// Nothing listens to the program in front any more (SystemWatch.Follow): which one it is is not known from now on.
        /// The last one told was kept, and the rules switched on again an hour later applied its profile - for a program that
        /// was long gone. LastForegroundApp stays: a rule for the program the user came from. UI thread.
        /// </summary>
        public void ForgetProgramInFront()
        {
            lock (_lock) _foregroundExe = null;
            ShortcutGuideEffect.ProgramInFront = "";
        }

        /// <summary>
        /// The app rule in charge lets go: the user's own profile (_userProfile) comes back -
        /// unless it shows already -, and only then is the rule no longer in charge (_autoProfile null). true when no rule is
        /// in charge any more; false when the user's profile could not come back now - a page holds unsaved edits (it waits
        /// for them: SetPageDirty), or Windows is ending the session (ApplyProfile refuses; CancelSessionEnd catches up):
        /// the rule stays in charge until then. The rule's end and the rules switched off (OnForegroundApp, AppRulesChanged)
        /// let it go before the profile came back - and kept it gone when it did not: the rule's profile stayed on, counted
        /// as the user's own (no rule in charge: the shuffle went on with it, and nothing brought the user's profile back).
        /// UI thread.
        /// </summary>
        bool EndAppRuleOverride()
        {
            string auto, back;
            lock (_lock) { auto = _autoProfile; back = _userProfile; }
            if (auto == null) return true;
            if (AutomationBlocked) return false;
            bool shown = string.IsNullOrEmpty(back) || string.Equals(back, CurrentProfileName, StringComparison.OrdinalIgnoreCase);
            // no longer in charge before the profile changes: the window and the tray read IsAutoProfile at ProfileChanged
            lock (_lock) _autoProfile = null;
            if (shown || ApplyProfile(back, false)) return true;
            lock (_lock) if (_autoProfile == null) _autoProfile = auto;   // refused: still in charge (no profile changed meanwhile)
            return false;
        }

        /// <summary>
        /// The app rules catch up with what they could not do meanwhile: the program in front
        /// looked at again (a rule deferred or refused applies, one whose program left the front lets go) - or, the rules
        /// switched off, the rule that was still in charge lets go (EndAppRuleOverride). Every page clean (SetPageDirty), a
        /// session end called off (CatchUpAutomation). UI thread.
        /// </summary>
        void CatchUpAppRules()
        {
            if (Settings.AppRulesEnabled)
            {
                string front; lock (_lock) front = _foregroundExe;
                if (front != null) OnForegroundApp(front);   // (it logs its own failures)
                return;
            }
            try { EndAppRuleOverride(); }
            catch (Exception ex) { _store.Log("App rules: " + ex.Message); }
        }

        /// <summary>
        /// Windows called the end of the session off (CancelSessionEnd, after ApplyProfile
        /// refused the profiles meanwhile): the automation does at once what it could not - a timed profile change that
        /// waited (ApplyScheduledProfile), then the app rules (CatchUpAppRules), in the order a page that becomes clean takes
        /// them (SetPageDirty). Nothing while a page holds unsaved edits (that page's catch-up does it), when Windows ends
        /// the session again, or once the app shuts down. UI thread (OnUi).
        /// </summary>
        void CatchUpAutomation()
        {
            try
            {
                string waiting = null, waitingAt = null;
                lock (_lock)
                {
                    if (_shutdown || _sessionEnding || _dirtyPages.Count > 0) return;
                    if (_scheduledProfile != null) { waiting = _scheduledProfile; waitingAt = _scheduledProfileAt; _scheduledProfile = null; _scheduledProfileAt = null; }
                }
                if (waiting != null) ApplyScheduledProfile(waiting, waitingAt, "the end of the session, which Windows called off");
                CatchUpAppRules();
            }
            catch (Exception ex) { _store.Log("Session end canceled: the automation's catch-up: " + ex.Message); }
        }

        /// <summary>
        /// The app rule for a program, by its bare name - the triggers' one rule for a program's name (TriggerKinds.BareProcess:
        /// no folder, no ".exe", the Turkish İ and ı as i). It had a copy of that rule of its
        /// own (StripExe), which a fix of the one would have left behind, and which compared with OrdinalIgnoreCase, which
        /// does not take İ to i: a rule for "DİSCORD.EXE" (Caps Lock on a Turkish keyboard) never matched discord.exe.
        /// </summary>
        AppRule FindRule(string exeName)
        {
            string bare = TriggerKinds.BareProcess(exeName);
            foreach (AppRule r in Settings.AppRules)
            {
                if (r == null || string.IsNullOrEmpty(r.Process)) continue;
                if (TriggerKinds.BareProcess(r.Process) == bare) return r;
            }
            return null;
        }

        /// <summary>The exe name of the last foreground window that was not this app (for "use the current app" in the rule editor).</summary>
        public string LastForegroundApp { get { return _lastForeground; } }

        /// <summary>
        /// Settings > Profiles & Schedule, the per-app rules edited: re-check the current foreground app against the (new)
        /// rules - switched off, the rule in charge lets go and the user's profile comes back.
        /// As the catch-up does it (CatchUpAppRules): the rule lets go only when the user's profile does come back - a page
        /// with unsaved edits or Windows ending the session keeps it in charge until their own catch-up. It was let go at
        /// once, and its profile stayed on as if it were the user's own.
        /// </summary>
        public void AppRulesChanged()
        {
            _store.SaveSettings();
            CatchUpAppRules();
        }

        /// <summary>Hotkey: flips the app rules on / off.</summary>
        public void ToggleAutomation()
        {
            Settings.AppRulesEnabled = !Settings.AppRulesEnabled;
            _store.Log("App rules " + (Settings.AppRulesEnabled ? "enabled" : "disabled") + " (hotkey)");
            AppRulesChanged();
            SettingsWereChanged();
        }

        // ------------------------------------------------------------------ automation: schedule / shuffle

        /// <summary>
        /// Settings > Profiles & Schedule, the schedule edited (UI thread): re-arm the timer -
        /// on a copy of the new list (Scheduler.Rearm), and with everything due up to now counted as seen first
        /// (Scheduler.MarkSeen, saved with the settings): the next start's catch-up ran an entry added with a time already
        /// past.
        /// </summary>
        public void ScheduleChanged()
        {
            Scheduler scheduler = _scheduler;
            if (scheduler != null) scheduler.MarkSeen();
            _store.SaveSettings();
            if (scheduler != null) scheduler.Rearm(false);
        }

        /// <summary>
        /// Runs one schedule entry (UI thread). Profile changes are the user's choice (persisted).
        /// A page with unsaved edits holds back a profile change alone - a switch would throw the edits away -, and that
        /// one is applied once every page is clean (SetPageDirty): the scheduler fires an entry once, and every entry,
        /// "22:00 lights off" too, was skipped for good while a page was dirty, although the brightness and the lights leave
        /// the page's edits alone (as the hotkeys and the commands set them whatever the pages hold).
        /// </summary>
        public void RunScheduleEntry(ScheduleEntry e)
        {
            if (e == null) return;
            try
            {
                switch (e.Action)
                {
                    case ScheduleEntry.ActionProfile:
                        if (string.IsNullOrEmpty(e.Value)) break;
                        if (!ProfileExists(e.Value)) { _store.Log("Schedule " + e.Time + " skipped: the profile \"" + e.Value + "\" does not exist"); return; }
                        if (AutomationBlocked)
                        {
                            lock (_lock) { _scheduledProfile = e.Value; _scheduledProfileAt = e.Time; }
                            _store.Log("Schedule " + e.Time + ": the profile \"" + e.Value + "\" waits - a page has unsaved edits; it is applied once they are saved or discarded");
                            return;
                        }
                        lock (_lock) { _scheduledProfile = null; _scheduledProfileAt = null; }   // applied now: one that waited is older
                        if (!ApplyProfile(e.Value, true)) { WaitForSessionEnd(e.Value, e.Time); return; }
                        break;
                    case ScheduleEntry.ActionBrightness:
                        {
                            // the main brightness that follows the screen is the screen's: see NudgeBrightness
                            if (Settings.MasterFollowsScreen) { _store.Log("Schedule " + e.Time + ": the brightness is left as it is - the main brightness follows the screen"); return; }
                            double v;
                            if (!TryParsePercent(e.Value, out v)) { _store.Log("Schedule " + e.Time + " skipped: the brightness \"" + e.Value + "\" is no number"); return; }
                            SetMasterBrightness(Math.Max(0, Math.Min(100, v)) / 100.0, true);
                            break;
                        }
                    case ScheduleEntry.ActionLightsOff: SwitchLights(false); break;
                    case ScheduleEntry.ActionLightsOn: SwitchLights(true); break;
                }
                _store.Log("Schedule " + e.Time + ": " + e.Action + " " + e.Value);
            }
            catch (Exception ex) { _store.Log("Schedule: " + ex.Message); }
        }

        /// <summary>
        /// The profile of a timed action that waited for a page's unsaved edits (SetPageDirty), applied
        /// once every page is clean - as the entry would have applied it -, unless the profile is gone meanwhile. UI thread.
        /// Or for Windows' end of the session to be called off (CatchUpAutomation); waitedFor:
        /// what it waited for, for the log. Refused again (ApplyProfile: Windows is ending the session), it waits again.
        /// </summary>
        void ApplyScheduledProfile(string name, string at, string waitedFor)
        {
            try
            {
                if (!ProfileExists(name)) { _store.Log("Schedule " + at + " skipped: the profile \"" + name + "\" does not exist"); return; }
                if (!ApplyProfile(name, true)) { WaitForSessionEnd(name, at); return; }
                _store.Log("Schedule " + at + ": " + ScheduleEntry.ActionProfile + " " + name + " (it waited for " + waitedFor + ")");
            }
            catch (Exception ex) { _store.Log("Schedule: " + ex.Message); }
        }

        /// <summary>
        /// A timed profile change ApplyProfile refused - Windows is ending the session - waits as
        /// one does for a page's unsaved edits (_scheduledProfile), unless a later one waits already: applied when Windows
        /// calls the end off (CatchUpAutomation), gone with the app when it does not. It was dropped (the scheduler fires an
        /// entry once) while the log said it was applied.
        /// </summary>
        void WaitForSessionEnd(string name, string at)
        {
            bool waits;
            lock (_lock) { waits = _scheduledProfile == null; if (waits) { _scheduledProfile = name; _scheduledProfileAt = at; } }
            if (waits) _store.Log("Schedule " + at + ": the profile \"" + name + "\" waits - " + SessionEndingText + "; it is applied if the end is called off");
        }

        /// <summary>Settings > Profiles & Schedule, "Change the profile every" edited (or start-up): starts / stops the shuffle timer.</summary>
        public void RearmShuffle()
        {
            lock (_lock)
            {
                if (_shutdown) return;
                int minutes = Settings.ShuffleMinutes;
                if (minutes <= 0)
                {
                    if (_shuffleTimer != null) _shuffleTimer.Change(Timeout.Infinite, Timeout.Infinite);
                    return;
                }
                int ms = minutes * 60000;
                if (_shuffleTimer == null) _shuffleTimer = new Timer(OnShuffleTimer, null, ms, ms);
                else _shuffleTimer.Change(ms, ms);
            }
        }

        // thread-pool thread
        void OnShuffleTimer(object state)
        {
            try
            {
                if (_shutdown || Settings.ShuffleMinutes <= 0) return;
                OnUi(delegate
                {
                    if (AutomationBlocked) { _store.Log("Shuffle skipped: a page has unsaved edits"); return; }
                    if (IsAutoProfile) return;   // an app rule is in charge right now
                    List<string> names = _store.ListProfiles();
                    if (names.Count < 2) return;
                    string cur = CurrentProfileName;
                    string next;
                    if (Settings.ShuffleRandom)
                    {
                        if (_shuffleRnd == null) _shuffleRnd = new Random();
                        do { next = names[_shuffleRnd.Next(names.Count)]; } while (string.Equals(next, cur, StringComparison.OrdinalIgnoreCase));
                    }
                    else
                    {
                        int idx = -1;
                        for (int i = 0; i < names.Count; i++) if (string.Equals(names[i], cur, StringComparison.OrdinalIgnoreCase)) { idx = i; break; }
                        next = names[(idx + 1) % names.Count];
                    }
                    _store.Log("Shuffle: " + next);
                    ApplyProfile(next, true);
                });
            }
            catch (Exception ex) { _store.Log("Shuffle: " + ex.Message); }
        }

        // ------------------------------------------------------------------ command line / pipe commands

        /// <summary>
        /// Executes one text command (UI thread) and returns the reply: "profile &lt;name&gt;", "brightness &lt;0-100&gt;",
        /// "lights on|off|toggle", "next", "prev", "status", "profiles", "show". Used by the named-pipe server and
        /// by a command-line launch while another instance runs.
        /// </summary>
        public string RunCommand(string line)
        {
            try
            {
                line = (line ?? "").Trim();
                if (line.Length == 0) return "ERR empty command";
                // a whole command line with its terminal, as "rmfml" sends it: answered as one
                if (line[0] == '{') return Json.Serialize(Commands.Run(this, Json.ConvertTo<CommandRequest>(Json.DeserializeObject(line))));
                int sp = line.IndexOf(' ');
                string cmd = (sp < 0 ? line : line.Substring(0, sp)).ToLowerInvariant();
                string arg = sp < 0 ? "" : line.Substring(sp + 1).Trim();
                switch (cmd)
                {
                    case "profile":
                        {
                            if (arg.Length == 0) return "OK " + CurrentProfileName;
                            string match = null;
                            foreach (string n in _store.ListProfiles()) if (string.Equals(n, arg, StringComparison.OrdinalIgnoreCase)) { match = n; break; }
                            if (match == null) return "ERR no profile named \"" + arg + "\"";
                            if (AutomationBlocked) return "ERR a device page has unsaved edits";
                            // refused while Windows ends the session (ApplyProfile): it answered "OK"
                            if (!ApplyProfile(match, true)) return "ERR " + SessionEndingText;
                            return "OK " + match;
                        }
                    case "brightness":
                        {
                            if (arg.Length == 0) return "OK " + (int)Math.Round(MasterBrightness * 100);
                            // the main brightness that follows the screen is the screen's: see NudgeBrightness
                            if (Settings.MasterFollowsScreen) return "ERR the main brightness follows the screen brightness (Settings, General)";
                            double v;
                            if (!TryParsePercent(arg, out v)) return "ERR brightness needs 0..100";
                            SetMasterBrightness(Math.Max(0, Math.Min(100, v)) / 100.0, true);
                            return "OK " + (int)Math.Round(MasterBrightness * 100);
                        }
                    case "lights":
                        {
                            string a = arg.ToLowerInvariant();
                            if (a == "on") SwitchLights(true); else if (a == "off") SwitchLights(false); else if (a == "toggle" || a.Length == 0) ToggleLights();
                            else return "ERR lights on|off|toggle";
                            return "OK lights " + (MasterBrightness > 0.005 ? "on" : "off");
                        }
                    case "next": if (AutomationBlocked) return "ERR a device page has unsaved edits"; return StepProfile(1) ? "OK " + CurrentProfileName : "ERR " + SessionEndingText;
                    case "prev": case "previous": if (AutomationBlocked) return "ERR a device page has unsaved edits"; return StepProfile(-1) ? "OK " + CurrentProfileName : "ERR " + SessionEndingText;
                    case "profiles": return "OK " + string.Join("|", _store.ListProfiles().ToArray());
                    case "status":
                        {
                            RenderStats st = _loop.Stats;
                            string trig; lock (_lock) trig = DescribeActive().Replace(", ", "+").Replace(' ', '_');
                            // every device by its name - the reference machine's:
                            // "KLC_keyboard:Connected,ALC_bar+logo:Connected"; it once said "keyboard=... alc=..." for
                            // the SteelSeries hub's two controllers
                            var devs = new List<string>();
                            foreach (ILightingDevice d in ZoneDevices()) devs.Add(NameOf(d).Replace(' ', '_') + ":" + (PresentOf(d) ? StatusOf(d).ToString() : "NotPresent"));
                            return "OK profile=" + ReportedProfile + " brightness=" + (int)Math.Round(MasterBrightness * 100) +
                                   " triggers=" + trig + " devices=" + (devs.Count > 0 ? string.Join(",", devs.ToArray()) : "none") +
                                   (st != null ? " modes=" + st.ModesText().Replace(", ", ",") : "") + " version=" + Installer.Version;
                        }
                    case "show": RequestShow(); return "OK";
                    default: return "ERR unknown command \"" + cmd + "\" (profile, brightness, lights, next, prev, profiles, status, show)";
                }
            }
            catch (Exception ex) { return "ERR " + ex.Message; }
        }

        /// <summary>Raised by the "show" command (the window opens).</summary>
        public event Action ShowRequested;
        /// <summary>Raised by the "stop" command (the app ends).</summary>
        public event Action ExitRequested;

        /// <summary>Asks for the window, for the end; false when nobody can do it.</summary>
        public bool RequestShow() { Action h = ShowRequested; if (h != null) h(); return h != null; }
        public bool RequestExit() { Action h = ExitRequested; if (h != null) h(); return h != null; }
        /// <summary>Whether a "stop" would be heard (the UI tour asks: the window has to end the app as the tray's Exit does).</summary>
        internal bool ExitIsHeard { get { return ExitRequested != null; } }

        /// <summary>
        /// A brightness in percent as a command or a timed action gives it - "40", "40%", "37.5", and
        /// "37,5" with the comma the number boxes take for the decimal mark too (NumberBox) -, false for anything else. NaN
        /// and infinity are no numbers here: "--brightness NaN" was read, NaN stayed NaN through the clamp and
        /// SetMasterBrightness made it 0 - the lights went off, and the reply was "OK 0". The caller clamps to 0..100.
        /// </summary>
        static bool TryParsePercent(string text, out double percent)
        {
            percent = 0;
            if (text == null) return false;
            string t = text.Trim().TrimEnd('%').Trim().Replace(',', '.');
            double v;
            if (!double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out v) || double.IsNaN(v) || double.IsInfinity(v)) return false;
            percent = v;
            return true;
        }

        // ------------------------------------------------------------------ custom animations

        /// <summary>The animations that fit zones of this shape (made on a keyboard, a strip, a matrix or a point).</summary>
        public List<CustomAnimation> ListAnimations(ZoneType shape)
        {
            var list = new List<CustomAnimation>();
            foreach (CustomAnimation a in _store.ListAnimations()) if (a.Shape == shape) list.Add(a);
            return list;
        }

        /// <summary>
        /// Saves a layer stack as a custom animation (layers are cloned). Returns the stored animation -
        /// null when it could not be written, error the system's message (null without one): the page says so.
        /// </summary>
        public CustomAnimation SaveAnimation(ZoneType shape, string name, IList<Layer> layers, out string error)
        {
            var a = new CustomAnimation();
            a.Shape = shape;
            a.Name = string.IsNullOrEmpty(name) ? "My animation" : name.Trim();
            if (layers != null) foreach (Layer l in layers) if (l != null) a.Layers.Add(l.Clone());
            if (!_store.SaveAnimation(a, out error)) return null;
            Action h = AnimationsChanged; if (h != null) h();
            return a;
        }

        /// <summary>Deletes a saved animation by its id (AppStore.DeleteAnimation); error: the system's message when it failed, null without one.</summary>
        public bool DeleteAnimation(string id, out string error)
        {
            bool ok = _store.DeleteAnimation(id, out error);
            if (ok) { Action h = AnimationsChanged; if (h != null) h(); }
            return ok;
        }

        // ------------------------------------------------------------------ power

        /// <summary>
        /// UI thread (MainForm: WM_TIMECHANGE): Windows says its time was changed. Nothing listened for
        /// it. .NET keeps the local time zone it read first (DateTime.Now, TimeZoneInfo.Local) until it is told to read it
        /// again (TimeZoneInfo.ClearCachedData), so it is read again here: after a change of the zone (travel, the automatic
        /// time zone) the schedule, "Between the hours" and the clock effects went on in the old one. Then the schedule is
        /// armed by the new clock (Scheduler.OnClockChanged: its timer ran on a span measured before, and the entries a clock
        /// set forward went past were skipped), and the triggers are evaluated by it.
        /// </summary>
        public void OnClockChanged()
        {
            try
            {
                TimeZoneInfo.ClearCachedData();
                _store.Log("Clock: Windows' time changed - now " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " (" + TimeZoneInfo.Local.Id + ")");
                if (_scheduler != null) _scheduler.OnClockChanged();
                Reevaluate();
            }
            catch (Exception ex) { _store.Log("Clock change: " + ex.Message); }
        }

        /// <summary>The resume's work 2 s after a resume (AfterResume; restarted when called again meanwhile): only while "Re-apply lighting after sleep" is on.</summary>
        void ScheduleResumeRescan()
        {
            if (!Settings.ReapplyOnResume) return;
            lock (_lock)
            {
                if (_shutdown) return;
                if (_wokeAt == DateTime.MinValue) _wokeAt = WakeMoment(_suspendedAt, _displayOnAt, DateTime.UtcNow);   // the first notification of this wake-up
                if (_resumeTimer == null) _resumeTimer = new Timer(OnResumeTimer, null, 2000, Timeout.Infinite);
                else _resumeTimer.Change(2000, Timeout.Infinite);
            }
        }

        /// <summary>
        /// At a resume notification (now): when the wake-up began (UTC) - the moment the re-apply counts a device's memory
        /// write from. The display-on notification when it came after the last suspend one (the display is off while the
        /// laptop sleeps, so it came with this wake-up: Windows may tell the display before the resume, and its wake write
        /// is then already out), else now. Which of the two comes first on the reference
        /// machine is not measured: either order gives each device one write. Static: the loop's self-test checks it.
        /// </summary>
        static DateTime WakeMoment(DateTime suspendedAt, DateTime displayOnAt, DateTime now)
        {
            return suspendedAt != DateTime.MinValue && displayOnAt > suspendedAt && displayOnAt <= now ? displayOnAt : now;
        }

        // thread-pool thread
        void OnResumeTimer(object state)
        {
            try
            {
                DateTime woke;
                lock (_lock) { if (_shutdown) return; woke = _wokeAt; _wokeAt = DateTime.MinValue; }
                if (woke == DateTime.MinValue) return;   // re-armed by a notification that came as the work began: it was done for this wake-up
                // the line says what each device got, from the loop's report (it said "the
                // lighting re-applied once where it was not written since the wake-up" whatever was done)
                AfterResume(Settings, RescanDevices, _loop, woke, delegate(string done) { LogOffLoop("Power: resume - the devices were looked for again, then re-applied once from the wake-up: " + done); });
            }
            catch (Exception ex) { _store.Log("Resume re-apply failed: " + ex.Message); }
        }

        /// <summary>
        /// What "Re-apply lighting after sleep" (Settings.ReapplyOnResume) does 2 s after a wake-up:
        /// the devices are looked for again (a controller that dropped off the bus while asleep is connected anew),
        /// then the render loop hands every device its last state once more (RenderLoop.Reapply): a controller that kept
        /// its handle through the sleep but lost what it showed gets it back. Once per wake-up, never a repeated write: the
        /// app does not race another lighting program with writes of its own. woke = when the wake-up
        /// began: a device whose memory was written since - its driver's own write after the reconnect (the SteelSeries hub
        /// re-queues its last state), the display's wake write at the end of a screen-off trigger, a new state - is left
        /// out, so that each device gets one write in all. Nothing at all while the switch is off (it may have been turned
        /// off during the 2 s). Until then the switch only rescanned, and its text promised the re-send. Static: the loop's
        /// self-test runs it with fake devices. Returns whether it did the work; told gets what
        /// each device got, once the loop has done it (RenderLoop.Reapply).
        /// </summary>
        static bool AfterResume(AppSettings settings, Action rescan, RenderLoop loop, DateTime woke, Action<string> told)
        {
            if (settings == null || !settings.ReapplyOnResume) return false;
            rescan();
            loop.Reapply(woke, false, told);   // (a sleep leaves the memory the app's own: a streamed device's waits for the stream's end)
            return true;
        }

        const int RescanDebounceMs = 500;

        /// <summary>
        /// One rescan of the devices (RescanDevices) half a second after the last ask - a USB hub or a dock sends a storm
        /// of the device changes Windows reports, which each ask. A driver may hold its own scans apart on top of it: the
        /// SteelSeries hub's two devices ask one right after the other, and the second ask gets one scan of the hub's
        /// deferred to half a second after the first - two scans (RescanDevices). A device that reconnects may be
        /// written again by its driver on its own (the SteelSeries hub re-queues its last state). reapply:
        /// the user asked - Settings' Rescan devices, the device strip's Retry, whose texts say the lighting is sent
        /// once more -, and after the rescan the render loop hands every device its last state again, once
        /// (RenderLoop.Reapply): a zone that stopped answering while its controller stayed connected gets it back - a
        /// device whose memory was written after the first ask (the reconnect's own write, a new state) is left out, so
        /// that it is written once. A device change never re-applies, nor does the setup page's
        /// Re-check (it only looks). Until then this was RescanAndReapply, which only rescanned.
        /// </summary>
        public void ScheduleRescan(bool reapply)
        {
            lock (_lock)
            {
                if (_shutdown) return;
                if (reapply && !_rescanReapply) { _rescanReapply = true; _rescanAskedAt = DateTime.UtcNow; }
                if (_rescanTimer == null) _rescanTimer = new Timer(OnRescanTimer, null, RescanDebounceMs, Timeout.Infinite);
                else _rescanTimer.Change(RescanDebounceMs, Timeout.Infinite);
            }
        }

        /// <summary>
        /// For the first minute after the start: while a controller of the loop's zones is not connected, the
        /// devices are looked for again every 2 s (RescanDevices). A controller that comes later is found through Windows'
        /// device-change messages to the window (MainForm: WM_DEVICECHANGE, then ScheduleRescan) - which reach it only once
        /// the window has its handle and its message loop runs, a second or two after the first look at the devices in the
        /// constructor: a controller that came in between was never looked for again. Seen at a boot:
        /// the bar + logo controller, missing at the start, was not seen for the whole session - the app showed the keyboard
        /// alone until it was started again. A device whose driver has no rescan (IRescannable) is not asked.
        /// </summary>
        void WatchArrivals()
        {
            if (UiTest.Enabled) return;
            lock (_lock)
            {
                if (_shutdown) return;
                _arrivalWatch = System.Diagnostics.Stopwatch.StartNew();
                _arrivalTimer = new Timer(OnArrivalTimer, null, ArrivalPollMs, ArrivalPollMs);
            }
        }

        // thread-pool thread, every 2 s for the first minute (WatchArrivals); a look finds nothing new in a few milliseconds
        void OnArrivalTimer(object state)
        {
            try
            {
                lock (_lock)
                {
                    if (_shutdown || _arrivalTimer == null) return;
                    if (ControllersReady || _arrivalWatch.ElapsedMilliseconds >= ArrivalWatchMs) { _arrivalTimer.Dispose(); _arrivalTimer = null; return; }
                }
                RescanDevices();
            }
            catch (Exception ex) { _store.Log("Rescan at the start: " + ex.Message); }
        }

        // thread-pool thread: the rescan ScheduleRescan asked for, and the re-apply when one of the asks wanted it
        void OnRescanTimer(object state)
        {
            bool reapply; DateTime asked;
            lock (_lock) { if (_shutdown) return; reapply = _rescanReapply; asked = _rescanAskedAt; _rescanReapply = false; }
            try
            {
                RescanDevices();
                // the line says what each device got, from the loop's report (it said "the
                // lighting re-applied once where it was not written since the ask" whatever was done)
                // the user asks because the lights are wrong: a streamed device's memory is written now too
                if (reapply) _loop.Reapply(asked, true, delegate(string done) { LogOffLoop("Rescan: re-applied once from the ask (the user asked): " + done); });
            }
            catch (Exception ex) { _store.Log("Rescan failed: " + ex.Message); }
        }

        /// <summary>
        /// The devices whose driver can look for their controller again (IRescannable), one after the other on the
        /// calling pool thread (a scan may block for the time an enumeration takes), then a look at their presence and
        /// status. Two devices of one controller family may share what they scan (e.g. the SteelSeries hub): it is then
        /// scanned twice, a few milliseconds each. (At first the app scanned the SteelSeries hub itself, the
        /// others apart.)
        /// </summary>
        void RescanDevices()
        {
            foreach (ILightingDevice d in ZoneDevices())
            {
                var r = d as IRescannable;
                if (r == null) continue;
                try { r.Rescan(); }
                catch (Exception ex) { _store.Log("Rescan of " + NameOf(d) + " failed: " + ex.Message); }
            }
            DeviceWatch w = _watch;
            if (w != null) w.Poll();
        }

        // ------------------------------------------------------------------ diagnostics

        /// <summary>
        /// The diagnostics line of the background readers - the key input listener, the stats
        /// sampler, the audio capture (with its last error) and the screen sampler -: one wording for the copied report
        /// and the diagnostics card, which each built it themselves ("Input listener … audio … screen" in the one,
        /// "Key input listener … audio capture … screen sampler" in the other).
        /// </summary>
        public string SamplersText()
        {
            return "Key input listener: " + (_loop.InputWanted ? "on" : "off") + ", stats sampler: " + (SystemStats.IsSampling ? "on" : "off")
                 + ", audio capture: " + (AudioCapture.Playing.IsActive ? "on" : "off") + (AudioCapture.Playing.LastError != null ? " (" + AudioCapture.Playing.LastError + ")" : "")
                 + ", microphone: " + (AudioCapture.Microphone.IsActive ? "on" : "off") + (AudioCapture.Microphone.LastError != null ? " (" + AudioCapture.Microphone.LastError + ")" : "")
                 + ", screen sampler: " + (ScreenSampler.HasFrame ? "on" : "off");
        }

        /// <summary>The diagnostics line of the effects - how many are registered, and why the list is short when it is -, one wording for the copied report and the diagnostics card.</summary>
        public static string EffectsText()
        {
            return "Effects: " + EffectRegistry.All.Count + " registered" + (string.IsNullOrEmpty(EffectRegistry.DiscoveryError) ? "" : " - " + EffectRegistry.DiscoveryError);
        }

        /// <summary>A text summary for "Copy diagnostics": version, install state, devices and the HID interfaces of the start, loop, automation, tail of the log.</summary>
        public string DiagnosticsText()
        {
            var sb = new StringBuilder();
            sb.AppendLine(Installer.AppName + " " + Installer.Version + (DevRun.Enabled ? " (development run, --dev)" : Updates.Installed ? " (installed)" : " (not the installed copy)") + ", language " + (L.Code.Length == 0 ? "en" : L.Code));
            sb.AppendLine(System.Runtime.InteropServices.RuntimeInformation.OSDescription + ", .NET " + Environment.Version + ", " + (Environment.Is64BitProcess ? "x64" : "x86"));
            sb.AppendLine("Data: " + _store.DataDir);
            int battery; bool onAc; string trig;
            lock (_lock) { battery = _batteryPercent; onAc = _onAc; trig = DescribeActive(); }
            sb.AppendLine("Profile: " + ReportedProfile + ", brightness " + (int)Math.Round(MasterBrightness * 100) + "%, triggers " + trig +
                          ", power " + (onAc ? "plugged in" : "on battery") + (battery >= 0 ? " (" + battery + "%)" : ""));
            // every controller and the loop device by device (it once had a line for the keyboard's controller and one
            // for the bar + logo controller's)
            sb.AppendLine(DevicesText());
            // the HID interfaces of the start and the drivers' notes (a second identical controller),
            // as the diagnostics card shows them under the devices
            sb.AppendLine(HidReport());
            // the window's own movements: whether they are shown, and how the last page transition went on THIS screen
            sb.AppendLine("Window motion: " + (Motion.Enabled ? "on" : (Motion.SystemAllows ? "off" : "off (Windows' Animation effects are off)")) + ", " + (Settings.UiMotion ?? "normal")
                          + (string.IsNullOrEmpty(PageTransition.LastReport) ? "" : "; last transition - " + PageTransition.LastReport));
            sb.AppendLine(SamplersText());
            AppSettings s = Settings;
            sb.AppendLine("Automation: rules " + (s.AppRulesEnabled ? "on" : "off") + " (" + s.AppRules.Count + "), schedule " + (s.ScheduleEnabled ? "on" : "off") + " (" + s.Schedule.Count + "), shuffle " + s.ShuffleMinutes + " min, language setting " + (string.IsNullOrEmpty(s.Language) ? "the system's" : s.Language));   // "" follows the system (L.Resolve)
            sb.AppendLine(EffectsText());
            string others = OtherLightingSoftware.Running();
            // what the packages say of those programs, as the start's log line: they drive the same controllers
            sb.AppendLine("Other lighting software: " + others + (others == "none" ? "" : "  (named by the driver packages; this app does not interfere with it)"));
            sb.AppendLine("Other software reading the same sources: " + OtherLightingSoftware.RunningReaders());   // the signal drivers' packages' programs
            LedKeeperWatch lk; lock (_lock) lk = _ledKeeper;   // Settings › General "Follow the LEDKeeper app"
            sb.AppendLine("LEDKeeper: " + (lk == null ? "not followed" : "followed through " + lk.How + ", " + lk.Summary()));
            sb.AppendLine();
            sb.AppendLine("---- last log lines ----");
            try
            {
                string[] lines = System.IO.File.ReadAllLines(_store.LogPath);
                int from = Math.Max(0, lines.Length - 80);
                for (int i = from; i < lines.Length; i++) sb.AppendLine(lines[i]);
            }
            catch (Exception ex) { sb.AppendLine("(log unreadable: " + ex.Message + ")"); }
            return sb.ToString();
        }

        // ------------------------------------------------------------------ shutdown

        /// <summary>A session at least this long that never saw a device the machine was expected to have counts as one without it.</summary>
        const double ForgetUnseenAfterSeconds = 60;

        /// <summary>The sessions in a row without a device after which it is not waited for any more.</summary>
        const int ForgetAfterMissedSessions = 3;

        /// <summary>
        /// At the exit: a device this machine was expected to have (SeenDevices: the start built its zones and waited for
        /// it) that a whole session of a minute or more never saw counts one session more in a row without it
        /// (AppSettings.MissedSessions; CountMissedSession), and after ForgetAfterMissedSessions of them it is not waited
        /// for at the next start - a laptop without that controller is not one whose controller is late. A shorter session
        /// (an exit at boot, before a late controller came) counts nothing. Once this was done for the bar + logo controller
        /// alone (AlcSeen), at every exit. One session without it did it until then: the bar +
        /// logo controller missed in one session (a boot where it never showed up) had no zones at the next one, where it
        /// comes seconds after the keyboard - the start-up animation played on the keyboard alone, the bar stayed dark for
        /// the whole session, and nothing put the controller back (the device watch follows the loop's devices alone).
        /// Once a run (_devicesCounted), and first at WM_QUERYENDSESSION - the window calls it
        /// before its save of the settings (MainForm), so that save holds the count and is the end's only write
        /// (once, and only if they changed); Shutdown's call counts only when no query came. Shutdown counted after
        /// that save, and a count that changed MissedSessions wrote settings.json a second time. A device that comes after
        /// all - Windows called the end off - breaks its row as it shows up (OnDeviceChanged). Never throws.
        /// </summary>
        public void ForgetDevicesNotSeen()
        {
            try
            {
                if (UiTest.Enabled || _clock.Elapsed.TotalSeconds < ForgetUnseenAfterSeconds) return;
                lock (_lock) { if (_devicesCounted) return; _devicesCounted = true; }
                foreach (string line in CountMissedSession(Settings, ZoneDevices())) _store.Log(line);
            }
            catch (Exception ex) { _store.Log("Devices: " + ex.Message); }
        }

        bool _devicesCounted;   // (under _lock) this run's session has been counted (ForgetDevicesNotSeen): once a run

        /// <summary>
        /// One session's count (ForgetDevicesNotSeen) on the settings: each expected device of
        /// the list that was not there one session more in a row without it - at ForgetAfterMissedSessions it goes off
        /// SeenDevices -, each that was there its row broken. Returns the lines for the log. Static: the loop self-test
        /// counts sessions with it.
        /// </summary>
        static List<string> CountMissedSession(AppSettings s, List<ILightingDevice> devices)
        {
            var lines = new List<string>();
            foreach (ILightingDevice d in devices)
            {
                string key = KeyOf(d);
                if (key.Length == 0 || !s.SeenDevices.Contains(key)) continue;
                if (PresentOf(d)) { s.MissedSessions.Remove(key); continue; }
                int missed;
                s.MissedSessions.TryGetValue(key, out missed);
                missed++;
                if (missed < ForgetAfterMissedSessions)
                {
                    s.MissedSessions[key] = missed;
                    lines.Add("Devices: " + NameOf(d) + " did not show up in this session (" + missed + " of " + ForgetAfterMissedSessions + " in a row) - the next start still waits for it");
                    continue;
                }
                s.SeenDevices.Remove(key);
                s.MissedSessions.Remove(key);
                lines.Add("Devices: " + NameOf(d) + " did not show up in " + missed + " sessions in a row - forgotten: the next start does not wait for it");
            }
            return lines;
        }

        /// <summary>Shutdown(StopMode.KeepRunning): a streamed zone keeps playing an in-device version of its design where its device can.</summary>
        public void Shutdown() { Shutdown(StopMode.KeepRunning); }

        /// <summary>
        /// Stops the loop, leaves the devices as asked (KeepRunning / Dark / None / LeaveBehind), flushes the devices'
        /// writes and saves settings. Safe to call more than once (later calls are ignored). The
        /// lights come first: once nothing can hand the loop a change any more - the events and the timers that evaluate
        /// the triggers or drive the loop, each let go at once -, the loop is stopped and the devices are written; the slow
        /// clean-ups come after them - the LEDKeeper watch's WMI watcher, the signal drivers (e.g. the msi-ec driver's
        /// reader thread, joined for up to half a second, and its WMI watcher), the profile's save. They came first, while
        /// the devices kept what they showed (at the end of a Windows session the normal lighting) and took their
        /// time from the session's few seconds. The "Shutdown" line says how long after WM_ENDSESSION the loop was asked to
        /// stop.
        /// </summary>
        public void Shutdown(StopMode mode)
        {
            lock (_lock)
            {
                if (_shutdown) return;
                _shutdown = true;
            }
            // what could hand the loop a change: the events and the timers (Reevaluate and their own ticks look at _shutdown too)
            try { NetworkChange.NetworkAvailabilityChanged -= _netAvailHandler; NetworkChange.NetworkAddressChanged -= _netAddressHandler; } catch { }
            try { SignalBus.SignalEvent -= OnSignalEvent; } catch { }
            try { _awake.Dispose(); } catch { }
            try { if (_scheduler != null) _scheduler.Dispose(); } catch { }
            try { if (_saveTimer != null) _saveTimer.Dispose(); } catch { }
            try { if (_resumeTimer != null) _resumeTimer.Dispose(); } catch { }
            try { if (_dueTimer != null) _dueTimer.Dispose(); } catch { }
            try { if (_startupCapTimer != null) _startupCapTimer.Dispose(); } catch { }
            try { Timer report; lock (_lock) report = _startupReportTimer; if (report != null) report.Dispose(); } catch { }   // (ArmStartup makes none once _shutdown is set)
            try { Timer arrival; lock (_lock) { arrival = _arrivalTimer; _arrivalTimer = null; } if (arrival != null) arrival.Dispose(); } catch { }
            try { Timer screen; lock (_lock) { screen = _screenTimer; _screenTimer = null; } if (screen != null) screen.Dispose(); } catch { }
            try { Timer safety; lock (_lock) { safety = _sessionSafety; _sessionSafety = null; } if (safety != null) safety.Dispose(); } catch { }
            try { if (_screenOffTimer != null) _screenOffTimer.Dispose(); } catch { }
            try { if (_idleTimer != null) _idleTimer.Dispose(); } catch { }
            try { if (_batteryTimer != null) _batteryTimer.Dispose(); } catch { }
            try { if (_processTimer != null) _processTimer.Dispose(); } catch { }
            try { if (_clockTimer != null) _clockTimer.Dispose(); } catch { }
            try { if (_sensorTimer != null) _sensorTimer.Dispose(); } catch { }
            try { if (_networkTimer != null) _networkTimer.Dispose(); } catch { }
            try { if (_attentionTimer != null) _attentionTimer.Dispose(); } catch { }
            try { if (_shuffleTimer != null) _shuffleTimer.Dispose(); } catch { }
            try { if (_rescanTimer != null) _rescanTimer.Dispose(); } catch { }
            long session;
            lock (_lock) session = _sessionEnd != null ? _sessionEnd.ElapsedMilliseconds : -1;
            _store.Log("Shutdown (" + mode + ")" + (session >= 0 ? ", " + session + " ms after the session's end" : ""));
            var sw = System.Diagnostics.Stopwatch.StartNew();
            try { _loop.Stop(mode); } catch (Exception ex) { _store.Log("Loop stop: " + ex.Message); }
            try { if (_watch != null) _watch.Dispose(); } catch { }
            // every device writes what the loop queued - the pending state, the leave-behind state - within the budget
            // (a driver's devices may share one writer: e.g. the SteelSeries hub waits for both its controllers at the
            // first)
            bool flushed = true;
            lock (_lock) session = _sessionEnd != null ? _sessionEnd.ElapsedMilliseconds : -1;
            int budget = FlushBudgetMs(mode, session, sw.ElapsedMilliseconds);
            int floor = session < 0 ? 200 : 0;   // a device's least at a plain exit; at a session's end the session's time is the limit
            var notFlushed = new List<string>();
            foreach (ILightingDevice d in ZoneDevices())
            {
                try { if (!d.Flush(Math.Max(floor, budget - (int)sw.ElapsedMilliseconds))) { flushed = false; notFlushed.Add(NameOf(d)); } }
                catch (Exception ex) { flushed = false; notFlushed.Add(NameOf(d)); _store.Log("Shutdown: " + NameOf(d) + " could not be flushed: " + ex.Message); }
            }
            if (mode != StopMode.None) _store.Log("Shutdown: leave-behind state " + (flushed ? "written" : "NOT fully written (" + string.Join(", ", notFlushed.ToArray()) + ")") + " after " + sw.ElapsedMilliseconds + " ms");
            // the slow clean-ups, now that the devices have what they keep
            try { LedKeeperWatch lk; lock (_lock) { lk = _ledKeeper; _ledKeeper = null; } if (lk != null) lk.Dispose(); } catch { }
            try { SignalBus.Shutdown(); } catch { }   // the signal drivers' threads and watchers (e.g. the msi-ec driver's WMI watcher)
            bool dirty;
            lock (_lock) dirty = _dirty;
            try { if (dirty) SaveCurrentProfile(); } catch (Exception ex) { _store.Log("Save on exit failed: " + ex.Message); }
            ForgetDevicesNotSeen();   // counted at WM_QUERYENDSESSION already when one came: once a run
            // every device that holds something of its own - a writer thread, a port - lets go of it, once, after
            // it was flushed and before the shared objects it may write through: the loop's devices and the ones opened
            // for the developer tools. Until then no device was ever disposed, and a driver could stop a thread of its
            // own only by hanging it on a shared object.
            var disposed = new List<ILightingDevice>();
            List<ILightingDevice> devices = ZoneDevices();
            lock (_lock) devices.AddRange(_toolDevices);
            foreach (ILightingDevice d in devices)
            {
                var disposable = d as IDisposable;
                if (disposable == null || disposed.Contains(d)) continue;
                disposed.Add(d);
                try { disposable.Dispose(); }
                catch (Exception ex) { _store.Log("Shutdown: " + NameOf(d) + " could not be disposed: " + ex.Message); }
            }
            // the drivers' shared objects - e.g. the SteelSeries hub's writer thread and HID handles - once everything
            // is written
            try { if (_driverHost != null) _driverHost.DisposeShared(); } catch { }
            // only when they changed since they were last written: at the end of a Windows session
            // the window saved them at WM_QUERYENDSESSION already (MainForm) - the devices' count
            // of the session with them -, and the same file was written three times
            _store.SaveSettingsIfChanged();   // (it never throws, as SaveSettings)
            _store.Log("---- application exit ----");
        }

        /// <summary>
        /// The devices' flush budget in ms, counted from the moment the loop was asked to stop: a plain
        /// exit's (1 s with StopMode.None, else 3 s), and at a session's end no more than what is left of SessionEndMs at
        /// that moment, less what the work after the flush needs (SessionEndAfterFlushMs) - never below 0. sessionMs: the
        /// session's end so far (BeginSessionEnd; -1 = none); stoppedMs: how long ago the loop was asked to stop. Static:
        /// the loop self-test checks it.
        /// </summary>
        static int FlushBudgetMs(StopMode mode, long sessionMs, long stoppedMs)
        {
            int budget = mode == StopMode.None ? 1000 : 3000;
            if (sessionMs < 0) return budget;
            long left = SessionEndMs - SessionEndAfterFlushMs - (sessionMs - stoppedMs);
            return (int)Math.Max(0, Math.Min(budget, left));
        }

        public void Dispose() { Shutdown(StopMode.None); }

        // ------------------------------------------------------------------ autostart (HKCU Run)

        public static string ExePath
        {
            get
            {
                return Environment.ProcessPath ?? "";
            }
        }

        public static bool GetAutostart()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
                {
                    if (k == null) return false;
                    string v = k.GetValue(AutostartValueName) as string;
                    return !string.IsNullOrEmpty(v);
                }
            }
            catch { return false; }
        }

        const string StartupApprovedPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

        /// <summary>
        /// false when the user switched the app's entry off on Task Manager's "Startup apps" page (or in Settings &gt;
        /// Apps &gt; Startup). Windows keeps that switch next to the Run key: a binary value of the entry's name whose
        /// first byte is even while it is enabled (02 / 06) and odd while it is disabled (03 / 07, followed by the
        /// time). Windows itself then skips the Run entry; the app's logon task asks here (Program.Main), so the one
        /// switch really stops every autostart path. No value = never touched = enabled.
        /// </summary>
        public static bool AutostartApproved()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(StartupApprovedPath, false))
                {
                    if (k == null) return true;
                    return IsApprovedValue(k.GetValue(AutostartValueName) as byte[]);
                }
            }
            catch { return true; }
        }

        /// <summary>The meaning of a StartupApproved value (see AutostartApproved).</summary>
        static bool IsApprovedValue(byte[] value) { return value == null || value.Length == 0 || (value[0] & 1) == 0; }

        /// <summary>Clears a "disabled" switch of Task Manager for the app's Run entry: the user switched "Start with Windows" on in the app itself.</summary>
        public static void ApproveAutostart()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(StartupApprovedPath, true))
                {
                    if (k != null && k.GetValue(AutostartValueName) != null) k.DeleteValue(AutostartValueName, false);
                }
            }
            catch { }
        }

        /// <summary>Sets that switch to "disabled", as Task Manager does: 03 and the time. false: it could not be written.</summary>
        public static bool DisapproveAutostart()
        {
            try
            {
                var off = new byte[12]; off[0] = 3;
                BitConverter.GetBytes(DateTime.UtcNow.ToFileTimeUtc()).CopyTo(off, 4);
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(StartupApprovedPath)) k.SetValue(AutostartValueName, off, RegistryValueKind.Binary);
                return true;
            }
            catch { return false; }
        }

        /// <summary>Writes / removes the HKCU Run value ("&lt;installed exe&gt;" --tray) - the entry Task Manager lists under "Startup apps". Returns false when the registry refused.</summary>
        public static bool SetAutostart(bool enabled)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKeyPath))
                {
                    if (k == null) return false;
                    if (enabled) k.SetValue(AutostartValueName, "\"" + Installer.AutostartTarget + "\" --tray", RegistryValueKind.String);
                    else if (k.GetValue(AutostartValueName) != null) k.DeleteValue(AutostartValueName, false);
                }
                return true;
            }
            catch { return false; }
        }
    }
}
