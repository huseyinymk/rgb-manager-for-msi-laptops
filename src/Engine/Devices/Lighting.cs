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
using RgbManagerForMsiLaptops.Core;

namespace RgbManagerForMsiLaptops.Engine
{
    // The contract between the engine and the light drivers (docs/guides/light-drivers.md). The engine renders the
    // zones, decides what each zone does (streamed, played by the device, off) and when the device's memory is
    // written; a driver turns that into the packets of its controller. Nothing here knows a particular controller.

    /// <summary>The connection of a device: not there (or not opened), open, or failing.</summary>
    public enum DeviceStatus { Missing = 0, Connected = 1, Error = 2 }

    /// <summary>What a device can do. The app offers only what the devices of a laptop can do (Capabilities).</summary>
    [Flags]
    public enum LightCaps
    {
        None            = 0,
        Stream          = 1,   // volatile frames: the software effects
        PersistentTable = 2,   // static colors stay in the device's memory (also while the app is not running)
        DevicePrograms  = 4,   // in-device animations (the H effects), within the device's ProgramLimits
        Reactive        = 8,   // in-device key reaction (a key changes color when it is pressed)
        StandbyPrograms = 16,  // with the display off only a running program keeps a LED lit (e.g. the reference
                               // machine's controllers)
        RawReports      = 32   // Developers > the raw command console
    }

    /// <summary>What a driver does to the machine beyond lighting its LEDs: shown to the user (Hardware), never blocked.</summary>
    [Flags]
    public enum Disclosure
    {
        None = 0,
        WritesDeviceMemory = 1,
        WritesEc = 2,
        ChangesSystemSettings = 4
    }

    /// <summary>The timing a device asks of the engine.</summary>
    public sealed class DeviceTiming
    {
        /// <summary>The most frames a second the device takes.</summary>
        public int MaxFps = 60;
        /// <summary>How long a change of what the device's memory should hold must rest before it is written (a flash memory wears).</summary>
        public double SettleSeconds = 0.4;
        /// <summary>An unchanged frame is sent again after this many seconds (0 = never).</summary>
        public double FrameKeepAliveSeconds = 2.0;
        /// <summary>A volatile frame stays on the LEDs until the next write of the memory (a commit): when a stream ends, one last frame replaces it.</summary>
        public bool FrameStaysUntilCommit = true;
        /// <summary>
        /// The device drops a frame that is not sent again within a few seconds and then shows something of
        /// its own - many USB lighting controllers go back to their built-in effect when the host stops sending. The
        /// engine keeps sending to such a device while the app runs: a zone that is off gets black frames, and every frame
        /// goes out again after FrameKeepAliveSeconds, which must be shorter than the device's timeout (a zone that plays
        /// from the device's memory is left to it). Until then an off zone got one black frame and no more, and such a
        /// device lit up in its own effect a few seconds after the lights were switched off.
        /// </summary>
        public bool FramesTimeOut;
        /// <summary>
        /// Writing the memory interrupts a stream (the commit re-renders the memory - black under a streamed zone):
        /// while the device streams, a memory without programs is not rewritten until the stream is over.
        /// </summary>
        public bool TableWriteInterruptsStream = true;
        /// <summary>
        /// The platform switches this device's LEDs off shortly after the display goes off (e.g. the reference machine's
        /// keyboard, about 1 s after: Modern Standby), and a memory write lights them again. The engine re-sends the
        /// device's frame when the display is back, and rewrites its memory at the end of a write hold and at the wake
        /// (ForceWakeRewrite).
        /// </summary>
        public bool BlankedWithDisplay;
        /// <summary>
        /// With BlankedWithDisplay: how long after the display goes off the engine holds the memory writes
        /// of the machine's devices, so that the new states come after the platform has blanked this one - and a write
        /// then lights it again. Its driver gives the time its platform needs plus a margin (e.g. the reference machine's
        /// keyboard: 1.5 s, blanked about 1 s after the display). The app holds the writes for the longest of these
        /// among its devices, and not at all when none of them is blanked: until then every machine's writes waited
        /// the reference machine's 1.5 s (AppContext's ScreenOffWriteDelaySeconds). Unused without BlankedWithDisplay;
        /// a driver that sets that flag and not this gets the 1.5 s, the one time the engine has measured. At most 10 s:
        /// the app caps a longer time there (the screen-off lighting is never held back longer); 0, less or not a number
        /// = no hold for this device, as without BlankedWithDisplay (both were silent until then).
        /// </summary>
        public double BlankedHoldSeconds = 1.5;
        /// <summary>
        /// The most LEDs one volatile frame can carry; 0 = no limit known. For example the reference machine's
        /// bar + logo controller takes 53 (with more it lights none); its keyboard controller's frames have room for 130
        /// records, and whether it applies more than 102 of them is not measured (the SteelSeries driver's protocol
        /// notes). The engine's frames carry a zone's LEDs; the developer tools build frames of their own: the
        /// LED mapping tool darkens the LEDs around the one it lights, as many as a frame can carry.
        /// </summary>
        public int MaxFrameLeds;
    }

