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
    /// <summary>Falling code drops with a white-hot head and a fading tail. State per column: A = head y, B = fall speed, C = tail length.</summary>
    public class MatrixRainEffect : EffectBase, IHardwareApproximation, IOverKeys, IUpgradesParams
    {
        static readonly ParamSpec[] _params =
        {
            EffectSupport.OneColorOrMore("Colors", "#00ff46", "Colors of the falling drops, one per drop."),
            // the automatic count by the zone's kind (EffectSupport.AutoColumns) and LEDs, not keys: the
            // rain falls on every zone, and "the bar" was one laptop's
            ParamSpec.Number("columns", "Columns", 0, 0, 60, 1, "", "Columns of drops across the width (0 = automatic).").InGroup("Shape"),
            EffectSupport.Speed(1.0, "Overall fall speed multiplier."),
            ParamSpec.Bool("reverse", "Reverse", false, "Let the drops rise instead of fall.").InGroup("Motion").OnArea(),
            ParamSpec.Number("minSpeed", "Min drop speed", 0.5, 0.1, 3, 0.05, "×", "Slowest speed a new drop can get.").InGroup("Motion"),
            ParamSpec.Number("maxSpeed", "Max drop speed", 1.5, 0.1, 3, 0.05, "×", "Fastest speed a new drop can get.").InGroup("Motion"),
            ParamSpec.Number("tailMin", "Min tail", 0.25, 0.05, 1, 0.01, "", "Shortest tail (fraction of the device height).").InGroup("Shape"),
            ParamSpec.Number("tailMax", "Max tail", 0.60, 0.05, 1.5, 0.01, "", "Longest tail (fraction of the device height).").InGroup("Shape"),
            ParamSpec.Number("headWhite", "Head whiteness", 0.6, 0, 1, 0.05, "", "How much white is mixed into the leading LED of each drop.").InGroup("Colors"),
            ParamSpec.Number("headSize", "Head size", 0.08, 0.02, 0.3, 0.01, "", "Height of the fully lit head band (fraction of the device height).").InGroup("Fine tuning")
        };

        class Cfg : EffectConfig { public List<int[]> Colors; public bool Reverse; public int Columns; public double Speed, MinSpeed, MaxSpeed, TailMin, TailMax, HeadWhite, HeadSize; }

        public override string Id { get { return "matrixRain"; } }
        public override string Name { get { return "Matrix rain"; } }
        // "the zone", not "the keyboard": every zone is offered the rain
        public override string Description { get { return "Glowing drops rain down the zone like falling code."; } }
        public override ParamSpec[] Params { get { return _params; } }
        public void Upgrade(Dictionary<string, object> p) { EffectSupport.ColorToColors(p); }

        static void Spawn(EffectState st, Cfg c, int i, bool initial)
        {
            Random rnd = st.Rnd;
            st.A[i] = initial ? rnd.NextDouble() * 2 - 1 : -0.3 - rnd.NextDouble() * 0.5;
            st.B[i] = c.MinSpeed + rnd.NextDouble() * (c.MaxSpeed - c.MinSpeed);
            st.C[i] = c.TailMin + rnd.NextDouble() * (c.TailMax - c.TailMin);
            st.C[st.A.Length + i] = st.Tag++;   // its number, for its color
        }

        /// <summary>
        /// One drop (white-tinted head, fading tail, dark gap) falling down the height every ~2 s / speed on a keyboard or a
        /// matrix; on a strip or a single light the drops' phases are scattered along the zone instead (see below).
        /// </summary>
        public DeviceProgram Approximate(EffectParams p, LedPoint[] leds, ZoneInfo zone, ProgramLimits limits)
        {
            double speed = Math.Max(0.1, p.Num("speed", 1.0));
            double avg = 0.5 * (p.Num("minSpeed", 0.5) + Math.Max(p.Num("minSpeed", 0.5), p.Num("maxSpeed", 1.5)));
            double fall = 2.2 / Math.Max(0.1, avg * speed);   // seconds for one drop to cross the zone
            List<int[]> colors = EffectSupport.Take(p.Colors("colors", new[] { "#00ff46" }), DeviceProgram.MaxSteps / 2);
            double white = EffectSupport.Clamp(p.Num("headWhite", 0.6), 0, 1);
            var prog = new DeviceProgram();
            int seg = EffectSupport.Units(fall * 0.12);
            foreach (int[] color in colors)
            {
                int[] head = { EffectSupport.ClampByte((int)(color[0] + (255 - color[0]) * white)), EffectSupport.ClampByte((int)(color[1] + (255 - color[1]) * white)), EffectSupport.ClampByte((int)(color[2] + (255 - color[2]) * white)) };
                int[] t1 = EffectSupport.Scaled(color, 0.6), t2 = EffectSupport.Scaled(color, 0.2), t3 = EffectSupport.Scaled(color, 0.05);
                // a drop of each color in turn: with three and four of them the tail is two steps, not four, with more
                // it fades out over the whole way to the next drop
                if (colors.Count * 4 > DeviceProgram.MaxSteps)
                {
                    prog.Steps.Add(new ProgramStep(head[0], head[1], head[2], DeviceProgram.TickUnits));
                    prog.Steps.Add(new ProgramStep(0, 0, 0, EffectSupport.Units(fall - DeviceProgram.TickSeconds)));
                    continue;
                }
                bool fine = colors.Count <= 2;
                prog.Steps.Add(new ProgramStep(head[0], head[1], head[2], DeviceProgram.TickUnits));
                if (fine) prog.Steps.Add(new ProgramStep(t1[0], t1[1], t1[2], seg));
                prog.Steps.Add(new ProgramStep(t2[0], t2[1], t2[2], fine ? seg : 2 * seg));
                if (fine) prog.Steps.Add(new ProgramStep(t3[0], t3[1], t3[2], seg));
                prog.Steps.Add(new ProgramStep(0, 0, 0, fine ? seg : 2 * seg));
                double rest = fall - (DeviceProgram.TickSeconds + 4 * seg * DeviceProgram.UnitSeconds);
                if (rest > DeviceProgram.TickSeconds) prog.Steps.Add(new ProgramStep(0, 0, 0, EffectSupport.Units(rest)));
            }
            EffectSupport.StartFromLastStep(prog);
            // drops fall downwards. A strip has one row: a wave down it put all its LEDs in step (the
            // whole strip blinked as one, where the stream gives every LED a drop of its own), so there the phases are
            // scattered along it, as Confetti's are
            bool rows = zone != null && zone.Is2D;
            EffectSupport.WaveToward(prog.Wave, rows ? 0 : 1, rows ? (p.Bool("reverse", false) ? -1 : 1) : 0, (rows ? 1.0 : 6.0) / colors.Count);
            EffectSupport.FitProgram(prog);
            return prog;
        }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg();
                EffectParams p = ctx.Params;
                c.Colors = EffectSupport.Take(p.Colors("colors", new[] { "#00ff46" }), ParamSpec.MaxColors);
                c.Reverse = p.Bool("reverse", false);
                c.Columns = EffectSupport.ColumnsOf(p, "columns", ctx);
                // (the settings' ranges keep both above 0 - EffectParams.WithDefaults: a speed below 0 sent every drop up and
                // away for good, the zone went dark, and a single drop that rises never comes back)
                c.Speed = p.Num("speed", 1.0);
                c.MinSpeed = p.Num("minSpeed", 0.5);
                c.MaxSpeed = Math.Max(c.MinSpeed, p.Num("maxSpeed", 1.5));
                c.TailMin = p.Num("tailMin", 0.25);
                c.TailMax = Math.Max(c.TailMin, p.Num("tailMax", 0.60));
                c.HeadWhite = EffectSupport.Clamp(p.Num("headWhite", 0.6), 0, 1);
                c.HeadSize = p.Num("headSize", 0.08);
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            EffectState st = ctx.State;
            int cols = c.Columns;
            if (st.A == null || st.A.Length != cols)
            {
                st.A = new double[cols]; st.B = new double[cols]; st.C = new double[2 * cols];
                for (int i = 0; i < cols; i++) Spawn(st, c, i, true);
            }
            double dt = ctx.Dt;
            for (int i = 0; i < cols; i++)
            {
                st.A[i] += st.B[i] * c.Speed * dt * 1.2;
                if (st.A[i] > 1.6) Spawn(st, c, i, false);
            }
            LedPoint[] leds = ctx.Leds;
            byte[] rgb = ctx.Rgb;
            // the white-hot tint sits on the head band (centred a quarter head size behind the head, as the old
            // -0.06 .. 0.02 box was at head size 0.08), full over its inner third and fading out over the rest
            double whiteMid = -0.25 * c.HeadSize, whiteHalf = 0.75 * c.HeadSize;
            for (int i = 0; i < leds.Length; i++)
            {
                int ci = (int)(leds[i].X * (cols - 1) + 0.5);
                if (ci < 0) ci = 0; else if (ci >= cols) ci = cols - 1;
                double head = st.A[ci];
                double d = head - (c.Reverse ? 1.0 - leds[i].Y : leds[i].Y);
                double k = 0;
                if (d >= 0 && d < st.C[ci]) k = 1.0 - d / st.C[ci];
                else if (d < 0 && d > -c.HeadSize) k = 1.0;
                else if (d <= -c.HeadSize && d > -2.0 * c.HeadSize) k = 2.0 + d / c.HeadSize;   // the leading edge glows up over one head length instead of switching on
                k = Math.Max(0, Math.Min(1, k));
                double wd = Math.Abs(d - whiteMid) / whiteHalf;
                double white = wd < 1.0 ? c.HeadWhite * Math.Min(1.0, (1.0 - wd) * 1.5) : 0;
                // white MIXED into the color (col + (255 - col) × white, both at most 1), as the help
                // says and the device's program makes its head: 255 × white was added to it, past the mix - the default
                // head was 153,255,223 in the stream and 153,255,181 on the device
                int[] col = EffectSupport.InTurn(c.Colors, (long)st.C[cols + ci]);
                int o = i * 3;
                rgb[o] = (byte)((col[0] + (255 - col[0]) * white) * k);
                rgb[o + 1] = (byte)((col[1] + (255 - col[1]) * white) * k);
                rgb[o + 2] = (byte)((col[2] + (255 - col[2]) * white) * k);
            }
            // the fastest drops cross a key in under three frames: their heads rise over a few instead of one
            EffectSupport.SlewLimit(ctx.State, rgb, leds.Length, dt, 0.05);
        }
    }
}
