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

namespace RgbManagerForMsiLaptops.Core
{
    /// <summary>
    /// One HID interface selected by a case-insensitive substring of its device path (e.g. the reference machine's
    /// keyboard controller: "vid_1038&amp;pid_1122&amp;mi_00") and by its report lengths: a path is taken only when the
    /// feature and output report lengths the system gives for it are the ones the link was made for (LengthsFit).
    /// Several substrings, with | between them, stand for one controller sold under several product ids. Opens the
    /// device with shared read/write access so it works while another program holds the same interface (a vendor's
    /// lighting software - on the reference machine MSI's LEDKeeper, and SteelSeries GG where it is installed), and sends
    /// feature / output reports of the lengths the device was opened for.
    ///
    /// Threading: every public member is safe to call from any thread; an internal lock serialises
    /// Connect / Close / SetFeature / GetFeature / SetOutputReport / Listen. Callers that need a whole packet sequence to
    /// stay atomic (a driver's writer) hold their own lock around the calls. A writer that wants
    /// a recorder in its place in a self-test holds it as an IHidLink (the SteelSeries hub does).
    /// </summary>
    public class HidDevice : IHidLink, IDisposable
    {
        // ------------------------------------------------------------------ state

        readonly object _lock = new object();
        readonly string _pathMatch;      // matched against the device paths without regard to case
        readonly string[] _names;        // its parts: a path with any of them in it is this link's (a device path has no |)
        readonly int _featureLength;     // the report lengths of the interface, report id included
        readonly int _outputLength;
        HidHandle _handle;               // guarded by _lock, null = not connected
        string _path;                    // guarded by _lock
        IDisposable _input;              // guarded by _lock: the reading of Listen
        volatile int _lastError;         // the operating system's code, 0 = none

        /// <param name="pathMatch">Case-insensitive substring of the HID device path, e.g. "vid_1038&amp;pid_1122&amp;mi_00"; or several, with | between them.</param>
        /// <param name="featureLength">
        /// The feature report length the interface takes, report id included (e.g. 525 on the reference machine's
        /// controllers).
        /// </param>
        /// <param name="outputLength">The output report length, report id included (e.g. 65 there).</param>
        public HidDevice(string pathMatch, int featureLength, int outputLength)
        {
            if (pathMatch == null) throw new ArgumentNullException("pathMatch");
            _pathMatch = pathMatch;
            _names = pathMatch.Split('|');
            _featureLength = featureLength;
            _outputLength = outputLength;
        }

        public string PathMatch { get { return _pathMatch; } }

        /// <summary>Device path of the open handle, or null when not connected.</summary>
        public string Path { get { lock (_lock) { return _path; } } }

        public bool Connected { get { lock (_lock) { return _handle != null; } } }

        /// <summary>
        /// The system's text for the error code of the last failed call, with the code after it - "Parametre hatalı (87)" on a
        /// Turkish Windows, "Invalid argument (22)" on Linux. The code keeps the drivers' English log lines readable in any
        /// language. "no error" before the first failure.
        /// </summary>
        public string LastErrorText
        {
            get
            {
                int e = _lastError;
                if (e == 0) return "no error";
                try { return HidPort.Current.TextOf(e) + " (" + e + ")"; }
                catch { return "error " + e; }
            }
        }

        // ------------------------------------------------------------------ enumeration

        /// <summary>All present HID interface paths. Never throws; empty list on failure.</summary>
        public static List<string> EnumeratePaths() { return HidPort.Current.Paths(); }

        /// <summary>The power states of an interface's device and of what it hangs on, for a driver's diagnostics ("D0 / D0 / D0" on Windows, "active / active" on Linux; "?" when unread). Nothing is sent.</summary>
        public static string PowerStates(string path) { return HidPort.Current.PowerStates(path); }

        /// <summary>The path names this link's interface: it contains the path match (case-insensitive).</summary>
        bool Named(string path)
        {
            if (path == null) return false;
            foreach (string name in _names)
                if (path.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0) return true;   // no lower-case copy per path: a scan looks at every HID interface of the machine
            return false;
        }

