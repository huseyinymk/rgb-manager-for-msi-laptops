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
using RgbManagerForMsiLaptops.Core;

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>
    /// How a controller measures the waves it plays by itself: where it takes its lights to lie, and how far ahead of the
    /// wave's center a light runs. A driver gives one with its ProgramLimits; a zone's limits carry it bound to the zone's own
    /// lights (For). With it the center and the length are written in the controller's numbers (CenterX, CenterY, Length), and
    /// the preview shows what the controller makes of them (Ahead) - not what was asked for, where the two differ.
    ///
    /// On the SteelSeries controllers a light at the place x starts
    /// 16 * (246/256 * |x - center|) / length units of 10 ms ahead, within the loop. So the "wavelength" is a speed: a wave
    /// of one length shows twice as many bands when its loop is half as long. The app counted bands by the length alone, as
    /// if the loop did not matter, and gave the bars centers in the keyboard's places: their middle lay far past their end.
    /// </summary>
    public sealed class WaveRuler
    {
        // the controllers' distance without a root: 246 parts of the longer side and 102 of the shorter one, of 256
        const double LongSide = 246.0 / 256.0, ShortSide = 102.0 / 256.0;
        /// <summary>Units of time (10 ms) a light runs ahead for each place, at a wave of length 1.</summary>
        const double Pace = 16.0;
        /// <summary>The lengths the controllers are written with.</summary>
        const int MinLength = 1, MaxLength = 0x03E9;

        // as the driver gives it: the places of a keyboard's left and top edge and of one key unit, the numpad's; or the step from one light to the next
        readonly double _edgeX, _edgeY, _unit, _step;
        readonly Pad _pad;
        // bound to a zone: the places of its edges, and the size between them (a row's lights may be counted from the right: a negative width)
        double _left, _top, _width, _height;
        // a row whose lights do not lie along one line in their order (a lid's, up one arm and then the other): the lights, and how
        // long the row is in places; null and the width for every other
        LedPoint[] _scattered;
        double _rowLength;
        // ... and where the numpad's two keys are, across the zone (0..1); both 0 on a keyboard without one
        double _padFrom, _padTo;

        /// <summary>A numpad in a controller's places, wherever the keyboard has it: two keys of one row of it by their LED ids, and their places.</summary>
        public sealed class Pad
        {
            public readonly int FromId, ToId; public readonly double From, To;
            public Pad(int fromId, double from, int toId, double to) { FromId = fromId; From = from; ToId = toId; To = to; }
        }

        WaveRuler(double edgeX, double edgeY, double unit, Pad pad, double step) { _edgeX = edgeX; _edgeY = edgeY; _unit = unit; _pad = pad; _step = step; }

        /// <summary>A keyboard's controller: a key lies where it is on the keyboard, in places of which one letter key is unit wide; left and top are its edges', pad its numpad's.</summary>
        public static WaveRuler Keys(double left, double top, double unit, Pad pad) { return new WaveRuler(left, top, unit, pad, 0); }

        /// <summary>A strip's controller: its lights lie in one row in the order of their numbers, step apart, wherever they are on the laptop.</summary>
        public static WaveRuler Row(double step) { return new WaveRuler(0, 0, 0, null, step); }

        /// <summary>The ruler over a zone's lights; width and height are the zone's size in its own units (a keyboard's: key units).</summary>
        public WaveRuler For(LedPoint[] leds, double width, double height)
        {
            var r = new WaveRuler(_edgeX, _edgeY, _unit, _pad, _step);
            if (_step == 0)
            {
                r._left = _edgeX; r._top = _edgeY; r._width = width * _unit; r._height = height * _unit;
                if (_pad != null)
                    foreach (LedPoint l in leds)
                        if (l.Id == _pad.FromId) r._padFrom = l.X; else if (l.Id == _pad.ToId) r._padTo = l.X;
                return r;
            }
            // the line through the two lights farthest apart: across the zone, or down an upright strip
            LedPoint first = null, last = null;
            foreach (bool down in new[] { false, true })
            {
                Func<LedPoint, float> at = l => down ? l.PY : l.X;
                first = last = null;
                foreach (LedPoint l in leds) { if (first == null || at(l) < at(first)) first = l; if (last == null || at(l) > at(last)) last = l; }
                if (first == null || at(last) - at(first) < 1e-6) continue;
                r._width = (last.Id - first.Id) * _step / (at(last) - at(first));
                r._left = first.Id * _step - r._width * at(first);
                r._rowLength = Math.Abs(r._width);
                foreach (LedPoint l in leds)
                    if (Math.Abs(r._left + r._width * at(l) - l.Id * _step) > _step)
                    {
                        int low = int.MaxValue, high = int.MinValue;
                        foreach (LedPoint q in leds) { low = Math.Min(low, q.Id); high = Math.Max(high, q.Id); }
                        r._scattered = leds; r._rowLength = (high - low + 1) * _step;
                        break;
                    }
                return r;
            }
            r._left = first != null ? first.Id * _step : 0;
            return r;
        }

        /// <summary>A wave as these lights can show it: a row has no height, so one that runs down an upright strip runs along its lights.</summary>
        public void Lay(WaveSettings w)
        {
            if (_step == 0 || !w.AxisY) return;
            if (!w.AxisX) w.OriginX = w.OriginY;
            w.AxisX = true; w.AxisY = false;
        }

        /// <summary>The place of the center, as the controller is given it: never below 0.</summary>
        public int CenterX(WaveSettings w)
        {
            if (_scattered == null) return Place(Across(w.OriginX));
            LedPoint near = null;   // of the lights that lie there, the first
            foreach (LedPoint l in _scattered) if (near == null || Math.Abs(l.X - w.OriginX) < Math.Abs(near.X - w.OriginX) - 1e-6) near = l;
            return Place(near.Id * _step);
        }
        public int CenterY(WaveSettings w) { return Place(_top + _height * w.OriginY); }

        /// <summary>A place across the zone. The numpad's column of the first key and what is right of it are counted from there.</summary>
        double Across(double x)
        {
            return _padFrom > 0 && _padTo > _padFrom && x > _padFrom - 1e-6 ? _pad.From + (x - _padFrom) / (_padTo - _padFrom) * (_pad.To - _pad.From) : _left + _width * x;
        }

        static int Place(double v) { return (int)Math.Max(0, Math.Min(short.MaxValue, Math.Round(v))); }

        /// <summary>The length that shows the wave's repeats in a loop of loopUnits, as near as a whole number gets.</summary>
        public int Length(WaveSettings w, int loopUnits)
        {
            double one = Bands(w, loopUnits);
            return one > 0 && w.Repeats > 0 ? (int)Math.Max(MinLength, Math.Min(MaxLength, Math.Round(one / w.Repeats))) : MaxLength;
        }

        /// <summary>The loops across the zone - down it, for a wave that runs down alone - at length 1.</summary>
        double Bands(WaveSettings w, int loopUnits) { return loopUnits > 0 ? Pace * LongSide * (_step != 0 ? _rowLength : w.AxisX ? Across(1) - Across(0) : _height) / loopUnits : 0; }

        /// <summary>The units of time a light runs ahead of the center (behind it, in a wave that runs outward).</summary>
        public double Ahead(WaveSettings w, LedPoint led, int loopUnits)
        {
            double x = _step != 0 ? led.Id * _step : Across(led.X), y = _step != 0 ? 0 : _top + _height * led.PY;
            double dx = w.AxisX ? Math.Abs(x - CenterX(w)) : 0, dy = w.AxisY ? Math.Abs(y - CenterY(w)) : 0;
            double q = Pace * (LongSide * Math.Max(dx, dy) + ShortSide * Math.Min(dx, dy)) / Length(w, loopUnits);
            return w.Outward ? -q : q;
        }
    }
}
