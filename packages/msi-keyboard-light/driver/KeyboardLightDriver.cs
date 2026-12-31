// RGB Manager for MSI Laptops - lighting for the keyboards, light bars and lid logos of MSI laptops
// Copyright (C) 2026 Hüseyin Yamakoğlu <huseyin@yamakoglu.com>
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
using RgbManagerForMsiLaptops.Core;
using RgbManagerForMsiLaptops.Engine;
using RgbManagerForMsiLaptops.Packages.MsiAcpi;

namespace RgbManagerForMsiLaptops.Packages.MsiKeyboardLight
{
    /// <summary>Where the keyboard's light is: its level, 0 (off) to KeyboardLightDevice.Levels. One thread at a time.</summary>
    public interface ILightLevelPort
    {
        /// <summary>The level now, -1 when it cannot be read.</summary>
        int Read();
        bool Write(int level);
        /// <summary>Why the last call failed ("" while everything works), in English.</summary>
        string Problem { get; }
        /// <summary>It failed because the app has not the rights for it.</summary>
        bool NeedsRights { get; }
    }

    /// <summary>
    /// The light of an MSI keyboard that has one color of its own (package msi-keyboard-light): the laptop's embedded controller
    /// drives it, no USB device does, and only its brightness can be set, in three steps. The driver finds it itself
    /// (IControllerFinder): on Windows by the laptop's board, on Linux by the light the kernel's msi-ec driver shows.
    /// </summary>
    public sealed class KeyboardLightDriver : ILightingDriver, IControllerFinder
    {
        public string Id { get { return "msi-keyboard-light"; } }
        public bool Matches(HidInfo hid) { return false; }

        public ILightingDevice Open(FoundController controller, DriverHost host)
        {
            bool found = controller != null && controller.Hid != null && !string.IsNullOrEmpty(controller.Hid.Path);
            ILightLevelPort port = host != null && host.NoHardware ? null : OperatingSystem.IsWindows() ? new EcPort() : new KernelPort(KernelPort.Folder);
            return new KeyboardLightDevice(port, found, host != null ? host.Log : null);
        }

        public IList<HidInfo> FindControllers(DriverHost host)
        {
            var list = new List<HidInfo>();
            if (host == null || host.NoHardware) return list;
            string where = OperatingSystem.IsWindows() ? (EcPort.Knows(MachineIdentity.Read().Board) ? "embedded controller" : null)
                         : KernelPort.IsThere(KernelPort.Folder) ? KernelPort.Folder : null;
            if (where != null) list.Add(new HidInfo { Path = where, Vid = 0, Pid = 0, Interface = 0 });
            return list;
        }
    }

    /// <summary>
    /// Windows: the embedded controller's byte, through MSI's own channel (MsiWmi). Only on the laptops that have it at the address
    /// MsiWmi writes (Families), and only with the channel's version 2 or later: both are looked at once, before the first read. Before the rights are there nothing can be asked.
    /// </summary>
    public sealed class EcPort : ILightLevelPort
    {
        /// <summary>The firmware's first signs, which are the board's ("MS-1582" runs "1582EMS1.107"); longer where only some firmware of a board has the byte there.</summary>
        static readonly string[] Families = (
            "14D2 14D3 1552 159K 15H1 15H4 15H5 14C4 14C6 1581 1582 1583 1584 1585 158NIMS1.1 158NIMS1.3 158P 1591 1592 1594 1596 15B1 15H2 15K1 16S6 16S8 16V6 " +
            "17L1 17L2 17L3 17L4 17LN 17M1EMS2 13P3 13P5 13Q2 13Q3 14F1 14J1 14L1 14N1 14Q2 14QK 14T2 15A1 15A3 15QK 14N2 14P1 16R6 16R7 16R8 16RK").Split(' ');
        const int BoardSigns = 4, LeastVersion = 2;

        // what the laptop says of itself; the self-test puts another one's answers here
        static Func<string> _firmware = MsiWmi.EcInfo;
        static Func<int> _version = MsiWmi.MajorVersion;

        bool _known;
        string _other = "";   // why this laptop is none of them

        /// <summary>A board ("MS-1582") some firmware of which has the light's byte.</summary>
        public static bool Knows(string board)
        {
            const string msi = "MS-";
            string b = (board ?? "").Trim();
            return b.StartsWith(msi, StringComparison.OrdinalIgnoreCase) && b.Length == msi.Length + BoardSigns
                && Array.Exists(Families, f => string.CompareOrdinal(f, 0, b.Substring(msi.Length).ToUpperInvariant(), 0, BoardSigns) == 0);
        }

        /// <summary>This firmware has it: "" - else why not.</summary>
        static string Refusal(string firmware)
        {
            return Array.Exists(Families, f => firmware.StartsWith(f, StringComparison.Ordinal)) ? "" : "the firmware " + firmware + " is not known to have the light's level";
        }

        /// <summary>This version of the channel can set the light (0: the channel does not say): "" - else why not.</summary>
        static string Refusal(int version)
        {
            return version < LeastVersion ? "MSI's channel is version " + version.ToString(CultureInfo.InvariantCulture) + ", the light needs " + LeastVersion.ToString(CultureInfo.InvariantCulture) : "";
        }

        /// <summary>The laptop was asked what it is, and it is one of them. A channel that does not answer yet is asked again.</summary>
        bool Known()
        {
            if (_known || _other.Length > 0) return _known;
            string firmware = _firmware();
            if (firmware == null) return false;
            _other = Refusal(firmware);
            if (_other.Length > 0) return false;
            int version = _version();   // asked of a laptop that may have the light alone
            if (version < 0) return false;
            _other = Refusal(version);
            return _known = _other.Length == 0;
        }

        public int Read() { return Known() ? MsiWmi.KeyboardLight() : -1; }
        public bool Write(int level) { return Known() && MsiWmi.SetKeyboardLight(level); }
        public string Problem { get { return _other.Length > 0 ? _other : MsiWmi.LastError; } }
        public bool NeedsRights { get { return _other.Length == 0 && MsiWmi.NeedsRights; } }
    }

    /// <summary>Linux: the light as the kernel's msi-ec driver shows it, a folder with the files "brightness" and "max_brightness".</summary>
    public sealed class KernelPort : ILightLevelPort
    {
        /// <summary>The package names it too ("kernelLights"): the udev rule opens it to the users.</summary>
        public const string Folder = "/sys/class/leds/msiacpi::kbd_backlight";
        const string Level = "brightness", Most = "max_brightness";

        readonly string _folder;
        public KernelPort(string folder) { _folder = folder; }

        public static bool IsThere(string folder) { return Number(Path.Combine(folder, Most)) == KeyboardLightDevice.Levels; }

        static int Number(string file)
        {
            int n;
            return int.TryParse(File.Exists(file) ? File.ReadAllText(file).Trim() : "", NumberStyles.None, CultureInfo.InvariantCulture, out n) ? n : -1;
        }

        public int Read()
        {
            try
            {
                int n = Number(Path.Combine(_folder, Level));
                Problem = n < 0 ? "the kernel shows no keyboard light" : "";
                return Math.Min(n, KeyboardLightDevice.Levels);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { Problem = ex.Message; return -1; }
        }

        public bool Write(int level)
        {
            try { File.WriteAllText(Path.Combine(_folder, Level), level.ToString(CultureInfo.InvariantCulture)); Problem = ""; return true; }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { Problem = ex.Message; return false; }
        }

        public string Problem { get; private set; } = "";
        public bool NeedsRights { get { return false; } }   // (the udev rule gives them; there is no other way of starting the app)
    }
}
