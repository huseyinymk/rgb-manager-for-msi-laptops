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
using System.IO;
using System.Text;
using System.Threading;
using RgbManagerForMsiLaptops.Ui;
using RgbManagerForMsiLaptops.Core;
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// The EC dump and compare tool (docs/guides/ec-maps.md section 1; Settings › Developers) - the tool form of
    /// the script that found a Fn lock bit. It reads a signal driver's whole memory
    /// (IReadableMemory, READ ONLY - an embedded controller's 256 bytes, say) under a name the user gives the laptop's
    /// state; the user changes one thing - a switch, a mode - and reads again. The two dumps compared show which bytes
    /// changed; reading each state twice shows which bytes change by themselves (a temperature, a counter), so that the
    /// byte that followed the switch stands out (MemoryCompare).
    ///
    /// A byte and the signal it is make an entry of an EC map (EcMapEntry.Suggest): a yes / no signal is its one changed
    /// bit, a number its byte, an enumerated signal the values of the dumps named after its values. The map is an ecMap
    /// package of the driver for the firmware family it was read on - checked by the package rules, installed here or
    /// saved as a file. The dumps and the map stay until the app closes. UI thread only; a read runs on a worker.
    ///
    /// Everything the tool says about signals is the driver's: the signals it offers are the ones the driver
    /// gives (none for a driver that gives none - there was a fallback list, the MSI EC's seven), their values and names
    /// are the ones it declares (ISignalValues), the reason it asks for administrator rights is its Access reason, and
    /// the examples on the page are made of its signals. Until then the texts spoke of Cooler Boost, the Fn lock and MSI
    /// Center's scenarios whatever the memory.
    /// </summary>
    public sealed class EcDumpTool : DialogPanel
    {
        /// <summary>What the tool keeps of a memory between openings: its dumps, the map being made and the state typed last.</summary>
        sealed class Session
        {
            public readonly List<MemoryDump> Dumps = new List<MemoryDump>();
            public EcMapDraft Draft;
            public string State = "";
            /// <summary>The number of the last automatic state name given ("State 3"): the next one is past it (NextLabel).</summary>
            public int AutoNamed;
        }

        static readonly Dictionary<string, Session> _sessions = new Dictionary<string, Session>(StringComparer.Ordinal);

        readonly RgbAppContext _app;
        readonly IReadableMemory _memory;
        readonly string _memoryName;     // its name and size, read once and guarded (MemoryNameOf, MemorySizeOf)
        readonly int _memorySize;
        readonly ISignalDriver _driver;   // the driver behind the memory: whether it can read now (null: a simulated memory)
        // the driver whose signals and values the map names: the memory's own, or - for a simulated memory -
        // the registered driver the map is for (null: none here, and the tool offers no signal)
        readonly ISignalDriver _signalDriver;
        readonly string _driverId;
        readonly Session _session;
        readonly string _firmware;
        // the signals the list offers: the driver's, then the readings made for the map here - and after them, in
        // the list alone, "A reading of its own" (OwnReadingDialog)
        readonly List<string> _signals;
        int _chosen;                     // the signal chosen last: what the list goes back to when that dialog is cancelled
        List<MemoryChange> _changes = new List<MemoryChange>();
        HashSet<int> _restless = new HashSet<int>();
        int _address = -1;               // the byte the entry is made from (-1: none chosen)
        bool _reading, _syncing;
        volatile bool _closing;          // read by the reading worker
        volatile int _readCount;         // bytes read so far (the worker writes, a timer shows it)
        readonly Ui.Timer _progressTimer;

        // the left column: the memory, the reads, the two dumps compared - it scrolls when the window is too short for it
        readonly ScrollHost _leftHost;
        readonly Panel _left;            // the column's content (_leftHost.Content)
        readonly DarkLabel _info, _stateLabel, _progress, _dumpsHead, _beforeLabel, _afterLabel;
        readonly DarkTextBox _state;
        readonly DarkButton _read, _remove, _copyDumps, _saveDumps;
        readonly DarkListView _dumpList;
        readonly DropDown _before, _after;
        // the comparison
        readonly DarkLabel _summary;
        readonly MemoryGrid _grid;
        readonly DarkListView _changeList;
        // the entry and the map's entries
        readonly DarkLabel _entryHead, _signalLabel, _entryText, _mapHead;
        readonly DropDown _signal;
        readonly DarkButton _addEntry;
        readonly DarkListView _entryList;
        readonly IconButton _removeEntry;
        // the map: the strip at the bottom
        readonly Panel _bar;
        readonly DarkLabel _idLabel, _fwLabel, _nameLabel;
        readonly DarkTextBox _mapId, _mapFirmware, _mapName;
        readonly DarkButton _check, _saveFile, _install;

        /// <summary>
        /// A memory's name, guarded as the app guards every driver member (signal-drivers.md,
        /// section 4: a member must not throw, and the app guards every call anyway): "?" for one that throws, with a line in
        /// the log (log null: none). The tool asked MemoryName and MemorySize bare - when it opened (a click on Settings ›
        /// Developers), in its info and report, and ten times a second for its progress line -, and so did Settings' list of
        /// memories: a throwing one broke the opening.
        /// </summary>
        internal static string MemoryNameOf(IReadableMemory m, Action<string> log)
        {
            if (m == null) return "";
            try { return m.MemoryName ?? ""; }
            catch (Exception ex) { if (log != null) log("EC tool: the memory's driver could not give its name: " + ex.Message); return "?"; }
        }

        /// <summary>A memory's size, guarded, as a dump reads it (MemoryDump.Read: 0 .. 65536): 0 for one that throws, with a line in the log.</summary>
        static int MemorySizeOf(IReadableMemory m, Action<string> log)
        {
            if (m == null) return 0;
            try { return Math.Max(0, Math.Min(65536, m.MemorySize)); }
            catch (Exception ex) { if (log != null) log("EC tool: the memory's driver could not give its size: " + ex.Message); return 0; }
        }

        /// <param name="memory">The memory to read (a signal driver of the app, or a simulated one in the shots).</param>
        /// <param name="driverId">The driver the map will need: the driver's own id when null.</param>
        public EcDumpTool(RgbAppContext app, IReadableMemory memory, string driverId)
        {
            _app = app;
            _memory = memory;
            _driver = memory as ISignalDriver;
            _driverId = driverId ?? (_driver != null ? SignalDrivers.SafeId(_driver) : "");
            Title = L.T("EC dump and compare");
            Resizable = true;
            Size = Theme.SZ(1100, 700);
            OkButton = null;   // Enter reads (in the state box) or commits a box
            try { _firmware = memory != null ? memory.MemoryFirmware() : null; } catch { _firmware = null; }
            Action<string> log = delegate(string line) { _app.Store.Log(line); };
            _memoryName = MemoryNameOf(memory, log);   // once, guarded: the opening, the info, the progress and the report use these
            _memorySize = MemorySizeOf(memory, log);
            string key = _driverId + "|" + _memoryName;
            if (!_sessions.TryGetValue(key, out _session)) { _session = new Session(); _sessions[key] = _session; }
            if (_session.Draft == null) _session.Draft = NewDraft();
            _signalDriver = _driver;
            if (_signalDriver == null) foreach (ISignalDriver d in SignalBus.Drivers) if (SignalDrivers.SafeId(d) == _driverId) { _signalDriver = d; break; }
            // the signals the driver gives - and no others: a driver that names none gets none (the fallback
            // was the MSI embedded controller's seven, whatever the memory)
            string[] given = null;
            try { given = _signalDriver != null ? _signalDriver.Signals : null; } catch { }
            _signals = new List<string>(given ?? new string[0]);
            foreach (Reading own in _session.Draft.Own) if (!_signals.Contains(own.Id)) _signals.Add(own.Id);
            string yesNo = FirstOfKind(EcEntryKind.Bit, 0), otherYesNo = FirstOfKind(EcEntryKind.Bit, 1), enumerated = FirstOfKind(EcEntryKind.Values, 0);

            // ---- the left column ----
            _leftHost = new ScrollHost(); Controls.Add(_leftHost);
            _left = _leftHost.Content;
            _info = LeftLabel(""); _info.Dim = true; _info.AutoSize = false; _info.Wrap = true;
            _stateLabel = LeftLabel(L.T("The laptop's state now"));
            // "for example": "Cooler Boost off" alone read as a value already typed. The example is made of the
            // driver's first yes / no signal ("Fan boost off" on MSI's EC), a neutral one without such a signal
            string offExample = yesNo != null ? L.F("{0} off", Word(yesNo)) : L.T("at rest");
            _state = new DarkTextBox(); _state.Placeholder = L.F("for example: {0}", offExample);
            // (the analysis) the two statements below had slipped behind the comment above when it was
            // added at the end of their line: the box was never put on the page, so no read could be named
            _state.Text = _session.State; _left.Controls.Add(_state);
            _state.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { e.Handled = true; e.SuppressKeyPress = true; StartRead(); } };
            // the examples and the values to name reads after are the driver's (its signals, its declared values)
            var examples = new List<string> { "\"" + offExample + "\"" };
            if (otherYesNo != null || yesNo != null) examples.Add("\"" + L.F("{0} on", Word(otherYesNo ?? yesNo)) + "\"");
            string stateHelp = L.F("What the laptop is doing while the memory is read: {0}.", string.Join(", ", examples.ToArray()));
            // one text of the pack with the help before it in it, not a sentence joined by a space
            if (enumerated != null) stateHelp = L.F("{0} Name the reads after the values to map them ({1}: {2}).", stateHelp, L.InSentence(Word(enumerated)), ValueNames(enumerated));
            Explain.Set(_state, L.T("The laptop's state now"), stateHelp);
            _read = new DarkButton(L.T("Read now")); _read.Primary = true; _read.AutoSizeToText = true; _read.Click += delegate { StartRead(); }; _left.Controls.Add(_read);
            // the time in general words: "about 10 ms a byte, two or three seconds" was measured on one
            // laptop's embedded controller (MSI's), and the memory is whichever the driver reads
            Explain.Set(_read, L.T("Read now"), L.T("Reads the whole memory once and keeps it under the state's name. Nothing is written."));
            _progress = LeftLabel(""); _progress.Dim = true; _progress.AutoSize = false; _progress.Wrap = true;
            _dumpsHead = LeftLabel(L.T("Dumps")); _dumpsHead.Dim = true;
            _dumpList = new DarkListView(); _dumpList.ShowGroups = false; _left.Controls.Add(_dumpList);
            Explain.Set(_dumpList, L.T("Dumps"), L.T("The reads of this memory since the app started."));
            _remove = SmallButton(L.T("Remove"), delegate { RemoveDump(); });
            Explain.Set(_remove, L.T("Remove"), L.T("Forgets the dump selected in the list."));
            _copyDumps = SmallButton(L.T("Copy"), delegate { Dialogs.CopyText(this, Title, DumpsText(), L.T("The dumps were copied to the clipboard.")); });
            Explain.Set(_copyDumps, L.T("Copy"), L.T("Copies every read as a hex table."));
            _saveDumps = SmallButton(L.T("Save"), delegate { SaveDumps(); });
            Explain.Set(_saveDumps, L.T("Save"), L.T("Saves the same text into a file."));
            _beforeLabel = LeftLabel(L.T("Before the change")); _beforeLabel.Dim = true;
            _before = new DropDown(); _before.Placeholder = "-"; _before.SelectedIndexChanged += delegate { if (!_syncing) Compare(); }; _left.Controls.Add(_before);
            // without "(Cooler Boost off)" / "(Cooler Boost on)": the MSI EC's switch, whatever the memory
            Explain.Set(_before, L.T("Before the change"), L.T("The read before the change."));
            _afterLabel = LeftLabel(L.T("After the change")); _afterLabel.Dim = true;
            _after = new DropDown(); _after.Placeholder = "-"; _after.SelectedIndexChanged += delegate { if (!_syncing) Compare(); }; _left.Controls.Add(_after);
            Explain.Set(_after, L.T("After the change"), L.T("The read after the change; the table shows it."));

            // ---- the comparison ----
            _summary = new DarkLabel(); _summary.AutoSize = false; _summary.Wrap = true; Controls.Add(_summary);
            _grid = new MemoryGrid(); _grid.EmptyText = L.T("No dump yet."); _grid.SelectedChanged += delegate { SelectAddress(_grid.Selected); }; Controls.Add(_grid);
            Explain.Set(_grid, L.T("The memory"), L.T("The memory after the change. Red: changed between the two. Amber: changes by itself. \"--\": could not be read. Click a byte to use it."));
            _changeList = new DarkListView(); _changeList.ShowGroups = false; Controls.Add(_changeList);
            _changeList.SelectedChanged += delegate
            {
                if (_syncing) return;
                int i = _changeList.SelectedIndex;
                if (i >= 0 && i < _changes.Count) SelectAddress(_changes[i].Address);
            };
            Explain.Set(_changeList, L.T("Changed bytes"), L.T("The bytes that differ between the two reads, the steady ones first."));

            // ---- the entry and the map's entries ----
            _entryHead = new DarkLabel(); _entryHead.Bold = true; Controls.Add(_entryHead);
            _signalLabel = new DarkLabel(); _signalLabel.Text = L.T("Signal"); _signalLabel.Dim = true; Controls.Add(_signalLabel);
            _signal = new DropDown();
            // the first yes / no signal first - the switch one usually looks for first (the fan boost on MSI's EC)
            ListSignals(yesNo != null ? _signals.IndexOf(yesNo) : 0);
            _signal.SelectedIndexChanged += delegate
            {
                if (_signal.SelectedIndex == _signals.Count && _signals.Count > 0) { AddOwnReading(); return; }
                _chosen = _signal.SelectedIndex;
                SyncEntry();
            };
            Controls.Add(_signal);
            Explain.Set(_signal, L.T("Signal"), L.T("What the chosen byte is: a number, a yes / no or one of several values."));
            _addEntry = new DarkButton(L.T("Add to the map")); _addEntry.AutoSizeToText = true; _addEntry.Click += delegate { AddEntry(); }; Controls.Add(_addEntry);
            Explain.Set(_addEntry, L.T("Add to the map"), L.T("Puts the entry shown into the map below - in place of the entry the signal had."));
            _entryText = new DarkLabel(); _entryText.AutoSize = false; _entryText.Wrap = true; _entryText.Mono = true; Controls.Add(_entryText);
            _mapHead = new DarkLabel(); _mapHead.Text = L.T("The map"); _mapHead.Bold = true; Controls.Add(_mapHead);
            _entryList = new DarkListView(); _entryList.ShowGroups = false; Controls.Add(_entryList);
            _entryList.EmptyText = L.T("No entry yet: choose a byte and its signal, then Add to the map.");   // (an empty list says so)
            Explain.Set(_entryList, L.T("The map"), L.T("The signals of the map being made."));
            _removeEntry = new IconButton(ButtonGlyph.Trash, L.T("Remove the entry")); _removeEntry.Click += delegate { RemoveEntry(); }; Controls.Add(_removeEntry);
            Explain.Set(_removeEntry, L.T("Remove the entry"), L.T("Takes the entry selected in the list out of the map."));

            // ---- the map's package: the strip at the bottom ----
            _bar = new Panel(); _bar.BackColor = Theme.Panel; Controls.Add(_bar);
            _idLabel = BarLabel(L.T("Map id")); _nameLabel = BarLabel(L.T("Name"));
            _mapId = MapBox(_bar, delegate { _session.Draft.PackageId = _mapId.Text.Trim(); });
            _mapName = MapBox(_bar, delegate { _session.Draft.Name = _mapName.Text.Trim(); });
            // the firmware is what the map fits: it sits on the map's own row, above its entries
            _fwLabel = new DarkLabel(); _fwLabel.Text = L.T("Firmware"); _fwLabel.Dim = true; Controls.Add(_fwLabel);
            _mapFirmware = MapBox(this, delegate { SetFirmware(_mapFirmware.Text); });
            // with its length, as the LED mapping tool's id boxes: a user learnt it only when refused
            Explain.Set(_mapId, L.T("Map id"), L.F("Its short name: small letters, digits and dashes, at most {0} characters.", PackageValidator.MaxIdLength));
            Explain.Set(_mapFirmware, L.T("Firmware"), L.T("The beginning of the firmware names the map fits, separated by commas."));
            Explain.Set(_mapName, L.T("Name"), L.T("The map's name, as the app shows it."));
            _check = BarButton(L.T("Check"), delegate { CheckMap(); });
            Explain.Set(_check, L.T("Check"), L.T("Checks the map with the rules every package keeps and says what is still missing."));
            _saveFile = BarButton(L.T("Save as file"), delegate { SaveFile(); });
            Explain.Set(_saveFile, L.T("Save as file"), L.T("Saves the map as a .rgbpkg file."));
            _install = BarButton(L.T("Install on this laptop"), delegate { Install(); }); _install.Primary = true;
            Explain.Set(_install, L.T("Install on this laptop"), L.T("Installs the map on this laptop; it is used from the next start."));
            _bar.Resize += delegate { LayoutBar(); };

            _progressTimer = new Ui.Timer();
            _progressTimer.Interval = 100;
            _progressTimer.Tick += delegate { ShowProgress(); };

            FillInfo();
            SyncDumps();
            SelectDefaultPair();
            Compare();
            SyncMap();
        }

        DarkLabel LeftLabel(string text) { var l = new DarkLabel(); l.Text = text; _left.Controls.Add(l); return l; }

        DarkButton SmallButton(string text, EventHandler click)
        {
            var b = new DarkButton(text); b.Small = true; b.AutoSizeToText = true; b.Click += click;
            _left.Controls.Add(b);
            return b;
        }

        DarkLabel BarLabel(string text) { var l = new DarkLabel(); l.Text = text; l.Dim = true; _bar.Controls.Add(l); return l; }

        DarkButton BarButton(string text, EventHandler click)
        {
            var b = new DarkButton(text); b.AutoSizeToText = true; b.Click += click;
            _bar.Controls.Add(b);
            return b;
        }

        /// <summary>A box of the map whose edit counts when it is done: Enter, or leaving the box.</summary>
        DarkTextBox MapBox(Control parent, Action done)
        {
            var t = new DarkTextBox();
            t.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { e.Handled = true; e.SuppressKeyPress = true; done(); SyncMap(); } };
            t.Leave += delegate { if (!_syncing) done(); };
            parent.Controls.Add(t);
            return t;
        }

        /// <summary>A signal as the list names it: "Fan boost (coolerBoost)"; a reading of the map's own by its name alone - its id is made from it, and the two did not fit the box.</summary>
        string SignalTitle(string signal) { return _session.Draft.OwnOf(signal) != null ? Word(signal) : Word(signal) + " (" + signal + ")"; }

        string SelectedSignal { get { int i = _signal.SelectedIndex; return i >= 0 && i < _signals.Count ? _signals[i] : ""; } }

        /// <summary>The list of signals with its last line, "A reading of its own", and the one chosen (no list where the driver gives nothing).</summary>
        void ListSignals(int select)
        {
            List<string> names = _signals.ConvertAll(SignalTitle);
            if (names.Count > 0) names.Add(L.T("A reading of its own"));
            _signal.Items = names.ToArray();
            _chosen = select;
            _signal.SetSelectedIndexSilent(select);
        }

        /// <summary>"A reading of its own": the dialog asks what it is, and the list has it from then on, chosen; cancelled, the list goes back to the signal it had.</summary>
        void AddOwnReading()
        {
            _signal.SetSelectedIndexSilent(_chosen);
            AddOwn(OwnReadingDialog.Show(FindForm(), _signals));
        }

        void AddOwn(Reading r)
        {
            if (r == null) return;
            _session.Draft.Own.Add(r);
            _signals.Add(r.Id);
            ListSignals(_signals.Count - 1);
            SyncEntry();
        }

        /// <summary>The values the driver declares for one of its signals (the scenario's), or a reading of the map's own has; null for a signal without.</summary>
        SignalValue[] ValuesOf(string signal)
        {
            Reading own = _session.Draft.OwnOf(signal);
            return own != null ? own.Values : SignalBus.ValuesOf(_signalDriver, signal);
        }

        /// <summary>The n-th offered signal of a kind (0 = the first), or null: the page's examples are made of them.</summary>
        string FirstOfKind(EcEntryKind kind, int n)
        {
            foreach (string s in _signals)
                if (EcMapEntry.KindOf(s, ValuesOf(s), _session.Draft.OwnOf(s)) == kind && n-- == 0) return s;
            return null;
        }

        /// <summary>
        /// A signal's word with a capital, for an example state ("Fan boost", "Fn lock"). L.Sentence
        /// does exactly that - the first letter by the language's rules -; the hand-made copy here was the duplicate the
        /// analysis named.
        /// </summary>
        string Word(string signal)
        {
            Reading own = _session.Draft.OwnOf(signal);   // one made here has its name from the map alone
            return own != null ? own.NameIn(L.Code) : L.Sentence(SettingsPage.SignalWord(signal));
        }

        /// <summary>A signal's values as the driver's package names them in the language in use: "Extreme Performance, Balanced, …".</summary>
        string ValueNames(string signal)
        {
            var names = new List<string>();
            SignalValue[] values = ValuesOf(signal);
            if (values != null) foreach (SignalValue v in values) names.Add(v.NameIn(L.Code));
            return string.Join(", ", names.ToArray());
        }

        // ------------------------------------------------------------------ the map

        /// <summary>
        /// The firmware family the memory's driver reads in the firmware this memory was read on, "" when it gives none
        /// (IFirmwareFamily: the engine guessed it with MSI's rule whatever the driver).
        /// </summary>
        string FirmwareFamily()
        {
            var f = _memory as IFirmwareFamily;
            if (f == null) return "";
            try { return f.FirmwareFamily(_firmware) ?? ""; } catch { return ""; }
        }

        /// <summary>A new map for this memory: the driver it needs, the firmware family it was read on, an id and a name from them.</summary>
        EcMapDraft NewDraft()
        {
            var d = new EcMapDraft();
            d.DriverId = _driverId;
            Package dp = _app.Packages.Find(_driverId);
            d.DriverMinVersion = dp != null && dp.Version.Length > 0 ? dp.Version : "1.0.0";
            string prefix = FirmwareFamily();
            if (prefix.Length > 0) d.Firmware.Add(prefix);
            MachineIdentity m = _app.Machine;
            string product = m != null ? m.Product.Trim() : "";
            d.PackageId = EcMapDraft.SuggestId(prefix);
            d.Name = EcMapDraft.SuggestName(prefix, product);
            var desc = new StringBuilder("Made with the EC dump tool of " + Installer.AppName + " " + Installer.Version);   // the app's name from its one constant
            if (m != null && (product.Length > 0 || m.Board.Length > 0)) desc.Append(" on ").Append(product.Length > 0 ? product : m.Board).Append(m.Board.Length > 0 && product.Length > 0 ? " (" + m.Board + ")" : "");
            if (!string.IsNullOrEmpty(_firmware)) desc.Append(", firmware ").Append(_firmware);
            desc.Append(", ").Append(DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).Append('.');
            d.Description = desc.ToString();
            return d;
        }

        void SetFirmware(string text)
        {
            EcMapDraft d = _session.Draft;
            d.Firmware.Clear();
            foreach (string part in (text ?? "").Split(',')) if (part.Trim().Length > 0) d.Firmware.Add(part.Trim());
        }

        /// <summary>The boxes and the entry list follow the map (a box being typed in keeps its text).</summary>
        void SyncMap()
        {
            EcMapDraft d = _session.Draft;
            _syncing = true;
            try
            {
                if (!_mapId.Focused) _mapId.Text = d.PackageId;
                if (!_mapName.Focused) _mapName.Text = d.Name;
                if (!_mapFirmware.Focused) _mapFirmware.Text = string.Join(", ", d.Firmware.ToArray());
                var items = new List<ListItem>();
                foreach (EcMapEntry e in d.Entries) items.Add(new ListItem(EntryText(e), SignalTitle(e.Signal), e, null));
                int sel = _entryList.SelectedIndex;
                _entryList.SetItems(items);
                // an entry is always the selected one: with none, the trash button was on and a click on it did nothing
                _entryList.SetSelectedIndexSilent(sel >= 0 && sel < items.Count ? sel : items.Count - 1);
                _removeEntry.Enabled = items.Count > 0;
            }
            finally { _syncing = false; }
        }

        /// <summary>
        /// An entry as the map's list shows it: "coolerBoost: 0x98 bit 7 (on = 1)" - and "(not
        /// verified)" after an entry made from a byte that did not change between the two dumps (its "verified": false).
        /// </summary>
        static string EntryText(EcMapEntry e) { return e.Describe() + (e.Verified ? "" : " " + L.T("(not verified)")); }

        void AddEntry()
        {
            EcMapEntry e = CurrentEntry();
            if (e == null) return;
            EcMapDraft d = _session.Draft;
            d.Set(e);
            // a map without its firmware yet: the one this memory was read on
            string prefix = FirmwareFamily();
            if (d.Firmware.Count == 0 && prefix.Length > 0) d.Firmware.Add(prefix);
            _app.Store.Log("EC dump tool: map entry " + e.Describe() + (e.Verified ? "" : " (not verified)"));
            SyncMap();
            _entryList.SelectByTag(e, false);   // the entry just added, as the dump just read (ReadDone)
            SyncEntry();
        }

        void RemoveEntry()
        {
            int i = _entryList.SelectedIndex;
            EcMapDraft d = _session.Draft;
            if (i < 0 || i >= d.Entries.Count) return;
            d.Entries.RemoveAt(i);
            SyncMap();
            SyncEntry();
        }

        /// <summary>The map's problems: the tool's own sentences (translated), then the package rules' (English, with the ids).</summary>
        List<string> MapProblems()
        {
            EcMapDraft d = _session.Draft;
            d.PackageId = _mapId.Text.Trim(); d.Name = _mapName.Text.Trim(); SetFirmware(_mapFirmware.Text);
            var errors = new List<string>();
            foreach (Sentence p in d.Problems()) errors.Add(L.T(p));   // the draft's sentences through the pack
            if (errors.Count == 0) errors.AddRange(d.Validate(_app.Packages));
            return errors;
        }

        void CheckMap()
        {
            List<string> errors = MapProblems();
            EcMapDraft d = _session.Draft;
            if (errors.Count > 0) { Dialogs.Message(FindForm(), L.T("Check"), L.T("The map cannot be saved yet:") + L.Bullets(errors, 8)); return; }
            // the count with its word (L.Count), not "signal(s)"
            Dialogs.Message(FindForm(), L.T("Check"), L.F("{0} is ready: {1} for the firmware {2}.", d.Name, L.Count(d.Entries.Count, "1 signal", "{0} signals"), string.Join(", ", d.Firmware.ToArray())));
        }

        void SaveFile()
        {
            string title = L.T("Save as file");
            List<string> errors = MapProblems();
            if (errors.Count > 0) { Dialogs.Message(FindForm(), title, L.T("The map cannot be saved yet:") + L.Bullets(errors, 8)); return; }
            Package p;
            try { p = _session.Draft.ToPackage(); }
            catch (Exception ex) { Dialogs.Message(FindForm(), title, L.T("The package could not be exported:") + " " + L.Why(ex)); return; }
            HardwareFlows.Export(FindForm(), _app, p, title, p.Name, "EC dump tool");
        }

        void Install()
        {
            string title = L.T("Install on this laptop");
            List<string> errors = MapProblems();
            if (errors.Count > 0) { Dialogs.Message(FindForm(), title, L.T("The map cannot be saved yet:") + L.Bullets(errors, 8)); return; }
            EcMapDraft d = _session.Draft;
            PackageImport r = PackageImport.FromFiles(d.Files(), _app.Packages);
            if (!HardwareFlows.Install(FindForm(), _app, title, r, d.Name, L.T("The package cannot be installed:"))) return;
            _app.Store.Log("EC dump tool: " + d.PackageId + " " + d.Version + " installed (" + d.Entries.Count + " signal(s), firmware " + string.Join(", ", d.Firmware.ToArray()) + ")");
            HardwareFlows.OfferRestart(this, title, L.F("{0} was installed: the embedded controller's readings use it from the next start. Restart the app now?", d.Name), delegate { DialogResult = DialogResult.OK; Close(); });
        }

        // ------------------------------------------------------------------ reading

        void FillInfo()
        {
            var sb = new StringBuilder();
            Package dp = _app.Packages.Find(_driverId);
            sb.Append(dp != null ? dp.DisplayName(L.Code) : _driverId);
            if (_memory != null) sb.Append("\r\n").Append(L.F("{0}, {1} bytes, read only.", _memoryName, _memorySize));
            sb.Append("\r\n").Append(L.T("Firmware:")).Append(' ').Append(string.IsNullOrEmpty(_firmware) ? L.T("not read") : _firmware);
            var maps = MapsFor(_firmware);
            sb.Append("\r\n").Append(maps.Count > 0 ? L.F("EC maps for it: {0}", string.Join(", ", maps.ToArray())) : L.T("No EC map of the app fits it yet."));
            _info.Text = sb.ToString();
        }

        /// <summary>The ids of the EC map packages of this driver that fit a firmware (their "firmware" texts start it).</summary>
        List<string> MapsFor(string firmware)
        {
            var ids = new List<string>();
            if (string.IsNullOrEmpty(firmware)) return ids;
            foreach (Package p in _app.Packages.OfType(PackageTypes.EcMap))
            {
                if (p.RequiresDriver != _driverId) continue;
                List<object> fw = PackageJson.GetArray(p.Manifest, "firmware");
                if (fw == null) continue;
                foreach (object o in fw)
                {
                    var f = o as string;
                    if (!string.IsNullOrEmpty(f) && firmware.StartsWith(f, StringComparison.OrdinalIgnoreCase)) { ids.Add(p.Id); break; }
                }
            }
            return ids;
        }

        /// <summary>
        /// Reads the whole memory on a worker. A driver that needs rights the app does not have (Access says NeedsAdmin)
        /// is not asked: the app offers to switch to administrator mode, with the driver's own reason (a fixed
        /// sentence about MSI's channel until then - the driver's reason was read and thrown away).
        /// </summary>
        void StartRead()
        {
            if (_reading || _memory == null) return;
            if (_driver != null && !Installer.IsElevated)
            {
                string why;
                SignalAccess access = SignalDrivers.AccessOf(_driver, out why);   // the reason in the pages' language where the driver's package gives it
                if (access == SignalAccess.NeedsAdmin)
                {
                    MainForm mf = FindForm() as MainForm;
                    if (mf != null && mf.OfferAdministratorMode(this, why))
                    {
                        DialogResult = DialogResult.Cancel;
                        Close();
                    }
                    return;
                }
            }
            int auto;
            string label = NextLabel(out auto);
            _session.State = _state.Text;
            _reading = true;
            _readCount = 0;
            _progress.TextColor = null;
            ShowProgress();
            SyncButtons();
            _progressTimer.Start();
            IReadableMemory memory = _memory;
            var t = new Thread(delegate()
            {
                MemoryDump d = null;
                string err = null;
                try { d = MemoryDump.Read(memory, label, delegate(int n) { _readCount = n; }, delegate { return _closing; }); }
                catch (Exception ex) { err = L.Why(ex); }
                if (_closing) return;
                UiUtil.Invoke(this, delegate { ReadDone(d, err, auto); });
            });
            t.IsBackground = true;
            t.Name = "EcDump";
            t.Start();
        }

        /// <summary>
        /// The state's name for the next read: the box's text, or an automatic "State N" when it is empty (auto = N; 0 for a
        /// typed name). N is past the last automatic name this session gave - a removed dump does not
        /// give its number back - and past a dump named so by hand. It was the number of dumps + 1: after "State 1",
        /// "State 2" and the first one removed, the next read was "State 2" again, and the comparison, which takes two dumps
        /// of one name for one state read twice, called the byte the switch had changed "changes by itself".
        /// </summary>
        string NextLabel(out int auto)
        {
            string label = _state.Text.Trim();
            auto = 0;
            if (label.Length > 0) return label;
            int n = _session.AutoNamed + 1;
            while (_session.Dumps.Exists(d => MemoryCompare.StateKey(d.Label) == MemoryCompare.StateKey(AutoName(n)))) n++;
            auto = n;
            return AutoName(n);
        }

        static string AutoName(int n) { return L.F("State {0}", n); }

        void ShowProgress()
        {
            if (!_reading) return;
            int size = _memorySize;
            _progress.Text = L.F("Reading… {0} of {1} bytes", _readCount, size);
            LayoutAll();
        }

        /// <summary>A read is over: its dump is kept (not when nothing could be read). auto = the number of its automatic name (NextLabel), 0 for a typed one.</summary>
        void ReadDone(MemoryDump d, string err, int auto)
        {
            _reading = false;
            _progressTimer.Stop();
            if (d == null || d.Unread == d.Bytes.Length)
            {
                // nothing to keep: a dump without a byte says only that the memory did not answer
                string why = err ?? (d != null && d.Error.Length > 0 ? d.Error : L.T("no answer"));
                _progress.Text = L.T("The memory could not be read:") + " " + why;
                _progress.TextColor = Theme.Danger;
                _app.Store.Log("EC dump tool: the read failed - " + why);
                SyncButtons();
                LayoutAll();
                return;
            }
            _session.Dumps.Add(d);
            if (auto > _session.AutoNamed) _session.AutoNamed = auto;
            _app.Store.Log("EC dump tool: \"" + d.Label + "\" read in " + d.Seconds.ToString("0.00", CultureInfo.InvariantCulture) + " s" + (d.Unread > 0 ? ", " + d.Unread + " byte(s) not read (" + d.Error + ")" : ""));
            // the language's decimal mark: "0,4 sn'de okundu", not "0.4". The bytes
            // not read with their word (L.Count, not "byte(s)"), in one text of the pack with the time - joined by a space before
            string secs = L.Num(d.Seconds, "0.0");
            _progress.Text = d.Unread > 0 ? L.F("Read in {0} s. {1} could not be read.", secs, L.Count(d.Unread, "1 byte", "{0} bytes")) : L.F("Read in {0} s.", secs);
            _progress.TextColor = d.Unread > 0 ? (Color?)Theme.Warn : null;
            SyncDumps();
            _dumpList.SetSelectedIndexSilent(_session.Dumps.Count - 1);   // the dump just read
            SelectDefaultPair();
            Compare();
        }

        void RemoveDump()
        {
            int i = _dumpList.SelectedIndex;
            if (_reading || i < 0 || i >= _session.Dumps.Count) return;
            MemoryDump b = DumpAt(_before.SelectedIndex), a = DumpAt(_after.SelectedIndex);
            _session.Dumps.RemoveAt(i);
            SyncDumps();
            // the pair compared keeps its dumps where they are still there
            _syncing = true;
            try
            {
                _before.SetSelectedIndexSilent(b != null ? _session.Dumps.IndexOf(b) : -1);
                _after.SetSelectedIndexSilent(a != null ? _session.Dumps.IndexOf(a) : -1);
            }
            finally { _syncing = false; }
            if (_after.SelectedIndex < 0) SelectDefaultPair();
            Compare();
        }

        MemoryDump DumpAt(int i) { return i >= 0 && i < _session.Dumps.Count ? _session.Dumps[i] : null; }

        /// <summary>The list and the two choosers follow the dumps.</summary>
        void SyncDumps()
        {
            var items = new List<ListItem>();
            var names = new string[_session.Dumps.Count];
            for (int i = 0; i < _session.Dumps.Count; i++)
            {
                MemoryDump d = _session.Dumps[i];
                string sub = "#" + (i + 1) + " · " + d.Taken.ToString("HH:mm:ss", CultureInfo.InvariantCulture) + " · " + L.Num(d.Seconds, "0.0", "s");
                if (d.Unread > 0) sub += " · " + L.F("{0} not read", d.Unread);
                items.Add(new ListItem(d.Label, sub, d, null));
                names[i] = "#" + (i + 1) + "  " + d.Label;
            }
            _syncing = true;
            try
            {
                int sel = _dumpList.SelectedIndex;
                _dumpList.SetItems(items);
                _dumpList.SetSelectedIndexSilent(sel >= 0 && sel < items.Count ? sel : items.Count - 1);
                int b = _before.SelectedIndex, a = _after.SelectedIndex;
                _before.Items = names; _after.Items = names;
                _before.SetSelectedIndexSilent(b < names.Length ? b : -1);
                _after.SetSelectedIndexSilent(a < names.Length ? a : -1);
            }
            finally { _syncing = false; }
            SyncButtons();
        }

        /// <summary>The newest dump after the change, and before it the newest earlier one of another state (or simply the one before).</summary>
        void SelectDefaultPair()
        {
            int n = _session.Dumps.Count;
            int after = n - 1, before = -1;
            if (after >= 0)
            {
                string k = MemoryCompare.StateKey(_session.Dumps[after].Label);
                for (int i = after - 1; i >= 0; i--)
                    if (MemoryCompare.StateKey(_session.Dumps[i].Label) != k) { before = i; break; }
                if (before < 0 && after > 0) before = after - 1;
            }
            _syncing = true;
            try { _before.SetSelectedIndexSilent(before); _after.SetSelectedIndexSilent(after); }
            finally { _syncing = false; }
        }

        void SyncButtons()
        {
            _read.Enabled = !_reading && _memory != null;
            _remove.Enabled = !_reading && _session.Dumps.Count > 0;
            _copyDumps.Enabled = _saveDumps.Enabled = _session.Dumps.Count > 0;
            _state.Enabled = !_reading;
        }

        // ------------------------------------------------------------------ the comparison

        void Compare()
        {
            MemoryDump b = DumpAt(_before.SelectedIndex), a = DumpAt(_after.SelectedIndex);
            _restless = MemoryCompare.Restless(_session.Dumps);
            _changes = b != null && a != null ? MemoryCompare.Changes(b, a, _session.Dumps) : new List<MemoryChange>();
            MemoryCompare.Sort(_changes);
            _grid.ShowDump(a ?? b, _changes, _restless);
            _summary.Text = SummaryText(b, a);
            var items = new List<ListItem>();
            foreach (MemoryChange c in _changes)
            {
                var it = new ListItem(EcMapEntry.Hex(c.Address) + "   " + MemoryDump.Hex2(c.Before) + " → " + MemoryDump.Hex2(c.After), ChangeNote(c), c, null);
                it.Muted = c.Restless;
                items.Add(it);
            }
            _syncing = true;
            try
            {
                _changeList.SetItems(items);
                _changeList.SetSelectedIndexSilent(IndexOfChange(_address));
            }
            finally { _syncing = false; }
            if (_address >= 0 && (a ?? b) == null) _address = -1;
            _grid.Selected = _address;
            SyncEntry();
            LayoutAll();
        }

        static string ChangeNote(MemoryChange c)
        {
            int n = 0;
            for (int x = c.Bits; x != 0; x &= x - 1) n++;
            string bits = c.SingleBit >= 0 ? L.F("bit {0}", c.SingleBit) : L.F("{0} bits", n);
            return bits + " · " + (c.Steady ? L.T("steady") : c.Restless ? L.T("changes by itself") : L.T("seen once"));
        }

        string SummaryText(MemoryDump b, MemoryDump a)
        {
            if (_session.Dumps.Count == 0)
                // "one thing" without MSI's examples (Cooler Boost, the Fn lock, the scenario): the signals are the driver's
                return L.T("Name the state and read the memory; change one thing on the laptop, name the new state and read again. The bytes that changed turn red.");
            if (b == null || a == null) return L.T("Change one thing on the laptop, name the new state and read again.");
            if (ReferenceEquals(a, b)) return L.T("Choose two different dumps.");
            if (_changes.Count == 0) return L.T("Nothing changed between the two dumps.");
            int steady = 0, once = 0, restless = 0;
            foreach (MemoryChange c in _changes) { if (c.Steady) steady++; else if (c.Restless) restless++; else once++; }
            // only the kinds there are: "2 bytes changed: 1 steady, 1 by itself."
            var parts = new List<string>();
            if (steady > 0) parts.Add(L.F("{0} steady", steady));
            if (once > 0) parts.Add(L.F("{0} seen once", once));
            if (restless > 0) parts.Add(L.F("{0} changing by itself", restless));
            // the count with its word (L.Count, not "byte(s)"), the kinds and the advice in one text of
            // the pack each: the label, the list and the advice were joined with spaces by hand
            string bytes = L.Count(_changes.Count, "1 byte", "{0} bytes"), kinds = string.Join(", ", parts.ToArray());
            return steady == 0 && once > 0
                ? L.F("{0} changed: {1}. Read each state twice to tell the steady ones from the restless ones.", bytes, kinds)
                : L.F("{0} changed: {1}.", bytes, kinds);
        }

        int IndexOfChange(int address)
        {
            for (int i = 0; i < _changes.Count; i++) if (_changes[i].Address == address) return i;
            return -1;
        }

        MemoryChange ChangeAt(int address) { int i = IndexOfChange(address); return i >= 0 ? _changes[i] : null; }

        void SelectAddress(int address)
        {
            _address = address;
            _grid.Selected = address;
            _syncing = true;
            try { _changeList.SetSelectedIndexSilent(IndexOfChange(address)); }
            finally { _syncing = false; }
            SyncEntry();
            LayoutAll();
        }

        // ------------------------------------------------------------------ the entry

        /// <summary>The entry the chosen byte and signal make, or null (SyncEntry says why).</summary>
        EcMapEntry CurrentEntry()
        {
            string why;
            return CurrentEntry(out why);
        }

        EcMapEntry CurrentEntry(out string why)
        {
            why = null;
            string signal = SelectedSignal;
            MemoryDump b = DumpAt(_before.SelectedIndex), a = DumpAt(_after.SelectedIndex) ?? b;
            // a driver that gives no signal has nothing to map: say so instead of asking for a choice there is not
            if (_signals.Count == 0) { why = L.T("The memory's driver gives no signal: there is nothing to map."); return null; }
            if (_address < 0 || a == null || signal.Length == 0) { why = L.T("Click a changed byte - in the table or in the list - and choose the signal it is."); return null; }
            SignalValue[] values = ValuesOf(signal);
            Reading own = _session.Draft.OwnOf(signal);
            EcEntryKind kind = EcMapEntry.KindOf(signal, values, own);
            MemoryChange c = ChangeAt(_address);
            if (c == null)
            {
                // a byte that did not change: a number or the scenario can still live there, a yes / no signal cannot be told
                if (kind == EcEntryKind.Bit) { why = L.T("This byte did not change between the two dumps: a yes / no signal is found by the one bit that changes."); return null; }
                c = new MemoryChange();
                c.Address = _address; c.Before = b != null ? b.At(_address) : a.At(_address); c.After = a.At(_address);
            }
            // the dumps go to the engine as they are: a value's names in every language its driver's package
            // gives ("Sessiz") are the value's (SignalValue.IsCalled) - the tool translated MSI Center's names itself until then
            Sentence engineWhy;
            EcMapEntry e = EcMapEntry.Suggest(signal, c, _session.Dumps, values, out engineWhy, own);
            if (e != null) return e;
            // the engine's sentence through the pack - the tool wrote the bit and the values sentences a
            // second time; a values sentence gets the values by the names the driver's package gives them in the language in
            // use (the engine has their English names alone: its one place, {0}, is theirs)
            why = kind == EcEntryKind.Values && engineWhy != null ? L.F(engineWhy.Format, ValueNames(signal)) : L.T(engineWhy);
            return null;
        }

        void SyncEntry()
        {
            string why;
            EcMapEntry e = CurrentEntry(out why);
            _entryHead.Text = _address >= 0 ? L.F("Map entry for {0}", EcMapEntry.Hex(_address)) : L.T("Map entry");
            bool inMap = false;
            if (e != null)
            {
                string text = "\"" + e.Signal + "\": " + Compact(e.ToManifest());
                EcMapEntry had = _session.Draft.Find(e.Signal);
                // the same entry again changes nothing: say so instead of offering to replace it with itself
                inMap = had != null && Compact(had.ToManifest()) == Compact(e.ToManifest());
                if (inMap) text += "\r\n" + L.T("The map has this entry.");
                else if (had != null) text += "\r\n" + L.F("Replaces {0} in the map.", had.Describe());
                _entryText.Mono = true;   // the entry as package.json writes it
                _entryText.Text = text;
                _entryText.TextColor = null;
            }
            else
            {
                _entryText.Mono = false;  // a sentence: what to do, or why there is no entry
                _entryText.Text = why ?? "";
                _entryText.TextColor = Theme.TextDim;
            }
            _addEntry.Enabled = e != null && !inMap;
            LayoutAll();
        }

        /// <summary>A map entry on one line, as package.json writes its values: { "address": "0x98", "bit": 7, "on": 1, "verified": true }.</summary>
        static string Compact(object o)
        {
            var d = o as Dictionary<string, object>;
            if (d != null)
            {
                var parts = new List<string>();
                foreach (KeyValuePair<string, object> kv in d) parts.Add("\"" + kv.Key + "\": " + Compact(kv.Value));
                return "{ " + string.Join(", ", parts.ToArray()) + " }";
            }
            var l = o as List<object>;
            if (l != null)
            {
                var parts = new List<string>();
                foreach (object x in l) parts.Add(Compact(x));
                return "[" + string.Join(", ", parts.ToArray()) + "]";
            }
            if (o is bool) return (bool)o ? "true" : "false";
            if (o is string) return "\"" + ((string)o).Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
            return Convert.ToString(o, CultureInfo.InvariantCulture);
        }

        // ------------------------------------------------------------------ the dumps as text

        /// <summary>Every dump as a hex table, the memory's firmware first and the compared pair's changes last (English: for a message or an issue).</summary>
        string DumpsText()
        {
            var sb = new StringBuilder();
            sb.AppendLine("EC dump tool - " + Installer.AppName + " " + Installer.Version + ", " + DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
            sb.AppendLine("Driver: " + _driverId + "; memory: " + (_memory != null ? _memoryName + ", " + _memorySize + " bytes" : "-") + "; firmware: " + (_firmware ?? "not read"));
            MachineIdentity m = _app.Machine;
            if (m != null) sb.AppendLine("Machine: " + m);
            sb.AppendLine();
            for (int i = 0; i < _session.Dumps.Count; i++)
            {
                MemoryDump d = _session.Dumps[i];
                sb.AppendLine("#" + (i + 1) + " " + d.Label + " - " + d.Taken.ToString("HH:mm:ss", CultureInfo.InvariantCulture) + ", " + d.Seconds.ToString("0.00", CultureInfo.InvariantCulture) + " s" + (d.Unread > 0 ? ", " + d.Unread + " not read (" + d.Error + ")" : ""));
                sb.Append(d.HexTable());
                sb.AppendLine();
            }
            MemoryDump b = DumpAt(_before.SelectedIndex), a = DumpAt(_after.SelectedIndex);
            if (b != null && a != null && !ReferenceEquals(a, b))
            {
                sb.AppendLine("Changes from #" + (_session.Dumps.IndexOf(b) + 1) + " " + b.Label + " to #" + (_session.Dumps.IndexOf(a) + 1) + " " + a.Label + ":");
                if (_changes.Count == 0) sb.AppendLine("  none");
                foreach (MemoryChange c in _changes)
                    sb.AppendLine("  " + EcMapEntry.Hex(c.Address) + ": " + MemoryDump.Hex2(c.Before) + " -> " + MemoryDump.Hex2(c.After) + (c.SingleBit >= 0 ? " (bit " + c.SingleBit + ")" : "") + (c.Steady ? ", steady" : c.Restless ? ", changes by itself" : ", seen once"));
            }
            if (_session.Draft.Entries.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("Map entries:");
                foreach (EcMapEntry e in _session.Draft.Entries) sb.AppendLine("  " + e.Describe() + (e.Verified ? "" : " (not verified)"));
            }
            return sb.ToString().TrimEnd();
        }

        void SaveDumps()
        {
            string file = Dialogs.SaveFile(FindForm(), L.T("Save"), L.T("Text"), ".txt", "ec-dumps-" + DateTime.Now.ToString("yyyyMMdd-HHmm", CultureInfo.InvariantCulture) + ".txt");
            if (file == null) return;
            try
            {
                File.WriteAllText(file, DumpsText().Replace("\r\n", "\n").Replace("\n", "\r\n"), new UTF8Encoding(false));
                _app.Store.Log("EC dump tool: dumps saved to " + file);
                Dialogs.Message(FindForm(), L.T("Save"), L.F("{0} was saved to\r\n{1}", L.T("The dumps"), file));
            }
            catch (Exception ex) { Dialogs.Message(FindForm(), L.T("Save"), L.T("The file could not be saved:") + " " + L.Why(ex)); }
        }

        // ------------------------------------------------------------------ the page

        protected override void OnResize(EventArgs e) { base.OnResize(e); LayoutAll(); }

        protected override void OnShownDialog() { LayoutAll(); }

        void LayoutAll()
        {
            if (_leftHost == null || _bar == null || _entryList == null) return;
            int w = ClientSize.Width, h = ClientSize.Height;
            if (w < 300 || h < 200) return;
            int pad = Theme.S(16), gap = Theme.S(8), barH = Theme.S(48), lw = Theme.S(300);
            _bar.SetBounds(0, h - barH, w, barH);
            LayoutBar();

            // the left column: the memory, the state and the read, the dumps (they take the room left), the list's
            // buttons and the pair at the bottom. The list keeps at least 60 px, and when the column
            // is too short for that the column scrolls: it grew over its own buttons at the smallest window (the list gave
            // itself its 60 px whatever room was left under the buttons placed from the bottom up)
            _leftHost.SetBounds(0, 0, lw, h - barH);
            int iw = _leftHost.ContentWidth - pad - Theme.S(4), y = Theme.S(4);   // the scroll bar's lane is the column's right margin
            _info.SetBounds(pad, y, iw, UiUtil.MeasureWrap(_info.Text, Theme.Body, iw).Height + Theme.S(4)); y = _info.Bottom + Theme.S(10);
            _stateLabel.Location = new Point(pad, y); y = _stateLabel.Bottom + Theme.S(4);
            _state.SetBounds(pad, y, iw, _state.Height); y = _state.Bottom + gap;
            _read.Location = new Point(pad, y);
            int px = _read.Right + Theme.S(10), pw = Math.Max(Theme.S(40), pad + iw - px);
            int ph = UiUtil.MeasureWrap(_progress.Text, Theme.Body, pw).Height + Theme.S(4);
            _progress.SetBounds(px, y + Math.Max(0, (_read.Height - ph) / 2), pw, ph);
            y = Math.Max(_read.Bottom, _progress.Bottom) + Theme.S(12);
            _dumpsHead.Location = new Point(pad, y); y = _dumpsHead.Bottom + Theme.S(4);
            // what stands under the list: its buttons, then the pair's two choosers with their labels
            int under = gap + _remove.Height + Theme.S(12) + _beforeLabel.Height + Theme.S(4) + _before.Height + gap + _afterLabel.Height + Theme.S(4) + _after.Height + pad;
            _dumpList.SetBounds(pad, y, iw, Math.Max(Theme.S(60), _leftHost.ClientSize.Height - y - under));
            y = _dumpList.Bottom + gap;
            _remove.Location = new Point(pad, y);
            _copyDumps.Location = new Point(_remove.Right + gap, y);
            _saveDumps.Location = new Point(_copyDumps.Right + gap, y);
            y = _remove.Bottom + Theme.S(12);
            _beforeLabel.Location = new Point(pad, y); y = _beforeLabel.Bottom + Theme.S(4);
            _before.SetBounds(pad, y, iw, _before.Height); y = _before.Bottom + gap;
            _afterLabel.Location = new Point(pad, y); y = _afterLabel.Bottom + Theme.S(4);
            _after.SetBounds(pad, y, iw, _after.Height);
            _left.Height = _after.Bottom + pad;
            _leftHost.UpdateScroll();

            // the right side: the summary, the table and the changed bytes beside it, the entry, the map's entries
            int x = lw + gap, rw = Math.Max(Theme.S(300), w - x - pad);
            y = Theme.S(4);
            int sh = UiUtil.MeasureWrap(_summary.Text, Theme.Body, rw).Height + Theme.S(4);
            _summary.SetBounds(x, y, rw, sh); y = _summary.Bottom + gap;
            // the entry block and the map's entries need their room below the table: the table shrinks before they do
            int entryH = Theme.S(28) + gap + EntryTextHeight(rw) + Theme.S(12);
            int mapH = Math.Max(_mapHead.Height, _mapFirmware.Height) + Theme.S(4) + Theme.S(84);
            int avail = h - barH - pad - y - entryH - mapH - Theme.S(12);
            Size nat = MemoryGrid.NaturalSize;
            int gh = Math.Max(Theme.S(150), Math.Min(nat.Height, avail));
            int gw = Math.Min(nat.Width * gh / Math.Max(1, nat.Height), rw - Theme.S(160));
            gh = gw * nat.Height / Math.Max(1, nat.Width);
            _grid.SetBounds(x, y, gw, gh);
            _changeList.SetBounds(_grid.Right + gap, y, Math.Max(Theme.S(120), x + rw - _grid.Right - gap), gh);
            y = _grid.Bottom + Theme.S(12);
            _entryHead.Location = new Point(x, y + (Theme.S(28) - _entryHead.Height) / 2);
            _signalLabel.Location = new Point(Math.Max(_entryHead.Right + Theme.S(16), x + Theme.S(170)), y + (Theme.S(28) - _signalLabel.Height) / 2);
            _signal.SetBounds(_signalLabel.Right + gap, y, Theme.S(260), Theme.S(28));
            _addEntry.Location = new Point(_signal.Right + gap, y + (Theme.S(28) - _addEntry.Height) / 2);
            y += Theme.S(28) + gap;
            int eh = EntryTextHeight(rw);
            _entryText.SetBounds(x, y, rw, eh); y = _entryText.Bottom + Theme.S(12);
            // the map's row: its name, the firmware it fits, the trash for its selected entry
            int rowH = Math.Max(_mapHead.Height, _mapFirmware.Height);
            _mapHead.Location = new Point(x, y + (rowH - _mapHead.Height) / 2);
            _fwLabel.Location = new Point(_mapHead.Right + Theme.S(24), y + (rowH - _fwLabel.Height) / 2);
            _mapFirmware.SetBounds(_fwLabel.Right + gap, y + (rowH - _mapFirmware.Height) / 2, Theme.S(140), _mapFirmware.Height);
            _removeEntry.Location = new Point(x + rw - _removeEntry.Width, y + (rowH - _removeEntry.Height) / 2);
            y += rowH + Theme.S(4);
            _entryList.SetBounds(x, y, rw, Math.Max(Theme.S(40), h - barH - pad - y));
        }

        int EntryTextHeight(int width) { return UiUtil.MeasureWrap(_entryText.Text, _entryText.TextFont, width).Height + Theme.S(4); }

        void LayoutBar()
        {
            if (_bar == null || _install == null) return;
            int w = _bar.ClientSize.Width, h = _bar.ClientSize.Height;
            int pad = Theme.S(16), gap = Theme.S(8), cy = h / 2;
            _install.Location = new Point(w - pad - _install.Width, cy - _install.Height / 2);
            _saveFile.Location = new Point(_install.Left - gap - _saveFile.Width, cy - _saveFile.Height / 2);
            _check.Location = new Point(_saveFile.Left - gap - _check.Width, cy - _check.Height / 2);
            _idLabel.Location = new Point(pad, cy - _idLabel.Height / 2);
            _mapId.SetBounds(_idLabel.Right + gap, cy - _mapId.Height / 2, Theme.S(190), _mapId.Height);
            _nameLabel.Location = new Point(_mapId.Right + Theme.S(14), cy - _nameLabel.Height / 2);
            int nx = _nameLabel.Right + gap;
            _mapName.SetBounds(nx, cy - _mapName.Height / 2, Math.Max(Theme.S(80), _check.Left - Theme.S(14) - nx), _mapName.Height);
        }

        protected override bool OnClosing()
        {
            // a read in the middle: the worker stops at the next byte and its dump is dropped
            _closing = true;
            _session.State = _state.Text;
            try { _progressTimer.Stop(); } catch { }
            return true;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { _closing = true; try { _progressTimer.Dispose(); } catch { } }
            base.Dispose(disposing);
        }

        // ------------------------------------------------------------------ UI shots and tests

        /// <summary>UI shots: forgets the dumps and the maps of every memory (the next opening starts empty).</summary>
        public static void TestForgetSessions() { _sessions.Clear(); }

        /// <summary>UI shots: reads the memory now, on the UI thread (a simulated memory answers at once), under a state's name.</summary>
        public void TestReadNow(string label)
        {
            _state.Text = label;
            int auto;
            MemoryDump d = MemoryDump.Read(_memory, NextLabel(out auto), null, null);
            ReadDone(d, null, auto);
        }

        /// <summary>UI shots: reads as "Read now" does - on the worker, with the progress line (TestReading says when it is over).</summary>
        public void TestStartRead(string label)
        {
            _state.Text = label;
            StartRead();
        }

        /// <summary>
        /// UI shots: the box "The laptop's state now" is on the page with a size (it was never added, and the
        /// shots did not see it - TestReadNow sets its text, which works on a box that is nowhere).
        /// </summary>
        public bool TestStateBoxOnPage { get { return _state.Parent == _left && _state.Width > 0 && _state.Height > 0; } }

        /// <summary>UI shots: true while a read runs on the worker.</summary>
        public bool TestReading { get { return _reading; } }

        /// <summary>UI shots: the progress line under "Read now".</summary>
        public string TestProgressText { get { return _progress.Text; } }

        /// <summary>UI shots: chooses a byte as a click on the table would.</summary>
        public void TestSelectAddress(int address) { SelectAddress(address); }

        /// <summary>UI shots: chooses the signal of the entry.</summary>
        public void TestChooseSignal(string signal)
        {
            int i = _signals.IndexOf(signal);
            if (i >= 0) _signal.SelectedIndex = i;
        }

        /// <summary>UI shots: a reading made as the dialog makes it, added and chosen.</summary>
        internal void TestAddOwnReading(Reading r) { AddOwn(r); }

        /// <summary>UI shots: presses "Add to the map"; false when there was no entry to add.</summary>
        public bool TestAddEntry()
        {
            if (CurrentEntry() == null) return false;
            AddEntry();
            return true;
        }

        /// <summary>UI shots: the changed bytes as the list has them ("0x98 02->82 bit 7 steady; …").</summary>
        public string TestChanges()
        {
            var parts = new List<string>();
            foreach (MemoryChange c in _changes)
                parts.Add(EcMapEntry.Hex(c.Address) + " " + MemoryDump.Hex2(c.Before) + "->" + MemoryDump.Hex2(c.After) + (c.SingleBit >= 0 ? " bit " + c.SingleBit : "") + (c.Steady ? " steady" : c.Restless ? " restless" : " once"));
            return parts.Count > 0 ? string.Join("; ", parts.ToArray()) : "none";
        }

        /// <summary>UI shots: the map's problems (empty = it could be saved) and its package.json.</summary>
        public List<string> TestMapProblems() { return MapProblems(); }
        public string TestMapJson() { return _session.Draft.ToJson(); }

        /// <summary>UI shots: the text of the entry line (the entry or why there is none).</summary>
        public string TestEntryText { get { return _entryText.Text; } }
    }
}
