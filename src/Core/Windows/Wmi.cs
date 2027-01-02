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
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Threading;

namespace RgbManagerForMsiLaptops.Core
{
    /// <summary>A WMI call that failed: what was asked, WMI's own words in Windows' display language, and its code.</summary>
    public sealed class WmiException : Exception
    {
        const int AccessDeniedWbem = unchecked((int)0x80041003), AccessDeniedWin32 = unchecked((int)0x80070005);
        public WmiException(string what, int code) : base(what + ": " + Text(code)) { HResult = code; }

        /// <summary>true when Windows refused it: administrator rights are needed.</summary>
        public bool IsAccessDenied { get { return HResult == AccessDeniedWbem || HResult == AccessDeniedWin32; } }

        static string Text(int code)
        {
            string t = null, number = "0x" + code.ToString("X8", CultureInfo.InvariantCulture);
            try
            {
                var texts = (IWbemStatusCodeText)new WbemStatusCodeText();
                try { if (texts.GetErrorCodeText(code, 0, 0, out t) < 0) t = null; }
                finally { Marshal.ReleaseComObject(texts); }
            }
            catch { }
            return string.IsNullOrWhiteSpace(t) ? "error " + number : t.Trim() + " (" + number + ")";
        }
    }

    /// <summary>
    /// Windows Management Instrumentation as far as the app uses it: a query, a method call, and the
    /// events of a notification query. Straight on WMI's own COM interfaces, where the app had .NET Framework's
    /// System.Management - modern .NET has that only as a package of its own, which in turn looks for a library of the
    /// .NET Framework. Every call is semi-synchronous: WMI never calls into the app from its own threads, and an event is
    /// waited for by a thread of ours that a Dispose ends (WmiWatch). Any thread.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public sealed class Wmi : IDisposable
    {
        readonly string _scope;
        internal IWbemServices Services { get; private set; }

        /// <summary>Connects to a namespace of this computer ("root\WMI"); throws WmiException.</summary>
        public Wmi(string scope)
        {
            _scope = scope;
            var locator = (IWbemLocator)new WbemLocator();
            try
            {
                IWbemServices services;
                Check(locator.ConnectServer(@"\\.\" + scope, null, null, null, 0, null, IntPtr.Zero, out services), scope);
                Services = services;
                Bless(services, typeof(IWbemServices));
            }
            finally { Marshal.ReleaseComObject(locator); }
        }

        /// <summary>The objects of a WQL query. The caller disposes them.</summary>
        public List<WmiObject> Query(string wql)
        {
            var result = new List<WmiObject>();
            IEnumWbemClassObject e;
            Check(Services.ExecQuery("WQL", wql, FlagReturnImmediately | FlagForwardOnly, IntPtr.Zero, out e), wql);
            try
            {
                Bless(e, typeof(IEnumWbemClassObject));
                while (true)
                {
                    IWbemClassObject o; uint got;
                    int hr = e.Next(Infinite, 1, out o, out got);
                    if (hr < 0) { foreach (WmiObject r in result) r.Dispose(); Check(hr, wql); }
                    if (got == 0 || o == null) return result;
                    result.Add(new WmiObject(o));
                }
            }
            finally { Marshal.ReleaseComObject(e); }
        }

        /// <summary>A new object of a class ("Package_32"), to fill and hand to a method. The caller disposes it.</summary>
        public WmiObject NewObject(string className)
        {
            IWbemClassObject cls = Class(className), made;
            try { Check(cls.SpawnInstance(0, out made), className); return new WmiObject(made); }
            finally { Marshal.ReleaseComObject(cls); }
        }

        /// <summary>
        /// The input a method of a class takes, to be filled, or null when it takes none. The caller disposes it.
        /// </summary>
        public WmiObject InputOf(string className, string method)
        {
            IWbemClassObject cls = Class(className), input = null, output = null, made;
            try
            {
                Check(cls.GetMethod(method, 0, out input, out output), className + "." + method);
                if (input == null) return null;
                Check(input.SpawnInstance(0, out made), className + "." + method);
                return new WmiObject(made);
            }
            finally
            {
                if (input != null) Marshal.ReleaseComObject(input);
                if (output != null) Marshal.ReleaseComObject(output);
                Marshal.ReleaseComObject(cls);
            }
        }

        /// <summary>Calls a method of the object at a path (WmiObject.Path; a class's name for a static one) and returns what it gave, or null. The caller disposes it.</summary>
        public WmiObject Call(string path, string method, WmiObject input)
        {
            IWbemClassObject output;
            Check(Services.ExecMethod(path, method, 0, IntPtr.Zero, input != null ? input.Com : null, out output, IntPtr.Zero), method);
            return output != null ? new WmiObject(output) : null;
        }

        IWbemClassObject Class(string name)
        {
            IWbemClassObject cls;
            Check(Services.GetObject(name, 0, IntPtr.Zero, out cls, IntPtr.Zero), _scope + ":" + name);
            return cls;
        }

        public void Dispose()
        {
            IWbemServices s = Services;
            Services = null;
            if (s != null) Marshal.ReleaseComObject(s);
        }

        // ------------------------------------------------------------------ COM

        internal const int FlagReturnImmediately = 0x10, FlagForwardOnly = 0x20;
        const int Infinite = -1;

        internal static void Check(int hr, string what) { if (hr < 0) throw new WmiException(what, hr); }

        [DllImport("ole32.dll")]
        static extern int CoSetProxyBlanket(IntPtr proxy, uint authentication, uint authorization, IntPtr server, uint level, uint impersonation, IntPtr identity, uint capabilities);

        /// <summary>WMI acts for the caller: it refuses a proxy that does not let it take the caller's identity (the process' default does not).</summary>
        internal static void Bless(object o, Type face)
        {
            IntPtr p = Marshal.GetComInterfaceForObject(o, face);
            try
            {
                const uint DefaultAuthentication = 0xFFFFFFFF, DefaultAuthorization = 0xFFFFFFFF, PacketPrivacy = 6, Impersonate = 3;
                int hr = CoSetProxyBlanket(p, DefaultAuthentication, DefaultAuthorization, IntPtr.Zero, PacketPrivacy, Impersonate, IntPtr.Zero, 0);
                if (hr < 0 && hr != unchecked((int)0x80004002)) throw new WmiException("CoSetProxyBlanket", hr);   // (no such interface: an object of this process, no proxy)
            }
            finally { Marshal.Release(p); }
        }
    }

    /// <summary>
    /// The events of a notification query ("SELECT * FROM WmiMonitorBrightnessEvent"), from Start to Dispose. arrived gets
    /// every event, which is disposed after the call; stopped is told, with this watch and WMI's reason, when WMI ends the
    /// notification (a restart of its service) - not when Dispose does, and not when Start is refused. Both come on a
    /// thread of the watch's own, stopped as the last thing of all.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public sealed class WmiWatch : IDisposable
    {
        const int WaitMs = 250;   // how soon a Dispose is noticed: the thread sits in WMI's Next meanwhile
        /// <summary>
        /// How long Start waits for WMI's answer to the query: a refusal comes as the first event would (within 25 ms on
        /// the reference machine), and a watch that began is known by its silence. A refusal later than that
        /// counts as a notification that stopped.
        /// </summary>
        const int AnswerMs = 60;

        readonly string _scope, _wql;
        readonly Action<WmiObject> _arrived;
        readonly Action<WmiWatch, string> _stopped;
        readonly ManualResetEventSlim _begun = new ManualResetEventSlim();
        Wmi _wmi;
        IEnumWbemClassObject _events;
        WmiException _refused;
        volatile bool _over;

        public WmiWatch(string scope, string wql, Action<WmiObject> arrived, Action<WmiWatch, string> stopped)
        {
            _scope = scope; _wql = wql; _arrived = arrived; _stopped = stopped;
        }

        /// <summary>Begins to listen (once); throws WmiException where Windows refuses the query or has no WMI.</summary>
        public void Start()
        {
            var t = new Thread(Run);   // (in the multithreaded apartment, as every thread of .NET's is by itself: WMI's objects are used there alone)
            t.IsBackground = true; t.Name = "Wmi events";
            t.Start();
            _begun.Wait();
            if (_refused != null) throw _refused;
        }

        void Run()
        {
            int hr = 0;
            IWbemClassObject o = null;
            try
            {
                _wmi = new Wmi(_scope);
                Wmi.Check(_wmi.Services.ExecNotificationQuery("WQL", _wql, Wmi.FlagReturnImmediately | Wmi.FlagForwardOnly, IntPtr.Zero, out _events), _wql);
                Wmi.Bless(_events, typeof(IEnumWbemClassObject));
                // the query is sent off, not answered yet: a refusal (no administrator rights) comes with a Next
                uint got;
                Wmi.Check(_events.Next(AnswerMs, 1, out o, out got), _wql);
                if (got == 0) o = null;
            }
            catch (Exception ex)
            {
                _refused = ex as WmiException ?? new WmiException(_wql, ex.HResult);
                Release();
                _begun.Set();
                return;
            }
            _begun.Set();
            try
            {
                while (!_over)
                {
                    if (o != null) { using (var e = new WmiObject(o)) { try { _arrived(e); } catch { } } o = null; }   // (a listener's failure is its own: the watch goes on)
                    uint got;
                    hr = _events.Next(WaitMs, 1, out o, out got);
                    if (hr < 0) break;
                    if (got == 0) o = null;
                }
            }
            catch (Exception ex) { hr = ex.HResult < 0 ? ex.HResult : -1; }
            // an event that came with the Next the Dispose ended is let go of as well
            if (o != null) try { Marshal.ReleaseComObject(o); } catch { }
            Release();
            if (!_over && _stopped != null) { try { _stopped(this, new WmiException(_wql, hr).Message); } catch { } }
        }

        void Release()
        {
            try { if (_events != null) Marshal.ReleaseComObject(_events); } catch { }
            try { if (_wmi != null) _wmi.Dispose(); } catch { }
        }

        /// <summary>The watch ends within a quarter of a second, on its own thread: never waited for, so it may be called from anywhere - its own events included.</summary>
        public void Dispose() { _over = true; }
    }

    /// <summary>An object WMI gave or takes: its properties by name.</summary>
    [SupportedOSPlatform("windows")]
    public sealed class WmiObject : IDisposable
    {
        internal readonly IWbemClassObject Com;
        internal WmiObject(IWbemClassObject o) { Com = o; }

        /// <summary>Where the object is: what Wmi.Call takes.</summary>
        public string Path { get { return this["__RELPATH"] as string; } }

        /// <summary>true when the object has a property of that name.</summary>
        public bool Has(string name)
        {
            object v; int type, flavor;
            return Com.Get(name, 0, out v, out type, out flavor) >= 0;
        }

        /// <summary>
        /// A property: a number, a text, true / false, an array of them, null - or a WmiObject of its own for an object
        /// inside this one, which the caller disposes. Set: the same, as the property's type in WMI takes it.
        /// </summary>
        public object this[string name]
        {
            get
            {
                object v; int type, flavor;
                Wmi.Check(Com.Get(name, 0, out v, out type, out flavor), name);
                if (v == null || v is DBNull) return null;
                var inner = v as IWbemClassObject;
                return inner != null ? new WmiObject(inner) : v;
            }
            set
            {
                var inner = value as WmiObject;
                object v = inner != null ? inner.Com : value;
                Wmi.Check(Com.Put(name, 0, ref v, 0), name);
            }
        }

        public void Dispose() { try { Marshal.ReleaseComObject(Com); } catch { } }
    }

    // ---- WMI's interfaces (wbemcli.h), the methods in their order; the ones the app never calls are placeholders ----

    [ComImport, Guid("4590F811-1D3A-11D0-891F-00AA004B2E24")]
    class WbemLocator { }

    [ComImport, Guid("EB87E1BD-3233-11D2-AEC9-00C04FB68820")]
    class WbemStatusCodeText { }

    [ComImport, Guid("EB87E1BC-3233-11D2-AEC9-00C04FB68820"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IWbemStatusCodeText
    {
        [PreserveSig] int GetErrorCodeText(int code, int language, int flags, [MarshalAs(UnmanagedType.BStr)] out string text);
    }

    [ComImport, Guid("DC12A687-737F-11CF-884D-00AA004B2E24"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IWbemLocator
    {
        [PreserveSig] int ConnectServer([MarshalAs(UnmanagedType.BStr)] string resource, [MarshalAs(UnmanagedType.BStr)] string user, [MarshalAs(UnmanagedType.BStr)] string password,
            [MarshalAs(UnmanagedType.BStr)] string locale, int flags, [MarshalAs(UnmanagedType.BStr)] string authority, IntPtr context, out IWbemServices services);
    }

    [ComImport, Guid("9556DC99-828C-11CF-A37E-00AA003240C7"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IWbemServices
    {
        void OpenNamespace();
        void CancelAsyncCall();
        void QueryObjectSink();
        [PreserveSig] int GetObject([MarshalAs(UnmanagedType.BStr)] string path, int flags, IntPtr context, out IWbemClassObject o, IntPtr result);
        void GetObjectAsync();
        void PutClass();
        void PutClassAsync();
        void DeleteClass();
        void DeleteClassAsync();
        void CreateClassEnum();
        void CreateClassEnumAsync();
        void PutInstance();
        void PutInstanceAsync();
        void DeleteInstance();
        void DeleteInstanceAsync();
        void CreateInstanceEnum();
        void CreateInstanceEnumAsync();
        [PreserveSig] int ExecQuery([MarshalAs(UnmanagedType.BStr)] string language, [MarshalAs(UnmanagedType.BStr)] string query, int flags, IntPtr context, out IEnumWbemClassObject e);
        void ExecQueryAsync();
        [PreserveSig] int ExecNotificationQuery([MarshalAs(UnmanagedType.BStr)] string language, [MarshalAs(UnmanagedType.BStr)] string query, int flags, IntPtr context, out IEnumWbemClassObject e);
        void ExecNotificationQueryAsync();
        [PreserveSig] int ExecMethod([MarshalAs(UnmanagedType.BStr)] string path, [MarshalAs(UnmanagedType.BStr)] string method, int flags, IntPtr context, IWbemClassObject input, out IWbemClassObject output, IntPtr result);
    }

    [ComImport, Guid("027947E1-D731-11CE-A357-000000000001"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IEnumWbemClassObject
    {
        void Reset();
        [PreserveSig] int Next(int timeoutMs, uint count, out IWbemClassObject o, out uint returned);
    }

    [ComImport, Guid("DC12A681-737F-11CF-884D-00AA004B2E24"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IWbemClassObject
    {
        void GetQualifierSet();
        [PreserveSig] int Get([MarshalAs(UnmanagedType.LPWStr)] string name, int flags, [MarshalAs(UnmanagedType.Struct)] out object value, out int type, out int flavor);
        [PreserveSig] int Put([MarshalAs(UnmanagedType.LPWStr)] string name, int flags, [MarshalAs(UnmanagedType.Struct)] ref object value, int type);
        void Delete();
        void GetNames();
        void BeginEnumeration();
        void Next();
        void EndEnumeration();
        void GetPropertyQualifierSet();
        void Clone();
        void GetObjectText();
        void SpawnDerivedClass();
        [PreserveSig] int SpawnInstance(int flags, out IWbemClassObject o);
        void CompareTo();
        void GetPropertyOrigin();
        void InheritsFrom();
        [PreserveSig] int GetMethod([MarshalAs(UnmanagedType.LPWStr)] string name, int flags, out IWbemClassObject input, out IWbemClassObject output);
    }
}
