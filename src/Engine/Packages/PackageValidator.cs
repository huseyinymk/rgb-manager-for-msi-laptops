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
using System.Text.RegularExpressions;

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>
    /// The rules every package must keep, checked twice: by the build before the exe is compiled (the
    /// package checker, tools/package-check.cs) and by the app when it loads packages - an imported one included.
    /// Each broken rule gives one plain English sentence that names the package and what to change: "keyboard-x:
    /// the 'keyboard' zone uses LED id 0x29 twice." Self-contained (only Package, PackageJson and - for a keyboard's
    /// drawing - KeyboardDrawingData: it said the first two only), so the build can compile it on
    /// its own.
    ///
    /// The authority over the JSON schema (docs/schemas/package.schema.json): every rule
    /// of the schema is one of these, so a package these take the schema takes as well - a field these do not know is
    /// refused (a misspelled "colorCorection" silently lost its meaning), a field in the wrong form is said ("image": 5,
    /// "virtualKeys": {}, a "label" of a number were passed over), and a number or an id has the schema's form (a JSON
    /// number - not "5" as text -, a LED id a number or "0x" and hexadecimal digits). The build compares the schema's
    /// field lists with these (package-check --word-lists), and build\check.ps1 -All tries packages these take on the
    /// schema and packages they refuse.
    /// </summary>
    public static class PackageValidator
    {
        /// <summary>The largest picture file of a package (4 MB); PngCheck takes no larger one either.</summary>
        internal const int MaxImageBytes = 4 * 1024 * 1024;
        /// <summary>The most squares a strip's view shows per LED (a strip zone's "segments").</summary>
        public const int MaxStripSegments = 8;
        /// <summary>How much of the step from one of those squares to the next may be square (a strip zone's "squareSize").</summary>
        public const double MinSquareSize = 0.3, MaxSquareSize = 0.95;
        /// <summary>The highest "dimmest" a zone may name (DevicePackages.Dimmest): a quarter of a color's range - a brightness that starts above that would hardly dim.</summary>
        public const int MaxDimmest = 64;
        /// <summary>
        /// The sizes the app can draw. A zone's size and grid become arrays of the effects (a
        /// canvas cell per key unit or grid cell): "size": [1e9, 6] ran the render thread out of memory, and a keyboard
        /// of [0.4, 0.4] made a canvas without a cell. The largest keyboards are about 23 × 7 key units.
        /// </summary>
        public const int MaxZoneLeds = 4096, MaxGridSide = 256, MaxKeyboardHeight = 16;
        /// <summary>The most zones the LED mapping tool takes for a keyboard's "lightZones": a keyboard has hardly more keys to share them.</summary>
        public const int MaxLightZones = 128;
        const int MaxKeyboardWidth = 64;
        /// <summary>
        /// The longest package id: the id is the name of the package's folder, and an import
        /// keeps a replaced copy as "&lt;id&gt;-&lt;time&gt;" in the .replaced folder - a longer id ran the install past the
        /// Windows path limit (a path error half way, where the rules say it in a sentence). The tools suggested and
        /// asked for at most 60 already.
        /// </summary>
        public const int MaxIdLength = 60;
        /// <summary>
        /// The longest zone id. The LED mapping tool allowed 40 characters and the rules any length,
        /// so a package written by hand could carry an id the tool then refused to keep; now both take it from here.
        /// </summary>
        public const int MaxZoneIdLength = 40;
        // a package id and a zone id have one form: small letters and digits in groups joined by single dashes.
        // A zone id has no "#n": the app gives that to a second zone of one id (DeviceManager), a package
        // never does. One pattern for both: it was written out twice here and a third time in LedMap.
        // Every pattern of the rules ends with \z, the end of the text: .NET's "$" matches before
        // a line break at the end as well, so "logo" + a line break passed as a zone id (it skipped the standard ids' shape
        // rule and was installed), and an id, a version, a color or a language code with one passed too - where the JSON
        // schema's patterns (ECMAScript's "$") refuse them
        static readonly Regex IdFormat = new Regex("^[a-z0-9]+(-[a-z0-9]+)*\\z");

        /// <summary>
        /// A package id the rules take: the form above, at most MaxIdLength characters, and
        /// no name Windows keeps for a device (Package.IsDeviceName: "nul", "con", "com1"…) - the id
        /// is the name of the package's folder, and an import of "nul" passed the rules and failed half way through the
        /// install with the system's message. The LED mapping tool and the EC dump tool ask it too.
        /// </summary>
        public static bool IsPackageId(string id) { return !string.IsNullOrEmpty(id) && id.Length <= MaxIdLength && IdFormat.IsMatch(id) && !Package.IsDeviceName(id); }

        /// <summary>
        /// An id of the right form that is a name Windows keeps for a device ("nul", "com1"): what
        /// IsPackageId refuses it for, so that the rules and the two tools say that - and not "small letters, digits and
        /// dashes", which it has.
        /// </summary>
        public static bool IsDeviceId(string id) { return !string.IsNullOrEmpty(id) && IdFormat.IsMatch(id) && Package.IsDeviceName(id); }

        /// <summary>A zone id the rules take: the form above, at most MaxZoneIdLength characters (the LED mapping tool asks it too).</summary>
        public static bool IsZoneId(string id) { return !string.IsNullOrEmpty(id) && id.Length <= MaxZoneIdLength && IdFormat.IsMatch(id); }

        /// <summary>
        /// A word with its article, for every sentence that names a package type or a zone
        /// shape: "an ecMap", "a device". A fixed "a " before the type wrote "a ecMap".
        /// </summary>
        public static string WithArticle(string word)
        {
            string w = word ?? "";
            return (w.Length > 0 && "aeiouAEIOU".IndexOf(w[0]) >= 0 ? "an " : "a ") + w;
        }
        static readonly Regex VersionFormat = new Regex("^[0-9]+\\.[0-9]+\\.[0-9]+\\z");
        static readonly Regex HexId = new Regex("^[0-9a-fA-F]{4}\\z");
        static readonly string[] ZoneTypes = { "keyboard", "strip", "matrix", "point" };
        // which pixels of a point's picture light up ("lights"; DevicePackages.PictureLights in the engine -
        // repeated here so that the checker stands alone): the saturated ones, or the bright ones
        static readonly string[] PictureLights = { "colorful", "light" };
        // the edge of the laptop a strip runs along ("edge": DevicePackages.OnFrontEdge):
        // the front, below the keyboard - where an effect it and the keyboard both play is one picture across them
        static readonly string[] StripEdges = { "front" };
        /// <summary>A zone's "look": lights behind one frosted surface - an unbroken strip, or a lit touch pad (SmoothView; DevicePackages.Look).</summary>
        public const string LookTouchPad = "touchPad";
        const string LookSmooth = "smooth";
        static readonly string[] ZoneLooks = { LookSmooth, LookTouchPad };
        const int MaxSlats = 400;
        // what a key's own indicator LED can show (KeyIndicators in the engine - repeated here so that the checker stands alone)
        static readonly string[] IndicatorNames = { "fnLock", "mute", "micMute", "capsLock", "numLock", "scrollLock", "touchpadOff", "power" };
        // what a key switches together with Fn, where an effect shows it ("fn"; KeyFunctions in
        // the engine - repeated here so that the checker stands alone)
        static readonly string[] FnFunctions = { "touchpad", "performanceMode" };
        // the layouts a keyboard's keys may be printed in ("print"; the app's built-in tables,
        // KeyLayouts.Ids - repeated here so that the checker stands alone; a self-test compares the two)
        public static readonly string[] PrintLayouts = { "en-US", "en-GB", "tr-Q", "tr-F", "de-DE", "fr-FR" };
        // the standard yes / no signals (SignalNames.IsYesNo in the engine - repeated here so that the
        // checker stands alone): an indicator LED's color may follow one ("indicatorColor": the power LED amber while the
        // discrete GPU is on)
        static readonly string[] YesNoSignalNames =
        {
            "coolerBoost", "fnLock", "charging", "onAc", "mute", "micMute", "touchpadOff", "capsLock", "numLock", "scrollLock",
            "micInUse", "cameraInUse", "dgpuActive"
        };
        static readonly Regex HexColor = new Regex("^#[0-9a-fA-F]{6}\\z");
        // the standard signal names (SignalNames in the engine - repeated here so that the checker stands alone)
        static readonly string[] SignalNames =
        {
            "cpuTemp", "gpuTemp", "cpuFan", "gpuFan", "coolerBoost", "scenario", "fnLock",
            "cpuLoad", "memoryLoad", "gpuLoad", "diskActivity", "networkDown", "networkUp", "battery", "charging", "onAc",
            "volume", "screenBrightness", "mute", "micMute", "touchpadOff", "capsLock", "numLock", "scrollLock",
            "micInUse", "cameraInUse", "dgpuActive"
        };
        // the standard signals whose readings are value ids - the only ones a signal driver may give
        // "values" (SignalNames.IsEnumerated in the engine - repeated here so that the checker stands alone; the schema's
        // enumeratedSignalName is compared with it by the build)
        static readonly string[] EnumeratedSignalNames = { "scenario" };
        // what a reading of a package's own can be ("readings"; ReadingKind in the engine - repeated here so that
        // the checker stands alone): a number, yes / no, a choice of named values
        static readonly string[] ReadingKinds = { "number", "yesNo", "choice" };

        // ------------------------------------------------------------------ the fields

        // The fields each object of a package may have - any other is refused (KnownFields): until then a misspelled field
        // ("colorCorection", "boardz", "bitt") was passed over without a word and lost its meaning, though the guides ask
        // for editing by hand. The JSON schema lists the same fields (additionalProperties: false); the build compares the
        // two (package-check --word-lists prints these lists, build\build.ps1 holds them against the schema's).
        static readonly string[] PackageFields =
        {
            "$schema", "id", "type", "name", "names", "version", "author", "license", "description", "formerly", "requires",
            "match", "candidateLeds", "simulated", "ledIds", "notBeside", "kernelLights", "otherSoftware", "values", "readings", "reasons",
            "boards", "products", "families", "controllers", "generic", "status", "check", "driverOptions", "zones", "firmware", "signals"
        };
        static readonly string[] RequiresFields = { "driver", "library", "minVersion" };
        static readonly string[] MatchFields = { "vid", "pid", "interface", "featureReport", "outputReport", "tested" };
        static readonly string[] SignalValueFields = { "id", "name", "names", "aliases", "color" };
        static readonly string[] ReadingFields = { "kind", "name", "names", "unit", "min", "max", "step", "margin", "values" };
        // a number's own fields, and a choice's: on a reading of another kind they mean nothing
        static readonly string[] NumberReadingFields = { "unit", "min", "max", "step", "margin" };
        /// <summary>A point zone's "lid": its logo's center on the lid and its height, as shares of the lid; false: none, or one that does not read.</summary>
        public static bool LidPlace(Dictionary<string, object> zone, out double x, out double y, out double height)
        {
            x = y = height = 0;
            var lid = PackageJson.Get(zone, "lid") as Dictionary<string, object>;
            return lid != null && lid.Count == 3 && PackageJson.TryNumber(PackageJson.Get(lid, "x"), out x) && PackageJson.TryNumber(PackageJson.Get(lid, "y"), out y)
                   && PackageJson.TryNumber(PackageJson.Get(lid, "height"), out height) && height >= 0.05 && height <= 0.6 && x >= 0 && x <= 1 && y >= height / 2 && y <= 1 - height / 2;
        }

        static readonly string[] ZoneFields =
        {
            "id", "type", "name", "names", "words", "size", "image", "lights", "lid", "drawing", "print", "imageSize", "colorCorrection", "colorCorrectionOn", "products",
            "keys", "virtualKeys", "snapRows", "lightZones", "leds", "segments", "squareSize", "look", "slats", "edge", "dimmest", "fixedColor", "rows", "columns"
        };
        static readonly string[] KeyFields = { "led", "key", "label", "x", "y", "w", "h", "row", "group", "indicator", "indicatorColor", "fn", "photo" };
        static readonly string[] VirtualKeyFields = { "key", "label", "x", "y", "w", "h", "row", "photo" };
        static readonly string[] LedFields = { "led", "x", "y", "row" };
        static readonly string[] IndicatorColorFields = { "color", "signal", "signalColor" };
        static readonly string[] ColorChannels = { "r", "g", "b" };
        static readonly string[] CorrectionOnFields = { "products", "controllers", "r", "g", "b" };
        static readonly string[] EcSignalFields = { "address", "high", "bit", "on", "factor", "inverse", "offset", "unit", "valid", "max", "with", "values", "event", "verified" };
        static readonly string[] EcValueFields = { "value", "with", "name" };
        // the package fields of one type: on another type the rules passed them over unread, while the schema
        // an editor checks with read their form - "match": [{ "vid": 5 }] on a device package passed the rules alone.
        // ("status", "values", "reasons" and "otherSoftware" have rules of their own that name the type.)
        static readonly string[] LightDriverFields = { "match", "candidateLeds", "simulated", "ledIds", "notBeside", "kernelLights" };
        static readonly string[] DeviceFields = { "boards", "products", "families", "controllers", "generic", "check", "driverOptions", "zones" };
        static readonly string[] EcMapFields = { "firmware", "signals" };
        // the fields of a keyboard zone alone ("print" and "drawing" have sentences of their own)
        static readonly string[] KeyboardZoneFields = { "keys", "virtualKeys", "snapRows", "lightZones" };

        /// <summary>
        /// Every field of an object (o, named by where) is one of its known fields: one sentence for
        /// each that is not, with the fields it may have - most such a field is a misspelled one.
        /// </summary>
        static void KnownFields(string where, Dictionary<string, object> o, string[] known, List<string> errors)
        {
            if (o == null) return;
            foreach (string k in o.Keys)
                if (Array.IndexOf(known, k) < 0)
                    errors.Add(where + " has the field \"" + k + "\", which it cannot have - misspelled? Its fields: " + string.Join(", ", known) + ".");
        }

        // ------------------------------------------------------------------ the forms of values

        /// <summary>
        /// A JSON number (the schema's "number"). At first the rules read numbers with PackageJson.TryNumber, which
        /// takes text too ("5", "0x10"): a package the schema an editor checks it with refuses passed them.
        /// </summary>
        static bool IsNumber(object v, out double d)
        {
            d = 0;
            if (!(v is double)) return false;
            d = (double)v;
            return true;
        }

        /// <summary>A JSON whole number within an int (the schema's "integer"); text that reads as one is not.</summary>
        static bool IsWhole(object v, out int i)
        {
            i = 0;
            if (!(v is double)) return false;
            double d = (double)v;
            if (d != Math.Floor(d) || d < int.MinValue || d > int.MaxValue) return false;
            i = (int)d;
            return true;
        }

        /// <summary>
        /// An id the way the schema writes one (ledId, byteValue, keyCode): a JSON whole number, or "0x" and 1 to digits
        /// hexadecimal digits ("0x29"). The rules took decimal text ("41"), spaces around it and "0X29" as well.
        /// </summary>
        static bool IsCode(object v, int digits, out int value)
        {
            value = 0;
            if (v is double) return IsWhole(v, out value);
            var s = v as string;
            if (s == null || s.Length < 3 || s.Length > 2 + digits || s[0] != '0' || s[1] != 'x') return false;
            for (int k = 2; k < s.Length; k++)
            {
                char c = s[k];
                if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F'))) return false;
            }
            value = int.Parse(s.Substring(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
            return true;
        }

        /// <summary>A field that, when it is there, is a text (the schema's "string"); not there counts as one.</summary>
        static bool TextOrNone(Dictionary<string, object> o, string field) { object v = PackageJson.Get(o, field); return v == null || v is string; }

        /// <summary>
        /// Checks every package against the rules and against each other (requires); returns the sentences, empty = all fine.
        /// absent: where the packages are the ones in use (PackageStore), the sentences about a key that shows a
        /// reading no package has any more go there and break nothing - the key stays dark. A keyboard was left out for an EC
        /// map its owner had deleted. null (an import, the tools, the build) = they are errors as every other.
        /// </summary>
        public static List<string> ValidateAll(IList<Package> packages, List<string> absent = null)
        {
            var errors = new List<string>();
            var ids = new Dictionary<string, Package>(StringComparer.Ordinal);
            foreach (Package p in packages)
            {
                if (p == null) continue;
                Package other;
                if (p.Id.Length > 0 && ids.TryGetValue(p.Id, out other) && other.Source == p.Source)
                    errors.Add(p.Id + ": two packages have this id (" + other.Origin + ", " + p.Origin + ").");
                else if (p.Id.Length > 0) ids[p.Id] = p;
            }
            foreach (Package p in packages) if (p != null) Validate(p, ids, errors, absent);
            SameReadings(packages, errors);
            return errors;
        }

        /// <summary>
        /// One reading's id means one thing: two packages that declare it - the EC maps of two laptops with the same
        /// sensor - agree on what it is and in which unit, since a profile's condition ("above:vrmTemp" 90) goes from one
        /// laptop to the other. Said of the later one, the built-in packages first and then in the list's order (an import is
        /// last), so that a package of the user's never costs the laptop a built-in one.
        /// </summary>
        static void SameReadings(IList<Package> packages, List<string> errors)
        {
            var first = new Dictionary<string, KeyValuePair<Package, string>>(StringComparer.Ordinal);
            foreach (PackageSource source in new[] { PackageSource.Embedded, PackageSource.User })
                foreach (Package p in packages)
                {
                    Dictionary<string, object> own = p != null && p.Source == source ? PackageJson.GetObject(p.Manifest, "readings") : null;
                    if (own == null) continue;
                    foreach (KeyValuePair<string, object> kv in own)
                    {
                        var d = kv.Value as Dictionary<string, object>;
                        if (d == null) continue;
                        string unit = PackageJson.GetString(d, "unit") ?? "", what = PackageJson.GetString(d, "kind") + (unit.Length > 0 ? " in " + unit : "");
                        KeyValuePair<Package, string> had;
                        if (!first.TryGetValue(kv.Key, out had)) first[kv.Key] = new KeyValuePair<Package, string>(p, what);
                        else if (had.Value != what)
                            errors.Add(NameOf(p) + ": the reading \"" + kv.Key + "\" is " + what + " here and " + had.Value + " in " + had.Key.Id + " - one id is one reading, so the two agree on \"kind\" and \"unit\" (or this one takes another id).");
                    }
                }
        }

        /// <summary>
        /// The rules on one package among the packages in use - its driver must be there and of its
        /// kind, an EC map names only the values its driver declares... (this named a rule on EC
        /// maps' firmware that never was - the msi-ec driver takes several maps of one firmware on purpose) -: only the
        /// sentences about it, empty = none. A package of the same id
        /// among them is left out (it is the copy this one would replace). The LED mapping tool, the EC dump tool and an
        /// import ask this; each of them wrote the same loop out itself. Its sentences are picked by
        /// the name they start with (NameOf): picked by the id, a package without one had none - "fine".
        /// </summary>
        public static List<string> ValidateAmong(Package p, IEnumerable<Package> inUse)
        {
            var list = new List<Package>();
            if (inUse != null) foreach (Package q in inUse) if (q != null && q.Id != p.Id) list.Add(q);
            list.Add(p);
            string name = NameOf(p);
            var mine = new List<string>();
            foreach (string e in ValidateAll(list)) if (e.StartsWith(name + ":", StringComparison.Ordinal)) mine.Add(e);
            return mine;
        }

        /// <summary>
        /// How every sentence about a package starts: its id, or "(where it was read from)" when it
        /// has none. One rule for all of them: the sentences of the driver it needs and of its values took the id, and so
        /// started with a bare ":" for a package without one.
        /// </summary>
        static string NameOf(Package p) { return p.Id.Length > 0 ? p.Id : "(" + p.Origin + ")"; }

        /// <summary>Checks one package; known = every package by id (for requires). Appends to errors (absent: ValidateAll).</summary>
        public static void Validate(Package p, IDictionary<string, Package> known, List<string> errors, List<string> absent = null)
        {
            string name = NameOf(p);
            int before = errors.Count;
            if (p.Id.Length == 0) errors.Add(name + ": \"id\" is missing.");
            else if (!IdFormat.IsMatch(p.Id)) errors.Add(name + ": the id may have only small letters, digits and dashes (\"matrix-bar-logo-1st-version\").");
            else if (p.Id.Length > MaxIdLength) errors.Add(name + ": the id is at most " + MaxIdLength + " characters long (it has " + p.Id.Length + ").");
            else if (IsDeviceId(p.Id)) errors.Add(name + ": the id is a name Windows keeps for a device (CON, PRN, AUX, NUL, COM1, LPT1…) and cannot name the package's folder - choose another one.");
            if (p.Type.Length == 0) errors.Add(name + ": \"type\" is missing.");
            else if (!PackageTypes.IsKnown(p.Type)) errors.Add(name + ": \"" + p.Type + "\" is not a package type (" + string.Join(", ", PackageTypes.All) + ").");
            if (p.Name.Trim().Length == 0) errors.Add(name + ": \"name\" is missing.");
            if (!VersionFormat.IsMatch(p.Version)) errors.Add(name + ": \"version\" must look like 1.0.0.");
            if (p.Source == PackageSource.User && PackageTypes.IsCode(p.Type))
                errors.Add(name + ": " + WithArticle(p.Type) + " carries code and comes only with the app; it cannot be imported.");
            // the ids the package had before: package ids, none of them its own. Package ids
            // as the rules take them (IsPackageId, with the length): a former id of 70 characters passed the form alone
            object former = PackageJson.Get(p.Manifest, "formerly");
            if (former != null)
            {
                var fl = former as List<object>;
                bool ok = fl != null;
                if (ok) foreach (object o in fl) { var s = o as string; if (!IsPackageId(s) || s == p.Id) ok = false; }
                if (!ok) errors.Add(name + ": \"formerly\" lists the ids the package had before (package ids, not its own).");
            }

            // "status": only "design" (a design only: no LED ids, no driver - nobody has mapped it yet)
            object status = PackageJson.Get(p.Manifest, "status");
            if (status != null && !(p.Type == PackageTypes.Device && (status as string) == Package.DesignStatus))
                errors.Add(name + ": \"status\" is \"" + Package.DesignStatus + "\" (a device package that is a design only) or left out.");

            // the fields of package.json; the forms of its texts, its translated
            // names and the fields of one package type - each was passed over when it was wrong
            KnownFields(name + ": package.json", p.Manifest, PackageFields, errors);
            foreach (string f in new[] { "$schema", "author", "license", "description" })
                if (!TextOrNone(p.Manifest, f)) errors.Add(name + ": \"" + f + "\" is a text.");
            object names = PackageJson.Get(p.Manifest, "names");
            if (names != null)
            {
                var nd = names as Dictionary<string, object>;
                bool ok = nd != null;
                if (ok) foreach (KeyValuePair<string, object> kv in nd) { var s = kv.Value as string; if (!LanguageCode.IsMatch(kv.Key) || s == null || s.Trim().Length == 0) ok = false; }
                if (!ok) errors.Add(name + ": \"names\" gives the package's name by language code, a text each: { \"tr\": \"…\" }.");
            }
            OwnedFields(p, LightDriverFields, PackageTypes.LightDriver, errors);
            OwnedFields(p, DeviceFields, PackageTypes.Device, errors);
            OwnedFields(p, EcMapFields, PackageTypes.EcMap, errors);
            // "requires": an object of the driver's or the library's package id and a lowest version. A
            // "minVersion" that is no version ("abc") counted as 0.0.0 - every driver was new enough - and a driver or
            // library that is no id (a number) was passed over as if none were named
            object req = PackageJson.Get(p.Manifest, "requires");
            if (req != null)
            {
                var rd = req as Dictionary<string, object>;
                if (rd == null) errors.Add(name + ": \"requires\" is an object: { \"driver\": \"…\", \"minVersion\": \"1.0.0\" }.");
                else
                {
                    KnownFields(name + ": \"requires\"", rd, RequiresFields, errors);
                    foreach (string f in new[] { "driver", "library" })
                    {
                        object v = PackageJson.Get(rd, f);
                        if (v != null && !IsPackageId(v as string)) errors.Add(name + ": the " + f + " of \"requires\" is named by its package id (small letters, digits and dashes).");
                    }
                    object mv = PackageJson.Get(rd, "minVersion");
                    if (mv != null && !(mv is string && VersionFormat.IsMatch((string)mv))) errors.Add(name + ": \"minVersion\" of \"requires\" must look like 1.0.0.");
                }
            }

            // what the package needs (a design only has no driver yet)
            bool data = p.Type == PackageTypes.Device || p.Type == PackageTypes.EcMap;
            if (data && p.RequiresDriver.Length == 0 && !p.IsDesign) errors.Add(name + ": " + WithArticle(p.Type) + " package names the driver it needs (\"requires\": { \"driver\": … }).");
            Require(p, p.RequiresDriver, true, known, errors);
            Require(p, p.RequiresLibrary, false, known, errors);

            // "otherSoftware": the programs known to write to the same controllers or read the same machine (a
            // driver's or a library's): the app names the running ones in its log and waits for their start-up.
            // A name that ends in ".exe" is refused, as the sentence says: the app compares it with
            // the process names Windows gives (Process.ProcessName, which never has the extension), so it would never be
            // found. A dot inside a name is fine ("MSI.CentralServer").
            object other = PackageJson.Get(p.Manifest, "otherSoftware");
            if (other != null)
            {
                var ol = other as List<object>;
                bool ok = ol != null && ol.Count >= 1 && ol.Count <= MaxOtherSoftware && (p.Type == PackageTypes.LightDriver || p.Type == PackageTypes.SignalDriver || p.Type == PackageTypes.Library);
                if (ok)
                    foreach (object o in ol)
                    {
                        var s = o as string;
                        if (s == null || s.Trim().Length == 0 || s.Length > 64 || s.IndexOfAny(new[] { '\\', '/', ':', '*', '?', '"', '<', '>', '|' }) >= 0
                            || s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) ok = false;
                    }
                if (!ok) errors.Add(name + ": \"otherSoftware\" (a driver's or a library's) lists 1 to " + MaxOtherSoftware + " process names of other programs, without \".exe\" (\"MyVendorService\").");
            }

            // "values": the values of a signal driver's enumerated signals (the performance mode, scenario) - the ids
            // its readings and saved trigger conditions use, the names people see and their translations; the engine knew
            // MSI Center's four scenario names itself until then
            object values = PackageJson.Get(p.Manifest, "values");
            if (values != null) ValidateSignalValues(p, values, errors);

            // "readings": the readings a signal driver or an EC map brings beside the standard ones
            object readings = PackageJson.Get(p.Manifest, "readings");
            if (readings != null) ValidateReadings(p, readings, errors);

            // "reasons": a driver's own translations of the reasons it gives (Access; INeedsRights) - the
            // English sentence as the driver gives it, then its text by language code; the app's language pack keeps none
            object reasons = PackageJson.Get(p.Manifest, "reasons");
            if (reasons != null) ValidateReasons(p, reasons, errors);

            if (errors.Count > before) return;   // the rest reads fields that may be broken
            switch (p.Type)
            {
                case PackageTypes.Device: ValidateDevice(p, known, errors, absent); break;
                case PackageTypes.EcMap: ValidateEcMap(p, known, errors); break;
                case PackageTypes.LightDriver: ValidateLightDriver(p, errors); break;
            }
        }

        // ------------------------------------------------------------------ a driver's reasons

        /// <summary>The longest sentence a driver's "reasons" may carry (the English one or a translation).</summary>
        const int MaxReasonLength = 400;

        /// <summary>
        /// "reasons": { "The English sentence, as Access gives it.": { "tr": "…" } } - a driver's only; each sentence
        /// and each translation a text of 1 to 400 characters, the translations by language code (Package.ReasonIn).
        /// </summary>
        static void ValidateReasons(Package p, object reasons, List<string> errors)
        {
            string n = NameOf(p);
            if (p.Type != PackageTypes.SignalDriver && p.Type != PackageTypes.LightDriver) { errors.Add(n + ": \"reasons\" belongs to a driver (the translations of the reasons it gives)."); return; }
            var all = reasons as Dictionary<string, object>;
            bool ok = all != null && all.Count > 0;
            if (ok)
                foreach (KeyValuePair<string, object> r in all)
                {
                    var texts = r.Value as Dictionary<string, object>;
                    if (!ReasonText(r.Key) || texts == null || texts.Count == 0) { ok = false; break; }
                    foreach (KeyValuePair<string, object> t in texts) if (!LanguageCode.IsMatch(t.Key) || !ReasonText(t.Value)) ok = false;
                }
            if (!ok) errors.Add(n + ": \"reasons\" gives the reasons its driver gives in other languages - the English sentence, then its text by language code, texts of 1 to " + MaxReasonLength + " characters: { \"…\": { \"tr\": \"…\" } }.");
        }

        static bool ReasonText(object v) { string s = v as string; return s != null && s.Trim().Length > 0 && s.Length <= MaxReasonLength; }

        // ------------------------------------------------------------------ a signal driver's values

        /// <summary>The most values one enumerated signal may have, and the most other names ("aliases") one value may list.</summary>
        const int MaxSignalValues = 32, MaxValueAliases = 8;
        // a value's id: what readings and saved conditions keep ("extreme", "superBattery") - never shown, never translated
        static readonly Regex ValueIdFormat = new Regex("^[a-z][A-Za-z0-9]{0,39}\\z");

        /// <summary>
        /// "values": { "scenario": [ { "id": "extreme", "name": "Extreme Performance", "names": { "tr": "…" }, "aliases": ["Turbo"] } ] }
        /// - a signal driver's only; standard enumerated signal names (the scenario); per signal 1 to 32 values in the
        /// order of its readings, each with an id of its own (a small letter, then letters and digits, at most 40), a name
        /// of 1 to 80 characters, translations by language code and up to 8 other names people use for it - and
        /// a "color" "#rrggbb" that stands for it where a key shows the value.
        /// </summary>
        static void ValidateSignalValues(Package p, object values, List<string> errors)
        {
            string n = NameOf(p);
            if (p.Type != PackageTypes.SignalDriver) { errors.Add(n + ": \"values\" belongs to a signal driver (the values of its enumerated signals)."); return; }
            var all = values as Dictionary<string, object>;
            // an empty object too: it names no signal (the schema asks for one at least)
            if (all == null || all.Count == 0) { errors.Add(n + ": \"values\" is an object: a standard signal name and its values ({ \"scenario\": [ { \"id\": \"…\", \"name\": \"…\" } ] })."); return; }
            foreach (KeyValuePair<string, object> kv in all)
            {
                string sn = n + ": the values of \"" + kv.Key + "\"";
                if (Array.IndexOf(SignalNames, kv.Key) < 0) { errors.Add(n + ": \"values\" names \"" + kv.Key + "\", which is not a standard signal name (" + string.Join(", ", SignalNames) + ") - the values of a reading of your own stand in its entry of \"readings\"."); continue; }
                // values only for an enumerated signal: the engine reads no other signal as a value id,
                // and the EC dump tool would have mapped a yes / no signal (the fan boost) as named byte values
                if (Array.IndexOf(EnumeratedSignalNames, kv.Key) < 0) { errors.Add(n + ": \"values\" names \"" + kv.Key + "\", whose readings are numbers or yes / no - only an enumerated signal has values (" + string.Join(", ", EnumeratedSignalNames) + ")."); continue; }
                ValueList(sn, kv.Value, errors);
            }
        }

        /// <summary>The values of one enumerated signal - a standard one's, or a choice of a package's own (ValidateSignalValues has the form). sn = how a sentence about them starts: "the values of …".</summary>
        static void ValueList(string sn, object value, List<string> errors)
        {
            var list = value as List<object>;
            if (list == null || list.Count == 0 || list.Count > MaxSignalValues) { errors.Add(sn + " are a list of 1 to " + MaxSignalValues + " values, in the order of its readings."); return; }
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (object o in list)
            {
                var v = o as Dictionary<string, object>;
                string id = v != null ? PackageJson.GetString(v, "id") : null;
                if (id == null || !ValueIdFormat.IsMatch(id)) { errors.Add(sn + ": every value has an \"id\" - a small letter, then letters and digits, at most 40 (\"superBattery\")."); continue; }
                if (!ids.Add(id)) errors.Add(sn + ": the id \"" + id + "\" is there twice.");
                KnownFields(sn + ": \"" + id + "\"", v, SignalValueFields, errors);
                if (!WordText(PackageJson.Get(v, "name"))) errors.Add(sn + ": \"" + id + "\" needs a \"name\" of 1 to " + MaxZoneWordLength + " characters.");
                Names(sn + ": \"names\" of \"" + id + "\"", v, errors);
                object aliases = PackageJson.Get(v, "aliases");
                if (aliases != null)
                {
                    var al = aliases as List<object>;
                    bool ok = al != null && al.Count >= 1 && al.Count <= MaxValueAliases;
                    if (ok) foreach (object a in al) if (!WordText(a)) ok = false;
                    if (!ok) errors.Add(sn + ": \"aliases\" of \"" + id + "\" lists 1 to " + MaxValueAliases + " other names, texts of 1 to " + MaxZoneWordLength + " characters.");
                }
                // the color that stands for the value where a key shows it (the lock-key effect's
                // performance-mode key starts with it; the user's color wins)
                object color = PackageJson.Get(v, "color");
                if (color != null && !(color is string && HexColor.IsMatch((string)color)))
                    errors.Add(sn + ": \"color\" of \"" + id + "\" is a color \"#rrggbb\" (the one a key shows for it).");
            }
        }

        /// <summary>The "names" of a value or a reading: its name by language code, texts of 1 to 80 characters; where = how the sentence starts.</summary>
        static void Names(string where, Dictionary<string, object> owner, List<string> errors)
        {
            object names = PackageJson.Get(owner, "names");
            if (names == null) return;
            var d = names as Dictionary<string, object>;
            bool ok = d != null;
            if (ok) foreach (KeyValuePair<string, object> t in d) if (!LanguageCode.IsMatch(t.Key) || !WordText(t.Value)) ok = false;
            if (!ok) errors.Add(where + " gives its name by language code, a text of 1 to " + MaxZoneWordLength + " characters each: { \"tr\": \"…\" }.");
        }

        // ------------------------------------------------------------------ the readings a package brings

        /// <summary>The most readings one package may bring, and the longest unit of a number.</summary>
        const int MaxReadings = 64, MaxUnitLength = 12;

        /// <summary>The id of a reading of a package's own: a small letter, then letters and digits, at most 40 ("vrmTemp") - the form of the standard names, which it may not be.</summary>
        public static bool IsReadingId(string id) { return id != null && ValueIdFormat.IsMatch(id); }

        /// <summary>
        /// "readings" (Reading, docs/guides/signal-drivers.md): a signal driver's or an EC map's, 1 to 64 of them; each under an
        /// id that no standard signal has, with its kind and its name - a number with its range (and a unit, a step, a margin),
        /// a choice with its values.
        /// </summary>
        static void ValidateReadings(Package p, object readings, List<string> errors)
        {
            string n = NameOf(p);
            if (p.Type != PackageTypes.SignalDriver && p.Type != PackageTypes.EcMap) { errors.Add(n + ": \"readings\" belongs to a signal driver or an EC map (the readings it brings beside the standard ones)."); return; }
            var all = readings as Dictionary<string, object>;
            if (all == null || all.Count == 0 || all.Count > MaxReadings) { errors.Add(n + ": \"readings\" is an object of 1 to " + MaxReadings + " readings: { \"vrmTemp\": { \"kind\": \"number\", \"name\": \"…\", \"unit\": \"°C\", \"min\": 30, \"max\": 110 } }."); return; }
            foreach (KeyValuePair<string, object> kv in all)
            {
                string rn = n + ": the reading \"" + kv.Key + "\"";
                if (!IsReadingId(kv.Key)) errors.Add(rn + ": its id is a small letter, then letters and digits, at most 40 (\"vrmTemp\").");
                else if (Array.IndexOf(SignalNames, kv.Key) >= 0) errors.Add(rn + " is a standard signal: give it under its name without declaring it.");
                var d = kv.Value as Dictionary<string, object>;
                if (d == null) { errors.Add(rn + " is not an object."); continue; }
                KnownFields(rn, d, ReadingFields, errors);
                string kind = PackageJson.GetString(d, "kind");
                if (Array.IndexOf(ReadingKinds, kind) < 0) { errors.Add(rn + ": \"kind\" is one of " + string.Join(", ", ReadingKinds) + "."); continue; }
                if (!WordText(PackageJson.Get(d, "name"))) errors.Add(rn + " needs a \"name\" of 1 to " + MaxZoneWordLength + " characters.");
                Names(rn + ": \"names\"", d, errors);
                if (kind != "number") foreach (string f in NumberReadingFields) if (PackageJson.Get(d, f) != null) errors.Add(rn + ": \"" + f + "\" belongs to a number - this is \"" + kind + "\".");
                object values = PackageJson.Get(d, "values");
                if (kind == "choice") ValueList(rn + ": the values", values, errors);
                else if (values != null) errors.Add(rn + ": \"values\" belongs to a choice - this is \"" + kind + "\".");
                if (kind != "number") continue;
                object unit = PackageJson.Get(d, "unit");
                if (unit != null && !(unit is string && ((string)unit).Trim().Length > 0 && ((string)unit).Length <= MaxUnitLength)) errors.Add(rn + ": \"unit\" is a text of 1 to " + MaxUnitLength + " characters (\"°C\", \"rpm\"), or left out.");
                double min, max, x;
                bool range = IsNumber(PackageJson.Get(d, "min"), out min) & IsNumber(PackageJson.Get(d, "max"), out max);
                if (!range || min >= max || min < -MaxReadingNumber || max > MaxReadingNumber) { errors.Add(rn + " needs its range: \"min\" and \"max\", two numbers within a million of 0, the first below the second."); continue; }
                if (PackageJson.Get(d, "step") != null && (!IsNumber(PackageJson.Get(d, "step"), out x) || x < 0.001 || x > max - min)) errors.Add(rn + ": \"step\" is a number from 0.001 to its range (a condition's mark moves by it).");
                if (PackageJson.Get(d, "margin") != null && (!IsNumber(PackageJson.Get(d, "margin"), out x) || x < 0 || x > max - min)) errors.Add(rn + ": \"margin\" is a number from 0 to its range (how far past its mark a condition lets go).");
            }
        }

        /// <summary>The largest number a reading's range may reach.</summary>
        const double MaxReadingNumber = 1e6;

        /// <summary>
        /// What a signal is: "number", "yesNo" or "choice" - a standard one by its name, one a package brings by its entry of
        /// "readings" in one of these packages (d: that entry) -, null for a name nobody knows.
        /// </summary>
        static string KindOfSignal(string signal, IEnumerable<Package> among, out Dictionary<string, object> d)
        {
            d = null;
            if (Array.IndexOf(YesNoSignalNames, signal) >= 0) return "yesNo";
            if (Array.IndexOf(EnumeratedSignalNames, signal) >= 0) return "choice";
            if (Array.IndexOf(SignalNames, signal) >= 0) return "number";
            if (signal != null && among != null)
                foreach (Package p in among)
                {
                    Dictionary<string, object> own = p != null ? PackageJson.GetObject(p.Manifest, "readings") : null;
                    d = own != null ? PackageJson.GetObject(own, signal) : null;
                    if (d != null) return PackageJson.GetString(d, "kind");
                }
            return null;
        }

        /// <summary>
        /// The state a key shows is one the packages in use have: a yes / no signal, or - choice - one of named values. Else the
        /// sentence, about a reading nobody has where that breaks nothing (absent: ValidateAll).
        /// </summary>
        static void KeyState(string id, bool choice, string sentence, IDictionary<string, Package> known, List<string> errors, List<string> absent)
        {
            Dictionary<string, object> reading;
            string kind = KindOfSignal(id, known != null ? known.Values : null, out reading);
            if (kind == "yesNo" || (choice && kind == "choice")) return;
            (absent != null && kind == null && IsReadingId(id) ? absent : errors).Add(sentence);
        }

        /// <summary>
        /// The value ids a signal reads as: the ones a signal driver's package declares for a standard one ("values"), a
        /// reading's own (reading: its entry of "readings"); null when there are none.
        /// </summary>
        static HashSet<string> DeclaredValueIds(Package driver, string signal, Dictionary<string, object> reading)
        {
            Dictionary<string, object> all = reading == null && driver != null ? PackageJson.GetObject(driver.Manifest, "values") : null;
            List<object> list = reading != null ? PackageJson.GetArray(reading, "values") : all != null ? PackageJson.GetArray(all, signal) : null;
            if (list == null) return null;
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (object o in list)
            {
                var v = o as Dictionary<string, object>;
                string id = v != null ? PackageJson.GetString(v, "id") : null;
                if (!string.IsNullOrEmpty(id)) ids.Add(id);
            }
            return ids;
        }

        /// <summary>
        /// The fields of one package type on a package of another known type: refused, naming
        /// the type they belong to - the rules read them only on their own type and passed them over elsewhere.
        /// </summary>
        static void OwnedFields(Package p, string[] fields, string owner, List<string> errors)
        {
            if (p.Type == owner || !PackageTypes.IsKnown(p.Type)) return;   // a package of no known type has its sentence already
            foreach (string f in fields)
                if (PackageJson.Get(p.Manifest, f) != null) errors.Add(NameOf(p) + ": \"" + f + "\" belongs to " + WithArticle(owner) + " package - this is " + WithArticle(p.Type) + ".");
        }

        static void Require(Package p, string id, bool driver, IDictionary<string, Package> known, List<string> errors)
        {
            if (id.Length == 0) return;
            string n = NameOf(p);
            Package other;
            if (known == null || !known.TryGetValue(id, out other))
            {
                errors.Add(n + ": it needs the " + (driver ? "driver" : "library") + " \"" + id + "\", which is not there.");
                return;
            }
            // the driver of the package's kind: a device package's lights are a light driver's, an
            // EC map's readings a signal driver's - a device package that named the EC's signal driver (or an EC map a light
            // driver) passed, was installed and was never used. A code package may need a driver of either kind.
            string want = !driver ? PackageTypes.Library : p.Type == PackageTypes.Device ? PackageTypes.LightDriver : p.Type == PackageTypes.EcMap ? PackageTypes.SignalDriver : null;
            bool ok = want != null ? other.Type == want : other.Type == PackageTypes.LightDriver || other.Type == PackageTypes.SignalDriver;
            if (!ok) errors.Add(n + ": \"" + id + "\" is " + WithArticle(other.Type) + ", not " + (want != null ? WithArticle(want) : "a driver") + (want != null && driver ? " - " + WithArticle(p.Type) + " package needs " + WithArticle(want) : "") + ".");
            else if (p.RequiresMinVersion.Length > 0 && Package.CompareVersions(other.Version, p.RequiresMinVersion) < 0)
                errors.Add(n + ": it needs " + id + " " + p.RequiresMinVersion + " or later; " + other.Version + " is there.");
        }

        // ------------------------------------------------------------------ device packages (docs/guides/device-packages.md)

        /// <summary>The LED ids a device package may use without a word from its driver (LedPoint.Id is an int).</summary>
        public const int MaxLedId = 0xFFFF;

        /// <summary>
        /// The LED ids a light driver can address: its package's "candidateLeds" (e.g. "0x00-0xFF": the SteelSeries
        /// controllers' one byte), else 0..MaxLedId. rangeText gets the range as the sentences write it.
        /// </summary>
        public static void LedRange(Package driver, out int min, out int max, out string rangeText)
        {
            min = 0; max = MaxLedId; rangeText = "0.." + MaxLedId;
            string c = driver != null ? PackageJson.GetString(driver.Manifest, "candidateLeds") : null;
            if (string.IsNullOrEmpty(c)) return;
            int dash = c.IndexOf('-', 1);
            int a, b;
            if (dash > 0 && PackageJson.TryInt(c.Substring(0, dash).Trim(), out a) && PackageJson.TryInt(c.Substring(dash + 1).Trim(), out b) && a >= 0 && b >= a && b <= MaxLedId)
            {
                min = a; max = b; rangeText = c.Trim() + " (what " + driver.Id + " can address)";
            }
        }

        /// <summary>
        /// The smallest key, across and down, in key units: the LED mapping tool writes places to
        /// thousandths, so a key of 0.0004 (which the rules took: w and h above 0 was all) became 0 and the tool's own
        /// package was refused; the smallest key of the packages is 0.525 high, the tool drags keys down to 0.25.
        /// </summary>
        const double MinKeySize = 0.05;

        static void ValidateDevice(Package p, IDictionary<string, Package> known, List<string> errors, List<string> absent)
        {
            string n = NameOf(p);
            Package driver = null;
            if (known != null && p.RequiresDriver.Length > 0) known.TryGetValue(p.RequiresDriver, out driver);
            int minLed, maxLed;
            string ledRange;
            LedRange(driver, out minLed, out maxLed, out ledRange);
            bool design = p.IsDesign;
            List<object> zones = PackageJson.GetArray(p.Manifest, "zones");
            if (zones == null || zones.Count == 0) { errors.Add(n + ": \"zones\" is missing or empty - a device has at least one zone."); return; }
            var zoneIds = new HashSet<string>(StringComparer.Ordinal);
            var leds = new Dictionary<int, string>();   // LED id -> the zone that uses it (unique across the device)
            var zoneLeds = new Dictionary<string, HashSet<int>>(StringComparer.Ordinal);
            foreach (object zo in zones)
            {
                var z = zo as Dictionary<string, object>;
                if (z == null) { errors.Add(n + ": every entry of \"zones\" is an object."); continue; }
                string zid = PackageJson.GetString(z, "id") ?? "";
                string zn = "the '" + zid + "' zone";
                if (!IdFormat.IsMatch(zid)) { errors.Add(n + ": a zone id may have only small letters, digits and dashes (\"keyboard\", \"bar\") - \"" + zid + "\" does not."); continue; }
                // the length the LED mapping tool keeps (IsZoneId): until then any length passed here
                if (zid.Length > MaxZoneIdLength) { errors.Add(n + ": a zone id is at most " + MaxZoneIdLength + " characters long - \"" + zid + "\" has " + zid.Length + "."); continue; }
                if (!zoneIds.Add(zid)) errors.Add(n + ": two zones have the id '" + zid + "'.");
                string type = PackageJson.GetString(z, "type") ?? "";
                if (Array.IndexOf(ZoneTypes, type) < 0) { errors.Add(n + ": " + zn + " has the type \"" + type + "\"; a zone is a keyboard, a strip, a matrix or a point."); continue; }
                // the zone's fields, its name a text, and the fields of one shape on that
                // shape alone: on another one they were passed over unread (where the schema read their form)
                KnownFields(n + ": " + zn, z, ZoneFields, errors);
                if (!TextOrNone(z, "name")) errors.Add(n + ": the \"name\" of " + zn + " is a text.");
                foreach (string f in KeyboardZoneFields)
                    if (type != "keyboard" && PackageJson.Get(z, f) != null) errors.Add(n + ": \"" + f + "\" is for a keyboard - " + zn + " is " + WithArticle(type) + ".");
                if (type == "keyboard" && PackageJson.Get(z, "leds") != null) errors.Add(n + ": " + zn + " is a keyboard: its keys carry its LEDs (\"leds\" is for a strip, a matrix or a point).");
                if (type != "matrix" && PackageJson.Get(z, "columns") != null) errors.Add(n + ": \"columns\" is for a matrix (its grid) - " + zn + " is " + WithArticle(type) + ".");
                if ((type == "strip" || type == "point") && PackageJson.Get(z, "rows") != null) errors.Add(n + ": \"rows\" is for a matrix or a keyboard - " + zn + " is " + WithArticle(type) + ".");
                // the standard ids carry their shape: a profile keeps its designs by zone id, and a
                // design made for the keyboard must not land on a strip (nor the app's keyboard layout be looked for in one)
                // (the ids are ZoneIds' - written out here so that the checker stands alone)
                string shapeOfId = zid == "keyboard" ? "keyboard" : zid == "bar" ? "strip" : zid == "logo" ? "point" : null;
                if (shapeOfId != null && type != shapeOfId && !(zid == "bar" && type == "matrix"))
                    errors.Add(n + ": the id '" + zid + "' is the standard " + shapeOfId + " zone's" + (zid == "bar" ? " (a strip or a matrix)" : "") + " - " + zn + " is " + WithArticle(type) + "; give it another id.");
                double w, h;
                if (!Size(z, out w, out h)) { errors.Add(n + ": " + zn + " needs \"size\": [width, height] with two positive numbers."); continue; }
                if (type == "keyboard" && (w < 1 || h < 1 || w > MaxKeyboardWidth || h > MaxKeyboardHeight))
                { errors.Add(n + ": " + zn + " is a keyboard of 1.." + MaxKeyboardWidth + " × 1.." + MaxKeyboardHeight + " key units (its \"size\" is " + w.ToString(CultureInfo.InvariantCulture) + " × " + h.ToString(CultureInfo.InvariantCulture) + ")."); continue; }
                if (w > MaxZoneLeds || h > MaxZoneLeds)
                { errors.Add(n + ": the \"size\" of " + zn + " is at most " + MaxZoneLeds + " × " + MaxZoneLeds + "."); continue; }
                // the zone's picture: its file name, when "image" is a text - the picture's rules below
                // (imageSize, lights, the keys' photo) asked whether the field was there at all, so "image": true passed them,
                // and Image passed over a picture that was no text
                string image = PackageJson.GetString(z, "image"), drawing = PackageJson.GetString(z, "drawing");
                var own = new HashSet<int>();
                zoneLeds[zid] = own;
                if (type == "keyboard")
                {
                    // a zone keyboard - one LED colors every key of its zone - says how many zones its
                    // keys light in. It was a design only while the app mapped one LED to one key; the keys of a
                    // zone share its LED id now (KeyboardLayout), and the keyboard has at most that many ids - the LED mapping
                    // tool finds them zone by zone (docs/guides/device-packages.md, section 7)
                    int zonesLit = 0;
                    object lightZones = PackageJson.Get(z, "lightZones");
                    if (lightZones != null && (!IsWhole(lightZones, out zonesLit) || zonesLit < 1 || zonesLit > MaxZoneLeds))   // 1: MSI's keyboards of one color for all keys
                    {
                        errors.Add(n + ": \"lightZones\" of " + zn + " (how many zones one LED each lights) is a whole number 1.." + MaxZoneLeds + ".");
                        zonesLit = 0;
                    }
                    List<object> keys = PackageJson.GetArray(z, "keys");
                    if (keys == null || keys.Count == 0) { errors.Add(n + ": " + zn + " is a keyboard and needs \"keys\"."); continue; }
                    if (keys.Count > MaxZoneLeds) { errors.Add(n + ": " + zn + " has " + keys.Count + " keys; a zone has at most " + MaxZoneLeds + "."); continue; }
                    // the key rows become arrays of the effects (Snake's board, Stack's well:
                    // columns × rows cells) - "rows": 100000000 ran them out of memory; a key's row lies within them
                    int kbRows = MaxKeyboardHeight;
                    object rowsValue = PackageJson.Get(z, "rows");
                    if (rowsValue != null && (!IsWhole(rowsValue, out kbRows) || kbRows < 1 || kbRows > MaxKeyboardHeight))
                    {
                        errors.Add(n + ": \"rows\" of " + zn + " (its key rows) is a whole number 1.." + MaxKeyboardHeight + ".");
                        kbRows = MaxKeyboardHeight;
                    }
                    object snap = PackageJson.Get(z, "snapRows");
                    if (snap != null && !(snap is bool)) errors.Add(n + ": \"snapRows\" of " + zn + " is true or false.");
                    // with a picture every key needs its cap in it (the view shows the picture or draws the keys, never half of each)
                    bool picture = image != null;
                    int i = 0, withPhoto = 0, withoutPhoto = 0;
                    string firstWithout = null;
                    var fnKeys = new Dictionary<string, string>(StringComparer.Ordinal);   // "fn" -> the first key that has it
                    var placed = new List<PlacedKey>();   // every key with a readable cap, for the overlap rule below
                    // a key code -> the first key (or virtual key) that has it: a press reaches that one
                    // alone (KeyboardLayout keeps the first), so a second key of the code never lit for a press
                    var codes = new Dictionary<int, string>();
                    foreach (object ko in keys)
                    {
                        i++;
                        var k = ko as Dictionary<string, object>;
                        string where = n + ": key " + i + " of " + zn;
                        if (k == null) { errors.Add(where + " is not an object."); continue; }
                        int led = -1, key;
                        // a design only has keys without LED ids (and, where they are not known, without key codes)
                        bool hasLed = PackageJson.Get(k, "led") != null;
                        if (hasLed ? !IsCode(PackageJson.Get(k, "led"), 4, out led) || led < minLed || led > maxLed : !design)
                        { errors.Add(where + " needs \"led\": its LED id, " + ledRange + "."); continue; }
                        string lh = hasLed ? "0x" + led.ToString("X2") : "";
                        string at = hasLed ? " (LED " + lh + ")" : " ('" + (PackageJson.GetString(k, "label") ?? "?") + "')";
                        bool hasKey = PackageJson.Get(k, "key") != null;
                        bool keyOk = hasKey && IsCode(PackageJson.Get(k, "key"), 2, out key) && key >= 1 && key <= 255;
                        if (hasKey ? !keyOk : !design)
                            errors.Add(where + at + " needs \"key\": the key's HID usage code, 0x01..0xFF.");
                        if (keyOk) Code(codes, PackageJson.Get(k, "key"), "key " + i, where + at, errors);
                        KnownFields(where + at, k, KeyFields, errors);
                        foreach (string f in new[] { "label", "group" }) if (!TextOrNone(k, f)) errors.Add(where + at + ": \"" + f + "\" is a text.");
                        // on a zone keyboard a LED id comes back on every key of its zone; another zone's id is
                        // still refused (Led)
                        if (hasLed && !(zonesLit > 0 && own.Contains(led))) Led(n, zn, zid, led, leds, own, errors);
                        Rect(where + at, k, w, h, errors);
                        Place(placed, k, KeyName(i, PackageJson.GetString(k, "label"), lh));
                        if (!RowFits(k, kbRows)) errors.Add(where + at + ": \"row\" is a whole number 0.." + (kbRows - 1) + " (the zone's key rows).");
                        Photo(where + at, k, z, picture, errors);
                        object ind = PackageJson.Get(k, "indicator");
                        // any yes / no signal, a package's own too: the seven names were the reference machine's LEDs
                        if (ind != null && Array.IndexOf(IndicatorNames, ind as string) < 0)
                            KeyState(ind as string, false, where + at + ": \"indicator\" is one of " + string.Join(", ", IndicatorNames) + ", another standard yes / no signal, or a yes / no reading a package in use brings (it is \"" + ind + "\").", known, errors, absent);
                        // the indicator LED's colors: an object of hex colors and a yes / no signal
                        object light = PackageJson.Get(k, "indicatorColor");
                        if (light != null) IndicatorColor(where + at, light, ind != null, known, errors, absent);
                        // what the key switches with Fn: a known function, on one key of the zone
                        // (the lock-key effect lights THE key of a function)
                        object fnv = PackageJson.Get(k, "fn");
                        if (fnv != null)
                        {
                            string fn = fnv as string, first;
                            if (Array.IndexOf(FnFunctions, fn) < 0)   // the state a key switches: a yes / no signal, or a choice
                                KeyState(fn, true, where + at + ": \"fn\" is one of " + string.Join(", ", FnFunctions) + ", a standard yes / no signal (coolerBoost), or a yes / no reading or a choice a package in use brings (it is \"" + fnv + "\").", known, errors, absent);
                            if (fn != null && fnKeys.TryGetValue(fn, out first)) errors.Add(where + at + ": \"fn\": \"" + fn + "\" is on " + first + " already - one key of a zone switches it.");
                            else if (fn != null) fnKeys[fn] = "key " + i;
                        }
                        if (PackageJson.Get(k, "photo") != null) withPhoto++;
                        else { withoutPhoto++; if (firstWithout == null) firstWithout = "key " + i + (hasLed ? ", LED " + lh : ""); }
                    }
                    // the keys need their cap in the picture; a virtual key may have one (the view draws a virtual
                    // key's cap where it has one, and the LED mapping tool keeps the picture whatever its virtual keys have)
                    if (picture && withoutPhoto > 0)
                        errors.Add(n + ": " + zn + " has a picture, so every key needs its \"photo\" rectangle in it - " + (withoutPhoto == 1 ? "1 key has" : withoutPhoto + " keys have") + " none (the first: " + firstWithout + "). Without \"image\" the view draws the keys itself.");
                    if (!picture && withPhoto > 0)
                        errors.Add(n + ": " + (withPhoto == 1 ? "1 key of " + zn + " has" : withPhoto + " keys of " + zn + " have") + " a \"photo\" rectangle, but the zone has no \"image\".");   // ("1 key(s)")
                    if (zonesLit > 0 && own.Count > zonesLit)
                        errors.Add(n + ": " + zn + " lights its keys in " + zonesLit + " zones (\"lightZones\") and gives " + own.Count + " LED ids - one id per zone, at most " + zonesLit + ".");
                    object virtValue = PackageJson.Get(z, "virtualKeys");
                    List<object> virt = virtValue as List<object>;
                    if (virtValue != null && virt == null) errors.Add(n + ": \"virtualKeys\" of " + zn + " is a list of keys without a LED ([ { \"key\": \"0x2C\", \"x\": …, \"y\": …, \"w\": …, \"h\": … } ]).");
                    int virtualWithPhoto = 0;   // the virtual keys with a "photo", for the zone's sentence below
                    if (virt != null)
                        foreach (object vo in virt)
                        {
                            var v = vo as Dictionary<string, object>;
                            int key;
                            if (v == null || !IsCode(PackageJson.Get(v, "key"), 2, out key) || key < 1 || key > 255) { errors.Add(n + ": every virtual key of " + zn + " needs \"key\": its HID usage code."); continue; }
                            string vw = n + ": the virtual key 0x" + key.ToString("X2") + " of " + zn;
                            Code(codes, PackageJson.Get(v, "key"), "the virtual key 0x" + key.ToString("X2"), vw, errors);
                            KnownFields(vw, v, VirtualKeyFields, errors);
                            if (!TextOrNone(v, "label")) errors.Add(vw + ": \"label\" is a text.");
                            Rect(vw, v, w, h, errors);
                            if (!RowFits(v, kbRows)) errors.Add(vw + ": \"row\" is a whole number 0.." + (kbRows - 1) + " (the zone's key rows).");
                            Photo(vw, v, z, picture, errors);
                            if (PackageJson.Get(v, "photo") != null) virtualWithPhoto++;
                            string vlabel = PackageJson.GetString(v, "label");
                            Place(placed, v, "the virtual key 0x" + key.ToString("X2") + (vlabel != null ? " ('" + vlabel + "')" : ""));
                        }
                    // a virtual key's cap in a picture the zone does not have, as the keys' sentence
                    // above says it of the keys: Photo leaves a zone without a picture to the zone's sentence, and that
                    // counted the keys alone - a virtual key's "photo" passed with no word (it was refused until the
                    // change, as a "photo" without "imageSize")
                    if (!picture && virtualWithPhoto > 0)
                        errors.Add(n + ": " + (virtualWithPhoto == 1 ? "1 virtual key of " + zn + " has" : virtualWithPhoto + " virtual keys of " + zn + " have") + " a \"photo\" rectangle, but the zone has no \"image\".");
                    Overlaps(n, zn, placed, errors);
                }
                else
                {
                    object listValue = PackageJson.Get(z, "leds");
                    List<object> list = listValue as List<object>;
                    // "leds" of another form than a list was passed over in a design ("leds": 5)
                    if (listValue != null && list == null) { errors.Add(n + ": \"leds\" of " + zn + " is a list of its LEDs."); continue; }
                    // a design only may leave the LEDs out: they are not known yet. Only the LED list's
                    // checks are skipped then - the zone's grid, its squares, picture, print, lights, words and color
                    // correction are checked as any zone's (the whole zone was skipped: a design's strip with a broken
                    // picture or words passed)
                    bool noLeds = list == null || list.Count == 0;
                    if (noLeds && !design) { errors.Add(n + ": " + zn + " needs \"leds\"."); continue; }
                    if (!noLeds && list.Count > MaxZoneLeds) { errors.Add(n + ": " + zn + " lists " + list.Count + " LEDs; a zone has at most " + MaxZoneLeds + "."); continue; }
                    if (!noLeds && type == "point" && list.Count != 1) errors.Add(n + ": " + zn + " is a point and has exactly one LED (it has " + list.Count + ").");
                    int rows = 0, columns = 0;
                    if (type == "matrix")
                    {
                        if (!IsWhole(PackageJson.Get(z, "rows"), out rows) || rows < 1) errors.Add(n + ": " + zn + " is a matrix and needs \"rows\" (1 or more).");
                        if (!IsWhole(PackageJson.Get(z, "columns"), out columns) || columns < 1) errors.Add(n + ": " + zn + " is a matrix and needs \"columns\" (1 or more).");
                        if (rows > MaxGridSide || columns > MaxGridSide || (long)rows * columns > MaxZoneLeds)
                        { errors.Add(n + ": the grid of " + zn + " is at most " + MaxGridSide + " × " + MaxGridSide + " cells and " + MaxZoneLeds + " in all (it has " + columns + " × " + rows + ")."); continue; }
                    }
                    if (!noLeds)
                    {
                        int i = 0, plain = 0, found = 0;
                        foreach (object lo in list)
                        {
                            i++;
                            // a matrix's plain list fills the grid row by row, and null is a cell without a LED
                            if (lo == null && type == "matrix") { plain++; continue; }
                            int led;
                            var d = lo as Dictionary<string, object>;
                            if (d == null) plain++;
                            object idv = d != null ? PackageJson.Get(d, "led") : lo;
                            if (!IsCode(idv, 4, out led) || led < minLed || led > maxLed) { errors.Add(n + ": LED " + i + " of " + zn + " needs its id, " + ledRange + "."); continue; }
                            found++;
                            Led(n, zn, zid, led, leds, own, errors);
                            if (d != null)
                            {
                                // the LED by its id in hexadecimal, as every other sentence names one ("LED 41"
                                // read as the 41st LED, which "LED i" above means)
                                string lh = "0x" + led.ToString("X2", CultureInfo.InvariantCulture);
                                KnownFields(n + ": LED " + lh + " of " + zn, d, LedFields, errors);
                                double x, y;
                                if (PackageJson.Get(d, "x") != null && (!IsNumber(PackageJson.Get(d, "x"), out x) || x < 0 || x > w)) errors.Add(n + ": LED " + lh + " of " + zn + " lies outside the zone's width.");
                                if (PackageJson.Get(d, "y") != null && (!IsNumber(PackageJson.Get(d, "y"), out y) || y < 0 || y > h)) errors.Add(n + ": LED " + lh + " of " + zn + " lies outside the zone's height.");
                                // a placed LED of a matrix may name its grid row: one of the grid's.
                                // A strip's or a point's LED has no grid row: "row": 999 on a strip
                                // passed, unread
                                // "all objects with x and y", as the guide says: one without lay in the grid's top left corner, over the lights there
                                if (type == "matrix" && (PackageJson.Get(d, "x") == null || PackageJson.Get(d, "y") == null)) errors.Add(n + ": LED " + lh + " of " + zn + " needs its place, \"x\" and \"y\".");
                                if (type == "matrix" && rows >= 1 && !RowFits(d, rows)) errors.Add(n + ": LED " + lh + " of " + zn + ": \"row\" is a whole number 0.." + (rows - 1) + " (the grid's rows).");
                                if (type != "matrix" && PackageJson.Get(d, "row") != null) errors.Add(n + ": LED " + lh + " of " + zn + ": \"row\" (a LED's grid row) is for a matrix - " + zn + " is " + WithArticle(type) + ".");
                            }
                        }
                        if (found == 0) errors.Add(n + ": " + zn + " has no LED.");
                        if (type == "matrix" && rows >= 1 && columns >= 1)
                        {
                            if (plain > 0 && plain < list.Count) errors.Add(n + ": the LEDs of " + zn + " are either all plain ids (row by row) or all objects with \"x\" and \"y\", not both.");
                            else if (plain > 0 && list.Count > rows * columns) errors.Add(n + ": " + zn + " lists " + list.Count + " cells, but its grid has " + columns + " × " + rows + " = " + (rows * columns) + ".");
                        }
                    }
                }
                // "imageSize" is its picture's size in whole pixels, checked whether the picture
                // reads or not - it was checked only beside a readable PNG, so a strip's [100.5, 50] without "image" passed -
                // and it is the size OF a picture: without "image" it is refused too (Image compares it with the PNG)
                if (PackageJson.Get(z, "imageSize") != null)
                {
                    int iw, ih;
                    if (!ImageSize(z, out iw, out ih)) errors.Add(n + ": \"imageSize\" of " + zn + " is the picture's [width, height] in whole pixels.");
                    else if (image == null) errors.Add(n + ": \"imageSize\" of " + zn + " is the size of its picture - the zone has no \"image\".");
                }
                Image(n, zn, z, p, errors);
                Drawing(n, zn, type, z, p, errors, absent != null && p.Source == PackageSource.Embedded);
                // "segments": how many squares a strip's view stacks in the column of each LED (the RGB Matrix Bar: 3),
                // 1..MaxStripSegments. Back in the place of "cells", a grid of columns over the LEDs,
                // and a strip's alone as "cells" was: on another shape the field would promise what no view draws (as
                // "print" on a point or "lights" on a strip) - until "cells" came, "segments" was checked on strips only and
                // passed on any other zone without a word
                object segmentsValue = PackageJson.Get(z, "segments");
                if (segmentsValue != null)
                {
                    int segments;
                    if (type != "strip") errors.Add(n + ": \"segments\" (the squares a strip's view shows per LED) is for a strip - " + zn + " is " + WithArticle(type) + ".");
                    else if (!IsWhole(segmentsValue, out segments) || segments < 1 || segments > MaxStripSegments) errors.Add(n + ": \"segments\" of " + zn + " (squares the view shows per LED) is 1.." + MaxStripSegments + ".");
                }
                // "squareSize": the side of those squares, of the step from one to the next (DevicePackages.SquareSize)
                object squareValue = PackageJson.Get(z, "squareSize");
                if (squareValue != null)
                {
                    double side;
                    if (type != "strip") errors.Add(n + ": \"squareSize\" (the size of the squares a strip's view shows) is for a strip - " + zn + " is " + WithArticle(type) + ".");
                    else if (!IsNumber(squareValue, out side) || side < MinSquareSize || side > MaxSquareSize) errors.Add(n + ": \"squareSize\" of " + zn + " (a square's side, of the step from one square to the next) is " + PackageJson.Write(MinSquareSize).Trim() + ".." + PackageJson.Write(MaxSquareSize).Trim() + ".");
                }
                // "edge": the edge of the laptop a strip runs along - the front, below the
                // keyboard (DevicePackages.OnFrontEdge). A strip's alone: another shape does not run along an edge
                object edgeValue = PackageJson.Get(z, "edge");
                if (edgeValue != null)
                {
                    if (type != "strip") errors.Add(n + ": \"edge\" (the edge of the laptop a strip runs along) is for a strip - " + zn + " is " + WithArticle(type) + ".");
                    else if (Array.IndexOf(StripEdges, edgeValue as string) < 0) errors.Add(n + ": \"edge\" of " + zn + " is " + string.Join(" or ", StripEdges) + " (the edge of the laptop it runs along).");
                }
                // "look": nobody sees a single LED of it - one frosted strip ("smooth"), with lit lines above it ("slats"), or a touch pad
                object lookValue = PackageJson.Get(z, "look"), slatsValue = PackageJson.Get(z, "slats");
                if (lookValue != null)
                {
                    if (Array.IndexOf(ZoneLooks, lookValue as string) < 0) errors.Add(n + ": \"look\" of " + zn + " is " + string.Join(" or ", ZoneLooks) + " (lights behind one frosted surface).");
                    else if (type != "strip" && ((string)lookValue != LookTouchPad || type != "point" || image != null || drawing != null))
                        errors.Add(n + ": \"look\" is for a strip, and " + LookTouchPad + " for a point without a logo too - " + zn + " is " + (type == "point" && (image ?? drawing) != null ? "a point with \"" + (image != null ? "image" : "drawing") + "\"" : WithArticle(type)) + ".");
                }
                if (slatsValue != null)
                {
                    var slats = slatsValue as List<object>; double height;
                    if (type != "strip" || lookValue as string != LookSmooth) errors.Add(n + ": \"slats\" (the lit lines above a strip) is for a strip whose \"look\" is " + LookSmooth + ".");
                    else if (slats == null || slats.Count < 1 || slats.Count > MaxSlats || !slats.TrueForAll(o => IsNumber(o, out height) && height >= 0 && height <= 1)) errors.Add(n + ": \"slats\" of " + zn + " are 1.." + MaxSlats + " heights from the left, each 0..1.");
                }
                // "dimmest": the lowest level of a color that lights the LEDs, where the brightness ends (DevicePackages.Dimmest)
                object dimmestValue = PackageJson.Get(z, "dimmest");
                int dimmestLevel;
                if (dimmestValue != null && (!IsWhole(dimmestValue, out dimmestLevel) || dimmestLevel < 1 || dimmestLevel > MaxDimmest))
                    errors.Add(n + ": \"dimmest\" of " + zn + " (the lowest level of a color, of 255, that lights its LEDs) is 1.." + MaxDimmest + ".");
                // "fixedColor": the one color the lights have by themselves (DevicePackages.FixedColor); a black one would never be lit
                object fixedColor = PackageJson.Get(z, "fixedColor");
                if (fixedColor != null && (!(fixedColor is string && HexColor.IsMatch((string)fixedColor)) || (string)fixedColor == "#000000"))
                    errors.Add(n + ": \"fixedColor\" of " + zn + " is the color its lights have by themselves (\"#rrggbb\", not black).");
                // "print": the layout the keys are printed in, so the app can show the keyboard's own
                // print where the Windows layout is another (a Turkish Q Windows on a US-printed laptop)
                object printValue = PackageJson.Get(z, "print");
                if (printValue != null)
                {
                    string ps = printValue as string;
                    if (type != "keyboard") errors.Add(n + ": \"print\" (the layout a keyboard's keys are printed in) is for a keyboard - " + zn + " is " + WithArticle(type) + ".");
                    else if (ps == null || Array.IndexOf(PrintLayouts, ps) < 0) errors.Add(n + ": \"print\" of " + zn + " is one of " + string.Join(", ", PrintLayouts) + ".");
                }
                // "lights": which pixels of a point's picture light up - the saturated ones (the default: a
                // colored emblem) or the bright ones (a white logo). Only a point's picture is lit by its pixels (a
                // keyboard's is shown as it is), so anywhere else the word would promise what no view does.
                object lightsValue = PackageJson.Get(z, "lights");
                if (lightsValue != null)
                {
                    if (Array.IndexOf(PictureLights, lightsValue as string) < 0) errors.Add(n + ": \"lights\" of " + zn + " is " + string.Join(" or ", PictureLights) + " (which pixels of its picture light up).");
                    else if (type != "point" || image == null) errors.Add(n + ": \"lights\" says which pixels of a point's picture light up - " + zn + " is " + (type != "point" ? WithArticle(type) : "a point without \"image\"") + ".");
                }
                // "lid": where on the lid the logo's center sits and how high it is, as shares of the lid
                object lidValue = PackageJson.Get(z, "lid");
                if (lidValue != null)
                {
                    double lx, ly, lh;
                    if (type != "point" || image == null && drawing == null) errors.Add(n + ": \"lid\" says where a point's logo sits on the lid - " + zn + " is " + (type != "point" ? WithArticle(type) : "a point without \"drawing\" or \"image\"") + ".");
                    else if (!LidPlace(z, out lx, out ly, out lh)) errors.Add(n + ": \"lid\" of " + zn + " is { \"x\": 0..1, \"y\": 0..1, \"height\": 0.05..0.6 }, shares of the lid, the logo inside it.");
                }
                ZoneWords(n, zn, z, errors);
                // the color correction: an object of the three channels - a list, a number or a
                // fourth channel ("blue") was passed over, and the zone kept its colors uncorrected without a word
                object ccValue = PackageJson.Get(z, "colorCorrection");
                if (ccValue != null)
                {
                    var cc = ccValue as Dictionary<string, object>;
                    if (cc == null) errors.Add(n + ": the color correction of " + zn + " is an object: { \"r\": 1, \"g\": 1, \"b\": 0.5 }.");
                    else Correction(n + ": the color correction of " + zn, cc, ColorChannels, errors);
                }
                // the correction on some of the package's laptops, and a light some of them alone have
                object onValue = PackageJson.Get(z, "colorCorrectionOn");
                var on = onValue as List<object>;
                if (onValue != null && (on == null || on.Count == 0)) errors.Add(n + ": \"colorCorrectionOn\" of " + zn + " is a list: [{ \"products\": [\"Prima 16*\"], \"r\": 1, \"g\": 1, \"b\": 0.5 }].");
                if (on != null)
                    foreach (object o in on)
                    {
                        string where = n + ": an entry of \"colorCorrectionOn\" of " + zn;
                        var entry = o as Dictionary<string, object>;
                        if (entry == null || (PackageJson.Get(entry, "products") == null && PackageJson.Get(entry, "controllers") == null)) { errors.Add(where + " names its laptops (\"products\") or controllers (\"controllers\")."); continue; }
                        if (PackageJson.Get(entry, "products") != null) Texts(where + ": \"products\"", entry, "products", null, errors);
                        if (PackageJson.Get(entry, "controllers") != null) Texts(where + ": \"controllers\"", entry, "controllers", ControllerFormat, errors);
                        Correction(where, entry, CorrectionOnFields, errors);
                    }
                if (PackageJson.Get(z, "products") != null) Texts(n + ": \"products\" of " + zn, z, "products", null, errors);
            }
            // "check": the LEDs Settings › Hardware lights - zone:led, as the schema writes it (CheckFormat), of a zone of the
            // package and one of its LEDs. A "check" that was no list was passed over, and an
            // entry the schema refuses ("keyboard: 41", "bar:+1") was read by TryInt and passed
            object checkValue = PackageJson.Get(p.Manifest, "check");
            List<object> check = checkValue as List<object>;
            if (checkValue != null && check == null) errors.Add(n + ": \"check\" is a list of LEDs, zone:led (\"keyboard:0x29\").");
            if (check != null)
                foreach (object co in check)
                {
                    string c = co as string ?? "";
                    int colon = c.IndexOf(':');
                    int led;
                    HashSet<int> own;
                    if (!CheckFormat.IsMatch(c) || !zoneLeds.TryGetValue(c.Substring(0, colon), out own) || !PackageJson.TryInt(c.Substring(colon + 1), out led) || !own.Contains(led))
                        errors.Add(n + ": the check key \"" + c + "\" is not a LED of the package (write zone:led, \"keyboard:0x29\").");
                }
            // "driverOptions": what the part tells its controller's driver. The rules know the form alone - which
            // options there are, and what they may be, is the driver's
            object options = PackageJson.Get(p.Manifest, "driverOptions");
            var od = options as Dictionary<string, object>;
            if (options != null && (od == null || od.Count == 0 || od.Count > MaxDriverOptions)) errors.Add(n + ": \"driverOptions\" is an object of 1 to " + MaxDriverOptions + " values for the controller's driver.");
            else if (od != null)
                foreach (KeyValuePair<string, object> o in od)
                    if (!OptionName.IsMatch(o.Key) || !IsOptionValue(o.Value))
                        errors.Add(n + ": the driver option \"" + o.Key + "\" - its name is letters and digits (\"colorScale\"), its value a number, true or false, a text of at most 200 characters or a list of at most 64 numbers.");
            // "controllers": which of its driver's controllers the package is for - the driver's "match" list has
            // each of them (a mistyped id would leave the package out of recognition without a word)
            object controllers = PackageJson.Get(p.Manifest, "controllers");
            var cl = controllers as List<object>;
            if (controllers != null && (cl == null || cl.Count == 0)) errors.Add(n + ": \"controllers\" lists controllers of its driver by their USB ids (\"1234:56AB\").");
            else if (cl != null)
            {
                List<object> match = driver != null ? PackageJson.GetArray(driver.Manifest, "match") : null;
                var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (match != null) foreach (object o in match) { var d = o as Dictionary<string, object>; if (d != null) ids.Add(PackageJson.GetString(d, "vid") + ":" + PackageJson.GetString(d, "pid")); }
                foreach (object o in cl)
                {
                    var c = o as string;
                    if (c == null || !ControllerFormat.IsMatch(c)) errors.Add(n + ": an entry of \"controllers\" is a USB id, vendor:product in four hexadecimal digits each (\"1234:56AB\").");
                    else if (driver != null && !ids.Contains(c)) errors.Add(n + ": \"controllers\" names " + c + ", which " + driver.Id + " does not drive.");
                }
            }
            // the machines the package names: lists of texts. Not an empty one, and a product pattern
            // names a product: "*" alone (or "?*") fits every laptop - a generic package says that with "generic" - and gave
            // the package a product's score on every machine
            foreach (string field in new[] { "boards", "products", "families" })
            {
                object v = PackageJson.Get(p.Manifest, field);
                if (v == null) continue;
                var l = v as List<object>;
                bool ok = l != null;
                if (ok) foreach (object o in l) { var s = o as string; if (s == null || s.Trim().Length == 0) ok = false; }
                if (!ok) errors.Add(n + ": \"" + field + "\" is a list of texts.");
                else if (field == "products")
                    foreach (object o in l)
                        if (((string)o).Replace("*", "").Replace("?", "").Trim().Length == 0) errors.Add(n + ": the product pattern \"" + o + "\" names no product - it fits every laptop (a package for any laptop says \"generic\": true).");
            }
            // a generic package (a standard layout for a controller) is offered when no package names the laptop
            // the flag through the package's own reading (Package.IsGeneric); the type check needs the raw value
            object generic = PackageJson.Get(p.Manifest, "generic");
            if (generic != null && !(generic is bool)) errors.Add(n + ": \"generic\" is true or false.");
            else if (p.IsGeneric && (PackageJson.Get(p.Manifest, "boards") != null || PackageJson.Get(p.Manifest, "products") != null || PackageJson.Get(p.Manifest, "families") != null))
                errors.Add(n + ": a generic package names no board, product or family - it is offered when no package names the laptop.");
        }

        /// <summary>A color correction's three channels, each 0..1, and nothing but its known fields.</summary>
        static void Correction(string where, Dictionary<string, object> cc, string[] known, List<string> errors)
        {
            KnownFields(where, cc, known, errors);
            foreach (string ch in ColorChannels)
            {
                double g;
                object o = PackageJson.Get(cc, ch);
                // 0 is AppSettings.GainMin, the lowest color gain: the package checker compiles this file without
                // the settings, so the rule spells it (the loop self-test holds the two the same)
                if (o != null && (!IsNumber(o, out g) || g < 0 || g > 1)) errors.Add(where + " has " + ch + " outside 0..1.");
            }
        }

        /// <summary>A field that is a list of texts, not empty, each of the form where one is given.</summary>
        static void Texts(string where, Dictionary<string, object> of, string field, Regex form, List<string> errors)
        {
            List<object> l = PackageJson.GetArray(of, field);
            if (l == null || l.Count == 0 || !l.TrueForAll(o => !string.IsNullOrWhiteSpace(o as string) && (form == null || form.IsMatch((string)o)))) errors.Add(where + " is a list of " + (form == null ? "product names (\"Prima 16*\")." : "USB ids (\"1234:56AB\")."));
        }

        static readonly Regex ControllerFormat = new Regex("^[0-9A-Fa-f]{4}:[0-9A-Fa-f]{4}\\z");
        const int MaxDriverOptions = 32;
        static readonly Regex OptionName = new Regex("^[a-z][A-Za-z0-9]{0,39}\\z");

        static bool IsOptionValue(object v)
        {
            var l = v as List<object>;
            var s = v as string;
            return v is bool || v is double || (s != null && s.Length <= 200) || (l != null && l.Count <= 64 && l.TrueForAll(x => x is double));
        }

        // the check LEDs' form, as the schema writes it ("check": zone:led)
        static readonly Regex CheckFormat = new Regex("^[a-z0-9]+(-[a-z0-9]+)*:(0x[0-9a-fA-F]+|[0-9]+)\\z");

        /// <summary>
        /// A key code of a keyboard zone (keys and virtual keys) is one key's: the second key that
        /// has one gets a sentence that names the first (codes: code -> the first key's name).
        /// </summary>
        static void Code(Dictionary<int, string> codes, object value, string name, string where, List<string> errors)
        {
            int code;
            if (!IsCode(value, 2, out code)) return;
            string first;
            if (codes.TryGetValue(code, out first)) errors.Add(where + ": the key code 0x" + code.ToString("X2", CultureInfo.InvariantCulture) + " is " + first + "'s already - a key code belongs to one key of a zone (a press reaches the first key alone).");
            else codes[code] = name;
        }

        static void Led(string n, string zn, string zid, int led, Dictionary<int, string> leds, HashSet<int> own, List<string> errors)
        {
            string other;
            string lh = "0x" + led.ToString("X2");
            if (leds.TryGetValue(led, out other))
                errors.Add(other == zid ? n + ": " + zn + " uses LED id " + lh + " twice." : n + ": LED id " + lh + " is used by the '" + other + "' zone and by " + zn + ".");
            else leds[led] = zid;
            own.Add(led);
        }

        static bool Size(Dictionary<string, object> z, out double w, out double h)
        {
            w = h = 0;
            List<object> s = PackageJson.GetArray(z, "size");
            return s != null && s.Count == 2 && IsNumber(s[0], out w) && IsNumber(s[1], out h) && w > 0 && h > 0;
        }

        /// <summary>An object's "row", when it has one, is a whole number 0..rows - 1 (a key's row among the zone's key rows, a matrix LED's among the grid's).</summary>
        static bool RowFits(Dictionary<string, object> o, int rows)
        {
            object v = PackageJson.Get(o, "row");
            int row;
            return v == null || (IsWhole(v, out row) && row >= 0 && row < rows);
        }

        static void Rect(string where, Dictionary<string, object> k, double zw, double zh, List<string> errors)
        {
            double x, y, w, h;
            if (!IsNumber(PackageJson.Get(k, "x"), out x) || !IsNumber(PackageJson.Get(k, "y"), out y)
                || !IsNumber(PackageJson.Get(k, "w"), out w) || !IsNumber(PackageJson.Get(k, "h"), out h))
            { errors.Add(where + " needs \"x\", \"y\", \"w\" and \"h\" (numbers, in the zone's units)."); return; }
            const double slack = 1e-6;
            // a key at least MinKeySize across and down: above 0 was all, and a key the LED mapping
            // tool's rounding to thousandths made 0 was refused only when the tool saved the package again
            if (w < MinKeySize || h < MinKeySize) errors.Add(where + " is narrower or lower than " + MinKeySize.ToString(CultureInfo.InvariantCulture) + " key units (its \"w\" and \"h\").");
            // the key's centre is its LED's place (normalised over the zone's size, it must stay within 0..1); the cap
            // itself may reach a little out of the zone (a measured cap a hair past the size the package gives - the
            // reference keyboard's numpad Enter ended 0.06 below its 6 rows once)
            double cx = x + w / 2.0, cy = y + h / 2.0;
            if (cx < -slack || cy < -slack || cx > zw + slack || cy > zh + slack) errors.Add(where + " lies outside the zone's size (" + zw.ToString(CultureInfo.InvariantCulture) + " × " + zh.ToString(CultureInfo.InvariantCulture) + "): its center must be inside.");
        }

        // ------------------------------------------------------------------ keys that cover each other

        /// <summary>
        /// How far two keys of one zone may run into each other, in key units, across and down,
        /// before the rules refuse the package: 0.01. Places are written to hundredths or thousandths (rounded;
        /// the mapping tool moves keys in steps of 0.05), so two keys that only touch can
        /// meet a rounding apart - the reference keyboard's places are rounded to thousandths, 0.001 -, while the
        /// smallest real covering found in the packages was 0.02 (that keyboard's numpad 1-2-3 row over its 0 and ".",
        /// once); 0.01 is ten times the one and half the other, and at the size the app draws a keyboard (about
        /// 90 pixels a key) less than a pixel. Until then nothing checked it: the reference keyboard's right arrow lay
        /// 0.18 under its numpad 0, a design's rows each ran 0.05-0.1 into the next - a LED placed under two keys, an
        /// effect's shape and a key press landing on the wrong one, a drawing with caps on top of each other.
        /// </summary>
        public const double KeyOverlapTolerance = 0.01;

        /// <summary>
        /// true when two key rectangles (x, y, w, h in the zone's units) cover each other by more
        /// than KeyOverlapTolerance both across and down: keys that touch, or meet a rounding apart, do not. The LED
        /// mapping tool marks keys with this same test while they are moved (MappingCanvas), so what it marks is what
        /// the rules refuse when the package is saved.
        /// </summary>
        public static bool KeysOverlap(double ax, double ay, double aw, double ah, double bx, double by, double bw, double bh)
        {
            double across = Math.Min(ax + aw, bx + bw) - Math.Max(ax, bx);
            double down = Math.Min(ay + ah, by + bh) - Math.Max(ay, by);
            return across > KeyOverlapTolerance && down > KeyOverlapTolerance;
        }

        /// <summary>The overlap sentences a zone gives at most; the rest are counted (a design whose every row runs into the next had 90 pairs).</summary>
        const int MaxOverlapSentences = 8;

        /// <summary>A key's place (its cap, in the zone's units) and how the sentences name it.</summary>
        sealed class PlacedKey { public double X, Y, W, H; public string Name; }

        /// <summary>Keeps a key's place for the overlap rule when its cap reads (a key without one has its sentence from Rect).</summary>
        static void Place(List<PlacedKey> placed, Dictionary<string, object> k, string name)
        {
            double x, y, w, h;
            if (!IsNumber(PackageJson.Get(k, "x"), out x) || !IsNumber(PackageJson.Get(k, "y"), out y)
                || !IsNumber(PackageJson.Get(k, "w"), out w) || !IsNumber(PackageJson.Get(k, "h"), out h) || w <= 0 || h <= 0) return;
            var p = new PlacedKey();
            p.X = x; p.Y = y; p.W = w; p.H = h; p.Name = name;
            placed.Add(p);
        }

        /// <summary>How the overlap sentences name a key: its number in the zone's list, its legend and its LED ("key 70 ('►', LED 0x4F)").</summary>
        static string KeyName(int i, string label, string ledHex)
        {
            var parts = new List<string>();
            if (!string.IsNullOrEmpty(label)) parts.Add("'" + label + "'");
            if (!string.IsNullOrEmpty(ledHex)) parts.Add("LED " + ledHex);
            return "key " + i + (parts.Count > 0 ? " (" + string.Join(", ", parts.ToArray()) + ")" : "");
        }

        /// <summary>
        /// The keys of one keyboard zone - with and without a LED - may touch but not cover each other
        /// (KeysOverlap): one sentence per pair that does, naming both keys and by how much.
        /// </summary>
        static void Overlaps(string n, string zn, List<PlacedKey> placed, List<string> errors)
        {
            int found = 0;
            for (int a = 0; a < placed.Count; a++)
                for (int b = a + 1; b < placed.Count; b++)
                {
                    PlacedKey p = placed[a], q = placed[b];
                    if (!KeysOverlap(p.X, p.Y, p.W, p.H, q.X, q.Y, q.W, q.H)) continue;
                    if (++found > MaxOverlapSentences) continue;
                    double across = Math.Min(p.X + p.W, q.X + q.W) - Math.Max(p.X, q.X), down = Math.Min(p.Y + p.H, q.Y + q.H) - Math.Max(p.Y, q.Y);
                    // the advice fits a covering either way: most of the ones found ran into the row
                    // below (a design's rows, an arrow over the other one, numpad + over Enter) and were mended by making a
                    // key shorter - "give them places side by side" pointed the wrong way
                    errors.Add(n + ": " + p.Name + " and " + q.Name + " of " + zn + " cover each other by " + across.ToString("0.###", CultureInfo.InvariantCulture) + " × " + down.ToString("0.###", CultureInfo.InvariantCulture)
                               + " key units - keys may touch, not overlap (by more than " + KeyOverlapTolerance.ToString(CultureInfo.InvariantCulture) + "): move or shrink one of them so that they only touch.");
                }
            if (found > MaxOverlapSentences) errors.Add(n + ": " + (found - MaxOverlapSentences) + " more pairs of keys of " + zn + " cover each other.");
        }

        /// <summary>
        /// A key's cap in the zone's picture ("photo": [x, y, width, height]), when it has one: whole pixels
        /// (the rules read numbers - [0.5, 0, 4, 4] passed -, the keyboard's reader and the LED mapping tool whole ones,
        /// so the view left the picture out and the tool dropped it on saving), inside a picture of the zone (picture: its
        /// "image" is a text) whose "imageSize" says how large it is.
        /// </summary>
        static void Photo(string where, Dictionary<string, object> k, Dictionary<string, object> z, bool picture, List<string> errors)
        {
            object rv = PackageJson.Get(k, "photo");
            if (rv == null) return;
            var r = rv as List<object>;
            int x, y, w, h;
            if (r == null || r.Count != 4 || !IsWhole(r[0], out x) || !IsWhole(r[1], out y) || !IsWhole(r[2], out w) || !IsWhole(r[3], out h) || w <= 0 || h <= 0)
            { errors.Add(where + ": \"photo\" is [x, y, width, height] in whole pixels of the zone's image."); return; }
            if (!picture) return;   // the zone's own sentences say that keys (or virtual keys) have a "photo" but it has no "image"
            if (PackageJson.Get(z, "imageSize") == null) { errors.Add(where + " has a \"photo\" rectangle, but the zone gives no \"imageSize\"."); return; }
            int iw, ih;
            if (!ImageSize(z, out iw, out ih)) return;   // the zone's own check says what is wrong with it, once for the zone
            if (x < 0 || y < 0 || w > iw || h > ih || x > iw - w || y > ih - h) errors.Add(where + ": the \"photo\" rectangle lies outside the image (" + iw + " × " + ih + ").");
        }

        /// <summary>
        /// A zone's "imageSize": its picture's width and height in whole pixels, 1 or more; false when it
        /// has none or another. Read as numbers, [100.5, 50] passed for a picture of 100 × 50 (the size was compared cut to a
        /// whole number) and the photo rectangles were checked against 100.5; and the sentences wrote the numbers in the
        /// thread's culture ("99,5 × 50" in an English sentence on a Turkish Windows).
        /// </summary>
        static bool ImageSize(Dictionary<string, object> z, out int w, out int h)
        {
            w = h = 0;
            List<object> s = PackageJson.GetArray(z, "imageSize");
            return s != null && s.Count == 2 && IsWhole(s[0], out w) && IsWhole(s[1], out h) && w >= 1 && h >= 1;
        }

        /// <summary>
        /// A key's "indicatorColor": { "color": "#f4f4f4", "signal": "dgpuActive", "signalColor": "#ff9a1e" }
        /// - on a key with an "indicator"; each color "#rrggbb"; "signal" a standard yes / no signal and "signalColor"
        /// with it (the color while it reads on), neither without the other. Every part may be left out but that pair.
        /// </summary>
        static void IndicatorColor(string where, object value, bool hasIndicator, IDictionary<string, Package> known, List<string> errors, List<string> absent)
        {
            const string shape = " (\"indicatorColor\": { \"color\": \"#f4f4f4\", \"signal\": \"dgpuActive\", \"signalColor\": \"#ff9a1e\" })";
            if (!hasIndicator) { errors.Add(where + ": \"indicatorColor\" is the color of the key's indicator LED - the key has no \"indicator\"."); return; }
            var d = value as Dictionary<string, object>;
            if (d == null) { errors.Add(where + ": \"indicatorColor\" is an object" + shape + "."); return; }
            KnownFields(where + ": \"indicatorColor\"", d, IndicatorColorFields, errors);
            foreach (string c in new[] { "color", "signalColor" })
            {
                object v = PackageJson.Get(d, c);
                if (v != null && !(v is string && HexColor.IsMatch((string)v))) errors.Add(where + ": \"" + c + "\" of \"indicatorColor\" is a color \"#rrggbb\".");
            }
            object signal = PackageJson.Get(d, "signal");
            if (signal != null)
                KeyState(signal as string, false, where + ": \"signal\" of \"indicatorColor\" is a standard yes / no signal (" + string.Join(", ", YesNoSignalNames) + ") or a yes / no reading a package in use brings (it is \"" + signal + "\").", known, errors, absent);
            if ((signal != null) != (PackageJson.Get(d, "signalColor") != null))
                errors.Add(where + ": \"signal\" and \"signalColor\" of \"indicatorColor\" go together: the color while the signal is on" + shape + ".");
        }

        /// <summary>
        /// The words a zone's package may give it (the app's ZoneText): a row, inside a sentence. "long", the
        /// full name in a question, went with that question, the header's about a zone with a brightness of its own.
        /// </summary>
        static readonly string[] ZoneWordForms = { "label", "inSentence" };
        /// <summary>The longest zone word or translated name.</summary>
        const int MaxZoneWordLength = 80;
        static readonly Regex LanguageCode = new Regex("^[a-z]{2,3}(-[a-z]{2,4})?\\z");   // with a country or a script, as the app's packs are named: "pt-br", "zh-tw"

        /// <summary>
        /// A zone's own words and translations: "names" - its name by language code ({ "tr": "…" }); "words" -
        /// label and inSentence, and the same by language code ({ "tr": { "label": "…" } }). Texts of 1 to 80
        /// characters. Until then the app knew the words of three zones (the reference machine's) itself.
        /// Any other word is refused, "title" (the page title no page shows) as well: it was passed over for packages made
        /// before, but no package with it was ever released.
        /// </summary>
        static void ZoneWords(string n, string zn, Dictionary<string, object> z, List<string> errors)
        {
            object names = PackageJson.Get(z, "names");
            if (names != null)
            {
                var d = names as Dictionary<string, object>;
                bool ok = d != null;
                if (ok) foreach (KeyValuePair<string, object> kv in d) if (!LanguageCode.IsMatch(kv.Key) || !WordText(kv.Value)) ok = false;
                if (!ok) errors.Add(n + ": \"names\" of " + zn + " gives its name by language code, a text of 1 to " + MaxZoneWordLength + " characters each: { \"tr\": \"…\" }.");
            }
            object words = PackageJson.Get(z, "words");
            if (words == null) return;
            var w = words as Dictionary<string, object>;
            if (w == null) { errors.Add(n + ": \"words\" of " + zn + " is an object: label and inSentence, and the same by language code."); return; }
            foreach (KeyValuePair<string, object> kv in w)
            {
                if (Array.IndexOf(ZoneWordForms, kv.Key) >= 0)
                {
                    if (!WordText(kv.Value)) errors.Add(n + ": \"words\" of " + zn + ": \"" + kv.Key + "\" is a text of 1 to " + MaxZoneWordLength + " characters.");
                    continue;
                }
                var t = kv.Value as Dictionary<string, object>;
                if (!LanguageCode.IsMatch(kv.Key) || t == null)
                { errors.Add(n + ": \"words\" of " + zn + ": \"" + kv.Key + "\" is neither a word (label, inSentence) nor a language code with its words ({ \"tr\": { \"label\": \"…\" } })."); continue; }
                foreach (KeyValuePair<string, object> tv in t)
                {
                    if (Array.IndexOf(ZoneWordForms, tv.Key) < 0 || !WordText(tv.Value))
                        errors.Add(n + ": \"words\" of " + zn + ": \"" + kv.Key + "\" / \"" + tv.Key + "\" - a language gives label and inSentence, texts of 1 to " + MaxZoneWordLength + " characters.");
                }
            }
        }

        static bool WordText(object v) { string s = v as string; return s != null && s.Trim().Length > 0 && s.Length <= MaxZoneWordLength; }

        static void Image(string n, string zn, Dictionary<string, object> z, Package p, List<string> errors)
        {
            object iv = PackageJson.Get(z, "image");
            if (iv == null) return;
            string file = iv as string;
            // an "image" that is no text (true, 5, []) was passed over - and the picture's other rules
            // with it - and the LED mapping tool then dropped it on saving, which made the package break a rule.
            // A .png file, as the schema writes it: the bytes are checked to be one below, the name was not
            if (file == null || !Package.IsPlainFileName(file) || !file.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
            { errors.Add(n + ": the image of " + zn + " is a .png file name next to package.json" + (file != null ? " (\"" + file + "\" is not)." : ".")); return; }
            byte[] b = p.ReadFile(file);
            if (b == null) { errors.Add(n + ": the image \"" + file + "\" of " + zn + " is not in the package."); return; }
            if (b.Length > MaxImageBytes) errors.Add(n + ": the image \"" + file + "\" is larger than 4 MB.");
            if (b.Length < 8 || b[0] != 0x89 || b[1] != 0x50 || b[2] != 0x4E || b[3] != 0x47) { errors.Add(n + ": the image \"" + file + "\" is not a PNG file."); return; }
            // the photo rectangles are pixels of the picture: "imageSize" must be its real size (the PNG header,
            // IHDR: width and height big-endian at bytes 16..23); one that is no size at all the zone's check said
            int iw, ih;
            if (!ImageSize(z, out iw, out ih)) return;
            if (b.Length >= 24)
            {
                long pw = ((long)b[16] << 24) | ((long)b[17] << 16) | ((long)b[18] << 8) | b[19];
                long ph = ((long)b[20] << 24) | ((long)b[21] << 16) | ((long)b[22] << 8) | b[23];
                if (pw != iw || ph != ih) errors.Add(n + ": \"imageSize\" of " + zn + " says " + iw + " × " + ih + ", but \"" + file + "\" is " + pw + " × " + ph + ".");
            }
        }

        /// <summary>The largest drawing file (a keyboard's or a lid logo's look as vectors: a few hundred kilobytes; the rule is the pictures' 4 MB).</summary>
        const int MaxDrawingBytes = 4 * 1024 * 1024;

        /// <summary>
        /// A keyboard's "drawing": a JSON file next to package.json with the keyboard's look as
        /// vectors, drawn by the app (its format: KeyboardDrawingData; the guide device-packages.md). The
        /// checker reads it with the view's own grammar (KeyboardDrawingData.Parse: the paths, the caps, the bounds of every
        /// number), so a drawing the view could not use is refused here with the reason; then it asks for a face for
        /// every key of the zone and a glyph or an icon for everything the drawing's legends use - the view would
        /// otherwise fall back to the plain keyboard, or draw a legend in the app's font. known = the app's own
        /// package where the packages are put to use: the build has read its drawing with all of this, and the app reads the
        /// one it shows. Two dozen traced keyboards took 0.3 s at every start.
        /// A point's "drawing" is its lid logo, read with that file's grammar (LogoDrawingData.Parse).
        /// </summary>
        static void Drawing(string n, string zn, string type, Dictionary<string, object> z, Package p, List<string> errors, bool known)
        {
            object dv = PackageJson.Get(z, "drawing");
            if (dv == null) return;
            string file = dv as string;
            if (type != "keyboard" && type != "point") { errors.Add(n + ": \"drawing\" (the look of a keyboard or a lid logo as vectors) is for a keyboard or a point - " + zn + " is " + WithArticle(type) + "."); return; }
            if (file == null || !Package.IsPlainFileName(file) || !file.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) { errors.Add(n + ": the drawing of " + zn + " is a .json file name next to package.json."); return; }
            if (known) return;
            byte[] b = p.ReadFile(file);
            if (b == null) { errors.Add(n + ": the drawing \"" + file + "\" of " + zn + " is not in the package."); return; }
            if (b.Length > MaxDrawingBytes) { errors.Add(n + ": the drawing \"" + file + "\" is larger than 4 MB."); return; }
            string why;
            // decoded as every reader of a package decodes its files (PackageJson.TextOf: UTF-8, or
            // the encoding its byte order mark says - the view reads it so as well)
            string text = PackageJson.TextOf(b);
            KeyboardDrawingData d = null;
            if (type == "point" ? LogoDrawingData.Parse(text, out why) == null : (d = KeyboardDrawingData.Parse(text, out why)) == null) { errors.Add(n + ": the drawing \"" + file + "\" of " + zn + " cannot be used - " + why + "."); return; }
            if (type == "point") return;   // a lid logo: it has no keys and no legends
            List<string> lacking = d.Lacking();
            if (lacking.Count > 0) errors.Add(n + ": the drawing \"" + file + "\" of " + zn + " has no glyph or icon for " + string.Join(", ", lacking.ToArray()) + " (its legends use them).");
            // every key of the zone's "keys" - with a LED or not: a design's keys have none; its virtualKeys may be left out -
            // is drawn, found by its "key" (the physical key): the view shows the drawing only whole
            var missing = new List<string>();
            List<object> keys = PackageJson.GetArray(z, "keys");
            if (keys != null)
                foreach (object o in keys)
                {
                    var kd = o as Dictionary<string, object>;
                    if (kd == null) continue;
                    int code, led;
                    // a key without a code cannot be drawn: the view matches the drawn keys by their code
                    // alone (it no longer takes a LED id for one), so such a key is missing from the drawing too
                    if (!IsCode(PackageJson.Get(kd, "key"), 2, out code))
                        missing.Add("(the key of LED " + (IsCode(PackageJson.Get(kd, "led"), 4, out led) ? "0x" + led.ToString("X2", CultureInfo.InvariantCulture) : "?") + ", which has no \"key\")");
                    else if (d.KeyOf(code) == null) missing.Add("0x" + code.ToString("X2", CultureInfo.InvariantCulture));
                }
            if (missing.Count > 0) errors.Add(n + ": the drawing \"" + file + "\" of " + zn + " has no key " + string.Join(", ", missing.ToArray()) + " (every key of the zone is drawn, by its \"key\").");
        }

        // ------------------------------------------------------------------ EC maps (docs/guides/ec-maps.md)

        static void ValidateEcMap(Package p, IDictionary<string, Package> known, List<string> errors)
        {
            // the driver the map is for, to check the value names of its enumerated signals against its "values"
            Package driver = null;
            if (known != null && p.RequiresDriver.Length > 0) known.TryGetValue(p.RequiresDriver, out driver);
            string n = NameOf(p);
            List<object> fw = PackageJson.GetArray(p.Manifest, "firmware");
            bool ok = fw != null && fw.Count > 0;
            // a firmware text without spaces around it: the map is compared with the firmware's
            // version from its start, so ["   "] or " 1A2B" fitted no machine
            if (ok) foreach (object o in fw) { var f = o as string; if (f == null || f.Trim().Length == 0 || f.Trim() != f) ok = false; }
            if (!ok) errors.Add(n + ": \"firmware\" lists the EC firmware it was checked on (texts the firmware version starts with, \"1A2B\").");
            Dictionary<string, object> signals = PackageJson.GetObject(p.Manifest, "signals");
            if (signals == null || signals.Count == 0) { errors.Add(n + ": \"signals\" is missing or empty."); return; }
            foreach (KeyValuePair<string, object> kv in signals)
            {
                string sn = n + ": the signal \"" + kv.Key + "\"";
                // a standard signal, or a reading this map or its driver brings ("readings")
                Dictionary<string, object> reading;
                string kind = KindOfSignal(kv.Key, new[] { p, driver }, out reading);
                if (kind == null) errors.Add(sn + " is neither a standard signal name (" + string.Join(", ", SignalNames) + ") nor a reading the map declares in its \"readings\".");
                var s = kv.Value as Dictionary<string, object>;
                if (s == null) { errors.Add(sn + " is not an object."); continue; }
                // every field of a signal in its form: the rules looked at the address, the bit,
                // "with" and the values' value and name, and EcMap.Parse read the rest as best it could - "valid": [200, 10]
                // let no byte through, "max": -5 made every reading -5, "on": 5 became 1, "event": "22005C" (no "0x") 0, a
                // value's "with" of 300 never matched -, all without a sentence. And the kind of reading
                // the signal is: a yes / no signal whose "bit" was misspelled read the whole byte as its value - the Fn lock
                // "on" at every byte from 1 -, a performance mode without "values" an index of nothing, and an "event" past
                // 32 bits was cut to 0xFFFFFFFF (EcMap.Parse)
                KnownFields(sn, s, EcSignalFields, errors);
                int a, bit, withAt;
                bool yesNo = kind == "yesNo", enumerated = kind == "choice";
                string whatItIs = enumerated ? (reading != null ? "a choice of values" : "the performance mode") : "a number";
                if (!IsCode(PackageJson.Get(s, "address"), 2, out a) || a < 0 || a > 255) errors.Add(sn + " needs \"address\": 0x00..0xFF.");
                object bitValue = PackageJson.Get(s, "bit"), onValue = PackageJson.Get(s, "on");
                // the bit's form, and then whether the signal has one at all - both said where both are wrong
                if (bitValue != null && (!IsWhole(bitValue, out bit) || bit < 0 || bit > 7)) errors.Add(sn + ": \"bit\" is 0..7.");
                if (bitValue == null && yesNo) errors.Add(sn + " is a yes / no signal: it needs \"bit\", the bit 0..7 that tells it.");
                if (bitValue != null && !yesNo) errors.Add(sn + " is " + whatItIs + ": it has no \"bit\" (a bit of it reads 0 or 1).");
                int on;
                if (onValue != null && (!IsWhole(onValue, out on) || (on != 0 && on != 1))) errors.Add(sn + ": \"on\" is 0 or 1 (the bit's value while the signal is on).");
                else if (onValue != null && bitValue == null) errors.Add(sn + ": \"on\" goes with \"bit\" (the bit's value while the signal is on).");
                if (PackageJson.Get(s, "with") != null && (!IsCode(PackageJson.Get(s, "with"), 2, out withAt) || withAt < 0 || withAt > 255)) errors.Add(sn + ": \"with\" is an address 0x00..0xFF.");
                if (!TextOrNone(s, "unit")) errors.Add(sn + ": \"unit\" is a text (\"°C\", \"%\").");
                object verified = PackageJson.Get(s, "verified");
                if (verified != null && !(verified is bool)) errors.Add(sn + ": \"verified\" is true or false.");
                // a number of two bytes ("high": the upper one's address) and what turns the number into the
                // reading: times "factor" - or, "inverse", "factor" divided by it -, plus "offset"
                int highAt;
                object highValue = PackageJson.Get(s, "high"), factorValue = PackageJson.Get(s, "factor"), offsetValue = PackageJson.Get(s, "offset"), inverseValue = PackageJson.Get(s, "inverse");
                bool made = highValue != null || factorValue != null || offsetValue != null || inverseValue != null;
                double num;
                if (made && (yesNo || enumerated)) errors.Add(sn + " is " + (yesNo ? "a yes / no signal" : whatItIs) + ": \"high\", \"factor\", \"inverse\" and \"offset\" belong to a number.");
                if (highValue != null && (!IsCode(highValue, 2, out highAt) || highAt < 0 || highAt > 255)) errors.Add(sn + ": \"high\" is the address of the number's upper byte, 0x00..0xFF.");
                if (factorValue != null && (!IsNumber(factorValue, out num) || num == 0 || Math.Abs(num) > MaxReadingNumber)) errors.Add(sn + ": \"factor\" is a number other than 0, within a million of it.");
                if (offsetValue != null && (!IsNumber(offsetValue, out num) || Math.Abs(num) > MaxReadingNumber)) errors.Add(sn + ": \"offset\" is a number within a million of 0.");
                if (inverseValue != null && !(inverseValue is bool)) errors.Add(sn + ": \"inverse\" is true or false.");
                else if (inverseValue != null && factorValue == null) errors.Add(sn + ": \"inverse\" goes with \"factor\" (the reading is the factor divided by the number).");
                // "valid": [min, max] - two bytes, the first not above the second; "max": the cap of a reading, a byte
                int top = highValue != null ? 65535 : 255;
                object validValue = PackageJson.Get(s, "valid");
                if (validValue != null)
                {
                    var vl = validValue as List<object>;
                    int lo, hi;
                    if (vl == null || vl.Count != 2 || !IsWhole(vl[0], out lo) || !IsWhole(vl[1], out hi) || lo < 0 || hi > top || lo > hi)
                        errors.Add(sn + ": \"valid\" is [min, max], two whole numbers 0.." + top + ", the first not above the second.");
                }
                int cap;
                object capValue = PackageJson.Get(s, "max");
                if (capValue != null && made) { if (!IsNumber(capValue, out num) || Math.Abs(num) > MaxReadingNumber) errors.Add(sn + ": \"max\" is a number within a million of 0 (where the reading is capped)."); }
                else if (capValue != null && (!IsWhole(capValue, out cap) || cap < 0 || cap > 255)) errors.Add(sn + ": \"max\" is a whole number from 0 to 255 (where a reading is capped).");
                // "event": the MSI_Event code of a change - the Fn lock's only, as the msi-ec driver listens for no other
                // signal's -, "0x" and hexadecimal digits that fit 32 bits (the driver reads it as a uint:
                // "0x1FFFFFFFF" was cut to 0xFFFFFFFF)
                object ev = PackageJson.Get(s, "event");
                if (ev != null && kv.Key != "fnLock") errors.Add(sn + ": only the Fn lock (fnLock) has an \"event\" - its driver listens for no other.");
                else if (ev != null && !(ev is string && EventFormat.IsMatch((string)ev))) errors.Add(sn + ": \"event\" is an MSI_Event code of 32 bits, \"0x\" and 1 to 8 hexadecimal digits (\"0x22005C\").");
                // "values": the performance mode's, and only its
                object valuesValue = PackageJson.Get(s, "values");
                List<object> values = valuesValue as List<object>;
                if (valuesValue != null && values == null) errors.Add(sn + ": \"values\" is a list of { \"value\": \"0x..\", \"name\": \"…\" }.");
                if (enumerated && valuesValue == null) errors.Add(sn + " is " + whatItIs + ": it needs \"values\".");
                if (!enumerated && valuesValue != null) errors.Add(sn + ": only the performance mode (" + string.Join(", ", EnumeratedSignalNames) + ") and a reading of the kind \"choice\" have \"values\".");
                if (values != null)
                {
                    // a value's "name" is one of the ids the driver declares for the signal - or the
                    // reading's entry -: the reading is its index there
                    HashSet<string> declared = DeclaredValueIds(driver, kv.Key, reading);
                    if (reading == null && driver != null && declared == null)
                        errors.Add(sn + " has \"values\", but its driver " + driver.Id + " declares none for it (\"values\" in the driver's package.json).");
                    foreach (object vo in values)
                    {
                        var v = vo as Dictionary<string, object>;
                        int b;
                        if (v == null || !IsCode(PackageJson.Get(v, "value"), 2, out b) || b < 0 || b > 255 || string.IsNullOrEmpty(PackageJson.GetString(v, "name")))
                        { errors.Add(sn + ": every entry of \"values\" has a \"value\" 0x00..0xFF and a \"name\"."); continue; }
                        string vn = PackageJson.GetString(v, "name");
                        KnownFields(sn + ": the value \"" + vn + "\"", v, EcValueFields, errors);
                        // a value's "with": the byte at the signal's "with" address - a byte too, and without that address it
                        // is never compared
                        object vw = PackageJson.Get(v, "with");
                        int wb;
                        if (vw != null && (!IsCode(vw, 2, out wb) || wb < 0 || wb > 255)) errors.Add(sn + ": the \"with\" of an entry of \"values\" is a byte 0x00..0xFF (the value \"" + vn + "\").");
                        else if (vw != null && PackageJson.Get(s, "with") == null) errors.Add(sn + ": the value \"" + vn + "\" has a \"with\", but the signal names no \"with\" address to compare it with.");
                        if (declared != null && !declared.Contains(vn))
                        {
                            var ids = new List<string>(declared);
                            errors.Add(sn + ": \"" + vn + "\" is not a value its " + (reading != null ? "entry of \"readings\"" : "driver") + " declares (" + string.Join(", ", ids.ToArray()) + ").");
                        }
                    }
                }
            }
            // a reading the map declares and gives no place: nothing would ever read it
            Dictionary<string, object> own = PackageJson.GetObject(p.Manifest, "readings");
            if (own != null) foreach (string id in own.Keys) if (!signals.ContainsKey(id)) errors.Add(n + ": the reading \"" + id + "\" has no entry in \"signals\": where its byte is.");
        }

        // an MSI_Event code as the schema writes it: "0x" and 1 to 8 hexadecimal digits (it fits 32 bits)
        static readonly Regex EventFormat = new Regex("^0x[0-9a-fA-F]{1,8}\\z");

        // ------------------------------------------------------------------ light drivers (docs/guides/light-drivers.md, section 3)

        /// <summary>The most programs a package's "otherSoftware" lists.</summary>
        const int MaxOtherSoftware = 32;

        static void ValidateLightDriver(Package p, List<string> errors)
        {
            string n = NameOf(p);
            // "ledIds": "usage" - the controller's LED id of a key is the key's HID usage code (the LED mapping
            // tool fills a new key's code from its LED); until then the tool knew that of the SteelSeries KLC by its id
            object ledIds = PackageJson.Get(p.Manifest, "ledIds");
            if (ledIds != null && !"usage".Equals(ledIds as string)) errors.Add(n + ": \"ledIds\" is \"usage\" (a key's LED id is its HID usage code) or left out.");
            // a range that does not read would silently become 0..MaxLedId (LedRange).
            // In the schema's form (CandidateLedsFormat): LedRange reads "+5-10" and five-digit "00012" too
            object candidates = PackageJson.Get(p.Manifest, "candidateLeds");
            if (candidates != null)
            {
                int lo, hi;
                string text;
                LedRange(p, out lo, out hi, out text);
                if (!(candidates is string && CandidateLedsFormat.IsMatch((string)candidates)) || (lo == 0 && hi == MaxLedId && text == "0.." + MaxLedId))
                    errors.Add(n + ": \"candidateLeds\" is a range of LED ids within 0x0000..0xFFFF (\"0x00-0xFF\").");
            }
            object simulated = PackageJson.Get(p.Manifest, "simulated");
            if (simulated != null && !(simulated is bool)) errors.Add(n + ": \"simulated\" is true or false.");
            // "notBeside": the type of a zone; its controllers are left out where another one lights such a zone (DeviceManager.StandBack)
            object beside = PackageJson.Get(p.Manifest, "notBeside");
            if (beside != null && Array.IndexOf(ZoneTypes, beside as string) < 0) errors.Add(n + ": \"notBeside\" is " + string.Join(" or ", ZoneTypes) + " (its controllers are left out where another one lights such a zone).");
            // "kernelLights": the lights of the Linux kernel the driver sets, which the udev rule opens (UdevRules)
            object kernel = PackageJson.Get(p.Manifest, "kernelLights");
            var lights = kernel as List<object>;
            if (kernel != null && (lights == null || lights.Count == 0 || !lights.TrueForAll(o => o is string && KernelLight.IsMatch((string)o))))
                errors.Add(n + ": \"kernelLights\" is a list of names in /sys/class/leds ([ \"vendor::kbd_backlight\" ]).");
            object matchValue = PackageJson.Get(p.Manifest, "match");
            if (matchValue == null) return;   // a driver that finds its devices in code (the simulator) has no list
            var match = matchValue as List<object>;
            if (match == null) { errors.Add(n + ": \"match\" is a list of the HID interfaces that are the driver's ([ { \"vid\": \"1A2B\", \"pid\": \"3C4D\" } ])."); return; }
            foreach (object mo in match)
            {
                var m = mo as Dictionary<string, object>;
                if (m == null || !HexId.IsMatch(PackageJson.GetString(m, "vid") ?? "") || !HexId.IsMatch(PackageJson.GetString(m, "pid") ?? ""))
                { errors.Add(n + ": every entry of \"match\" has \"vid\" and \"pid\" as four hexadecimal digits (\"1A2B\")."); continue; }
                KnownFields(n + ": an entry of \"match\"", m, MatchFields, errors);
                int v;
                foreach (string f in new[] { "interface", "featureReport", "outputReport" })
                    if (PackageJson.Get(m, f) != null && (!IsWhole(PackageJson.Get(m, f), out v) || v < 0))
                        errors.Add(n + ": \"" + f + "\" of a match entry is a whole number from 0.");
                if (PackageJson.Get(m, "tested") != null && PackageJson.Get(m, "tested") is not bool) errors.Add(n + ": \"tested\" of a match entry is true or false.");
            }
        }

        static readonly Regex KernelLight = new Regex("^[A-Za-z0-9_:-]{1,64}\\z");

        // a light driver's "candidateLeds" as the schema writes it: two LED ids 0..0xFFFF ("0x" and 1 to 4 hexadecimal
        // digits, or decimal up to 65535) joined by a dash, spaces allowed around them
        const string LedNumber = "(0x[0-9a-fA-F]{1,4}|[0-9]{1,4}|[1-5][0-9]{4}|6[0-4][0-9]{3}|65[0-4][0-9]{2}|655[0-2][0-9]|6553[0-5])";
        static readonly Regex CandidateLedsFormat = new Regex("^\\s*" + LedNumber + "\\s*-\\s*" + LedNumber + "\\s*\\z");
    }
}
