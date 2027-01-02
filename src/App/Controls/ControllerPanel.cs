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
using System.Drawing;
using System.Globalization;
using RgbManagerForMsiLaptops.Ui;
using RgbManagerForMsiLaptops.Core;
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// One lighting controller on Settings › Hardware and on the setup page (SettingsHardware.cs and SetupPage build
    /// the same panels): its driver, whether it answers, the device package that describes it - and why that one -, its
    /// zones as live pictures, what its lights do while the app is not running, what its driver does to the machine
    /// beyond lighting (shown, never blocked - the engine's rule for every driver), and what to do about the package -
    /// check it, change it, or make one for a controller none describes. The texts come from HardwareText;
    /// the page wires the buttons. UI thread only.
    /// </summary>
    public sealed class ControllerPanel : Panel
    {
        readonly RgbAppContext _app;
        readonly DarkLabel _title, _details;
        string _told = "";   // what the explain mode says of the controller now
        readonly StatusDot _status;
        readonly List<LedViewBase> _views = new List<LedViewBase>();
        readonly List<ZoneInfo> _viewZones = new List<ZoneInfo>();
        readonly Toolbar _buttons;
        int _laidOutWidth = -1;
        readonly bool _first;
        /// <summary>
        /// The Theme.Scale the buttons fitted their texts at: after a change of DPI they fit
        /// again (Relayout). They kept the size of the scale the panel was made at, and the page around them followed.
        /// </summary>
        double _sizedAt = Theme.Scale;

        /// <summary>The controller and the package recognition chose for it.</summary>
        public readonly PackageChoice Choice;
        /// <summary>"Check": lights the package's check LEDs and asks whether the right ones lit.</summary>
        public readonly DarkButton CheckButton;
        /// <summary>"Choose another": the packages for this controller's driver, with their pictures.</summary>
        public readonly DarkButton ChangeButton;
        /// <summary>
        /// "Map its lights": the LED mapping tool, for a controller no device package describes yet whose
        /// driver is in the app (HardwareFlows.MakePackage) - shown for such a controller alone: Check and Change package
        /// have nothing to work with then.
        /// </summary>
        public readonly DarkButton MakeButton;
        bool _makeShown = true;   // what RefreshTexts decided (a button inside a hidden page always reads Visible = false)

        public ControllerPanel(RgbAppContext app, PackageChoice choice, bool first)
        {
            _app = app;
            Choice = choice;
            _first = first;
            BackColor = Theme.Panel;

            _title = new DarkLabel(); _title.Bold = true; _title.AutoSize = false;
            _status = new StatusDot();
            _details = new DarkLabel(); _details.AutoSize = false; _details.Wrap = true;
            Controls.Add(_title); Controls.Add(_status); Controls.Add(_details);

            // the zones as the loop shows them (live: the page feeds them with its previews), display only
            string key = choice.Controller != null ? choice.Controller.Key : "";
            foreach (ZoneInfo z in app.ZonesOfDevice(key))
            {
                LedViewBase v = ZoneViews.Create(z);
                v.Interactive = false;   // a picture here: no hover, no selection
                v.BackColor = Theme.Panel;
                _views.Add(v); _viewZones.Add(z);
                Controls.Add(v);
            }
            // named by what it lights; the controller's own name is in the explain mode
            var lit = new List<string>();
            foreach (ZoneInfo z in _viewZones) lit.Add(ZoneText.Label(z));
            _title.Text = lit.Count > 0 ? HardwareText.Join(lit) : choice.Unused && choice.Package != null ? WelcomeRules.LightsOf(choice.Package) : HardwareText.DriverName(choice);

            _buttons = new Toolbar();
            CheckButton = new DarkButton(L.T("Check")); CheckButton.Small = true; CheckButton.AutoSizeToText = true;
            // what reaches the controller's memory, as RenderLoop.SetTestDesigns does it: it said
            // "nothing is written into the controller's memory", while a zone that plays from its memory (the reference
            // keyboard in Auto or Hardware mode) gets the dark table a stream needs and its lighting back afterwards - two
            // writes. A device that takes no pictures is left as it is (nothing of the check goes into its memory,
            // and HardwareFlows.Check says it cannot show the check)
            Explain.Set(CheckButton, L.T("Check"), L.T("Lights some keys (or LEDs) green and asks whether the right ones lit."));
            ChangeButton = new DarkButton(L.T("Choose another")); ChangeButton.Small = true; ChangeButton.AutoSizeToText = true;
            Explain.Set(ChangeButton, L.T("Choose another"), L.T("Shows everything that can be used for this controller, with its picture."));
            MakeButton = new DarkButton(L.T("Map its lights")); MakeButton.Small = true; MakeButton.AutoSizeToText = true; MakeButton.Primary = true;
            Explain.Set(MakeButton, L.T("Map its lights"), L.T("Nothing describes this controller's lights yet: opens the tool that maps them."));
            _buttons.Add(CheckButton); _buttons.Add(ChangeButton); _buttons.Add(MakeButton);
            Controls.Add(_buttons);
            RefreshTexts();
        }

        /// <summary>Re-reads the state: the connection, the package line, the buttons (the page calls it once a second while it shows).</summary>
        public void RefreshTexts()
        {
            string key = Choice.Controller != null ? Choice.Controller.Key : "";
            ILightingDevice dev = _app.DeviceOfKey(key);
            StatusKind kind; string text;
            HardwareText.Status(Choice, dev, out kind, out text);
            if (_status.Kind != kind) _status.Kind = kind;
            // the state's text sizes its dot (auto-sized) and the dot stands at the card's right edge:
            // a new text is laid out again - "Connected" -> "Not found" ("Bağlı" -> "Bulunamadı") ran out of the card
            bool statusChanged = _status.Text != text;
            if (statusChanged) _status.Text = text;
            string details = HardwareText.PackageLine(Choice);
            bool changed = statusChanged || _details.Text != details;
            _details.Text = details;
            // the controller, its package and why, the zones, the ids, what its driver does: the explain mode's
            string told = HardwareText.DriverName(Choice) + "\r\n" + HardwareText.Details(Choice, _viewZones);
            foreach (string more in new[] { HardwareText.WhenClosed(dev), HardwareText.Disclosure(dev) }) if (more.Length > 0) told += "\r\n" + more;
            if (told != _told) { _told = told; Explain.Set(_details, _title.Text, told); Explain.Set(_title, _title.Text, told); }
            CheckButton.Enabled = Choice.Package != null && dev != null && _viewZones.Count > 0;
            ChangeButton.Enabled = Choice.Candidates.Count > 0;
            // no package: its package is made with the LED mapping tool, where the tool can light it
            bool make = Choice.Package == null && _app.MappableControllers().Exists(c => c.Controller != null && c.Controller.Key == key);
            if (make != _makeShown) { _makeShown = make; MakeButton.Visible = make; changed = true; }
            if (changed) { _laidOutWidth = -1; Relayout(); }
        }

        /// <summary>Feeds the zone pictures from the loop's previews (the page calls it with every published preview).</summary>
        public void UpdateViews()
        {
            for (int i = 0; i < _views.Count; i++)
            {
                PreviewFrame f = _app.Loop.GetPreview(_viewZones[i].Id);
                if (f != null && f.Rgb != null) _views[i].SetFrame(f.Rgb);
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (Width != _laidOutWidth || _sizedAt != Theme.Scale) Relayout();
        }

        /// <summary>The height a zone's picture gets at this width: a keyboard by its shape, a strip low, a matrix by its cells, a point square.</summary>
        internal static int ViewHeight(ZoneInfo z, int w)
        {
            switch (z.Type)
            {
                case ZoneType.Strip: return Theme.S(DevicePackages.Look(z) == PackageValidator.LookTouchPad ? 120 : 56);
                case ZoneType.Point: return Theme.S(120);
                case ZoneType.Matrix:
                    return Math.Max(Theme.S(60), Math.Min(Theme.S(170), z.Columns > 0 ? w * z.Rows / z.Columns : Theme.S(120)));
                default:
                    // A keyboard by its size in key units - ZoneInfo keeps both above 0 (a package without a
                    // size gives 1 × 1). It was a fixed 0.35 - one 16-inch laptop keyboard's 6 / 17.64.
                    double aspect = z.Height / z.Width;
                    return Math.Max(Theme.S(90), Math.Min(Theme.S(230), (int)(w * aspect)));
            }
        }

        void Relayout()
        {
            int w = Width;
            if (w < Theme.S(80)) return;
            _laidOutWidth = w;
            if (_sizedAt != Theme.Scale) { _sizedAt = Theme.Scale; CheckButton.Small = true; ChangeButton.Small = true; MakeButton.Small = true; }   // fit their texts at the new scale
            int y = _first ? 0 : Theme.S(14);   // the controllers after the first stand under a thin line
            Size st = _status.GetPreferredSize(Size.Empty);
            int titleH = Math.Max(Theme.S(24), st.Height);
            _status.SetBounds(w - st.Width, y + (titleH - st.Height) / 2, st.Width, st.Height);
            _title.SetBounds(0, y, Math.Max(40, w - st.Width - Theme.S(12)), titleH);
            y += titleH + Theme.S(4);
            y = Stack(_details, y, w, Theme.S(4));
            y += Theme.S(6);
            for (int i = 0; i < _views.Count; i++)
            {
                int h = ViewHeight(_viewZones[i], w);
                _views[i].SetBounds(0, y, w, h);
                y += h + Theme.S(6);
            }
            // the buttons wrap onto a second row rather than run out of the card (a Toolbar sizes itself)
            _buttons.WrapWidth = w;
            _buttons.Location = new Point(0, y);
            y += _buttons.Height + Theme.S(2);
            if (Height != y) Height = y;
            Invalidate();
        }

        static int Stack(DarkLabel l, int y, int w, int gap)
        {
            int h = UiUtil.MeasureWrap(l.Text, Theme.Font(l.FontPx), w).Height + Theme.S(2);
            l.SetBounds(0, y, w, h);
            return y + h + gap;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (_first) return;
            using (var p = new Pen(Theme.Border)) e.Graphics.DrawLine(p, 0, Theme.S(5), Width, Theme.S(5));
        }
    }

    /// <summary>
    /// The words about a lighting controller and its packages: a controller's name and state, its package and why it was
    /// chosen, what its lights do while the app is closed, what its driver does to the machine, and the check's
    /// description of the lights it turns green. Settings › Hardware and the setup page (ControllerPanel), the window's
    /// strip for a new controller, the package gallery, the LED mapping tool, the Developers tab, the driver test bench
    /// and the hardware dialogs (HardwareFlows) take them from here. English here, translated through the language
    /// pack.
    /// </summary>
    public static class HardwareText
    {
        /// <summary>The controller's name: its driver package's name (translated when the package has one for the language).</summary>
        public static string DriverName(PackageChoice ch)
        {
            if (ch == null || ch.Controller == null || ch.Controller.Driver == null) return L.T("Unknown controller");
            return ch.Controller.Driver.DisplayName(L.Code);
        }

        /// <summary>A package's name in the language, with its version.</summary>
        public static string PackageName(Package p)
        {
            return p == null ? "" : p.DisplayName(L.Code) + " " + p.Version;
        }

        /// <summary>
        /// The connection as the start page words it; "Not recognized" where recognition chose none, and
        /// "Its driver could not open it" where it chose one and still the loop has no device for the controller:
        /// the driver's Open refused it or threw, or its code is not in this exe - the start's Recognition line in the log
        /// says which. Until then that said "Not recognized" above the line naming the package, and sent the user to
        /// Change package for a driver's fault. "It has no lighting zone" where the
        /// driver opened it and no zone could be made of the package (PackageChoice.ZoneProblem): that said the driver could
        /// not open it too.
        /// </summary>
        public static void Status(PackageChoice ch, ILightingDevice dev, out StatusKind kind, out string text)
        {
            if (ch != null && ch.Unused) { kind = StatusKind.Muted; text = L.T("not used"); return; }
            if (ch == null || ch.Package == null) { kind = StatusKind.Warn; text = L.T("Not recognized"); return; }
            if (dev == null) { kind = StatusKind.Warn; text = ch.ZoneProblem != null ? L.T("It has no lighting zone") : L.T("Its driver could not open it"); return; }
            switch (RgbAppContext.StatusOf(dev))
            {
                case DeviceStatus.Connected: kind = StatusKind.Ok; text = L.T("Connected"); break;
                case DeviceStatus.Error: kind = StatusKind.Warn; text = L.T("Error"); break;
                default: kind = StatusKind.Danger; text = RgbAppContext.RightsOf(dev).Length > 0 ? L.T("Needs administrator rights") : L.T("Not found"); break;
            }
        }

        /// <summary>
        /// A package the user chose on this laptop, or one that names its board, product or family, in
        /// the words of the Hardware card and of the package gallery - their one source (the gallery had its own copy of
        /// these four texts); null for any other reason.
        /// </summary>
        public static string ChosenOrNamed(ChoiceReason r)
        {
            switch (r)
            {
                case ChoiceReason.Remembered: return L.T("you chose it");
                case ChoiceReason.Board: case ChoiceReason.Product: case ChoiceReason.Family: return L.T("may be compatible with your laptop");
                default: return null;
            }
        }

        /// <summary>Why recognition chose the package (or none).</summary>
        static string Reason(PackageChoice ch)
        {
            switch (ch.Reason)
            {
                case ChoiceReason.Remembered: case ChoiceReason.Board: case ChoiceReason.Product: case ChoiceReason.Family:
                    return ChosenOrNamed(ch.Reason);
                case ChoiceReason.Generic:
                    // "the keys are drawn" is a keyboard's story; a general strip or matrix is only approximate in its places
                    return HasKeyboard(ch.Package) ? L.T("a general layout: some places are approximate")
                                                   : L.T("a general layout");   // a strip, a fan kit: exact, not "approximate"
                case ChoiceReason.Several: return ch.Score > 0 ? L.T("several may be compatible with your laptop: choose one") : L.T("none is known for this laptop: choose one");
                default: return L.T("nothing describes this controller yet");
            }
        }

        /// <summary>The package describes a keyboard (one of its zones is of that type): DevicePackages.KeyboardZoneId's reading (this walked the zones again).</summary>
        public static bool HasKeyboard(Package p) { return DevicePackages.KeyboardZoneId(p) != null; }

        /// <summary>"12 LEDs" / "1 LED".</summary>
        static string LedCount(int n) { return n == 1 ? L.T("1 LED") : L.F("{0} LEDs", n); }

        /// <summary>The package's name - and a word more where the user has something to choose.</summary>
        public static string PackageLine(PackageChoice ch)
        {
            if (ch.Package != null) return ch.Package.DisplayName(L.Code) + (ch.Reason == ChoiceReason.Generic ? " - " + L.T("general layout") : "");
            return ch.Candidates.Count > 0 ? L.T("Choose the one that is yours.") : L.T("Its lights are not known yet.");
        }

        /// <summary>The package line, the zones and the controller's ids (the explain mode).</summary>
        public static string Details(PackageChoice ch, IList<ZoneInfo> zones)
        {
            var lines = new List<string>();
            if (ch.Package != null) lines.Add(L.T("In use:") + " " + PackageName(ch.Package) + " - " + Reason(ch));
            else lines.Add(Reason(ch) + (ch.Candidates.Count > 0 ? " (" + L.Count(ch.Candidates.Count, "1 package fits the controller", "{0} packages fit the controller") + ")" : ""));   // (not "package(s)")
            if (zones != null && zones.Count > 0)
            {
                var zs = new List<string>();
                foreach (ZoneInfo z in zones) zs.Add(ZoneText.Label(z) + " (" + LedCount(z.Leds.Length) + ")");
                lines.Add(L.T("Zones:") + " " + string.Join(", ", zs.ToArray()));
            }
            if (ch.Controller != null && ch.Controller.Driver != null)
            {
                object sim = PackageJson.Get(ch.Controller.Driver.Manifest, "simulated");
                if (sim is bool && (bool)sim) lines.Add(L.T("A simulated device: it exists only in the app's memory."));
                else if (ch.Controller.Hid != null && Recognition.MatchesOf(ch.Controller.Driver).Count == 0)
                {
                    // a controller its driver finds itself (IControllerFinder): its locator, not USB ids
                    string where = ch.Controller.Hid.Path ?? "";
                    lines.Add(where.Length > 0 ? L.F("Its driver finds it itself, not by USB ids: {0}", where) : L.T("Its driver finds it itself, not by USB ids."));
                }
                else if (ch.Controller.Hid != null)
                {
                    // a device with one interface has none to name (HidInfo.Interface -1, as its
                    // ToString leaves it out): the card said "interface -1"
                    string vid = ch.Controller.Hid.Vid.ToString("X4", CultureInfo.InvariantCulture), pid = ch.Controller.Hid.Pid.ToString("X4", CultureInfo.InvariantCulture);
                    lines.Add(ch.Controller.Hid.Interface >= 0 ? L.F("USB {0}:{1}, interface {2}", vid, pid, ch.Controller.Hid.Interface) : L.F("USB {0}:{1}", vid, pid));
                }
            }
            return string.Join("\r\n", lines.ToArray());
        }

        /// <summary>
        /// What the controller's lights do while the app is not running (it keeps a memory of its own, or not).
        /// "keeps playing" only for a device that keeps its memory - LightCaps.PersistentTable, the one cap the device
        /// contract says lasts "also while the app is not running"; it was said of in-device programs alone as well, which
        /// the contract does not promise. Such a device (programs, no persistent table) gets no sentence: it is not known.
        /// </summary>
        public static string WhenClosed(ILightingDevice dev)
        {
            if (dev == null) return "";
            // a Caps that throws reads as the engine reads it - frames only -, not as a line left out
            LightCaps caps = RgbAppContext.CapsOf(dev);
            if ((caps & LightCaps.PersistentTable) != 0)
                return L.T("While the app is not running, the controller keeps playing what the app last wrote into its memory.");
            if ((caps & LightCaps.DevicePrograms) != 0) return "";
            return L.T("It keeps nothing of its own: while the app is not running, it shows no lighting of the app.");
        }

        /// <summary>
        /// What the driver does to the machine beyond lighting the LEDs (shown, never blocked).
        /// The memory write no longer adds "(the memory keeps it while the app is closed)": a driver declares
        /// WritesDeviceMemory whatever its caps, and only a device with LightCaps.PersistentTable keeps its memory while
        /// the app is not running. WhenClosed, the line above this one in the same panel, says that by the caps.
        /// A Disclosure that throws is not known: the card says so, and never "does nothing".
        /// </summary>
        public static string Disclosure(ILightingDevice dev)
        {
            if (dev == null) return "";
            Engine.Disclosure? declared = RgbAppContext.DisclosureOf(dev);
            if (declared == null) return L.T("Its driver does not say what it does to the machine.");
            Engine.Disclosure d = declared.Value;
            if (d == Engine.Disclosure.None) return L.T("Its driver does nothing to the machine beyond lighting the LEDs.");
            var parts = new List<string>();
            if ((d & Engine.Disclosure.WritesDeviceMemory) != 0) parts.Add(L.T("writes into the controller's own memory when the lighting changes"));
            if ((d & Engine.Disclosure.WritesEc) != 0) parts.Add(L.T("writes to the laptop's embedded controller"));
            if ((d & Engine.Disclosure.ChangesSystemSettings) != 0) parts.Add(L.T("changes settings of Windows"));
            // a flag this version knows no words for (a driver that declares a newer one): said as
            // such - the card read "Beyond lighting the LEDs, its driver: ." with no part at all
            if ((d & ~KnownDisclosure) != 0) parts.Add(L.T("does something more to the machine that this version of the app has no words for"));
            return L.T("Beyond lighting the LEDs, its driver:") + " " + Join(parts) + ".";
        }

        /// <summary>The flags of Engine.Disclosure that Disclosure has words for.</summary>
        const Engine.Disclosure KnownDisclosure = Engine.Disclosure.WritesDeviceMemory | Engine.Disclosure.WritesEc | Engine.Disclosure.ChangesSystemSettings;

        /// <summary>"a, b and c".</summary>
        public static string Join(IList<string> parts)
        {
            if (parts == null || parts.Count == 0) return "";
            if (parts.Count == 1) return parts[0];
            var head = new List<string>();
            for (int i = 0; i < parts.Count - 1; i++) head.Add(parts[i]);
            return string.Join(", ", head.ToArray()) + " " + L.T("and") + " " + parts[parts.Count - 1];
        }

        /// <summary>
        /// The lights a check turns green, zone by zone, as a person finds them: a keyboard's keys by their legends (on the
        /// reference machine "Keyboard: the keys Esc and Enter"), a strip's end LEDs by the end they are at, a matrix's
        /// corners by name and its other LEDs by row and column (Place), a single light as "the whole light".
        /// </summary>
        public static string CheckLights(IList<ZoneInfo> zones, IDictionary<string, List<int>> leds)
        {
            var lines = new List<string>();
            foreach (ZoneInfo z in zones)
            {
                List<int> ids;
                if (leds.TryGetValue(z.Id, out ids) && ids.Count > 0) lines.Add(ZoneText.Label(z) + ": " + Lights(z, ids));
            }
            return string.Join("\r\n", lines.ToArray());
        }

        /// <summary>These lights of a zone as a person finds them (CheckLights).</summary>
        public static string Lights(ZoneInfo z, IList<int> ids)
        {
            var things = new List<string>();
            if (z.Type == ZoneType.Point) things.Add(L.T("the whole light"));
            else if (z.Type == ZoneType.Keyboard && z.Layout != null)
            {
                IntPtr hkl = KeyLabels.CurrentLayout();
                var keys = new List<string>();
                foreach (int id in ids)
                {
                    // named as the texts name keys: the space bar, which draws no legend, by its label;
                    // a zone keyboard's LED by every key of its zone
                    int named = keys.Count;
                    foreach (int ki in z.Layout.KeysOfLed(z.Layout.LedIndexOfCode(id)))
                    {
                        string label = KeyLabels.NameOf(z.Layout.Keys[ki], z.Layout.Print, hkl);
                        if (label.Length > 0) keys.Add(label);
                    }
                    if (keys.Count == named) keys.Add("0x" + id.ToString("X2", CultureInfo.InvariantCulture));
                }
                things.Add(keys.Count == 1 ? L.F("the key {0}", keys[0]) : L.F("the keys {0}", Join(keys)));
            }
            else
                foreach (int id in ids) things.Add(Place(z, id));
            return Join(things);
        }

        /// <summary>Where a LED of a strip or a matrix is: its ends and corners by name, else by its number or its row and column.</summary>
        static string Place(ZoneInfo z, int id)
        {
            int n = z.Leds.Length, i = -1;
            for (int k = 0; k < n; k++) if (z.Leds[k].Id == id) { i = k; break; }
            if (i < 0) return "0x" + id.ToString("X2", CultureInfo.InvariantCulture);
            if (z.Type == ZoneType.Matrix && z.Columns > 0 && z.Rows > 0)
            {
                LedPoint p = z.Leds[i];
                int row = Math.Max(0, Math.Min(z.Rows - 1, p.Row)), col = Math.Max(0, Math.Min(z.Columns - 1, (int)Math.Floor(p.X * z.Columns)));
                bool top = row == 0, bottom = row == z.Rows - 1, left = col == 0, right = col == z.Columns - 1;
                if (top && left) return L.T("the top left LED");
                if (top && right) return L.T("the top right LED");
                if (bottom && left) return L.T("the bottom left LED");
                if (bottom && right) return L.T("the bottom right LED");
                return L.F("the LED in row {0}, column {1}", row + 1, col + 1);
            }
            // a strip's end LEDs by where they are - the question names a place on the laptop, and the first
            // LED of a strip wired from its right end (a reversed cable) is at the right end; a LED the package placed
            // elsewhere (a ring) by its number
            if (i == 0 || i == n - 1)
            {
                double minX = double.MaxValue, maxX = double.MinValue;
                foreach (LedPoint q in z.Leds) { minX = Math.Min(minX, q.X); maxX = Math.Max(maxX, q.X); }
                double x = z.Leds[i].X;
                if (n > 1 && maxX - minX > 1e-6)
                {
                    if (x <= minX + 1e-6) return L.T("the LED at the left end");
                    if (x >= maxX - 1e-6) return L.T("the LED at the right end");
                }
                return i == 0 ? L.T("the first LED") : L.T("the last LED");
            }
            return L.F("LED {0}", i + 1);
        }
    }
}