    /// <summary>What one LED does when the device plays by itself.</summary>
    public enum StillKind { Static = 0, Program = 1, Reactive = 2 }

    /// <summary>
    /// One LED of a still description. Every kind carries its static color (R, G, B): the color of a static LED,
    /// the resting color of a reactive key, and for a program LED the color it shows when the device has no room
    /// left for its program. Colors are final: brightness and color correction are applied.
    /// </summary>
    public struct StillLed
    {
        public StillKind Kind;
        public byte R, G, B;
        public byte PR, PG, PB;   // Reactive: the color a pressed key switches to
        public int PressMs;       // Reactive: for how long
        public int Program;       // Program: index into StillZone.Programs
    }

    /// <summary>The still picture of one zone: its LEDs in the zone's order, and the programs they refer to (in stack order).</summary>
    public sealed class StillZone
    {
        public ZoneInfo Zone;
        public StillLed[] Leds;
        /// <summary>
        /// Compiled (seam-fixed) programs in the order of the layers that made them; a driver gives them slots in this
        /// order and may use the objects as they are (set their slot): the engine builds a new description for every compile.
        /// </summary>
        public List<DeviceProgram> Programs = new List<DeviceProgram>();
    }

    /// <summary>
    /// What a device should hold in its memory (its still description): one still zone per zone of the device,
    /// in the device's order. A zone that is streamed or off is all static black: nothing in the memory fights a
    /// stream, and the LEDs of an off zone stay dark.
    /// </summary>
    public sealed class StillDescription
    {
        public List<StillZone> Zones = new List<StillZone>();
        /// <summary>The display is off: a device with StandbyPrograms keeps its colors lit with programs.</summary>
        public bool Standby;
    }

    /// <summary>
    /// A still description compiled by the device's driver into what it would write. The engine keeps these to
    /// decide whether anything changed (SameAs) and never looks inside.
    /// </summary>
    public abstract class DeviceState
    {
        /// <summary>
        /// Increases with every hand-over (the render loop sets it): a number a driver may write into its log ("committed
        /// 4 packets"). Nothing compares it - a writer keeps the newest state by replacing the one still pending,
        /// and SameAs is about the bytes, not this number. (this said the writer dropped older states
        /// by it.)
        /// </summary>
        public long Version;
        /// <summary>
        /// For a device that scales its colors (IColorScaled): the scale this state is shown with, set by the render
        /// loop before every hand-over; null = the one the device has. It takes effect together with the state - sooner, the old
        /// picture would be seen at the new scale - and is no part of SameAs: a state that need not be written still brings its scale.
        /// </summary>
        public ChannelGain? ColorScale;
        internal double Dim = 1;          // how much of the main brightness the device's scale does while this state is in its memory (RenderLoop.DimByScale)
        internal double[] Brightness;     // the brightness each zone of the device was compiled at; null = not known (an exit state)
        /// <summary>The state runs programs (something in the memory moves by itself - it can run under a stream).</summary>
        public abstract bool HasPrograms { get; }
        /// <summary>Writing this state would send the same bytes as writing the other one.</summary>
        public abstract bool SameAs(DeviceState other);
    }

