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

namespace RgbManagerForMsiLaptops.Engine
{
    // The Core Audio COM interop the engine's three audio readers share - SystemIndicators (the
    // mute states), AudioCapture (the loopback of the visualisers) and SystemLevels (the volume meter). Each declared its
    // own copy of these interfaces until then. Plain COM, no audio library; the vtable order of every interface is
    // Windows' own (mmdeviceapi.h, endpointvolume.h) and must not change - a method a reader does not call keeps its
    // place all the same.

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    internal class MMDeviceEnumeratorObject { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice endpoint);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
        [PreserveSig] int RegisterEndpointNotificationCallback(IntPtr client);
        [PreserveSig] int UnregisterEndpointNotificationCallback(IntPtr client);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
        [PreserveSig] int OpenPropertyStore(int access, out IntPtr properties);
        [PreserveSig] int GetId(out IntPtr id);
        [PreserveSig] int GetState(out int state);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int UnregisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int GetChannelCount(out uint count);
        [PreserveSig] int SetMasterVolumeLevel(float levelDb, ref Guid context);
        [PreserveSig] int SetMasterVolumeLevelScalar(float level, ref Guid context);
        [PreserveSig] int GetMasterVolumeLevel(out float levelDb);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
        [PreserveSig] int SetChannelVolumeLevel(uint channel, float levelDb, ref Guid context);
        [PreserveSig] int SetChannelVolumeLevelScalar(uint channel, float level, ref Guid context);
        [PreserveSig] int GetChannelVolumeLevel(uint channel, out float levelDb);
        [PreserveSig] int GetChannelVolumeLevelScalar(uint channel, out float level);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid context);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
        [PreserveSig] int GetVolumeStepInfo(out uint step, out uint stepCount);
        [PreserveSig] int VolumeStepUp(ref Guid context);
        [PreserveSig] int VolumeStepDown(ref Guid context);
        [PreserveSig] int QueryHardwareSupport(out uint mask);
        [PreserveSig] int GetVolumeRange(out float minDb, out float maxDb, out float incrementDb);
    }

    /// <summary>
    /// The constants of the shared Core Audio interop, the one look-up of an endpoint's volume control and of the
    /// default endpoints' ids. Only READS: nothing here changes a volume or a mute switch. Callers own the COM objects
    /// they get (Marshal.ReleaseComObject).
    /// </summary>
    internal static class CoreAudio
    {
        static readonly Guid IID_IAudioEndpointVolume = new Guid("5CDF2C82-841E-4546-9722-0CF74078229A");
        // data flows and device roles (EDataFlow, ERole) and CLSCTX_ALL. Every reader of the sound
        // OUTPUT asks for the console role - the mute reader, the volume meter and the loopback -, so the three read the
        // same device (the mute reader asked for the multimedia one; Windows' own Sound settings give both roles the same
        // device, a program may set them apart). The microphone's mute is read for the console and the communications
        // roles (a headset used for calls).
        public const int eRender = 0, eCapture = 1, eConsole = 0, eCommunications = 2, CLSCTX_ALL = 23;

        [DllImport("ole32.dll")] public static extern void CoTaskMemFree(IntPtr p);

        /// <summary>An endpoint's id (the text Windows names the device by), or null.</summary>
        public static string DeviceId(IMMDevice d)
        {
            if (d == null) return null;
            IntPtr p = IntPtr.Zero;
            try { return d.GetId(out p) == 0 && p != IntPtr.Zero ? Marshal.PtrToStringUni(p) : null; }
            catch { return null; }
            finally { if (p != IntPtr.Zero) { try { CoTaskMemFree(p); } catch { } } }
        }

        /// <summary>
        /// The id of the default endpoint of a data flow and a role right now, or null (none, or COM failed): how the
        /// readers see the default device change (the loopback's own look, shared with the mute reader).
        /// </summary>
        public static string DefaultId(IMMDeviceEnumerator en, int flow, int role)
        {
            IMMDevice d = null;
            try { return en.GetDefaultAudioEndpoint(flow, role, out d) == 0 ? DeviceId(d) : null; }
            catch { return null; }
            finally { if (d != null) try { Marshal.ReleaseComObject(d); } catch { } }
        }

        /// <summary>
        /// The volume control of the default endpoint of a data flow and a role; null when Windows has no such endpoint
        /// or it refuses the control. why: null with a control; "" when Windows has no default endpoint of the kind
        /// (E_NOTFOUND: nothing failed); else what failed - the look-up or the control's refusal, with its code. COM
        /// errors are thrown (the callers log or swallow them their own way); the endpoint itself is always released here.
        /// The null said neither: the volume meter took a refused control for "no sound
        /// output, nothing failed" and cleared its error.
        /// </summary>
        public static IAudioEndpointVolume EndpointVolume(IMMDeviceEnumerator en, int flow, int role, out string why)
        {
            IMMDevice dev = null;
            try
            {
                int hr = en.GetDefaultAudioEndpoint(flow, role, out dev);
                if (hr == E_NOTFOUND) { why = ""; return null; }   // no default device of that kind
                if (hr < 0 || dev == null) { why = "the default device could not be looked up (0x" + hr.ToString("X8") + ")"; return null; }
                object o;
                Guid iid = IID_IAudioEndpointVolume;
                hr = dev.Activate(ref iid, CLSCTX_ALL, IntPtr.Zero, out o);
                var v = hr >= 0 ? o as IAudioEndpointVolume : null;
                why = v != null ? null : "the device refused its volume control (0x" + hr.ToString("X8") + ")";
                return v;
            }
            finally { if (dev != null) try { Marshal.ReleaseComObject(dev); } catch { } }
        }

        /// <summary>HRESULT_FROM_WIN32(ERROR_NOT_FOUND): what GetDefaultAudioEndpoint answers when there is no device of the kind.</summary>
        const int E_NOTFOUND = unchecked((int)0x80070490);
    }
}
