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
using RgbManagerForMsiLaptops.Core;

namespace RgbManagerForMsiLaptops.Engine
{
    // The in-device program model (the engine's own: it was once in the SteelSeries protocol
    // code). Effects author the animations a device plays by itself in these terms: a loop of color steps, each a fade
    // to a color over a number of 10 ms units, the color changing once per 160 ms tick, optionally travelling across the
    // LEDs as a wave. The engine simulates a program for the
    // previews (Evaluate, PhaseSecondsFor); a driver whose controller plays programs turns the model into its own
    // packets (e.g. the reference machine's SteelSeries controllers, where the model's numbers come from:
    // SsProtocol.BuildProgramPacket).

    /// <summary>One transition of a program: fade to (R,G,B) over Duration units of 10 ms.</summary>
    public class ProgramStep
    {
        public byte R, G, B;
        public int Duration;   // 10 ms units, 16..65520 (0xFFF0: whole 160 ms ticks, at least one; Compile rounds to them)

        public ProgramStep(int r, int g, int b, int durationUnits)
        {
            R = DeviceProgram.ClampByte(r); G = DeviceProgram.ClampByte(g); B = DeviceProgram.ClampByte(b); Duration = durationUnits;
        }
        public ProgramStep Clone() { return new ProgramStep(R, G, B, Duration); }
    }

    /// <summary>
    /// The wave of a program: the loop runs with a phase that grows with the distance from a center. Its length is
    /// said as what is seen - how often the loop fits across the zone (Repeats) -, and its way as it runs (Outward). Both
    /// were a controller's bytes until then: a raw wavelength, whose bands depend on the loop's length as well, and an
    /// "Inward" that sent the wave outward - the controllers' 1 runs away from the center, seen on the reference machine.
    /// </summary>
    public class WaveSettings
    {
        public bool Enabled;
        public double OriginX = 0.5;     // the center: 0..1 of the zone's width
        public double OriginY = 0.5;     // 0..1 of its height
        public bool AxisX = true;
        public bool AxisY = false;
        public double Repeats = 1;       // how often the loop fits across the zone (down it, for a wave that runs down alone)
        public bool Outward = false;     // away from the center; false = toward it

        public WaveSettings Clone()
        {
            var w = new WaveSettings();
            w.Enabled = Enabled; w.OriginX = OriginX; w.OriginY = OriginY; w.AxisX = AxisX; w.AxisY = AxisY; w.Repeats = Repeats; w.Outward = Outward;
            return w;
        }
    }

    /// <summary>
    /// A complete in-device program. Compile() turns the steps into what the firmware plays (whole ticks, every step long
    /// enough to reach its color - but for steps as someone wrote them, AsWritten -, a signed color change per tick, the
    /// loop's seam closed) and the simulation below plays it on screen exactly like the
    /// device (timing model: 10 ms units, one delta step per 160 ms, channels clamped 0..255, the loop restarts at the
    /// start color). A driver reads the compiled program through CompiledSteps / DeltaR.. / StepUnits / TotalUnits.
    /// </summary>
    public class DeviceProgram
    {
        public const int MaxSteps = 16;          // color steps per program
        public const int TickUnits = 16;         // the color changes once every 16 duration units (160 ms)
        public const int MaxTickChange = 127;    // the most a channel changes in one tick (a compiled step's signed change)
        public const double UnitSeconds = 0.010; // one duration unit = 10 ms
        public const double TickSeconds = TickUnits * UnitSeconds;   // one color change: 0.16 s (the effects' programs count in it)
        public const double MaxStepSeconds = 600;  // the longest step of a hand-made program (Custom program, its step editor)
        /// <summary>The longest program: its units must fit in 16 bits (655 s).</summary>
        public const int MaxTotalUnits = 0xFFFF;
        /// <summary>
        /// The longest program in whole ticks: the most units within MaxTotalUnits that are a whole
        /// number of ticks, 4095 ticks = 65520 units = 655.2 s. Compile keeps a loop within it, EffectSupport.Units gives no
        /// step more; 655.35 s (MaxTotalUnits) rounded to its nearest tick would be 65536, one over the 16 bits.
        /// </summary>
        public const int MaxLoopUnits = MaxTotalUnits / TickUnits * TickUnits;

