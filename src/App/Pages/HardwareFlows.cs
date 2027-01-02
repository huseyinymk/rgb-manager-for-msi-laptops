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
using RgbManagerForMsiLaptops.Ui;
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// What a controller's "Check", "Choose another" and "Map its lights" buttons do and what "Add from a file" does -
    /// the same on the setup page (the first start, a new controller) and on Settings › Hardware -, and the install, the
    /// export and the restart question the developer tools share with them. UI thread only.
    /// </summary>
    public static class HardwareFlows
    {
        /// <summary>The main window a page lives in (for a restart), or null.</summary>
        static MainForm MainOf(Control owner)
        {
            return owner != null ? owner.FindForm() as MainForm : null;
        }

        /// <summary>
        /// "Check": the package's check LEDs light green and the rest of the controller's lights dark, the question
        /// stands over the page, and the check ends with the answer. Yes = the package is kept for this controller on
        /// this laptop (the choice becomes the user's: it is not asked about again); No = the other packages are
        /// offered. Returns true for Yes.
        /// </summary>
        public static bool Check(Control owner, RgbAppContext app, PackageChoice ch)
        {
            if (ch == null || ch.Package == null || ch.Controller == null) return false;
            ILightingDevice dev = app.DeviceOfKey(ch.Controller.Key);
            DeviceStatus status = dev != null ? RgbAppContext.StatusOf(dev) : DeviceStatus.Missing;
            Control form = owner.FindForm();
            if (status != DeviceStatus.Connected && !UiTest.Enabled)
            {
                Dialogs.Message(form, L.T("Check the lights"), L.T("The controller does not answer right now."));
                return false;
            }
            // a light with one color of its own is asked in the setup's words: lit, and then dark
            WelcomePart own = WelcomeRules.Parts(app).Find(p => p.Choice == ch && p.OwnColor != null);
            // the check is shown in volatile frames only (RenderLoop.SetTestDesigns): a controller that
            // takes none would show nothing - the loop leaves its zones as they are rather than write the pattern into its
            // memory -, and the question would be asked over unchanged lights
            if (own == null && dev != null && (RgbAppContext.CapsOf(dev) & LightCaps.Stream) == 0)
            {
                Dialogs.Message(form, L.T("Check the lights"), L.T("The lights of this controller cannot be checked."));
                return false;
            }
            bool yes;
            if (own != null) yes = AskOwn(form, app, own);
            else
            {
                Dictionary<string, List<int>> leds = app.StartCheck(ch);
                try { yes = Ask(form, app, ch, leds); }
                finally { app.StopCheck(); }
            }
            if (yes)
            {
                app.RememberChoice(ch.Controller.Key, ch.Package.Id);
                ch.Reason = ChoiceReason.Remembered;   // the pages show it as the user's choice from now on
                Dialogs.Message(form, L.T("Check the lights"), L.T("Good. The app keeps using it on this laptop."));
                return true;
            }
            if (ch.Candidates.Count > 1)
            {
                if (Dialogs.Confirm(form, L.T("Check the lights"), L.T("Choose another one?"), L.T("Choose"), L.T("Not now"), false))
                    Change(owner, app, ch);
            }
            else Dialogs.Message(form, L.T("Check the lights"), L.T("There is no other one for this controller yet."));
            return false;
        }

        /// <summary>The check's question, with the lights on (the caller ends the check).</summary>
        public static bool Ask(Control form, RgbAppContext app, PackageChoice ch, Dictionary<string, List<int>> leds)
        {
            return Dialogs.Confirm(form, L.T("Check the lights"),
                L.T("Are only these lights green now, and all others dark?") + "\r\n\r\n" + HardwareText.CheckLights(app.ZonesOfDevice(ch.Controller.Key), leds),
                L.T("Yes, they are"), L.T("No"), false);
        }

        /// <summary>The check of a light with one color of its own: all of it lit, then dark. True when the user has seen both.</summary>
        public static bool AskOwn(Control form, RgbAppContext app, WelcomePart part)
        {
            string title = L.T("Check the lights"), name = ZoneText.Label(part.Zone);
            try
            {
                app.LightOnly(part.Zone, part.All, true);
                if (!Dialogs.Confirm(form, title, part.AskLit(name), L.T("Yes"), L.T("No"), false)) return false;
                app.LightOnly(part.Zone, part.Place, true);
                return Dialogs.Confirm(form, title, part.AskPlace(name), L.T("Yes"), L.T("No"), false);
            }
            finally { app.StopCheck(); }
        }

        /// <summary>"Choose another": the gallery; the package chosen is remembered and used after a restart (offered at once).</summary>
        public static void Change(Control owner, RgbAppContext app, PackageChoice ch)
        {
            if (ch == null || ch.Controller == null || ch.Candidates.Count == 0) return;
            Control form = owner.FindForm();
            Package chosen;
            using (var d = new PackagePickerDialog(app, ch))
            {
                ModalHost.Run(form, d);
                chosen = d.Chosen;
            }
            if (chosen == null) return;
            app.UseLights(ch.Controller.Key); app.RememberChoice(ch.Controller.Key, chosen.Id);
            if (!app.UsedLightsChanged && ch.Package != null && chosen.Id == ch.Package.Id)
            {
                ch.Reason = ChoiceReason.Remembered;
                Dialogs.Message(form, L.T("Choose another"), L.F("{0} stays in use.", chosen.DisplayName(L.Code)));
                return;
            }
            OfferRestart(owner, L.T("Choose another"), L.T("The app uses it after a restart. Restart now?"), null);
        }

        /// <summary>
        /// "Map its lights": the LED mapping tool for a controller no device package describes yet - what
        /// is mapped is installed for the controller, and the tool offers the restart that brings its zones. Until then the
        /// setup page left such a controller waiting for the user's word with every button off (nothing to check, nothing
        /// to change), and the tool was in Settings › Developers alone, behind the setup page. Returns the id of the package it
        /// installed, or null.
        /// </summary>
        public static string MakePackage(Control owner, RgbAppContext app, PackageChoice ch)
        {
            if (ch == null || ch.Controller == null) return null;
            using (var t = new LedMappingTool(app, ch))
            {
                ModalHost.Run(owner.FindForm(), t);
                return t.Installed;
            }
        }

        /// <summary>"Add from a file": a .rgbpkg file, a .zip file or a package.json; checked first, then copied into the data folder's packages folder.</summary>
        public static void Import(Control owner, RgbAppContext app)
        {
            Control form = owner.FindForm();
            string path = Dialogs.OpenFile(form, L.T("Add from a file"), L.T("Package"), false, "*" + PackageExport.Extension, "*.zip", "package.json");
            if (path == null) return;
            PackageImport r = app.ReadImport(path);
            string name = HardwareText.PackageName(r.Package);   // ("" without a package: the refusal below says why)
            if (!Install(form, app, L.T("Add from a file"), r, name, L.T("It cannot be added:"))) return;
            OfferRestart(owner, L.T("Add from a file"), L.F("{0} was imported. The app uses it after a restart. Restart now?", name), null);
        }

        /// <summary>
        /// The one install of a package: its refusal said (cannot: the caller's words before the reason),
        /// a copy the user added before replaced only when they say so, the files copied into the data folder's packages
        /// folder. True when it is installed; else it was said, or the user kept the old copy. "Add from a file" and the
        /// "Install on this laptop" of the LED mapping tool and the EC tool - each had the sequence written out.
        /// </summary>
        public static bool Install(Control form, RgbAppContext app, string title, PackageImport r, string name, string cannot)
        {
            if (r.Error != null) { Dialogs.Message(form, title, cannot + " " + L.T(r.Error)); return false; }
            if (r.Replaces != null && !Dialogs.Confirm(form, title,
                    L.F("{0} replaces the version {1} you added before. Replace it?", name, r.Replaces.Version), L.T("Replace"), L.T("Cancel"), false))
                return false;
            Sentence err = app.InstallImport(r);
            if (err != null) { Dialogs.Message(form, title, L.T("It could not be copied:") + " " + L.T(err)); return false; }
            return true;
        }

        /// <summary>
        /// Asks to restart now (text: the question) and restarts the app of owner's main window on
        /// Yes - beforeRestart first (a tool closes its dialog). True for Yes.
        /// </summary>
        public static bool OfferRestart(Control owner, string title, string text, System.Action beforeRestart)
        {
            MainForm mf = MainOf(owner);   // before beforeRestart: a dialog that closed is in no window
            if (!Dialogs.Confirm(owner.FindForm(), title, text, L.T("Restart"), L.T("Later"), false)) return false;
            if (beforeRestart != null) beforeRestart();
            if (mf != null) mf.RestartApplication();
            return true;
        }

        /// <summary>
        /// The one export of a package into a file: asks where, writes it, logs it (logAs: whose export)
        /// and says how it went (title; shownName: the package as the caller names it). The Developers page and the LED
        /// mapping and EC tools had it written out each.
        /// </summary>
        public static void Export(Control form, RgbAppContext app, Package p, string title, string shownName, string logAs)
        {
            string file = Dialogs.SaveFile(form, L.T("Export a package"), L.T("Package"), PackageExport.Extension, PackageExport.FileNameOf(p));
            if (file == null) return;
            Sentence err = PackageExport.Export(p, file);
            app.Store.Log(logAs + ": export of " + p.Id + " " + p.Version + " to " + file + (err == null ? "" : " failed: " + err));
            Dialogs.Message(form, title, err == null ? L.F("{0} was saved to\r\n{1}", shownName, file) : L.T("The package could not be exported:") + " " + L.T(err));
        }
    }
}
