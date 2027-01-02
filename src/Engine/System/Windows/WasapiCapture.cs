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
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Threading;

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>
    /// The sound the laptop plays, taken from Windows' default output by WASAPI loopback, or the one its default
    /// microphone hears (nothing is recorded). Plain COM interop, no audio library.
    /// </summary>
    [SupportedOSPlatform("windows")]
    static class WasapiCapture
    {
        // the device enumerator and the endpoint are CoreAudio.cs's, shared with the other readers; the
        // two capture interfaces below are this one's alone (vtable order matters)
        [ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioClient
        {
            [PreserveSig] int Initialize(int shareMode, int streamFlags, long bufferDuration, long periodicity, IntPtr format, IntPtr sessionGuid);
            [PreserveSig] int GetBufferSize(out uint frames);
            [PreserveSig] int GetStreamLatency(out long latency);
            [PreserveSig] int GetCurrentPadding(out uint padding);
            [PreserveSig] int IsFormatSupported(int shareMode, IntPtr format, out IntPtr closest);
            [PreserveSig] int GetMixFormat(out IntPtr format);
            [PreserveSig] int GetDevicePeriod(out long defaultPeriod, out long minimumPeriod);
            [PreserveSig] int Start();
            [PreserveSig] int Stop();
            [PreserveSig] int Reset();
            [PreserveSig] int SetEventHandle(IntPtr handle);
            [PreserveSig] int GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object service);
        }

        [ComImport, Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioCaptureClient
        {
            [PreserveSig] int GetBuffer(out IntPtr data, out uint frames, out uint flags, out long devicePosition, out long qpcPosition);
            [PreserveSig] int ReleaseBuffer(uint frames);
            [PreserveSig] int GetNextPacketSize(out uint frames);
        }

        static readonly Guid IID_IAudioClient = new Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2");
        static readonly Guid IID_IAudioCaptureClient = new Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317");
        static readonly Guid SubFormatFloat = new Guid("00000003-0000-0010-8000-00aa00389b71");
        static readonly Guid SubFormatPcm = new Guid("00000001-0000-0010-8000-00aa00389b71");
        const int AUDCLNT_SHAREMODE_SHARED = 0, AUDCLNT_STREAMFLAGS_LOOPBACK = 0x00020000;
        const uint AUDCLNT_BUFFERFLAGS_SILENT = 2;
        const int RetryMs = 4000;
        const int DefaultLookMs = 250;      // while a failure waits RetryMs: how often it looks whether Windows names another default output

        /// <summary>
        /// One loopback session: until nobody wants the sound any more, the stream fails, or Windows names another default
        /// output (SystemPort.Listen). After a failure it waits before it returns, so that the next session does not follow
        /// at once (AwaitRetry).
        /// </summary>
        public static string Run(ISoundSink sink, bool microphone)
        {
            string device = null;   // the id of the output the session opened or failed on, also one that threw (null: none was known)
            string error;
            try { error = Session(sink, microphone ? CoreAudio.eCapture : CoreAudio.eRender, out device); }
            catch (Exception ex) { error = ex.Message; }
            if (error != null && AwaitRetry(sink, device, microphone ? CoreAudio.eCapture : CoreAudio.eRender)) return null;
            return error;
        }

        /// <summary>
        /// After a failed session: waits RetryMs before the next try, looking every DefaultLookMs whether Windows names
        /// another default output than the one that failed - and returns at once when it does (true), or when nobody wants
        /// the sound any more. The device in use was unplugged (USB or Bluetooth headphones, a jack): the
        /// stream fails with AUDCLNT_E_DEVICE_INVALIDATED within milliseconds, before the session's own look at the default
        /// (every 1.1 to 1.6 s), and Windows moves the default a moment after the device went. The visualisers stayed dark
        /// for the whole 4 s although there was a new default output; now the next session follows it as for a default that
        /// changed while the old device stayed. failed: the id of the output the session failed on (null: it had none - any
        /// default that appears is new).
        /// </summary>
        static bool AwaitRetry(ISoundSink sink, string failed, int flow)
        {
            IMMDeviceEnumerator en = null;
            try
            {
                try { en = (IMMDeviceEnumerator)new MMDeviceEnumeratorObject(); } catch { }   // without one: the plain wait
                for (int waited = 0; ; waited += DefaultLookMs)
                {
                    if (!sink.Wanted) return false;
                    if (en != null && NewDefault(failed, CoreAudio.DefaultId(en, flow, CoreAudio.eConsole))) return true;
                    if (waited >= RetryMs) return false;
                    Thread.Sleep(DefaultLookMs);
                }
            }
            finally { Release(en); }
        }

        /// <summary>Windows names another default output (now) than the one a session ran or failed on: follow it. A null now (no default, or its id cannot be told) is never new.</summary>
        static bool NewDefault(string session, string now)
        {
            return now != null && now != session;
        }

        static string Code(int hr) { return " (0x" + hr.ToString("X8", CultureInfo.InvariantCulture) + ")"; }

        static string Session(ISoundSink sink, int flow, out string device)
        {
            bool microphone = flow == CoreAudio.eCapture;
            IMMDeviceEnumerator en = null; IMMDevice dev = null; IAudioClient client = null; IAudioCaptureClient cap = null;
            object o = null;
            IntPtr fmt = IntPtr.Zero;
            device = null;
            try
            {
                en = (IMMDeviceEnumerator)new MMDeviceEnumeratorObject();
                int hr = en.GetDefaultAudioEndpoint(flow, CoreAudio.eConsole, out dev);
                if (hr != 0 || dev == null) return (microphone ? "no default microphone" : "no default output device") + Code(hr);
                device = CoreAudio.DeviceId(dev);   // what a failure below failed on (AwaitRetry), and what the default is compared with
                Guid iid = IID_IAudioClient;
                hr = dev.Activate(ref iid, CoreAudio.CLSCTX_ALL, IntPtr.Zero, out o);
                if (hr != 0 || o == null) return "IAudioClient activation failed" + Code(hr);
                client = (IAudioClient)o;
                hr = client.GetMixFormat(out fmt);
                if (hr != 0 || fmt == IntPtr.Zero) return "GetMixFormat failed" + Code(hr);
                int tag = Marshal.ReadInt16(fmt, 0) & 0xFFFF;
                int channels = Marshal.ReadInt16(fmt, 2) & 0xFFFF;
                int rate = Marshal.ReadInt32(fmt, 4);
                int bits = Marshal.ReadInt16(fmt, 14) & 0xFFFF;
                bool isFloat = tag == 3;
                if (tag == 0xFFFE)
                {
                    var sub = new byte[16];
                    Marshal.Copy(new IntPtr(fmt.ToInt64() + 24), sub, 0, 16);
                    Guid g = new Guid(sub);
                    isFloat = g == SubFormatFloat;
                    if (!isFloat && g != SubFormatPcm) return "unsupported mix format";
                }
                else if (tag != 1 && tag != 3) return "unsupported mix format tag " + tag;
                if (channels < 1 || rate < 8000) return "odd mix format";

                hr = client.Initialize(AUDCLNT_SHAREMODE_SHARED, microphone ? 0 : AUDCLNT_STREAMFLAGS_LOOPBACK, 2000000, 0, fmt, IntPtr.Zero);
                if (hr != 0) return "Initialize failed" + Code(hr);   // (0x80070005 for a microphone: Windows' privacy settings do not let desktop programs have it)
                Guid ciid = IID_IAudioCaptureClient;
                object so;
                hr = client.GetService(ref ciid, out so);
                if (hr != 0 || so == null) return "capture client unavailable" + Code(hr);
                cap = (IAudioCaptureClient)so;
                hr = client.Start();
                if (hr != 0) return "Start failed" + Code(hr);
                sink.Begin(rate);

                float[] tmp = new float[4096 * channels];
                short[] tmp16 = new short[4096 * channels];
                int sincePacket = 0, sinceDeviceCheck = 0;
                while (sink.Wanted)
                {
                    uint packet;
                    bool got = false;
                    while (true)
                    {
                        // a failure here ends the session - the device was unplugged or
                        // disabled (AUDCLNT_E_DEVICE_INVALIDATED), the audio service restarted: the loop used to take it
                        // for "no packet" and fed silence for as long as an effect listened, never trying again.
                        // The next session then follows the default Windows names at once (AwaitRetry)
                        hr = cap.GetNextPacketSize(out packet);
                        if (hr != 0) return "the sound device went away" + Code(hr);
                        if (packet == 0) break;
                        got = true;
                        IntPtr data; uint frames, flags; long dp, qp;
                        hr = cap.GetBuffer(out data, out frames, out flags, out dp, out qp);
                        if (hr != 0) return "GetBuffer failed" + Code(hr);
                        try
                        {
                            int count = (int)frames * channels;
                            if (tmp.Length < count) tmp = new float[count];
                            if ((flags & AUDCLNT_BUFFERFLAGS_SILENT) != 0 || data == IntPtr.Zero || (!isFloat && bits != 16)) sink.Silence((int)frames);
                            else
                            {
                                if (isFloat) Marshal.Copy(data, tmp, 0, count);
                                else
                                {
                                    if (tmp16.Length < count) tmp16 = new short[count];
                                    Marshal.Copy(data, tmp16, 0, count);
                                    for (int i = 0; i < count; i++) tmp[i] = tmp16[i] / 32768f;
                                }
                                sink.Samples(tmp, (int)frames, channels);
                            }
                        }
                        finally { cap.ReleaseBuffer(frames); }
                    }
                    // a loopback stream delivers nothing at all while no program renders sound: feed silence into
                    // the ring ourselves, or the analysis would keep showing the last audible frame for ever
                    if (got) sincePacket = 0;
                    else { sincePacket += 10; if (sincePacket >= 60) sink.Silence(rate / 100); }
                    // the counts below are of nominal 10 ms wakes: a wake lasts 10-16 ms by the system timer (10.7 ms with the
                    // timer at 1 ms, 15.6 ms at Windows' default - measured)
                    Thread.Sleep(10);
                    sink.Tick();
                    // the default output changed (headphones plugged in, another device
                    // chosen): the programs play there now and this device's loopback stays silent - a new session
                    // follows the default at once (until then a 4 s retry came first, and the visualisers
                    // stayed dark 4-6 s after headphones went in). Looked at every hundredth wake - every 1.1 to 1.6 s, by
                    // the timer; an id that cannot be told keeps the stream.
                    sinceDeviceCheck += 10;
                    if (sinceDeviceCheck >= 1000)
                    {
                        sinceDeviceCheck = 0;
                        if (device != null && NewDefault(device, CoreAudio.DefaultId(en, flow, CoreAudio.eConsole))) return null;
                    }
                }
                return null;
            }
            finally
            {
                try { if (client != null) client.Stop(); } catch { }
                if (fmt != IntPtr.Zero) { try { CoreAudio.CoTaskMemFree(fmt); } catch { } }
                Release(cap); Release(client); Release(dev); Release(en);
            }
        }

        static void Release(object com)
        {
            if (com == null) return;
            try { Marshal.ReleaseComObject(com); } catch { }
        }
    }
}