        /// <summary>
        /// The interface of an open handle has the report lengths this link sends: the feature and
        /// the output report length the system gives for it are the link's (a length of 0 the link was made with is not
        /// checked: the template driver sends output reports alone). One whose lengths it does not give is taken by its
        /// path alone, as every path was until then - a report of a wrong length then fails with the system's "invalid
        /// parameter", which the driver's log line names. Until then a path was taken by its ids alone: the first collection of an
        /// interface was opened, and on a controller whose first collection has other reports every write would have
        /// failed for good, while recognition had matched the controller by these very lengths (DriverMatch.Matches).
        /// </summary>
        bool LengthsFit(HidHandle h)
        {
            int output, feature;
            if (!h.Lengths(out output, out feature)) return true;
            return Fits(output, feature);
        }

        /// <summary>Report lengths the system gives for an interface are the link's (a length of 0 the link was made with is not checked).</summary>
        bool Fits(int output, int feature)
        {
            return (_featureLength <= 0 || feature == _featureLength) && (_outputLength <= 0 || output == _outputLength);
        }

        /// <summary>
        /// The path among these this link opens, or null: the first that contains the path match and has the link's
        /// report lengths (LengthsFit). Read only - each such path is opened without access rights for its lengths, and
        /// closed again; nothing is sent. What a driver takes for the controller's presence, and the path it compares an
        /// open handle's with after a rescan. It was FindPath, the first path with the match in
        /// it, whatever its reports - which Connect, taking another collection, would not have opened.
        /// </summary>
        public string Find(IList<string> paths) { return Choose(paths, LookAt); }

        /// <summary>
        /// Find's choice, given how a path's report lengths are found (lengthsOf: { output,
        /// feature }, or null when the path cannot be looked at or the system gives none - it is taken by its name then, as
        /// every path was before that change): the first path that carries the match and whose lengths fit (Fits). Apart from
        /// the look at the device (LookAt) for the loop self-test, which tries it on made-up paths and lengths - an
        /// interface of two collections, the first with other reports - where no device is opened.
        /// </summary>
        string Choose(IList<string> paths, Func<string, int[]> lengthsOf)
        {
            if (paths == null) return null;
            for (int i = 0; i < paths.Count; i++)
            {
                string p = paths[i];
                if (!Named(p)) continue;
                int[] lengths = lengthsOf(p);
                if (lengths == null || Fits(lengths[0], lengths[1])) return p;
            }
            return null;
        }

        /// <summary>A path's report lengths, { output, feature }, looked up without rights on it (nothing is sent) - null when the system gives none.</summary>
        static int[] LookAt(string path)
        {
            try
            {
                HidInfo h = HidPort.Current.Look(path);
                return h.CapsKnown ? new[] { h.OutputLength, h.FeatureLength } : null;
            }
            catch { return null; }
        }

        // ------------------------------------------------------------------ connection

        /// <summary>
        /// Opens the first of these paths that is this link's interface (its path match and its report lengths) with
        /// shared read/write access; null = the machine's HID interfaces now (an enumeration on this thread - a driver that
        /// opens several interfaces passes one SetupDi pass for all of them). Returns true when a handle is open afterwards
        /// (an already open handle is kept). Connect() without the list went: every caller passes
        /// one, or null for the same enumeration.
        /// </summary>
        public bool Connect(IList<string> knownPaths)
        {
            lock (_lock)
            {
                if (_handle != null) return true;
                return ConnectLocked(knownPaths ?? EnumeratePaths());
            }
        }

        /// <summary>
        /// Opens the first matching path whose report lengths fit (LengthsFit). A failure leaves the error of THIS attempt
        /// in LastErrorText: the open's own error, or "not connected" when no path matched - nor when the paths that
        /// matched have reports of other lengths: another collection is not the interface. An attempt
        /// that found no path kept the error of an earlier call - a wrong report length's "invalid parameter" read as the
        /// reason the device was missing.
        /// </summary>
        bool ConnectLocked(IList<string> paths)
        {
            CloseLocked();
            HidPort port = HidPort.Current;
            int error = port.NotConnected;   // no path of the list is the interface's
            if (paths != null)
                for (int i = 0; i < paths.Count; i++)
                {
                    string p = paths[i];
                    if (!Named(p)) continue;
                    HidHandle h = null;
                    try
                    {
                        int why;
                        h = port.Open(p, out why);
                        if (h != null)
                        {
                            // another collection under the same ids, with reports of other
                            // lengths, is passed over like a path without the match (the error stays the one it was)
                            if (LengthsFit(h))
                            {
                                _handle = h;
                                _path = p;
                                _lastError = 0;
                                return true;
                            }
                        }
                        else error = why;
                    }
                    catch
                    {
                        error = port.NotReady;
                    }
                    if (h != null) { try { h.Close(); } catch { } }
                }
            _lastError = error != 0 ? error : port.NotReady;   // an open that failed without a code of its own
            return false;
        }

