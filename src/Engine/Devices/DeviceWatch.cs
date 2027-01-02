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
using System.Threading;

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>
    /// Watches the machine's lighting devices for what the app shows and acts on - a device that shows up (a controller
    /// can enumerate seconds after the start), goes missing, fails or comes back - through the contract's own members,
    /// IsPresent and Status, looked at every quarter second on a pool thread (both are cheap reads of what the driver
    /// knows: the render loop reads IsPresent every frame). No driver has to raise anything: a new driver's device is watched as it is. At first the
    /// app listened to an event of one driver family's own (the SteelSeries hub's), and the device of any other driver
    /// was not watched at all.
    /// Changed is raised on the watching thread, outside the state lock, once for every change of a device; a look
    /// that finds the previous one still raising is skipped (the next one comes a quarter second later).
    /// </summary>
    public sealed class DeviceWatch : IDisposable
    {
        const int PeriodMs = 250;

        readonly ILightingDevice[] _devices;
        readonly bool[] _present;
        readonly DeviceStatus[] _status;
        readonly bool[] _barred;   // it wants more rights than the app has (INeedsRights): known a moment after the start, while the status stays "missing"
        readonly object _state = new object();   // _present, _status, _timer, _disposed
        readonly object _look = new object();    // one look (and its events) at a time
        Timer _timer;
        bool _disposed;

        /// <summary>A device's presence or status changed: the device, then its presence and its status before the change.</summary>
        public event Action<ILightingDevice, bool, DeviceStatus> Changed;

        /// <summary>The devices to watch, each once (two zones of one device: one device); their state now is the starting point.</summary>
        public DeviceWatch(IEnumerable<ILightingDevice> devices)
        {
            var list = new List<ILightingDevice>();
            if (devices != null) foreach (ILightingDevice d in devices) if (d != null && !list.Contains(d)) list.Add(d);
            _devices = list.ToArray();
            _present = new bool[_devices.Length];
            _status = new DeviceStatus[_devices.Length];
            _barred = new bool[_devices.Length];
            for (int i = 0; i < _devices.Length; i++) { _present[i] = PresentOf(_devices[i]); _status[i] = StatusOf(_devices[i]); _barred[i] = Barred(_devices[i]); }
        }

        /// <summary>Starts the quarter-second looks (once).</summary>
        public void Start()
        {
            lock (_state)
            {
                if (_disposed || _timer != null) return;
                _timer = new Timer(delegate { Look(false); }, null, PeriodMs, PeriodMs);
            }
        }

        /// <summary>Looks at every device now - after a rescan, say - and raises Changed for what changed. Any thread; waits for a look in progress.</summary>
        public void Poll() { Look(true); }

        void Look(bool wait)
        {
            if (wait) Monitor.Enter(_look);
            else if (!Monitor.TryEnter(_look)) return;
            try
            {
                var changed = new List<int>();
                var wasPresent = new List<bool>();
                var wasStatus = new List<DeviceStatus>();
                lock (_state)
                {
                    if (_disposed) return;
                    for (int i = 0; i < _devices.Length; i++)
                    {
                        bool p = PresentOf(_devices[i]);
                        DeviceStatus s = StatusOf(_devices[i]);
                        bool b = Barred(_devices[i]);
                        if (p == _present[i] && s == _status[i] && b == _barred[i]) continue;
                        changed.Add(i); wasPresent.Add(_present[i]); wasStatus.Add(_status[i]);
                        _present[i] = p; _status[i] = s; _barred[i] = b;
                    }
                }
                Action<ILightingDevice, bool, DeviceStatus> h = Changed;
                if (h == null) return;
                for (int k = 0; k < changed.Count; k++)
                {
                    try { h(_devices[changed[k]], wasPresent[k], wasStatus[k]); } catch { }
                }
            }
            finally { Monitor.Exit(_look); }
        }

        // the contract says the members never throw; a driver that breaks it is read as the app's guards read it
        // (RgbAppContext.PresentOf / StatusOf: present - as the render loop reads IsPresent too - and in Error)
        static bool PresentOf(ILightingDevice d) { try { return d.IsPresent; } catch { return true; } }
        static DeviceStatus StatusOf(ILightingDevice d) { try { return d.Status; } catch { return DeviceStatus.Error; } }
        static bool Barred(ILightingDevice d) { try { return (d as INeedsRights)?.RightsReason.Length > 0; } catch { return false; } }

        public void Dispose()
        {
            lock (_state)
            {
                _disposed = true;
                if (_timer != null) { _timer.Dispose(); _timer = null; }
            }
        }
    }
}