        /// <summary>
        /// Not the engine's: a number the driver that writes the program keeps with it - the program
        /// slot of its controller (the SteelSeries driver numbers the programs of a state 1..18 and writes the number into
        /// each program's packet). The engine never reads it and only copies it with the program (Clone); 1 until a driver
        /// sets it. (docs/guides/light-drivers.md, "give slots in the listed order".)
        /// </summary>
        public byte Slot = 1;

        public byte StartR, StartG, StartB;         // color at loop start (the compiler moves it to the loop end for a seamless loop)
        public List<ProgramStep> Steps = new List<ProgramStep>();
        public WaveSettings Wave = new WaveSettings();

        /// <summary>
        /// The steps as someone wrote them: Compile keeps every step at its whole ticks and
        /// gives none of them the ticks it needs to reach its color (GiveReach). A hand-made step list (the Custom program,
        /// HwProgramEffect) is the user's own, "written as it is" into the device: re-timed, a list of 0.16 / 0.16 / 1.5 /
        /// 1.5 s (white, black, red, black) played 0.32 / 0.32 / 1.28 / 1.44 s - the fade to red lost a tick to the flash
        /// before it and the loop grew from 3.20 to 3.36 s, in the preview and on the device, and nothing said so. A step of
        /// one tick then moves a channel by at most MaxTickChange, on the device as in the preview. The effects' programs
        /// leave it false: their flashes reach their colors.
        /// </summary>
        public bool AsWritten;

        /// <summary>The model's key reaction: the press color lasts 100..1000 ms (the default of ProgramLimits' range).</summary>
        public const int ReactiveMinMs = 100, ReactiveMaxMs = 1000;

        /// <summary>How the zone's controller measures the wave (FitTo: ProgramLimits.Ruler); null = as it is written.</summary>
        public WaveRuler Ruler;

        // compiled data
        bool _compiled;
        int _n;
        int[] _dur, _ticks;
        int[] _dR, _dG, _dB;          // signed deltas per tick (-127..127)
        byte[] _sR, _sG, _sB;         // color at the start of each step
        byte[] _eR, _eG, _eB;         // color at the end of each step
        int _totalUnits;

        public int TotalUnits { get { EnsureCompiled(); return _totalUnits; } }
        public double PeriodSeconds { get { EnsureCompiled(); return _totalUnits * UnitSeconds; } }

        /// <summary>The compiled program's steps (throws like Compile when the program is invalid).</summary>
        public int CompiledSteps { get { EnsureCompiled(); return _n; } }

        /// <summary>A compiled step's color change per tick, -127..127, per channel.</summary>
        public int DeltaR(int step) { EnsureCompiled(); return _dR[step]; }
        public int DeltaG(int step) { EnsureCompiled(); return _dG[step]; }
        public int DeltaB(int step) { EnsureCompiled(); return _dB[step]; }

        /// <summary>A compiled step's length in units (whole ticks).</summary>
        public int StepUnits(int step) { EnsureCompiled(); return _dur[step]; }

        public void Invalidate() { _compiled = false; }

        void EnsureCompiled() { if (!_compiled) Compile(); }

        public static byte ClampByte(int v) { return (byte)(v < 0 ? 0 : (v > 255 ? 255 : v)); }