    /// <summary>
    /// One volatile picture for a device: every LED of every zone of the device, in the device's order. The render loop
    /// makes one per device and hands the same object to SendFrame every frame: a driver reads it and MUST NOT change it
    /// (the fields are readonly - a driver that put a shorter color array in failed every later frame
    /// of its device, one that changed the ids sent every later frame to the wrong LEDs, without an error).
    /// (this said nothing more, and a driver could take it for the only kind) Other pictures come
    /// as other objects, and may name fewer LEDs or ids no zone of the device has: a picture by LED id
    /// (RenderLoop.SetDeviceFrame) and the black frame at its end, the LED mapping tool's and the developer tools' - a
    /// driver sets the LEDs a picture names and leaves the others as they are (the light driver guide, section 4).
    /// </summary>
    public sealed class DeviceFrame
    {
        public readonly int Count;
        public readonly int[] LedIds;   // the LED ids of the device (its zones' LED ids, zone after zone)
        public readonly byte[] Rgb;     // Count × 3; brightness and color correction applied

        public DeviceFrame(int[] ledIds)
        {
            LedIds = ledIds ?? new int[0];
            Count = LedIds.Length;
            Rgb = new byte[Count * 3];
        }
    }

    /// <summary>
    /// Devices whose memory writes belong together (e.g. the reference machine's keyboard and bar + logo controllers,
    /// which one driver family writes): states handed over in the same frame are written as one sequence - every
    /// packet first, then the commits back to back - so a change reaches all of them within a few milliseconds.
    /// </summary>
    public interface IWriteGroup
    {
        /// <summary>Writes the states of several devices of this group together (states[i] for devices[i]).</summary>
        void Queue(ILightingDevice[] devices, DeviceState[] states, bool[] forces);

        /// <summary>Writes the last state of every device of the group again, whatever the dedup says (RenderLoop.Reapply: after sleep, a rescan the user asked for, and each run of MSI's LEDKeeper the app follows).</summary>
        void ReapplyAll();
    }

    /// <summary>
    /// A controller a light driver has opened. Called by the engine: SendFrame / Compile / Queue from the
    /// render thread (CompileLeave too, for the dark state of a session's end: WriteSessionLeave), the rest from any
    /// thread - and (missing here, the guide's section 5 has them) at the app's exit Compile (a
    /// tray Exit) or CompileLeave (a shutdown, or a sign-out on Windows: a tray Exit was named
    /// with CompileLeave) and Queue from the thread that ends the app (the UI thread at both: RenderLoop.Stop), and
    /// SendFrame of a device the LED mapping tool opened itself from a thread of the tool's (the render thread never has
    /// that device). Members must not throw; the engine guards every call anyway, falls back
    /// to a default, and reports the first failure of each member of each device - the render
    /// loop's through RenderLoop.Fault into the app's log (its last one is Settings › Developers › Diagnostics' "Render error"), the
    /// app's own guards straight into the log (docs/guides/light-drivers.md, section 5, lists the fallbacks).
    /// </summary>
    public interface ILightingDevice
    {
        /// <summary>The device key (DeviceKeys: driver id, then VID:PID:interface).</summary>
        string Key { get; }
        /// <summary>A short English name for logs and Settings › Developers › Diagnostics (e.g. the reference keyboard's "KLC keyboard").</summary>
        string Name { get; }
        LightCaps Caps { get; }
        Disclosure Disclosure { get; }
        DeviceTiming Timing { get; }
        /// <summary>The limits of the device's in-device programs; null without DevicePrograms.</summary>
        ProgramLimits Limits { get; }
        /// <summary>The group the device's memory writes belong to, or null (written alone).</summary>
        IWriteGroup WriteGroup { get; }

