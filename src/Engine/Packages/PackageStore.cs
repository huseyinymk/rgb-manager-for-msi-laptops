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
using System.IO;
using System.Reflection;
using System.Text;

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>
    /// Every package the app knows: the ones built into the exe (their files are embedded resources
    /// RgbManagerForMsiLaptops.Packages.&lt;id&gt;.&lt;file&gt;) and the ones in the data folder (…\packages\&lt;id&gt;\, imported or
    /// created by the user - data only: code in such a folder is never run). Two packages with the same id: the
    /// higher version is used, the built-in one when they are equal. Every package is validated
    /// (PackageValidator); one that breaks a rule is left out and the sentence goes to Errors.
    /// The user's copy of a built-in package never costs the laptop the built-in one: a copy of another type than the
    /// built-in package of its id is left out (an EC map called "steelseries-klc" took the keyboard driver's place, and
    /// the keyboard lost its zone), and a copy that breaks a rule gives way to the built-in package (a newer copy,
    /// valid when it was imported, refused by a later app's stricter rules, took the built-in one down with it). Both
    /// are said in Errors. Any thread (read-only once loaded).
    /// </summary>
    public sealed class PackageStore
    {
        const string Prefix = "RgbManagerForMsiLaptops.Packages.";
        readonly List<Package> _all = new List<Package>();
        readonly Dictionary<string, Package> _byId = new Dictionary<string, Package>(StringComparer.Ordinal);
        readonly List<Sentence> _errors = new List<Sentence>();
        static PackageStore _builtIn;
        static readonly object _builtInLock = new object();

        /// <summary>Made by Load only.</summary>
        PackageStore() { }

        /// <summary>The packages in use (one per id), built-in ones first, each group by id.</summary>
        public IList<Package> All { get { return _all.AsReadOnly(); } }

        /// <summary>
        /// Why packages were left out, one sentence each. Sentences: the store's own - a package.json
        /// that is not JSON (a user's or a built-in one), a user's folder not named after its package's id, a built-in
        /// package embedded from a folder of another name, a copy of another type than the built-in package, a copy that
        /// breaks a rule and gives way, a package left out with the one it needs, the packages folder that cannot be read
        /// - are shown in the user's language (L.T of a Sentence: Settings › Developers' "Left out:"); a package rule's
        /// sentence stays English (Sentence.Plain, as the EC dump tool and the import keep them), and so does an
        /// exception's message. The log writes their English (Sentence.Text). Until then they were English strings, and
        /// the Turkish page showed them so.
        /// </summary>
        public IList<Sentence> Errors { get { return _errors.AsReadOnly(); } }

        public Package Find(string id)
        {
            Package p;
            return id != null && _byId.TryGetValue(id, out p) ? p : null;
        }

        /// <summary>
        /// The package that was called id before and has another id now (its "formerly" names it), or null -
        /// also when a package with that very id is there (the id is not an old one then).
        /// </summary>
        public Package FindFormerly(string id)
        {
            if (string.IsNullOrEmpty(id) || _byId.ContainsKey(id)) return null;
            foreach (Package p in _all) if (p.Formerly.Contains(id)) return p;
            return null;
        }

        /// <summary>
        /// The controllers' packages the settings remember (device key -> package id, AppSettings.DeviceChoices)
        /// by an id a package had before get the package's id now: recognition keeps the user's choice. Returns a line per
        /// choice carried over (for the log); empty = nothing changed.
        /// </summary>
        public List<string> CarryOverFormerIds(IDictionary<string, string> choices)
        {
            var lines = new List<string>();
            if (choices == null || choices.Count == 0) return lines;
            foreach (string key in new List<string>(choices.Keys))
            {
                string id = choices[key];
                Package now = FindFormerly(id);
                if (now == null) continue;
                choices[key] = now.Id;
                lines.Add(key + " was remembered with " + id + ", which is called " + now.Id + " now");
            }
            return lines;
        }

        public List<Package> OfType(string type)
        {
            var l = new List<Package>();
            foreach (Package p in _all) if (p.Type == type) l.Add(p);
            return l;
        }

        /// <summary>The packages built into the exe (loaded once; tests and the parts of the app that need no user packages).</summary>
        public static PackageStore BuiltIn
        {
            get
            {
                lock (_builtInLock)
                {
                    if (_builtIn == null) _builtIn = Load(null);
                    return _builtIn;
                }
            }
        }

        /// <summary>The built-in packages and, when userFolder is given (…\packages), the user's.</summary>
        public static PackageStore Load(string userFolder)
        {
            var store = new PackageStore();
            var candidates = new List<Package>();
            var builtIn = new Dictionary<string, Package>(StringComparer.Ordinal);   // the built-in package of each id
            foreach (Package p in ReadEmbedded(store._errors)) { candidates.Add(p); builtIn[p.Id] = p; }
            if (!string.IsNullOrEmpty(userFolder) && Directory.Exists(userFolder))
            {
                string[] dirs;
                // each reason a Sentence of the store's own, in the user's language where it is shown;
                // an exception's message (the system's language) is an argument or the whole sentence, as it is
                try { dirs = Directory.GetDirectories(userFolder); } catch (Exception ex) { store._errors.Add(new Sentence("The packages folder cannot be read: {0}", ex.Message)); dirs = new string[0]; }
                Array.Sort(dirs, StringComparer.OrdinalIgnoreCase);
                foreach (string dir in dirs)
                {
                    if (!File.Exists(Path.Combine(dir, "package.json"))) continue;
                    // an install that never finished (the app ended while it wrote): a package id has no
                    // dot, so "<id>.new" is never a package of its own - it was listed under "Left out" at every start. The
                    // copy in use stays where it is, and the next install of the id moves the folder aside (PackageImport.Install)
                    if (Path.GetFileName(dir).EndsWith(".new", StringComparison.OrdinalIgnoreCase)) continue;
                    try
                    {
                        Package p = Package.FromFolder(dir, PackageSource.User);
                        Package own;
                        if (!string.Equals(Path.GetFileName(dir), p.Id, StringComparison.Ordinal))
                            store._errors.Add(new Sentence("{0}: its folder is called \"{1}\"; a package folder has the name of its id.", p.Id, Path.GetFileName(dir)));
                        // a copy of another type never takes a built-in package's place (PackageImport
                        // refuses to import one; a folder copied in by hand is left out here). A copy without a type, or with one
                        // that is no package type, stays a candidate: the rules refuse it, and the built-in package is used.
                        // The types by their words in package.json, quoted, as the import's sentence has them: no
                        // article to choose, in any language
                        else if (builtIn.TryGetValue(p.Id, out own) && own.Type != p.Type && PackageTypes.IsKnown(p.Type))
                            store._errors.Add(new Sentence("{0}: the copy in the packages folder has the type \"{1}\", but the app has {0} built in with the type \"{2}\": the copy is left out.", p.Id, p.Type, own.Type));
                        else candidates.Add(p);
                    }
                    catch (PackageJsonException ex) { store._errors.Add(new Sentence("{0}: package.json is not valid JSON: {1}", Path.GetFileName(dir), ex.Message)); }
                    catch (Exception ex) { store._errors.Add(Sentence.Plain(Path.GetFileName(dir) + ": " + ex.Message)); }
                }
            }
            // one package per id: the higher version, the built-in one when they are equal
            var chosen = new Dictionary<string, Package>(StringComparer.Ordinal);
            var order = new List<string>();
            foreach (Package p in candidates)
            {
                Package had;
                if (!chosen.TryGetValue(p.Id, out had)) { chosen[p.Id] = p; order.Add(p.Id); continue; }
                int c = Package.CompareVersions(p.Version, had.Version);
                if (c > 0 || (c == 0 && p.Source == PackageSource.Embedded && had.Source == PackageSource.User)) chosen[p.Id] = p;
            }
            // validated together (requires). A chosen user copy that breaks a rule gives way to the
            // built-in package of its id, with its sentences and a line that says so, and the packages are validated again
            // (another one may have needed the copy); only then is what is still broken left out, with what needs it
            var list = new List<Package>();
            List<string> errors, absent;
            HashSet<string> broken;
            while (true)
            {
                list.Clear();
                foreach (string id in order) list.Add(chosen[id]);
                absent = new List<string>();
                errors = PackageValidator.ValidateAll(list, absent);
                broken = new HashSet<string>(StringComparer.Ordinal);
                foreach (string e in errors)
                {
                    int colon = e.IndexOf(':');
                    if (colon > 0) broken.Add(e.Substring(0, colon));
                }
                bool fellBack = false;
                foreach (string id in order)
                {
                    Package mine = chosen[id], own;
                    if (mine.Source != PackageSource.User || !broken.Contains(id) || !builtIn.TryGetValue(id, out own)) continue;
                    // the rules' sentences stay English (Plain); the store's own line after them is the user's language
                    foreach (string e in errors) if (e.StartsWith(id + ":", StringComparison.Ordinal)) store._errors.Add(Sentence.Plain(e));
                    store._errors.Add(new Sentence("{0}: the copy in the packages folder ({1}) breaks a rule, so the built-in {2} is used.", id, mine.Version, own.Version));
                    chosen[id] = own;
                    fellBack = true;
                }
                if (!fellBack) break;
            }
            foreach (string e in errors) store._errors.Add(Sentence.Plain(e));
            foreach (string e in absent) store._errors.Add(Sentence.Plain(e));   // said, but nothing is left out for it: a key without the reading it would show stays dark
            bool changed = true;
            while (changed)
            {
                changed = false;
                foreach (Package p in list)
                {
                    if (broken.Contains(p.Id)) continue;
                    if ((p.RequiresDriver.Length > 0 && broken.Contains(p.RequiresDriver)) || (p.RequiresLibrary.Length > 0 && broken.Contains(p.RequiresLibrary)))
                    {
                        broken.Add(p.Id); changed = true;
                        store._errors.Add(new Sentence("{0}: left out with the package it needs.", p.Id));
                    }
                }
            }
            list.Sort(delegate(Package a, Package b)
            {
                int c = ((int)a.Source).CompareTo((int)b.Source);
                return c != 0 ? c : string.CompareOrdinal(a.Id, b.Id);
            });
            foreach (Package p in list)
            {
                if (broken.Contains(p.Id)) continue;
                store._all.Add(p);
                store._byId[p.Id] = p;
            }
            return store;
        }

        /// <summary>
        /// The packages whose package.json the build embedded; their other files are resources of the same prefix. errors
        /// gets the store's sentences for a built-in package that cannot be used (a build the package checker let through).
        /// </summary>
        static List<Package> ReadEmbedded(List<Sentence> errors)
        {
            var list = new List<Package>();
            Assembly asm = typeof(PackageStore).Assembly;
            var names = new List<string>(asm.GetManifestResourceNames());
            names.Sort(StringComparer.Ordinal);
            var all = new HashSet<string>(names, StringComparer.Ordinal);
            foreach (string res in names)
            {
                if (!res.StartsWith(Prefix, StringComparison.Ordinal) || !res.EndsWith(".package.json", StringComparison.Ordinal)) continue;
                string folder = res.Substring(Prefix.Length, res.Length - Prefix.Length - ".package.json".Length);   // the package's folder name = its id
                try
                {
                    string text;
                    using (Stream s = asm.GetManifestResourceStream(res))
                    using (var r = new StreamReader(s, Encoding.UTF8)) text = r.ReadToEnd();
                    string f = folder;
                    Package p = Package.FromJson(text, PackageSource.Embedded, res, delegate(string file)
                    {
                        string rn = Prefix + f + "." + file;
                        if (!all.Contains(rn)) return null;
                        using (Stream s = asm.GetManifestResourceStream(rn))
                        using (var m = new MemoryStream()) { s.CopyTo(m); return m.ToArray(); }
                    });
                    // its data files: the other resources of its folder that its package.json names (AddFile; the build's
                    // checker refuses a file of a package nothing names)
                    string head = Prefix + folder + ".";
                    foreach (string rn in names) if (rn != res && rn.StartsWith(head, StringComparison.Ordinal)) p.AddFile(rn.Substring(head.Length));
                    if (!string.Equals(folder, p.Id, StringComparison.Ordinal)) errors.Add(new Sentence("{0}: it is built in from the folder \"{1}\"; a package folder has the name of its id.", p.Id, folder));
                    else list.Add(p);
                }
                catch (PackageJsonException ex) { errors.Add(new Sentence("{0}: package.json is not valid JSON: {1}", folder, ex.Message)); }
                catch (Exception ex) { errors.Add(Sentence.Plain(folder + ": " + ex.Message)); }
            }
            return list;
        }
    }
}
