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
using System.IO.Compression;
using System.Text;

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>
    /// Exporting a package (Settings › Developers' "Export a package", and the LED mapping tool's and the EC dump tool's
    /// export of what they made): a data package - a device package or an EC map, built in
    /// or added by the user - is written into one file, a zip with package.json and its data files at the top, which
    /// "Add from a file" reads on another laptop (PackageImport). The file is called &lt;id&gt;-&lt;version&gt;.rgbpkg.
    /// A package with code is not exported: drivers come only with the app, and no import would take it. Any thread.
    /// </summary>
    public static class PackageExport
    {
        /// <summary>The extension of an exported package (a zip).</summary>
        public const string Extension = ".rgbpkg";

        /// <summary>The name an export of the package gets: "steelseries-per-key-rgb-keyboard-1st-version-1.0.0.rgbpkg".</summary>
        public static string FileNameOf(Package p)
        {
            return p == null ? "package" + Extension : p.Id + "-" + (string.IsNullOrEmpty(p.Version) ? "0" : p.Version) + Extension;
        }

        /// <summary>The package can be exported (it carries data only).</summary>
        public static bool CanExport(Package p) { return p != null && !PackageTypes.IsCode(p.Type); }

        /// <summary>
        /// Writes the package into path (replaced when it exists). Returns null, or why it failed (a
        /// Sentence, shown in the user's language). package.json is the package's own file, byte for byte (or its manifest
        /// written again when the file cannot be read).
        /// </summary>
        public static Sentence Export(Package p, string path)
        {
            if (p == null) return new Sentence("No package.");
            // "a package with code": a library - the code drivers share - is not exported either
            if (!CanExport(p)) return new Sentence("{0} is a package with code: drivers and the code they share come only with the app, so it is not exported.", p.Id);
            try
            {
                // everything is read first: a file that cannot be read leaves no half-written export behind
                var files = new List<KeyValuePair<string, byte[]>>();
                files.Add(new KeyValuePair<string, byte[]>("package.json", p.ReadFile("package.json") ?? new UTF8Encoding(false).GetBytes(PackageJson.Write(p.Manifest))));
                foreach (string name in p.FileNames)
                {
                    byte[] data = p.ReadFile(name);
                    if (data == null) return new Sentence("{0}: its file \"{1}\" cannot be read.", p.Id, name);
                    files.Add(new KeyValuePair<string, byte[]>(name, data));
                }
                string temp = path + ".part";
                bool swapping = false;   // the swap has begun: it may have taken the old file away
                try
                {
                    using (FileStream fs = File.Create(temp))
                    {
                        using (var zip = new ZipArchive(fs, ZipArchiveMode.Create, true))
                            foreach (KeyValuePair<string, byte[]> f in files) Add(zip, f.Key, f.Value);
                        fs.Flush(true);   // on the disk before it takes the old file's place
                    }
                    // the file the user chose to replace (the save dialog asked) stays until the new one
                    // has taken its place: it was deleted first, and a move that failed then left neither (the finally below
                    // deletes the ".part")
                    swapping = true;
                    AppStore.SwapIntoPlace(temp, path);
                }
                finally
                {
                    // a failed export leaves no half-written ".part" file behind.
                    // Unless it is the one export left: a swap that failed after the old file was gone (AppStore.WriteAtomic
                    // says how) took the new one with it, and neither was left
                    try { if ((!swapping || File.Exists(path)) && File.Exists(temp)) File.Delete(temp); } catch { }
                }
                return null;
            }
            catch (Exception ex) { return Sentence.Plain(ex.Message); }
        }

        static void Add(ZipArchive zip, string name, byte[] data)
        {
            ZipArchiveEntry e = zip.CreateEntry(name, CompressionLevel.Optimal);
            using (Stream s = e.Open()) s.Write(data, 0, data.Length);
        }
    }
}
