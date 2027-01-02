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
using System.Globalization;
using RgbManagerForMsiLaptops.Core;

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>
    /// The check of a device package (Settings › Hardware, a controller's Check): the LEDs its "check" list names
    /// ("keyboard:0x29" = zone id, then the LED id) light green and every other LED of its zones stays dark; the user
    /// says whether the right ones lit - if they did, the package describes this controller. A zone the list does not
    /// name is checked by its first and its last LED (a point by its one LED). The render loop shows the designs as
    /// test designs (RenderLoop.SetTestDesigns): streamed where the device takes pictures - a zone that plays from its
    /// memory gets the dark table a stream needs written there, and its design back afterwards
    /// ("never written" was not so); a device that takes no pictures is left as it is - nothing of the check goes into its
    /// memory, and HardwareFlows.Check tells the user so. Pure: nothing here talks to a device. Any thread.
    /// </summary>
    public static class PackageCheck
    {
        /// <summary>The color of a check LED.</summary>
        const string Green = "#00ff00";

        /// <summary>
        /// The check LEDs of the zones a package gave the app, by the app's zone id. zones = the app's zones of the
        /// package (a second one of a kind is "keyboard#2": its check is the package's "keyboard" check). A LED id the
        /// zone does not have is left out (the validator keeps them out of a package anyway).
        /// </summary>
        public static Dictionary<string, List<int>> CheckLeds(Package device, IList<ZoneInfo> zones)
        {
            var result = new Dictionary<string, List<int>>(StringComparer.Ordinal);
            if (zones == null) return result;
            // the package's list: zone id → LED ids, in the order it names them
            var named = new Dictionary<string, List<int>>(StringComparer.Ordinal);
            List<object> check = device != null ? PackageJson.GetArray(device.Manifest, "check") : null;
            if (check != null)
                foreach (object o in check)
                {
                    string c = o as string ?? "";
                    int colon = c.IndexOf(':');
                    int led;
                    if (colon <= 0 || !PackageJson.TryInt(c.Substring(colon + 1), out led)) continue;
                    string zid = c.Substring(0, colon);
                    List<int> list;
                    if (!named.TryGetValue(zid, out list)) { list = new List<int>(); named[zid] = list; }
                    if (!list.Contains(led)) list.Add(led);
                }
            foreach (ZoneInfo z in zones)
            {
                if (z == null || z.Leds == null || z.Leds.Length == 0) continue;
                var own = new HashSet<int>();
                foreach (LedPoint p in z.Leds) own.Add(p.Id);
                var leds = new List<int>();
                List<int> wanted;
                // the package's own id of the zone ("keyboard#2" → "keyboard") is the engine's
                // one reading of that number now; this class had a copy of its own
                if (named.TryGetValue(ZoneIds.PackageZoneId(z.Id), out wanted))
                    foreach (int id in wanted) if (own.Contains(id)) leds.Add(id);
                if (leds.Count == 0)
                {
                    // not named (or nothing named is here): the two ends, as the zone lists its LEDs
                    leds.Add(z.Leds[0].Id);
                    if (z.Leds.Length > 1) leds.Add(z.Leds[z.Leds.Length - 1].Id);
                }
                result[z.Id] = leds;
            }
            return result;
        }

        /// <summary>
        /// The design that lights these LEDs (by LED id) of a zone green and every other LED dark: one picture layer
        /// (PictureEffect), streamed, at full brightness whatever the main slider says (the check has to be seen), no
        /// animation. The same design for any zone: the picture finds the ids on the zone it is drawn on.
        /// </summary>
        public static DeviceDesign Design(ICollection<int> leds)
        {
            var map = new Dictionary<string, object>(StringComparer.Ordinal);
            if (leds != null) foreach (int id in leds) map[id.ToString("x", CultureInfo.InvariantCulture)] = Green;
            var prm = new Dictionary<string, object>(StringComparer.Ordinal);
            prm["map"] = map;
            prm["bg"] = "#000000";
            return Seen(DeviceDesign.Single("picture", prm));
        }

        /// <summary>The design that lights a whole zone green, as one still color: what a controller that takes no frames can keep in its memory.</summary>
        public static DeviceDesign AllGreen()
        {
            var prm = new Dictionary<string, object>(StringComparer.Ordinal);
            prm["color"] = Green;
            return Seen(DeviceDesign.Single("static", prm));
        }

        /// <summary>A check has to be seen: at full brightness whatever the main brightness is, the lights switched off included.</summary>
        static DeviceDesign Seen(DeviceDesign d)
        {
            d.Mode = RenderMode.Software;
            d.Brightness = 1.0;
            d.FollowMaster = false;
            d.IgnoresMaster = true;   // lights off included
            d.Enabled = true;
            return d;
        }
    }
}
