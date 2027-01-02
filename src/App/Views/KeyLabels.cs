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
using System.Runtime.InteropServices;
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// The legends the keyboard views print on the keys in the chosen print (LegendSource): the keyboard's own
    /// print where its package says it, a built-in layout (KeyLayouts), or the character a key types in the Windows
    /// keyboard layout - a Turkish Q keyboard shows Ğ Ü Ş İ where a US one shows [ ] ; ' -, since one package serves
    /// every layout -; the package's label for the keys that type no character (Esc, F1, Shift, the arrows). Every
    /// source is asked through KeyLayouts.TryGet (this class had a second copy of the Windows
    /// layout's query, which differed from it on the space bar); nothing is sent to a device.
    /// </summary>
    internal static class KeyLabels
    {
        [DllImport("user32.dll")] static extern IntPtr GetKeyboardLayout(uint idThread);

        /// <summary>
        /// What the keyboard views print on the keys (Settings, "Key legends"): KeyLayouts.Print (the
        /// keyboard's own print where its package says it - the default), KeyLayouts.Windows (what the Windows layout
        /// types) or a built-in layout id. Set by the app; the keyboard views follow it when they lay out again
        /// (KeyboardView.ReloadArt: a picture drawn in another source is drawn anew).
        /// </summary>
        public static string LegendSource = KeyLayouts.Print;

        /// <summary>
        /// The source a stored "Key legends" id stands for - the one rule of the pictures and of the
        /// Settings box: an empty one is the keyboard's print (the default), an id the app does not know (a hand edit, a
        /// newer version's layout) Windows' layout, as the pictures take it. The box showed the print for such an id.
        /// </summary>
        public static string Effective(string id)
        {
            if (string.IsNullOrEmpty(id)) return KeyLayouts.Print;
            return id == KeyLayouts.Print || id == KeyLayouts.Windows || KeyLayouts.IsKnown(id) ? id : KeyLayouts.Windows;
        }

        /// <summary>The layout a keyboard printed in `print` ("" = not known) is labelled from now: the print itself, Windows' layout or a chosen one.</summary>
        public static string SourceFor(string print)
        {
            string s = Effective(LegendSource);
            if (s == KeyLayouts.Print) return KeyLayouts.IsKnown(print) ? print : KeyLayouts.Windows;
            return s;
        }

        /// <summary>A key's legend the way the views label keys now (SourceFor): its main character ("" for a key that types a space), else the package's label.</summary>
        public static string For(KeyDef key, string print, IntPtr hkl)
        {
            KeyLayouts.Legends l;
            if (KeyLayouts.TryGet(SourceFor(print), key.Usage, hkl, out l)) return l.Main;
            return key.Label ?? "";
        }

        /// <summary>A key's AltGr character the way the views label keys now (SourceFor), "" for none: a plain picture prints it in the cap's corner.</summary>
        public static string AltGrOf(KeyDef key, string print, IntPtr hkl)
        {
            KeyLayouts.Legends l;
            return KeyLayouts.TryGet(SourceFor(print), key.Usage, hkl, out l) ? l.AltGr ?? "" : "";
        }

        /// <summary>
        /// The name a text gives a key: its legend as the views draw it now (For), else the package's
        /// label - a key that types a space shows no legend but is named ("Space"). "" = neither. The one rule of
        /// the texts that name keys: the check's lights (HardwareText.CheckLights), which named the space bar by its LED
        /// id once For gave it no legend, and the LED mapping tool's (MappingCanvas.KeyText).
        /// </summary>
        public static string NameOf(KeyDef key, string print, IntPtr hkl)
        {
            string legend = For(key, print, hkl);
            return legend.Length > 0 ? legend : key.Label ?? "";
        }

        /// <summary>The keyboard layout of the calling thread (the UI thread's is the user's current one), or zero; on Linux the desktop's (it was zero there, and the keys kept the letters of the layout they were first drawn in).</summary>
        public static IntPtr CurrentLayout()
        {
            if (OperatingSystem.IsLinux()) return RgbManagerForMsiLaptops.Core.X11.LayoutNow();
            try { return GetKeyboardLayout(0); } catch { return IntPtr.Zero; }
        }
    }
}
