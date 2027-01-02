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
using System.Threading;
using RgbManagerForMsiLaptops.Core;

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>
    /// What the sound server knows of the default output and the default microphone. Through
    /// libpulse, which every desktop has: PipeWire answers it as PulseAudio does. One connection, made when it is first
    /// asked for and let go of when nobody asked for a while; the server's answers are kept for a moment, so that the
    /// volume meter, the mute keys and the microphone's light ask once between them. Only reads. Any thread.
    /// (The structures are libpulse's of introspect.h, read by the places of their members: its interface has not changed
    /// since version 0.9, and is promised not to.)
    /// </summary>
    [SupportedOSPlatform("linux")]
    static class Pulse
    {
        public sealed class State
        {
            public float Volume = -1f;          // of the default output, 0..1; -1 = there is none
            public bool OutputMuted, MicrophoneMuted;
            public bool Recording;              // a program records from a microphone (not from what the laptop plays)
            public string Output, Input;        // the default output's and the default microphone's name
        }

        const string Lib = "libpulse.so.0";
        delegate void ServerInfo(IntPtr context, IntPtr info, IntPtr user);
        delegate void ListInfo(IntPtr context, IntPtr info, int end, IntPtr user);

        [DllImport(Lib)] static extern IntPtr pa_threaded_mainloop_new();
        [DllImport(Lib)] static extern int pa_threaded_mainloop_start(IntPtr m);
        [DllImport(Lib)] static extern void pa_threaded_mainloop_stop(IntPtr m);
        [DllImport(Lib)] static extern void pa_threaded_mainloop_free(IntPtr m);
        [DllImport(Lib)] static extern void pa_threaded_mainloop_lock(IntPtr m);
        [DllImport(Lib)] static extern void pa_threaded_mainloop_unlock(IntPtr m);
        [DllImport(Lib)] static extern IntPtr pa_threaded_mainloop_get_api(IntPtr m);
        [DllImport(Lib, CharSet = CharSet.Ansi)] static extern IntPtr pa_context_new(IntPtr api, string name);
        [DllImport(Lib)] static extern int pa_context_connect(IntPtr c, IntPtr server, int flags, IntPtr spawn);
        [DllImport(Lib)] static extern int pa_context_get_state(IntPtr c);
        [DllImport(Lib)] static extern void pa_context_disconnect(IntPtr c);
        [DllImport(Lib)] static extern void pa_context_unref(IntPtr c);
        [DllImport(Lib)] static extern int pa_context_errno(IntPtr c);
        [DllImport(Lib)] static extern IntPtr pa_strerror(int error);
        [DllImport(Lib)] static extern IntPtr pa_context_get_server_info(IntPtr c, ServerInfo cb, IntPtr user);
        [DllImport(Lib, CharSet = CharSet.Ansi)] static extern IntPtr pa_context_get_sink_info_by_name(IntPtr c, string name, ListInfo cb, IntPtr user);
        [DllImport(Lib)] static extern IntPtr pa_context_get_source_info_list(IntPtr c, ListInfo cb, IntPtr user);
        [DllImport(Lib)] static extern IntPtr pa_context_get_source_output_info_list(IntPtr c, ListInfo cb, IntPtr user);
        [DllImport(Lib)] static extern int pa_operation_get_state(IntPtr o);
        [DllImport(Lib)] static extern void pa_operation_unref(IntPtr o);

        const int Ready = 4, Failed = 5, Terminated = 6;   // pa_context_state
        const int Running = 0;                             // pa_operation_state
        const int NoAutoSpawn = 1;
        const uint Norm = 0x10000;                         // a volume of 100%
        const uint NoIndex = 0xFFFFFFFF;

        const int FreshMs = 80, RetryMs = 3000, AnswerMs = 1000, IdleMs = 10000;

        static readonly object _lock = new object();
        static IntPtr _loop, _context;
        static State _state;
        static string _error = "";
        static long _stateTick = Ticks.Now - FreshMs * 2, _failTick = Ticks.Now - RetryMs * 2;
        static bool _failed;
        static Timer _idle;
        static long _asked;

        // the callbacks are kept: libpulse holds their addresses while a question is under way. They write on its own thread,
        // with its lock held, as every question here is asked with it
        static readonly ServerInfo _onServer = OnServer;
        static readonly ListInfo _onSink = OnSink, _onSource = OnSource, _onRecording = OnRecording;
        static State _next;
        static string _defaultSource;
        static readonly System.Collections.Generic.HashSet<uint> _monitors = new System.Collections.Generic.HashSet<uint>();

        /// <summary>The state now (at most FreshMs old), or null with why; error is "" for a state.</summary>
        public static State Now(out string error)
        {
            lock (_lock)
            {
                _asked = Ticks.Now;
                if (_idle == null) _idle = new Timer(OnIdle, null, IdleMs, IdleMs);
                if (_failed && Ticks.Since(_failTick) < RetryMs) { error = _error; return null; }
                if (_state == null || Ticks.Since(_stateTick) >= FreshMs)
                {
                    try { _state = Ask(); _stateTick = Ticks.Now; _failed = false; _error = ""; }
                    catch (Exception ex)
                    {
                        _failed = true; _failTick = Ticks.Now; _state = null;
                        _error = ex is DllNotFoundException ? "libpulse is not installed" : ex.Message;
                        Close();
                    }
                }
                error = _error;
                return _state;
            }
        }

        static void OnIdle(object state)
        {
            lock (_lock)
            {
                if (Ticks.Since(_asked) < IdleMs) return;
                if (_idle != null) _idle.Dispose();
                _idle = null;
                _state = null;
                Close();
            }
        }

        // ---- under _lock ----

        static void Open()
        {
            if (_context != IntPtr.Zero) return;
            _loop = pa_threaded_mainloop_new();
            if (_loop == IntPtr.Zero) throw new InvalidOperationException("no sound loop");
            _context = pa_context_new(pa_threaded_mainloop_get_api(_loop), "RGB Manager");
            if (pa_context_connect(_context, IntPtr.Zero, NoAutoSpawn, IntPtr.Zero) < 0) throw Failure();
            if (pa_threaded_mainloop_start(_loop) < 0) throw new InvalidOperationException("the sound loop does not start");
            Await(delegate
            {
                int s = pa_context_get_state(_context);
                if (s == Failed || s == Terminated) throw Failure();
                return s == Ready;
            });
        }

        static Exception Failure() { return new InvalidOperationException("the sound server: " + TextOf(pa_context_errno(_context))); }

        /// <summary>The library's words for one of its errors.</summary>
        internal static string TextOf(int error) { return Marshal.PtrToStringUTF8(pa_strerror(error)) ?? "error " + error; }

        /// <summary>Looks with the loop's lock until it is so; throws after a second.</summary>
        static void Await(Func<bool> done)
        {
            long start = Ticks.Now;
            while (true)
            {
                pa_threaded_mainloop_lock(_loop);
                bool ok;
                try { ok = done(); } finally { pa_threaded_mainloop_unlock(_loop); }
                if (ok) return;
                if (Ticks.Since(start) > AnswerMs) throw new TimeoutException("the sound server does not answer");
                Thread.Sleep(1);
            }
        }

        static void Question(Func<IntPtr> ask)
        {
            IntPtr o = IntPtr.Zero;
            Await(delegate { o = ask(); return true; });
            if (o == IntPtr.Zero) throw Failure();
            try { Await(delegate { return pa_operation_get_state(o) != Running; }); }
            finally { Await(delegate { pa_operation_unref(o); return true; }); }
        }

        static State Ask()
        {
            Open();
            _next = new State(); _defaultSource = null; _monitors.Clear();
            Question(delegate { return pa_context_get_server_info(_context, _onServer, IntPtr.Zero); });
            if (!string.IsNullOrEmpty(_next.Output)) Question(delegate { return pa_context_get_sink_info_by_name(_context, _next.Output, _onSink, IntPtr.Zero); });
            Question(delegate { return pa_context_get_source_info_list(_context, _onSource, IntPtr.Zero); });
            Question(delegate { return pa_context_get_source_output_info_list(_context, _onRecording, IntPtr.Zero); });
            return _next;
        }

        static void Close()
        {
            IntPtr c = _context, l = _loop;
            _context = _loop = IntPtr.Zero;
            try
            {
                if (l != IntPtr.Zero) pa_threaded_mainloop_stop(l);
                if (c != IntPtr.Zero) { pa_context_disconnect(c); pa_context_unref(c); }
                if (l != IntPtr.Zero) pa_threaded_mainloop_free(l);
            }
            catch (DllNotFoundException) { }
        }

        // ---- libpulse's thread ----

        // pa_server_info: four texts, the sample form (12 bytes), then the default output's name and the default microphone's
        static void OnServer(IntPtr context, IntPtr info, IntPtr user)
        {
            if (info == IntPtr.Zero) return;
            _next.Output = Marshal.PtrToStringUTF8(Marshal.ReadIntPtr(info, 48));
            _next.Input = _defaultSource = Marshal.PtrToStringUTF8(Marshal.ReadIntPtr(info, 56));
        }

        // pa_sink_info and pa_source_info begin alike: name 0, index 8, description 16, sample form 24, channel map 36,
        // module 168, volume 172 (the channels' count, then a number for each from 176), mute 304, and 308: the output's
        // monitor - or the output a microphone that is none is the monitor of
        static void OnSink(IntPtr context, IntPtr info, int end, IntPtr user)
        {
            if (end != 0 || info == IntPtr.Zero) return;
            int channels = Marshal.ReadByte(info, 172);
            uint loudest = 0;
            for (int i = 0; i < channels && i < 32; i++) loudest = Math.Max(loudest, (uint)Marshal.ReadInt32(info, 176 + 4 * i));
            _next.Volume = Math.Min(1f, loudest / (float)Norm);   // (a desktop may allow more than 100%)
            _next.OutputMuted = Marshal.ReadInt32(info, 304) != 0;
        }

        static void OnSource(IntPtr context, IntPtr info, int end, IntPtr user)
        {
            if (end != 0 || info == IntPtr.Zero) return;
            if ((uint)Marshal.ReadInt32(info, 308) != NoIndex) _monitors.Add((uint)Marshal.ReadInt32(info, 8));
            else if (Marshal.PtrToStringUTF8(Marshal.ReadIntPtr(info, 0)) == _defaultSource) _next.MicrophoneMuted = Marshal.ReadInt32(info, 304) != 0;
        }

        // pa_source_output_info: index 0, name 8, module 16, client 20, source 24
        /// <summary>The name of the streams this program listens with (PulseCapture).</summary>
        public const string OwnStream = "RGB Manager lights";

        static void OnRecording(IntPtr context, IntPtr info, int end, IntPtr user)
        {
            if (end != 0 || info == IntPtr.Zero) return;
            if (!_monitors.Contains((uint)Marshal.ReadInt32(info, 24)) && Marshal.PtrToStringUTF8(Marshal.ReadIntPtr(info, 8)) != OwnStream) _next.Recording = true;   // (not this program's own listening)
        }
    }

    /// <summary>
    /// The sound the laptop plays, from the sound server's monitor of the default output, or the default microphone's
    /// (nothing is recorded): libpulse's simple interface, ten milliseconds at a time.
    /// </summary>
    [SupportedOSPlatform("linux")]
    static class PulseCapture
    {
        const string Lib = "libpulse-simple.so.0";
        const int Rate = 48000, Channels = 2, Float32Le = 5, Record = 2;
        const int RetryMs = 4000, LookMs = 250, LookFrames = Rate;   // a second between two looks at the default output

        [StructLayout(LayoutKind.Sequential)] struct Form { public int Format; public uint Rate; public byte Channels; }
        [StructLayout(LayoutKind.Sequential)] struct Buffering { public uint MaxLength, TargetLength, Prebuffer, MinimumRequest, Fragment; }

        [DllImport(Lib, CharSet = CharSet.Ansi)]
        static extern IntPtr pa_simple_new(IntPtr server, string name, int direction, string device, string stream, ref Form form, IntPtr map, ref Buffering buffering, out int error);
        [DllImport(Lib)] static extern int pa_simple_read(IntPtr s, float[] data, nuint bytes, out int error);
        [DllImport(Lib)] static extern void pa_simple_free(IntPtr s);

        /// <summary>SystemPort.Listen: one stream, and after a failure a wait - cut short by another default output.</summary>
        public static string Run(ISoundSink sink, bool microphone)
        {
            string output = null, error;
            try { error = Session(sink, microphone, out output); }
            catch (DllNotFoundException) { error = "libpulse is not installed"; }
            catch (Exception ex) { error = ex.Message; }
            if (error == null) return null;
            for (int waited = 0; waited < RetryMs && sink.Wanted; waited += LookMs)
            {
                string now = Device(microphone);
                if (now != null && now != output) return null;
                Thread.Sleep(LookMs);
            }
            return error;
        }

        static string Device(bool microphone)
        {
            string error;
            Pulse.State s = Pulse.Now(out error);
            return s == null ? null : microphone ? s.Input : s.Output;
        }

        static string Session(ISoundSink sink, bool microphone, out string output)
        {
            output = Device(microphone);
            if (string.IsNullOrEmpty(output)) return microphone ? "no default microphone" : "no default output device";
            var form = new Form { Format = Float32Le, Rate = Rate, Channels = Channels };
            const uint none = 0xFFFFFFFF;
            int frames = Rate / 100;
            var data = new float[frames * Channels];
            var buffering = new Buffering { MaxLength = none, TargetLength = none, Prebuffer = none, MinimumRequest = none, Fragment = (uint)(data.Length * 4) };
            int e;
            IntPtr s = pa_simple_new(IntPtr.Zero, "RGB Manager", Record, microphone ? output : output + ".monitor", Pulse.OwnStream, ref form, IntPtr.Zero, ref buffering, out e);
            if (s == IntPtr.Zero) return (microphone ? "the microphone: " : "the monitor of the output: ") + Pulse.TextOf(e);
            try
            {
                sink.Begin(Rate);
                int sinceLook = 0;
                while (sink.Wanted)
                {
                    if (pa_simple_read(s, data, (nuint)(data.Length * 4), out e) < 0) return "the sound device went away: " + Pulse.TextOf(e);
                    sink.Samples(data, frames, Channels);
                    sink.Tick();
                    sinceLook += frames;
                    if (sinceLook >= LookFrames)
                    {
                        sinceLook = 0;
                        string now = Device(microphone);
                        if (now != null && now != output) return null;
                    }
                }
                return null;
            }
            finally { pa_simple_free(s); }
        }
    }
}