        /// <summary>The device has been seen in this session (a controller can appear seconds after the app starts). Sticky.</summary>
        bool IsPresent { get; }
        bool IsConnected { get; }
        /// <summary>The connection as the pages show it: answering, missing, or a write failed and is being tried again. Any thread.</summary>
        DeviceStatus Status { get; }
        /// <summary>A memory write is in progress: a frame would not get through, the engine holds it back.</summary>
        bool IsBusy { get; }
        /// <summary>
        /// The moment of the device's last memory write (a commit): its programs started again from there, and a
        /// volatile frame on the LEDs was wiped. DateTime.MinValue before the first. UTC.
        /// </summary>
        DateTime LastCommit { get; }

        /// <summary>
        /// Sends a volatile frame. Render thread (a device the LED mapping tool opened: a thread of the tool's); a few
        /// milliseconds; false when the device is missing or busy. The frame may name fewer LEDs than the device has
        /// (DeviceFrame): the others stay as they are.
        /// </summary>
        bool SendFrame(DeviceFrame frame);

        /// <summary>Compiles what the device's memory should hold; null when it cannot be written.</summary>
        DeviceState Compile(StillDescription still);

        /// <summary>
        /// Compiles what the device should hold after a shutdown, or a sign-out on Windows - the exit's dark or leave-behind
        /// state (RenderLoop: StopMode.Dark / LeaveBehind), and the dark state a session's end hands over at once while the
        /// app still runs (WriteSessionLeave): like Compile, and the program slots that <paramref name="previous"/> used
        /// beyond the new state get a black program, so the firmware has no old animation to show at the next power-on.
        /// A tray Exit (StopMode.KeepRunning) hands Compile's state instead
        /// (KeepRunningStates); this said "tray exit" too, and a driver could count on its old slots being darkened there.
        /// </summary>
        DeviceState CompileLeave(StillDescription still, DeviceState previous);

        /// <summary>Hands a state to the device's writer (queued; the newest wins; an unchanged image is skipped unless forced).</summary>
        void Queue(DeviceState state, bool force);

        /// <summary>Waits until the writer is idle or the time is up.</summary>
        bool Flush(int timeoutMs);

        /// <summary>Writes the last state again, whatever the dedup says.</summary>
        void Reapply();

        /// <summary>
        /// Technical state in one line, its parts split by "; " (the connection, the last memory write, what the driver
        /// knows): the lighting report's lines - Settings › Developers › Diagnostics, the Setup page, the copied report - and the log's
        /// screen-off and wake lines.
        /// </summary>
        string Diagnostics();
    }

    /// <summary>
    /// A device whose controller multiplies every color it gets by a factor for each channel, set once: the color
    /// correction of its zones goes there instead of into every color the loop sends - finer fades, and no memory write when
    /// the user moves a slider. Of a device with several zones the controller gets the largest factor of each channel, and the
    /// loop does the rest for the zones that have less. A brightness that changes for all its zones alike goes there
    /// too while the device plays from its memory: it shows at once, and nothing is written. Any thread; all return at once.
    /// </summary>
    public interface IColorScaled
    {
        /// <summary>The controller applies the correction now. false - this one has no such scale, or refused it: the loop corrects the colors itself.</summary>
        bool ScalesColors { get; }
        /// <summary>The factors of red, green and blue, 0..1 (1 = the channel at its full brightness); one below the controller's least is raised to it.</summary>
        void SetColorScale(double r, double g, double b);
        /// <summary>The controller can take these factors as they are (it may have a least one).</summary>
        bool TakesColorScale(double r, double g, double b);
    }

