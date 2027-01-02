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
using System.Threading;

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>
    /// A coarse color picture of the primary screen for the screen-mirror effect: the desktop is shrunk to a
    /// 48 x 27 grid a few times per second and effects sample that grid at their LED positions. Capture runs on
    /// one background thread, started at the first request (Touch), that captures while an effect keeps requesting
    /// frames; after five seconds without a request it parks until the next one. It ends only when it cannot make its
    /// picture of the screen (a request starts another a few seconds later: RetryAfterMs) or an error stops it
    /// (this said the thread existed only while frames were requested). The operating system
    /// shrinks the screen to an intermediate 192 x 108 picture (SystemPort.Screen), a 4 x 4 box average in managed code
    /// follows, so a cell is the average of 16 well-spread desktop pixels.
    /// </summary>
    public static class ScreenSampler
    {
        public const int GridW = 48, GridH = 27;
        const int MidW = GridW * 4, MidH = GridH * 4;
        const int IdleAfterMs = 5000;

        static readonly object _lock = new object();
        static readonly AutoResetEvent _wake = new AutoResetEvent(false);
        static Thread _thread;
        static long _lastRequest = long.MinValue;   // written by the effects (Touch), read by the capture thread (Volatile)
        // true only while the thread waits to be woken: it started out true and stayed so until
        // the thread's first rest, so every Touch - sixty a second - woke it early: 33 captures a second where 5 were asked
        static bool _parked;
        static volatile int _fps = 5;
        static readonly int[] _mid = new int[MidW * MidH];
        static byte[] _front = new byte[GridW * GridH * 3];   // published grid (r, g, b per cell)
        static byte[] _back = new byte[GridW * GridH * 3];
        static volatile bool _valid;
        static long _frames;
        const int RetryAfterMs = 5000;
        static bool _startFailed;      // (under _lock) the last thread could not make its capture surface
        static long _startFailedAt;

        /// <summary>
        /// Self-tests: a picture that stands in for the screen (GridW * GridH * 3 bytes, rows top
        /// to bottom, as CopyGrid hands it out; null = the screen is captured, as in the app). While it is set nothing of the
        /// screen is read: the capture thread keeps its pace as ever (Touch, IdleAfterMs) and takes this picture as each
        /// pass's frame - the self-tests capture no screen, and the loop self-test's check of the sampler's pace still counts
        /// its passes (FramesCaptured) - and the first Touch hands it out at once, so that an effect shows it from its first
        /// frame.
        /// </summary>
        public static volatile byte[] TestGrid;

        /// <summary>Asks for captures at fps (2..15) frames per second; call every frame from the effect.</summary>
        public static void Touch(double fps)
        {
            int f = (int)Math.Round(fps); if (f < 2) f = 2; if (f > 15) f = 15;
            _fps = f;
            Volatile.Write(ref _lastRequest, RgbManagerForMsiLaptops.Core.Ticks.Now);
            byte[] held = TestGrid;
            if (held != null && !_valid) Take(held, false);
            lock (_lock)
            {
                if (_thread == null)
                {
                    // a thread that could not get its picture of the screen is not started again at every frame (Touch comes 60
                    // times a second): the next try waits a few seconds
                    if (_startFailed && RgbManagerForMsiLaptops.Core.Ticks.Since(_startFailedAt) < RetryAfterMs) return;
                    _startFailed = false; _parked = false;
                    _thread = new Thread(Run);
                    _thread.IsBackground = true;
                    _thread.Name = "ScreenSampler";
                    _thread.Priority = ThreadPriority.BelowNormal;
                    _thread.Start();
                    return;
                }
                if (_parked) _wake.Set();
            }
        }

        /// <summary>true once a capture succeeded since the sampler last woke up.</summary>
        public static bool HasFrame { get { return _valid; } }
        public static long FramesCaptured { get { return Interlocked.Read(ref _frames); } }

        /// <summary>
        /// Copies the latest grid into dst (GridW * GridH * 3 bytes, rows top to bottom). Returns false (dst
        /// untouched) while no capture exists yet.
        /// </summary>
        public static bool CopyGrid(byte[] dst)
        {
            if (!_valid || dst == null || dst.Length < _front.Length) return false;
            lock (_lock) Buffer.BlockCopy(_front, 0, dst, 0, _front.Length);
            return true;
        }

        static void Run()
        {
            ScreenPicture screen = null;
            try
            {
                while (true)
                {
                    // Ticks.Since: after a sleep of more than 24.9 days inside one wait a plain
                    // subtraction read the last request as "a moment ago" and kept capturing the screen for nobody
                    if (RgbManagerForMsiLaptops.Core.Ticks.Since(Volatile.Read(ref _lastRequest)) >= IdleAfterMs)
                    {
                        lock (_lock) { _parked = true; _valid = false; }
                        _wake.WaitOne();
                        lock (_lock) _parked = false;
                        continue;
                    }
                    byte[] held = TestGrid;   // (a self-test's picture: no screen is read)
                    if (held == null && screen == null)
                    {
                        try { screen = SystemPort.Current.Screen(MidW, MidH); }
                        catch (Exception) { lock (_lock) { _startFailed = true; _startFailedAt = RgbManagerForMsiLaptops.Core.Ticks.Now; } return; }
                    }
                    try { if (held != null) Take(held, true); else Capture(screen); } catch { }
                    _wake.WaitOne(Math.Max(66, 1000 / _fps));
                }
            }
            catch { }
            finally
            {
                if (screen != null) { try { screen.Dispose(); } catch { } }
                lock (_lock) { _thread = null; _parked = false; }   // no thread: nothing waits to be woken (the next Touch starts one)
            }
        }

        static void Capture(ScreenPicture screen)
        {
            if (!screen.Take(_mid)) return;
            // 4 x 4 box average of the intermediate picture into the grid
            byte[] g = _back;
            for (int gy = 0; gy < GridH; gy++)
            {
                for (int gx = 0; gx < GridW; gx++)
                {
                    int r = 0, gr = 0, b = 0;
                    for (int y = 0; y < 4; y++)
                    {
                        int row = (gy * 4 + y) * MidW + gx * 4;
                        for (int x = 0; x < 4; x++)
                        {
                            int px = _mid[row + x];
                            r += (px >> 16) & 255; gr += (px >> 8) & 255; b += px & 255;
                        }
                    }
                    int o = (gy * GridW + gx) * 3;
                    g[o] = (byte)(r >> 4); g[o + 1] = (byte)(gr >> 4); g[o + 2] = (byte)(b >> 4);
                }
            }
            lock (_lock) { byte[] t = _front; _front = _back; _back = t; _valid = true; }
            Interlocked.Increment(ref _frames);
        }

        /// <summary>
        /// A self-test's picture (TestGrid) as the published grid, as a capture would publish it;
        /// counted as a capture when the thread took it (count), not when Touch handed it out first. A picture of another
        /// size is left out (the grid stays as it was).
        /// </summary>
        static void Take(byte[] grid, bool count)
        {
            lock (_lock)
            {
                if (grid.Length != _back.Length) return;
                Buffer.BlockCopy(grid, 0, _back, 0, grid.Length);
                byte[] t = _front; _front = _back; _back = t; _valid = true;
            }
            if (count) Interlocked.Increment(ref _frames);
        }
    }
}
