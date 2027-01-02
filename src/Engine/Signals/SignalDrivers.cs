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
using System.Reflection;

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>
    /// The signal drivers compiled into the exe, found the way the light drivers are (DeviceManager): every
    /// ISignalDriver type whose Id is the id of a signalDriver package in the store is made - with a public constructor
    /// that takes the package store (a driver that reads data packages: the msi-ec driver's EC maps) or with one
    /// without parameters - and handed back in the order of their ids, for the app to register on the SignalBus after
    /// the built-in "windows" source. There is no list to add a driver to: a signal driver is added by adding its
    /// package folder (package.json + driver\*.cs), like a light driver.
    /// </summary>
    public static class SignalDrivers
    {
        /// <summary>
        /// Self-tests: makes the drivers Load hands out, in place of the exe's (null = the exe's,
        /// as in the app, which never sets it). The loop self-test's window checks build the app with the msi-ec driver on a
        /// fake embedded controller, so that none of its pages reads this machine's controller through MSI's WMI channel.
        /// </summary>
        public static Func<PackageStore, List<ISignalDriver>> TestLoad;

        /// <summary>
        /// Makes every signal driver of the exe that has its package. log gets a plain sentence for each one left
        /// out (no package with its id, a constructor that failed). The built-in sources (SystemSignals) are not
        /// packages and are not made here.
        /// </summary>
        public static List<ISignalDriver> Load(PackageStore store, Action<string> log)
        {
            Func<PackageStore, List<ISignalDriver>> test = TestLoad;
            if (test != null) return test(store) ?? new List<ISignalDriver>();
            var made = new List<ISignalDriver>();
            Type[] types;
            try { types = typeof(ISignalDriver).Assembly.GetTypes(); }
            catch (ReflectionTypeLoadException ex) { types = ex.Types; }
            foreach (Type t in types)
            {
                if (t == null || t.IsAbstract || t.IsInterface || !typeof(ISignalDriver).IsAssignableFrom(t)) continue;
                if (t == typeof(SystemSignals)) continue;   // built into the engine, registered first by the app
                if (!RunsHere(t)) continue;   // a driver of another system's (SupportedOSPlatform): not made, not missed
                // a driver that names its package in a constant (public const string PackageId) is not made at
                // all when that package is missing - until then every driver type was made, to learn its id, and disposed
                // again: its constructor ran for nothing. A driver without the constant is made to ask its Id, as before.
                string declared = DeclaredPackageId(t);
                if (declared != null && !HasPackage(store, declared))
                {
                    Say(log, t.Name + " (\"" + declared + "\"): no signalDriver package has this id - left out");
                    continue;
                }
                ISignalDriver d = null;
                try
                {
                    ConstructorInfo withStore = t.GetConstructor(new[] { typeof(PackageStore) });
                    if (withStore != null) d = (ISignalDriver)withStore.Invoke(new object[] { store });
                    else if (t.GetConstructor(Type.EmptyTypes) != null) d = (ISignalDriver)Activator.CreateInstance(t);
                    else { Say(log, t.Name + ": a signal driver needs a public constructor taking the package store, or one without parameters"); continue; }
                }
                catch (Exception ex)
                {
                    Exception inner = ex is TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex;
                    Say(log, t.Name + " could not be made: " + inner.Message);
                    continue;
                }
                string id = SafeId(d);
                Package p = store != null && id.Length > 0 ? store.Find(id) : null;
                if (p == null || p.Type != PackageTypes.SignalDriver)
                {
                    // like a light driver, a signal driver is the code of a package: without it, it is not used
                    Say(log, t.Name + " (\"" + id + "\"): no signalDriver package has this id - left out");
                    var disposable = d as IDisposable;
                    if (disposable != null) { try { disposable.Dispose(); } catch { } }
                    continue;
                }
                SayUnknown(store, id, d, log);
                made.Add(d);
            }
            // the same order on every start (reflection gives no promise about it)
            made.Sort(delegate(ISignalDriver a, ISignalDriver b) { return string.CompareOrdinal(SafeId(a), SafeId(b)); });
            return made;
        }

        /// <summary>
        /// A line for each name a driver gives that no one knows: neither a standard signal nor a reading its
        /// package - or a data package made for it - declares. No page could offer it (it has no name, no unit, no range), and
        /// nothing said why: most such a name is a misspelled one.
        /// </summary>
        static void SayUnknown(PackageStore store, string id, ISignalDriver d, Action<string> log)
        {
            string[] given;
            try { given = d.Signals; } catch { given = null; }
            if (given == null) return;
            Reading[] own = Readings.OfDriver(store, id);
            foreach (string s in given)
                if (!SignalNames.IsStandard(s) && Array.FindIndex(own, r => r.Id == s) < 0)
                    Say(log, id + " gives \"" + s + "\", which is neither a standard signal nor one of its package's \"readings\": nothing can show it");
        }

        /// <summary>
        /// A signal driver's Id; "" when it throws or is null. Every place that names a driver by its id
        /// asks here - the bus's Diagnostics, the app's start, its pages and tools: a driver whose Id throws is named "", and
        /// the page goes on.
        /// </summary>
        internal static string SafeId(ISignalDriver d) { try { return d.Id ?? ""; } catch { return ""; } }

        /// <summary>
        /// The language the pages show ("" = English): the app sets it with its own (L.Use). The reason a
        /// driver gives is handed out in it where the driver's package translates it (AccessOf).
        /// </summary>
        public static string Language = "";

        /// <summary>
        /// A driver's Access with its reason in the pages' language: the driver's own answer, guarded - a driver that throws
        /// is Unavailable, its message the reason -, the reason translated by the driver's package ("reasons",
        /// Package.ReasonIn) where it does, else as the driver gives it. A driver's package is a built-in one: code comes
        /// only with the app. The one call of Access: the capability rule and three pages
        /// each guarded their own, and only the app's language pack could translate a driver's sentence.
        /// </summary>
        public static SignalAccess AccessOf(ISignalDriver d, out string reason)
        {
            SignalAccess access;
            try { access = d.Access(out reason); }
            catch (Exception ex) { access = SignalAccess.Unavailable; reason = ex.Message; }
            if (reason == null) reason = "";
            string language = Language;
            if (reason.Length > 0 && !string.IsNullOrEmpty(language))
            {
                Package p = PackageStore.BuiltIn.Find(SafeId(d));
                string t = p != null ? p.ReasonIn(reason, language) : null;
                if (t != null) reason = t;
            }
            return access;
        }

        /// <summary>
        /// Whether the signal driver of a package is made on this system (RunsHere): a package whose driver does not
        /// run here brings no reading the app could have - and neither does a data package made for it. True for an id no
        /// driver of the exe declares (a package without code of its own, the self-tests' made-up ones).
        /// </summary>
        public static bool RunsHere(string packageId)
        {
            Dictionary<string, Type> byId = _byId;
            if (byId == null)
            {
                byId = new Dictionary<string, Type>(StringComparer.Ordinal);
                Type[] types;
                try { types = typeof(ISignalDriver).Assembly.GetTypes(); }
                catch (ReflectionTypeLoadException ex) { types = ex.Types; }
                foreach (Type t in types)
                {
                    if (t == null || t.IsAbstract || !typeof(ISignalDriver).IsAssignableFrom(t)) continue;
                    string id = DeclaredPackageId(t);
                    if (id != null) byId[id] = t;
                }
                _byId = byId;
            }
            Type driver;
            return string.IsNullOrEmpty(packageId) || !byId.TryGetValue(packageId, out driver) || RunsHere(driver);
        }
        static volatile Dictionary<string, Type> _byId;

        /// <summary>
        /// Whether a driver type is made on this system: one that names the systems it reads ([SupportedOSPlatform],
        /// .NET's own mark) only on one of them - the MSI controller is read through MSI's WMI channel on Windows and through
        /// the kernel driver's files on Linux, by two drivers -; one that names none everywhere.
        /// </summary>
        static bool RunsHere(Type t)
        {
            bool named = false;
            foreach (System.Runtime.Versioning.SupportedOSPlatformAttribute a in t.GetCustomAttributes(typeof(System.Runtime.Versioning.SupportedOSPlatformAttribute), false))
            {
                named = true;
                if (OperatingSystem.IsOSPlatform(a.PlatformName)) return true;
            }
            return !named;
        }

        /// <summary>The value of a driver type's "public const string PackageId", or null when it has none.</summary>
        static string DeclaredPackageId(Type t)
        {
            FieldInfo f = t.GetField("PackageId", BindingFlags.Public | BindingFlags.Static);
            if (f == null || !f.IsLiteral || f.FieldType != typeof(string)) return null;
            string id = f.GetRawConstantValue() as string;
            return string.IsNullOrEmpty(id) ? null : id;
        }

        static bool HasPackage(PackageStore store, string id)
        {
            Package p = store != null ? store.Find(id) : null;
            return p != null && p.Type == PackageTypes.SignalDriver;
        }

        static void Say(Action<string> log, string line) { if (log != null) { try { log(line); } catch { } } }
    }
}