    /// <summary>
    /// A device whose controller has a
    /// brightness of its own, over everything it shows - the one a laptop's light key changes. While DimsItself the main brightness
    /// is that one: the loop sets it to the brightest of the device's zones and leaves the colors whole (a zone darker than that has
    /// the rest in its colors), nothing is written to the memory for it, and a press of the light key leaves the lights where the
    /// controller has put them. The render thread asks and sets at every frame: both return at once, a level it has already is nothing new.
    /// </summary>
    public interface IDimsItself
    {
        /// <summary>The controller's brightness is the app's to set now. false: the loop dims the colors.</summary>
        bool DimsItself { get; }
        /// <summary>The least that lights its LEDs: while a zone is lit it is set to no less.</summary>
        double LeastBrightness { get; }
        /// <summary>0 (dark) to 1.</summary>
        void SetBrightness(double brightness);
        /// <summary>The brightness the controller stays at (0..1) while the one it was set to has not reached it: the loop does the rest in the colors until then. Below 0 = it has the one it was set to.</summary>
        double StaysAt { get { return -1; } }
    }

    /// <summary>What a press of a keyboard's own light key asks for (ILightKey).</summary>
    public enum LightKeyPress
    {
        Next = 0,       // one key that goes through the levels: the next darker one, and from dark the brightest again
        Darker = 1,
        Brighter = 2,
        Off = 3,
        On = 4          // the lights as they were before Off
    }

    /// <summary>
    /// A keyboard with a key for its lights - often Fn with a function key - that its controller answers by
    /// itself: it dims its own lights, under whatever the app sends, and the app's brightness and what the lights show are
    /// two things. Taken, they are one: the driver tells the app what was asked for, and the controller's own brightness is the
    /// app's to set (IDimsItself) - a level the controller has gone to by itself needs no report. Any thread; both return at once.
    /// </summary>
    public interface ILightKey
    {
        /// <summary>This keyboard has such a key, and its driver can take it.</summary>
        bool HasLightKey { get; }
        /// <summary>pressed: told each press, on any thread. null: the key is the controller's again. The driver gives it back by itself when the app ends.</summary>
        void TakeLightKey(Action<LightKeyPress> pressed);
    }

    /// <summary>
    /// A keyboard whose light key sets the brightness in the laptop itself, in whole levels, and nobody hears of the press: the
    /// driver sees the level the light has gone to, and the app's brightness follows it.
    /// </summary>
    public interface ILightLevel
    {
        /// <summary>changed: told the brightness (0..1) the key has set, on any thread. null: nobody listens. Returns at once.</summary>
        void TellLevel(Action<double> changed);
    }

    /// <summary>A device the app may have too few rights for.</summary>
    public interface INeedsRights
    {
        /// <summary>Why it does not answer without administrator rights - an English sentence of the driver's package ("reasons") -, "" when that is not why. Any thread, at once.</summary>
        string RightsReason { get; }
    }

    /// <summary>
    /// A device whose driver can look for its controller again on request - enumerate it and connect it anew
    /// (e.g. the SteelSeries drivers: their hub's rescan). The driver test bench checks that a stream goes on through it.
    /// Any thread; may block for the time a scan takes.
    /// </summary>
    public interface IRescannable
    {
        void Rescan();
    }

    /// <summary>
    /// An optional part of a light driver whose controllers are not HID interfaces a "match" list could name -
    /// a keyboard backlight the embedded controller drives, a device on a serial port or on the network: the driver finds
    /// them itself. Recognition asks it beside the match lists (DeviceManager.FindControllers), and a controller it
    /// reports is like any other from there on: a device package is chosen for it, its driver opens it, the settings
    /// remember it. Until then recognition knew HID interfaces only, and such a controller could not be driven at all.
    /// </summary>
    public interface IControllerFinder
    {
        /// <summary>
        /// The driver's controllers on this machine now. READ ONLY: nothing may be sent that changes a device or the
        /// machine - a WMI query, a registry value, the list of serial ports, not a command. Quick: it runs at the start
        /// and after every device change Windows reports, on the UI thread - keep what is slow to learn. Never asked with
        /// host.NoHardware (the UI shots, the tests). Each controller is a HidInfo the driver fills: Path = its own locator
        /// ("COM3", "wmi:…"), Vid / Pid = the controller's USB ids when it has them (else 0), Interface = its number
        /// among the driver's controllers (0, 1, …) - the same from start to start: the settings remember a controller by
        /// driver id, vid, pid and that number. None (an empty list or null) is a fine answer.
        /// </summary>
        IList<HidInfo> FindControllers(DriverHost host);
    }

