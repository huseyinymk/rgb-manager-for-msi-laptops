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
    /// The words the pages use for a zone (the pages are built from the zones). Every word comes from the zone's device
    /// package: its "name" - the start page's card, and every place a word is missing -, its "words" - a
    /// row or a menu entry, inside a sentence - and the translations of both for the app's language (the zone's "names",
    /// "words" / &lt;language&gt;; else the app's language pack, L.OfPackage). The full name in a question ("long") went with the one question that
    /// started with it, the header's about a zone with a brightness of its own. The page title the words
    /// had as well went with PageBase.PageTitle: no page shows a title (the navigation is icons and the start page's
    /// cards), so the packages' "title" was read by the self-test alone. What a package does not translate, the app's language pack
    /// may. A keyboard without words of its own is "Keyboard" ("keyboard" in a sentence): a second zone of
    /// one id carries its number ("keyboard#2" → "… 2"); a zone without a name is called by its id, numbered the same
    /// way ("glow#2" → "glow 2").
    ///
    /// At first the app knew the words of the reference machine's three zones itself, told apart by the names
    /// their packages gave them ("RGB Matrix Bar" → "Matrix Bar"); those words are in those packages now.
    /// </summary>
    public static class ZoneText
    {
        /// <summary>The start page's card: the zone's name (e.g. the reference machine's "SteelSeries Per-Key RGB Keyboard", "RGB Matrix Bar").</summary>
        public static string Card(ZoneInfo z) { return Own(z); }

        /// <summary>A row or a menu entry (e.g. the reference machine's "Keyboard", "Matrix bar", "Lid logo").</summary>
        public static string Label(ZoneInfo z) { return Word(z, "label", L.T("Keyboard")); }

        /// <summary>Inside a sentence (e.g. the reference machine's "keyboard", "Matrix bar", "lid logo").</summary>
        public static string InSentence(ZoneInfo z) { return Word(z, "inSentence", L.T("keyboard")); }

        /// <summary>
        /// A count of the zone's LEDs in its words: a keyboard's keys, a zone keyboard's key zones - one LED
        /// lights a zone of keys there (KeyboardLayout.SharesLeds), and "3 keys" were three zones -, else LEDs. A layer's
        /// keys (the Device page) and a frame's (the frame editor) are counted so.
        /// </summary>
        public static string LedCount(ZoneInfo z, int n)
        {
            if (z == null || z.Type != ZoneType.Keyboard) return L.Count(n, "1 LED", "{0} LEDs");
            if (z.Layout != null && z.Layout.SharesLeds) return L.Count(n, "1 key zone", "{0} key zones");
            return L.Count(n, "1 key", "{0} keys");
        }

        /// <summary>The zone's word of that form from its package; else a keyboard's plain word; else its name.</summary>
        static string Word(ZoneInfo z, string form, string keyboardWord)
        {
            string w = PackageWord(z, form);
            if (w != null) return Numbered(z, w);
            if (z.Type == ZoneType.Keyboard) return Numbered(z, keyboardWord);
            return Own(z);
        }

        /// <summary>
        /// The zone's name in the app's language: its package's translation, else the language pack's, else as it is;
        /// numbered; its id when it has none - numbered too: a nameless second zone of one id showed
        /// its raw id ("glow#2") on the card, in rows, sentences and questions, where a named one reads "Under glow 2".
        /// </summary>
        static string Own(ZoneInfo z)
        {
            if (z.Name.Length == 0) return Numbered(z, ZoneIds.PackageZoneId(z.Id));
            string n = null;
            Dictionary<string, object> zo = ZoneObject(z);
            if (zo != null && L.Code.Length > 0)
            {
                Dictionary<string, object> names = PackageJson.GetObject(zo, "names");
                if (names != null) n = PackageJson.GetString(names, L.Code);
            }
            if (string.IsNullOrEmpty(n)) n = L.OfPackage(z.Name) ?? L.T(z.Name);
            return Numbered(z, n);
        }

        /// <summary>A word of the zone's package ("words": label, inSentence) in the app's language: the package's translation first, then the English word through the language pack; null when the package has none.</summary>
        static string PackageWord(ZoneInfo z, string form)
        {
            Dictionary<string, object> zo = ZoneObject(z);
            Dictionary<string, object> words = zo != null ? PackageJson.GetObject(zo, "words") : null;
            if (words == null) return null;
            if (L.Code.Length > 0)
            {
                Dictionary<string, object> mine = PackageJson.GetObject(words, L.Code);
                string t = mine != null ? PackageJson.GetString(mine, form) : null;
                if (!string.IsNullOrEmpty(t)) return t;
            }
            string en = PackageJson.GetString(words, form);
            return string.IsNullOrEmpty(en) ? null : L.OfPackage(en) ?? L.T(en);
        }

        /// <summary>The zone's own entry in its package's "zones" (a second zone of one id, "keyboard#2", is the first's); null for a zone made in code.</summary>
        static Dictionary<string, object> ZoneObject(ZoneInfo z)
        {
            if (z == null || z.Package == null) return null;
            string id = ZoneIds.PackageZoneId(z.Id);
            List<object> zones = PackageJson.GetArray(z.Package.Manifest, "zones");
            if (zones == null) return null;
            foreach (object o in zones)
            {
                var d = o as Dictionary<string, object>;
                if (d != null && PackageJson.GetString(d, "id") == id) return d;
            }
            return null;
        }

        /// <summary>
        /// The text with the number of a second zone of one id ("keyboard#2" → "… 2"): what follows the "#" after the id its
        /// package gives it. That id is the engine's one reading of the number
        /// (ZoneIds.PackageZoneId); this class had a copy of its own, as the package check and the trigger engine had.
        /// </summary>
        static string Numbered(ZoneInfo z, string text)
        {
            int own = ZoneIds.PackageZoneId(z.Id).Length;
            return own < z.Id.Length ? text + " " + z.Id.Substring(own + 1) : text;
        }
    }
}
