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
using System.Diagnostics;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// Names the other programs on this machine that drive the same lighting controllers - the ones the packages of
    /// this machine's controllers' drivers list ("otherSoftware"; Configure, at the start once recognition knows the
    /// controllers: RgbAppContext.OtherSoftwareOf: every package's counted until then). Such a
    /// program may write its own saved effect to a controller when it sees fit (SteelSeries GG's illumination settings are
    /// what it is for), and whichever program writes last owns the LEDs until the next write. This app names them in the
    /// log and in the diagnostics, and lets one that has just started finish before its own start-up animation plays
    /// (StartedRecently: the start-up clock then waits for 1.5 s of calm streams, 12 s at most - RgbAppContext.
    /// PollStartup) - it does not stop them and does not disable them: the vendor's software is part of the laptop and the
    /// app works alongside it (rewrites on a timer were removed). At
    /// first the app listed those programs itself.
    ///
    /// The SteelSeries drivers' list named MSI Center's programs (Mystic Light, its Light Keeper service) as
    /// well; they were once taken out, on the claim that they did not write these controllers. They do - MSI's
    /// LEDKeeper writes the keyboard controller at every sign-in, and a run left the reference machine's lights dark -,
    /// and the app follows it itself now (LedKeeperWatch, Settings › General): it comes with MSI Center whatever
    /// controller the laptop has, so it is the app's to know, not a driver package's. The machine's
    /// own start-up (a boot, a sign-in) is SignInClock's.
    ///
    /// The programs the packages of the signal drivers in use list ("otherSoftware" of a
    /// signalDriver: other programs that use the same source) are named too, apart from these - "other software reading
    /// the same sources" (RunningReaders) -: they do not drive the lighting controllers, so the start-up animation does
    /// not wait for them (StartedRecently looks at the lighting programs alone).
    /// </summary>
    static class OtherLightingSoftware
    {
        static volatile string[] Names = new string[0];
        static volatile string[] ReaderNames = new string[0];

        /// <summary>
        /// The programs to look for, each once (case aside): lighting = every "otherSoftware" entry of the packages of this
        /// machine's controllers' drivers, readers = those of the signal drivers in use (RgbAppContext.OtherSoftwareOf,
        /// ReadersOf). A program both lists name is lighting software: it drives the controllers as well.
        /// </summary>
        public static void Configure(IEnumerable<string> lighting, IEnumerable<string> readers)
        {
            Names = Distinct(lighting, new string[0]);
            ReaderNames = Distinct(readers, Names);
        }

        /// <summary>The names once each, case aside, without the empty ones and those taken already.</summary>
        static string[] Distinct(IEnumerable<string> names, string[] taken)
        {
            var list = new List<string>();
            if (names != null)
                foreach (string n in names)
                {
                    if (string.IsNullOrEmpty(n)) continue;
                    bool known = false;
                    foreach (string m in taken) if (string.Equals(m, n, StringComparison.OrdinalIgnoreCase)) { known = true; break; }
                    foreach (string m in list) if (string.Equals(m, n, StringComparison.OrdinalIgnoreCase)) { known = true; break; }
                    if (!known) list.Add(n);
                }
            return list.ToArray();
        }

        /// <summary>The lighting programs running right now, comma-separated, or "none". A few milliseconds; not for per-frame use.</summary>
        public static string Running() { return RunningOf(Names); }

        /// <summary>The programs of the signal drivers' packages running right now ("other software reading the same sources"), as Running.</summary>
        public static string RunningReaders() { return RunningOf(ReaderNames); }

        static string RunningOf(string[] names)
        {
            var found = new List<string>();
            if (names.Length == 0) return "none";
            try
            {
                foreach (Process p in Process.GetProcesses())
                {
                    try
                    {
                        string n = p.ProcessName;
                        foreach (string s in names)
                            if (string.Equals(n, s, StringComparison.OrdinalIgnoreCase)) { if (!found.Contains(n)) found.Add(n); break; }
                    }
                    catch { }
                    finally { p.Dispose(); }
                }
            }
            catch { }
            found.Sort(StringComparer.OrdinalIgnoreCase);
            return found.Count == 0 ? "none" : string.Join(", ", found.ToArray());
        }

        // How long one of those programs counts as starting (seconds): a program that has just started may talk to the
        // controllers for a while - apply its own saved lighting, look for its devices. Not measured for any program.
        const int YoungProcessSeconds = 90;

        /// <summary>
        /// true when one of those programs started within the last 90 s (why: "SteelSeriesGG started 12 s ago"): the app's
        /// start-up animation then waits until the streams have been calm for a while (RgbAppContext.PollStartup), as it
        /// does while the machine itself starts (SignInClock.StartingUp). A few milliseconds; asked once, at the start.
        /// </summary>
        public static bool StartedRecently(out string why)
        {
            why = null;
            try
            {
                // an age is a difference of UTC times: two local times are an hour apart across a
                // daylight saving change, and a program started just before one read as an hour old (or not yet started)
                DateTime now = DateTime.UtcNow;
                foreach (Process p in Process.GetProcesses())
                {
                    try
                    {
                        string n = p.ProcessName;
                        bool ours = false;
                        foreach (string s in Names) if (string.Equals(n, s, StringComparison.OrdinalIgnoreCase)) { ours = true; break; }
                        if (!ours) continue;
                        double age = (now - p.StartTime.ToUniversalTime()).TotalSeconds;   // a service of another account refuses this without administrator rights: skipped
                        if (age >= 0 && age < YoungProcessSeconds && why == null) why = n + " started " + age.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " s ago";
                    }
                    catch { }
                    finally { p.Dispose(); }
                }
            }
            catch { }
            return why != null;
        }
    }
}