        /// <summary>Computes deltas and applies the seam fix. Throws if the program is invalid.</summary>
        public void Compile()
        {
            // (a program with no step is refused before any driver sees it: some controllers go dark on one and stay so)
            if (Steps == null || Steps.Count < 1) throw new InvalidOperationException("A hardware program needs at least one step.");
            if (Steps.Count > MaxSteps) throw new InvalidOperationException("A hardware program can have at most 16 steps.");
            // Longer than the device's 16-bit total as written, a program is refused: the net further
            // down gives back only the ticks rounding and reach add. Until then it took any excess from the step that was
            // longest - two steps of 400 s played 255 s and 400 s, and nothing said so. (The effects do not come here:
            // EffectSupport.FitProgram scales a program into the total first.)
            long written = 0;
            foreach (ProgramStep s in Steps) if (s.Duration > 0) written += s.Duration;
            if (written > MaxTotalUnits) throw new InvalidOperationException("Total program duration exceeds 655 s.");
            _n = Steps.Count;
            _dur = new int[_n]; _ticks = new int[_n];
            _dR = new int[_n]; _dG = new int[_n]; _dB = new int[_n];
            _sR = new byte[_n]; _sG = new byte[_n]; _sB = new byte[_n];
            _eR = new byte[_n]; _eG = new byte[_n]; _eB = new byte[_n];
            _totalUnits = 0;
            int longest = 0;
            for (int i = 0; i < _n; i++)
            {
                // Whole ticks only. The firmware changes a color once per 160 ms tick, so a step of 100 units
                // is six ticks and then 40 ms in which nothing moves: a standstill at every color change. The
                // effects author whole ticks (EffectSupport.Units); this is the net under everything else (a program
                // made in code, an old step list). Written back, so whoever adds the steps up gets the period played.
                int d = Steps[i].Duration;
                if (d > MaxLoopUnits) d = MaxLoopUnits;
                int ticks = (d + TickUnits / 2) / TickUnits;
                if (ticks < 1) ticks = 1;
                d = ticks * TickUnits;
                Steps[i].Duration = d;
                _dur[i] = d;
                _ticks[i] = ticks;
                _totalUnits += d;
            }
            // Every step long enough to reach its color: a channel moves at most MaxTickChange a
            // tick, so a step of one tick from black to white ended at #7f7f7f - 21 effects flashed on the device at half
            // brightness or in a wrong hue (a strobe's white was grey, a police light's red purple). Counted from the color
            // of the step before (GiveReach), then again from where each step really starts once the color changes are
            // known: a slow fade before a flash can end a few levels off its color, and a flash at the edge of what one
            // tick reaches then fell short. Not for steps as someone wrote them (AsWritten).
            if (!AsWritten) GiveReach(false);
            for (int round = 0; ; round++)
            {
                for (int i = 0; i < _n; i++) if (_dur[i] > _dur[longest]) longest = i;
                // rounding each step to whole ticks (half a tick at most) and the reach of the steps can carry a program that
                // fitted as written over the 16-bit total by a few ticks: the longest step gives them back (a program longer
                // than the total as written is refused above)
                while (_totalUnits > MaxLoopUnits && _dur[longest] > TickUnits)
                {
                    _dur[longest] -= TickUnits; _ticks[longest]--; _totalUnits -= TickUnits;
                    Steps[longest].Duration = _dur[longest];
                }
                if (_totalUnits > MaxTotalUnits) throw new InvalidOperationException("Total program duration exceeds 655 s.");

                int startR = StartR, startG = StartG, startB = StartB;
                for (int pass = 0; pass < 6; pass++)
                {
                    int r = startR, g = startG, b = startB;
                    for (int i = 0; i < _n; i++)
                    {
                        _sR[i] = (byte)r; _sG[i] = (byte)g; _sB[i] = (byte)b;
                        _dR[i] = Delta(r, Steps[i].R, _ticks[i]);
                        _dG[i] = Delta(g, Steps[i].G, _ticks[i]);
                        _dB[i] = Delta(b, Steps[i].B, _ticks[i]);
                        r = ClampByte(r + _dR[i] * _ticks[i]);
                        g = ClampByte(g + _dG[i] * _ticks[i]);
                        b = ClampByte(b + _dB[i] * _ticks[i]);
                        _eR[i] = (byte)r; _eG[i] = (byte)g; _eB[i] = (byte)b;
                    }
                    if (r == startR && g == startG && b == startB) break;
                    startR = r; startG = g; startB = b;   // seam fix: the loop restarts where it ended
                }
                StartR = (byte)startR; StartG = (byte)startG; StartB = (byte)startB;
                if (round == 2 || AsWritten || !GiveReach(true)) break;
            }
            _compiled = true;
        }

