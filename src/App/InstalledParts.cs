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
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using RgbManagerForMsiLaptops.Ui;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// What stands beside the installed exe on Windows: the libraries the windows are drawn with (NativePart, in "parts")
    /// and the command for the terminal (src/Terminal; in "command", under its long and its short name), whose folder is on the account's PATH, so
    /// that either can be typed in any terminal. The files are the machine's, the PATH the account's, as the rest of an
    /// install. This exe carries them; a build that does not (a development run's) writes none.
    /// </summary>
    static class InstalledParts
    {
        const string CommandFolder = "command", CommandResource = "RgbManagerForMsiLaptops.Terminal.exe";
        static readonly string[] CommandFiles = { Installer.FileName + ".exe", Installer.ShortName + ".exe" };

        /// <summary>The names the parts have had in any version - a folder named after the content, the library's name in it: what an install or uninstall takes away is ours.</summary>
        static readonly Regex PartFolder = new Regex("^[0-9a-f]{16}$", RegexOptions.CultureInvariant), PartName = new Regex(@"^(libSkiaSharp|libHarfBuzzSharp|av_libglesv2)\.dll$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

        /// <summary>Writes them into the folder of an install, and takes away another version's. Throws what keeps a library from being there: without one no window opens.</summary>
        public static void Write(string dir)
        {
            string parts = Path.Combine(dir, NativePart.Folder);
            var now = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (NativePart p in NativePart.All)
            {
                string file = Path.Combine(parts, p.Place);
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                now.Add(file);
                WriteFile(file, p.Content());
            }
            foreach (string old in Ours(dir)) if (!now.Contains(old)) { try { File.Delete(old); } catch (Exception) { } }   // (the copy that left may still have it open: the next install takes it)
            DeleteEmptyFolders(dir);
            using (Stream s = typeof(InstalledParts).Assembly.GetManifestResourceStream(CommandResource))
            {
                if (s == null) return;
                var body = new byte[s.Length];
                s.ReadExactly(body);
                WriteCommand(dir, body);
            }
        }

        static void WriteCommand(string dir, byte[] body)
        {
            Directory.CreateDirectory(Path.Combine(dir, CommandFolder));
            foreach (string name in CommandFiles)
            {
                string file = Path.Combine(dir, CommandFolder, name);
                try { WriteFile(file, body); }
                catch (Exception) when (File.Exists(file)) { }   // (an earlier one that waits for a command right now: it does the same)
            }
        }

        /// <summary>A file with this content: as it is when it has it already, else written beside and moved to its place.</summary>
        static void WriteFile(string file, byte[] body)
        {
            if (File.Exists(file) && new FileInfo(file).Length == body.Length && File.ReadAllBytes(file).AsSpan().SequenceEqual(body)) return;
            string fresh = file + Installer.NewExeSuffix;
            using (var f = new FileStream(fresh, FileMode.Create, FileAccess.Write, FileShare.None)) { f.Write(body, 0, body.Length); f.Flush(true); }
            File.Move(fresh, file, true);
        }

        /// <summary>Our libraries in the folder of an install, this version's and others'.</summary>
        public static List<string> Ours(string dir)
        {
            var files = new List<string>();
            string parts = Path.Combine(dir, NativePart.Folder);
            if (!Directory.Exists(parts)) return files;
            foreach (string d in Directory.GetDirectories(parts))
                if (PartFolder.IsMatch(Path.GetFileName(d))) foreach (string f in Directory.GetFiles(d)) if (PartName.IsMatch(Path.GetFileName(f))) files.Add(f);
            return files;
        }

        /// <summary>Takes ours away, and their folders when that left them empty. What is in use stays (Installer.RemoveRunningCopy moves it aside).</summary>
        public static void Delete(string dir)
        {
            if (string.IsNullOrEmpty(dir)) return;
            foreach (string f in Ours(dir)) { try { File.Delete(f); } catch (Exception) { } }
            foreach (string name in CommandFiles) { try { File.Delete(Path.Combine(dir, CommandFolder, name)); } catch (Exception) { } }
            DeleteEmptyFolders(dir);
        }
        public static void DeleteEmptyFolders(string dir)
        {
            string parts = Path.Combine(dir, NativePart.Folder);
            try { if (Directory.Exists(parts)) foreach (string d in Directory.GetDirectories(parts)) if (PartFolder.IsMatch(Path.GetFileName(d)) && Directory.GetFileSystemEntries(d).Length == 0) Directory.Delete(d); }
            catch (Exception) { }
            foreach (string name in new[] { NativePart.Folder, CommandFolder })
            {
                string d = Path.Combine(dir, name);
                try { if (Directory.Exists(d) && Directory.GetFileSystemEntries(d).Length == 0) Directory.Delete(d); } catch (Exception) { }
            }
        }

        // ------------------------------------------------------------------ the account's PATH

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint msg, IntPtr w, string l, uint flags, uint timeout, out IntPtr result);

        /// <summary>
        /// A PATH with the folder in it once - where it stands already, else at the end - and without the other one (an earlier
        /// install's). What the user has in it stays as it is written; empty places between two ";" go.
        /// </summary>
        static string WithFolder(string path, string folder, string without)
        {
            var kept = new List<string>();
            bool has = false;
            foreach (string p in (path ?? "").Split(';'))
            {
                string there = p.Trim().TrimEnd('\\');
                if (there.Length == 0) continue;
                if (Same(there, folder)) { if (has) continue; has = true; }
                else if (Same(there, without)) continue;
                kept.Add(p);
            }
            if (folder != null && !has) kept.Add(folder);
            return string.Join(";", kept);
        }
        static bool Same(string a, string b) { return b != null && string.Equals(a, b.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase); }

        static string FolderIn(string dir) { return string.IsNullOrEmpty(dir) ? null : Path.Combine(dir, CommandFolder); }

        /// <summary>The command in the terminals opened from now on: the folder of this install on the account's PATH, an earlier install's off it. dir null = off it alone.</summary>
        public static bool SetPath(string dir, string earlier)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey("Environment"))
                {
                    if (k == null) return false;
                    // as it is written, its variables not replaced: they are the user's
                    string was = k.GetValue("Path", "", RegistryValueOptions.DoNotExpandEnvironmentNames) as string ?? "";
                    string now = WithFolder(was, FolderIn(dir), FolderIn(earlier));
                    if (now == was) return true;
                    if (now.Length == 0) k.DeleteValue("Path", false); else k.SetValue("Path", now, RegistryValueKind.ExpandString);
                }
                IntPtr r;
                SendMessageTimeout((IntPtr)0xFFFF, 0x1A, IntPtr.Zero, "Environment", 2, 1000, out r);   // WM_SETTINGCHANGE to every window: Explorer gives the new PATH to what it starts
                return true;
            }
            catch (Exception) { return false; }
        }
    }
}
