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
using System.IO;
using System.Threading;
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// What the operating system tells the running app: sleep and waking, the charger, the display
    /// and the lid, the lock screen, devices that come and go, a changed clock, the end of the session, the program in front,
    /// a program that asks for attention, the keys and the hotkeys. WindowsWatch and LinuxWatch listen, each on a thread of
    /// its own, so that the app hears all of it with and without a window ("rmfml run"), and a busy window delays
    /// nothing: until this day all of it came to the main window and waited for what the window was doing.
    /// Only what somebody asks about is listened to (Follow): the keys while an effect or a trigger reacts to them, the
    /// program in front while a rule or a trigger goes by it. Nothing about the system is changed.
    /// </summary>
    abstract class SystemWatch : IDisposable
    {
        protected readonly RgbAppContext App;
        /// <summary>The UI shots and the made-up laptop: nothing that reaches beyond this process (hotkeys, keys, hooks) beside the user's own copy of the app.</summary>
        protected readonly bool Quiet;
        readonly Timer _devices;
        readonly Action<bool> _keysWanted;
        readonly Action _profileChanged;
        readonly Action<string> _designChanged;
        readonly string _own;
        readonly Queue<Action> _work = new Queue<Action>();
        readonly AutoResetEvent _workCame = new AutoResetEvent(false);
        int _held;
        volatile bool _ended;

        /// <summary>The app's thread, before a session's end is written: what the host keeps in the settings (the window's size).</summary>
        public Action BeforeSave;

        /// <summary>The app's thread, waited for: the session ends now. The devices are written and let go when it returns.</summary>
        public Action<StopMode> SessionEnds;

        /// <summary>The app's thread: the system wants this program alone to end (an installer that replaces a file it uses).</summary>
        public Action CloseAsked;

        /// <summary>The app's thread, half a second after the last device of a row came or went.</summary>
        public Action DevicesChanged;

        protected SystemWatch(RgbAppContext app, bool quiet)
        {
            App = app; Quiet = quiet;
            try { _own = Path.GetFileName(RgbAppContext.ExePath); } catch (Exception) { _own = ""; }
            _devices = new Timer(delegate
            {
                OnApp(delegate
                {
                    // every driver that can look again does (IRescannable): a device change reached the SteelSeries hub alone
                    // until then. A change only looks, nothing is sent again
                    try { App.ScheduleRescan(false); } catch (Exception ex) { App.Store.Log("Rescan: " + ex.Message); }
                    if (DevicesChanged != null) DevicesChanged();
                });
            });
            _keysWanted = delegate { Follow(); };
            _profileChanged = Follow;
            _designChanged = delegate { Follow(); };
        }

        /// <summary>This system's, or null on one the app knows nothing of.</summary>
        public static SystemWatch Of(RgbAppContext app)
        {
            if (OperatingSystem.IsWindows()) return new WindowsWatch(app, UiTest.Enabled);
            if (OperatingSystem.IsLinux()) return new LinuxWatch(app, UiTest.Enabled);
            return null;
        }

        /// <summary>
        /// Begins to listen. The first look at the program in front is part of the app's start: the
        /// profile a rule applies for it is the one the app starts with, and that profile's start-up triggers play. The app's
        /// thread.
        /// </summary>
        public void Start()
        {
            if (!Quiet && WantsProgram) App.RunAsStart(delegate { ProgramInFrontIs(ProgramInFront()); });
            Begin();
            App.Loop.InputWantedChanged += _keysWanted;
            App.ProfileChanged += _profileChanged;
            App.DesignChanged += _designChanged;
            App.SettingsChanged += Follow;   // "rmfml rules on" changes no profile and no design: nothing began to listen, and the rules did nothing
            if (!Quiet) { ApplyHotkeys(); App.SettingsChanged += ApplyHotkeys; App.HotkeyNote = () => HotkeyNote; }   // (a command can set one)
            Follow();
        }

        /// <summary>What is listened to follows what is asked about now: after a change of the profile, a zone, the rules. Any thread.</summary>
        public void Follow()
        {
            if (_ended || Quiet) return;
            bool program = WantsProgram;
            Listen(App.Loop.InputWanted || App.NeedsKeyWatch, program, App.NeedsAttentionWatch);
            if (!program) Post(delegate { OnApp(App.ForgetProgramInFront); });   // after the listening has ended, and what it told
        }

        /// <summary>With the rules on and none made yet too: "Rule for the current app..." knows the program the user came from.</summary>
        bool WantsProgram { get { return App.Settings.AppRulesEnabled || App.NeedsForegroundWatch; } }

        protected abstract void Begin();
        protected abstract void Listen(bool keys, bool program, bool attention);

        /// <summary>The file name of the program in front, or null. Any thread.</summary>
        protected abstract string ProgramInFront();

        // ---- the watch's own thread: what is registered with the system belongs to it

        /// <summary>The thread wakes up and comes to DoWork.</summary>
        protected abstract void Wake();

        /// <summary>Runs a on the watch's thread, some time soon.</summary>
        protected void Post(Action a)
        {
            lock (_work) _work.Enqueue(a);
            _workCame.Set();
            Wake();
        }

        protected void DoWork()
        {
            while (true)
            {
                Action a;
                lock (_work) { if (_work.Count == 0) return; a = _work.Dequeue(); }
                try { a(); } catch (Exception ex) { App.Store.Log("System watch: " + ex.Message); }
            }
        }

        /// <summary>
        /// From the watch's thread: hands a to the app's and waits until it is done - the system goes on with a sleep or an
        /// end once it is answered. The work other threads hand over meanwhile is done, so that the app's thread can wait for
        /// this one at the same time. An app's thread that is gone answers never, so there is a limit.
        /// </summary>
        protected void OnAppNow(Action a)
        {
            var done = new ManualResetEvent(false);   // (not disposed: an app's thread that comes after the limit still sets it)
            Answering = true;   // (before the app's thread has it: what it does may end this watch)
            App.OnUi(delegate
            {
                try { if (!_ended) a(); }
                catch (Exception ex) { App.Store.Log("System event: " + ex.Message); }
                finally { done.Set(); }
            });
            var either = new WaitHandle[] { done, _workCame };
            var waited = System.Diagnostics.Stopwatch.StartNew();
            while (WaitHandle.WaitAny(either, 200) != 0 && waited.ElapsedMilliseconds < AnswerMs) DoWork();
            Answering = false;
        }

        const int AnswerMs = 10000;   // (Windows itself waits about five seconds for a program at a session's end)
        protected volatile bool Answering;   // the watch's thread waits for the app's

        // ---- hotkeys

        /// <summary>The hotkeys as the settings have them; what the system refused is in HotkeyNote.</summary>
        public abstract void ApplyHotkeys();

        /// <summary>Lets them go while a box of the settings records one, and takes them back.</summary>
        public abstract void HoldHotkeys(bool hold);

        /// <summary>For the settings, under the hotkeys: what could not be registered and why; "" for nothing.</summary>
        public abstract string HotkeyNote { get; }

        protected void Hotkey(HotkeyManager.Action a)
        {
            OnApp(delegate
            {
                switch (a)
                {
                    case HotkeyManager.Action.NextProfile: if (!App.AutomationBlocked) App.StepProfile(1); break;
                    case HotkeyManager.Action.PrevProfile: if (!App.AutomationBlocked) App.StepProfile(-1); break;
                    case HotkeyManager.Action.ToggleLights: App.ToggleLights(); break;
                    case HotkeyManager.Action.BrightnessUp: App.NudgeBrightness(0.1); break;
                    case HotkeyManager.Action.BrightnessDown: App.NudgeBrightness(-0.1); break;
                    case HotkeyManager.Action.ToggleAutomation: App.ToggleAutomation(); Follow(); break;
                }
            });
        }

        // ---- what both systems do with what they hear

        /// <summary>Hands a to the app's thread (a window's, or the windowless app's line), in the order of the calls; nothing once the app has ended.</summary>
        protected void OnApp(Action a)
        {
            if (_ended) return;
            App.OnUi(delegate
            {
                if (_ended) return;
                try { a(); } catch (Exception ex) { App.Store.Log("System event: " + ex.Message); }
            });
        }

        protected bool HasEnded { get { return _ended; } }

        protected void DeviceChange() { try { _devices.Change(500, Timeout.Infinite); } catch (ObjectDisposedException) { } }

        protected void ProgramInFrontIs(string exe)
        {
            // our own window: no rule applies, and the rule of the program before it stays
            if (!string.IsNullOrEmpty(exe) && !string.Equals(exe, _own, StringComparison.OrdinalIgnoreCase)) App.OnForegroundApp(exe);
        }

        protected void SessionLocked(bool locked)
        {
            ClearModifiers();   // a key let go on the lock screen is never heard here (Win+L: "Win")
            OnApp(delegate { App.OnSessionLock(locked); });
        }

        /// <summary>
        /// A key went down or up, by its HID usage code: which key, never which character. Every keyboard zone's package says
        /// where it sits (RenderLoop.KeyStroke); the "key held down" triggers get Ctrl, Shift, Alt and Win. One thread.
        /// </summary>
        protected void Key(int usage, bool down)
        {
            int held = Held(_held, usage, down);
            if (held != _held) { _held = held; App.SetModifiers(ModifierMask(held)); }
            App.Loop.KeyStroke(usage, down);
        }

        /// <summary>No listener, or the session was locked: no key stays "down" for good.</summary>
        protected void ClearModifiers() { if (_held != 0) { _held = 0; App.SetModifiers(0); } }

        /// <summary>The modifier keys held down after one key event, a bit for each of the eight (usages E0 .. E7: the left Ctrl, Shift, Alt, Win, then the right ones); another key changes nothing.</summary>
        static int Held(int held, int usage, bool down)
        {
            if (usage < 0xE0 || usage > 0xE7) return held;
            int bit = 1 << (usage - 0xE0);
            return down ? held | bit : held & ~bit;
        }

        /// <summary>The triggers' mask (TriggerKinds.Mod*) of the keys held: either Ctrl is Ctrl, and so on.</summary>
        static int ModifierMask(int held)
        {
            int either = (held | held >> 4) & 15;
            return ((either & 1) != 0 ? TriggerKinds.ModCtrl : 0) | ((either & 2) != 0 ? TriggerKinds.ModShift : 0) | ((either & 4) != 0 ? TriggerKinds.ModAlt : 0) | ((either & 8) != 0 ? TriggerKinds.ModWin : 0);
        }

        // ---- the end of the session

        /// <summary>
        /// The system asks whether the session may end: the cheap work that can be taken back, and the shutdown triggers
        /// START (they play while the other programs are asked); the end itself comes in SessionEnd, and one that is called
        /// off leaves the app alive (RgbAppContext.CancelSessionEnd). One write of the settings here, and only if they
        /// changed: the window's size and the count of the devices that never showed up go into
        /// them first, then a pending save of the profile. The app's thread.
        /// </summary>
        protected void SessionAsks(bool triggers, string why)
        {
            if (BeforeSave != null) BeforeSave();
            App.ForgetDevicesNotSeen();
            try { App.FlushPendingSave(); } catch (Exception ex) { App.Store.Log("Session: " + ex.Message); }
            App.Store.SaveSettingsIfChanged();
            if (triggers) App.BeginShutdownTriggers(why);
        }

        /// <summary>
        /// Shutdown, restart, sign-out: the shutdown triggers play out, then the controllers keep what "Lights before the app
        /// runs" asks for - dark, or the start-up lighting as in-device versions the firmware plays from power-on and on the
        /// login screen until the app is back. All of it within the session's time, which counts from here
        /// (RgbAppContext.BeginSessionEnd). The app's thread.
        /// </summary>
        protected void SessionEnd(string how)
        {
            App.BeginSessionEnd();
            if (BeforeSave != null) BeforeSave();
            var waited = System.Diagnostics.Stopwatch.StartNew();
            try { App.WaitShutdownTriggers(); } catch (Exception ex) { App.Store.Log("Shutdown triggers: " + ex.Message); }
            App.Store.Log("Session: " + how + ", waited " + waited.ElapsedMilliseconds + " ms for the shutdown triggers");
            StopMode mode = App.PrepareLeaveBehind() ? StopMode.LeaveBehind : StopMode.Dark;
            if (SessionEnds != null) SessionEnds(mode);
        }

        /// <summary>Nothing is told any more. The app's thread; comes before the app's own end.</summary>
        public virtual void Dispose()
        {
            _ended = true;
            App.Loop.InputWantedChanged -= _keysWanted;
            App.ProfileChanged -= _profileChanged;
            App.DesignChanged -= _designChanged;
            App.SettingsChanged -= Follow;
            App.SettingsChanged -= ApplyHotkeys;
            _devices.Dispose();
        }
    }
}
