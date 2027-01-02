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
    /// What the audio effects read: band levels, a volume figure and a beat flag, all 0..1 and already smoothed.
    /// </summary>
    public sealed class AudioLevels
    {
        public const int Bands = 32;
        public const double VolumeGain = 3.0;                // Volume = the samples' mean level × this
        public readonly float[] Band = new float[Bands];   // log-spaced 40 Hz .. 16 kHz, 0..1
        public float Bass, Treble, Volume;                 // aggregates 0..1
        public bool Beat;                                  // true in the frame a bass onset was detected - for THIS reader (see Beats)
        public long Beats = -1;                            // the onsets this copy has seen so far (-1 = none read yet): CopyLevels tells a new beat from it
    }

    /// <summary>
    /// Real audio for the visualiser effects, taken from what the laptop is playing (SystemPort.Listen: the default output;
    /// no microphone, nothing is recorded). A background thread pulls it into a small sample ring about every 10 ms, and
    /// every fourth time runs a 1024-point FFT: 16 to 25 times a second. Band energies are normalised by an automatic
    /// gain that follows the loudest recent band, so the picture fills the range at any playback volume. The thread starts
    /// at the first Touch() and captures while an effect keeps calling it; five quiet seconds later the stream is stopped
    /// and released, and the thread rests on its event until the next Touch (this said the
    /// thread existed only while it was asked - it never ends, it parks). When the default output
    /// changes - or the device in use goes away and the system names another - the next stream follows it at once; while
    /// there is none that works, capture is tried again every few seconds and the levels read as silence meanwhile.
    /// </summary>
    public sealed class AudioCapture
    {
        /// <summary>The sound the laptop plays, and the one its microphone hears. Nothing of either is kept or sent: the last moments of it lie in a ring in memory, and what comes out are levels.</summary>
        public static readonly AudioCapture Playing = new AudioCapture(false), Microphone = new AudioCapture(true);

        readonly bool _microphone;
        readonly Sink _sink;
        AudioCapture(bool microphone) { _microphone = microphone; _sink = new Sink(this); }

        // ---- state ----
        const int N = 1024;                 // FFT size
        const int Ring = 8192;
        const int IdleAfterMs = 5000;

        readonly object _lock = new object();
        readonly AutoResetEvent _wake = new AutoResetEvent(false);
        Thread _thread;
        long _lastRequest = long.MinValue;   // written by the render thread (Touch), read by the capture thread (Volatile)
        // true only while the thread waits to be woken: it started out true and stayed so until
        // the thread's first rest, so every Touch - sixty a second - woke it, and a failed capture was retried at the
        // frame rate instead of every RetryMs
        bool _parked;
        volatile bool _active;
        volatile string _lastError;

        readonly float[] _ring = new float[Ring];
        int _write;
        readonly AudioLevels _levels = new AudioLevels();
        readonly double[] _re = new double[N], _im = new double[N];
        static readonly double[] _win = BuildWindow();
        readonly float[] _raw = new float[AudioLevels.Bands];
        readonly int[] _binLo = new int[AudioLevels.Bands], _binHi = new int[AudioLevels.Bands];
        float _gain = 1f, _bassAvg;
        long _beats;                 // onsets so far (under the _levels lock)
        int _beatCooldown;
        int _bandRate;

        /// <summary>
        /// Self-tests: true = nothing is captured - Touch starts no stream, and the levels read as
        /// silence (but for the onsets TestBeat counts): the self-tests read no sound of the machine they run on, and an effect
        /// shows the same picture on every machine. The app never sets it.
        /// </summary>
        public static volatile bool TestHeld;

        /// <summary>Call every frame from an effect: keeps the capture going - the thread starts at the first call, and a call wakes it from its rest.</summary>
        public void Touch()
        {
            if (TestHeld) return;   // a self-test's silence: no stream
            Volatile.Write(ref _lastRequest, RgbManagerForMsiLaptops.Core.Ticks.Now);
            lock (_lock)
            {
                if (_thread == null)
                {
                    _thread = new Thread(Run);
                    _thread.IsBackground = true;
                    _thread.Name = _microphone ? "AudioCapture (microphone)" : "AudioCapture";
                    _thread.Priority = ThreadPriority.AboveNormal;   // the loopback buffer must be drained on time
                    _thread.Start();
                    return;
                }
                if (_parked) _wake.Set();
            }
        }

        /// <summary>true while a loopback stream is running.</summary>
        public bool IsActive { get { return _active; } }
        /// <summary>Why the stream could not be opened (diagnostics), or null.</summary>
        public string LastError { get { return _lastError; } }

        /// <summary>
        /// Copies the latest levels into dst. Safe from any thread. A beat is delivered once TO EVERY READER: dst
        /// remembers the count of onsets it has seen. (Before, the first reader cleared a shared flag: with an
        /// audio pulse on the keyboard and one on the bar - or a second layer, or the picture of an unsaved edit -
        /// each beat flashed on one of them only, whichever happened to render first.)
        /// </summary>
        public void CopyLevels(AudioLevels dst)
        {
            lock (_levels)
            {
                if (TestHeld) { Array.Clear(dst.Band, 0, AudioLevels.Bands); dst.Bass = 0; dst.Treble = 0; dst.Volume = 0; }   // a self-test's silence, whatever a stream left
                else { Array.Copy(_levels.Band, dst.Band, AudioLevels.Bands); dst.Bass = _levels.Bass; dst.Treble = _levels.Treble; dst.Volume = _levels.Volume; }
                dst.Beat = dst.Beats >= 0 && dst.Beats != _beats;   // a reader's first copy only takes the count: no flash for a beat from before it listened
                dst.Beats = _beats;
            }
        }

        /// <summary>Self-test: counts one onset, as the analysis does when the bass jumps.</summary>
        public void TestBeat() { lock (_levels) _beats++; }

        static double[] BuildWindow()
        {
            var w = new double[N];
            for (int i = 0; i < N; i++) w[i] = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (N - 1));
            return w;
        }

        void BuildBands(int rate)
        {
            if (_bandRate == rate) return;
            _bandRate = rate;
            double binHz = rate / (double)N;
            double lo = 40, hi = Math.Min(16000, rate / 2.0 - binHz);
            for (int b = 0; b < AudioLevels.Bands; b++)
            {
                double f0 = lo * Math.Pow(hi / lo, b / (double)AudioLevels.Bands);
                double f1 = lo * Math.Pow(hi / lo, (b + 1) / (double)AudioLevels.Bands);
                int i0 = (int)Math.Floor(f0 / binHz), i1 = (int)Math.Floor(f1 / binHz);
                if (i0 < 1) i0 = 1; if (i1 <= i0) i1 = i0 + 1; if (i1 > N / 2) i1 = N / 2;
                _binLo[b] = i0; _binHi[b] = i1;
            }
        }

        // ------------------------------------------------------------------ capture thread

        void Run()
        {
            while (true)
            {
                if (RgbManagerForMsiLaptops.Core.Ticks.Since(Volatile.Read(ref _lastRequest)) >= IdleAfterMs)   // Ticks.Since: a stamp of weeks ago is old, not "a moment ago"
                {
                    lock (_lock) _parked = true;
                    Silence();
                    _wake.WaitOne();
                    lock (_lock) _parked = false;
                    continue;
                }
                _lastError = SystemPort.Current.Listen(_sink, _microphone);   // null: another output is the default now, its stream starts at once
                _active = false;
                Silence();
            }
        }

        /// <summary>Where the system's sound goes: the ring, and an analysis every fourth tick.</summary>
        sealed class Sink : ISoundSink
        {
            readonly AudioCapture _of;
            int _sinceAnalysis;
            public Sink(AudioCapture of) { _of = of; }

            // (Ticks.Since: a sleep of more than 24.9 days inside one pass must not keep the stream open for nobody)
            public bool Wanted { get { return RgbManagerForMsiLaptops.Core.Ticks.Since(Volatile.Read(ref _of._lastRequest)) < IdleAfterMs; } }

            public void Begin(int rate) { _of.BuildBands(rate); _sinceAnalysis = 0; _of._active = true; _of._lastError = null; }

            public void Tick()
            {
                _sinceAnalysis += 10;
                if (_sinceAnalysis >= 33) { _sinceAnalysis = 0; _of.Analyse(); }
            }

            public void Silence(int frames) { _of.PushSilence(frames); }
            public void Samples(float[] interleaved, int frames, int channels) { _of.PushMono(interleaved, frames, channels); }
        }

        void Silence()
        {
            lock (_levels)
            {
                for (int b = 0; b < AudioLevels.Bands; b++) _levels.Band[b] = 0;
                _levels.Bass = _levels.Treble = _levels.Volume = 0;
            }
        }

        void PushSilence(int frames)
        {
            lock (_ring)
            {
                for (int i = 0; i < frames; i++) { _ring[_write] = 0; _write = (_write + 1) % Ring; }
            }
        }

        void PushMono(float[] f, int frames, int channels)
        {
            lock (_ring)
            {
                for (int i = 0; i < frames; i++)
                {
                    float sum = 0;
                    int o = i * channels;
                    for (int c = 0; c < channels; c++) sum += f[o + c];
                    float mono = sum / channels;
                    // a program that plays NaN or infinite samples (the mix passes them on)
                    // poisoned the analysis for good: the smoothed bands and the beat average kept the NaN after the
                    // samples had left the ring - silence in their place
                    if (float.IsNaN(mono) || float.IsInfinity(mono)) mono = 0;
                    _ring[_write] = mono;
                    _write = (_write + 1) % Ring;
                }
            }
        }

        // ------------------------------------------------------------------ analysis

        void Analyse()
        {
            float volume;
            lock (_ring)
            {
                int start = (_write - N + Ring) % Ring;
                double rms = 0;
                for (int i = 0; i < N; i++)
                {
                    double v = _ring[(start + i) % Ring];
                    rms += v * v;
                    _re[i] = v * _win[i];
                    _im[i] = 0;
                }
                Fft(_re, _im);
                volume = Math.Max(0f, Math.Min(1f, (float)(Math.Sqrt(rms / N) * AudioLevels.VolumeGain)));
            }
            float peak = 0;
            for (int b = 0; b < AudioLevels.Bands; b++)
            {
                double e = 0;
                for (int i = _binLo[b]; i < _binHi[b]; i++) e += _re[i] * _re[i] + _im[i] * _im[i];
                float v = (float)Math.Sqrt(e / (_binHi[b] - _binLo[b])) / N;
                // gentle tilt: the log bands pack more bins at the top, the ear expects a flatter picture
                v *= 1f + b * 0.06f;
                _raw[b] = v;
                if (v > peak) peak = v;
            }
            // automatic gain: follow the loudest band, decay slowly so a quiet passage is not blown up at once
            if (peak > _gain) _gain = _gain * 0.6f + peak * 0.4f; else _gain = _gain * 0.995f;
            if (_gain < 1e-4f) _gain = 1e-4f;
            float bass = 0, treble = 0;
            lock (_levels)
            {
                for (int b = 0; b < AudioLevels.Bands; b++)
                {
                    float lv = _raw[b] / _gain;
                    lv = (float)Math.Sqrt(Math.Max(0f, Math.Min(1f, lv)));   // perceptual: quiet bands still show
                    float old = _levels.Band[b];
                    _levels.Band[b] = lv > old ? lv : old * 0.82f + lv * 0.18f;
                    if (b < 6) bass += lv; else if (b >= 20) treble += lv;   // bands 6-19 (the mids) make no aggregate: no effect reads one
                }
                bass /= 6; treble /= AudioLevels.Bands - 20;
                _levels.Bass = bass; _levels.Treble = treble;
                _levels.Volume = volume;   // under the same lock CopyLevels reads with (it used to be written under the ring lock)
                // onset: bass energy jumps well above its own average
                _bassAvg = _bassAvg * 0.92f + bass * 0.08f;
                if (_beatCooldown > 0) _beatCooldown--;
                if (bass > 0.35f && bass > _bassAvg * 1.35f && _beatCooldown == 0) { _beats++; _beatCooldown = 6; }
            }
        }

        /// <summary>In-place iterative radix-2 FFT (N is a power of two).</summary>
        static void Fft(double[] re, double[] im)
        {
            int n = re.Length;
            for (int i = 1, j = 0; i < n; i++)
            {
                int bit = n >> 1;
                for (; (j & bit) != 0; bit >>= 1) j ^= bit;
                j ^= bit;
                if (i < j) { double t = re[i]; re[i] = re[j]; re[j] = t; t = im[i]; im[i] = im[j]; im[j] = t; }
            }
            for (int len = 2; len <= n; len <<= 1)
            {
                double ang = -2 * Math.PI / len;
                double wr = Math.Cos(ang), wi = Math.Sin(ang);
                for (int i = 0; i < n; i += len)
                {
                    double cr = 1, ci = 0;
                    int half = len >> 1;
                    for (int k = 0; k < half; k++)
                    {
                        int a = i + k, b = a + half;
                        double tr = re[b] * cr - im[b] * ci, ti = re[b] * ci + im[b] * cr;
                        re[b] = re[a] - tr; im[b] = im[a] - ti;
                        re[a] += tr; im[a] += ti;
                        double ncr = cr * wr - ci * wi; ci = cr * wi + ci * wr; cr = ncr;
                    }
                }
            }
        }
    }
}