        /// <summary>
        /// Gives every step the ticks it needs to reach its color (ReachTicks) - counted from the color of the step
        /// before it, or (fromStarts) from where the compiled step really starts. A step that needs more takes them from
        /// the step after it, as far as that one has ticks beyond its own need - a flash from the rest that follows it,
        /// so the loop keeps its length -, and lengthens the loop by what is left: the device's floor, where colors and
        /// pace cannot both be had. true = a step changed.
        /// </summary>
        bool GiveReach(bool fromStarts)
        {
            bool changed = false;
            for (int i = 0; i < _n; i++)
            {
                ProgramStep before = Steps[(i + _n - 1) % _n], to = Steps[i];
                int need = fromStarts ? ReachTicks(_sR[i], _sG[i], _sB[i], to.R, to.G, to.B) : ReachTicks(before.R, before.G, before.B, to.R, to.G, to.B);
                if (_ticks[i] >= need) continue;
                int j = (i + 1) % _n;
                if (j != i)
                {
                    ProgramStep after = Steps[j];
                    int take = Math.Min(need - _ticks[i], _ticks[j] - ReachTicks(to.R, to.G, to.B, after.R, after.G, after.B));
                    if (take > 0) SetTicks(j, _ticks[j] - take);
                }
                SetTicks(i, need);
                changed = true;
            }
            return changed;
        }

        /// <summary>A compiled step's length in whole ticks (Compile's arrays and the step it came from).</summary>
        void SetTicks(int step, int ticks)
        {
            int d = ticks * TickUnits;
            _totalUnits += d - _dur[step];
            _dur[step] = d; _ticks[step] = ticks;
            Steps[step].Duration = d;
        }

        /// <summary>
        /// The fewest ticks in which a straight fade from one color to another comes within one
        /// level of it on every channel: a channel moves at most MaxTickChange a tick, so a full swing (0 to 255) takes two
        /// - to 254; a third tick for the last level would hold a flash 160 ms longer for nothing the eye sees. At least one.
        /// Compile gives every step of an effect's program this much (not the steps of a hand-made list: AsWritten); an
        /// effect that lays out its own flashes reads it too.
        /// </summary>
        public static int ReachTicks(int r0, int g0, int b0, int r1, int g1, int b1)
        {
            int swing = Math.Max(Math.Abs(r1 - r0), Math.Max(Math.Abs(g1 - g0), Math.Abs(b1 - b0)));
            return Math.Max(1, (swing - 1 + MaxTickChange - 1) / MaxTickChange);
        }

        /// <summary>ReachTicks between two colors given as (r, g, b).</summary>
        public static int ReachTicks(int[] from, int[] to) { return ReachTicks(from[0], from[1], from[2], to[0], to[1], to[2]); }

        static int Delta(int from, int to, int ticks)
        {
            if (ticks < 1) ticks = 1;
            int d = (int)Math.Round((to - from) / (double)ticks, MidpointRounding.AwayFromZero);
            if (d > MaxTickChange) d = MaxTickChange;
            if (d < -MaxTickChange) d = -MaxTickChange;
            return d;
        }

        /// <summary>
        /// The time (seconds) a light runs ahead of the wave's center: 0 without a wave, below 0 in one that runs outward. The
        /// light farther away shows first what the nearer one shows later, so the picture moves toward the center. With a
        /// ruler (FitTo) as the zone's controller plays it, else by the light's normalised distance and the repeats asked for.
        /// </summary>
        public double PhaseSecondsFor(LedPoint led)
        {
            if (Wave == null || !Wave.Enabled) return 0;
            if (Ruler != null) return Ruler.Ahead(Wave, led, TotalUnits) * UnitSeconds;
            double dx = Wave.AxisX ? (led.X - Wave.OriginX) : 0;
            double dy = Wave.AxisY ? (led.PY - Wave.OriginY) : 0;
            return (Wave.Outward ? -1.0 : 1.0) * Math.Sqrt(dx * dx + dy * dy) * Wave.Repeats * PeriodSeconds;
        }

