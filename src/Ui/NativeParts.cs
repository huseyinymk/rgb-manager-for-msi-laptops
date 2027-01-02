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
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace RgbManagerForMsiLaptops.Ui
{
    /// <summary>
    /// The libraries the windows are drawn with that are no .NET code (Skia, HarfBuzz, ANGLE). The Windows app is one file, so it
    /// carries them in itself (rgb-manager-for-msi-laptops.csproj, CarryNativeParts) and Windows loads them from a file of their own: the
    /// installed copy's stand in its folder in Program Files ("parts\&lt;content&gt;\", which the installer writes), a copy that is
    /// not installed - a download, a build - puts them into the temporary folder. A build that does not carry them has them
    /// beside it, where .NET finds them, and so has the Linux package.
    /// </summary>
    public sealed class NativePart
    {
        public const string Folder = "parts";
        const string Prefix = "RgbManagerForMsiLaptops.Native.";   // then the first digits of its SHA-256, a dot and its file's name

        readonly string _resource;
        /// <summary>The first 16 hex digits of the content's SHA-256: the name of the folder it stands in. Another content stands in another one, so a copy that still runs keeps its own.</summary>
        public readonly string Sum;
        /// <summary>The library's own file name: what asks for it knows it by this.</summary>
        public readonly string Library;
        /// <summary>Where it stands within a folder of them: "&lt;Sum&gt;\&lt;Library&gt;".</summary>
        public string Place { get { return Path.Combine(Sum, Library); } }

        NativePart(string resource)
        {
            _resource = resource;
            string rest = resource.Substring(Prefix.Length);
            int dot = rest.IndexOf('.');
            Sum = rest.Substring(0, dot); Library = rest.Substring(dot + 1);
        }

        /// <summary>What this exe carries; nothing on Linux and in a build beside its libraries.</summary>
        public static readonly List<NativePart> All = Find();
        static List<NativePart> Find()
        {
            var all = new List<NativePart>();
            foreach (string r in Assembly.GetExecutingAssembly().GetManifestResourceNames()) if (r.StartsWith(Prefix, StringComparison.Ordinal)) all.Add(new NativePart(r));
            return all;
        }

        public byte[] Content()
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(_resource))
            {
                var body = new byte[s.Length];
                s.ReadExactly(body);
                return body;
            }
        }

        static bool _loaded;
        /// <summary>
        /// Loads them, once, before anything asks for them: then what asks for one by its name gets this one. (Windows hands out
        /// a library that is loaded already by its file's name; one it looks for goes through the system's folders first, and
        /// another program's older Skia in one of them came up first: measured.)
        /// </summary>
        public static void Load()
        {
            if (_loaded) return;
            _loaded = true;
            foreach (NativePart p in All) NativeLibrary.Load(p.File());
        }

        /// <summary>Where a copy without its "parts" folder beside it keeps them.</summary>
        public static string TemporaryFolder { get { return Path.Combine(Path.GetTempPath(), "RgbManagerForMsiLaptops-" + Folder); } }

        string File()
        {
            string installed = Path.Combine(AppContext.BaseDirectory, Folder, Place);
            if (System.IO.File.Exists(installed)) return installed;
            // The temporary folder is any program's to write to, and this copy may have more rights than the others of its user: the
            // file is read whole and compared, and held open meanwhile, so that nobody changes it between the look and the load
            byte[] body = Content();
            string dir = Path.Combine(TemporaryFolder, Sum);
            for (int attempt = 0; ; attempt++)
            {
                string file = Path.Combine(dir, Library);
                Directory.CreateDirectory(dir);
                if (!System.IO.File.Exists(file)) Write(file, body);
                using (var held = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    if (held.Length == body.Length && CryptographicOperations.FixedTimeEquals(SHA256.HashData(held), SHA256.HashData(body)))
                    {
                        NativeLibrary.Load(file);   // (while it is held: the library's own name, loaded once)
                        return file;
                    }
                }
                if (attempt > 0) throw new IOException("The library " + Library + " could not be written to " + dir);
                dir = Path.Combine(dir, Guid.NewGuid().ToString("N"));   // what stands there is something else: a folder of this run's own
            }
        }

        static void Write(string file, byte[] body)
        {
            string fresh = file + "." + Guid.NewGuid().ToString("N");
            System.IO.File.WriteAllBytes(fresh, body);
            try { System.IO.File.Move(fresh, file); }   // (two copies at once: the first one's stays)
            catch (IOException) { System.IO.File.Delete(fresh); if (!System.IO.File.Exists(file)) throw; }
        }
    }
}
