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
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace RgbManagerForMsiLaptops.Core
{
    /// <summary>
    /// Read-only view of the Windows power state of a HID interface's device node and of the two nodes above it, for
    /// the log's screen-off and wake lines and Settings › Developers › Diagnostics (a driver's Diagnostics line: SteelSeriesHub.
    /// PowerStates). "D0 / D0 / D0" = the HID node, its parent and its grandparent - on an interface of a composite USB
    /// device (the path's "mi_xx") the USB function and the USB device; for a USB device of one interface the grandparent
    /// is the hub it hangs on, and a HID node on I2C or Bluetooth has no USB node above it at all. D0 is on; D2 and D3
    /// are low-power states (on USB: selective suspend). Nothing is changed by this class; it is what Device Manager
    /// shows in "Power data". It is here to find out why a device goes dark shortly after a display-off (Modern
    /// Standby entry) - on the reference machine the keyboard, about a second after, while its light bar and logo kept
    /// playing.
    /// The one reader of a device node's power state: NodeState gives it for any node, the
    /// discrete GPU's state (SystemIndicators) reads it here - it had its own copy of the key and the calls.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public static class DevicePower
    {
        [StructLayout(LayoutKind.Sequential)]
        struct DEVPROPKEY
        {
            public Guid fmtid;
            public uint pid;
        }

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        static extern int CM_Get_Device_Interface_PropertyW(string interfacePath, ref DEVPROPKEY key, out uint propType, byte[] buffer, ref uint size, uint flags);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        static extern int CM_Locate_DevNodeW(out uint devInst, string deviceId, uint flags);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        static extern int CM_Get_DevNode_PropertyW(uint devInst, ref DEVPROPKEY key, out uint propType, byte[] buffer, ref uint size, uint flags);

        [DllImport("cfgmgr32.dll")]
        static extern int CM_Get_Parent(out uint parent, uint devInst, uint flags);

        // DEVPKEY_Device_InstanceId and DEVPKEY_Device_PowerData (devpkey.h)
        static readonly Guid InstanceIdGuid = new Guid("78c34fc8-104a-4aca-9ea4-524d52996e57");
        static readonly Guid PowerDataGuid = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0");

        /// <summary>"D0 / D0 / D0" for the HID node, its parent and its grandparent (see the class); fewer parts where the tree ends, "?" for a part that could not be read. Never throws.</summary>
        public static string Describe(string interfacePath)
        {
            if (string.IsNullOrEmpty(interfacePath)) return "?";
            try
            {
                string id = InstanceId(interfacePath);
                if (id == null) return "?";
                uint node;
                if (CM_Locate_DevNodeW(out node, id, 0) != 0) return "?";
                string s = State(node);
                uint parent;
                if (CM_Get_Parent(out parent, node, 0) == 0)
                {
                    s += " / " + State(parent);
                    uint grand;
                    if (CM_Get_Parent(out grand, parent, 0) == 0) s += " / " + State(grand);
                }
                return s;
            }
            catch { return "?"; }
        }

        static string InstanceId(string interfacePath)
        {
            var key = new DEVPROPKEY { fmtid = InstanceIdGuid, pid = 256 };
            var buf = new byte[1024];
            uint size = (uint)buf.Length, type;
            if (CM_Get_Device_Interface_PropertyW(interfacePath, ref key, out type, buf, ref size, 0) != 0 || size < 4) return null;
            string id = System.Text.Encoding.Unicode.GetString(buf, 0, (int)size).TrimEnd('\0');
            return id.Length == 0 ? null : id;
        }

        /// <summary>
        /// The most recent power state of a device node, by its instance id ("PCI\VEN_10DE&amp;…"): 1 = D0 (on) .. 4 = D3
        /// (off), -1 when it cannot be read. Windows' own bookkeeping: nothing is sent to the device, and a sleeping one is
        /// not woken. Never throws.
        /// </summary>
        public static int NodeState(string instanceId)
        {
            if (string.IsNullOrEmpty(instanceId)) return -1;
            try
            {
                uint node;
                return CM_Locate_DevNodeW(out node, instanceId, 0) == 0 ? PowerState(node) : -1;
            }
            catch { return -1; }
        }

        static string State(uint node)
        {
            int st = PowerState(node);
            if (st < 0) return "?";
            return st >= 1 && st <= 4 ? "D" + (st - 1) : "D?";
        }

        // CM_POWER_DATA: ULONG PD_Size; DEVICE_POWER_STATE PD_MostRecentPowerState (1 = D0 ... 4 = D3); ... - that state, -1 unread
        static int PowerState(uint node)
        {
            var key = new DEVPROPKEY { fmtid = PowerDataGuid, pid = 32 };
            var buf = new byte[256];
            uint size = (uint)buf.Length, type;
            if (CM_Get_DevNode_PropertyW(node, ref key, out type, buf, ref size, 0) != 0 || size < 8) return -1;
            return BitConverter.ToInt32(buf, 4);
        }
    }
}
