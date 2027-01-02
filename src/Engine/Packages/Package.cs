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
using System.IO;

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>The package types (package.json "type"; docs/guides/README.md).</summary>
    public static class PackageTypes
    {
        public const string LightDriver = "lightDriver";    // code: talks to a lighting controller (compiled into the exe)
        public const string SignalDriver = "signalDriver";  // code: reads signals of the machine (compiled into the exe)
        public const string Library = "library";            // code shared by drivers (compiled into the exe)
        public const string Device = "device";              // data: the lights a controller drives - zones, LEDs, keys, a picture
        public const string EcMap = "ecMap";                // data: where an embedded controller keeps its readings

        public static readonly string[] All = { LightDriver, SignalDriver, Library, Device, EcMap };

        /// <summary>One of the types above - not "" (no "type") nor a word the rules refuse.</summary>
        public static bool IsKnown(string type) { return type != null && Array.IndexOf(All, type) >= 0; }

        /// <summary>A type whose package carries code (driver/*.cs): only ever part of the exe, never imported.</summary>
        public static bool IsCode(string type) { return type == LightDriver || type == SignalDriver || type == Library; }
    }

    /// <summary>Where a package comes from: built into the exe, or imported / created by the user (data only).</summary>
    public enum PackageSource { Embedded = 0, User = 1 }

    /// <summary>
    /// One package: its package.json and access to the data files next to it. Built into the exe the files are
    /// embedded resources (RgbManagerForMsiLaptops.Packages.&lt;id&gt;.&lt;file&gt;); a user's package is a folder of the data folder
    /// (…\packages\&lt;id&gt;\). Self-contained (the build compiles it into the package checker too).
    /// </summary>
    public sealed class Package
    {
        public string Id, Type, Name, Version, Author, Description;
        /// <summary>The whole package.json.</summary>
        public Dictionary<string, object> Manifest;
        public PackageSource Source;
        /// <summary>Where it was read from: the resource name or the folder (the package rules' sentences name it: two packages of one id, a package without an id).</summary>
        public string Origin;
        /// <summary>The package another one needs (requires): a driver or a library, "" = none.</summary>
        public string RequiresDriver = "", RequiresLibrary = "", RequiresMinVersion = "";
        /// <summary>
        /// The ids the package had before ("formerly": 3.0 renamed two built-in packages after what they
        /// light - their old ids named a laptop): a choice the settings remember by an old id is carried over to the
        /// package (PackageStore.FindFormerly).
        /// </summary>
        public readonly List<string> Formerly = new List<string>();

        /// <summary>The "status" of a package that is a design only (DesignStatus).</summary>
        public const string DesignStatus = "design";

        /// <summary>
        /// A design only ("status": "design"): a keyboard or lights as drawn - key places, legends,
        /// the key codes that are sure - with no LED ids and no driver, because nobody with the hardware has mapped it
        /// yet. Recognition never chooses one; the LED mapping tool starts from it, and whoever has the hardware maps
        /// its LEDs and names its driver: the same package, finished, in a newer version.
        /// </summary>
        public bool IsDesign { get { return PackageJson.GetString(Manifest, "status") == DesignStatus; } }

        /// <summary>
        /// A general package ("generic": true): a standard layout or part for any laptop with its driver's controller,
        /// offered when no package names the laptop. One reading of the field: recognition, the
        /// package picker, the LED mapping tool's template and the package rules each read the manifest themselves.
        /// </summary>
        public bool IsGeneric { get { object g = PackageJson.Get(Manifest, "generic"); return g is bool && (bool)g; } }

        /// <summary>
        /// The package is for this controller of its driver: it names it ("controllers": ["1234:5678"]), or names
        /// none and is for every one. A driver for a family of controllers with other numbers of lights needs the difference -
        /// the board code and the product cannot tell it: two generations of a laptop share them.
        /// </summary>
        public bool IsForController(int vid, int pid)
        {
            List<object> l = PackageJson.GetArray(Manifest, "controllers");
            if (l == null) return true;
            string id = ControllerName(vid, pid);
            foreach (object o in l) if (string.Equals(o as string, id, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>The package says which controllers it is for ("controllers").</summary>
        public bool NamesControllers { get { return PackageJson.GetArray(Manifest, "controllers") != null; } }

        /// <summary>A controller as "controllers" writes it: "1234:56AB".</summary>
        public static string ControllerName(int vid, int pid)
        {
            return vid.ToString("X4", System.Globalization.CultureInfo.InvariantCulture) + ":" + pid.ToString("X4", System.Globalization.CultureInfo.InvariantCulture);
        }

        readonly Func<string, byte[]> _read;
        readonly List<string> _files = new List<string>();
        // the names in _files, for a test in one step (a List.Contains per file made a folder of
        // tens of thousands of files cost seconds at every start); file names in no case, as Windows reads them
        readonly HashSet<string> _fileSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // the files package.json names (NamedFiles): the only data files a package has
        readonly HashSet<string> _named;

        /// <summary>
        /// The package's data files beside package.json - the ones its package.json names (a zone's picture or drawing,
        /// NamedFiles) and that are there -: what an export writes. Plain names.
        /// </summary>
        public IList<string> FileNames { get { return _files.AsReadOnly(); } }

        /// <summary>
        /// Notes a data file of the package (the store and FromFolder give them). Only a file
        /// package.json names counts - package.json itself, a file nothing names (a desktop.ini or Thumbs.db Windows put into
        /// the folder, a forgotten notes.txt) and an odd name are left out: they went into an export and on to whoever got it.
        /// </summary>
        internal void AddFile(string name)
        {
            if (!IsPlainFileName(name) || !_named.Contains(name) || !_fileSet.Add(name)) return;
            _files.Add(name);
        }

        /// <summary>
        /// The data files a package.json names: each zone's picture ("image") and drawing
        /// ("drawing") - the only fields that name a file (docs/guides/device-packages.md: "a package.json and its picture or
        /// drawing file") -, plain names only, each once. An import takes these beside package.json and nothing else, the
        /// store and an export know no other file of a package, and the build's checker refuses a file of a package that
        /// is not one of them. Until then every file next to package.json came along: 30,000 empty files of an archive were
        /// installed, and the store then read them at every start, the time growing with their square.
        /// </summary>
        public static List<string> NamedFiles(Dictionary<string, object> manifest)
        {
            var names = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<object> zones = PackageJson.GetArray(manifest, "zones");
            if (zones == null) return names;
            foreach (object o in zones)
            {
                var z = o as Dictionary<string, object>;
                foreach (string field in new[] { "image", "drawing" })
                {
                    string f = PackageJson.GetString(z, field);
                    if (IsPlainFileName(f) && !string.Equals(f, "package.json", StringComparison.OrdinalIgnoreCase) && seen.Add(f)) names.Add(f);
                }
            }
            return names;
        }

        Package(Dictionary<string, object> manifest, PackageSource source, string origin, Func<string, byte[]> readFile)
        {
            Manifest = manifest ?? new Dictionary<string, object>();
            Source = source;
            Origin = origin ?? "";
            _read = readFile;
            _named = new HashSet<string>(NamedFiles(Manifest), StringComparer.OrdinalIgnoreCase);
            Id = PackageJson.GetString(Manifest, "id") ?? "";
            Type = PackageJson.GetString(Manifest, "type") ?? "";
            Name = PackageJson.GetString(Manifest, "name") ?? "";
            Version = PackageJson.GetString(Manifest, "version") ?? "";
            Author = PackageJson.GetString(Manifest, "author") ?? "";
            Description = PackageJson.GetString(Manifest, "description") ?? "";
            Dictionary<string, object> req = PackageJson.GetObject(Manifest, "requires");
            if (req != null)
            {
                RequiresDriver = PackageJson.GetString(req, "driver") ?? "";
                RequiresLibrary = PackageJson.GetString(req, "library") ?? "";
                RequiresMinVersion = PackageJson.GetString(req, "minVersion") ?? "";
            }
            List<object> formerly = PackageJson.GetArray(Manifest, "formerly");
            if (formerly != null) foreach (object o in formerly) { var s = o as string; if (!string.IsNullOrEmpty(s) && !Formerly.Contains(s)) Formerly.Add(s); }
        }

        /// <summary>
        /// The "requires" object a tool writes into a data package it makes: the driver and its
        /// lowest version ("1.0.0" when none is given) - the fields the constructor reads back. The LED mapping tool and
        /// the EC dump tool each built it themselves.
        /// </summary>
        public static Dictionary<string, object> RequiresManifest(string driverId, string minVersion)
        {
            var req = new Dictionary<string, object>();
            req["driver"] = driverId;
            req["minVersion"] = !string.IsNullOrEmpty(minVersion) ? minVersion : "1.0.0";
            return req;
        }

        /// <summary>A package from its package.json text; throws PackageJsonException for broken JSON.</summary>
        public static Package FromJson(string json, PackageSource source, string origin, Func<string, byte[]> readFile)
        {
            return new Package(PackageJson.ParseObject(json), source, origin, readFile);
        }

        /// <summary>
        /// A package in a folder (package.json and the data files it names). package.json is read as every reader of a
        /// package decodes one (PackageJson.TextOf: UTF-8, or the encoding its byte order mark says).
        /// </summary>
        public static Package FromFolder(string folder, PackageSource source)
        {
            string manifest = Path.Combine(folder, "package.json");
            string text = PackageJson.TextOf(File.ReadAllBytes(manifest));
            string root = Path.GetFullPath(folder);
            Package pk = FromJson(text, source, root, delegate(string name)
            {
                if (!IsPlainFileName(name)) return null;
                string p = Path.Combine(root, name);
                return File.Exists(p) ? File.ReadAllBytes(p) : null;
            });
            // the files package.json names, looked up one by one: the folder is not listed - a folder
            // of tens of thousands of other files cost the store seconds at every start (folders - a driver's code - and
            // files nothing names are not the package's data either way)
            foreach (string f in NamedFiles(pk.Manifest)) if (File.Exists(Path.Combine(root, f))) pk.AddFile(f);
            return pk;
        }

        /// <summary>A data file of the package by its name ("photo.png"), or null when it has none.</summary>
        public byte[] ReadFile(string name)
        {
            if (_read == null || !IsPlainFileName(name)) return null;
            try { return _read(name); } catch { return null; }
        }

        /// <summary>
        /// A data file's name: no folders, no way out of the package ("..", "\", "/", ":"), and no name Windows keeps
        /// for a device ("con.png" from a zip made elsewhere is the console to Windows,
        /// whatever its extension - an import wrote to the device instead of a file).
        /// The device names are the app's one list (IsDeviceName): this one missed the superscript digits ("COM¹") and the
        /// console's CONIN$ and CONOUT$.
        /// </summary>
        public static bool IsPlainFileName(string name)
        {
            if (string.IsNullOrEmpty(name) || name.Length > 100) return false;
            if (name.IndexOfAny(new[] { '\\', '/', ':', '*', '?', '"', '<', '>', '|' }) >= 0) return false;
            foreach (char c in name) if (c < 0x20) return false;
            // compared as characters (ordinal), as every comparison of the app's own texts
            if (name == "." || name == ".." || name.StartsWith(".", StringComparison.Ordinal) || name.EndsWith(".", StringComparison.Ordinal) || name.EndsWith(" ", StringComparison.Ordinal)) return false;
            return !IsDeviceName(name);
        }

        /// <summary>
        /// The device names Windows reserves, after Microsoft's file-naming
        /// rules: CON, PRN, AUX, NUL, COM0-COM9 and LPT0-LPT9 - the superscript digits ¹ ² ³ counting as digits -, and the
        /// console's CONIN$ and CONOUT$ (Windows 11 writes such names as plain files; Windows 10 was not tried; which of the
        /// names a Windows version still keeps for a device differs). Here, in the file the package checker compiles with
        /// the rules (build\BuildCommon.ps1).
        /// </summary>
        static readonly string[] DeviceNames =
        {
            "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$",
            "COM0", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "COM¹", "COM²", "COM³",
            "LPT0", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9", "LPT¹", "LPT²", "LPT³"
        };

        /// <summary>
        /// true when Windows takes a file's name for a device (DeviceNames): the part before its first
        /// point, spaces at its end aside, is one of them, whatever follows - "AUX.json" and "con.backup.json" are devices on
        /// Windows 10 and before. The app's one test of it: a package's data files (IsPlainFileName), the store's file
        /// names (AppStore.SanitizeFileName) and - a package id is the name of the package's folder - the
        /// package rules' ids (PackageValidator.IsPackageId, IsDeviceId) ask it.
        /// </summary>
        public static bool IsDeviceName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            int dot = name.IndexOf('.');
            string stem = (dot >= 0 ? name.Substring(0, dot) : name).TrimEnd(' ');
            foreach (string r in DeviceNames)
                if (string.Equals(stem, r, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>
        /// A package's text - a name, a reason - in a language its package.json does not give, or null: the
        /// app's language packs hold the built-in packages' texts (L.Use sets this; language, English text). A language of
        /// the app is one file that way, and no package changes when a language comes. What a package translates itself wins.
        /// </summary>
        public static Func<string, string, string> Translator;

        /// <summary>The text of a package in a language: own = what the package gives for it, else the language pack's (Translator), else null.</summary>
        internal static string Translated(string own, string language, string english)
        {
            if (!string.IsNullOrEmpty(own)) return own;
            Func<string, string, string> t = Translator;
            string s = t != null && !string.IsNullOrEmpty(language) && !string.IsNullOrEmpty(english) ? t(language, english) : null;
            return string.IsNullOrEmpty(s) ? null : s;
        }

        /// <summary>The name to show in a language ("names": { "tr": … }, else the app's language pack), else the English one.</summary>
        public string DisplayName(string language)
        {
            Dictionary<string, object> names = PackageJson.GetObject(Manifest, "names");
            return Translated(names != null && language != null ? PackageJson.GetString(names, language) : null, language, Name) ?? Name;
        }

        /// <summary>
        /// A reason the package's driver gives (ISignalDriver.Access) in a language, from the package's
        /// own "reasons" - { "the English sentence, as the driver gives it": { "tr": "…" } } -, the way "names" translate
        /// its name; null when neither the package nor the app's language pack (Translator) gives it in that language.
        /// </summary>
        public string ReasonIn(string reason, string language)
        {
            if (string.IsNullOrEmpty(reason) || string.IsNullOrEmpty(language)) return null;
            Dictionary<string, object> reasons = PackageJson.GetObject(Manifest, "reasons");
            Dictionary<string, object> texts = reasons != null ? PackageJson.GetObject(reasons, reason) : null;
            return Translated(texts != null ? PackageJson.GetString(texts, language) : null, language, reason);
        }

        /// <summary>Compares two "x.y.z" versions (a missing or broken part counts as 0).</summary>
        public static int CompareVersions(string a, string b)
        {
            int[] x = VersionParts(a), y = VersionParts(b);
            for (int i = 0; i < 3; i++) if (x[i] != y[i]) return x[i].CompareTo(y[i]);
            return 0;
        }

        static int[] VersionParts(string v)
        {
            var r = new int[3];
            if (string.IsNullOrEmpty(v)) return r;
            string[] p = v.Split('.');
            for (int i = 0; i < 3 && i < p.Length; i++) int.TryParse(p[i], NumberStyles.None, CultureInfo.InvariantCulture, out r[i]);
            return r;
        }

        public override string ToString() { return Id + " " + Version + " (" + Type + ", " + (Source == PackageSource.Embedded ? "built in" : "user") + ")"; }
    }
}
