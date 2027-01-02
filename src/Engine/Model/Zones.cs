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
    /// <summary>
    /// What a lighting zone is shaped like, as far as the effects care:
    /// a keyboard (keys in rows, key presses), a strip (one line of LEDs - a light bar), a matrix (a grid of
    /// rows and columns) or a point (one light - a lid logo). The shape decides the geometry an effect works in,
    /// which effects a zone offers and which entrance / exit animations make sense on it.
    /// </summary>
    public enum ZoneType { Keyboard = 0, Strip = 1, Matrix = 2, Point = 3 }

    /// <summary>
    /// The ids of the standard zones: profiles keep their designs by zone id, and a zone a profile has no
    /// design for borrows the one of the standard zone of its shape (strip → bar, point → logo, matrix → bar).
    /// </summary>
    public static class ZoneIds
    {
        public const string Keyboard = "keyboard";
        public const string Bar = "bar";
        public const string Logo = "logo";

        /// <summary>The standard zones in their fixed order (profiles list and walk them in this order).</summary>
        public static readonly string[] Standard = { Keyboard, Bar, Logo };

        /// <summary>The standard zone whose design a zone of this shape borrows when a profile has none for it.</summary>
        public static string StandardFor(ZoneType type)
        {
            switch (type)
            {
                case ZoneType.Keyboard: return Keyboard;
                case ZoneType.Point: return Logo;
                default: return Bar;
            }
        }

        /// <summary>
        /// The id a zone's device package gives it: an app zone id without the number of a
        /// second zone of one id ("keyboard#2" → "keyboard"; DeviceManager.Build numbers them, and the package rules keep
        /// "#" out of a package's own ids), any other id as it is, null as "". The one reading of that number: the
        /// package lookups of a zone (DevicePackages: its picture, color correction, front edge and segments), its check
        /// (PackageCheck), the zone a design's pass lengths are measured in (TriggerEngine.ZoneFor) and the pages' words
        /// (ZoneText) all read it here. Until then three of them had a copy of their own and DevicePackages had none - it
        /// looked "keyboard#2" up as it was and found nothing: a second keyboard lost its package's color correction, a
        /// second bar its segments and its place beside the keyboard (DeckScenes), a second logo its picture.
        /// </summary>
        public static string PackageZoneId(string zoneId)
        {
            if (zoneId == null) return "";
            int hash = zoneId.IndexOf('#');
            return hash > 0 ? zoneId.Substring(0, hash) : zoneId;
        }
    }

    /// <summary>
    /// Keys of the devices a machine has shown: the driver's id and the hardware ids, never the HID path (it
    /// changes when Windows enumerates the device again). Kept in the settings (SeenDevices, DeviceChoices).
    /// </summary>
    public static class DeviceKeys
    {
        /// <summary>"my-driver@1234:5678:0" - driver id, then VID:PID:interface in lowercase hex.</summary>
        public static string Make(string driverId, int vid, int pid, int iface)
        {
            return (driverId ?? "") + "@" + vid.ToString("x4") + ":" + pid.ToString("x4") + ":" + iface.ToString("x");
        }
    }

    /// <summary>
    /// The limits of the in-device programs on a zone: the ones of the device that drives it, with its ruler of waves bound to
    /// the zone's lights (For). The program MODEL
    /// itself - up to MaxSteps color steps in duration units of UnitSeconds, the color changing once every TickUnits
    /// units, an optional wave - is the one of DeviceProgram; a device that supports it may allow less of it. Effects
    /// get these limits when they compile or approximate a program; a zone whose device has no programs has none.
    /// </summary>
    public sealed class ProgramLimits
    {
        public readonly int MaxSteps;     // color steps per program (the model's most is DeviceProgram.MaxSteps)
        public readonly bool Wave;        // the wave block (a color wave travelling across the LEDs) is supported
        /// <summary>The key reaction's press color lasts this long at least / at most (ms; LightCaps.Reactive).</summary>
        public readonly int ReactiveMinMs, ReactiveMaxMs;
        /// <summary>
        /// How the controller measures a wave (WaveRuler), bound to the zone's lights; null where nobody knows, or
        /// where the driver gives each light its own loop: the program is shown as it is written. Two numbers stood here,
        /// "wave units" and the preview's, which a device package could give - the lights had been matched by eye, and a
        /// count of units cannot say what the controllers do.
        /// </summary>
        public readonly WaveRuler Ruler;

        /// <summary>A device that takes the model's key reaction and waves as they are, with its own steps and wave.</summary>
        public ProgramLimits(int maxSteps, bool wave)
            : this(maxSteps, wave, DeviceProgram.ReactiveMinMs, DeviceProgram.ReactiveMaxMs, null) { }

        /// <summary>
        /// A device with its own key-reaction range and measure of a wave. These were engine-wide until then: the
        /// 100..1000 ms range inside the reactive effect, the preview's wave scale a single app setting. The count of programs
        /// a device holds at once (MaxSlots) went at the same time: nothing read it - a driver keeps to its own slots when it writes.
        /// </summary>
        public ProgramLimits(int maxSteps, bool wave, int reactiveMinMs, int reactiveMaxMs, WaveRuler ruler)
        {
            MaxSteps = Math.Max(1, Math.Min(DeviceProgram.MaxSteps, maxSteps));
            Wave = wave;
            ReactiveMinMs = Math.Max(1, reactiveMinMs);
            ReactiveMaxMs = Math.Max(ReactiveMinMs, reactiveMaxMs);
            Ruler = ruler;
        }

        /// <summary>A key reaction's time within what the device takes.</summary>
        public int ClampReactiveMs(int ms) { return ms < ReactiveMinMs ? ReactiveMinMs : (ms > ReactiveMaxMs ? ReactiveMaxMs : ms); }

        /// <summary>These limits for a zone: the ruler bound to its lights. The same object where the device has none.</summary>
        public ProgramLimits For(LedPoint[] leds, double width, double height)
        {
            return Ruler == null ? this : new ProgramLimits(MaxSteps, Wave, ReactiveMinMs, ReactiveMaxMs, Ruler.For(leds, width, height));
        }

        /// <summary>
        /// The longest loop, in units, in which a wave can still cross the zone in so many seconds. With a ruler the
        /// length is a speed, so any loop will do; else as long as the old lengths reached, a 19th of the loop for the crossing.
        /// </summary>
        public int LongestLoop(double crossingSeconds)
        {
            if (Ruler != null) return DeviceProgram.MaxLoopUnits;
            return (int)Math.Min(DeviceProgram.MaxLoopUnits, Math.Floor(19.25 * crossingSeconds / DeviceProgram.TickSeconds) * DeviceProgram.TickUnits);
        }

        /// <summary>
        /// The whole program model: every step it has, its waves as they are written, its key reaction. What an in-device
        /// effect is shown with on a zone whose device gives no limits (EffectSupport.LimitsOf: the screen shows what it
        /// would play), and what the tools compile with. A driver gives its own device's limits (ILightingDevice.Limits).
        /// </summary>
        public static readonly ProgramLimits Model = new ProgramLimits(DeviceProgram.MaxSteps, true);
    }

    /// <summary>
    /// One lighting zone as the effects and the compositor see it: its identity, its shape, its LEDs (the
    /// normalised positions of LedPoint) and the size it has in its own layout units - a keyboard in key units
    /// (the reference machine's 16-inch keyboard: about 16.9 × 5.6), a strip as long as it has LEDs, a point 1 × 1.
    /// An effect asks its Type what shape it works on, never which zone it is. Immutable once made; the LED array is
    /// shared, never mutated.
    /// </summary>
    public sealed class ZoneInfo
    {
        public readonly string Id;
        public readonly ZoneType Type;
        public readonly LedPoint[] Leds;
        public readonly double Width, Height;   // the zone's own layout units
        public readonly int Rows;               // logical rows (keyboard: the key rows; matrix: the grid rows; others 1)
        /// <summary>
        /// The columns a grid effect uses by default: a matrix's grid columns (its package's "columns"), a keyboard's
        /// width in key units rounded (the reference machine's 16-inch keyboard: 17), a strip's LED count, 1 on a point.
        /// </summary>
        public readonly int Columns;
        public readonly ProgramLimits Limits;   // in-device programs of the device driving the zone, its ruler over these lights (ProgramLimits.For); null = none
        /// <summary>A keyboard zone's keys (places, scan codes, picture) from its device package; null for other zones.</summary>
        public readonly KeyboardLayout Layout;
        /// <summary>The name its device package gives it (e.g. "RGB Matrix Bar"), "" when it has none.</summary>
        public readonly string Name;
        /// <summary>The device package it comes from, null for a zone made in code (the simulator's).</summary>
        public readonly Package Package;

        public ZoneInfo(string id, ZoneType type, LedPoint[] leds, double width, double height, int rows, ProgramLimits limits)
            : this(id, type, leds, width, height, rows, 0, limits, null, null, null) { }

        /// <param name="columns">a matrix's grid columns; 0 = the default of the zone's shape (see Columns)</param>
        public ZoneInfo(string id, ZoneType type, LedPoint[] leds, double width, double height, int rows, int columns, ProgramLimits limits, KeyboardLayout layout, string name, Package package)
        {
            if (leds == null) throw new ArgumentNullException("leds");
            Id = id ?? ""; Type = type; Leds = leds;
            Width = width > 0 ? width : 1; Height = height > 0 ? height : 1;
            // rows and columns bounded for a zone made in code as for one of a package: the
            // effects make arrays of columns × rows cells (Snake's board, Stack's well). The rows at most MaxGridSide (256),
            // the columns at most MaxZoneLeds (4096) whatever the type - not the rules' whole limit of a matrix (256 × 256
            // and 4096 cells in all), which a package's zone keeps because the validator refuses more: a zone made in code
            // may reach 4096 × 256 cells (the simulator's matrix, the stand-in zones stay far below)
            Rows = rows > 0 ? Math.Min(rows, PackageValidator.MaxGridSide) : 1;
            if (columns > 0) Columns = Math.Min(columns, PackageValidator.MaxZoneLeds);
            else if (type == ZoneType.Keyboard || type == ZoneType.Matrix) Columns = Math.Max(1, (int)Math.Round(Math.Min(Width, PackageValidator.MaxZoneLeds)));
            else if (type == ZoneType.Strip) Columns = Math.Max(1, Math.Min(leds.Length, PackageValidator.MaxZoneLeds));
            else Columns = 1;
            Limits = limits != null ? limits.For(leds, Width, Height) : null;
            Layout = layout;
            Name = name ?? "";
            Package = package;
        }

        /// <summary>A zone whose LEDs spread over two dimensions (keyboard, matrix); strips and points are laid out along one line.</summary>
        public bool Is2D { get { return Type == ZoneType.Keyboard || Type == ZoneType.Matrix; } }

        /// <summary>
        /// Horizontal scale that makes a 2-D distance physically round: a zone Width / Height times as wide as it is
        /// tall multiplies the normalised x distance by this. 1 on strips and points (their LEDs lie on one line).
        /// </summary>
        public double Aspect { get { return Is2D ? Width / Height : 1.0; } }

        /// <summary>The same zone with other LEDs (a compositor keeps the array it was given).</summary>
        public ZoneInfo WithLeds(LedPoint[] leds) { return new ZoneInfo(Id, Type, leds, Width, Height, Rows, Columns, Limits, Layout, Name, Package).On(Laptop, Controller); }

        /// <summary>
        /// The same zone under another id (a second device giving the same zone id: "keyboard#2"; the id its package gives
        /// it is ZoneIds.PackageZoneId).
        /// </summary>
        public ZoneInfo Renamed(string id) { return new ZoneInfo(id, Type, Leds, Width, Height, Rows, Columns, Limits, Layout, Name, Package).On(Laptop, Controller); }

        /// <summary>
        /// The laptop recognition found this zone on (its product name) and the controller behind it ("1234:56AB"),
        /// for what a package says of some of its laptops alone (DevicePackages.DefaultGain); "" for a zone made elsewhere - a
        /// preview, a tool.
        /// </summary>
        public string Laptop { get; private set; } = "";
        public string Controller { get; private set; } = "";
        public ZoneInfo On(string laptop, string controller) { Laptop = laptop ?? ""; Controller = controller ?? ""; return this; }

        /// <summary>A copy of the LEDs (new LedPoint objects) for whoever keeps an array of its own.</summary>
        public LedPoint[] CopyLeds()
        {
            var c = new LedPoint[Leds.Length];
            for (int i = 0; i < c.Length; i++)
            {
                c[i] = Leds[i].Copy();
            }
            return c;
        }

        // ---- the machine's zones ----
        // The app's zones come from recognition (DeviceManager) and SetCurrent hands them in: the pages, the default
        // profiles and the trigger engine see the very zones the loop drives. The engine knows no machine of its own
        // (until then a missing zone fell back to the built-in packages of the reference machine - the laptop
        // the built-in SteelSeries drivers and packages were made on, which the tools test: tools\reference-machine.cs);
        // the tools and the self-tests read the zones they test from packages by name (OfPackage).

        static readonly object _currentLock = new object();
        static Dictionary<string, ZoneInfo> _current;
        static List<ZoneInfo> _currentOrder;   // the same zones in recognition's order (the first keyboard is the first)
        static HashSet<string> _currentNoFrames;   // the ids of those whose device takes no frames
        static readonly Dictionary<string, ZoneInfo> _ofPackage = new Dictionary<string, ZoneInfo>(StringComparer.Ordinal);

        /// <summary>The app's zones (after recognition), in recognition's order - every one's device taking frames.</summary>
        public static void SetCurrent(IEnumerable<ZoneInfo> zones) { SetCurrent(zones, null); }

        /// <summary>
        /// The app's zones (after recognition), in recognition's order, and the ids of those
        /// whose device takes no frames - LightCaps without Stream: it plays everything from its own memory (null: none).
        /// The default profiles ask it (CurrentTakesFrames): whether a bar plays the start-up sweep as a device program.
        /// </summary>
        public static void SetCurrent(IEnumerable<ZoneInfo> zones, IEnumerable<string> noFrames)
        {
            var map = new Dictionary<string, ZoneInfo>(StringComparer.Ordinal);
            var order = new List<ZoneInfo>();
            if (zones != null) foreach (ZoneInfo z in zones) if (z != null && !map.ContainsKey(z.Id)) { map[z.Id] = z; order.Add(z); }
            var still = new HashSet<string>(StringComparer.Ordinal);
            if (noFrames != null) foreach (string id in noFrames) if (id != null && map.ContainsKey(id)) still.Add(id);
            lock (_currentLock) { _current = map; _currentOrder = order; _currentNoFrames = still; }
        }

        /// <summary>
        /// false when the device of the app's zone of this id takes no frames (SetCurrent's
        /// noFrames: it plays everything from its own memory); true for any other zone, and before SetCurrent.
        /// </summary>
        public static bool CurrentTakesFrames(string id)
        {
            lock (_currentLock) return _currentNoFrames == null || id == null || !_currentNoFrames.Contains(id);
        }

        /// <summary>
        /// The app's zones in recognition's order (a copy); null before SetCurrent - the machine is not known
        /// yet, which is not the same as a machine without zones (an empty list). The default profiles ask it.
        /// </summary>
        public static List<ZoneInfo> CurrentAll()
        {
            lock (_currentLock) return _currentOrder != null ? new List<ZoneInfo>(_currentOrder) : null;
        }

        /// <summary>The app's zone with this id (after SetCurrent), or null.</summary>
        public static ZoneInfo Current(string id)
        {
            lock (_currentLock)
            {
                ZoneInfo z;
                return _current != null && id != null && _current.TryGetValue(id, out z) ? z : null;
            }
        }

        /// <summary>
        /// The app's zone that shows the design of the standard zone of this shape (Profile.DesignFor): the standard
        /// zone itself when it has the shape, else the first zone of the shape recognition found; null when the machine
        /// has none. The default profiles paint the keys of the keyboard this gives.
        /// </summary>
        public static ZoneInfo CurrentOfShape(ZoneType type)
        {
            lock (_currentLock)
            {
                ZoneInfo z;
                if (_current != null && _current.TryGetValue(ZoneIds.StandardFor(type), out z) && z.Type == type) return z;
                if (_currentOrder != null) foreach (ZoneInfo o in _currentOrder) if (o.Type == type) return o;
                return null;
            }
        }

        /// <summary>
        /// A zone of a built-in device package, with the whole program model as its limits (ProgramLimits.Model): what
        /// the tools and the self-tests test with - the app's zones come from recognition. Cached; its
        /// LED array is shared (CopyLeds for one of your own). Throws when the package or the zone is not there.
        /// </summary>
        public static ZoneInfo OfPackage(string packageId, string zoneId)
        {
            string key = (packageId ?? "") + "\n" + (zoneId ?? "");
            lock (_currentLock)
            {
                ZoneInfo z;
                if (_ofPackage.TryGetValue(key, out z)) return z;
                string error;
                z = DevicePackages.Zone(PackageStore.BuiltIn.Find(packageId), zoneId, ProgramLimits.Model, out error);
                if (z == null) throw new InvalidOperationException("the zone '" + zoneId + "' of the built-in package '" + packageId + "' cannot be read: " + error);
                _ofPackage[key] = z;
                return z;
            }
        }
    }
}
