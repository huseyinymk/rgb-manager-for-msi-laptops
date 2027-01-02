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
using System.Formats.Tar;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

/// <summary>
/// The Linux packages, made on Windows or Linux alike with nothing but the .NET SDK (build\build.ps1 -Linux, or
/// "dotnet run --project build/linux -- [folder]"). It publishes the app for linux-x64 and writes into the folder (bin by default):
///   rgb-manager-for-msi-laptops_debian_amd64.deb        for Debian and what is based on it (Ubuntu, Mint)
///   rgb-manager-for-msi-laptops_arch_x86_64.pkg.tar.gz  for Arch and what is based on it (CachyOS, EndeavourOS)
///   rgb-manager-for-msi-laptops_linux_x64.tar.gz        for any other: its install.sh puts the app into the user's own folder
/// A package has the app in /usr/lib, its command under both its names in /usr/bin, its menu entry and icon, and the udev rule that gives the
/// lighting controllers to whoever sits at the computer (UdevRules: the drivers' own list).
/// A .deb is an ar archive of three members - its format's version, the package's control files and its files, each a
/// tar archive -, Arch's one tar archive whose first files describe it (PKGINFO(5), ALPM-MTREE(5)). They are written here as dpkg and
/// pacman read them (gzip, owner root, the modes of a package's files), so neither has to be there.
/// </summary>
static class MakePackages
{
    const string Name = RgbManagerForMsiLaptops.App.Installer.FileName, Lib = "usr/lib/" + Name, AppFile = Name;
    const string About = "Lighting of MSI laptops' keyboards, light bars and logos: effects, layers, triggers and profiles, with a window and from the terminal";

    /// <summary>
    /// The International Components for Unicode: .NET reads every culture from them - the
    /// app compares the Turkish i and I as Turkish does -, and without them it ends before its first line ("Couldn't find a
    /// valid ICU package", a fresh Ubuntu 26.04 in WSL). Its package carries its version in its name: any of the ones the
    /// distributions .NET runs on have, from Ubuntu 22.04's 70 to Ubuntu 27.04's 79 (Debian 12: 72, Debian 13: 76).
    /// </summary>
    const string Icu = "libicu79 | libicu78 | libicu77 | libicu76 | libicu75 | libicu74 | libicu73 | libicu72 | libicu71 | libicu70";

