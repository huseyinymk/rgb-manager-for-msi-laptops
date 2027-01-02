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

using System.Collections.Generic;
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// Settings › Hardware: the lighting controllers of this laptop with the device package of each (its pictures,
    /// "Check", "Choose another"), and a card with "Setup again" and "Add from a file". And one card of Developers (it says
    /// nothing to who only wants light): the packages installed.
    /// </summary>
    public partial class SettingsPage
    {
        readonly List<ControllerPanel> _controllers = new List<ControllerPanel>();
        DarkListView _packageList;
        DarkLabel _packageErrors;

        void BuildHardware()
        {
            Section s = NewSection(L.T("Lighting controllers"));
            // what a package describes and what "Check" lights, for any controller: "where the bar is" and
            // "test keys" were the reference machine's (a strip's controller has no keys)
            Explain.Set(s.Card, L.T("Lighting controllers"), L.T("The controllers of this laptop and what is used for each."));
            List<PackageChoice> choices = App.ControllersInZoneOrder();   // in zone order (a keyboard's controller first, on a laptop that has one), as the pages have their zones
            if (choices.Count == 0)
                s.Add(Note(L.T("No lighting controller was found on this laptop.")), 0, true);
            else
                for (int i = 0; i < choices.Count; i++)
                {
                    var cp = new ControllerPanel(App, choices[i], i == 0);
                    ControllerPanel panel = cp;
                    cp.CheckButton.Click += delegate { CheckPackage(panel); };
                    cp.ChangeButton.Click += delegate { ChangePackage(panel); };
                    cp.MakeButton.Click += delegate { HardwareFlows.MakePackage(this, App, panel.Choice); panel.RefreshTexts(); };
                    _controllers.Add(cp);
                    s.Add(cp);
                }

            s = NewSection(L.T("Setup"));
            Explain.Set(s.Card, L.T("Setup"), L.T("The first setup once more, and adding one from a file."));
            var tb = new Toolbar();
            DarkButton again = Btn(L.T("Setup again"), delegate { (FindForm() as MainForm)?.OpenWelcome(); });
            Explain.Set(again, L.T("Setup again"), L.T("Asks again for the keyboard and checks every light."));
            tb.Add(again);
            DarkButton import = Btn(L.T("Add from a file"), delegate { ImportPackage(); });
            Explain.Set(import, L.T("Add from a file"), L.T("Adds one from a .rgbpkg or .zip file or a folder. It is used after a restart."));
            tb.Add(import);
            DarkButton missing = Btn(L.T("A light is missing"), delegate { (FindForm() as MainForm)?.OpenReport(this, delegate { SelectTab(TabHardware); }); });   // (the page opens on General)
            Explain.Set(missing, L.T("A light is missing"), L.T("Shows what the app knows about this laptop, to ask for support with it."));
            tb.Add(missing);
            s.Add(tb);
        }

        void BuildPackages()
        {
            Section p = NewSection(L.T("Packages"));
            Explain.Set(p.Card, L.T("Packages"), L.T("The drivers, keyboards, bars and logos the app knows."));
            _packageList = new DarkListView(); _packageList.ShowGroups = true;
            Explain.Set(_packageList, L.T("Installed packages"), L.T("Everything in use, by kind."));
            FillPackageList();
            // as tall as its rows, from the list's own layout (a height worked out here from the logical row
            // heights fell 3 px short of them at 175 %); the page scrolls, the list does not. The height is in device px:
            // RelayoutHardware gives it again at a new scale
            _packageList.Height = _packageList.HeightForRows(int.MaxValue);
            p.Add(_packageList);
            _packageErrors = Note("");
            _packageErrors.TextColor = Theme.Warn;
            _packageErrors.Muted = false;
            // the store's reasons in the user's language (a package rule's sentence stays English)
            var errors = new List<string>();
            foreach (Sentence e in App.Packages.Errors) errors.Add(L.T(e));
            _packageErrors.Text = errors.Count > 0 ? L.T("Left out:") + " " + string.Join(" ", errors.ToArray()) : "";
            _packageErrors.Visible = errors.Count > 0;
            p.Add(_packageErrors, 0, true);
            var tb = new Toolbar();
            DarkButton folder = Btn(L.T("Open packages folder"), delegate { OpenOwnFolder(App.UserPackagesFolder, L.T("Open packages folder")); });
            Explain.Set(folder, L.T("Open packages folder"), L.T("The folder of the packages you added."));
            tb.Add(folder);
            p.Add(tb);
        }

        // ------------------------------------------------------------------ texts

        /// <summary>
        /// A reading's name as a person says it (the EC dump tool's signal list): a noun -
        /// "charging", "sound muted", "camera in use" were states, which a list read as things.
        /// </summary>
        internal static string SignalWord(string signal)
        {
            switch (signal)
            {
                case SignalNames.CpuTemp: return L.T("processor temperature");
                case SignalNames.GpuTemp: return L.T("graphics chip temperature");
                case SignalNames.CpuFan: return L.T("processor fan");
                case SignalNames.GpuFan: return L.T("graphics fan");
                case SignalNames.CoolerBoost: return L.T("fan boost");   // the standard's words, not MSI's
                case SignalNames.Scenario: return L.T("performance mode");
                case SignalNames.FnLock: return L.T("Fn lock");
                case SignalNames.CpuLoad: return L.T("processor load");
                case SignalNames.MemoryLoad: return L.T("memory use");
                case SignalNames.GpuLoad: return L.T("graphics load");
                case SignalNames.DiskActivity: return L.T("disk activity");
                case SignalNames.NetworkDown: return L.T("network download");
                case SignalNames.NetworkUp: return L.T("network upload");
                case SignalNames.Battery: return L.T("battery");
                case SignalNames.Charging: return L.T("charging state");
                case SignalNames.OnAc: return L.T("charger");
                case SignalNames.Volume: return L.T("volume");
                case SignalNames.ScreenBrightness: return L.T("screen brightness");
                case SignalNames.Mute: return L.T("sound mute");
                case SignalNames.MicMute: return L.T("microphone mute");
                case SignalNames.TouchpadOff: return L.T("touchpad");
                case SignalNames.CapsLock: return L.T("Caps Lock");
                case SignalNames.NumLock: return L.T("Num Lock");
                case SignalNames.ScrollLock: return L.T("Scroll Lock");
                case SignalNames.MicInUse: return L.T("microphone use");
                case SignalNames.CameraInUse: return L.T("camera use");
                case SignalNames.DgpuActive: return L.T("graphics chip power");
                // a package's reading by the name it gives it, as it stands inside a sentence
                default: Reading r = Readings.Find(signal); return r != null ? L.InSentence(r.NameIn(L.Code)) : signal;
            }
        }

        static string TypeGroup(string type)
        {
            switch (type)
            {
                case PackageTypes.LightDriver: return L.T("Light drivers");
                case PackageTypes.SignalDriver: return L.T("Reading drivers");
                case PackageTypes.Library: return L.T("Shared driver code");
                case PackageTypes.Device: return L.T("Device packages");
                case PackageTypes.EcMap: return L.T("Embedded controller maps");
                default: return type;
            }
        }

        static int TypeRank(string type)
        {
            switch (type)
            {
                case PackageTypes.Device: return 0;
                case PackageTypes.EcMap: return 1;
                case PackageTypes.LightDriver: return 2;
                case PackageTypes.SignalDriver: return 3;
                default: return 4;
            }
        }

        void FillPackageList()
        {
            var packages = new List<Package>(App.Packages.All);
            packages.Sort(delegate(Package a, Package b)
            {
                int c = TypeRank(a.Type).CompareTo(TypeRank(b.Type));
                return c != 0 ? c : string.CompareOrdinal(a.Id, b.Id);
            });
            var items = new List<ListItem>();
            foreach (Package pk in packages)
                items.Add(new ListItem(pk.DisplayName(L.Code), pk.Id + " · " + pk.Version + " · " + (pk.Source == PackageSource.Embedded ? L.T("built in") : L.T("added by you")), pk, TypeGroup(pk.Type)));
            _packageList.SetItems(items);
        }

        /// <summary>
        /// A new scale (Relayout: the window went to a screen of another DPI): the package list takes the height of its rows
        /// at the new scale (the list lays its rows out again by itself, DarkListView.CheckScale). Its
        /// height is given once, in device px, when the tab is built - the sections lay it out at its width only -, so it
        /// stayed at the old scale: a list too short for its rows (a scroll bar that took the wheel) or too tall.
        /// </summary>
        void RelayoutHardware()
        {
            if (_packageList == null) return;
            _packageList.Height = _packageList.HeightForRows(int.MaxValue);
        }

        /// <summary>Once a second: the controllers' state while the Hardware page shows.</summary>
        void RefreshHardware() { if (_tab == TabHardware) foreach (ControllerPanel c in _controllers) c.RefreshTexts(); }

        /// <summary>The zone pictures of the controllers follow the lights (with every preview the loop publishes).</summary>
        public override void UpdatePreview()
        {
            if (_tab != TabHardware) return;
            foreach (ControllerPanel c in _controllers) c.UpdateViews();
        }

        // ------------------------------------------------------------------ actions (HardwareFlows: the same on the setup page)

        void CheckPackage(ControllerPanel panel) { HardwareFlows.Check(this, App, panel.Choice); panel.RefreshTexts(); }

        void ChangePackage(ControllerPanel panel) { HardwareFlows.Change(this, App, panel.Choice); panel.RefreshTexts(); }

        void ImportPackage() { HardwareFlows.Import(this, App); }

        // ------------------------------------------------------------------ UI shots

        /// <summary>UI shots: runs the check of a controller's package without the question - the pictures show it - and says what lit (StopCheck ends it).</summary>
        internal string TestStartCheck(int index)
        {
            if (index < 0 || index >= _controllers.Count) return "no controller " + index;
            PackageChoice ch = _controllers[index].Choice;
            Dictionary<string, List<int>> leds = App.StartCheck(ch);
            return HardwareText.CheckLights(App.ZonesOfDevice(ch.Controller.Key), leds).Replace("\r\n", "; ");
        }

        /// <summary>
        /// UI shots: the check's question alone, with its lights on, as the button asks it - not what follows an answer
        /// (the shots cancel the dialog, which reads as "No", and the follow-up question would wait for nobody).
        /// </summary>
        internal void TestAskCheck(int index)
        {
            if (index < 0 || index >= _controllers.Count) return;
            PackageChoice ch = _controllers[index].Choice;
            WelcomePart own = WelcomeRules.Parts(App).Find(p => p.Choice == ch && p.OwnColor != null);
            if (own != null) { HardwareFlows.AskOwn(FindForm(), App, own); return; }
            Dictionary<string, List<int>> leds = App.StartCheck(ch);
            try { HardwareFlows.Ask(FindForm(), App, ch, leds); }
            finally { App.StopCheck(); }
        }

        /// <summary>
        /// UI shots: the gallery of a controller, built as the button builds it (HardwareFlows.Change) - the caller
        /// runs and disposes it -, without the button's guard: HardwareFlows.Change opens nothing for a controller no
        /// package fits (Candidates empty); this builds the gallery anyway.
        /// </summary>
        internal PackagePickerDialog TestPicker(int index)
        {
            return index >= 0 && index < _controllers.Count ? new PackagePickerDialog(App, _controllers[index].Choice) : null;
        }
    }
}
