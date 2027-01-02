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
using System.IO.Compression;

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>
    /// Importing a package (Settings › Hardware's "Add from a file"; the LED mapping tool and the EC dump tool install
    /// what they made the same way, FromFiles): a data package - a device package or an EC map - from a .zip file, a
    /// folder or its package.json is read, checked against the packages in use, and copied into the data folder's
    /// packages\&lt;id&gt;\, where the store reads it at the next start.
    ///
    /// Only package.json and the files it names (Package.NamedFiles: a zone's picture or drawing) are taken, from beside
    /// package.json and by plain names only (no folders: a driver's code in a driver\ folder never comes along - drivers
    /// are part of the app itself; nor a desktop.ini, a Thumbs.db or a note the package does not
    /// name, which went into the install and on into every export); a package with code is refused, and so is anything
    /// bigger than MaxBytes. A package the store would not use is refused with the reason: one that breaks a package
    /// rule (the validator's sentences), one the app has built in as new or newer (the built-in copy wins then), or
    /// one whose id the app has built in as a package of another type (the store leaves such a copy
    /// out). The user's older copy of the same package is not deleted: Install moves it to packages\.replaced\.
    /// The reasons are Sentences - the pages show them in the user's language, the log in English; a
    /// package rule's sentence stays English (Sentence.Plain). Nothing here talks to a device. Any thread.
    /// </summary>
    public sealed class PackageImport
    {
        /// <summary>The most bytes a package may bring (its files together).</summary>
        const long MaxBytes = 32L * 1024 * 1024;

        /// <summary>The name of the folder the replaced copies go to (inside the packages folder; the store skips it: no package.json at its top).</summary>
        public const string ReplacedFolder = ".replaced";

        readonly Dictionary<string, byte[]> _files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);

        /// <summary>The package read from the source (null when it could not be read).</summary>
        public Package Package { get; private set; }

        /// <summary>Why it cannot be imported, in a sentence (null: it can).</summary>
        public Sentence Error { get; private set; }

        /// <summary>The user's copy of the same package that Install would replace (the page asks first), or null.</summary>
        public Package Replaces { get; private set; }

        /// <summary>The names of the files Install would write.</summary>
        public ICollection<string> Files { get { return _files.Keys; } }

        PackageImport() { }

        /// <summary>
        /// Reads a package from a .zip file (package.json at its top or one folder down), a folder with a package.json,
        /// or the package.json itself, and checks it against the packages in use (current may be null: the built-in ones).
        /// </summary>
        public static PackageImport Read(string source, PackageStore current)
        {
            var r = new PackageImport();
            try
            {
                if (string.IsNullOrEmpty(source)) { r.Error = new Sentence("No file was given."); return r; }
                string ext = Path.GetExtension(source);
                if (File.Exists(source) && (string.Equals(ext, ".zip", StringComparison.OrdinalIgnoreCase) || string.Equals(ext, PackageExport.Extension, StringComparison.OrdinalIgnoreCase))) r.ReadZip(source);   // a .rgbpkg is a zip
                else if (File.Exists(source) && string.Equals(Path.GetFileName(source), "package.json", StringComparison.OrdinalIgnoreCase)) r.ReadFolder(Path.GetDirectoryName(source));
                else if (Directory.Exists(source)) r.ReadFolder(source);
                // the extension is one fixed word (".rgbpkg"), so its "a" stays: build\check.ps1 allows this sentence by its text
                else { r.Error = new Sentence("Choose a {0} or .zip file, a package folder or its package.json.", PackageExport.Extension); return r; }
                if (r.Error != null) return r;
                r.Check(current ?? PackageStore.BuiltIn);
            }
            catch (PackageJsonException ex) { r.Error = new Sentence("package.json is not valid JSON: {0}", ex.Message); r.Package = null; }
            catch (Exception ex) { r.Error = Sentence.Plain(ex.Message); }
            return r;
        }

        /// <summary>
        /// A package made in memory - the LED mapping tool's, the EC dump tool's -: its files by name (package.json and its data
        /// files, plain names only), checked against the packages in use like any other import.
        /// </summary>
        public static PackageImport FromFiles(IDictionary<string, byte[]> files, PackageStore current)
        {
            var r = new PackageImport();
            try
            {
                var plain = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
                if (files != null)
                    foreach (KeyValuePair<string, byte[]> f in files)
                        if (f.Value != null && Package.IsPlainFileName(f.Key)) plain[f.Key] = f.Value;
                r.Take(delegate(string name) { return plain.ContainsKey(name) ? name : null; },
                       delegate(string name, long left) { byte[] b = plain[name]; return b.Length > left ? null : b; });
                if (r.Error == null) r.Check(current ?? PackageStore.BuiltIn);
            }
            catch (PackageJsonException ex) { r.Error = new Sentence("package.json is not valid JSON: {0}", ex.Message); r.Package = null; }
            catch (Exception ex) { r.Error = Sentence.Plain(ex.Message); }
            return r;
        }

        /// <summary>
        /// Takes package.json and the files it names (Package.NamedFiles) from a source - and
        /// nothing else. find(name) gives the source's own name of a file of that plain name (its case), null when it has
        /// none; read(name, left) its bytes, null when it holds more than left bytes. Every file counts against MaxBytes.
        /// The files are kept by the names package.json gives them, which Install writes. Until then every file of the
        /// source came along: an archive of 30,000 empty files was installed, and the store read them all at every start.
        /// A package.json that is not JSON throws PackageJsonException (the callers say so).
        /// </summary>
        void Take(Func<string, string> find, Func<string, long, byte[]> read)
        {
            string at = find("package.json");
            if (at == null) { Error = new Sentence("The package has no package.json."); return; }
            long left = MaxBytes;
            byte[] manifest = read(at, left);
            if (manifest == null) { Error = TooBig(); return; }
            left -= manifest.Length;
            _files["package.json"] = manifest;
            foreach (string name in Package.NamedFiles(PackageJson.ParseObject(PackageJson.TextOf(manifest))))
            {
                at = find(name);
                if (at == null) continue;   // a picture that is not there: the package rules say so
                byte[] b = read(at, left);
                if (b == null) { Error = TooBig(); return; }
                left -= b.Length;
                _files[name] = b;
            }
        }

        void ReadZip(string path)
        {
            using (ZipArchive zip = ZipFile.OpenRead(path))
            {
                // the folder of package.json: the archive's top, or one folder down ("keyboard-x/package.json")
                string prefix = null;
                foreach (ZipArchiveEntry e in zip.Entries)
                {
                    string n = e.FullName.Replace('\\', '/');
                    if (string.Equals(n, "package.json", StringComparison.OrdinalIgnoreCase)) { prefix = ""; break; }
                    int slash = n.IndexOf('/');
                    if (prefix == null && slash > 0 && n.IndexOf('/', slash + 1) < 0 && string.Equals(n.Substring(slash + 1), "package.json", StringComparison.OrdinalIgnoreCase))
                        prefix = n.Substring(0, slash + 1);
                }
                if (prefix == null) { Error = new Sentence("The zip file has no package.json (at its top or in one folder)."); return; }
                // the entries beside package.json, by their plain names: an entry in a folder (a driver's code, "sub/x.png"),
                // one that leads out of the package's folder ("../x.json") and an odd name ("CON.json", ".hidden") is never
                // taken - Install writes every file by its name into the package's folder (the loop self-test holds it)
                var entries = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
                foreach (ZipArchiveEntry e in zip.Entries)
                {
                    string n = e.FullName.Replace('\\', '/');
                    if (!n.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                    string name = n.Substring(prefix.Length);
                    if (name.Length == 0 || name.IndexOf('/') >= 0 || !Package.IsPlainFileName(name) || entries.ContainsKey(name)) continue;
                    entries[name] = e;
                }
                Take(delegate(string name) { return entries.ContainsKey(name) ? name : null; },
                     delegate(string name, long left) { return Unpack(entries[name], left); });
            }
        }

        /// <summary>
        /// An entry's bytes as it really unpacks, or null when it unpacks to more than left bytes. The
        /// size in the zip's header is only a claim: what the entry unpacks to is counted as it comes, so a crafted archive
        /// cannot fill the memory.
        /// </summary>
        static byte[] Unpack(ZipArchiveEntry e, long left)
        {
            if (e.Length > left) return null;
            using (Stream s = e.Open())
            using (var ms = new MemoryStream())
            {
                var buf = new byte[81920];
                int got;
                while ((got = s.Read(buf, 0, buf.Length)) > 0)
                {
                    if (ms.Length + got > left) return null;
                    ms.Write(buf, 0, got);
                }
                return ms.ToArray();
            }
        }

        void ReadFolder(string folder)
        {
            if (!File.Exists(Path.Combine(folder, "package.json"))) { Error = new Sentence("The folder has no package.json."); return; }
            // each file looked up by its name (the names Take asks for are plain): the folder is not listed
            Take(delegate(string name) { return File.Exists(Path.Combine(folder, name)) ? name : null; },
                 delegate(string name, long left)
                 {
                     string p = Path.Combine(folder, name);
                     return new FileInfo(p).Length > left ? null : File.ReadAllBytes(p);
                 });
        }

        void Check(PackageStore current)
        {
            byte[] manifest;
            if (!_files.TryGetValue("package.json", out manifest)) { Error = new Sentence("The package has no package.json."); return; }
            // decoded as the store decodes a package folder (PackageJson.TextOf): a UTF-16
            // package.json was refused here as "not valid JSON" while the store used the same folder copied in by hand
            string json = PackageJson.TextOf(manifest);
            Dictionary<string, byte[]> files = _files;
            Package p = Package.FromJson(json, PackageSource.User, "import", delegate(string name)
            {
                byte[] b;
                return name != null && files.TryGetValue(name, out b) ? b : null;
            });
            Package = p;
            if (string.IsNullOrEmpty(p.Id)) { Error = new Sentence("package.json has no id."); return; }
            // "a package with code", not "a driver package": a library - the code drivers share - is
            // refused as well
            if (PackageTypes.IsCode(p.Type))
            {
                Error = new Sentence("{0} is a package with code: drivers and the code they share are part of the app itself and come only with it, so a package with code cannot be imported.", p.Id);
                return;
            }
            // a package the app has built in as another type: the store would leave the copy out (a data
            // package under a built-in driver's id took the driver's place, and the laptop lost the zones that need it). A
            // copy without a type, or with one that is no package type, is left to the rules below, which say what is wrong
            // (this sentence read "this copy is a  and cannot take its place" for it). The types by their words in
            // package.json, quoted: no article to choose, in any language
            Package builtIn = PackageStore.BuiltIn.Find(p.Id);
            if (builtIn != null && builtIn.Type != p.Type && PackageTypes.IsKnown(p.Type))
            {
                Error = new Sentence("The app has {0} built in with the type \"{1}\"; this copy has the type \"{2}\" and cannot take its place.", p.Id, builtIn.Type, p.Type);
                return;
            }
            // what the store would do with it: the higher version wins, the built-in copy when they are equal.
            // Against the built-in copy whatever copy is in use now: compared only while the built-in copy was
            // the one in use, an older copy imported over the user's newer one passed - Install moved the user's working
            // copy aside, the store then chose the built-in package, and the import had done nothing but that
            if (builtIn != null && Package.CompareVersions(p.Version, builtIn.Version) <= 0)
            {
                Error = new Sentence("The app has {0} {1} built in, as new as this copy ({2}) or newer: this copy would not be used.", p.Id, builtIn.Version, p.Version);
                return;
            }
            Package had = current.Find(p.Id);
            if (had != null && had.Source == PackageSource.User) Replaces = had;
            // a copy of a package under the id it had before (an export made before the package was renamed): the app has it
            // under its new name - an older or equal copy would only stand beside it
            Package renamed = had == null ? current.FindFormerly(p.Id) : null;
            if (renamed != null && Package.CompareVersions(p.Version, renamed.Version) <= 0)
            {
                Error = new Sentence("{0} is called {1} in the app now, and the app has it as new as this copy ({2}) or newer: this copy would not be used.", p.Id, renamed.Id, p.Version);
                return;
            }
            // the package rules, among the packages in use (a device package needs its light driver, an EC map names only the
            // values its driver declares...) - the rules' own ValidateAmong, which the two tools use as well. Their
            // sentences stay English (Sentence.Plain), as the EC dump tool keeps them; the count of the rest is the tool's own
            List<string> mine = PackageValidator.ValidateAmong(p, current.All);
            if (mine.Count > 0)
            {
                Sentence rules = Sentence.Plain(string.Join(" ", mine.GetRange(0, Math.Min(4, mine.Count)).ToArray()));
                Error = mine.Count > 4 ? new Sentence("{0} (and {1} more)", rules, mine.Count - 4) : rules;
            }
        }

        /// <summary>Why a package is refused for its size: the one sentence of the three places that measure it.</summary>
        static Sentence TooBig() { return new Sentence("The package is bigger than {0} MB.", MaxBytes / (1024 * 1024)); }

        /// <summary>
        /// Writes the package into userFolder\&lt;id&gt;\ (userFolder = the data folder's packages folder). The user's copy
        /// that was there is moved to userFolder\.replaced\&lt;id&gt;-&lt;time&gt;\, not deleted. Returns null, or why it failed.
        /// A failure leaves nothing half done: the "&lt;id&gt;.new" folder the files were written
        /// into goes (it stayed, and the store listed it under "Left out" at every start until the same id was installed
        /// again), and a copy moved aside for the new one comes back when the new one cannot take its place (the package
        /// was gone until the next install, without a word). The two causes a user can mend are said in a sentence of
        /// their own - a file of the old copy open in another program, a file with the package's folder name - where the
        /// system's message (in the system's language) said little.
        /// </summary>
        public Sentence Install(string userFolder)
        {
            if (Error != null) return Error;
            if (Package == null) return new Sentence("Nothing was read.");
            string target = null, fresh = null, moved = null;
            try
            {
                Directory.CreateDirectory(userFolder);
                target = Path.Combine(userFolder, Package.Id);
                if (File.Exists(target)) return new Sentence("The packages folder has a file called {0} - the name of this package's folder: move or rename that file, then import the package again.", Package.Id);
                string unfinished = target + ".new";
                if (Directory.Exists(unfinished)) Directory.Move(unfinished, Path.Combine(ReplacedPath(userFolder), Package.Id + "-unfinished-" + Stamp()));
                fresh = unfinished;
                Directory.CreateDirectory(fresh);
                foreach (KeyValuePair<string, byte[]> f in _files) File.WriteAllBytes(Path.Combine(fresh, f.Key), f.Value);
                if (Directory.Exists(target))
                {
                    string aside = Path.Combine(ReplacedPath(userFolder), Package.Id + "-" + Stamp());
                    try { Directory.Move(target, aside); }
                    catch (Exception ex)
                    {
                        if (!(ex is IOException || ex is UnauthorizedAccessException)) throw;
                        Remove(fresh);
                        return new Sentence("The copy of {0} in the packages folder could not be moved aside - a file of it may be open in another program: close it, then import the package again. ({1})", Package.Id, ex.Message);
                    }
                    moved = aside;
                }
                Directory.Move(fresh, target);
                return null;
            }
            catch (Exception ex)
            {
                // the copy moved aside goes back to its place, and the half-written folder goes
                if (moved != null && target != null && !Directory.Exists(target)) { try { Directory.Move(moved, target); } catch (Exception) { } }
                Remove(fresh);
                return Sentence.Plain(ex.Message);
            }
        }

        /// <summary>Deletes a folder Install made, when it is there; a folder that cannot be deleted stays (the next install of the id moves it aside).</summary>
        static void Remove(string folder)
        {
            if (folder == null) return;
            try { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
            catch (Exception) { }
        }

        static string ReplacedPath(string userFolder)
        {
            string p = Path.Combine(userFolder, ReplacedFolder);
            Directory.CreateDirectory(p);
            return p;
        }

        static string Stamp() { return DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture); }
    }
}
