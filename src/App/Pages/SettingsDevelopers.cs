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
using System.Text;
using System.Threading;
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// Settings › Developers: shown in developer mode alone (Settings › General), for the people who make
    /// device packages and drivers - and for anyone looking for a problem. Eight cards: the packages (SettingsHardware.cs:
    /// BuildPackages), the diagnostics (SettingsPage.BuildDiagnostics: a page of its own until
    /// moved here later), the hardware information (what the app sees of this laptop,
    /// read-only), the LED mapping tool, the driver test bench, the EC dump and compare tool, the export of a package,
    /// and the raw command console (for any controller whose driver takes raw reports -
    /// IRawReports; the driver decides what it lets through).
    /// </summary>
    public partial class SettingsPage
    {
        DarkTextBox _hwInfo;
        DropDown _rawDevice;
        DarkTextBox _rawHex;
        DarkButton _sendFeature, _sendOutput;
        DarkLabel _rawResult, _rawNone;
        bool _sending;
        readonly List<ILightingDevice> _rawDevices = new List<ILightingDevice>();
        string _rawSignature;

        void BuildDevelopers()
        {
            // ---- hardware information ----
            Section h = NewSection(L.T("Hardware information"));
            Explain.Set(h.Card, L.T("Hardware information"), L.T("What the app sees of this laptop: the model, the drivers, the HID interfaces and the readings."));
            // long lines wrap (a horizontal scroll bar would be the system's light one)
            _hwInfo = new DarkTextBox(); _hwInfo.Multiline = true; _hwInfo.ReadOnly = true; _hwInfo.WordWrap = true; _hwInfo.Font = Theme.Mono(12);
            Explain.Set(_hwInfo, L.T("Hardware information"), L.T("What the system says of the HID devices. Nothing is sent to them."));
            h.Add(_hwInfo, 260, false);
            var htb = new Toolbar();
            DarkButton refresh = Btn(L.T("Refresh"), delegate { RefreshHardwareInfo(); });
            Explain.Set(refresh, L.T("Refresh"), L.T("Reads the HID interfaces again (read only)."));
            DarkButton copy = Btn(L.T("Copy"), delegate { Dialogs.CopyText(FindForm(), L.T("Hardware information"), _hwInfo.Text, L.T("The hardware information was copied to the clipboard.")); });
            Explain.Set(copy, L.T("Copy"), L.T("Copies the hardware information to the clipboard, ready to paste into a message."));
            htb.Add(refresh); htb.Add(copy);
            h.Add(htb);

            // ---- the LED mapping tool: a device package made by lighting the LEDs one by one ----
            Section mp = NewSection(L.T("LED mapping tool"));
            // a zone that plays from the memory gets a dark table while the tool lights its LEDs
            Explain.Set(mp.Card, L.T("LED mapping tool"), L.T("Maps the lights of a controller of this laptop: each LED lights in turn and you click where it is."));
            var mrow = new Toolbar();
            _mapController = new DropDown(); _mapController.Size = Theme.SZ(BoxMin, 30);
            Explain.Set(_mapController, L.T("Controller"), L.T("The controller whose LEDs are mapped."));
            mrow.Add(_mapController);
            _mapOpen = Btn(L.T("Open the mapping tool"), delegate { OpenMappingTool(); });
            Explain.Set(_mapOpen, L.T("Open the mapping tool"), L.T("Opens the tool for the chosen controller."));
            mrow.Add(_mapOpen);
            mp.Add(mrow);
            _mapNone = Note(L.T("No lighting controller was found on this laptop."));
            mp.Add(_mapNone, 0, true);
            FillMapControllers();

            // ---- the driver test bench: does a controller's driver do what it says? ----
            Section bench = NewSection(L.T("Driver test bench"));
            Explain.Set(bench.Card, L.T("Driver test bench"), L.T("Tests a controller: colors, order, speed, memory, key reaction and sleep."));
            var brow = new Toolbar();
            _benchController = new DropDown(); _benchController.Size = Theme.SZ(BoxMin, 30);
            Explain.Set(_benchController, L.T("Controller"), L.T("The controller to test."));
            brow.Add(_benchController);
            _benchOpen = Btn(L.T("Open the test bench"), delegate { OpenBench(); });
            Explain.Set(_benchOpen, L.T("Open the test bench"), L.T("Opens the bench for the chosen controller. Nothing runs until you start a test."));
            brow.Add(_benchOpen);
            bench.Add(brow);
            _benchNone = Note(L.T("No lighting controller was found on this laptop."));
            bench.Add(_benchNone, 0, true);
            FillBenchControllers();

            // ---- the EC dump and compare tool: which byte of the embedded controller follows a switch? ----
            Section ec = NewSection(L.T("EC dump and compare"));
            // "one thing" without the MSI EC's three examples: the signals the tool offers are the memory's driver's;
            // and without its size ("256 bytes"): the memory's size is its driver's (IReadableMemory.MemorySize,
            // which the tool shows)
            Explain.Set(ec.Card, L.T("EC dump and compare"), L.T("Finds where the laptop keeps a reading: read, change one thing, read again. Nothing is written."));
            var erow2 = new Toolbar();
            _ecMemory = new DropDown(); _ecMemory.Size = Theme.SZ(BoxMin, 30);
            // "an embedded controller, for example": the list is the drivers', "the MSI embedded controller" one of them
            Explain.Set(_ecMemory, L.T("Memory"), L.T("The memory to read."));
            erow2.Add(_ecMemory);
            _ecOpen = Btn(L.T("Open the EC tool"), delegate { OpenEcTool(); });
            Explain.Set(_ecOpen, L.T("Open the EC tool"), L.T("Opens the tool for the chosen memory."));
            erow2.Add(_ecOpen);
            ec.Add(erow2);
            _ecNote = Note("");
            ec.Add(_ecNote, 0, true);
            FillEcMemories();
            _ecMemory.SelectedIndexChanged += delegate { ShowEcNote(); };   // the note is the chosen memory's

            // ---- export a package: one file for "Add from a file" on another laptop ----
            Section e = NewSection(L.T("Export a package"));
            Explain.Set(e.Card, L.T("Export a package"), L.T("Writes it into a .rgbpkg file for another laptop."));
            var erow = new Toolbar();
            _exportPackage = new DropDown(); _exportPackage.Size = Theme.SZ(BoxMin, 30);
            Explain.Set(_exportPackage, L.T("Package"), L.T("The package to export: every data package the app uses."));
            erow.Add(_exportPackage);
            DarkButton export = Btn(L.T("Export"), delegate { ExportPackage(); });
            Explain.Set(export, L.T("Export"), L.T("Asks where to save the file, then writes the package into it."));
            erow.Add(export);
            e.Add(erow);
            FillExportList();

            // ---- the raw command console (any controller whose driver takes raw reports) ----
            Section s = NewSection(L.T("Raw command console"));
            // the console's texts in general words: what a report means and what a driver lets through
            // are the controller's protocol and its driver's (IRawReports), not the built-in SteelSeries drivers' on every
            // controller - their rules and commands (09 writes the memory, 0D 00 02 saves, the 00 0E … placeholder) were told here
            Explain.Set(s.Card, L.T("Raw command console"), L.T("For protocol work: sends a raw HID report, byte by byte in hex, starting with the report id. A wrong one can leave the controller in a bad state."));
            var warn = Note(L.T("Protocol work only — a wrong report can silence a controller."));
            warn.TextColor = Theme.Warn;
            s.Add(warn, 0, true);
            var row = new Toolbar();
            _rawDevice = new DropDown(); _rawDevice.Size = Theme.SZ(BoxMin, 30);   // (its width: SizeBoxes, as the tab's other boxes)
            _rawDevice.SelectedIndexChanged += delegate { UpdateRawButtons(); };
            Explain.Set(_rawDevice, L.T("Controller"), L.T("The controller that gets the report."));
            row.Add(_rawDevice);
            s.Add(row);
            _rawNone = Note(L.T("No controller of this laptop takes raw reports."));
            s.Add(_rawNone, 0, true);
            _rawHex = new DarkTextBox(); _rawHex.Font = Theme.Mono(12); _rawHex.Placeholder = "00 01 02 03 04 05 …";   // the form only: the report id, then the bytes
            Explain.Set(_rawHex, L.T("Report bytes"), L.T("The report in hex, separated by spaces, starting with the report id. Missing bytes are zeros."));
            s.Add(_rawHex, 28, false);
            var tb = new Toolbar();
            _sendFeature = Btn(L.T("Send feature report"), delegate { SendRaw(true); });
            Explain.Set(_sendFeature, L.T("Send feature report"), L.T("Sends the bytes as a feature report."));
            _sendOutput = Btn(L.T("Send output report"), delegate { SendRaw(false); });
            _sendOutput.Danger = true;
            Explain.Set(_sendOutput, L.T("Send output report"), L.T("Sends the bytes as an output report. The driver may refuse commands it does not know."));
            tb.Add(_sendFeature); tb.Add(_sendOutput);
            s.Add(tb);
            _rawResult = Note("");
            s.Add(_rawResult, 0, true);
            SyncRawDevices();
        }

        /// <summary>
        /// One entry of the Developers lists: a name and what it is, apart by " · " - the separator of
        /// the app's other lines (a layer's line on the zone page, a dump's in the EC tool); the name alone when there is
        /// nothing to add. The entries put the second part in parentheses, and a driver's or a package's name often carries
        /// its own: "SteelSeries KLC (per-key keyboard controller) (Keyboard)", "24-Zone RGB Keyboard (1st version) (its-id)".
        /// </summary>
        static string ListEntry(string name, string what) { return string.IsNullOrEmpty(what) ? name : name + " · " + what; }

        DropDown _mapController;
        DarkButton _mapOpen;
        DarkLabel _mapNone;
        readonly List<PackageChoice> _mappable = new List<PackageChoice>();

        /// <summary>The controllers the LED mapping tool can light: with a device package (their zones named) or without one.</summary>
        void FillMapControllers()
        {
            _mappable.Clear();
            _mappable.AddRange(App.MappableControllers());
            var names = new string[_mappable.Count];
            for (int i = 0; i < names.Length; i++)
            {
                PackageChoice ch = _mappable[i];
                var zones = new List<string>();
                foreach (ZoneInfo z in App.ZonesOfDevice(ch.Controller.Key)) zones.Add(ZoneText.Label(z));
                names[i] = ListEntry(HardwareText.DriverName(ch), zones.Count > 0 ? string.Join(", ", zones.ToArray()) : L.T("no device package"));
            }
            _mapController.Items = names; SizeBoxes();
            _mapController.SetSelectedIndexSilent(names.Length > 0 ? 0 : -1);
            _mapNone.Visible = names.Length == 0;
            _mapOpen.Enabled = names.Length > 0;
        }

        void OpenMappingTool()
        {
            int i = _mapController.SelectedIndex;
            if (i < 0 || i >= _mappable.Count) return;
            using (var t = new LedMappingTool(App, _mappable[i])) ModalHost.Run(FindForm(), t);
        }

        /// <summary>UI shots: the LED mapping tool of the n-th controller the card lists, open without waiting (the caller closes it), or null.</summary>
        public LedMappingTool TestOpenMappingTool(int n, out ModalHost host)
        {
            host = null;
            if (n < 0 || n >= _mappable.Count) return null;
            var t = new LedMappingTool(App, _mappable[n]);
            host = ModalHost.Open(FindForm(), t);
            return t;
        }

        /// <summary>UI shots: how many controllers the mapping card lists.</summary>
        public int TestMappableCount { get { return _mappable.Count; } }

        /// <summary>UI shots: the device key of the n-th controller the mapping card lists, or "".</summary>
        public string TestMappableKey(int n) { return n >= 0 && n < _mappable.Count && _mappable[n].Controller != null ? _mappable[n].Controller.Key : ""; }

        DropDown _benchController;
        DarkButton _benchOpen;
        DarkLabel _benchNone;
        readonly List<PackageChoice> _benchable = new List<PackageChoice>();

        /// <summary>The controllers the test bench can test: the ones the app drives (they have zones here).</summary>
        void FillBenchControllers()
        {
            _benchable.Clear();
            foreach (PackageChoice ch in App.ControllersInZoneOrder())
                if (ch.Controller != null && App.DeviceOfKey(ch.Controller.Key) != null) _benchable.Add(ch);
            var names = new string[_benchable.Count];
            for (int i = 0; i < names.Length; i++)
            {
                var zones = new List<string>();
                foreach (ZoneInfo z in App.ZonesOfDevice(_benchable[i].Controller.Key)) zones.Add(ZoneText.Label(z));
                names[i] = ListEntry(HardwareText.DriverName(_benchable[i]), string.Join(", ", zones.ToArray()));
            }
            _benchController.Items = names; SizeBoxes();
            _benchController.SetSelectedIndexSilent(names.Length > 0 ? 0 : -1);
            _benchNone.Visible = names.Length == 0;
            _benchOpen.Enabled = names.Length > 0;
        }

        void OpenBench()
        {
            int i = _benchController.SelectedIndex;
            if (i < 0 || i >= _benchable.Count) return;
            using (var b = new DriverTestBench(App, _benchable[i])) ModalHost.Run(FindForm(), b);
        }

        /// <summary>UI shots: the test bench of the n-th controller the card lists, open without waiting (the caller closes it), or null.</summary>
        public DriverTestBench TestOpenBench(int n, out ModalHost host)
        {
            host = null;
            if (n < 0 || n >= _benchable.Count) return null;
            var b = new DriverTestBench(App, _benchable[n]);
            host = ModalHost.Open(FindForm(), b);
            return b;
        }

        DropDown _ecMemory;
        DarkButton _ecOpen;
        DarkLabel _ecNote;
        readonly List<ISignalDriver> _ecMemories = new List<ISignalDriver>();

        /// <summary>The memories the EC tool can read: the signal drivers that read one (IReadableMemory).</summary>
        void FillEcMemories()
        {
            _ecMemories.Clear();
            foreach (ISignalDriver d in SignalBus.Drivers) if (d is IReadableMemory) _ecMemories.Add(d);
            var names = new string[_ecMemories.Count];
            for (int i = 0; i < names.Length; i++)
            {
                ISignalDriver d = _ecMemories[i];
                string id = SignalDrivers.SafeId(d);
                Package pk = App.Packages.Find(id);
                // the name guarded: this runs while the Settings page is built, and a driver whose
                // MemoryName threw broke the whole page
                string driver = pk != null ? pk.DisplayName(L.Code) : id;
                string memory = EcDumpTool.MemoryNameOf((IReadableMemory)d, App.Store.Log);
                names[i] = ListEntry(driver, memory);
            }
            _ecMemory.Items = names; SizeBoxes();
            _ecMemory.SetSelectedIndexSilent(names.Length > 0 ? 0 : -1);
            _ecOpen.Enabled = names.Length > 0;
            ShowEcNote();
        }

        /// <summary>
        /// The note under the EC card's list: that no memory can be read here, or that the chosen one needs administrator
        /// rights now - by its name. The note was the first memory's alone, whatever was chosen, and
        /// said "Reading it".
        /// </summary>
        void ShowEcNote()
        {
            string note = "";
            int i = _ecMemory.SelectedIndex;
            // in general words: a memory's driver runs on the laptops it is made for ("the MSI embedded
            // controller's driver runs on MSI laptops" was one driver's fact)
            if (_ecMemories.Count == 0) note = L.T("There is nothing to read on this laptop.");
            else if (i >= 0 && i < _ecMemories.Count)
            {
                string why;   // (the driver's reason; the EC tool shows it)
                SignalAccess access = SignalDrivers.AccessOf(_ecMemories[i], out why);   // the one guarded call of Access
                if (access == SignalAccess.NeedsAdmin) note = L.T("Needs administrator rights.");
            }
            _ecNote.Text = note;
            _ecNote.Visible = note.Length > 0;
        }

        void OpenEcTool()
        {
            int i = _ecMemory.SelectedIndex;
            if (i < 0 || i >= _ecMemories.Count) return;
            using (var t = new EcDumpTool(App, (IReadableMemory)_ecMemories[i], null)) ModalHost.Run(FindForm(), t);
        }

        /// <summary>UI shots: the EC tool on a memory of the caller's (a simulated one), for a driver id, open without waiting (the caller closes it).</summary>
        public EcDumpTool TestOpenEcTool(IReadableMemory memory, string driverId, out ModalHost host)
        {
            var t = new EcDumpTool(App, memory, driverId);
            host = ModalHost.Open(FindForm(), t);
            return t;
        }

        DropDown _exportPackage;
        readonly List<Package> _exportable = new List<Package>();

        /// <summary>The data packages in use, device packages first (a driver is not exported).</summary>
        void FillExportList()
        {
            _exportable.Clear();
            foreach (string type in new[] { PackageTypes.Device, PackageTypes.EcMap })
                foreach (Package p in App.Packages.OfType(type)) if (PackageExport.CanExport(p)) _exportable.Add(p);
            var names = new string[_exportable.Count];
            for (int i = 0; i < names.Length; i++) names[i] = ListEntry(HardwareText.PackageName(_exportable[i]), _exportable[i].Id);
            _exportPackage.Items = names; SizeBoxes();
            _exportPackage.SetSelectedIndexSilent(names.Length > 0 ? 0 : -1);
        }

        void ExportPackage()
        {
            int i = _exportPackage.SelectedIndex;
            if (i < 0 || i >= _exportable.Count) return;
            Package p = _exportable[i];
            HardwareFlows.Export(FindForm(), App, p, L.T("Export a package"), HardwareText.PackageName(p), "Packages");
        }

        void RelayoutDevelopers()
        {
            SizeBoxes();
            if (_hwInfo != null) _hwInfo.Font = Theme.Mono(12);
            if (_rawHex != null) _rawHex.Font = Theme.Mono(12);
        }

        /// <summary>The narrowest and the widest the tab's boxes are, in logical px (SizeBoxes).</summary>
        const int BoxMin = 420, BoxMax = 640;

        /// <summary>
        /// The tab's boxes that name a controller, a memory or a package - the mapping tool's, the bench's, the
        /// EC tool's, the export's and the raw console's - are one width: as wide as the longest entry of any of them needs
        /// (its text, the 10 px before it and the 24 px arrow: DropDown.OnPaint, and a little room), at least BoxMin and at
        /// most BoxMax, at the scale now. The raw console's box was 320 px wide and the others 420: since the console names a
        /// controller as the other lists do, its entries were cut ("SteelSeries KLC (per-key keyboard
        /// controller) · K…"), and so were the light bar's controller in every box and an export entry with its package id.
        /// </summary>
        void SizeBoxes()
        {
            int widest = 0;
            foreach (DropDown box in new[] { _mapController, _benchController, _ecMemory, _exportPackage, _rawDevice })
                if (box != null && box.Items != null)
                    foreach (string item in box.Items) widest = Math.Max(widest, UiUtil.Measure(item, Theme.Body).Width);
            int logical = Math.Max(BoxMin, Math.Min(BoxMax, (int)Math.Ceiling(widest / Theme.Scale) + 10 + 24 + 6));
            foreach (DropDown box in new[] { _mapController, _benchController, _ecMemory, _exportPackage, _rawDevice })
                if (box != null) box.Size = Theme.SZ(logical, 30);
        }

        /// <summary>Fills the hardware information (a read-only look at the HID interfaces).</summary>
        void RefreshHardwareInfo()
        {
            if (_hwInfo == null) return;
            string text;
            try { text = App.HardwareInfo(); } catch (Exception ex) { text = "Hardware information failed: " + ex.Message; }
            ShowReport(_hwInfo, text.Replace("\r\n", "\n").Replace("\n", "\r\n"));   // where its reader is
        }

        /// <summary>The console's controllers: the devices of this laptop whose driver takes raw reports (they may come after the start).</summary>
        void SyncRawDevices()
        {
            if (_rawDevice == null) return;
            var list = new List<ILightingDevice>();
            foreach (ILightingDevice d in App.ZoneDevices())
            {
                if (d is IRawReports && (RgbAppContext.CapsOf(d) & LightCaps.RawReports) != 0 && !list.Contains(d)) list.Add(d);
            }
            var sig = new StringBuilder();
            foreach (ILightingDevice d in list) sig.Append(RgbAppContext.KeyOf(d)).Append('|');
            if (sig.ToString() == _rawSignature) return;
            _rawSignature = sig.ToString();
            string was = _rawDevice.SelectedIndex >= 0 && _rawDevice.SelectedIndex < _rawDevices.Count ? RgbAppContext.KeyOf(_rawDevices[_rawDevice.SelectedIndex]) : null;
            _rawDevices.Clear(); _rawDevices.AddRange(list);
            var names = new string[list.Count];
            int sel = list.Count > 0 ? 0 : -1;
            for (int i = 0; i < list.Count; i++)
            {
                var zones = new List<string>();
                foreach (ZoneInfo z in App.ZonesOfDevice(RgbAppContext.KeyOf(list[i]))) zones.Add(ZoneText.Label(z));
                names[i] = ListEntry(ControllerName(list[i]), string.Join(", ", zones.ToArray()));   // as the other lists name it
                if (RgbAppContext.KeyOf(list[i]) == was) sel = i;
            }
            _rawDevice.Items = names; SizeBoxes();
            _rawDevice.SetSelectedIndexSilent(sel);
            _rawNone.Visible = list.Count == 0;
            UpdateRawButtons();
            LayoutSections();
        }

        /// <summary>
        /// A console controller's name as the tab's other lists show it: its driver package's, in the
        /// language (HardwareText.DriverName, by the controller recognition found for the device's key); the device's own
        /// Name - a short English word for the log and the Diagnostics - only when recognition has no controller for it. The
        /// console showed the Name alone, untranslated: "KLC keyboard (Klavye)" under the test bench's "SteelSeries KLC
        /// (tuş başına klavye denetleyicisi) (Klavye)", and its "Sent ... bytes to KLC keyboard."
        /// </summary>
        string ControllerName(ILightingDevice d)
        {
            string key = RgbAppContext.KeyOf(d);
            foreach (PackageChoice ch in App.ControllersInZoneOrder())
                if (ch.Controller != null && ch.Controller.Driver != null && ch.Controller.Key == key) return HardwareText.DriverName(ch);
            return RgbAppContext.NameOf(d);
        }

        IRawReports RawTarget { get { int i = _rawDevice != null ? _rawDevice.SelectedIndex : -1; return i >= 0 && i < _rawDevices.Count ? _rawDevices[i] as IRawReports : null; } }

        /// <summary>The send buttons name the chosen controller's report lengths; a kind it does not take is not offered.</summary>
        void UpdateRawButtons()
        {
            IRawReports r = RawTarget;
            int f = ReportLength(r, true), o = ReportLength(r, false);   // guarded
            // the length inside the button's text, its unit with it: " (64 B)" was glued on by hand
            _sendFeature.Text = f > 0 ? L.F("Send feature report ({0} B)", f) : L.T("Send feature report");
            _sendOutput.Text = o > 0 ? L.F("Send output report ({0} B)", o) : L.T("Send output report");
            _sendFeature.Enabled = f > 0; _sendOutput.Enabled = o > 0;
            _rawHex.Enabled = r != null;
        }

        /// <summary>
        /// A controller's report length (IRawReports), guarded as the app guards every driver member:
        /// 0 - the kind is not offered - for one that throws, with a line in the log. The console asked them bare, and so a
        /// throwing driver broke the choice of a controller and the send.
        /// </summary>
        int ReportLength(IRawReports r, bool feature)
        {
            if (r == null) return 0;
            try { return Math.Max(0, feature ? r.FeatureReportLength : r.OutputReportLength); }
            catch (Exception ex) { App.Store.Log("Raw console: the driver could not give its " + (feature ? "feature" : "output") + " report length: " + ex.Message); return 0; }
        }

        /// <summary>
        /// The console's bytes, the report's length long (zeros after the typed ones): hex numbers of one or two digits, each
        /// alone or after "0x", apart by spaces, tabs, line breaks or commas. null - "Invalid input" - for anything else, for
        /// no byte and for more than the length. Every other character counted as a separator, and an
        /// "x" took back a 00 before it: "0O 0C" (the letter O) sent 00 0C, "00 x5" sent 05, "09 g 0D" sent 09 0D and "123"
        /// sent 12 03 - other bytes than the ones typed, on a console whose wrong report can silence a controller.
        /// </summary>
        static byte[] ParseHex(string text, int length)
        {
            if (text == null) return null;
            var bytes = new List<byte>();
            foreach (string part in text.Split(new[] { ' ', '\t', '\r', '\n', ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string digits = part.Length > 2 && part[0] == '0' && (part[1] == 'x' || part[1] == 'X') ? part.Substring(2) : part;
                if (digits.Length > 2) return null;   // "123": not a byte
                foreach (char ch in digits) if (!Uri.IsHexDigit(ch)) return null;   // "0O", "x5", "g", a lone "0x"
                bytes.Add(byte.Parse(digits, NumberStyles.HexNumber, CultureInfo.InvariantCulture));
            }
            if (bytes.Count == 0 || bytes.Count > length) return null;
            var buf = new byte[length];
            bytes.CopyTo(buf, 0);
            return buf;
        }

        /// <summary>Sends the report on a worker thread (a write can take a few ms) and shows what the driver answered.</summary>
        void SendRaw(bool feature)
        {
            if (_sending) return;
            IRawReports target = RawTarget;
            ILightingDevice dev = target as ILightingDevice;
            if (target == null || dev == null) return;
            int length = ReportLength(target, feature);
            if (length <= 0) return;
            byte[] buf = ParseHex(_rawHex.Text, length);
            if (buf == null) { _rawResult.Text = L.F("Invalid input: enter 1..{0} bytes in hex, one or two digits each (0x before one is allowed), separated by spaces.", length); _rawResult.TextColor = Theme.Danger; LayoutSections(); return; }
            _sending = true;
            _rawResult.TextColor = null; _rawResult.Text = L.T("Sending…"); LayoutSections();
            string name = RgbAppContext.NameOf(dev);   // the log's (English, as every log line names a device)
            string shown = ControllerName(dev);        // the result's: the name the list shows
            var head = new StringBuilder();
            for (int i = 0; i < Math.Min(24, buf.Length); i++) head.Append(buf[i].ToString("X2")).Append(' ');
            App.Store.Log("Raw " + name + " " + (feature ? "feature" : "output") + " " + length + " B: " + head.ToString().TrimEnd() + (buf.Length > 24 ? " …" : ""));
            var t = new Thread(delegate()
            {
                bool ok = false; string err = null;
                try { ok = target.SendRaw(feature, buf, out err); } catch (Exception ex) { err = L.Why(ex); }
                // a report of one byte is a text of its own ("Sent 1 bytes")
                string msg = ok ? (length == 1 ? L.F("Sent 1 byte to {1}.", length, shown) : L.F("Sent {0} bytes to {1}.", length, shown)) : L.T("Send failed:") + " " + (err ?? L.T("device unavailable"));
                UiUtil.Invoke(this, delegate
                {
                    _sending = false;
                    _rawResult.TextColor = ok ? (Color?)Theme.Ok : Theme.Danger;
                    _rawResult.Text = msg;
                    LayoutSections();
                });
            });
            t.IsBackground = true; t.Name = "RawSend";
            t.Start();
        }
    }
}
