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
    /// Snake: a head walks the zone's board one cell at a time, turning at random, dragging a body of a fixed length
    /// behind it that fades from head to tail; over each step the head glides into its new cell - from the body's light
    /// where it comes onto its own body - and the last cell of the tail dims, so it never hops. Unlike Comet and Chase,
    /// which run along a line, it turns corners on a grid of cells, so it reads as a little game playing itself on the
    /// LEDs, as Stack and the games do.
    /// State: A = the trail as packed cell indices (newest first) and the heading, LastT = time of the next step.
    /// </summary>
    public class SnakeEffect : EffectBase, IHardwareApproximation, IOverKeys
    {
        static readonly string[] DefaultColors = { "#00ff5a", "#00b4ff" };

        static readonly ParamSpec[] _params =
        {
            // and fewer of them where the body passes too fast for its steps (Approximate)
            ParamSpec.Colors("colors", "Snake colors", DefaultColors, "The body runs through these colors from head to tail.").InGroup("Colors"),
            EffectSupport.Background("#020a04", "Color of the board."),
            // both as Render counts them: on a strip with the automatic board (a cell a LED) the pace and
            // the body grow with the strip past 20 LEDs (Scale) - "(×6)" read as a unit and the strip was not mentioned
            EffectSupport.Speed(1.0, "How fast the snake crawls."),
            ParamSpec.Number("length", "Body length", 10, 2, 40, 1, "", "How long the snake is.").InGroup("Shape"),
            // the automatic count by the zone's kind (EffectSupport.AutoColumns), not "the bar" of one laptop
            ParamSpec.Number("turn", "Turn chance", 0.3, 0, 1, 0.05, "", "How often the snake changes direction.").InGroup("Motion").OnRow(),
            ParamSpec.Number("fade", "Tail fade", 0.85, 0, 1, 0.05, "", "How dark the tail gets (1 = fades to the board).").InGroup("Colors"),
            ParamSpec.Number("columns", "Columns", 0, 0, 60, 1, "", "Cells across the board (0 = automatic).").InGroup("Fine tuning")
        };

        class Cfg : EffectConfig
        {
            public List<int[]> Colors; public int[] Bg;
            public double Speed, Turn, Fade, Scale; public int Len, Cols, Rows;
            public byte[] Tmp = new byte[3];
            public int[] Cell;        // LED index → cell, resolved once per LED set
            public LedPoint[] Leds;
            public double[] Level;    // cell → brightness this frame (0 = board)
            public double[] Pos;      // cell → position along the body, 0 at the head
        }

        public override string Id { get { return "snake"; } }
        public override string Name { get { return "Snake"; } }
        // LEDs, not keys: the snake crawls on every zone
        public override string Description { get { return "A snake crawls across the LEDs, turning at random, its tail fading behind it."; } }
        public override ParamSpec[] Params { get { return _params; } }

        /// <summary>
        /// In-device version: the body colors passing by, then the board, carried along the zone.
        /// Where the body passes too fast for every color - a step as long as it takes to reach its color from the one
        /// before (DeviceProgram.ReachTicks) -, fewer of the colors play, spread evenly over the list with the first kept
        /// (EffectSupport.Spread), one at the least: the most whose loop is the body's passing and the board's. The two
        /// default colors at speed 5 (a body of two ticks where they need four to be reached) made the loop 0.96 s for 0.8,
        /// six hues at speed 1 4.16 s for 4.
        /// </summary>
        public DeviceProgram Approximate(EffectParams p, LedPoint[] leds, ZoneInfo zone, ProgramLimits limits)
        {
            // on a single light with a board of two cells (the automatic one,
            // or Columns 2 - Render's board) the light is one of them: the head comes onto its own body there every other
            // step, rising from the body's light - the segment two behind it, its level and its color - to its own over the
            // step, and the step after it shows the segment behind the head (Render). The stream pulses between them
            // (194..253 with the defaults); the program played the body's passing and the board's dark there (19..252), a
            // flicker the stream no longer has (ProgramSingleLight). Two steps, a cell's time each: the head's light, risen
            // to, then the body's under it - the device fades to each. A body of two leaves no segment two behind: the head
            // rises from the board, and the light shows the tail fading to it the step after - the board's color. On a
            // larger board (Columns of 3 and more) the light sees the body pass and the board between: the program below
            int boardCells = Math.Max(2, EffectSupport.ColumnsOf(p, "columns", zone, leds)) * (zone != null && zone.Is2D ? zone.Rows : 1);
            if (leds.Length == 1 && boardCells == 2)
            {
                List<int[]> all = EffectSupport.Take(p.Colors("colors", DefaultColors), ParamSpec.MaxColors);
                int[] boardColor = p.Color("bg", "#020a04");
                int n = (int)EffectSupport.Clamp(p.Int("length", 10), 2, 40);   // (the setting's range: a single light's board is never scaled)
                double behind = n <= 2 ? 1.0 : 2.0 / (n - 1);   // the place along the body of the segment it rises from
                double under = n <= 2 ? 0 : 1.0 - EffectSupport.Clamp(p.Num("fade", 0.85), 0, 1) * behind;
                int stepUnits = EffectSupport.Units(1.0 / (6.0 * p.Num("speed", 1.0)));
                var pulse = new DeviceProgram();
                byte[] tmp = new byte[3];
                ColorMath.GradientClamped(all, 0, tmp, 0);
                pulse.Steps.Add(new ProgramStep(tmp[0], tmp[1], tmp[2], stepUnits));
                ColorMath.GradientClamped(all, behind, tmp, 0);
                pulse.Steps.Add(new ProgramStep((int)(boardColor[0] + (tmp[0] - boardColor[0]) * under), (int)(boardColor[1] + (tmp[1] - boardColor[1]) * under),
                                                (int)(boardColor[2] + (tmp[2] - boardColor[2]) * under), stepUnits));
                EffectSupport.FitProgram(pulse);
                return pulse;
            }
            // as many body colors as the program holds beside the board (16 - 1): cut to 5, the colors
            // from the 6th on - the tail end of the body in the stream - never showed in Hardware mode, with 10 steps
            // left unused. The body's passing time is counted in whole 160 ms ticks first and then shared out, one tick
            // at least per color and the rest to the first ones: rounding every color's share on its own made the body
            // pass in 1.28 s with 8 colors and 2.24 s with 7 where the stream takes 1.67 s (length 10, speed 1).
            List<int[]> list = EffectSupport.Take(p.Colors("colors", DefaultColors), DeviceProgram.MaxSteps - 1);
            int[] bg = p.Color("bg", "#020a04");
            double speed = p.Num("speed", 1.0);
            double len = Math.Max(2, p.Num("length", 10));
            double cell = 1.0 / (6.0 * speed);                 // seconds per cell
            int bodyTicks = EffectSupport.Units(cell * len) / DeviceProgram.TickUnits, board = EffectSupport.Units(cell * len * 1.4);
            DeviceProgram prog = null;
            for (int k = list.Count; k >= 1; k--)
            {
                List<int[]> colors = EffectSupport.Spread(list, k);
                prog = new DeviceProgram();
                int n = colors.Count;
                int body = Math.Max(n, bodyTicks);
                for (int i = 0; i < n; i++)
                {
                    int ticks = body / n + (i < body % n ? 1 : 0);
                    prog.Steps.Add(new ProgramStep(colors[i][0], colors[i][1], colors[i][2], ticks * DeviceProgram.TickUnits));
                }
                prog.Steps.Add(new ProgramStep(bg[0], bg[1], bg[2], board));
                EffectSupport.StartFromLastStep(prog);
                if (EffectSupport.FitsLoop(prog, bodyTicks * DeviceProgram.TickUnits + board)) break;
            }
            EffectSupport.WaveToward(prog.Wave, 1, 0, 1.0);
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
                c.Colors = EffectSupport.Take(p.Colors("colors", DefaultColors), ParamSpec.MaxColors);
                c.Bg = p.Color("bg", "#020a04");
                c.Speed = p.Num("speed", 1.0);
                c.Turn = EffectSupport.Clamp(p.Num("turn", 0.3), 0, 1);
                c.Fade = EffectSupport.Clamp(p.Num("fade", 0.85), 0, 1);
                c.Len = p.Int("length", 10);
                // At least 2 columns, on purpose (checked, and the help text says so): on a board one
                // cell wide every turn runs into a wall, so the snake can only crawl up and down back over its own body,
                // and on one row of LEDs (a strip, a single light) the board is a single cell - the snake cannot move at all.
                c.Cols = Math.Max(2, EffectSupport.ColumnsOf(p, "columns", ctx));
                // a keyboard has its key rows (the reference one six), a matrix its grid rows; a strip is ONE row of
                // LEDs, so its board is one row too and the snake is always in sight (before, the board had three
                // rows there and only the middle one was on the LEDs: two thirds of the time the snake crawled where
                // nothing showed it)
                c.Rows = ctx.Zone.Is2D ? ctx.Zone.Rows : 1;
                // An automatic board on a strip has one cell per LED - on the reference machine's 52-LED bar 2.6 times
                // the 20 cells the pace and the body length are told in. Both follow the board, so the snake keeps its
                // size and its pace on the strip and only the step gets finer (one LED instead of a chunk of three).
                c.Scale = p.Int("columns", 0) <= 0 && !ctx.Zone.Is2D ? Math.Max(1.0, c.Cols / 20.0) : 1.0;
                c.Len = (int)EffectSupport.Clamp(Math.Round(c.Len * c.Scale), 2, 170);
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            LedPoint[] leds = SceneKit.SceneLeds(ctx);   // a strip's LEDs by their place along it, as the scene effects read them: an upright strip showed one color, a ring two mirrored halves
            byte[] rgb = ctx.Rgb;
            if (leds.Length == 0) return;
            int cols = c.Cols, rows = c.Rows, cells = cols * rows;
            if (!object.ReferenceEquals(c.Leds, leds) || c.Cell == null || c.Cell.Length != leds.Length)
            {
                // Which board cell an LED belongs to is fixed by the layout: resolve it once, not every frame.
                c.Leds = leds;
                c.Cell = new int[leds.Length];
                c.Level = new double[cells];
                c.Pos = new double[cells];
                for (int i = 0; i < leds.Length; i++)
                {
                    int cx = (int)EffectSupport.Clamp((int)(leds[i].X * cols), 0, cols - 1);
                    int cy = (int)EffectSupport.Clamp((int)(leds[i].Y * rows), 0, rows - 1);
                    c.Cell[i] = cy * cols + cx;
                }
            }
            EffectState st = ctx.State;
            // the trail is packed for the board it is laid on, and a state
            // never meets another board: Snake keeps no state through an edit (it is no IKeepsStateOnEdit), so a new Columns
            // value comes with a fresh state, and a compositor draws one zone for good. The branch that moved a trail onto a
            // new board - which no path of the app reached, only the loop self-test - went, with the board it kept (B).
            if (st.A == null || st.A.Length != c.Len + 2)
            {
                st.A = new double[c.Len + 2];             // [0..Len-1] = trail cells, [Len] = dx, [Len+1] = dy
                for (int i = 0; i < c.Len; i++) st.A[i] = (rows / 2) * cols + cols / 2;
                st.A[c.Len] = 1; st.A[c.Len + 1] = 0;
                st.LastT = ctx.T;
            }
            double step = 1.0 / (6.0 * c.Speed * c.Scale);
            if (st.LastT > ctx.T + 5 || st.LastT < ctx.T - 5) st.LastT = ctx.T;   // the layer clock restarted
            int guard = 0;
            while (ctx.T >= st.LastT && guard++ < 64)
            {
                st.LastT += step;
                int head = (int)st.A[0];
                int hx = head % cols, hy = head / cols;
                int dx = (int)st.A[c.Len], dy = (int)st.A[c.Len + 1];
                if (rows == 1)
                {
                    // one row: the only turn there is is turning back, and a snake that did so at the full turn
                    // chance would shuffle on the spot - a tenth of it (per old-size cell, whatever the step) lets it
                    // cross the strip and bounce off its ends most of the time
                    if (dx == 0) { dx = 1; dy = 0; }
                    if (st.Rnd.NextDouble() < c.Turn * 0.1 / c.Scale) dx = -dx;
                }
                else if (st.Rnd.NextDouble() < c.Turn) { int t = dx; dx = st.Rnd.NextDouble() < 0.5 ? -dy : dy; dy = st.Rnd.NextDouble() < 0.5 ? t : -t; }
                int nx = hx + dx, ny = hy + dy;
                if (nx < 0 || nx >= cols || ny < 0 || ny >= rows)
                {
                    // At a wall, turn a corner rather than wrap (which would teleport the snake across the zone)
                    // or reverse (which would walk it back over its own body).
                    int tx = -dy, ty = dx;
                    if (st.Rnd.NextDouble() < 0.5) { tx = dy; ty = -dx; }
                    if (hx + tx < 0 || hx + tx >= cols || hy + ty < 0 || hy + ty >= rows) { tx = -tx; ty = -ty; }
                    if (hx + tx < 0 || hx + tx >= cols || hy + ty < 0 || hy + ty >= rows) { tx = -dx; ty = -dy; }
                    dx = tx; dy = ty;
                    nx = hx + dx; ny = hy + dy;
                    if (nx < 0 || nx >= cols || ny < 0 || ny >= rows) { nx = hx; ny = hy; }
                }
                for (int i = c.Len - 1; i > 0; i--) st.A[i] = st.A[i - 1];
                st.A[0] = ny * cols + nx;
                st.A[c.Len] = dx; st.A[c.Len + 1] = dy;
            }
            // brightest at the head, fading down the body; a cell claimed twice shows the segment nearest the head (the walk
            // below: it said the brighter value was kept). The snake glides: over a step the head's new
            // cell brightens and the tail's last cell dims, so it never hops. A head that comes
            // onto its own body rises from what that cell shows of the body - its level and its color - to its own, as one
            // that comes into an empty cell rises from the board: it rose from nothing there, so the cell went dark at the
            // step's start and lit again over it - on a strip at every step of a turn back over the body (142
            // drops of more than 120 levels in a minute on the reference bar), and on a single light, a board of two cells,
            // a flicker three times a second.
            double glide = ColorMath.Clamp01(1.0 - (st.LastT - ctx.T) / step);
            for (int i = 0; i < c.Level.Length; i++) c.Level[i] = 0;
            for (int i = c.Len - 1; i >= 0; i--)
            {
                int cell = (int)st.A[i];
                if (cell < 0 || cell >= cells) continue;
                // walked tail first, so a cell the body crosses twice ends up showing the segment nearest the head
                double f = c.Len <= 1 ? 0 : (double)i / (c.Len - 1);
                double lvl = 1.0 - c.Fade * f;
                if (i == 0)
                {
                    double under = c.Level[cell];   // the body's level in the head's new cell (0: the board)
                    if (under > 0) f = c.Pos[cell] * (1.0 - glide);   // and its color glides from the body's to the head's
                    lvl = under + (lvl - under) * glide;
                }
                else if (i == c.Len - 1) lvl *= 1.0 - glide;
                c.Pos[cell] = f;
                c.Level[cell] = lvl;
            }
            for (int i = 0; i < leds.Length; i++)
            {
                int cell = c.Cell[i];
                double lvl = c.Level[cell];
                if (lvl <= 0) { ColorMath.Set(rgb, i * 3, c.Bg, 1.0); continue; }
                ColorMath.GradientClamped(c.Colors, c.Pos[cell], c.Tmp, 0);
                int o = i * 3;
                double k = ColorMath.Clamp01(lvl);
                rgb[o] = (byte)(c.Bg[0] + (c.Tmp[0] - c.Bg[0]) * k);
                rgb[o + 1] = (byte)(c.Bg[1] + (c.Tmp[1] - c.Bg[1]) * k);
                rgb[o + 2] = (byte)(c.Bg[2] + (c.Tmp[2] - c.Bg[2]) * k);
            }
        }
    }
}