    /// <summary>
    /// A device that takes raw reports from the Developers tab's console (it declares LightCaps.RawReports):
    /// the bytes as they are, report id first, for protocol work. The driver decides what it lets through and says why
    /// it refused - the SteelSeries drivers, for example, take only the commands they document (those drivers' rule, not
    /// the engine's). A length of 0 = the device takes no report of that kind. Any thread; a send may block for a few ms.
    /// </summary>
    public interface IRawReports
    {
        /// <summary>The length of a feature report, report id included (e.g. 525 on the SteelSeries controllers), or 0.</summary>
        int FeatureReportLength { get; }
        /// <summary>The length of an output report, report id included (e.g. 65 on the SteelSeries controllers), or 0.</summary>
        int OutputReportLength { get; }
        /// <summary>Sends one report (exactly the kind's length). false: refused or failed - error says why, in English.</summary>
        bool SendRaw(bool feature, byte[] report, out string error);
    }

    /// <summary>A zone and the device that drives it, as the render loop gets them.</summary>
    public sealed class LightingZone
    {
        public readonly ZoneInfo Zone;
        public readonly ILightingDevice Device;
        public LightingZone(ZoneInfo zone, ILightingDevice device) { Zone = zone; Device = device; }
    }

    /// <summary>
    /// What a light driver gets from the app when it opens a device (docs/guides/light-drivers.md): whether hardware may
    /// be touched at all (the UI shots never do), the log, the start's HID enumeration, and a place for the objects its
    /// drivers share - e.g. the SteelSeries controllers share one writer thread (the hub) and one write group, made by
    /// whichever of their drivers opens first. The app owns the host: at its exit it disposes the shared objects
    /// (DisposeShared). Any thread.
    /// </summary>
    public sealed class DriverHost
    {
        public bool NoHardware;
        public Action<string> Log;
        /// <summary>
        /// The HID interface paths of the start's enumeration; null where none was made (the UI shots, the tools). A
        /// driver that keeps its controllers' presence itself learns from it which of them are there before the first
        /// frame, the first page and the first trigger evaluation (e.g. the SteelSeries hub's NotePresence). Read only.
        /// </summary>
        public IList<string> HidPaths;
        /// <summary>
        /// The options the app keeps for its drivers, by driver id (AppSettings.DriverOptions; null = none): values
        /// someone set for a driver by hand, which only that driver understands; the app never writes one on its own,
        /// and a driver cannot hand one back. A driver reads its own with OptionsOf.
        /// </summary>
        public Dictionary<string, Dictionary<string, object>> DriverOptions;
        readonly Dictionary<string, object> _shared = new Dictionary<string, object>(StringComparer.Ordinal);
        readonly List<object> _order = new List<object>();   // the shared objects in the order they were made (DisposeShared: newest first)

        /// <summary>A host without options (the tools and tests set what they need by hand).</summary>
        public DriverHost() { }

        /// <summary>
        /// The host the app opens its light drivers' devices on: it carries the options the settings keep for
        /// the drivers (AppSettings.DriverOptions), as a copy - a driver never holds the settings' own objects. Until then
        /// the app made its host without them, and a light driver's OptionsOf found nothing although the settings had its
        /// options (only the signal drivers got theirs, through IDriverOptions).
        /// </summary>
        public DriverHost(AppSettings settings)
        {
            DriverOptions = CopyOptions(settings != null ? settings.DriverOptions : null);
        }