        /// <summary>
        /// Color of the program at absolute time seconds (since commit) plus a per-LED phase offset. The firmware
        /// applies a delta every 160 ms tick; the preview interpolates between two ticks so the on-screen LEDs
        /// move as smoothly as the real ones look (the LEDs blur the steps), instead of jumping six times a second.
        /// </summary>
        public void Evaluate(double seconds, double phaseSeconds, byte[] rgb, int off)
        {
            EnsureCompiled();
            double period = _totalUnits * UnitSeconds;
            double t = (seconds + phaseSeconds) % period;
            if (t < 0) t += period;
            double unitsF = t / UnitSeconds;
            int units = (int)unitsF;
            double frac = unitsF - units;
            for (int i = 0; i < _n; i++)
            {
                if (units >= _dur[i]) { units -= _dur[i]; continue; }
                double k = (units + frac) / TickUnits;
                if (k > _ticks[i]) k = _ticks[i];   // the last partial tick of a step holds the step's end color
                rgb[off] = ClampByte((int)Math.Round(_sR[i] + _dR[i] * k));
                rgb[off + 1] = ClampByte((int)Math.Round(_sG[i] + _dG[i] * k));
                rgb[off + 2] = ClampByte((int)Math.Round(_sB[i] + _dB[i] * k));
                return;
            }
            rgb[off] = _eR[_n - 1]; rgb[off + 1] = _eG[_n - 1]; rgb[off + 2] = _eB[_n - 1];
        }

        /// <summary>
        /// The program as a device with these limits can hold it - no effect reads the limits itself,
        /// so the engine fits every program it compiles (StillBuilder, the previews): a device without the wave block
        /// plays it on every LED in step (the wave is dropped); a device with fewer steps plays the same loop in fewer,
        /// longer steps - neighbouring steps are merged into one fade to the color the last of them reaches, so the
        /// period and the colors at the merged ends stay (and with them the seam of the loop). Nothing changes when the
        /// program fits (e.g. the reference machine's SteelSeries controllers: 16 steps and the wave). Changes this
        /// program; returns it.
        /// </summary>
        public DeviceProgram FitTo(ProgramLimits limits)
        {
            if (limits == null) return this;
            if (Wave != null && Wave.Enabled && !limits.Wave) Wave.Enabled = false;
            int max = limits.MaxSteps, n = Steps != null ? Steps.Count : 0;
            if (n > max && max >= 1)
            {
                var merged = new List<ProgramStep>(max);
                int from = 0;
                for (int g = 0; g < max && from < n; g++)
                {
                    int to = g == max - 1 ? n : (int)Math.Round((g + 1) * n / (double)max);   // the group's end (exclusive)
                    if (to <= from) to = from + 1;
                    if (to > n) to = n;
                    int units = 0;
                    for (int i = from; i < to; i++) units += Steps[i].Duration;
                    ProgramStep end = Steps[to - 1];
                    merged.Add(new ProgramStep(end.R, end.G, end.B, units));
                    from = to;
                }
                Steps = merged;
            }
            Invalidate();
            Ruler = limits.Ruler;
            if (Ruler != null && Wave != null) Ruler.Lay(Wave);
            return this;
        }

        public DeviceProgram Clone()
        {
            var p = new DeviceProgram();
            p.Slot = Slot; p.StartR = StartR; p.StartG = StartG; p.StartB = StartB; p.AsWritten = AsWritten;
            if (Steps != null) foreach (ProgramStep s in Steps) if (s != null) p.Steps.Add(s.Clone());   // an empty copy fails in Compile with its sentence, not here
            p.Wave = Wave != null ? Wave.Clone() : new WaveSettings();
            p.Ruler = Ruler;
            return p;
        }
    }
}