        public void Close()
        {
            lock (_lock) { CloseLocked(); StopListeningLocked(); }
        }

        void CloseLocked()
        {
            if (_handle != null)
            {
                try { _handle.Close(); } catch { }
                _handle = null;
            }
            _path = null;
        }

        // ------------------------------------------------------------------ reports

        /// <summary>A feature report. report.Length must be the feature length the device was opened for. On failure: close, reconnect once, retry once.</summary>
        public bool SetFeature(byte[] report)
        {
            if (report == null || report.Length != _featureLength) { _lastError = HidPort.Current.BadLength; return false; }
            return Send(report, true);
        }

        /// <summary>An output report over the control pipe. report.Length must be the output length the device was opened for. Same retry policy as SetFeature.</summary>
        public bool SetOutputReport(byte[] report)
        {
            if (report == null || report.Length != _outputLength) { _lastError = HidPort.Current.BadLength; return false; }
            return Send(report, false);
        }

        /// <summary>
        /// The controller's feature report of the id in report[0], read into report (as long as
        /// the feature length the device was opened for). For a protocol that wants its answer read after every command.
        /// One try: a read that failed changes nothing on the controller, and the next write reconnects if it must.
        /// </summary>
        public bool GetFeature(byte[] report)
        {
            if (report == null || report.Length != _featureLength) { _lastError = HidPort.Current.BadLength; return false; }
            lock (_lock)
            {
                if (_handle == null) { _lastError = HidPort.Current.NotConnected; return false; }
                try
                {
                    int e = _handle.GetFeature(report);
                    if (e == 0) return true;
                    _lastError = e;
                }
                catch { _lastError = HidPort.Current.NotConnected; }
                return false;
            }
        }

        /// <summary>
        /// One report. A failure leaves the error of the write that failed in LastErrorText - the retry's when the
        /// reconnect worked, else the first write's (what the reconnect found is not why the write failed) - and "not
        /// connected" for a call without an open handle. That one kept the error of an earlier call,
        /// and a reconnect whose open failed put the open's error in place of the write's.
        /// </summary>
        bool Send(byte[] report, bool feature)
        {
            lock (_lock)
            {
                if (_handle == null) { _lastError = HidPort.Current.NotConnected; return false; }
                if (Write(report, feature)) return true;
                int firstError = _lastError;
                // failure: close, reconnect once, retry once
                CloseLocked();
                if (ConnectLocked(EnumeratePaths()))
                {
                    if (Write(report, feature)) return true;
                }
                else _lastError = firstError;   // never 0: Write keeps a code for every failure
                CloseLocked();
                return false;
            }
        }

        bool Write(byte[] report, bool feature)
        {
            try
            {
                int e = feature ? _handle.SetFeature(report) : _handle.SetOutput(report);
                if (e != 0) _lastError = e;
                return e == 0;
            }
            catch
            {
                _lastError = HidPort.Current.NotConnected;
                return false;
            }
        }

        public bool Listen(int length, Action<byte[]> report, Action ended)
        {
            if (report == null || ended == null || length <= 0) { _lastError = HidPort.Current.BadLength; return false; }
            lock (_lock)
            {
                StopListeningLocked();
                if (_handle == null) { _lastError = HidPort.Current.NotConnected; return false; }
                int error;
                _input = HidPort.Current.Listen(_path, length, report, ended, out error);
                if (_input != null) return true;
                _lastError = error != 0 ? error : HidPort.Current.NotReady;
                return false;
            }
        }

        public void StopListening()
        {
            lock (_lock) { StopListeningLocked(); }
        }

        void StopListeningLocked()
        {
            if (_input != null) _input.Dispose();
            _input = null;
        }

        public void Dispose()
        {
            Close();
        }
    }
}
