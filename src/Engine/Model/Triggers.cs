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
using System.Globalization;
using RgbManagerForMsiLaptops.Core;

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>One condition of a trigger layer (Layer.Conditions): a kind from TriggerKinds plus its parameter.</summary>
    public class TriggerCondition
    {
        public string Kind { get; set; }    // TriggerKinds.*
        // by the kind (TriggerKinds.ParamOf): a program's exe name ("cs2.exe"), a time range ("22:00-07:00"), a choice (the
        // modifier keys "ctrl+shift", a performance mode's value id) or an interval's unit ("s" / "min" / "h"); "" else
        public string Text { get; set; }
        // by the kind: a number in its unit (TriggerKinds.NumberUnit: a percentage, minutes, degrees Celsius), an
        // interval's count, or a 0 / 1 flag (Screen off: also on battery)
        public double Value { get; set; }

        public TriggerCondition() { Kind = TriggerKinds.OnBattery; Text = ""; }

        public TriggerCondition(string kind, string text, double value) { Kind = kind; Text = text ?? ""; Value = value; }

        public TriggerCondition Clone() { return new TriggerCondition(Kind, Text, Value); }
    }

    /// <summary>The run policy of a trigger layer (Layer.Run): how long its layers play once it fires.</summary>
    public static class TriggerRun
    {
        /// <summary>As long as every state condition holds (an event-only trigger: once).</summary>
        public const string While = "while";
        /// <summary>
        /// One pass of the longest animation inside, as TriggerEngine.PassSeconds counts it: at most
        /// TriggerEngine.EndlessPassSeconds (30 s) - a longer pass counts that long, and an effect without a pass counts as
        /// endless and sets the pass (30 s) only when no other layer inside has one -, a pass that is the user's content
        /// (IContentPass: a timer, a message, their own frames or steps) whole.
        /// </summary>
        public const string Once = "once";
        /// <summary>Layer.RunValue passes, each started afresh.</summary>
        public const string Times = "times";
        /// <summary>Layer.RunValue seconds.</summary>
        public const string Seconds = "seconds";

        public static readonly string[] All = { While, Once, Times, Seconds };

        /// <summary>
        /// The ranges the editors offer for Layer.RunValue - and the ones a loaded profile
        /// is kept to (AppStore.NormalizeLayer), so that the engine plays what the editor shows: a hand-edited "times"
        /// of 1e12 overflowed the pass count (one pass, a negative count on the page), and a value the editor could
        /// not show stayed in the design (the editor showed its limit, the engine played the value).
        /// Times: passes of a trigger; Seconds: a trigger's seconds; Step: a sequence's seconds per step (its own
        /// RunValue, a child's StepSeconds).
        /// </summary>
        public const int MaxTimes = 1000;
        public const double MinSeconds = 0.5, MaxSeconds = 3600;
        public const double MinStepSeconds = 0.5, MaxStepSeconds = 600, DefaultStepSeconds = 10;

        public static bool IsKnown(string run) { return Array.IndexOf(All, run) >= 0; }

        /// <summary>A trigger's RunValue within what its run policy offers (NaN or nothing: 1).</summary>
        public static double ClampValue(string run, double value)
        {
            if (double.IsNaN(value) || value <= 0) value = 1;
            if (run == Times) return Math.Max(1, Math.Min(MaxTimes, value));
            if (run == Seconds) return Math.Max(MinSeconds, Math.Min(MaxSeconds, value));
            return value;   // while / once: not used
        }

        /// <summary>A sequence's seconds per step within what the editor offers (NaN or nothing: the default).</summary>
        public static double ClampStepSeconds(double value)
        {
            if (double.IsNaN(value) || value <= 0) return DefaultStepSeconds;
            return Math.Max(MinStepSeconds, Math.Min(MaxStepSeconds, value));
        }

        /// <summary>English label for the UI (translated there).</summary>
        public static string Name(string run)
        {
            switch (run)
            {
                case Once: return "Once";
                case Times: return "A number of times";
                case Seconds: return "For a number of seconds";
                default: return "While the conditions hold";
            }
        }
    }

    /// <summary>The kind of parameter a condition takes.</summary>
    public enum TriggerParam { None = 0, Number = 1, Program = 2, TimeRange = 3, Flag = 4, Choice = 5, Interval = 6 }

    /// <summary>
    /// The catalogue of trigger conditions. EVENTS happen at one instant (the app starts, the charger is pulled,
    /// the brightness is turned down): a trigger with events fires when any of them happens while every state it
    /// also asks for holds. STATES hold for a while (on battery, a program running, the screen off): a trigger
    /// with states only fires when they all start to hold, and - with the run policy "while" - stays as long as
    /// they do. Kinds are stored by name in the profile files, so they never change meaning.
    /// </summary>
    public static class TriggerKinds
    {
        // events
        public const string Startup = "startup";
        public const string Shutdown = "shutdown";
        public const string Unplugged = "unplugged";
        public const string Plugged = "plugged";
        public const string BrightnessUp = "brightnessUp";
        public const string BrightnessDown = "brightnessDown";
        public const string Unlocked = "unlocked";
        public const string ScreenOn = "screenOn";
        public const string NetworkConnected = "networkConnected";
        public const string ProgramStarted = "programStarted";
        // states
        public const string OnBattery = "onBattery";
        public const string PluggedIn = "pluggedIn";
        public const string BatteryBelow = "batteryBelow";
        public const string BatteryAbove = "batteryAbove";
        public const string ProgramRunning = "programRunning";
        public const string ProgramNotRunning = "programNotRunning";
        public const string ProgramInFront = "programInFront";
        public const string WifiOn = "wifiOn";
        public const string WifiOff = "wifiOff";
        public const string NetworkOn = "networkOn";
        public const string NetworkOff = "networkOff";
        public const string ScreenOff = "screenOff";
        public const string Locked = "locked";
        public const string Idle = "idle";
        public const string TimeBetween = "timeBetween";
        public const string CpuAbove = "cpuAbove";
        // states
        public const string MicInUse = "micInUse";
        public const string CameraInUse = "cameraInUse";
        public const string KeyHeld = "keyHeld";
        public const string GpuAbove = "gpuAbove";
        public const string CpuTempAbove = "cpuTempAbove";
        public const string GpuTempAbove = "gpuTempAbove";
        public const string FanAbove = "fanAbove";
        public const string CoolerBoost = "coolerBoost";
        public const string Scenario = "scenario";
        // two events…
        public const string BatteryFull = "batteryFull";
        public const string Every = "every";
        // …and two states
        public const string Charging = "charging";
        public const string Attention = "attention";

        /// <summary>Every kind in display order: the events first, then the states.</summary>
        public static readonly string[] All =
        {
            Startup, Shutdown, Unplugged, Plugged, BatteryFull, BrightnessUp, BrightnessDown, Unlocked, ScreenOn, NetworkConnected, ProgramStarted, Every,
            OnBattery, PluggedIn, Charging, BatteryBelow, BatteryAbove, ProgramRunning, ProgramNotRunning, ProgramInFront, Attention,
            WifiOn, WifiOff, NetworkOn, NetworkOff, ScreenOff, Locked, Idle, TimeBetween, MicInUse, CameraInUse, KeyHeld,
            CpuAbove, GpuAbove, CpuTempAbove, GpuTempAbove, FanAbove, CoolerBoost, Scenario
        };

        // ---- the conditions on a package's reading ----

        /// <summary>
        /// A condition on a reading a package brings (Readings) is named by its form and the reading's id -
        /// "above:vrmTemp", "on:usbPower", "is:gpuMode" -, so that one text says everything a saved condition is, as for the
        /// kinds above. The form says what it compares: a number at or above / at or below the condition's Value, a yes / no
        /// reading that is on / off, a choice that is the condition's Text.
        /// </summary>
        public const string AboveForm = "above:", BelowForm = "below:", OnForm = "on:", IsForm = "is:";
        const string OffForm = "off:";
        static readonly string[] ReadingForms = { AboveForm, BelowForm, OnForm, OffForm, IsForm };

        /// <summary>
        /// The reading's id of a condition on a package's reading and its form, or null for any other kind. The package need
        /// not be here: a profile of another laptop keeps such a condition (it never holds where no driver gives the
        /// reading), and the trigger editor shows it so that it can be switched off.
        /// </summary>
        public static string ReadingOf(string kind, out string form)
        {
            form = null;
            if (kind == null) return null;
            foreach (string f in ReadingForms)
                if (kind.StartsWith(f, StringComparison.Ordinal))
                {
                    string id = kind.Substring(f.Length);
                    if (!PackageValidator.IsReadingId(id)) return null;
                    form = f;
                    return id;
                }
            return null;
        }

        static string ReadingOf(string kind) { string form; return ReadingOf(kind, out form); }

        /// <summary>The kinds the trigger editor has a row for: the ones above, then those of every reading the packages in use bring - which of them this laptop can read is Capabilities.OfCondition's answer.</summary>
        public static string[] Offered()
        {
            var kinds = new List<string>(All);
            foreach (Reading r in Readings.All)
                switch (r.Kind)
                {
                    case ReadingKind.Number: kinds.Add(AboveForm + r.Id); kinds.Add(BelowForm + r.Id); break;
                    case ReadingKind.YesNo: kinds.Add(OnForm + r.Id); kinds.Add(OffForm + r.Id); break;
                    default: kinds.Add(IsForm + r.Id); break;
                }
            return kinds.ToArray();
        }

        /// <summary>
        /// The text of a condition on a package's reading: "{0}" stands for the reading's name, "{1}" for the number or the
        /// value. row = the trigger editor's row, whose box stands after the text.
        /// </summary>
        public static string ReadingPattern(string form, bool row)
        {
            switch (form)
            {
                case AboveForm: return row ? "{0} at or above" : "{0} at or above {1}";
                case BelowForm: return row ? "{0} at or below" : "{0} at or below {1}";
                case OnForm: return "{0} on";
                case OffForm: return "{0} off";
                default: return row ? "{0} is" : "{0} is {1}";
            }
        }

        /// <summary>A reading's name in a language ("" = English), its id where no package here declares it.</summary>
        public static string ReadingName(string id, string language)
        {
            Reading r = Readings.Find(id);
            return r != null ? r.NameIn(language) : (id ?? "");
        }

        /// <summary>The units of an "every…" condition (TriggerCondition.Text; its Value counts them) and their English labels.</summary>
        public static readonly string[] IntervalUnits = { "s", "min", "h" };
        static readonly string[] IntervalUnitLabels = { "seconds", "minutes", "hours" };

        public static string IntervalUnitLabel(string unit)
        {
            int i = Array.IndexOf(IntervalUnits, unit);
            return IntervalUnitLabels[i >= 0 ? i : 1];
        }

        /// <summary>
        /// Seconds between two ticks of an "every…" condition: its count within NumberRange (ClampValue, as the editor
        /// shows it; 0 or nothing: the default) times its unit. Until then a literal floor of
        /// one second stood beside the range - "every 0.5 minutes" ticked every 30 s while the box showed 1.
        /// </summary>
        public static double IntervalSeconds(TriggerCondition c)
        {
            if (c == null) return 60;
            double n = ClampValue(c);
            if (!(n > 0)) n = DefaultValue(Every);
            double unit = c.Text == "s" ? 1 : c.Text == "h" ? 3600 : 60;
            return n * unit;
        }

        /// <summary>
        /// true for the conditions that can come and go many times an hour - a key held down, a timer. Each change
        /// of a trigger is a new picture: streamed it costs nothing, played from the device's memory it is a write
        /// to the controller's flash. A zone with such a trigger is therefore streamed in Auto mode
        /// (Compositor.ChangesOften), and in a zone in Hardware mode, in one whose device takes no stream
        /// - and while the display is off - the condition does not hold / tick at all (TriggerEngine.Step).
        /// </summary>
        public static bool IsFrequent(string kind) { return kind == Every || kind == KeyHeld; }

        /// <summary>The modifier keys a "key held" condition can ask for (TriggerCondition.Text), and their bits in TriggerSnapshot.Modifiers.</summary>
        public const int ModCtrl = 1, ModShift = 2, ModAlt = 4, ModWin = 8;
        static readonly string[] KeyChoices = { "ctrl", "shift", "alt", "win", "ctrl+shift", "ctrl+alt", "shift+alt" };
        static readonly string[] KeyChoiceLabels = { "Ctrl", "Shift", "Alt", "Win", "Ctrl + Shift", "Ctrl + Alt", "Shift + Alt" };

        /// <summary>The bits of a "key held" choice ("ctrl+shift" = ModCtrl | ModShift), 0 for an unknown one.</summary>
        public static int ModifierMask(string choice)
        {
            int mask = 0;
            foreach (string part in (choice ?? "").Split('+'))
                switch (part.Trim().ToLowerInvariant())
                {
                    case "ctrl": mask |= ModCtrl; break;
                    case "shift": mask |= ModShift; break;
                    case "alt": mask |= ModAlt; break;
                    case "win": mask |= ModWin; break;
                }
            return mask;
        }

        /// <summary>
        /// The signal whose values a Choice condition offers - the performance mode's (scenario) -, null for a
        /// condition whose choices are the engine's own (the modifier keys of "Key held down"). A package's
        /// choice too ("is:gpuMode").
        /// </summary>
        public static string ChoiceSignal(string kind)
        {
            if (kind == Scenario) return SignalNames.Scenario;
            string form, id = ReadingOf(kind, out form);
            return form == IsForm ? id : null;
        }

        /// <summary>
        /// The values a Choice condition can take (TriggerCondition.Text), in display order. A signal's condition offers
        /// the values the signal's driver declares (until then MSI Center's four scenarios, whatever the
        /// laptop) - none where no driver gives the signal. A saved condition keeps its value as text ("extreme"), so it
        /// means the same as long as the driver keeps the id.
        /// </summary>
        public static string[] Choices(string kind)
        {
            if (kind == KeyHeld) return KeyChoices;
            string signal = ChoiceSignal(kind);
            if (signal != null) return SignalValue.Ids(SignalBus.ValuesOf(signal)) ?? new string[0];
            return new string[0];
        }

        /// <summary>
        /// English label of a choice (the UI translates it). A signal's value: the English name its driver's package gives
        /// it (the UI shows the package's translation, SignalValue.NameIn), its id when no driver here knows it.
        /// </summary>
        public static string ChoiceLabel(string kind, string value)
        {
            if (kind == KeyHeld) { int i = Array.IndexOf(KeyChoices, value); return i >= 0 ? KeyChoiceLabels[i] : (value ?? ""); }
            string signal = ChoiceSignal(kind);
            if (signal != null)
            {
                SignalValue v = SignalValue.Find(SignalBus.ValuesOf(signal), value);
                return v != null ? v.Name : (value ?? "");
            }
            return value ?? "";
        }

        /// <summary>
        /// The signals a condition reads (any of them is enough), null = none.
        /// Whether one can be read here, and with which rights, is its driver's answer (Access): Capabilities.OfCondition
        /// tells whether the condition can hold on this machine, and why not.
        /// </summary>
        public static string[] Signals(string kind)
        {
            switch (kind)
            {
                case CpuTempAbove: return new[] { SignalNames.CpuTemp };
                case GpuTempAbove: return new[] { SignalNames.GpuTemp };
                case FanAbove: return new[] { SignalNames.CpuFan, SignalNames.GpuFan };
                case CoolerBoost: return new[] { SignalNames.CoolerBoost };
                case Scenario: return new[] { SignalNames.Scenario };
                case CpuAbove: return new[] { SignalNames.CpuLoad };
                case GpuAbove: return new[] { SignalNames.GpuLoad };
                case MicInUse: return new[] { SignalNames.MicInUse };
                case CameraInUse: return new[] { SignalNames.CameraInUse };
                case OnBattery: case PluggedIn: case Unplugged: case Plugged: return new[] { SignalNames.OnAc };
                case BatteryBelow: case BatteryAbove: case BatteryFull: return new[] { SignalNames.Battery };
                case Charging: return new[] { SignalNames.Charging };
                default: string reading = ReadingOf(kind); return reading != null ? new[] { reading } : null;
            }
        }

        /// <summary>A kind the engine has, or a condition on a package's reading - also of a package that is not here (ReadingOf).</summary>
        public static bool IsKnown(string kind) { return kind != null && (Array.IndexOf(All, kind) >= 0 || ReadingOf(kind) != null); }

        public static bool IsEvent(string kind)
        {
            switch (kind)
            {
                case Startup: case Shutdown: case Unplugged: case Plugged: case BrightnessUp: case BrightnessDown:
                case Unlocked: case ScreenOn: case NetworkConnected: case ProgramStarted: case BatteryFull: case Every:
                    return true;
                default: return false;
            }
        }

        public static TriggerParam ParamOf(string kind)
        {
            switch (kind)
            {
                case BatteryBelow: case BatteryAbove: case Idle: case CpuAbove: case GpuAbove: case CpuTempAbove: case GpuTempAbove: case FanAbove: return TriggerParam.Number;
                case KeyHeld: case Scenario: return TriggerParam.Choice;
                case ProgramRunning: case ProgramNotRunning: case ProgramInFront: case ProgramStarted: case Attention: return TriggerParam.Program;
                case Every: return TriggerParam.Interval;
                case TimeBetween: return TriggerParam.TimeRange;
                case ScreenOff: return TriggerParam.Flag;   // 1 = also on battery (the laptop is kept awake on battery too)
                default:
                    string form;
                    ReadingOf(kind, out form);
                    return form == AboveForm || form == BelowForm ? TriggerParam.Number : form == IsForm ? TriggerParam.Choice : TriggerParam.None;
            }
        }

        /// <summary>Default parameter of a kind (a sensible threshold; "" for programs; 22:00-07:00 for the time range).</summary>
        public static double DefaultValue(string kind)
        {
            switch (kind)
            {
                case BatteryBelow: return 20;
                case BatteryAbove: return 80;
                case Idle: return 10;
                case CpuAbove: return 80;
                case GpuAbove: return 80;
                case CpuTempAbove: return 88;
                case GpuTempAbove: return 80;
                case FanAbove: return 70;
                case Every: return 10;
                default:
                    // a package's number: four fifths up its range for "at or above", a fifth for "at or below"
                    string form;
                    Reading r = Readings.Find(ReadingOf(kind, out form));
                    if (r == null || r.Kind != ReadingKind.Number) return 0;
                    return r.Clamp(Math.Round((r.Min + (r.Max - r.Min) * (form == BelowForm ? 0.2 : 0.8)) / r.Step) * r.Step);
            }
        }

        public static string DefaultText(string kind)
        {
            if (kind == TimeBetween) return "22:00-07:00";
            if (kind == KeyHeld) return "ctrl";
            // the first value the signal's driver declares ("extreme" on MSI laptops, as it was), "" without one;
            // a saved condition without a value means this one too (TriggerEngine.StateHolds)
            if (ChoiceSignal(kind) != null) { string[] ids = Choices(kind); return ids.Length > 0 ? ids[0] : ""; }
            if (kind == Every) return "min";
            return "";
        }

        /// <summary>Allowed range of the numeric parameter (min, max, step, decimals).</summary>
        public static void NumberRange(string kind, out double min, out double max, out double step, out int decimals)
        {
            switch (kind)
            {
                case Idle: min = 1; max = 720; step = 1; decimals = 0; break;
                case CpuAbove: case GpuAbove: case FanAbove: min = 5; max = 100; step = 5; decimals = 0; break;
                case CpuTempAbove: case GpuTempAbove: min = 40; max = 105; step = 1; decimals = 0; break;
                case Every: min = 1; max = 999; step = 1; decimals = 0; break;
                default:
                    string id = ReadingOf(kind);
                    if (id == null) { min = 1; max = 100; step = 5; decimals = 0; break; }   // battery percentages
                    // a package's reading: its own range; one no package here declares keeps whatever was saved (ClampValue)
                    Reading r = Readings.Find(id);
                    if (r != null && r.Kind == ReadingKind.Number) { min = r.Min; max = r.Max; step = r.Step; decimals = r.Decimals; }
                    else { min = -1e6; max = 1e6; step = 1; decimals = 3; }
                    break;
            }
        }

        /// <summary>
        /// A condition's Value as the editor shows it - within NumberRange, rounded as its box
        /// rounds - for the kinds with a number (a loaded profile is kept to it: the engine plays what the editor shows;
        /// "every 1e308 hours" never ticked while the box showed 999). An interval's 0 stays: it means the default.
        /// </summary>
        public static double ClampValue(TriggerCondition c)
        {
            if (c == null) return 0;
            TriggerParam pk = ParamOf(c.Kind);
            if (pk != TriggerParam.Number && pk != TriggerParam.Interval) return c.Value;
            if (pk == TriggerParam.Interval && !(c.Value > 0)) return c.Value;
            double min, max, step; int decimals;
            NumberRange(c.Kind, out min, out max, out step, out decimals);
            double v = double.IsNaN(c.Value) ? DefaultValue(c.Kind) : c.Value;
            return Math.Round(Math.Max(min, Math.Min(max, v)), decimals);
        }

        /// <summary>The unit of a kind's number (TriggerParam.Number): an id of ValueUnits - minutes, degrees Celsius, else a percentage.</summary>
        public static string NumberUnit(string kind)
        {
            string id = ReadingOf(kind);
            if (id != null) { Reading r = Readings.Find(id); return r != null ? r.Unit : ""; }   // a package's unit: "rpm"
            return kind == Idle ? "min" : (kind == CpuTempAbove || kind == GpuTempAbove ? "°C" : "%");
        }

        /// <summary>
        /// English label (the UI translates it). Not for a kind with a number (TriggerParam.Number): its
        /// words always come with their number - the summary's phrase (SummaryPattern: "Battery at or below {0}") and the
        /// trigger editor's row (TriggerEditor.RowLabel: "Battery at or below" before the box) -, and such a kind gets its
        /// id here. Their bare names ("Battery below", "CPU load above" ...) were measured unused - the UI shots in both
        /// languages and the self-tests' running app asked for none, only the self-tests themselves - and their "below" /
        /// "above" no longer said what StateHolds does, so they went with their pairs in the language pack.
        /// </summary>
        public static string Name(string kind)
        {
            switch (kind)
            {
                case Startup: return "App start";
                case Shutdown: return OperatingSystem.IsWindows() ? "Windows shutdown" : "Shutdown";
                case Unplugged: return "Charger unplugged";
                case Plugged: return "Charger plugged in";
                case BrightnessUp: return "Brightness raised";
                case BrightnessDown: return "Brightness lowered";
                case Unlocked: return "Session unlocked";
                case ScreenOn: return "Screen back on";
                case NetworkConnected: return "Network connected (event)";
                case ProgramStarted: return "Program started";
                case OnBattery: return "On battery";
                case PluggedIn: return "Plugged in";
                case ProgramRunning: return "Program running";
                case ProgramNotRunning: return "Program not running";
                case ProgramInFront: return "Program in front";
                case WifiOn: return "Wi-Fi connected";
                case WifiOff: return "Wi-Fi not connected";
                case NetworkOn: return "Network connected";
                case NetworkOff: return "Network disconnected";
                case ScreenOff: return "Screen off";
                case Locked: return "Session locked";
                case TimeBetween: return "Between the hours";
                case MicInUse: return "Microphone in use";
                case CameraInUse: return "Camera in use";
                case KeyHeld: return "Key held down";
                case CoolerBoost: return "Fan boost on";
                case Scenario: return "Performance mode is";
                case BatteryFull: return "Battery full";
                case Every: return "Every";
                case Charging: return "Battery charging";
                case Attention: return "App asks for attention";
                default: return kind ?? "";
            }
        }

        /// <summary>
        /// The most seconds a Windows shutdown waits for the layers of the shutdown triggers
        /// (RgbAppContext.BeginShutdownTriggers): Windows ends an app about five seconds after WM_ENDSESSION, and the rest
        /// is for writing what the devices keep until the app runs again. The condition's explanation (Description) says
        /// the number; the loop self-test holds the two together.
        /// </summary>
        public const double ShutdownMaxSeconds = 2.5;

        /// <summary>
        /// English explanation for the explain mode (the UI translates it). It says what the condition means,
        /// never where its reading comes from: the temperature, fan, fan boost and performance mode conditions ended in
        /// "Read from the laptop's embedded controller: needs administrator rights." and the battery's named MSI Center -
        /// facts of one driver. A condition its driver cannot read now is dimmed, and a click on it shows that driver's
        /// reason. They use the standard's words for the signals too (SignalNames: the fan boost, the
        /// performance mode) - "Cooler Boost" and "performance scenario" were MSI's, and the lock-key effect called the
        /// same signal "Performance mode".
        /// </summary>
        public static string Description(string kind)
        {
            switch (kind)
            {
                // every controller is waited for, the bar's too (RgbAppContext.ControllersReady),
                // for StartupCapMs at the most: the text named the keyboard alone, and the wait's cap not at all
                case Startup: return "When the app starts.";
                // the limit the app holds (ShutdownMaxSeconds); it said the layers had to be ones the
                // device plays by itself, which nothing asks - the streamed ones play as well.
                // A sign-out fires it too, as it always did (the app sees the end of the session alike); and the lights stay
                // dark once the layers are over (RenderLoop.BeginSessionEnd): the normal lighting came back for a moment
                case Shutdown: return !OperatingSystem.IsWindows() ? "On Linux this does not fire yet." : "While Windows shuts down or restarts; the layers play for 2.5 seconds at the most.";
                case Unplugged: return "When the charger is pulled out.";
                case Plugged: return "When the charger is plugged in.";
                case BrightnessUp: return "When the main brightness is turned up.";
                case BrightnessDown: return "When the main brightness is turned down.";
                case Unlocked: return !OperatingSystem.IsWindows() ? "On Linux this does not fire yet." : "When you sign back in.";
                case ScreenOn: return "When the screen comes back on.";
                case NetworkConnected: return "When a network connection comes up.";
                case ProgramStarted: return "When this program starts.";
                case OnBattery: return "While the laptop runs on battery.";
                case PluggedIn: return "While the charger is plugged in.";
                case BatteryBelow: return "While the charge is at or below this.";
                case BatteryAbove: return "While the charge is at or above this.";
                case ProgramRunning: return "While this program is running, in front or not.";
                case ProgramNotRunning: return "While this program is not running.";
                case ProgramInFront: return "While this program is in front.";
                case WifiOn: return "While Wi-Fi is connected.";
                case WifiOff: return "While Wi-Fi is not connected.";
                case NetworkOn: return "While any network is connected.";
                case NetworkOff: return "While no network is connected.";
                case ScreenOff: return "While the screen is off. The laptop then stays awake: on battery only if the switch allows it.";
                case Locked: return !OperatingSystem.IsWindows() ? "On Linux this does not fire yet." : "While Windows is locked (Win+L).";
                case Idle: return "After this many minutes without a key or the mouse.";
                case TimeBetween: return "Between these hours; past midnight works too.";
                case CpuAbove: return "While the processor load is at or above this.";
                case MicInUse: return "While a program uses the microphone.";
                case CameraInUse: return "While a program uses the camera.";
                case KeyHeld: return "While exactly these keys are held.";
                case GpuAbove: return "While the graphics chip's load is at or above this.";
                case CpuTempAbove: return "While the processor is at or above this temperature.";
                case GpuTempAbove: return "While the graphics chip is at or above this temperature.";
                case FanAbove: return "While the fastest fan is at or above this share of its full speed.";
                case CoolerBoost: return "While the fans are switched to full speed.";
                case Scenario: return "While the laptop is in this performance mode.";
                case BatteryFull: return "When the battery is full or at its charge limit.";
                case Every: return "Again and again, each time this much time has passed. Not in Hardware mode.";
                case Charging: return "While the battery is being charged.";
                case Attention: return "While a program's taskbar button flashes. Empty: any program.";
                default:
                    // a package's reading: what it measures is its name's to say
                    string form;
                    ReadingOf(kind, out form);
                    switch (form)
                    {
                        case AboveForm: return "While this reading is at or above the number.";
                        case BelowForm: return "While this reading is at or below the number.";
                        case OnForm: return "While this is on.";
                        case OffForm: return "While this is off.";
                        case IsForm: return "While this reading has the chosen value.";
                        default: return "";
                    }
            }
        }

        /// <summary>
        /// The English phrase of a condition's summary, "{0}" standing for its parameter as shown
        /// ("Battery at or below {0}" with "20%"): a whole phrase per condition, so that a language puts the parameter
        /// where its words want it (Turkish "Pil en çok {0}" with "%20"). The summary was the condition's name with the
        /// parameter after it, and Turkish read "Pil şunun altında 20 %". An interval says its unit in the phrase
        /// ("Every {0} minutes"; one of it: "Every minute"). For a kind with a parameter (the loop self-test asks each for
        /// its own phrase; one not listed here would read as its name with the parameter after it). A
        /// number's phrase says what StateHolds does - "at or below", "at or above", as the explanations and the editor's
        /// rows say it: the phrases said "below" / "above", and a battery at exactly 20% held "Battery below 20%".
        /// </summary>
        static string SummaryPattern(string kind, string intervalUnit, double value)
        {
            switch (kind)
            {
                case BatteryBelow: return "Battery at or below {0}";
                case BatteryAbove: return "Battery at or above {0}";
                case Idle: return "No input for {0}";
                case CpuAbove: return "CPU load at or above {0}";
                case GpuAbove: return "GPU load at or above {0}";
                case CpuTempAbove: return "CPU temperature at or above {0}";
                case GpuTempAbove: return "GPU temperature at or above {0}";
                case FanAbove: return "Fan speed at or above {0}";
                case ProgramStarted: return "Program started {0}";
                case ProgramRunning: return "Program running {0}";
                case ProgramNotRunning: return "Program not running {0}";
                case ProgramInFront: return "Program in front {0}";
                case Attention: return "App asks for attention {0}";
                case TimeBetween: return "Between the hours {0}";
                case KeyHeld: return "Key held down {0}";
                // the performance mode, as the condition's name says it: the phrase still
                // said scenario, MSI's word, and the summary and the name of one condition disagreed
                case Scenario: return "Performance mode is {0}";
                case Every:
                    switch (Array.IndexOf(IntervalUnits, intervalUnit))
                    {
                        case 0: return value == 1 ? "Every second" : "Every {0} seconds";
                        case 2: return value == 1 ? "Every hour" : "Every {0} hours";
                        default: return value == 1 ? "Every minute" : "Every {0} minutes";   // minutes: an unknown unit counts as one too (IntervalSeconds)
                    }
                default: return Name(kind) + " {0}";
            }
        }

        /// <summary>
        /// A one-line summary of a condition with its parameter ("Battery at or below 20%", "Program running cs2.exe") in
        /// the words the caller gives: word translates an English text of the engine's (the condition's name or its
        /// phrase, SummaryPattern, a unit's pattern), choice gives a choice's label (kind, value), numbers writes the numbers
        /// (the language's decimal mark); null for any of them = English (Name, ChoiceLabel, a dot). One
        /// summary: the home page's trigger labels spelled the same switch over the parameter kinds out again with the
        /// translations added, so the next parameter kind had to be added twice. A number is written
        /// with its unit by ValueUnits.Format - the way every value with a unit is written - and the phrase is one text.
        /// </summary>
        static string Summary(TriggerCondition c, Func<string, string> word, Func<string, string, string> choice, IFormatProvider numbers, string language)
        {
            if (c == null) return "";
            if (word == null) word = delegate(string s) { return s; };
            if (choice == null) choice = ChoiceLabel;
            if (numbers == null) numbers = CultureInfo.InvariantCulture;
            double value = c.Kind == Every && !(c.Value > 0) ? DefaultValue(c.Kind) : c.Value;   // an interval's 0 means the default
            string arg;
            switch (ParamOf(c.Kind))
            {
                case TriggerParam.Number: arg = ValueUnits.Format(value, "0.#", NumberUnit(c.Kind), numbers, word); break;
                case TriggerParam.Program:
                    if (string.IsNullOrEmpty(c.Text) && c.Kind == Attention) return word(Name(c.Kind));   // an attention trigger without a name watches every program
                    arg = string.IsNullOrEmpty(c.Text) ? "?" : c.Text;
                    break;
                case TriggerParam.Interval: arg = value.ToString("0.#", numbers); break;
                case TriggerParam.TimeRange: arg = string.IsNullOrEmpty(c.Text) ? DefaultText(c.Kind) : c.Text; break;
                case TriggerParam.Choice: arg = choice(c.Kind, string.IsNullOrEmpty(c.Text) ? DefaultText(c.Kind) : c.Text); break;
                default: arg = null; break;
            }
            // a package's reading: the form's phrase with the name its package gives it
            string form, id = ReadingOf(c.Kind, out form);
            if (id == null && arg == null) return word(Name(c.Kind));
            string pattern = id != null ? ReadingPattern(form, false) : SummaryPattern(c.Kind, c.Text, value);
            object[] args = id != null ? new object[] { ReadingName(id, language), arg } : new object[] { arg };
            try { return string.Format(word(pattern), args); }
            catch (FormatException) { return string.Format(pattern, args); }   // a pack's broken entry: the English phrase, with its value
        }

        /// <summary>
        /// The label of a trigger layer: its name, else its conditions joined with " + " ("App start +
        /// Plugged in"), else "Trigger" - in the words and numbers the caller gives (see Summary; null = English, for the
        /// logs). The app's status lines and the home page each built it themselves. language: the one a package's
        /// reading is named in ("" = English).
        /// </summary>
        public static string Label(Layer trigger, Func<string, string> word, Func<string, string, string> choice, IFormatProvider numbers, string language)
        {
            if (trigger == null) return "";
            if (!string.IsNullOrEmpty(trigger.Name)) return trigger.Name;
            var parts = new List<string>();
            if (trigger.Conditions != null) foreach (TriggerCondition c in trigger.Conditions) if (c != null) parts.Add(Summary(c, word, choice, numbers, language));
            return parts.Count == 0 ? (word != null ? word("Trigger") : "Trigger") : string.Join(" + ", parts.ToArray());
        }

        /// <summary>
        /// Parses "HH:mm-HH:mm" into minutes of the day; false when malformed. Each end is a
        /// clock time (ParseClock: "22:00", "22.00" or "22", spaces around it allowed), and the two are parted by a hyphen,
        /// an en dash or an em dash. A Turkish "22.00-07.00" or a word processor's "22:00–07:00" did not parse, and the
        /// condition then never held while its row and its summary showed the text as if it were fine. The same two times
        /// make an empty range, which never holds (StateHolds); the trigger editor says so under the box.
        /// </summary>
        public static bool ParseTimeRange(string text, out int fromMinutes, out int toMinutes)
        {
            fromMinutes = toMinutes = 0;
            if (string.IsNullOrEmpty(text)) return false;
            string[] parts = text.Split(RangeDashes);
            if (parts.Length != 2) return false;
            return ParseClock(parts[0], out fromMinutes) && ParseClock(parts[1], out toMinutes);
        }

        /// <summary>What parts the two ends of a time range: a hyphen, an en dash, an em dash.</summary>
        static readonly char[] RangeDashes = { '-', '–', '—' };
        /// <summary>What parts a clock time's hour from its minutes: a colon, or the point Turkish writes ("22.00").</summary>
        static readonly char[] ClockSeparators = { ':', '.' };

        /// <summary>
        /// One end of a time range in minutes of the day: an hour of one or two digits, alone (an hour on the dot - on
        /// purpose) or with two digits of minutes after a colon or a point; 24:00 is the end of the day.
        /// Digits only (ScheduleEntry.Digits): NumberStyles.Integer took "+7" and "-0", and a minute of one digit
        /// ("7:5" as 7:05).
        /// </summary>
        static bool ParseClock(string s, out int minutes)
        {
            minutes = 0;
            string t = (s ?? "").Trim();
            int sep = t.IndexOfAny(ClockSeparators);
            int h, m = 0;
            if (!ScheduleEntry.Digits(sep < 0 ? t : t.Substring(0, sep), 1, 2, out h)) return false;
            if (sep >= 0 && !ScheduleEntry.Digits(t.Substring(sep + 1), 2, 2, out m)) return false;
            if (h > 24 || m > 59) return false;
            if (h == 24 && m > 0) return false;   // 24:00 is the end of the day; past it there is no clock time
            minutes = h * 60 + m;
            return true;
        }

        /// <summary>
        /// The bare process name a program condition compares - and an app rule (RgbAppContext.FindRule): lower case, path
        /// and ".exe" removed. Lowered by TypedText.Fold, which takes the Turkish İ and ı to i as
        /// well: ToLowerInvariant keeps İ, and "discord.exe" typed with Caps Lock on a Turkish keyboard ("DİSCORD.EXE")
        /// never matched the running "discord" - its "running" and "in front" conditions never held, "not running" always.
        /// </summary>
        public static string BareProcess(string name)
        {
            name = (name ?? "").Trim();
            int slash = Math.Max(name.LastIndexOf('\\'), name.LastIndexOf('/'));
            if (slash >= 0) name = name.Substring(slash + 1);
            if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name.Substring(0, name.Length - 4);
            return TypedText.Fold(name);
        }
    }

    /// <summary>
    /// What the machine looks like at one evaluation of the triggers, plus the events that happened since the
    /// previous one. Filled by the app (RgbAppContext), read by TriggerEngine.
    /// </summary>
    public sealed class TriggerSnapshot
    {
        public bool OnAc = true;
        public int BatteryPercent = -1;              // -1 = no battery / unknown
        public bool ScreenOff, Locked;
        public double IdleSeconds;                   // since the last keyboard / mouse input
        public string ForegroundExe;                 // exe name of the foreground window, or null
        public HashSet<string> Running;              // bare process names (TriggerKinds.BareProcess), or null = unknown
        public bool WifiUp, NetworkUp;
        public double CpuLoad;                       // 0..100
        
        public bool Charging;                        // the battery is being charged right now
        public HashSet<string> Attention;            // bare process names whose taskbar button flashes and has not been answered yet, or null
        
        public bool MicInUse, CameraInUse;
        public int Modifiers;                        // TriggerKinds.Mod* bits of the modifier keys held down right now
        public double GpuLoad = -1;                  // 0..100, -1 = unknown
        // °C / per cent of the faster fan; -1 = unknown: not read (the app reads these only while a trigger needs such
        // a reading) or no signal driver gives it now (e.g. one that needs administrator rights)
        public int CpuTemp = -1, GpuTemp = -1, Fan = -1;
        public bool CoolerBoost;
        public string Scenario = "";                 // the scenario signal's value id (its driver's SignalValue.Id, "extreme"), "" = unknown
        // the packages' readings the profile's triggers ask for, by id (Profile.LiveReadings): a number, 1 / 0 for
        // yes / no - and the value id of a choice. null or not in it = no reading: no condition on it holds, "off" neither
        public Dictionary<string, double> Readings;
        public Dictionary<string, string> Choices;
        public DateTime Now = DateTime.Now;          // wall clock, for the time range
        public bool StartupPending;                  // the start-up event fired but its clock waits for the controllers: its triggers do not end yet
        // events since the previous evaluation
        public readonly HashSet<string> Events = new HashSet<string>();
    }

    /// <summary>
    /// Decides which trigger layers are active. Every evaluation walks the trigger trees of every zone's design of a
    /// profile with one TriggerSnapshot: a trigger fires when its events (any of them) happen while its states (all
    /// of them) hold - a trigger without events fires when its states start to hold - and then runs by its run
    /// policy; a nested trigger is only looked at while its parent is active. The state per trigger (active, when
    /// it started, when its run ends, how many passes are done) lives here between evaluations, keyed by layer id.
    /// Not thread-safe: the app calls it under its own lock.
    ///
    /// Entrance / exit animations: a finite run (once / times / seconds) lets go EARLIER by the length of its
    /// own layers' exits (ExitOverlap): they then play inside the run - "for 10 seconds" with a 2 s fade-out is 8 s plus
    /// the fade, not 12 s, and a sweep fades while it ends instead of starting over to fade. What a run's layers replace
    /// plays its exit while they enter, from the same frame (the compositor): the run starts
    /// when it fires. (Until then those exits played first and the new layers waited for them, and a run got their
    /// length as a head start.) A sequence's steps follow each other at their own pace: a step's exit plays while the
    /// next step enters. None of it applies where nothing is animated - a zone in Hardware mode, a zone whose device
    /// takes no frames (ZoneStreams).
    ///
    /// Where frames are not streamed - a zone in Hardware mode, one whose device takes no stream
    /// (it only keeps programs and tables in its memory), and while the display is off - every change of what a zone
    /// shows would be a write to the device's memory: there a sequence stands on its first step, an "every…" trigger
    /// does not tick and a condition that comes and goes many times an hour does not hold (Streamed).
    /// </summary>
    public sealed class TriggerEngine
    {
        /// <summary>
        /// The most seconds one pass of a trigger's layers - or a sequence's step of "one
        /// pass" - takes, an upper limit ("üst sınır 30 saniye"): an effect whose pass is longer counts this
        /// long; an effect without a pass, or with one too quick to count, counts as endless and sets the pass only when
        /// nothing else inside has one - then the pass is this long. A longer pass is capped, not taken for
        /// endless: taken for endless, Ocean's 31.4 s beside Rainbow wave's 4 s played 4 s, where the limit plays 30 s. A
        /// pass that is the user's content (IContentPass: a timer's periods, a message, their own frames or color steps)
        /// is played whole, however long (within MaxContentPassSeconds), as is a sequence's round inside a trigger.
        /// Until then an endless effect played 5 s, and every pass counted whole up to a day - Ocean's and Waving flag's
        /// are 31.4 s, Heart monitor's up to 97 minutes with odd settings (a sweep of 9.7 s at 31 beats a minute). The
        /// editors' texts take the number from here.
        /// </summary>
        public const double EndlessPassSeconds = 30;
        const double MinActiveSeconds = 0.05;     // a run shortened by its layers' exits still lasts this long
        const double TooQuickSeconds = 0.05;      // a pass this short or shorter is too quick to count one by one (a strobe at 20 Hz)
        // the longest pass an effect may give a run or a step - a day, as for a step's own
        // length: an effect's pass follows its settings, and a hand-edited profile's "period": 1e9 kept a "once" trigger
        // on for thirty years. Only a content pass - and a sequence's round inside a trigger,
        // the user's own step list - can be longer than EndlessPassSeconds now.
        const double MaxContentPassSeconds = 86400;

        sealed class State
        {
            public bool Active;
            public bool Spent;         // a finite run ended while the states still held: no new run until they let go
            // no start time is kept: the head start that moved it later was its only reader
            public double EndsAt = -1; // clock seconds the run ends, -1 = open
            public double Cycle;       // seconds of one pass (Times / Once)
            public double Overlap;     // seconds the run ends early for its layers' exit animations (Times: the last pass)
            public double NextCycleAt = -1;
            public int CyclesDone, CyclesWanted;
            public bool Seen;          // touched by the current evaluation (the rest are dropped)
            // ---- a sequence: EndsAt is that of its current STEP ----
            public string CurrentId;   // the child that has the step (null = none yet)
            public List<string> Order; // the children's ids in this round's playing order (shuffled or as listed), null = to be made
            public bool Done;          // a sequence that plays once has played its last step: nothing more until its gate closes and opens again
            // ---- an "every…" trigger ----
            public double TickAt = -1; // the clock second its next tick is due, -1 = not armed
            public double TickEvery;   // the interval TickAt was counted with (an edited interval starts a new count)
        }

        readonly Dictionary<string, State> _states = new Dictionary<string, State>();
        readonly Func<string, IEffect> _resolve;
        HashSet<string> _active = new HashSet<string>();
        readonly List<string> _restarted = new List<string>();
        double _nextDue = -1;

        public TriggerEngine(Func<string, IEffect> resolve) { _resolve = resolve; }

        /// <summary>
        /// The effect lookup of a zone (by zone id), when the app has one per zone (RenderLoop.ResolverOf: an effect
        /// the zone cannot show is unknown there - it is not drawn, so it has no exit to play and no pass length to wait
        /// for). null, or a null answer: the lookup of the constructor. Set once, before the first Evaluate.
        /// </summary>
        public Func<string, Func<string, IEffect>> ZoneResolver;

        /// <summary>
        /// Whether the design walked under a zone id is streamed wherever it shows: the app
        /// answers from the render loop's LightCaps.Stream of every zone that shows that design - a design two zones
        /// show is walked once, under one of their ids (it gave the device of that zone alone).
        /// Where one of them plays everything from its memory, the engine treats the design like Hardware mode
        /// (Streamed). null, or a lookup that throws: every zone does - the engine alone, a tool. Set once, beside
        /// ZoneResolver.
        /// </summary>
        public Func<string, bool> ZoneStreams;

        Func<string, IEffect> ResolveIn(string zone)
        {
            Func<string, Func<string, IEffect>> of = ZoneResolver;
            Func<string, IEffect> r = null;
            if (of != null && zone != null) { try { r = of(zone); } catch { r = null; } }
            return r ?? _resolve;
        }

        /// <summary>
        /// The one rule of "only where frames are streamed": a design in a zone whose frames the
        /// render loop can stream - on and not in Hardware mode (Compositor.TransitionsApply), on devices that take a
        /// stream (ZoneStreams). Entrances and exits play only there, so a run lets go early for its exits only there, and
        /// only there do a sequence's steps move, an "every…" trigger tick and a frequent condition hold (the display
        /// being on is asked beside it). A sequence on a device without a stream stepped in Auto mode, each step a write to
        /// the device's memory.
        /// </summary>
        bool Streamed(DeviceDesign d, string zone)
        {
            if (!Compositor.TransitionsApply(d)) return false;
            Func<string, bool> streams = ZoneStreams;
            if (streams == null || zone == null) return true;
            try { return streams(zone); } catch { return true; }
        }

        /// <summary>Ids of the trigger layers active after the last Evaluate (a copy).</summary>
        public HashSet<string> Active { get { return new HashSet<string>(_active); } }

        /// <summary>Trigger layers whose layers must start from T = 0 again (a new pass of a "times" run) - filled by Evaluate.</summary>
        public IList<string> Restarted { get { return _restarted; } }

        /// <summary>Clock seconds at which the next run ends or the next pass starts, -1 when nothing is due.</summary>
        public double NextDue { get { return _nextDue; } }

        /// <summary>
        /// When the run of an active trigger lets go, on the clock of the evaluations: the moment
        /// its layers begin their exits - a finite run lets go early by them (ExitOverlap) and they play in the time that is
        /// left, so the run is over exitSeconds later -, an "N times" run's after its last pass. double.PositiveInfinity for
        /// a run that is open (a "while" run whose states hold, a start-up run whose clock waits for the controllers), -1 for
        /// a trigger that is not active. The app waits by it for the shutdown triggers at the end of a Windows session
        /// (RgbAppContext.BeginShutdownTriggers): it waited 2.5 s for every run but a "seconds" one, that one's seconds
        /// whatever its exits - and a run of one pass had let go long before, the normal lighting showing until the dark.
        /// </summary>
        public double RunEndsAt(string triggerId, out double exitSeconds)
        {
            exitSeconds = 0;
            State st;
            if (triggerId == null || !_states.TryGetValue(triggerId, out st) || !st.Active) return -1;
            exitSeconds = st.Overlap;
            if (st.EndsAt >= 0) return st.EndsAt;
            if (st.NextCycleAt >= 0)
            {
                // the pass that plays ends at NextCycleAt; the ones after it are whole but the last, which lets go early by
                // the exits (Step)
                int left = st.CyclesWanted - st.CyclesDone - 1;
                return left <= 0 ? st.NextCycleAt : st.NextCycleAt + (left - 1) * st.Cycle + Shortened(st.Cycle, st.Overlap);
            }
            return double.PositiveInfinity;
        }

        public void Reset() { _states.Clear(); _active = new HashSet<string>(); _nextDue = -1; }

        /// <summary>
        /// Re-evaluates every trigger of the profile. Returns true when the set of active triggers changed.
        /// now = seconds of a monotonic clock. A run that starts in it starts now: what it
        /// replaces plays its exit while its layers enter (an overload told the engine what the zones showed before - a
        /// profile left, nothing at all at the start - to give the new runs those exits as a head start).
        /// </summary>
        public bool Evaluate(Profile p, TriggerSnapshot snap, double now)
        {
            _restarted.Clear();
            _nextDue = -1;
            foreach (State s in _states.Values) s.Seen = false;
            var active = new HashSet<string>();
            if (p != null && snap != null)
            {
                // every zone of the profile, the standard ones first (keyboard, bar, logo) as ever
                foreach (KeyValuePair<string, DeviceDesign> z in p.OrderedZones()) Walk(z.Value, z.Key, snap, now, true, active);
            }
            var gone = new List<string>();
            foreach (KeyValuePair<string, State> kv in _states) if (!kv.Value.Seen) gone.Add(kv.Key);
            foreach (string id in gone) _states.Remove(id);
            foreach (State st in _states.Values)
            {
                if (!st.Active) continue;
                if (st.EndsAt >= 0 && (_nextDue < 0 || st.EndsAt < _nextDue)) _nextDue = st.EndsAt;
                if (st.NextCycleAt >= 0 && (_nextDue < 0 || st.NextCycleAt < _nextDue)) _nextDue = st.NextCycleAt;
            }
            // an "every…" trigger is due at its next tick whether it is active or not
            foreach (State st in _states.Values)
                if (st.TickAt >= 0 && (_nextDue < 0 || st.TickAt < _nextDue)) _nextDue = st.TickAt;
            bool changed = !active.SetEquals(_active);
            _active = active;
            return changed;
        }

        void Walk(DeviceDesign d, string zone, TriggerSnapshot snap, double now, bool parentActive, HashSet<string> active)
        {
            if (d == null || d.Layers == null) return;
            _streamed = Streamed(d, zone);
            WalkList(d.Layers, zone, snap, now, parentActive, active);
        }

        bool _streamed;   // the zone being walked has its frames streamed and plays entrance / exit animations (Streamed)

        void WalkList(List<Layer> layers, string zone, TriggerSnapshot snap, double now, bool parentActive, HashSet<string> active)
        {
            for (int i = 0; i < layers.Count; i++) if (layers[i] != null) WalkLayer(layers[i], zone, snap, now, parentActive, active);
        }

        /// <summary>One layer of the tree: a trigger is stepped and its children walked while it is active; a sequence is stepped and only the child that has the step is walked as active; an effect layer has nothing to decide.</summary>
        void WalkLayer(Layer l, string zone, TriggerSnapshot snap, double now, bool parentActive, HashSet<string> active)
        {
            if (!l.IsGroup) return;
            State st;
            if (!_states.TryGetValue(l.Id, out st)) { st = new State(); _states[l.Id] = st; }
            st.Seen = true;
            if (l.IsTrigger)
            {
                bool on = Step(l, st, zone, snap, now, parentActive && l.Enabled);
                if (on) active.Add(l.Id);
                if (l.Children != null) WalkList(l.Children, zone, snap, now, on, active);
                return;
            }
            bool runs = parentActive && l.Enabled;
            Layer cur = StepSequence(l, st, zone, snap, now, runs);
            if (runs)
            {
                active.Add(Layer.StepKey(l.Id));                       // says: the engine runs this sequence (Layer.CurrentStep)
                if (cur != null) active.Add(Layer.StepKey(cur.Id));    // …and this child has the step
            }
            if (l.Children != null)
                foreach (Layer c in l.Children)
                    if (c != null && c.IsGroup) WalkLayer(c, zone, snap, now, runs && ReferenceEquals(c, cur), active);
        }

        readonly Random _rng = new Random();
        string _avoidFirst;   // while a new round's order is made: the step that has just played (a shuffled round does not begin with it)

        /// <summary>
        /// One sequence, one evaluation: returns the child that has the step afterwards (null = none). The steps
        /// only move where frames are streamed (Streamed): in a zone in Hardware mode, in one whose device takes no
        /// stream, and while the display is off, every step would be a write to the device's
        /// memory - the sequence stands on its step there. A step lasts its seconds, and the
        /// next begins when it is over: the step that leaves plays its exit while the next one enters, so the steps
        /// follow each other at their own pace. (A step let go early by its exit while the next one waited for that exit
        /// to end; with nothing waiting, letting go early would have brought every step that much sooner - 10 s steps
        /// with a 2 s fade-out every 8 s - and the round shown, and a trigger's pass of one round, would no longer have
        /// been true.)
        /// </summary>
        Layer StepSequence(Layer l, State st, string zone, TriggerSnapshot snap, double now, bool runs)
        {
            if (!runs)
            {
                st.Active = false; st.Done = false; st.CurrentId = null; st.Order = null; st.EndsAt = -1;
                return null;
            }
            List<Layer> kids = PlayOrder(l);
            if (!st.Active) { st.Active = true; st.Done = false; st.CurrentId = null; st.Order = null; st.EndsAt = -1; }
            if (kids.Count == 0) { st.CurrentId = null; st.EndsAt = -1; return null; }
            if (st.Done) return null;
            bool timed = _streamed && !snap.ScreenOff && (kids.Count > 1 || l.PlayOnce);
            Layer cur = null;
            if (st.CurrentId != null) foreach (Layer k in kids) if (k.Id == st.CurrentId) { cur = k; break; }
            bool begin = false;
            if (cur == null) { cur = NextStep(l, st, kids, null); begin = true; }   // the start, or the step's layer is gone / switched off
            else if (timed && st.EndsAt >= 0 && now >= st.EndsAt)
            {
                Layer next = NextStep(l, st, kids, cur);
                if (next == null)
                {
                    if (l.PlayOnce) { st.Done = true; st.CurrentId = null; st.EndsAt = -1; return null; }
                    st.Order = null;   // a new round (shuffled afresh - and not beginning with the step that has just played)
                    _avoidFirst = cur.Id;
                    try { next = NextStep(l, st, kids, null); } finally { _avoidFirst = null; }
                }
                cur = next; begin = true;
            }
            if (cur == null) { st.CurrentId = null; st.EndsAt = -1; return null; }
            if (begin)
            {
                st.CurrentId = cur.Id; st.NextCycleAt = -1;
                st.EndsAt = timed ? now + StepSeconds(l, cur, ZoneFor(zone), ResolveIn(zone)) : -1;
            }
            else if (!timed) st.EndsAt = -1;
            else if (st.EndsAt < 0) st.EndsAt = now + StepSeconds(l, cur, ZoneFor(zone), ResolveIn(zone));   // the steps move again (the display is back on)
            return cur;
        }

        /// <summary>The children of a sequence that can have a step, in playing order: as the list shows them, the topmost row first (the list shows a stack top down, so that is the END of Children first); switched-off layers are left out.</summary>
        public static List<Layer> PlayOrder(Layer sequence)
        {
            var kids = new List<Layer>();
            if (sequence != null && sequence.Children != null)
                for (int i = sequence.Children.Count - 1; i >= 0; i--) { Layer c = sequence.Children[i]; if (c != null && c.Enabled) kids.Add(c); }
            return kids;
        }

        /// <summary>The step after `after` in this round's order (the first one for null); null at the end of the round. The order is made when there is none or the children changed.</summary>
        Layer NextStep(Layer l, State st, List<Layer> kids, Layer after)
        {
            bool fits = st.Order != null && st.Order.Count == kids.Count;
            if (fits) foreach (Layer k in kids) if (!st.Order.Contains(k.Id)) { fits = false; break; }
            if (!fits)
            {
                var order = new List<string>(kids.Count);
                foreach (Layer k in kids) order.Add(k.Id);
                if (l.Shuffle)
                {
                    for (int i = order.Count - 1; i > 0; i--) { int j = _rng.Next(i + 1); string t = order[i]; order[i] = order[j]; order[j] = t; }
                    if (order.Count > 1 && order[0] == _avoidFirst) { string t = order[0]; order[0] = order[1]; order[1] = t; }   // the round still holds every step once
                }
                st.Order = order;
            }
            int from = after == null ? -1 : st.Order.IndexOf(after.Id);   // -1 as well for a step no longer in the order: the round starts over
            for (int i = from + 1; i < st.Order.Count; i++)
                foreach (Layer k in kids) if (k.Id == st.Order[i]) return k;
            return null;
        }

        /// <summary>
        /// Seconds of one step of a sequence: the child's own StepSeconds when it has any, else what the sequence
        /// says - a number of seconds (Run = seconds) or one pass of the child: the pass of its animation as a trigger's
        /// pass counts it (CountedPass: at most EndlessPassSeconds - a longer one counts that long, none counts as endless
        /// and plays that long -, a content pass whole), the round of a sequence inside, the pass of a trigger inside. Also what the
        /// editor shows. A number of seconds within the editor's range (TriggerRun.ClampStepSeconds,
        /// 0.5..600): the engine had literals of its own beside it (0.2..86400, 10). A loaded profile is kept to that range
        /// (AppStore.NormalizeLayer), so a saved design plays as before.
        /// </summary>
        public static double StepSeconds(Layer sequence, Layer child, ZoneInfo zone, Func<string, IEffect> resolve)
        {
            if (child == null) return EndlessPassSeconds;
            if (child.StepSeconds > 0 && !double.IsNaN(child.StepSeconds)) return TriggerRun.ClampStepSeconds(child.StepSeconds);
            if (sequence != null && sequence.Run == TriggerRun.Seconds) return TriggerRun.ClampStepSeconds(sequence.RunValue);
            if (child.IsSequence) return RoundSeconds(child, zone, resolve);
            if (child.IsTrigger) return PassSeconds(child, zone, resolve);
            IEffect fx = null;
            try { fx = resolve != null ? resolve(child.EffectId) : null; } catch { }
            double own, s = CountedPass(fx, child, zone, out own);
            return s > 0 ? s : EndlessPassSeconds;
        }

        /// <summary>
        /// One pass of an effect layer as the engine counts it - the one rule for a trigger's
        /// "once" / "N times" (PassSeconds) and a sequence's step of "one pass" (StepSeconds): the effect's own pass
        /// (ICycleLength) when it is longer than TooQuickSeconds, EndlessPassSeconds at the most - a longer pass counts
        /// that long, the upper limit; a pass that is the user's content (IContentPass) whole, within
        /// MaxContentPassSeconds; else 0 - no pass, one too quick to count, or an infinite one (it counts as endless). own
        /// = the effect's own pass as it gives it (0 = none, and for what is not a number), for the editor to name. The two
        /// counted by rules of their own until then: 5 s for none, every pass whole up to a day. A longer pass
        /// was taken for endless at first, so it set nothing beside a shorter one: Ocean's 31.4 s beside Rainbow wave's 4 s
        /// played 4 s - capped it plays 30 s, as an upper limit does.
        /// </summary>
        static double CountedPass(IEffect fx, Layer layer, ZoneInfo zone, out double own)
        {
            own = 0;
            var cl = fx as ICycleLength;
            if (cl == null || layer == null) return 0;
            double v = 0;
            try { v = cl.CycleSeconds(new EffectParams(EffectParams.WithDefaults(layer.Params, fx.Params)), zone); } catch { }
            own = double.IsNaN(v) || v < 0 ? 0 : v;   // (no number is no pass; an infinity stays, for the editor to name)
            if (own <= TooQuickSeconds) return 0;       // none, or too quick to count one by one
            if (fx is IContentPass) return Math.Min(MaxContentPassSeconds, own);
            if (double.IsInfinity(own)) return 0;       // a pass that never ends is no pass: it counts as endless
            return Math.Min(own, EndlessPassSeconds);   // a longer pass counts EndlessPassSeconds, the upper limit
        }

        /// <summary>Seconds of one round of a sequence: its steps one after the other (0 for an empty one).</summary>
        public static double RoundSeconds(Layer sequence, ZoneInfo zone, Func<string, IEffect> resolve)
        {
            double sum = 0;
            foreach (Layer c in PlayOrder(sequence)) sum += StepSeconds(sequence, c, zone, resolve);
            return sum;
        }

        /// <summary>true when a sequence sits anywhere inside the group.</summary>
        static bool HasSequence(Layer group)
        {
            if (group == null || group.Children == null) return false;
            foreach (Layer c in group.Children) if (c != null && (c.IsSequence || (c.IsGroup && HasSequence(c)))) return true;
            return false;
        }

        /// <summary>The sequences inside a group start from their first step at the next evaluation (a new pass of a "times" run, the start-up clock).</summary>
        void ResetSequencesUnder(Layer group)
        {
            if (group == null || group.Children == null) return;
            foreach (Layer c in group.Children)
            {
                if (c == null || !c.IsGroup) continue;
                State st;
                if (c.IsSequence && _states.TryGetValue(c.Id, out st)) { st.Active = false; st.CurrentId = null; st.Order = null; st.Done = false; st.EndsAt = -1; }
                ResetSequencesUnder(c);
            }
        }

        /// <summary>One trigger, one evaluation: returns whether it is active afterwards.</summary>
        bool Step(Layer l, State st, string zone, TriggerSnapshot snap, double now, bool parentActive)
        {
            if (!parentActive)
            {
                st.Active = false; st.Spent = false; st.EndsAt = -1; st.NextCycleAt = -1; st.TickAt = -1;
                return false;
            }
            bool hasEvents = false, eventFired = false, statesTrue = true, ticks = false;
            // what comes and goes many times an hour only counts where frames are streamed (Streamed: not in Hardware
            // mode, not on a device that takes no stream -, and the display on): played from the device's
            // memory, every change would be a write to the controller's flash (TriggerKinds.IsFrequent)
            bool streamed = _streamed && !snap.ScreenOff;
            List<TriggerCondition> conds = l.Conditions;
            if (conds != null)
                foreach (TriggerCondition c in conds)
                {
                    if (c == null || !TriggerKinds.IsKnown(c.Kind)) continue;
                    if (c.Kind == TriggerKinds.Every)
                    {
                        hasEvents = true; ticks = true;
                        double every = TriggerKinds.IntervalSeconds(c);
                        if (!streamed) st.TickAt = -1;
                        else if (st.TickAt < 0 || st.TickEvery != every) { st.TickAt = now + every; st.TickEvery = every; }
                        else if (now >= st.TickAt)
                        {
                            eventFired = true;
                            st.TickAt += every;
                            if (st.TickAt <= now) st.TickAt = now + every;   // the clock stood still for a while (sleep): no burst of missed ticks
                        }
                    }
                    else if (TriggerKinds.IsEvent(c.Kind)) { hasEvents = true; if (snap.Events.Contains(c.Kind) && EventMatches(c, snap)) eventFired = true; }
                    else if (TriggerKinds.IsFrequent(c.Kind) && !streamed) statesTrue = false;
                    else if (!StateHolds(c, snap, st.Active)) statesTrue = false;
                }
            if (!ticks) st.TickAt = -1;
            if (st.Active)
            {
                if (!statesTrue) { st.Active = false; st.Spent = false; st.EndsAt = -1; st.NextCycleAt = -1; }
                else if (snap.StartupPending && HasEvent(l, TriggerKinds.Startup)) { /* the clock has not started: nothing ends */ }
                else if (st.EndsAt >= 0 && now >= st.EndsAt)
                {
                    // a finite run is over: the states may still hold, so the trigger waits until they let go
                    st.Active = false; st.Spent = !hasEvents; st.EndsAt = -1; st.NextCycleAt = -1;
                }
                else if (st.NextCycleAt >= 0 && now >= st.NextCycleAt)
                {
                    st.CyclesDone++;
                    if (st.CyclesDone >= st.CyclesWanted) { st.Active = false; st.Spent = !hasEvents; st.EndsAt = -1; st.NextCycleAt = -1; }
                    else
                    {
                        // the last pass lets go early by the layers' exits (they play inside it)
                        double pass = st.CyclesDone + 1 >= st.CyclesWanted ? Shortened(st.Cycle, st.Overlap) : st.Cycle;
                        st.NextCycleAt += pass;
                        // the clock stood still for a while (sleep, a busy machine): one pass on
                        // from now - the passes it fell behind were counted one per evaluation, the due timer's 20 ms
                        // apart, each restarting the layers (up to 1000 restarts of the first frame), as "every" had it
                        if (st.NextCycleAt <= now) st.NextCycleAt = now + pass;
                        _restarted.Add(l.Id);
                        ResetSequencesUnder(l);   // a new pass: the sequences inside begin with their first step again (they are walked right after this)
                    }
                }
            }
            if (!st.Active)
            {
                if (!statesTrue) st.Spent = false;
                bool fire = hasEvents ? (eventFired && statesTrue) : (statesTrue && !st.Spent);
                if (fire) Begin(l, st, zone, now, snap.StartupPending && HasEvent(l, TriggerKinds.Startup));
            }
            return st.Active;   // Evaluate works out what is due next once every run has its final times
        }

        void Begin(Layer l, State st, string zone, double now, bool holdOpen)
        {
            st.Active = true;
            st.EndsAt = -1; st.NextCycleAt = -1; st.CyclesDone = 0; st.CyclesWanted = 0; st.Overlap = 0;
            if (holdOpen) return;   // the start-up: its clock is started by RestartEvent once the controllers are there
            ApplyRun(l, st, zone, now, _streamed);
        }

        /// <summary>
        /// Sets the end of the run (or the pass schedule) from the layer's run policy, starting at now. streamed = the
        /// zone plays entrances and exits (Streamed): only then does the run let go early for its layers' exits - the
        /// ones the zone can show (ExitOverlap with its lookup). On a device that takes no stream
        /// no exit plays: a run there let go early for exits that never showed.
        /// </summary>
        void ApplyRun(Layer l, State st, string zone, double now, bool streamed)
        {
            string run = EffectiveRun(l);   // an event alone cannot "hold": "while" becomes "once" there
            st.Overlap = streamed ? ExitOverlap(l, ResolveIn(zone)) : 0;
            switch (run)
            {
                case TriggerRun.Once:
                    st.Cycle = CycleOf(l, zone);
                    st.EndsAt = now + Shortened(st.Cycle, st.Overlap);
                    break;
                case TriggerRun.Times:
                    st.Cycle = CycleOf(l, zone);
                    st.CyclesWanted = Math.Max(1, (int)Math.Round(l.RunValue));
                    st.NextCycleAt = now + (st.CyclesWanted <= 1 ? Shortened(st.Cycle, st.Overlap) : st.Cycle);
                    break;
                case TriggerRun.Seconds:
                    st.EndsAt = now + Shortened(TriggerRun.ClampValue(TriggerRun.Seconds, l.RunValue), st.Overlap);   // the editor's range
                    break;
                default:
                    st.EndsAt = -1;
                    break;
            }
        }

        /// <summary>
        /// The start-up event's clock starts now (the app calls it once the lighting controllers are reachable and
        /// written: AppContext.ArmStartup): every active trigger with the start-up event begins its run from this moment.
        /// Returns their ids (the loop restarts their layers).
        /// </summary>
        public List<string> RestartEvent(Profile p, string kind, double now)
        {
            var ids = new List<string>();
            if (p == null) return ids;
            foreach (KeyValuePair<string, DeviceDesign> z in p.OrderedZones()) RestartIn(z.Value, z.Key, kind, now, ids);
            return ids;
        }

        /// <summary>A run of this length that lets go early by its layers' exits (never shorter than MinActiveSeconds).</summary>
        static double Shortened(double run, double overlap) { return Math.Max(MinActiveSeconds, run - overlap); }

        /// <summary>
        /// Seconds the exit animations of a trigger's layers take: the longest among its enabled direct effect
        /// layers, 0 = none. A finite run ends that much earlier and the exits play in the time that is left.
        /// resolve = the zone's effect lookup (null: every layer counts): a layer the zone cannot
        /// show plays no exit there, so the run does not let go early for one - as the head start before the run, gone
        /// now, counted only what the zone draws.
        /// </summary>
        public static double ExitOverlap(Layer trigger, Func<string, IEffect> resolve)
        {
            double longest = 0;
            if (trigger != null && trigger.Children != null)
                foreach (Layer c in trigger.Children)
                {
                    if (c == null || c.IsTrigger || !c.Enabled) continue;
                    double s = 0;
                    if (c.IsSequence) s = ExitOverlap(c, resolve);   // a sequence: whichever step shows when the run ends - the longest exit inside it
                    else if (c.Exit != null && c.Exit.IsSet && Draws(c, resolve)) s = c.Exit.EffectiveSeconds;
                    if (s > longest) longest = s;
                }
            return longest;
        }

        /// <summary>The zone draws the layer: its effect is known to the lookup (none given: every layer).</summary>
        static bool Draws(Layer l, Func<string, IEffect> resolve)
        {
            if (resolve == null) return true;
            try { return l.EffectId != null && resolve(l.EffectId) != null; } catch { return false; }
        }

        void RestartIn(DeviceDesign d, string zone, string ev, double now, List<string> ids)
        {
            if (d == null) return;
            bool streamed = Streamed(d, zone);   // (the one rule, as Walk has it)
            foreach (Layer l in d.AllLayers())
            {
                if (!l.IsTrigger || !HasEvent(l, ev)) continue;
                State st;
                if (!_states.TryGetValue(l.Id, out st) || !st.Active) continue;
                ApplyRun(l, st, zone, now, streamed);
                ids.Add(l.Id);
                ResetSequencesUnder(l);
                if (HasSequence(l)) _nextDue = now;   // evaluated again at once: the sequences inside begin with their first step from this moment
                if (st.EndsAt >= 0 && (_nextDue < 0 || st.EndsAt < _nextDue)) _nextDue = st.EndsAt;
                if (st.NextCycleAt >= 0 && (_nextDue < 0 || st.NextCycleAt < _nextDue)) _nextDue = st.NextCycleAt;
            }
        }

        static bool HasEvent(Layer l, string kind)
        {
            if (l.Conditions == null) return false;
            foreach (TriggerCondition c in l.Conditions) if (c != null && c.Kind == kind) return true;
            return false;
        }

        static bool EventMatches(TriggerCondition c, TriggerSnapshot snap)
        {
            if (c.Kind != TriggerKinds.ProgramStarted) return true;
            // "program started" carries the process name with the event: any of the names that appeared
            string bare = TriggerKinds.BareProcess(c.Text);
            return bare.Length > 0 && snap.Events.Contains(TriggerKinds.ProgramStarted + ":" + bare);
        }

        /// <summary>Whether a state condition holds in the snapshot.</summary>
        public static bool StateHolds(TriggerCondition c, TriggerSnapshot s) { return StateHolds(c, s, false); }

        /// <summary>
        /// Like StateHolds(c, s); holding = the trigger is active right now: the "above" conditions of the gauges that
        /// wander (temperatures, fan speed, GPU and CPU load) then let go a little BELOW their mark, so a reading
        /// that hovers around it does not switch the lighting on and off every other second.
        /// </summary>
        public static bool StateHolds(TriggerCondition c, TriggerSnapshot s, bool holding)
        {
            switch (c.Kind)
            {
                case TriggerKinds.Charging: return s.Charging;
                case TriggerKinds.Attention:
                    {
                        if (s.Attention == null || s.Attention.Count == 0) return false;
                        string b = TriggerKinds.BareProcess(c.Text);
                        return b.Length == 0 || s.Attention.Contains(b);
                    }
                case TriggerKinds.MicInUse: return s.MicInUse;
                case TriggerKinds.CameraInUse: return s.CameraInUse;
                case TriggerKinds.KeyHeld: { int want = TriggerKinds.ModifierMask(string.IsNullOrEmpty(c.Text) ? TriggerKinds.DefaultText(c.Kind) : c.Text); return want != 0 && s.Modifiers == want; }
                case TriggerKinds.GpuAbove: return s.GpuLoad >= 0 && s.GpuLoad >= c.Value - (holding ? Slack(10, c.Value) : 0);
                case TriggerKinds.CpuTempAbove: return s.CpuTemp >= 0 && s.CpuTemp >= c.Value - (holding ? 3 : 0);
                case TriggerKinds.GpuTempAbove: return s.GpuTemp >= 0 && s.GpuTemp >= c.Value - (holding ? 3 : 0);
                case TriggerKinds.FanAbove: return s.Fan >= 0 && s.Fan >= c.Value - (holding ? Slack(5, c.Value) : 0);
                case TriggerKinds.CoolerBoost: return s.CoolerBoost;
                case TriggerKinds.Scenario: return !string.IsNullOrEmpty(s.Scenario) && s.Scenario == (string.IsNullOrEmpty(c.Text) ? TriggerKinds.DefaultText(c.Kind) : c.Text);
                case TriggerKinds.OnBattery: return !s.OnAc;
                case TriggerKinds.PluggedIn: return s.OnAc;
                case TriggerKinds.BatteryBelow: return s.BatteryPercent >= 0 && s.BatteryPercent <= c.Value;
                case TriggerKinds.BatteryAbove: return s.BatteryPercent >= 0 && s.BatteryPercent >= c.Value;
                case TriggerKinds.ProgramRunning: { string b = TriggerKinds.BareProcess(c.Text); return b.Length > 0 && s.Running != null && s.Running.Contains(b); }
                case TriggerKinds.ProgramNotRunning: { string b = TriggerKinds.BareProcess(c.Text); return b.Length > 0 && s.Running != null && !s.Running.Contains(b); }
                case TriggerKinds.ProgramInFront: { string b = TriggerKinds.BareProcess(c.Text); return b.Length > 0 && s.ForegroundExe != null && TriggerKinds.BareProcess(s.ForegroundExe) == b; }
                case TriggerKinds.WifiOn: return s.WifiUp;
                case TriggerKinds.WifiOff: return !s.WifiUp;
                case TriggerKinds.NetworkOn: return s.NetworkUp;
                case TriggerKinds.NetworkOff: return !s.NetworkUp;
                case TriggerKinds.ScreenOff: return s.ScreenOff && (s.OnAc || c.Value >= 0.5);   // on battery only when the condition allows it
                case TriggerKinds.Locked: return s.Locked;
                case TriggerKinds.Idle: return s.IdleSeconds >= TriggerKinds.ClampValue(c) * 60.0;   // the minutes as the editor shows them (a literal 0.1 floor stood beside NumberRange's 1)
                case TriggerKinds.TimeBetween:
                    {
                        // an empty text is the default range, as the summary shows it and as the key and
                        // the performance mode take theirs: it showed "22:00-07:00" and never held
                        int from, to;
                        if (!TriggerKinds.ParseTimeRange(string.IsNullOrEmpty(c.Text) ? TriggerKinds.DefaultText(c.Kind) : c.Text, out from, out to)) return false;
                        int m = s.Now.Hour * 60 + s.Now.Minute;
                        // past midnight when the end comes first; the same two times are an empty range: never
                        return from <= to ? (m >= from && m < to) : (m >= from || m < to);
                    }
                case TriggerKinds.CpuAbove: return s.CpuLoad >= c.Value - (holding ? Slack(10, c.Value) : 0);
                default: return ReadingHolds(c, s, holding);
            }
        }

        /// <summary>
        /// How far past its mark a gauge comes back before its condition lets go: its own distance, and at most half the
        /// way to the end of its range - ten points below "CPU load at or above 10%" there is no load, and it never let go.
        /// </summary>
        static double Slack(double distance, double toEnd) { return Math.Min(distance, Math.Max(0, toEnd / 2)); }

        /// <summary>Whether a condition on a package's reading holds (TriggerKinds.ReadingOf); a number lets go its reading's Margin past the mark.</summary>
        static bool ReadingHolds(TriggerCondition c, TriggerSnapshot s, bool holding)
        {
            string form, id = TriggerKinds.ReadingOf(c.Kind, out form);
            if (id == null) return false;
            if (form == TriggerKinds.IsForm)
            {
                string value;
                return s.Choices != null && s.Choices.TryGetValue(id, out value) && !string.IsNullOrEmpty(value) && value == (string.IsNullOrEmpty(c.Text) ? TriggerKinds.DefaultText(c.Kind) : c.Text);
            }
            double v;
            if (s.Readings == null || !s.Readings.TryGetValue(id, out v) || double.IsNaN(v)) return false;
            Reading r = holding ? Readings.Find(id) : null;
            switch (form)
            {
                case TriggerKinds.AboveForm: return v >= c.Value - (r != null ? Slack(r.Margin, c.Value - r.Min) : 0);
                case TriggerKinds.BelowForm: return v <= c.Value + (r != null ? Slack(r.Margin, r.Max - c.Value) : 0);
                case TriggerKinds.OnForm: return v >= 0.5;
                default: return v < 0.5;
            }
        }

        /// <summary>Seconds of one pass of the trigger's layers, in its zone (PassSeconds).</summary>
        double CycleOf(Layer trigger, string zone)
        {
            return PassSeconds(trigger, ZoneFor(zone), ResolveIn(zone));
        }

        /// <summary>
        /// The zone a design of a profile belongs to, for the lengths of its effects' passes: the app's zone with that id,
        /// else the one it is a copy of ("keyboard#2" -> keyboard), else the app's zone that shows the designs of that
        /// shape (CurrentOfShape: a bar's design on the first strip), else a stand-in of the shape - a zone of another
        /// machine, or no machine at all: only its effects' pass lengths are asked, and they hardly depend on the zone.
        /// (At first the last two were the reference machine's zones, read from its built-in packages.)
        /// </summary>
        public static ZoneInfo ZoneFor(string zoneId)
        {
            ZoneInfo z = ZoneInfo.Current(zoneId);
            if (z != null) return z;
            // the id it is a copy of through the engine's one reading of the number
            // (ZoneIds.PackageZoneId; "" for null) - this method had a copy of its own
            string id = ZoneIds.PackageZoneId(zoneId);
            if (id != (zoneId ?? "")) { z = ZoneInfo.Current(id); if (z != null) return z; }
            ZoneType shape = id == ZoneIds.Bar ? ZoneType.Strip : id == ZoneIds.Logo ? ZoneType.Point : ZoneType.Keyboard;
            return ZoneInfo.CurrentOfShape(shape) ?? StandIn(shape);
        }

        static readonly ZoneInfo[] _standIns = new ZoneInfo[4];

        /// <summary>
        /// A zone of this shape for pass lengths when the machine has none: a line of 20 LEDs, 20 units wide (about a
        /// laptop keyboard's width in keys, a short bar), or one light. Made once per shape, never drawn.
        /// </summary>
        static ZoneInfo StandIn(ZoneType shape)
        {
            int k = (int)shape;
            if (k < 0 || k >= _standIns.Length) { k = 0; shape = ZoneType.Keyboard; }
            lock (_standIns)
            {
                if (_standIns[k] == null)
                {
                    int n = shape == ZoneType.Point ? 1 : 20;
                    var leds = new LedPoint[n];
                    for (int i = 0; i < n; i++) { var p = new LedPoint(); p.Id = i; p.X = n > 1 ? (float)i / (n - 1) : 0.5f; p.Y = 0.5f; p.PY = 0.5f; leds[i] = p; }
                    _standIns[k] = new ZoneInfo("", shape, leds, n, 1, 1, null);
                }
                return _standIns[k];
            }
        }

        /// <summary>
        /// What sets the pass of a trigger's layers (PassSeconds), for the trigger editor to say it:
        /// an effect, one round of a sequence, or nothing - the engine then counts EndlessPassSeconds, also when the
        /// effects inside do have passes but all of them 0.05 s or shorter (Fast: a strobe at 20 Hz). And
        /// an effect whose pass is longer than EndlessPassSeconds sets it at that upper limit (Long: Ocean's
        /// 31.4 s counts 30 s). At first the editor had only the effect, and a sequence or a too quick pass read "none
        /// of them has a pass of its own".
        /// </summary>
        public sealed class PassOrigin
        {
            /// <summary>The effect whose pass it is - with Fast, the one with the longest of the too quick ones; else null.</summary>
            public IEffect Effect;
            /// <summary>That effect's own pass in seconds (with Fast: 0.05 or less; with Long: more than EndlessPassSeconds).</summary>
            public double EffectSeconds;
            /// <summary>The sequence one round of which it is, else null.</summary>
            public Layer Sequence;
            /// <summary>true = the passes inside are all too quick to count one by one: the engine counts EndlessPassSeconds.</summary>
            public bool Fast;
            /// <summary>true = the effect that sets the pass has a longer one than EndlessPassSeconds: it counts EndlessPassSeconds, the upper limit.</summary>
            public bool Long;
        }

        /// <summary>Seconds of one pass of a trigger's layers, as the engine counts it (see the overload that says what sets it).</summary>
        public static double PassSeconds(Layer trigger, ZoneInfo zone, Func<string, IEffect> resolve)
        {
            PassOrigin origin;
            return PassSeconds(trigger, zone, resolve, out origin);
        }

        /// <summary>
        /// Seconds of one pass of a trigger's layers, as the engine counts it: the longest counted pass among its enabled
        /// direct effect layers (CountedPass: the effect's own pass, EndlessPassSeconds at the most - the upper limit -, a
        /// content pass whole) and the rounds of its sequences (the steps as the user set them, whole within a day), else
        /// EndlessPassSeconds. origin = what sets it (never null). Also used by the trigger editor to tell the user what
        /// "once" will play - with the zone's own effect lookup (RenderLoop.ResolverOf), as the engine counts it: a layer
        /// the zone cannot show has no pass there.
        /// </summary>
        public static double PassSeconds(Layer trigger, ZoneInfo zone, Func<string, IEffect> resolve, out PassOrigin origin)
        {
            origin = new PassOrigin();
            double best = 0, quickest = 0;
            IEffect tooQuick = null;
            if (trigger != null && trigger.Children != null)
                foreach (Layer c in trigger.Children)
                {
                    if (c == null || c.IsTrigger || !c.Enabled || resolve == null) continue;
                    if (c.IsSequence)
                    {
                        // a sequence inside: one pass of it is one round of its steps - the user's own list, played whole
                        double round = Math.Min(MaxContentPassSeconds, RoundSeconds(c, zone, resolve));
                        if (round > best) { best = round; origin.Effect = null; origin.Sequence = c; origin.Long = false; }
                        continue;
                    }
                    IEffect fx = null;
                    try { fx = resolve(c.EffectId); } catch { }
                    double own, s = CountedPass(fx, c, zone, out own);
                    // (a pass capped at the upper limit is Long: the editor says the effect's own pass beside it - not a
                    // content pass kept within a day)
                    if (s > best) { best = s; origin.Effect = fx; origin.EffectSeconds = own; origin.Sequence = null; origin.Long = own > s && !(fx is IContentPass); }
                    else if (s <= 0 && own > 0 && own <= TooQuickSeconds && own > quickest) { quickest = own; tooQuick = fx; }
                }
            if (best > 0) return best;
            origin.Sequence = null;   // (an empty round of 0 s: nothing to show)
            // what the editor says of it: a pass too quick to count, else none
            if (tooQuick != null) { origin.Effect = tooQuick; origin.EffectSeconds = quickest; origin.Fast = true; }
            return EndlessPassSeconds;
        }

        /// <summary>
        /// The run policy the engine really applies to a trigger: "while" with events only becomes "once" (an event
        /// alone cannot hold), an unknown policy counts as "while".
        /// </summary>
        public static string EffectiveRun(Layer trigger)
        {
            if (trigger == null) return TriggerRun.While;
            string run = TriggerRun.IsKnown(trigger.Run) ? trigger.Run : TriggerRun.While;
            if (run != TriggerRun.While) return run;
            bool hasEvents = false, hasStates = false;
            if (trigger.Conditions != null)
                foreach (TriggerCondition c in trigger.Conditions)
                {
                    if (c == null || !TriggerKinds.IsKnown(c.Kind)) continue;
                    if (TriggerKinds.IsEvent(c.Kind)) hasEvents = true; else hasStates = true;
                }
            return hasEvents && !hasStates ? TriggerRun.Once : TriggerRun.While;
        }
    }
}