    static int Main(string[] args)
    {
        string work = Path.Combine(Path.GetTempPath(), "rgb-manager-for-msi-laptops-linux-" + Guid.NewGuid().ToString("N"));   // (this run's own)
        try
        {
            string root = Root();
            string folder = args.Length > 0 ? Path.GetFullPath(args[0]) : Path.Combine(root, "bin");
            string installer = File.ReadAllText(Path.Combine(root, "src", "App", "Installer.cs"));
            string version = Constant(installer, "Version"), app = Constant(installer, "AppName"), years = Constant(installer, "CopyrightYears");
            string developer = Constant(installer, "DeveloperName") + " <huseyin@yamakoglu.com>";
            string source = RgbManagerForMsiLaptops.App.Updates.SourcePage;
            string published = Path.Combine(work, "app");
            if (Run(Dotnet(), "publish", Path.Combine(root, "rgb-manager-for-msi-laptops.csproj"), "-c", "Release", "-r", "linux-x64", "-o", published, "-nologo", "-v", "q", "-clp:ErrorsOnly") != 0) return Fail("the app did not build for Linux");
            // as build\build.ps1 for Windows: none of Avalonia's controls under the Microsoft Public License (THIRD-PARTY-NOTICES.md)
            string linked = Encoding.ASCII.GetString(File.ReadAllBytes(Path.Combine(root, "obj", "rgb-manager-for-msi-laptops", "Release", "linux-x64", "linked", "Avalonia.Controls.dll")));
            foreach (string n in new[] { "AutoCompleteBox", "CalendarItem", "CalendarDatePicker", "ISelectionAdapter" })
                if (linked.Contains(n, StringComparison.Ordinal)) return Fail("the app has Avalonia's " + n + " in it, which is under the Microsoft Public License");

            var files = new List<Entry>();
            foreach (string f in Directory.GetFiles(published))
            {
                string n = Path.GetFileName(f);
                files.Add(Entry.File(Lib + "/" + n, File.ReadAllBytes(f), n == AppFile ? 0b111_101_101 : 0b110_100_100));
            }
            if (!files.Exists(e => e.Path == Lib + "/" + AppFile)) return Fail("the published app has no " + AppFile);
            // as build\build.ps1 for Windows: no folder of the computer it was built on (rgb-manager-for-msi-laptops.csproj, TrimmerRemoveSymbols)
            foreach (Entry e in files)
                foreach (string inner in new[] { "obj", "src" })
                    if (e.Body != null && e.Body.AsSpan().IndexOf(Encoding.UTF8.GetBytes(Path.Combine(root, inner) + Path.DirectorySeparatorChar)) >= 0)
                        return Fail(e.Path + " names the folder it was built in");
            Entry menu = Entry.Text("usr/share/applications/" + Name + ".desktop",
                "[Desktop Entry]\nType=Application\nName=" + app + "\nComment=The lights of the laptop's keyboard, bar and logo\nExec=" + Name + " --window\nIcon=" + Name
                + "\nTerminal=false\nCategories=Settings;HardwareSettings;\nKeywords=RGB;keyboard;lighting;MSI;\n");
            Entry icon = Entry.File("usr/share/icons/hicolor/256x256/apps/" + Name + ".png", LargestPng(Path.Combine(root, "build", "app.ico")), 0b110_100_100);
            // for a computer without a desktop: "rmfml settings autostart on" turns it on (LinuxAutostart)
            Entry service = Entry.Text("usr/lib/systemd/user/" + Name + ".service", "[Unit]\nDescription=" + app + " (without a window)\nDocumentation=" + source
                + "\n\n[Service]\nExecStart=/usr/bin/" + Name + " run\nRestart=on-failure\n\n[Install]\nWantedBy=default.target\n");
            byte[] notices = File.ReadAllBytes(Path.Combine(root, "THIRD-PARTY-NOTICES.md")), license = File.ReadAllBytes(Path.Combine(root, "LICENSE"));

            Directory.CreateDirectory(folder);
            var system = new List<Entry>(files)
            {
                Entry.SymbolicLink("usr/bin/" + Name, "../lib/" + Name + "/" + AppFile), Entry.SymbolicLink("usr/bin/" + RgbManagerForMsiLaptops.App.Installer.ShortName, "../lib/" + Name + "/" + AppFile), menu, icon, service, Entry.Text("usr/lib/udev/rules.d/60-" + Name + ".rules", Udev())
            };
            Deb(Path.Combine(folder, RgbManagerForMsiLaptops.App.Updates.DebFile), new List<Entry>(system)
            {
                Entry.Text("usr/share/doc/" + Name + "/copyright", "Format: https://www.debian.org/doc/packaging-manuals/copyright-format/1.0/\nUpstream-Name: " + app
                    + "\nUpstream-Contact: " + developer + "\nSource: " + source
                    + "\nComment: The libraries made by others that are in the app, and their licenses: THIRD-PARTY-NOTICES.md beside this file."
                    + "\n\nFiles: *\nCopyright: " + years + " " + developer + "\nLicense: GPL-3.0-only\n " + app + " is free software: you can redistribute it and/or modify\n it under the terms of"
                    + " the GNU General Public License as published by\n the Free Software Foundation, version 3.\n .\n It is distributed in the hope that it will be useful, but WITHOUT ANY WARRANTY;"
                    + "\n without even the implied warranty of MERCHANTABILITY or FITNESS FOR A\n PARTICULAR PURPOSE. See the GNU General Public License for more details.\n .\n On Debian systems the"
                    + " license is in /usr/share/common-licenses/GPL-3.\n"),
                Entry.File("usr/share/doc/" + Name + "/LICENSE", license, 0b110_100_100),
                Entry.File("usr/share/doc/" + Name + "/THIRD-PARTY-NOTICES.md", notices, 0b110_100_100)
            }, "Package: " + Name + "\nVersion: " + version + "\nArchitecture: amd64\nMaintainer: " + developer + "\nHomepage: " + source + "\nInstalled-Size: {0}"
                + "\nDepends: libc6, libgcc-s1, libstdc++6, libssl3t64 | libssl3 | libssl4, " + Icu + ", libfontconfig1, libx11-6, libice6, libsm6, libxcursor1, libxi6, libxrandr2\nRecommends: libegl1\nSection: utils\nPriority: optional\n"
                + "Description: " + app + "\n " + About.Replace(", triggers and ", ", triggers and\n ") + ".\n");
            Arch(Path.Combine(folder, RgbManagerForMsiLaptops.App.Updates.ArchFile), new List<Entry>(system)
            {
                // the group of the rule, which Debian has by itself; Arch's own hooks read both at the installation, the group first
                Entry.Text("usr/lib/sysusers.d/" + Name + ".conf", "g plugdev -\n"),
                Entry.File("usr/share/licenses/" + Name + "/LICENSE", license, 0b110_100_100),
                Entry.File("usr/share/licenses/" + Name + "/THIRD-PARTY-NOTICES.md", notices, 0b110_100_100)   // (Updates knows the package by this folder)
            }, "pkgname = " + Name + "\npkgbase = " + Name + "\nxdata = pkgtype=pkg\npkgver = " + version + "-1\npkgdesc = " + About + "\nurl = " + source
                + "\nbuilddate = " + When.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture) + "\npackager = " + developer + "\nsize = {0}\narch = x86_64\nlicense = GPL-3.0-only\n"
                + "depend = glibc\ndepend = gcc-libs\ndepend = openssl\ndepend = icu\ndepend = fontconfig\ndepend = libx11\ndepend = libice\ndepend = libsm\ndepend = libxcursor\ndepend = libxi\ndepend = libxrandr\n"
                + "depend = ttf-font\noptdepend = libglvnd: the window drawn by the graphics card\n");

            // the archive: a folder with the app and what install.sh makes the rest from
            string top = Name + "/";
            var own = files.ConvertAll(e => Entry.File(top + "app/" + e.Path.Substring(Lib.Length + 1), e.Body, e.Mode));
            foreach (Entry e in new[] { menu, icon, service }) own.Add(Entry.File(top + Path.GetFileName(e.Path), e.Body, e.Mode));
            own.Add(Entry.File(top + "install.sh", File.ReadAllBytes(Path.Combine(root, "build", "linux", "install.sh")), 0b111_101_101));
            own.Add(Entry.File(top + "LICENSE", license, 0b110_100_100));
            own.Add(Entry.File(top + "THIRD-PARTY-NOTICES.md", notices, 0b110_100_100));
            Write(Path.Combine(folder, RgbManagerForMsiLaptops.App.Updates.ArchiveFile), Tar(own, ""), own.Count);
            return 0;
        }
        catch (Exception ex) { return Fail(ex.Message); }
        finally { try { if (Directory.Exists(work)) Directory.Delete(work, true); } catch (IOException) { } }   // after a failure too
    }

    /// <summary>One time for every file of a package: the same source makes the same file.</summary>
    static readonly DateTimeOffset When = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    static long Size(List<Entry> files) { long size = 0; foreach (Entry e in files) size += e.Body == null ? 0 : e.Body.Length; return size; }

    static void Write(string path, byte[] body, int files)
    {
        File.WriteAllBytes(path, body);
        Console.WriteLine("PACKAGE OK -> " + path + "  (" + body.Length.ToString(CultureInfo.InvariantCulture) + " bytes, " + files + " files)");
    }

    static void Deb(string path, List<Entry> files, string control)
    {
        var about = new List<Entry>
        {
            Entry.Text("control", string.Format(CultureInfo.InvariantCulture, control, (Size(files) + 1023) / 1024)),
            Entry.Script("postinst", "#!/bin/sh\nset -e\n# the controllers to whoever sits at the computer from now on, without a new start\nif [ \"$1\" = configure ] && command -v udevadm >/dev/null 2>&1; then\n"
                + "  udevadm control --reload-rules || true\n  udevadm trigger --subsystem-match=hidraw --action=change || true\n"
                + "  udevadm trigger --subsystem-match=leds --sysname-match='*kbd_backlight' --action=change || true\nfi\n"),
            Entry.Script("postrm", "#!/bin/sh\nset -e\nif [ \"$1\" = remove ] && command -v udevadm >/dev/null 2>&1; then\n  udevadm control --reload-rules || true\nfi\n"),
            Entry.Text("md5sums", Sums(files))
        };
        using (var o = new MemoryStream())
        {
            o.Write(Encoding.ASCII.GetBytes("!<arch>\n"));
            Member(o, "debian-binary", Encoding.ASCII.GetBytes("2.0\n"));
            Member(o, "control.tar.gz", Tar(about, null));
            Member(o, "data.tar.gz", Tar(files, "./"));
            Write(path, o.ToArray(), files.Count);
        }
    }

    static void Arch(string path, List<Entry> files, string info)
    {
        files.Insert(0, Entry.Text(".PKGINFO", string.Format(CultureInfo.InvariantCulture, info, Size(files))));
        // what "pacman -Qkk" compares the installed files with
        var tree = new StringBuilder("#mtree\n/set type=file uid=0 gid=0 mode=644\n");
        string time = " time=" + When.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture) + ".0";
        foreach (string dir in Folders(files)) tree.Append("./").Append(dir).Append(time).Append(" mode=755 type=dir\n");
        foreach (Entry e in files)
        {
            tree.Append("./").Append(e.Path).Append(time);
            if (e.Link != null) tree.Append(" mode=777 type=link link=").Append(e.Link).Append('\n');
            else tree.Append(" mode=").Append(Convert.ToString(e.Mode, 8)).Append(" size=").Append(e.Body.Length.ToString(CultureInfo.InvariantCulture)).Append(" sha256digest=").Append(Convert.ToHexString(SHA256.HashData(e.Body)).ToLowerInvariant()).Append('\n');
        }
        files.Insert(1, Entry.File(".MTREE", Gzip(Encoding.UTF8.GetBytes(tree.ToString())), 0b110_100_100));
        Write(path, Tar(files, ""), files.Count - 2);
    }

    /// <summary>The folders on the way to the files, each once, before what is in it.</summary>
    static List<string> Folders(List<Entry> files)
    {
        var folders = new List<string>();
        foreach (Entry e in files)
            for (int i = e.Path.IndexOf('/'); i > 0; i = e.Path.IndexOf('/', i + 1)) if (!folders.Contains(e.Path.Substring(0, i))) folders.Add(e.Path.Substring(0, i));
        return folders;
    }

    static byte[] Gzip(byte[] body)
    {
        using (var mem = new MemoryStream()) { using (var gz = new GZipStream(mem, CompressionLevel.SmallestSize, true)) gz.Write(body); return mem.ToArray(); }
    }

    static int Fail(string why) { Console.Error.WriteLine("LINUX PACKAGES FAILED: " + why); return 1; }

    /// <summary>The repository: the folder above this tool's that holds rgb-manager-for-msi-laptops.csproj.</summary>
    static string Root()
    {
        for (string d = AppContext.BaseDirectory; d != null; d = Path.GetDirectoryName(d)) if (File.Exists(Path.Combine(d, "rgb-manager-for-msi-laptops.csproj"))) return d;
        string here = Directory.GetCurrentDirectory();
        if (File.Exists(Path.Combine(here, "rgb-manager-for-msi-laptops.csproj"))) return here;
        throw new IOException("the repository is not found above " + AppContext.BaseDirectory);
    }

    static string Constant(string source, string name)
    {
        Match m = Regex.Match(source, @"\b" + name + " = \"([^\"]+)\"");
        if (!m.Success) throw new IOException("Installer." + name + " is not found");
        return m.Groups[1].Value;
    }

    /// <summary>The SDK's dotnet: the one MSBuild names, else the one in DOTNET_ROOT (as build\BuildCommon.ps1 finds it), else the PATH's.</summary>
    static string Dotnet()
    {
        string d = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH");
        if (!string.IsNullOrEmpty(d)) return d;
        string root = Environment.GetEnvironmentVariable("DOTNET_ROOT");
        string there = string.IsNullOrEmpty(root) ? null : Path.Combine(root, OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet");
        return there != null && File.Exists(there) ? there : "dotnet";
    }

    static int Run(string exe, params string[] args)
    {
        var start = new ProcessStartInfo(exe) { UseShellExecute = false };
        foreach (string a in args) start.ArgumentList.Add(a);
        using (Process p = Process.Start(start)) { p.WaitForExit(); return p.ExitCode; }
    }

    /// <summary>The rule "rmfml udev" prints, from the app's own code (the app is built beside this tool).</summary>
    static string Udev()
    {
        Type t = typeof(RgbManagerForMsiLaptops.Engine.PackageStore).Assembly.GetType("RgbManagerForMsiLaptops.App.UdevRules", true);
        return (string)t.GetMethod("Text", BindingFlags.Public | BindingFlags.Static).Invoke(null, null);
    }

    /// <summary>The largest picture of the app's icon (build\make-icon.ps1 writes each size as a PNG).</summary>
    static byte[] LargestPng(string ico)
    {
        byte[] b = File.ReadAllBytes(ico);
        int count = BitConverter.ToUInt16(b, 4), best = -1, bestSize = 0;
        for (int i = 0; i < count; i++)
        {
            int at = 6 + 16 * i, size = b[at] == 0 ? 256 : b[at];
            if (size > bestSize) { bestSize = size; best = at; }
        }
        int length = BitConverter.ToInt32(b, best + 8), offset = BitConverter.ToInt32(b, best + 12);
        var png = new byte[length];
        Array.Copy(b, offset, png, 0, length);
        if (png.Length < 8 || png[1] != (byte)'P' || png[2] != (byte)'N' || png[3] != (byte)'G') throw new IOException("the icon's largest picture is no PNG");
        return png;
    }

    static string Sums(List<Entry> files)
    {
        var s = new StringBuilder();
        foreach (Entry e in files) if (e.Body != null) s.Append(Convert.ToHexString(MD5.HashData(e.Body)).ToLowerInvariant()).Append("  ").Append(e.Path).Append('\n');
        return s.ToString();
    }

    /// <summary>A tar archive, gzipped, with the owner root. before: what stands before every path, and the folders on the way to each file are in it; null: neither.</summary>
    static byte[] Tar(List<Entry> entries, string before)
    {
        using (var mem = new MemoryStream())
        {
            using (var tar = new TarWriter(mem, TarEntryFormat.Gnu, true))
            {
                var made = new HashSet<string>(StringComparer.Ordinal);
                if (before == "./") Add(tar, new GnuTarEntry(TarEntryType.Directory, before), 0b111_101_101);
                foreach (Entry e in entries)
                {
                    if (before != null) foreach (string dir in Folders(new List<Entry> { e })) if (made.Add(dir)) Add(tar, new GnuTarEntry(TarEntryType.Directory, before + dir + "/"), 0b111_101_101);
                    string path = (before ?? "./") + e.Path;
                    GnuTarEntry t;
                    if (e.Link != null) t = new GnuTarEntry(TarEntryType.SymbolicLink, path) { LinkName = e.Link };
                    else t = new GnuTarEntry(TarEntryType.RegularFile, path) { DataStream = new MemoryStream(e.Body) };
                    Add(tar, t, e.Mode);
                }
            }
            return Gzip(mem.ToArray());
        }
    }

    static void Add(TarWriter tar, GnuTarEntry e, int mode)
    {
        e.Mode = (UnixFileMode)mode; e.Uid = 0; e.Gid = 0; e.UserName = "root"; e.GroupName = "root"; e.ModificationTime = When;
        tar.WriteEntry(e);
    }

    /// <summary>A member of the ar archive: its 60-byte header, its body, and a newline that makes its length even.</summary>
    static void Member(Stream o, string name, byte[] body)
    {
        string head = name.PadRight(16) + When.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture).PadRight(12) + "0".PadRight(6) + "0".PadRight(6) + "100644".PadRight(8)
                      + body.Length.ToString(CultureInfo.InvariantCulture).PadRight(10) + "`\n";
        o.Write(Encoding.ASCII.GetBytes(head));
        o.Write(body);
        if (body.Length % 2 == 1) o.WriteByte((byte)'\n');
    }

    sealed class Entry
    {
        public string Path, Link;
        public byte[] Body;
        public int Mode;
        public static Entry File(string path, byte[] body, int mode) { return new Entry { Path = path, Body = body, Mode = mode }; }
        public static Entry Text(string path, string text) { return File(path, Encoding.UTF8.GetBytes(text), 0b110_100_100); }
        public static Entry Script(string path, string text) { return File(path, Encoding.UTF8.GetBytes(text), 0b111_101_101); }
        public static Entry SymbolicLink(string path, string target) { return new Entry { Path = path, Link = target, Mode = 0b111_111_111 }; }
    }
}
