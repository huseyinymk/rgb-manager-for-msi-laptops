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
    /// <summary>
    /// How a gauge looks, the same in every effect that shows a
    /// level - the battery, the loads, the temperatures, the volume, the typing speed, the timers, the microphone, the music: its
    /// display, its direction, the mark at its peak and its gradient, read from the layer's settings, and the painting. An
    /// effect keeps one beside its settings (two where it shows two readings side by side) and gives it the value, every frame.
    /// </summary>
    public sealed class GaugeLook
    {
        public readonly string Display;
        readonly int _direction;
        readonly int[] _peak;        // the peak mark's color, null = none
        readonly bool _gradient;
        readonly byte[] _tmp = new byte[6];
        GaugeSteps _steps;
        double _high, _held;         // the peak mark: where it is, and how long it still stays there
        bool _off;                   // it stands off the value: it is about to sink
        const double HoldSeconds = 0.8, SinkPerSecond = 0.35;

        /// <summary>rows: the effect's settings, for the defaults the display, the peak and the gradient have in it.</summary>
        public GaugeLook(EffectParams p, ParamSpec[] rows, ZoneInfo zone)
        {
            ParamSpec display = Array.Find(rows, r => r.Key == "display"), peak = Array.Find(rows, r => r.Key == "peakColor"), gradient = Array.Find(rows, r => r.Key == "gradient");
            Display = GaugeDisplay.DisplayOf(p, (string)display.Default, display.Options, zone);
            _direction = GaugeDisplay.DirectionOf(p);
            int[] mark = peak != null ? p.Color("peakColor", (string)peak.Default) : null;   // (a gauge of time has none: time has no peaks)
            _peak = mark != null && mark[0] + mark[1] + mark[2] > 0 ? mark : null;
            _gradient = gradient != null && p.Bool("gradient", (bool)gradient.Default);
        }

        /// <summary>The steps of the last picture (GaugeSteps), null where it had none.</summary>
        public GaugeSteps Steps { get { return _steps; } }

        /// <summary>The display shows the value along the layer's LEDs, and there are several steps of them - else all of them alike.</summary>
        public bool Runs { get { return GaugeDisplay.RunsAlong(Display) && _steps != null && _steps.Count > 1; } }

        /// <summary>
        /// The frames a second the look asks for by itself: a wave moves, and a peak mark sinks; 0 = none. A mark that
        /// lies on the value rests: a battery gauge with a peak color was drawn 20 times a second for as long as it showed.
        /// </summary>
        public double Fps { get { return Display == GaugeDisplay.Wave ? 30 : _off ? 20 : 0; } }

        /// <summary>
        /// Paints the LEDs for a value 0..1; number = the value itself, for large digits. The color is `color` where the gauge
        /// gives one, else the `colors` scale's at the value - or, with the gradient, at each LED's place. smooth: a LED
        /// comes on gradually over its step. part: 1 and 2 = the left and the right half of the layer's LEDs alone.
        /// </summary>
        public void Paint(RenderContext ctx, double level, double number, List<int[]> colors, int[] color, int[] bg, bool smooth, int part = 0)
        {
            double v = level < 0 || double.IsNaN(level) ? 0 : level > 1 ? 1 : level;
            if (Display == GaugeDisplay.Number) { GaugeDisplay.PaintNumber(ctx, number, v, colors, color, bg, _tmp, part); return; }
            _steps = part != 0 || GaugeDisplay.RunsAlong(Display) ? GaugeSteps.For(_steps, ctx, _direction, part) : null;
            bool along = Runs, bend = along && Display != GaugeDisplay.Fill;
            if (!bend)
            {
                string show = GaugeDisplay.RunsAlong(Display) ? GaugeDisplay.Fill : Display;   // (a wave or a light that cannot run shows its value as a fill that cannot: by its brightness)
                if (part == 0) GaugeDisplay.Paint(ctx, _steps, show, v, colors, color, bg, _gradient, smooth, _tmp);
                else GaugeDisplay.PaintPart(ctx, _steps, show, v, colors, color, bg, _gradient, smooth, _tmp);
            }
            else Bend(ctx, v, colors, color, bg, part != 0);
            if (along && _peak != null) Mark(ctx, v);
        }

        // the wave's two motions, in radians a second: both come round within 4 s, so a timer's pass - whole minutes and two
        // alarms of 4 s - ends on the picture it began with
        const double Swell = Math.PI, Run = 1.5 * Math.PI;

        /// <summary>The two displays that are no plain fill: a wave, whose surface rises and falls about the value and whose light runs along it, and a single light at the value.</summary>
        void Bend(RenderContext ctx, double v, List<int[]> colors, int[] color, int[] bg, bool part)
        {
            LedPoint[] leds = SceneKit.SceneLeds(ctx); byte[] rgb = ctx.Rgb;
            bool wave = Display == GaugeDisplay.Wave, upright = _direction == GaugeDisplay.Up || _direction == GaugeDisplay.Down;
            double t = ctx.T, swell = 0.07 * Math.Sqrt(4 * v * (1 - v)), wide = LightWidth(ctx), at = Between(v, wide);
            if (color != null) { _tmp[0] = (byte)color[0]; _tmp[1] = (byte)color[1]; _tmp[2] = (byte)color[2]; }
            else ColorMath.GradientClamped(colors, v, _tmp, 0);
            for (int i = 0; i < leds.Length; i++)
            {
                if (!_steps.Covers(i)) { if (!part) ColorMath.Set(rgb, i * 3, bg, 1.0); continue; }
                double place = (_steps.From[i] * _steps.Count + 0.5) / _steps.Count, lit;
                if (wave)
                {
                    double across = ctx.Zone.Is2D ? (upright ? leds[i].X * 1.6 : leds[i].Y) : 0;
                    lit = ColorMath.Clamp01((v + swell * Math.Sin(6.2832 * across - t * Swell) - place) * _steps.Count + 0.5);
                    if (v <= 0) lit = 0; else if (v >= 1) lit = 1;
                    lit *= 0.74 + 0.26 * Math.Sin(place * 15 - t * Run + across * 2);
                }
                else lit = ColorMath.Clamp01(1.5 - Math.Abs(place - at) / wide);
                int from = 0;
                if (color == null && _gradient) { ColorMath.GradientClamped(colors, _steps.Along[i], _tmp, 3); from = 3; }
                for (int ch = 0; ch < 3; ch++) rgb[i * 3 + ch] = EffectSupport.ClampByte((int)(bg[ch] + (_tmp[from + ch] - bg[ch]) * lit + 0.5));
            }
        }

        /// <summary>The peak mark: the step of the highest value of the last moments, which sinks back to the value.</summary>
        void Mark(RenderContext ctx, double v)
        {
            if (v >= _high) { _high = v; _held = HoldSeconds; }
            else if ((_held -= ctx.Dt) <= 0) _high = Math.Max(v, _high - SinkPerSecond * ctx.Dt);
            _off = _high > v;
            double wide = LightWidth(ctx), at = Between(_high, wide);
            if (at < v + wide * 0.5) return;   // it lies on the value itself
            for (int i = 0; i < ctx.Leds.Length; i++)
            {
                if (!_steps.Covers(i)) continue;
                double place = (_steps.From[i] * _steps.Count + 0.5) / _steps.Count;
                if (place > v && Math.Abs(place - at) <= wide * 0.6) ColorMath.Set(ctx.Rgb, i * 3, _peak, 1.0);
            }
        }

        /// <summary>How wide a light on the meter is, as a share of it: about a key - a column of keys, not the one of them that stands there exactly -, and a LED at the least.</summary>
        double LightWidth(RenderContext ctx)
        {
            double key = SceneKit.Reach(ctx, 0.8);
            if (ctx.Zone.Is2D && _direction != GaugeDisplay.Up && _direction != GaugeDisplay.Down) key /= EffectSupport.AspectX(ctx.Zone);
            return Math.Max(1.0 / _steps.Count, _direction >= GaugeDisplay.Out ? 2 * key : key);
        }

        /// <summary>Where the light for a value stands, so that it is whole at both ends.</summary>
        static double Between(double v, double wide) { return wide / 2 + v * (1 - wide); }
    }
}