        /// <summary>A copy of every driver's options, each driver's dictionary copied too; null stays null.</summary>
        static Dictionary<string, Dictionary<string, object>> CopyOptions(Dictionary<string, Dictionary<string, object>> options)
        {
            if (options == null) return null;
            var copy = new Dictionary<string, Dictionary<string, object>>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, Dictionary<string, object>> e in options)
                if (e.Key != null && e.Value != null) copy[e.Key] = new Dictionary<string, object>(e.Value, StringComparer.Ordinal);
            return copy;
        }

        /// <summary>The options the app keeps for this driver (a copy; empty when there are none). Any thread.</summary>
        public IDictionary<string, object> OptionsOf(string driverId)
        {
            Dictionary<string, Dictionary<string, object>> all = DriverOptions;
            Dictionary<string, object> mine;
            if (all == null || driverId == null || !all.TryGetValue(driverId, out mine) || mine == null) return new Dictionary<string, object>(StringComparer.Ordinal);
            return new Dictionary<string, object>(mine, StringComparer.Ordinal);
        }

        /// <summary>The shared object of that name, made by make the first time it is asked for.</summary>
        public T Shared<T>(string name, Func<T> make) where T : class
        {
            lock (_shared)
            {
                object o;
                if (!_shared.TryGetValue(name, out o) || o == null) { o = make(); _shared[name] = o; if (o != null && !_order.Contains(o)) _order.Add(o); }
                return (T)o;
            }
        }

        /// <summary>
        /// Hands the drivers an object made outside them (a test's fake hub): Shared returns it from now on.
        /// An object it replaces leaves DisposeShared's list too - until then it was still disposed at the exit: the one
        /// who put it there disposes it, not the host.
        /// </summary>
        public void Put(string name, object value)
        {
            lock (_shared)
            {
                object old;
                if (_shared.TryGetValue(name, out old) && old != null && !ReferenceEquals(old, value)) _order.Remove(old);
                _shared[name] = value;
                if (value != null && !_order.Contains(value)) _order.Add(value);
            }
        }

        /// <summary>
        /// Disposes the shared objects that are IDisposable, the newest first (a write group before the hub it writes
        /// through), once. The app calls it at its exit, after the render loop has stopped and every device has been
        /// flushed (at first the app made and disposed the SteelSeries hub itself).
        /// </summary>
        public void DisposeShared()
        {
            List<object> all;
            lock (_shared) { all = new List<object>(_order); _order.Clear(); _shared.Clear(); }
            for (int i = all.Count - 1; i >= 0; i--)
            {
                var d = all[i] as IDisposable;
                if (d == null) continue;
                try { d.Dispose(); } catch (Exception ex) { Action<string> log = Log; if (log != null) { try { log("disposing " + all[i].GetType().Name + " failed: " + ex.Message); } catch { } } }
            }
        }
    }

    /// <summary>
    /// A light driver (docs/guides/light-drivers.md): the code that talks to one kind of lighting controller, compiled into the exe from its
    /// package's driver\ folder. The engine finds the drivers by reflection (DeviceManager; the Id is the one of its
    /// package). The package's "match" list says which HID interfaces are the driver's; Matches may refuse one after a
    /// closer look that only reads; Open makes the device for a controller recognition found - the device connects
    /// on its own, later, and may be absent for a while (a controller can enumerate seconds after the app starts).
    /// </summary>
    public interface ILightingDriver
    {
        /// <summary>The id of the driver's package (e.g. "steelseries-klc").</summary>
        string Id { get; }
        /// <summary>A closer, read-only look at an interface the match list accepted; true = it is ours.</summary>
        bool Matches(HidInfo hid);
        /// <summary>The device for a controller; null when the driver cannot drive it (the start's Recognition line in the log says so).</summary>
        ILightingDevice Open(FoundController controller, DriverHost host);
    }
}
