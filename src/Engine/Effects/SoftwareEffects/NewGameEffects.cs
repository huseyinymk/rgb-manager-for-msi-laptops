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
    // Games, signs and traces: six pictures in rows and columns on the cells of a keyboard or a matrix
    // (IRowsEffect - a strip and a single light are not offered these, though they run there without failing); Morse
    // code, a plain effect that runs along any zone (a single light blinks the signal); and four effects that answer to
    // the keys being pressed (a keyboard's: IInputEffect).

    /// <summary>Muncher: the yellow muncher eats his way through rows of dots, ghosts on his heels - until he finds a power pellet and they turn blue and run.</summary>
    public class PacManEffect : EffectBase, IRowsEffect, IOverKeys
    {
        // one ghost per color, at most this many: the list editor stops here too - it took 16 (the
        // description said four), and the fifth and later colors were dropped without a word
        const int MostGhosts = 4;
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Color("pac", "Muncher", "#ffe000", "Color of the muncher.").InGroup("Colors"),   // the label follows the effect's new name; the parameter key pac stays (saved profiles)
            ParamSpec.Colors("ghosts", "Ghosts", new[] { "#ff2020", "#ff9ad0", "#30e0ff" }, "Colors of the ghosts that chase him (one ghost per color, at most four).").InGroup("Colors").UpTo(MostGhosts),
            ParamSpec.Color("dots", "Dots", "#6a5a3a", "Color of the dots he eats.").InGroup("Colors"),
            ParamSpec.Color("scared", "Scared ghosts", "#2040ff", "Color of the ghosts while they run from him.").InGroup("Colors"),
            EffectSupport.Background("#000004", "Color of the maze floor."),
            EffectSupport.Speed(1.0, "How fast the chase runs.")
        };
        class Cfg : CellCfg { public int[] Pac, Dots, Scared, Bg; public List<int[]> Ghosts; public double Speed, Pos, Power, Flash; public bool[] Eaten; public double[] GhostPos; }
        public override string Id { get { return "pacman"; } }
        // shown as "Muncher": it was "Pac-Man", a trademark of its owner, which the project does not use as
        // a name. The id "pacman" (and this class's name) stay, so saved profiles still find the effect.
        public override string Name { get { return "Muncher"; } }
        public override string Description { get { return "The yellow muncher eats his way through rows of dots with ghosts on his heels - until a power pellet turns them blue and they run."; } }
        public override ParamSpec[] Params { get { return _params; } }

        /// <summary>
        /// Where step s of the way through the maze is: along the rows, back and forth. The step
        /// from the last cell back to the first is a jump at its end: the way stands on the last cell for it. On a board of
        /// an odd number of rows the last row ends at the right (it runs left to right as the first does), and the step
        /// glided from there back across the whole row to the first cell - the muncher and the ghosts swept the bottom row
        /// right to left in a tick's time; with an even number of rows the last cell is above the first, and nothing moved
        /// across in that step anyway.
        /// </summary>
        static void Cell(double s, int w, int h, out double x, out double y)
        {
            int total = w * h; s -= Math.Floor(s / total) * total;
            int i = (int)s; double f = s - i; int row = i / w, col = i % w;
            double x0 = row % 2 == 0 ? col : w - 1 - col; int next = (i + 1) % total, nrow = next / w, ncol = next % w;
            if (next == 0) { x = x0; y = row; return; }
            double x1 = nrow % 2 == 0 ? ncol : w - 1 - ncol;
            x = x0 + (x1 - x0) * f; y = row + (nrow - row) * f;
        }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg(); EffectParams p = ctx.Params;
                c.Pac = p.Color("pac", "#ffe000"); c.Dots = p.Color("dots", "#6a5a3a"); c.Scared = p.Color("scared", "#2040ff"); c.Bg = p.Color("bg", "#000004");
                c.Ghosts = EffectSupport.Take(p.Colors("ghosts", new[] { "#ff2020", "#ff9ad0", "#30e0ff" }), MostGhosts);   // (a longer stored list still stops here)
                c.Speed = p.Num("speed", 1.0);
                c.Stamp(ctx); ctx.State.Extra = c;
            }
            c.Prepare(ctx);
            int w = c.Target.W, h = c.Target.H, total = w * h;
            if (c.Eaten == null || c.Eaten.Length != total)
            {
                c.Eaten = new bool[total]; c.Pos = total / 2; c.GhostPos = new double[c.Ghosts.Count];
                for (int g = 0; g < c.GhostPos.Length; g++) c.GhostPos[g] = c.Pos - 3 - 2.5 * g;
                Eat(c, total, (long)c.Pos);   // the dot he starts on
            }
            // the chase moves on in ticks of the layer's time (CellCfg.Ticks, GameTicks: a frame's
            // moves at 60 frames a second), the same at every frame rate, and every cell the muncher passes is eaten. It
            // moved on by the frames' time steps and ate the cell it stood on in each: above a cell a frame (speed 3.1 at 20
            // frames a second) it passed over dots and pellets - at speed 5 on the reference keyboard it cleared 6 boards a
            // minute and ate 27 pellets at 20 frames a second, 17 and 71 at 60 (now 17 and 71 at both)
            for (int n = c.Ticks(ctx, CellCfg.GameTicks); n > 0; n--) Tick(c, total, c.Speed / CellCfg.GameTicks);
            c.Target.Clear(c.Bg);
            for (int i = 0; i < total; i++)
            {
                if (c.Eaten[i]) continue;
                int row = i / w, x = row % 2 == 0 ? i % w : w - 1 - i % w;
                c.Target.Set(x, row, c.Dots, i % 23 == 11 ? 1.0 : 0.55);
            }
            if (c.Flash > 0) { for (int i = 0; i < total; i++) c.Target.Set(i % w, i / w, c.Pac, 0.5 + 0.5 * Math.Sin(c.Flash * 25)); }
            double px, py;
            for (int g = c.GhostPos.Length - 1; g >= 0; g--) { Cell(c.GhostPos[g], w, h, out px, out py); c.Target.Dot(px, py, c.Power > 0 ? c.Scared : c.Ghosts[g], 1); }
            Cell(c.Pos, w, h, out px, out py);
            c.Target.Dot(px, py, c.Pac, 0.7 + 0.3 * Math.Abs(Math.Sin(c.Pos * 2.2)));                        // the mouth opens and shuts
            // shown as it is: its melt of 60 a second went all the way at every frame rate up to 60
            SceneKit.Present(c.Target, ctx, false);
        }

        /// <summary>One tick of the chase, dt seconds at the game's pace: the board's flash, or the muncher and the ghosts moving on.</summary>
        static void Tick(Cfg c, int total, double dt)
        {
            if (c.Flash > 0) { c.Flash -= dt; if (c.Flash <= 0) { Array.Clear(c.Eaten, 0, total); Eat(c, total, (long)Math.Floor(c.Pos)); } return; }
            long from = (long)Math.Floor(c.Pos);
            c.Pos += dt * 6.5;
            for (long s = from + 1; s <= (long)Math.Floor(c.Pos); s++) Eat(c, total, s);                          // every cell he passes
            if (c.Power > 0) c.Power -= dt;
            for (int g = 0; g < c.GhostPos.Length; g++)
            {
                double want = c.Pos - 3 - 2.5 * g;
                if (c.Power > 0) c.GhostPos[g] -= dt * 3.5;                                                      // they run from him, back the way they came
                else c.GhostPos[g] += Math.Min(dt * 9, Math.Max(dt * 5, want - c.GhostPos[g]));                  // ...and catch up again afterwards
                if (c.GhostPos[g] > want) c.GhostPos[g] = want;
            }
            bool all = true; for (int i = 0; i < total; i++) if (!c.Eaten[i]) { all = false; break; }
            if (all) c.Flash = 1.2;
        }

        /// <summary>The muncher eats the dot of step s of his way, if it is still there; every twenty-third dot is a power pellet.</summary>
        static void Eat(Cfg c, int total, long s)
        {
            int at = (int)(((s % total) + total) % total);
            if (c.Eaten[at]) return;
            c.Eaten[at] = true;
            if (at % 23 == 11) c.Power = 3.5;
        }
    }

    /// <summary>
    /// Paddle ball: two paddles, one ball, no players - the ball gets faster with every return until one side misses. The
    /// court is the zone's picture, or the box of the cells its layer's mask covers.
    /// </summary>
    public class PongEffect : EffectBase, IRowsEffect, IOverKeys
    {
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Color("left", "Left paddle", "#00e5ff", "Color of the left paddle.").InGroup("Colors"),
            ParamSpec.Color("right", "Right paddle", "#ff2d95", "Color of the right paddle.").InGroup("Colors"),
            ParamSpec.Color("ball", "Ball", "#ffffff", "Color of the ball.").InGroup("Colors"),
            EffectSupport.Background("#000208", "Color of the court."),
            EffectSupport.Speed(1.0, "How fast the game is played."),
            SceneKit.Trail(0.4)
        };
        class Cfg : CellCfg
        {
            public int[] Left, Right, Ball, Bg; public double Speed, Trail, X, Y, Vx, Vy, Pl, Pr, Flash; public int Rally, MissAt, FlashSide; public bool Init;
            public int Bx, By, Bw, Bh;   // the court's box of cells (SceneKit.MaskBox): its first column and row, its width and height
        }
        public override string Id { get { return "pong"; } }
        // shown as "Paddle ball": it was "Pong", a trademark of its owner. The id "pong" (and this class's
        // name) stay, so saved profiles still find the effect.
        public override string Name { get { return "Paddle ball"; } }
        public override string Description { get { return "Two paddles and a ball play by themselves; the ball gets faster with every return until one side misses."; } }
        public override ParamSpec[] Params { get { return _params; } }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            Random rnd = ctx.State.Rnd;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg(); EffectParams p = ctx.Params;
                c.Left = p.Color("left", "#00e5ff"); c.Right = p.Color("right", "#ff2d95"); c.Ball = p.Color("ball", "#ffffff"); c.Bg = p.Color("bg", "#000208");
                c.Speed = p.Num("speed", 1.0); c.Trail = EffectSupport.Clamp(p.Num("trail", 0.4), 0, 1);
                c.Stamp(ctx); ctx.State.Extra = c;
            }
            c.Prepare(ctx);
            // the court is the box of the cells the layer covers
            // (SceneKit.MaskBox): the paddles stand on its first and last column, the ball turns beside them - on the main
            // keys of the reference keyboard the right paddle stood on the numpad's last column, out of sight. Without a mask
            // the box is the whole picture, as before. A new box - the mask or the picture changed - starts the game afresh
            int x0, y0, x1, y1;
            SceneKit.MaskBox(c.Target, ctx, out x0, out y0, out x1, out y1);
            int w = x1 - x0 + 1, h = y1 - y0 + 1;
            if (c.Init && (x0 != c.Bx || y0 != c.By || w != c.Bw || h != c.Bh)) c.Init = false;
            c.Bx = x0; c.By = y0; c.Bw = w; c.Bh = h;
            if (!c.Init) { c.Init = true; c.Target.Clear(c.Bg); c.X = (w - 1) * 0.5; c.Y = (h - 1) * 0.5; c.Vx = 7; c.Vy = 2.2; c.Pl = c.Pr = c.Y; c.MissAt = 4 + rnd.Next(7); Tick(c, w, h, 0, rnd); }
            // the game moves on in ticks of the layer's time (CellCfg.Ticks, GameTicks: a frame's
            // moves at 60 frames a second), the same at every frame rate: it moved on by the frames' time steps - the ball's
            // trail was stamped once a frame (a dotted line at 20 frames a second), and a return was taken on the frame that
            // found the ball at the paddle, with the paddle where it was then
            for (int n = c.Ticks(ctx, CellCfg.GameTicks); n > 0; n--) Tick(c, w, h, c.Speed / CellCfg.GameTicks, rnd);
            // shown as it is: its melt of 60 a second went all the way at every frame rate up to 60
            SceneKit.Present(c.Target, ctx, false);
        }

        /// <summary>One tick of the game, dt seconds at its pace: the ball, the paddles and the miss, stamped on the court with its trail.</summary>
        static void Tick(Cfg c, int w, int h, double dt, Random rnd)
        {
            if (c.Flash > 0) { c.Flash -= dt * 1.4; if (c.Flash <= 0) { c.X = (w - 1) * 0.5; c.Y = (h - 1) * 0.5; c.Vx = (c.FlashSide == 0 ? 7 : -7); c.Vy = (rnd.NextDouble() - 0.5) * 5; c.Rally = 0; c.MissAt = 4 + rnd.Next(7); } }
            else
            {
                c.X += c.Vx * dt;
                // a court one cell high - a matrix of one row - has no room for the ball to
                // move up and down: the ball stays on its row and the paddles with it (below), as Screensaver's block stands
                // on an axis it fills. Folded against 0 and h - 1 = 0 once each a tick, its Y kept its
                // sign and grew by Vy × dt a tick: the paddles followed it off the row and were gone within a second or
                // two, and the ball played on without them
                if (h > 1)
                {
                    c.Y += c.Vy * dt;
                    if (c.Y < 0) { c.Y = -c.Y; c.Vy = -c.Vy; } if (c.Y > h - 1) { c.Y = 2 * (h - 1) - c.Y; c.Vy = -c.Vy; }
                }
                else c.Y = 0;
                bool missing = c.Rally >= c.MissAt;
                // a paddle follows the ball when it comes its way - the one that is to miss is a moment too slow.
                // By time, the same share over the same time at every tick length: min(1, dt × 9) a
                // frame took 0.45 of the way in a frame of 20 a second, where the three frames of 60 in that time took 0.39
                double follow = EffectSupport.EaseShare(9, dt);
                if (c.Vx < 0) c.Pl += (c.Y - c.Pl + (missing ? 2.2 : 0)) * follow; else c.Pr += (c.Y - c.Pr + (missing ? -2.2 : 0)) * follow;
                if (c.X <= 1 && c.Vx < 0) { if (missing) { c.Flash = 1; c.FlashSide = 0; } else { c.X = 1; c.Vx = -c.Vx * 1.06; c.Vy += (c.Y - c.Pl) * 2 + (rnd.NextDouble() - 0.5) * 2; c.Rally++; } }
                if (c.X >= w - 2 && c.Vx > 0) { if (missing) { c.Flash = 1; c.FlashSide = 1; } else { c.X = w - 2; c.Vx = -c.Vx * 1.06; c.Vy += (c.Y - c.Pr) * 2 + (rnd.NextDouble() - 0.5) * 2; c.Rally++; } }
                c.Vy = EffectSupport.Clamp(c.Vy, -9, 9);
                if (h <= 1) { c.Vy = 0; c.Pl = 0; c.Pr = 0; }   // one row: the ball and the paddles stand on it (see above); the miss comes by the rally's count
            }
            c.Target.FadeTo(c.Bg, c.Trail <= 0 ? 0 : Math.Pow(0.002 + 0.25 * c.Trail, dt * 3));
            // the court's cells from its box's first column and row (Bx, By: 0 without a mask)
            for (int y = 0; y < h; y++)
            {
                c.Target.Set(c.Bx, c.By + y, c.Left, ColorMath.Clamp01(1.6 - Math.Abs(y - c.Pl)));
                c.Target.Set(c.Bx + w - 1, c.By + y, c.Right, ColorMath.Clamp01(1.6 - Math.Abs(y - c.Pr)));
                if (y % 2 == 0) c.Target.Set(c.Bx + w / 2, c.By + y, c.Ball, 0.10);                                  // the net
                if (c.Flash > 0) c.Target.Set(c.Bx + (c.FlashSide == 0 ? 0 : w - 1), c.By + y, c.Ball, c.Flash);     // the side that missed lights up
            }
            if (c.Flash <= 0) c.Target.Dot(c.Bx + c.X, c.By + c.Y, c.Ball, 1);
        }
    }

    /// <summary>Invaders: rows of invaders march from side to side and come a row closer at every turn, while the cannon below picks them off one by one.</summary>
    public class InvadersEffect : EffectBase, IRowsEffect, IOverKeys
    {
        // a color per row of invaders, at most this many: the list editor stops here - it took 16, and the
        // ninth and later colors were dropped without a word. There are half as many rows of invaders as the zone has
        // rows (three on a six-row keyboard; a taller grid has more, and they go round the list), so the description
        // says whose color is whose: a fourth color shows nowhere on such a keyboard.
        const int MostColors = 8;
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Colors("colors", "Colors", new[] { "#40ff80", "#00e5ff", "#ff2d95" }, "The colors of the rows of invaders, from the top (at most eight).").InGroup("Colors").UpTo(MostColors),
            ParamSpec.Color("cannon", "Cannon", "#ffffff", "Color of the cannon and its shots.").InGroup("Colors"),
            EffectSupport.Background("#000104", "Color of space."),
            EffectSupport.Speed(1.0, "How fast the game runs.")
        };
        class Cfg : CellCfg { public List<int[]> Colors; public int[] Cannon, Bg; public double Speed, ShotX, ShotY, CannonX, Boom, BoomX, BoomY, Over, Reload; public bool[] Alive; public int Ox, Oy, Dir, Cols, Rows, Step; public bool Shot; }
        public override string Id { get { return "invaders"; } }
        public override string Name { get { return "Invaders"; } }
        public override string Description { get { return "Rows of invaders march from side to side, a row closer at every turn, while the cannon below picks them off one by one."; } }
        public override ParamSpec[] Params { get { return _params; } }

        static void Wave(Cfg c, int w, int h)
        {
            c.Cols = Math.Max(2, (w - 4) / 2); c.Rows = Math.Max(1, h / 2);
            if (c.Alive == null || c.Alive.Length != c.Cols * c.Rows) c.Alive = new bool[c.Cols * c.Rows];   // the same array for every wave
            for (int i = 0; i < c.Alive.Length; i++) c.Alive[i] = true;
            c.Ox = 0; c.Oy = 0; c.Dir = 1; c.Shot = false;
        }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg(); EffectParams p = ctx.Params;
                c.Colors = EffectSupport.Take(p.Colors("colors", new[] { "#40ff80", "#00e5ff", "#ff2d95" }), MostColors);   // (a longer stored list still stops here)
                c.Cannon = p.Color("cannon", "#ffffff"); c.Bg = p.Color("bg", "#000104"); c.Speed = p.Num("speed", 1.0);
                c.Stamp(ctx); ctx.State.Extra = c;
            }
            c.Prepare(ctx);
            int w = c.Target.W, h = c.Target.H;
            if (c.Alive == null) { Wave(c, w, h); c.CannonX = w / 2; Formation(c); Tick(c, w, h, 0, ctx.T); }
            // the game moves on in ticks of the layer's time (CellCfg.Ticks, GameTicks: a frame's
            // moves at 60 frames a second), the same at every frame rate, and the invaders' formation melts in from the
            // moment it changed (a step of the march, a hit, a new wave). It moved on by the frames' time steps, and the whole
            // picture melted by min(1, dt × 50) a frame: all at once at 20 frames a second, over two frames at 60
            for (int n = c.Ticks(ctx, CellCfg.GameTicks); n > 0; n--) Tick(c, w, h, 1 / CellCfg.GameTicks, c.TickAt());
            Canvas frame = c.Melted(ctx, 50);
            // the shot, the boom, the cannon and the flash of a wave's end, where they are at this moment (they move by time)
            if (c.Shot) frame.Dot(c.ShotX, c.ShotY, c.Cannon, 0.9);
            if (c.Boom > 0) for (int yy = -1; yy <= 1; yy++) for (int xx = -1; xx <= 1; xx++) frame.Set((int)c.BoomX + xx, (int)c.BoomY + yy, c.Cannon, c.Boom * (xx == 0 && yy == 0 ? 1 : 0.45));
            frame.Dot(c.CannonX, h - 1, c.Cannon, 1);
            if (c.Over > 0) for (int i = 0; i < w * h; i++) frame.Set(i % w, i / w, c.Cannon, 0.25 * c.Over);
            SceneKit.Present(frame, ctx, false);
        }

        /// <summary>The invaders as they stand (Target): they wave their arms as they march.</summary>
        static void Formation(Cfg c)
        {
            c.Target.Clear(c.Bg);
            for (int i = 0; i < c.Alive.Length; i++)
                if (c.Alive[i]) c.Target.Set(c.Ox + (i % c.Cols) * 2, c.Oy + i / c.Cols, c.Colors[(i / c.Cols) % c.Colors.Count], (c.Step + i) % 2 == 0 ? 1.0 : 0.6);
        }

        /// <summary>One tick of the game (`seconds` long, at the moment `at`): the march, the cannon, its shot and the flash of a wave's end.</summary>
        static void Tick(Cfg c, int w, int h, double seconds, double at)
        {
            double dt = seconds * c.Speed;   // the tick at the game's pace
            if (c.Over > 0)
            {
                c.Over -= dt;
                if (c.Over <= 0) { c.MeltTo(at, 50); Wave(c, w, h); Formation(c); }
            }
            else
            {
                // the fewer are left, the faster they march - at the game's pace, as the cannon, its shot and the flash
                // move: the march alone did not follow Speed, so a slow game landed every
                // wave in 9 s with 1 to 3 of 18 invaders hit and a fast one cleared every wave (measured on the reference
                // keyboard at speed 0.25 and 4)
                int left = 0; for (int i = 0; i < c.Alive.Length; i++) if (c.Alive[i]) left++;
                for (int n = c.Due(seconds, at, (0.10 + 0.35 * left / Math.Max(1, c.Alive.Length)) / c.Speed); n > 0; n--)
                {
                    c.BeforeStep(50);
                    c.Step++;
                    int minC = c.Cols, maxC = -1, maxR = -1;
                    for (int i = 0; i < c.Alive.Length; i++) if (c.Alive[i]) { minC = Math.Min(minC, i % c.Cols); maxC = Math.Max(maxC, i % c.Cols); maxR = Math.Max(maxR, i / c.Cols); }
                    if (maxC < 0) { c.Over = 1.2; break; }
                    int nx = c.Ox + c.Dir;
                    if (nx + minC * 2 < 0 || nx + maxC * 2 > w - 1) { c.Dir = -c.Dir; c.Oy++; if (c.Oy + maxR >= h - 1) { c.Over = 1.2; Formation(c); break; } }
                    else c.Ox = nx;
                    Formation(c);
                }
                // the cannon moves under the nearest living column and fires when it is there
                int target = -1; double best = 1e9;
                for (int i = 0; i < c.Alive.Length; i++) if (c.Alive[i]) { double d = Math.Abs(c.Ox + (i % c.Cols) * 2 - c.CannonX); if (d < best) { best = d; target = c.Ox + (i % c.Cols) * 2; } }
                if (target >= 0) c.CannonX += Math.Max(-dt * 9, Math.Min(dt * 9, target - c.CannonX));
                if (c.Reload > 0) c.Reload -= dt;
                // the cannon takes its time to load (0.9 s a shot at speed 1). Measured at speed 1 over ten
                // minutes, the same at 20 and at 60 frames a second: on the reference keyboard's 17 x 6 a wave lasts 8.0 to
                // 9.8 s and the cannon hits 5 to 10 of its 18 invaders before they land; on a 16 x 16 grid 19.6 to 20.4 s and
                // 8 to 11 of 48; a small grid is often cleared (8 x 8: 47 of 56 waves, 8 x 4: every wave, in 3.6 to 3.7 s)
                bool fired = false;
                if (!c.Shot && c.Reload <= 0 && target >= 0 && best < 0.6) { c.Shot = true; c.ShotX = Math.Round(c.CannonX); c.ShotY = h - 2; c.Reload = 0.9; fired = true; }
                if (c.Shot)
                {
                    // the shot is tested on the row it is on - and on every row it passed
                    // over since the last tick (a shot just fired: since the cannon's row), from the nearest: it was tested on
                    // the row it was on in each frame, and the hits depended on the frame rate - at 20 frames a second an 8 x 8
                    // grid was cleared 3 times in 59 waves (47 in 55 at 60), and from more than a row a frame (a speed above a
                    // sixteenth of the frame rate) the shot passed over invaders
                    int sx = (int)c.ShotX, from = fired ? h - 1 : (int)Math.Round(c.ShotY);
                    c.ShotY -= dt * 16;
                    int to = (int)Math.Round(c.ShotY);
                    for (int sy = Math.Max(to, from - 1); sy >= to && c.Shot; sy--)
                        for (int i = 0; i < c.Alive.Length; i++)
                            if (c.Alive[i] && c.Ox + (i % c.Cols) * 2 == sx && c.Oy + i / c.Cols == sy)
                            {
                                c.MeltTo(at, 50);
                                c.Alive[i] = false; c.Shot = false; c.Boom = 1; c.BoomX = sx; c.BoomY = sy;
                                Formation(c);
                                break;
                            }
                    if (c.ShotY < -1) c.Shot = false;
                }
            }
            if (c.Boom > 0) c.Boom -= dt * 4;
        }
    }

    /// <summary>Pixel icons: little pictures drawn in LEDs - a beating heart, a smiley, a star, a note, an invader - take turns on the zone.</summary>
    public class PixelIconsEffect : EffectBase, IRowsEffect
    {
        static readonly string[][] Icons =
        {
            new[] { ".11..11.", "11111111", "11111111", ".111111.", "..1111..", "...11..." },   // heart
            new[] { ".111111.", "1.1..1.1", "1......1", "1.1..1.1", "1..11..1", ".111111." },   // smiley
            new[] { "...11...", "11111111", ".111111.", "..1111..", ".11..11.", "11....11" },   // star
            new[] { "...1111.", "...1..1.", "...1..1.", ".111.111", "1111.111", ".11...11" },   // notes
            new[] { "..1..1..", ".111111.", "11.11.11", "11111111", ".1....1.", "1.1..1.1" }    // invader
        };
        static readonly string[] Sets = { "all", "heart", "smiley", "star", "notes", "invader" };
        static readonly string[] SetLabels = { "All, one after another", "Heart", "Smiley", "Star", "Notes", "Invader" };
        static readonly ParamSpec[] _params =
        {
            // one color a picture (Render: Colors[picture % count]) - a sixth never showed
            ParamSpec.Colors("colors", "Colors", new[] { "#ff2050", "#ffd500", "#ffe680", "#00e5ff", "#40ff80" }, "The colors of the pictures, one per picture.").InGroup("Colors").UpTo(Icons.Length),
            EffectSupport.Background("#020208", "Color around the picture."),
            ParamSpec.Enum("icon", "Picture", "all", Sets, SetLabels, "Which picture is shown.").InGroup("Shape"),
            ParamSpec.Number("seconds", "Seconds per picture", 3.5, 1, 20, 0.5, "s", "How long a picture stays before the next one comes.").InGroup("Motion").When("icon", "all"),
            ParamSpec.Number("pulse", "Pulse", 0.35, 0, 1, 0.01, "", "How strongly the picture beats like a heart.").InGroup("Motion")
        };
        class Cfg : CellCfg
        {
            public List<int[]> Colors; public int[] Bg; public double Seconds, Pulse; public int Fixed;

            /// <summary>The picture at a moment of the layer (CellCfg.MeltThrough): the round's picture, beating from when it came.</summary>
            protected override void PaintAt(double moment)
            {
                int w = Target.W, h = Target.H;
                int which = Fixed >= 0 ? Fixed : (int)Math.Floor(Math.Abs(moment) / Seconds) % Icons.Length;
                string[] icon = Icons[which];
                int[] col = Colors[which % Colors.Count];
                double shown = Fixed >= 0 ? moment : moment - Math.Floor(moment / Seconds) * Seconds;   // seconds since this picture came (the pulse beats from there)
                double beat = shown * BeatsPerSecond - Math.Floor(shown * BeatsPerSecond), k = 1 - Pulse * (0.5 - 0.5 * Math.Cos(Math.Min(1.0, beat * 2.5) * 2 * Math.PI)) * 0.8;   // lub-dub: a quick dip and back, then rest
                Target.Clear(Bg);
                int ox = (w - 8) / 2, oy = (h - icon.Length) / 2;
                for (int y = 0; y < icon.Length; y++)
                    for (int x = 0; x < 8; x++)
                    {
                        if (icon[y][x] != '1') continue;
                        // a picture that is taller or wider than the cells there are is squeezed onto them rather than cut off
                        int tx = w >= 8 ? ox + x : x * w / 8, ty = h >= icon.Length ? oy + y : y * h / icon.Length;
                        Target.Set(tx, ty, col, k);
                    }
            }
        }
        public override string Id { get { return "pixelIcons"; } }
        public override string Name { get { return "Pixel icons"; } }
        // LEDs and "the zone": the icons are drawn on a matrix as well as on a keyboard (IRowsEffect)
        public override string Description { get { return "Little pictures drawn in LEDs - a beating heart, a smiley, a star, notes, an invader - take turns on the zone."; } }
        public override ParamSpec[] Params { get { return _params; } }

        /// <summary>How often the picture beats (the pulse's lub-dub, then rest).</summary>
        const double BeatsPerSecond = 1.15;

        /// <summary>
        /// One pass: the whole round of pictures ("all": five pictures, "seconds" each). It was one picture
        /// of the round, but a trigger starts every pass from T = 0 (and a sequence step starts its effect there too), so
        /// "N times" showed the heart N times and the other four never. A single chosen picture never gives way to another -
        /// Render then ignores "seconds", which still set the pass of a trigger's "once" and of a sequence step - so its
        /// pass is one beat of the pulse, and with no pulse the picture stands still: no natural pass (0; the triggers
        /// then take their default). The pulse beats from each picture's start, so the round is a
        /// loop: it beat on a clock of its own, and a round of 17.5 s (the defaults) ended an eighth of a beat in - every
        /// new pass of a trigger began with a jump in brightness.
        /// </summary>
        public override double CycleSeconds(EffectParams p, ZoneInfo zone)
        {
            if (Array.IndexOf(Sets, p.Enum("icon", "all", Sets)) - 1 < 0) return Icons.Length * p.Num("seconds", 3.5);
            return EffectSupport.Clamp(p.Num("pulse", 0.35), 0, 1) > 0 ? 1.0 / BeatsPerSecond : 0;
        }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg(); EffectParams p = ctx.Params;
                c.Colors = EffectSupport.Take(p.Colors("colors", new[] { "#ff2050", "#ffd500", "#ffe680", "#00e5ff", "#40ff80" }), Icons.Length);   // (a longer stored list still stops here)
                c.Bg = p.Color("bg", "#020208"); c.Seconds = p.Num("seconds", 3.5); c.Pulse = EffectSupport.Clamp(p.Num("pulse", 0.35), 0, 1);
                c.Fixed = Array.IndexOf(Sets, p.Enum("icon", "all", Sets)) - 1;
                c.Stamp(ctx); ctx.State.Extra = c;
            }
            c.Prepare(ctx);
            // the picture is a function of the time: it melts through a fixed grid of moments, the
            // same at every frame rate. By min(1, dt × 7) a frame, from the frame's picture, it took 0.35 of the way in a
            // frame of 20 a second where the three frames of 60 in that time took 0.31
            c.MeltThrough(ctx, 7);
            c.Show(ctx, 7, false);
        }
    }

    /// <summary>
    /// Screensaver: a block drifts across the zone, bounces off the edges and takes a new color with every bounce - and the
    /// whole zone cheers when it hits a corner. With a mask the zone is the box of the
    /// cells the layer covers.
    /// </summary>
    public class DvdEffect : EffectBase, IRowsEffect, IOverKeys
    {
        static readonly string[] Palette = { "#ff2d95", "#00e5ff", "#ffd500", "#40ff80", "#b14cff", "#ff7a00" };   // the spec's default colors, and the fallback when a layer has none
        static readonly ParamSpec[] _params =
        {
            SceneKit.Colors(Palette),
            EffectSupport.Background("#000000", "Color of the screen."),
            EffectSupport.Speed(1.0, "How fast the block drifts."),
            SceneKit.Trail(0.3)
        };
        class Cfg : CellCfg
        {
            public List<int[]> Colors; public int[] Bg; public double Speed, Trail, X, Y, Vx, Vy, Cheer; public int Hits; public bool Init;
            public int Bx, By, Bw, Bh;   // the box of cells it drifts in (SceneKit.MaskBox): its first column and row, its width and height
        }
        public override string Id { get { return "dvd"; } }
        public override string Name { get { return "Screensaver"; } }
        public override string Description { get { return "A block drifts over the device and takes a new color with every bounce off an edge - and the device cheers when it hits a corner."; } }
        public override ParamSpec[] Params { get { return _params; } }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg(); EffectParams p = ctx.Params;
                c.Colors = EffectSupport.Take(p.Colors("colors", Palette), ParamSpec.MaxColors);
                c.Bg = p.Color("bg", "#000000"); c.Speed = p.Num("speed", 1.0); c.Trail = EffectSupport.Clamp(p.Num("trail", 0.3), 0, 1);
                c.Stamp(ctx); ctx.State.Extra = c;
            }
            c.Prepare(ctx);
            // the block drifts in the box of the cells the layer covers
            // (SceneKit.MaskBox) and bounces off its edges, the edges the layer shows: on the main keys of the reference
            // keyboard it went on to the numpad's far side, out of sight, and came back late. Without a mask the box is the
            // whole picture, as before. A new box - the mask or the picture changed - starts the block afresh in it
            int x0, y0, x1, y1;
            SceneKit.MaskBox(c.Target, ctx, out x0, out y0, out x1, out y1);
            int w = x1 - x0 + 1, h = y1 - y0 + 1;
            if (c.Init && (x0 != c.Bx || y0 != c.By || w != c.Bw || h != c.Bh)) c.Init = false;
            c.Bx = x0; c.By = y0; c.Bw = w; c.Bh = h;
            if (!c.Init) { c.Init = true; c.Target.Clear(c.Bg); c.X = (w - Math.Min(4, w)) * 0.5; c.Y = (h - Math.Min(2, h)) * 0.5; c.Vx = 3.1; c.Vy = 1.3; Tick(c, w, h, 0, ctx.T); }
            // the block moves on in ticks of the layer's time (CellCfg.Ticks, GameTicks: a frame's
            // move at 60 frames a second), the same at every frame rate: it moved on by the frames' time steps - its trail
            // was stamped once a frame (dots at 20 frames a second), and a corner was both edges met in one frame, a window
            // three times as wide at 20 frames a second as at 60
            for (int n = c.Ticks(ctx, CellCfg.GameTicks); n > 0; n--) Tick(c, w, h, c.Speed / CellCfg.GameTicks, c.TickAt());
            // shown as it is: its melt of 60 a second went all the way at every frame rate up to 60
            SceneKit.Present(c.Target, ctx, false);
        }

        /// <summary>One tick of the block (dt seconds at its pace, at the moment `at`), stamped on the screen with its trail: w × h = its box (from Bx, By).</summary>
        static void Tick(Cfg c, int w, int h, double dt, double at)
        {
            int bw = Math.Min(4, w), bh = Math.Min(2, h);
            bool hx = false, hy = false;
            // an axis on which the block fills the whole picture (a grid four cells wide, two high)
            // has no room to drift: the block stands there. It bounced there in every frame - a new color at the frame
            // rate, and on a grid four wide a corner and its cheer again and again.
            if (w > bw)
            {
                c.X += c.Vx * dt;
                if (c.X < 0) { c.X = -c.X; c.Vx = -c.Vx; hx = true; } if (c.X > w - bw) { c.X = 2 * (w - bw) - c.X; c.Vx = -c.Vx; hx = true; }
            }
            else c.X = 0;
            if (h > bh)
            {
                c.Y += c.Vy * dt;
                if (c.Y < 0) { c.Y = -c.Y; c.Vy = -c.Vy; hy = true; } if (c.Y > h - bh) { c.Y = Math.Max(0, 2 * (h - bh) - c.Y); c.Vy = -c.Vy; hy = true; }
            }
            else c.Y = 0;
            if (hx || hy) c.Hits++;
            if (hx && hy) c.Cheer = 1;                                                                        // both edges in the same tick: the corner
            if (c.Cheer > 0) c.Cheer -= dt * 0.9;
            c.Target.FadeTo(c.Bg, c.Trail <= 0 ? 0 : Math.Pow(0.002 + 0.3 * c.Trail, dt * 3));
            int[] col = c.Colors[c.Hits % c.Colors.Count];
            for (int yy = 0; yy < bh; yy++) for (int xx = 0; xx < bw; xx++) c.Target.Dot(c.Bx + c.X + xx, c.By + c.Y + yy, col, 1);
            if (c.Cheer > 0) for (int i = 0; i < w * h; i++) c.Target.Set(c.Bx + i % w, c.By + i / w, c.Colors[(i + (int)(at * 12)) % c.Colors.Count], c.Cheer * 0.8);
        }
    }

    /// <summary>Heart monitor: a green trace is drawn across the zone again and again, beat after beat, with the dark gap of an old monitor running ahead of it.</summary>
    public class EcgEffect : EffectBase, IRowsEffect, IOverKeys
    {
        static readonly ParamSpec[] _params =
        {
            SceneKit.Color("#30ff70"),
            EffectSupport.Background("#000a04", "Color of the monitor's screen."),
            ParamSpec.Number("bpm", "Beats per minute", 72, 30, 180, 1, "bpm", "How fast the heart beats.").InGroup("Motion"),   // (the unit Heartbeat's beats show)
            ParamSpec.Number("sweep", "Seconds per sweep", 3.0, 1, 10, 0.1, "s", "How long the trace takes to cross the device once.").InGroup("Motion"),
            ParamSpec.Number("afterglow", "Afterglow", 0.6, 0, 1, 0.01, "", "How long the trace keeps glowing behind the point that draws it.").InGroup("Shape")
        };
        class Cfg : CellCfg { public int[] Trace, Bg; public double Bpm, Sweep, Glow, LastX, LastY; public bool Init; }
        /// <summary>The trace's points a second (CellCfg.Ticks): the spike lasts about a hundredth of a second.</summary>
        const double TracePoints = 240;
        public override string Id { get { return "ecg"; } }
        public override string Name { get { return "Heart monitor"; } }
        public override string Description { get { return "The trace of a heart monitor is drawn across the device beat after beat, with the dark gap of an old screen running ahead of it."; } }
        public override ParamSpec[] Params { get { return _params; } }

        /// <summary>
        /// The point is where it was, at the same moment of a beat, once a whole number of
        /// sweeps is a whole number of beats: the least common multiple of the sweep and 60 / bpm (15 s at the defaults:
        /// five sweeps, eighteen beats). The settings come in steps of 0.1 s and of one beat a minute, so the multiple is
        /// counted in 1 / (10 × bpm) s; a value off those steps (a hand-edited profile) has no exact one: no pass. A new
        /// pass starts on an empty screen, as the layer does.
        /// </summary>
        public override double CycleSeconds(EffectParams p, ZoneInfo zone)
        {
            double sweep = p.Num("sweep", 3.0), bpm = p.Num("bpm", 72);
            long s = (long)Math.Round(sweep * 10), b = (long)Math.Round(bpm);
            if (s <= 0 || b <= 0 || Math.Abs(sweep * 10 - s) > 1e-6 || Math.Abs(bpm - b) > 1e-6) return 0;
            long across = s * b, beat = 600, g = across, r = beat;   // a sweep and a beat in those units
            while (r != 0) { long rest = g % r; g = r; r = rest; }
            return across / g * beat / (10.0 * b);
        }

        /// <summary>Height of the trace (0 = the baseline, 1 = the tip of the spike) at a point of the beat (0..1).</summary>
        static double Wave(double ph)
        {
            double v = 0.12 * Math.Exp(-Math.Pow((ph - 0.18) / 0.035, 2));              // P
            v -= 0.18 * Math.Exp(-Math.Pow((ph - 0.335) / 0.012, 2));                  // Q
            v += 1.00 * Math.Exp(-Math.Pow((ph - 0.36) / 0.014, 2));                   // R
            v -= 0.28 * Math.Exp(-Math.Pow((ph - 0.385) / 0.013, 2));                  // S
            v += 0.22 * Math.Exp(-Math.Pow((ph - 0.58) / 0.05, 2));                    // T
            return v;
        }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg(); EffectParams p = ctx.Params;
                c.Trace = p.Color("color", "#30ff70"); c.Bg = p.Color("bg", "#000a04");
                c.Bpm = p.Num("bpm", 72); c.Sweep = p.Num("sweep", 3.0); c.Glow = EffectSupport.Clamp(p.Num("afterglow", 0.6), 0, 1);
                c.Stamp(ctx); ctx.State.Extra = c;
            }
            c.Prepare(ctx);
            int w = c.Target.W, h = c.Target.H;
            if (!c.Init) { c.Init = true; c.Target.Clear(c.Bg); c.LastX = -1; Trace(c, ctx.T, 0, w, h); }
            // the trace between the last frame and this one follows the wave through the time between
            // them, not a straight line between the two frames' points: the spike, a hundredth of a second long, was missed
            // by most frames at 20 a second and drawn at 60 - the monitor looked different at every frame rate.
            // Its points are the moments of a fixed grid (CellCfg.Ticks, 240 a second), each fading
            // what was drawn before it: the glow faded once a frame, so the part drawn since the frame before was fresh at 20
            // frames a second where at 60 it had faded for up to two frames, and the points were the frame's time cut in even
            // parts - other moments at every frame rate
            for (int n = c.Ticks(ctx, TracePoints); n > 0; n--) Trace(c, c.TickAt(), 1 / TracePoints, w, h);
            // shown as it is: its melt of 60 a second went all the way at every frame rate up to 60
            SceneKit.Present(c.Target, ctx, false);
        }

        /// <summary>The trace on to its point at the moment t, dt seconds after the one before: the glow fades, the line is drawn, the gap runs ahead.</summary>
        static void Trace(Cfg c, double t, double dt, int w, int h)
        {
            c.Target.FadeTo(c.Bg, Math.Pow(0.0005 + 0.6 * c.Glow, dt * 1.2));
            double x, y;
            Point(c, t, w, h, out x, out y);
            if (c.LastX >= 0 && x >= c.LastX && x - c.LastX < 3)
            {
                int steps = 1 + (int)(Math.Max(Math.Abs(x - c.LastX), Math.Abs(y - c.LastY)) * 3);                     // the line from where the point was, so that the spike has no holes
                for (int s = 1; s <= steps; s++) { double f = s / (double)steps; c.Target.Dot(c.LastX + (x - c.LastX) * f - 0.5, c.LastY + (y - c.LastY) * f, c.Trace, 1); }
            }
            else c.Target.Dot(x - 0.5, y, c.Trace, 1);
            c.LastX = x; c.LastY = y;
            // the dark gap ahead of the point: two columns, and never the column the point draws in -
            // on a screen of one or two columns the gap took them all, and the trace was never seen
            int gap = Math.Min(2, w - 1);
            for (int g = 1; g <= gap; g++) { int gx = ((int)x + g) % w; for (int yy = 0; yy < h; yy++) c.Target.Set(gx, yy, c.Bg, 1); }
        }

        /// <summary>Where the trace's point is at a moment: it starts in the middle of the screen at the tip of a beat, so that even a single light sees it at once.</summary>
        static void Point(Cfg c, double t, int w, int h, out double x, out double y)
        {
            x = SceneKit.Fract(0.5 + t / c.Sweep) * w;
            double beat = SceneKit.Fract(0.36 + t * c.Bpm / 60.0);
            y = (h - 1) * 0.62 - Wave(beat) * (h - 1) * 0.6; if (y < 0) y = 0;
        }
    }

    /// <summary>Morse code: a text of your own runs across the zone in dots and dashes, the way a signal lamp would send it (a single light blinks it as the lamp).</summary>
    public class MorseEffect : EffectBase, IContentPass
    {
        static readonly Dictionary<char, string> Code = new Dictionary<char, string>
        {
            {'A',".-"},{'B',"-..."},{'C',"-.-."},{'D',"-.."},{'E',"."},{'F',"..-."},{'G',"--."},{'H',"...."},{'I',".."},{'J',".---"},{'K',"-.-"},{'L',".-.."},{'M',"--"},
            {'N',"-."},{'O',"---"},{'P',".--."},{'Q',"--.-"},{'R',".-."},{'S',"..."},{'T',"-"},{'U',"..-"},{'V',"...-"},{'W',".--"},{'X',"-..-"},{'Y',"-.--"},{'Z',"--.."},
            {'0',"-----"},{'1',".----"},{'2',"..---"},{'3',"...--"},{'4',"....-"},{'5',"....."},{'6',"-...."},{'7',"--..."},{'8',"---.."},{'9',"----."}
        };
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Text("text", "Text", "SOS", "The text to send: letters and digits.").InGroup("Shape"),
            SceneKit.Color("#ffd27a"),
            EffectSupport.Background("#030200", "Color between the signals."),
            EffectSupport.Speed(1.0, "How fast the signals run across the device."),
            ParamSpec.Number("unit", "Dot width", 0.035, 0.015, 0.1, 0.005, "", "How wide a dot is, as a share of the device's width (a dash is three dots wide).").InGroup("Shape").OnRow()
        };
        class Cfg : EffectConfig { public int[] Col, Bg; public double Speed, Unit; public bool[] Tape; }
        public override string Id { get { return "morse"; } }
        public override string Name { get { return "Morse code"; } }
        public override string Description { get { return "A text of your own runs across the device in dots and dashes, as a signal lamp would send it."; } }
        public override ParamSpec[] Params { get { return _params; } }

        /// <summary>
        /// The whole tape - the text and the pause after it - has run past every LED once: 6 units a
        /// second × speed. The effect had no pass, so a trigger's "once" stopped in the middle of "SOS" after 5 s and a
        /// longer text never finished. The user's text is content (IContentPass): it is sent to
        /// its end however long it is - a pass of an animation counts only up to 30 s.
        /// </summary>
        public override double CycleSeconds(EffectParams p, ZoneInfo zone) { return Build(p.Str("text", "SOS")).Length / (6.0 * p.Num("speed", 1.0)); }

        /// <summary>
        /// The tape of a text: its signals and gaps, a unit each. A letter is read as Scrolling text
        /// draws it (Font3x5.Normalize): a capital, and a letter with a mark as its base letter. The text was only
        /// upper-cased, and Ç Ğ İ Ö Ş Ü, ı and â î û - none of them in the code - were sent as word gaps: "GÜNAYDIN" lost its
        /// U, and a text of Turkish letters alone sent the single dot of an empty tape.
        /// </summary>
        static bool[] Build(string text)
        {
            var tape = new List<bool>();
            foreach (char raw in text ?? "")
            {
                string code;
                if (!Code.TryGetValue(Font3x5.Normalize(raw), out code)) { for (int i = 0; i < 4; i++) tape.Add(false); continue; }   // a word gap (7 units with the letter gap around it)
                foreach (char s in code) { for (int i = 0; i < (s == '-' ? 3 : 1); i++) tape.Add(true); tape.Add(false); }
                tape.Add(false); tape.Add(false);                                                                // the letter gap: 3 units
            }
            if (tape.Count == 0 || !tape.Contains(true)) return new[] { true, false, false, false };
            for (int i = 0; i < 7; i++) tape.Add(false);                                                          // a pause before the text starts again
            return tape.ToArray();
        }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg(); EffectParams p = ctx.Params;
                c.Col = p.Color("color", "#ffd27a"); c.Bg = p.Color("bg", "#030200"); c.Speed = p.Num("speed", 1.0); c.Unit = p.Num("unit", 0.035);
                c.Tape = Build(p.Str("text", "SOS"));
                c.Stamp(ctx); ctx.State.Extra = c;
            }
            int n = c.Tape.Length;
            double shift = ctx.T * c.Speed * 6;                                                                   // units per second
            LedPoint[] leds = SceneKit.SceneLeds(ctx);   // a strip's LEDs by their place along it
            for (int i = 0; i < leds.Length; i++)
            {
                // the first signal of the text is in the middle of the zone at the start and runs off to the left
                double u = (leds[i].X - 0.5) / c.Unit + shift;
                int k = (int)Math.Floor(u); k = ((k % n) + n) % n;
                double f = u - Math.Floor(u), edge = ColorMath.Clamp01(Math.Min(f, 1 - f) * 8);                  // units melt into each other only where the signal changes
                bool on = c.Tape[k], prev = c.Tape[(k + n - 1) % n], next = c.Tape[(k + 1) % n];
                double lvl = on ? ((f < 0.5 ? prev : next) ? 1 : 0.5 + 0.5 * edge) : ((f < 0.5 ? prev : next) ? 0.5 - 0.5 * edge : 0);
                ColorMath.Mix(ctx.Rgb, i * 3, c.Bg, c.Col, lvl);
            }
        }
    }

    // ---------------------------------------------------------------------------------------------- the keys answer

    // The four effects below keep what the typing built - the paint, the bolts, the drops, the bars -
    // in a Live object beside their parameter cache in EffectState.Extra, and the compositor keeps their state through a
    // parameter edit (IKeepsStateOnEdit), as Key glow does: they kept it in the cache itself, and moving any slider wiped
    // the painted keyboard, the running bolts and drops and the bars. ("only what starts after the
    // edit takes the new settings" was written here, and is not what they do.) What they keep is what the typing made:
    // the paint and its colors, a bolt's path, a drop's place, speed and color, a bar's height and its peak light. The
    // settings of the look are read in every frame and apply to what is under way as well, from the frame after the edit:
    // the paint's fade, a bolt's color, width and life, the drops' gravity, the bars' colors, peak color and fall.

    /// <summary>
    /// Key lightning: every key you press is struck by a bolt that leaps over from the key you pressed before - or, when
    /// there is none to leap from (the first press; the same key, or one next to it, again), strikes in from the edge of
    /// the keyboard farther from the key. The first bolt leapt from the middle of the keyboard, a place nobody
    /// had pressed, and a key pressed again got a bolt from itself to itself: nothing but that key lit - the user took the
    /// effect for Key glow with a flash at its first press.
    /// </summary>
    public class KeyLightningEffect : EffectBase, IInputEffect, IPerKeyEffect, IOverlayEffect, IKeepsStateOnEdit, IOverKeys, IUpgradesParams
    {
        static readonly ParamSpec[] _params =
        {
            EffectSupport.OneColorOrMore("Colors", "#9ad0ff", "Colors of the bolts: each key you press takes the next one."),
            ParamSpec.Number("life", "Bolt life", 0.45, 0.1, 2, 0.05, "s", "How long a bolt stays before it has faded.").InGroup("Motion"),
            ParamSpec.Number("width", "Bolt width", 0.06, 0.02, 0.2, 0.005, "", "How thick a bolt is.").InGroup("Shape"),
            ParamSpec.Number("jitter", "Jaggedness", 0.5, 0, 1, 0.01, "", "How crooked a bolt is.").InGroup("Shape")
        };
        /// <summary>A bolt's points: its two ends and the bends between them.</summary>
        const int Parts = 6;
        /// <summary>The most bolts at once: the oldest gives way to a new one.</summary>
        const int MostBolts = 24;
        class Bolt { public readonly double[] X = new double[Parts + 1], Y = new double[Parts + 1]; public double Age; public int Number; }
        class Cfg : EffectConfig { public List<int[]> Colors; public double Life, Width, Jitter, Aspect, MinLeap; }
        /// <summary>
        /// What the typing built: the running bolts and where the last one struck (HasLast: a key was pressed since the
        /// layer started). Every bolt there can be is made with it - a faded one waits in Spare for
        /// the next press: a new bolt and its two arrays at every press were 200 bytes a press in the frames.
        /// </summary>
        sealed class Live
        {
            public Cfg Cfg; public bool HasLast; public double LastX, LastY; public int Struck;
            public readonly List<Bolt> Bolts = new List<Bolt>(MostBolts + 1), Spare = NewSpares();
            static List<Bolt> NewSpares() { var l = new List<Bolt>(MostBolts + 1); for (int i = 0; i <= MostBolts; i++) l.Add(new Bolt()); return l; }
        }
        public override string Id { get { return "keyLightning"; } }
        public override string Name { get { return "Key lightning"; } }
        public override string Category { get { return "Reactive"; } }
        public override string Description { get { return "Every key you press is struck by a bolt of lightning from the key before."; } }
        public override ParamSpec[] Params { get { return _params; } }
        public void Upgrade(Dictionary<string, object> p) { EffectSupport.ColorToColors(p); }

        public override void Render(RenderContext ctx)
        {
            Live live = ctx.State.Extra as Live;
            if (live == null) { live = new Live(); ctx.State.Extra = live; }
            Cfg c = live.Cfg;
            Random rnd = ctx.State.Rnd;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg(); EffectParams p = ctx.Params;
                c.Colors = EffectSupport.Take(p.Colors("colors", new[] { "#9ad0ff" }), ParamSpec.MaxColors); c.Life = p.Num("life", 0.45); c.Width = p.Num("width", 0.06);
                c.Jitter = EffectSupport.Clamp(p.Num("jitter", 0.5), 0, 1); c.Aspect = EffectSupport.AspectX(ctx.Zone);
                c.MinLeap = EffectSupport.KeyPitch(ctx.Zone) * 1.5;   // a leap shorter than a key and a half is no bolt to see
                c.Stamp(ctx); live.Cfg = c;
            }
            InputFrame input = ctx.Input;
            if (input != null)
                for (int e = 0; e < input.Count; e++)
                {
                    if (!input.Down[e]) continue;
                    double tx = input.X[e], ty = input.Y[e], fx, fy;   // where the bolt strikes, and where it comes from
                    double lx = (tx - live.LastX) * c.Aspect, ly = ty - live.LastY;
                    if (live.HasLast && Math.Sqrt(lx * lx + ly * ly) >= c.MinLeap) { fx = live.LastX; fy = live.LastY; }
                    else
                    {
                        // nothing to leap from: in from the top or the bottom edge, whichever is farther, a little aslant
                        fx = tx + (rnd.NextDouble() - 0.5) * 0.2 / c.Aspect;
                        fy = ty < 0.5 ? 1.0 : 0.0;
                    }
                    // a waiting bolt (there is always one: the bolts and the spares are MostBolts + 1)
                    Bolt b = live.Spare[live.Spare.Count - 1];
                    live.Spare.RemoveAt(live.Spare.Count - 1);
                    b.Age = 0; b.Number = live.Struck++;
                    for (int s = 0; s <= Parts; s++)
                    {
                        double f = s / (double)Parts, bend = s == 0 || s == Parts ? 0 : (rnd.NextDouble() - 0.5) * 0.28 * c.Jitter;
                        b.X[s] = fx + (tx - fx) * f + bend / c.Aspect; b.Y[s] = fy + (ty - fy) * f + bend;
                    }
                    live.Bolts.Add(b);
                    if (live.Bolts.Count > MostBolts) { live.Spare.Add(live.Bolts[0]); live.Bolts.RemoveAt(0); }
                    live.LastX = tx; live.LastY = ty; live.HasLast = true;
                }
            double dt = SceneKit.Dt(ctx);
            List<Bolt> bolts = live.Bolts;
            for (int k = bolts.Count - 1; k >= 0; k--) { bolts[k].Age += dt; if (bolts[k].Age >= c.Life) { live.Spare.Add(bolts[k]); bolts.RemoveAt(k); } }
            LedPoint[] leds = ctx.Leds;
            for (int i = 0; i < leds.Length; i++)
            {
                double best = 0; int number = 0;   // the brightest bolt at the LED, and which it is
                foreach (Bolt b in bolts)
                {
                    double fade = 1 - b.Age / c.Life; fade *= fade;
                    for (int s = 0; s + 1 < b.X.Length; s++)
                    {
                        double ax = b.X[s] * c.Aspect, ay = b.Y[s], vx = b.X[s + 1] * c.Aspect - ax, vy = b.Y[s + 1] - ay, wx = leds[i].X * c.Aspect - ax, wy = leds[i].Y - ay;
                        double vv = vx * vx + vy * vy, u = vv <= 0 ? 0 : ColorMath.Clamp01((wx * vx + wy * vy) / vv);
                        double dx = wx - vx * u, dy = wy - vy * u, d = Math.Sqrt(dx * dx + dy * dy) / c.Width;
                        if (d < 1 && (1 - d) * fade > best) { best = (1 - d) * fade; number = b.Number; }
                    }
                }
                double white = ColorMath.Clamp01(best * 2 - 1);                                                   // the heart of the bolt is white-hot
                int[] col = EffectSupport.InTurn(c.Colors, number);
                SceneKit.Put(ctx.Rgb, i, (col[0] + (255 - col[0]) * white) * best, (col[1] + (255 - col[1]) * white) * best, (col[2] + (255 - col[2]) * white) * best);
            }
        }
    }

    /// <summary>Key paint: every key you press takes the next color of the list and keeps it - typing paints the keyboard, and the paint fades only slowly.</summary>
    public class KeyPaintEffect : EffectBase, IInputEffect, IPerKeyEffect, IOverlayEffect, IKeepsStateOnEdit
    {
        static readonly string[] Palette = { "#ff2d95", "#ffd500", "#00e5ff", "#7a3cff", "#40ff80" };   // the spec's default colors, and the fallback when a layer has none
        static readonly ParamSpec[] _params =
        {
            SceneKit.Colors(Palette),
            ParamSpec.Number("fade", "Fade-out time", 20, 0, 120, 1, "s", "How long the paint takes to fade away (0 = it stays).").InGroup("Motion"),   // (a fade away, as Key glow's)
            ParamSpec.Number("spill", "Spill", 0.35, 0, 1, 0.01, "", "How much of the paint runs onto the keys next to the one pressed.").InGroup("Shape")
        };
        class Cfg : EffectConfig { public List<int[]> Colors; public double Fade, Spill, Aspect; }
        /// <summary>What the typing built: the paint on every LED and the next color of the list.</summary>
        sealed class Live { public Cfg Cfg; public double[] Paint; public int Next; }
        public override string Id { get { return "keyPaint"; } }
        public override string Name { get { return "Key paint"; } }
        public override string Category { get { return "Reactive"; } }
        public override string Description { get { return "Every key you press takes the next color of the list and keeps it: typing paints the keyboard, and the paint fades only slowly."; } }
        public override ParamSpec[] Params { get { return _params; } }

        public override void Render(RenderContext ctx)
        {
            Live live = ctx.State.Extra as Live;
            if (live == null) { live = new Live(); ctx.State.Extra = live; }
            Cfg c = live.Cfg;
            LedPoint[] leds = ctx.Leds;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg(); EffectParams p = ctx.Params;
                c.Colors = EffectSupport.Take(p.Colors("colors", Palette), ParamSpec.MaxColors);
                c.Fade = p.Num("fade", 20); c.Spill = EffectSupport.Clamp(p.Num("spill", 0.35), 0, 1); c.Aspect = EffectSupport.AspectX(ctx.Zone);
                c.Stamp(ctx); live.Cfg = c;
            }
            if (live.Paint == null || live.Paint.Length != leds.Length * 3) live.Paint = new double[leds.Length * 3];   // sized by the LEDs it paints (IKeepsStateOnEdit)
            double[] paint = live.Paint;
            double keep = c.Fade <= 0 ? 1 : Math.Exp(-SceneKit.Dt(ctx) * 3.0 / c.Fade), reach = EffectSupport.KeyPitch(ctx.Zone) * 1.6;
            for (int i = 0; i < paint.Length; i++) paint[i] *= keep;
            InputFrame input = ctx.Input;
            if (input != null)
                for (int e = 0; e < input.Count; e++)
                {
                    if (!input.Down[e]) continue;
                    int[] col = c.Colors[live.Next++ % c.Colors.Count];
                    for (int i = 0; i < leds.Length; i++)
                    {
                        double d = InputFrame.SegmentDistance(leds[i].X * c.Aspect, leds[i].Y, input.X[e] * c.Aspect, input.Y[e], input.HalfW[e] * c.Aspect) / reach;
                        double k = d < 0.3 ? 1 : (d < 1 ? c.Spill * (1 - d) : 0);
                        if (k <= 0) continue;
                        int o = i * 3;
                        paint[o] += (col[0] - paint[o]) * k; paint[o + 1] += (col[1] - paint[o + 1]) * k; paint[o + 2] += (col[2] - paint[o + 2]) * k;
                    }
                }
            for (int i = 0; i < leds.Length; i++) SceneKit.Put(ctx.Rgb, i, paint[i * 3], paint[i * 3 + 1], paint[i * 3 + 2]);
        }
    }

    /// <summary>Key drops: a drop lets go of every key you press, falls to the bottom row and splashes there.</summary>
    public class KeyDropsEffect : EffectBase, IInputEffect, IPerKeyEffect, IOverlayEffect, IKeepsStateOnEdit, IOverKeys
    {
        static readonly ParamSpec[] _params =
        {
            SceneKit.Colors(new[] { "#60d0ff", "#2080ff", "#c0f0ff" }),
            ParamSpec.Number("gravity", "Gravity", 1.0, 0.2, 4, 0.05, "×", "How fast the drops fall.").InGroup("Motion"),
            ParamSpec.Number("splash", "Splash", 0.6, 0, 1, 0.01, "", "How big the splash at the bottom is.").InGroup("Shape")
        };
        class Drop { public double X, Y, Vx, Vy, Life; public int[] Col; public bool Bit; }
        class Cfg : EffectConfig { public List<int[]> Colors; public double Gravity, Splash, Aspect; }
        /// <summary>The most drops and bits in the air at once, and the most in the air when a press still lets a drop go.</summary>
        const int MostDrops = 120, MostPressed = 80;
        /// <summary>
        /// What the typing built: the drops and bits in the air (each with its color) and the next color of the list.
        /// Every drop there can be is made with it - one that has landed or burnt out waits in Spare
        /// (Take): a new drop at every press and every bit of a splash were up to 216 bytes a press in the frames.
        /// </summary>
        sealed class Live
        {
            public Cfg Cfg; public readonly List<Drop> Drops = new List<Drop>(MostDrops + 1), Spare = NewSpares(); public int Next;
            static List<Drop> NewSpares() { var l = new List<Drop>(MostDrops + 1); for (int i = 0; i <= MostDrops; i++) l.Add(new Drop()); return l; }

            /// <summary>A waiting drop, still and not a bit (there is always one: with the drop that lands while its splash is made, the drops in the air are at most MostDrops).</summary>
            public Drop Take()
            {
                Drop d = Spare[Spare.Count - 1];
                Spare.RemoveAt(Spare.Count - 1);
                d.Vx = 0; d.Bit = false;
                return d;
            }
        }
        public override string Id { get { return "keyDrops"; } }
        public override string Name { get { return "Key drops"; } }
        public override string Category { get { return "Reactive"; } }
        public override string Description { get { return "A drop lets go of every key you press, falls to the bottom row and splashes there."; } }
        public override ParamSpec[] Params { get { return _params; } }

        public override void Render(RenderContext ctx)
        {
            Live live = ctx.State.Extra as Live;
            if (live == null) { live = new Live(); ctx.State.Extra = live; }
            Cfg c = live.Cfg;
            Random rnd = ctx.State.Rnd;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg(); EffectParams p = ctx.Params;
                c.Colors = EffectSupport.Take(p.Colors("colors", new[] { "#60d0ff", "#2080ff", "#c0f0ff" }), ParamSpec.MaxColors);
                c.Gravity = p.Num("gravity", 1.0); c.Splash = EffectSupport.Clamp(p.Num("splash", 0.6), 0, 1); c.Aspect = EffectSupport.AspectX(ctx.Zone);
                c.Stamp(ctx); live.Cfg = c;
            }
            List<Drop> drops = live.Drops;
            InputFrame input = ctx.Input;
            if (input != null)
                for (int e = 0; e < input.Count; e++)
                {
                    if (!input.Down[e] || drops.Count > MostPressed) continue;
                    Drop d = live.Take(); d.X = input.X[e]; d.Y = input.Y[e]; d.Vy = 0.1; d.Life = 1; d.Col = c.Colors[live.Next++ % c.Colors.Count]; drops.Add(d);
                }
            double dt = SceneKit.Dt(ctx);
            for (int k = drops.Count - 1; k >= 0; k--)
            {
                Drop d = drops[k];
                d.Vy += 2.6 * c.Gravity * dt; d.X += d.Vx * dt; d.Y += d.Vy * dt;
                if (d.Bit) { d.Life -= dt * 2.2; if (d.Life <= 0 || d.Y > 1.1) { drops.RemoveAt(k); live.Spare.Add(d); } continue; }
                if (d.Y < 0.97) continue;
                drops.RemoveAt(k);                                                                                // it lands: a few bits fly up and to the sides
                int bits = (int)Math.Round(c.Splash * 5);
                for (int s = 0; s < bits && drops.Count < MostDrops; s++)
                {
                    Drop b = live.Take(); b.Bit = true; b.Life = 1; b.Col = d.Col; b.X = d.X; b.Y = 0.95;
                    b.Vx = (rnd.NextDouble() - 0.5) * 0.5 * (0.4 + c.Splash); b.Vy = -(0.35 + rnd.NextDouble() * 0.5) * Math.Min(1.6, d.Vy) * (0.4 + c.Splash);
                    drops.Add(b);
                }
                live.Spare.Add(d);   // (after its splash: the bits took its color, place and speed)
            }
            double reach = EffectSupport.KeyPitch(ctx.Zone) * 0.9;
            LedPoint[] leds = ctx.Leds;
            for (int i = 0; i < leds.Length; i++)
            {
                double r = 0, g = 0, b = 0;
                foreach (Drop d in drops)
                {
                    double dx = (leds[i].X - d.X) * c.Aspect, dy = leds[i].Y - d.Y;
                    if (!d.Bit && dy < 0 && dy > -0.3 * Math.Min(1.0, d.Vy)) dy *= 0.35;                          // a falling drop is drawn out upward into a streak
                    double dist = Math.Sqrt(dx * dx + dy * dy) / (d.Bit ? reach * 0.7 : reach);
                    if (dist >= 1) continue;
                    double lvl = (1 - dist) * d.Life;
                    r += d.Col[0] * lvl; g += d.Col[1] * lvl; b += d.Col[2] * lvl;
                }
                SceneKit.Put(ctx.Rgb, i, r, g, b);
            }
        }
    }

    /// <summary>Key equalizer: the column of every key you press jumps up like the bar of a level meter and falls back, with a peak light that lingers above it.</summary>
    public class KeyEqualizerEffect : EffectBase, IInputEffect, IPerKeyEffect, IOverlayEffect, IKeepsStateOnEdit, IOverKeys
    {
        static readonly ParamSpec[] _params =
        {
            SceneKit.Colors(new[] { "#40ff80", "#ffd500", "#ff2d2d" }),
            ParamSpec.Color("peak", "Peak color", "#ffffff", "Color of the peak light that lingers above a bar.").InGroup("Colors"),
            ParamSpec.Number("fall", "Fall speed", 1.0, 0.2, 4, 0.05, "×", "How fast the bars fall back.").InGroup("Motion"),
            ParamSpec.Number("spread", "Spread", 0.5, 0, 1, 0.01, "", "How much the columns next to the pressed one jump along.").InGroup("Shape")
        };
        class Cfg : EffectConfig { public List<int[]> Colors; public int[] Peak; public double Fall, Spread; }
        /// <summary>What the typing built: every column's bar and peak light (as many columns as the zone has, AutoColumns).</summary>
        sealed class Live { public Cfg Cfg; public double[] Level, Cap; }
        public override string Id { get { return "keyEqualizer"; } }
        public override string Name { get { return "Key equalizer"; } }
        public override string Category { get { return "Reactive"; } }
        public override string Description { get { return "The column of every key you press jumps up like the bar of a level meter and falls back, a peak light lingering above it."; } }
        public override ParamSpec[] Params { get { return _params; } }

        // one column per key column of the zone (EffectSupport.AutoColumns: 17 on the reference
        // keyboard; the constant this was, 18, was its width in key units while its places were measured with every
        // row 1 high)

        public override void Render(RenderContext ctx)
        {
            Live live = ctx.State.Extra as Live;
            if (live == null) { live = new Live(); ctx.State.Extra = live; }
            Cfg c = live.Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg(); EffectParams p = ctx.Params;
                c.Colors = EffectSupport.Take(p.Colors("colors", new[] { "#40ff80", "#ffd500", "#ff2d2d" }), ParamSpec.MaxColors);
                c.Peak = p.Color("peak", "#ffffff"); c.Fall = p.Num("fall", 1.0); c.Spread = EffectSupport.Clamp(p.Num("spread", 0.5), 0, 1);
                c.Stamp(ctx); live.Cfg = c;
            }
            int columns = Math.Max(1, EffectSupport.AutoColumns(ctx.Zone, ctx.Leds));
            if (live.Level == null || live.Level.Length != columns) { live.Level = new double[columns]; live.Cap = new double[columns]; }   // sized by the zone's columns (IKeepsStateOnEdit)
            double[] level = live.Level, capAt = live.Cap;
            InputFrame input = ctx.Input;
            if (input != null)
                for (int e = 0; e < input.Count; e++)
                {
                    if (!input.Down[e]) continue;
                    int col = (int)EffectSupport.Clamp(input.X[e] * columns, 0, columns - 1);
                    for (int k = -2; k <= 2; k++)
                    {
                        int x = col + k; if (x < 0 || x >= columns) continue;
                        double lvl = k == 0 ? 1.0 : c.Spread * (k == 1 || k == -1 ? 0.7 : 0.4);
                        if (lvl > level[x]) level[x] = lvl;
                    }
                }
            double dt = SceneKit.Dt(ctx);
            for (int x = 0; x < columns; x++)
            {
                level[x] = Math.Max(0, level[x] - dt * 1.5 * c.Fall);
                capAt[x] = Math.Max(level[x], capAt[x] - dt * 0.45 * c.Fall);                                     // the peak light falls more slowly than its bar
            }
            // the bars stand up the keyboard's rows: an effect that takes keys is given a keyboard
            // alone (Capabilities.NeedsKeys; the front-edge deck, DeckScenes, is a keyboard too), and the branches it had
            // for a zone that is not 2-D - left from when it asked for the device's kind - were never reached
            LedPoint[] leds = ctx.Leds;
            for (int i = 0; i < leds.Length; i++)
            {
                int x = (int)EffectSupport.Clamp(leds[i].X * columns, 0, columns - 1);
                double up = 1 - leds[i].Y;                                                                        // 0 at the bottom row .. 1 at the top
                double lit = ColorMath.Clamp01((level[x] - up) * 6 + 0.5);
                double cr, cg, cb; SceneKit.FromList(c.Colors, up * 0.999 * (c.Colors.Count - 1) / c.Colors.Count, out cr, out cg, out cb);
                double cap = capAt[x] <= 0.02 ? 0 : ColorMath.Clamp01(1 - Math.Abs(capAt[x] - up - 0.08) * 7);
                SceneKit.Put(ctx.Rgb, i, cr * lit + c.Peak[0] * cap, cg * lit + c.Peak[1] * cap, cb * lit + c.Peak[2] * cap);
            }
        }
    }
}
