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
    /// A meteor shower: several shooting stars cross the zone diagonally, each a bright head with a fading tail,
    /// spawning at random times and lanes. Distinct from the single Comet — many, diagonal, unsynchronised.
    /// Made for a keyboard or a matrix, where the slant shows; it is offered on every zone: on a strip, whose LEDs lie
    /// on one line, a meteor shows where its track crosses that line, and a single light lights up whenever one passes
    /// it. State per meteor: A = the head's place along x (below 0 = not in yet), B = lane (entry y), C = speed.
    /// </summary>
    public class MeteorEffect : EffectBase, IOverKeys, IUpgradesParams
    {
        static readonly ParamSpec[] _params =
        {
            EffectSupport.OneColorOrMore("Colors", "#8ad0ff", "Colors of the meteors and their tails: each new meteor takes the next one."),
            EffectSupport.Background("#02030a", "Color of the night sky."),
            EffectSupport.Speed(1.0, "How fast the meteors streak across."),
            ParamSpec.Number("count", "Meteors", 5, 1, 16, 1, "", "How many meteors are falling at once.").InGroup("Shape"),
            ParamSpec.Number("tail", "Tail length", 0.35, 0.05, 1, 0.01, "", "Length of the glowing tail.").InGroup("Shape"),
            ParamSpec.Number("slant", "Slant", 0.5, -1.5, 1.5, 0.05, "", "Diagonal steepness (0 = horizontal, + = downward).").InGroup("Shape"),
            ParamSpec.Number("headWhite", "Head glow", 0.7, 0, 1, 0.05, "", "How much white is mixed into the bright head.").InGroup("Colors")
        };

        class Cfg : EffectConfig { public List<int[]> Colors; public int[] Bg; public double Speed, Tail, Slant, White, InvNorm, Width; public int Count; }

        public override string Id { get { return "meteor"; } }
        public override string Name { get { return "Meteor shower"; } }
        public override string Description { get { return "Shooting stars streak across the device leaving glowing tails."; } }
        public override ParamSpec[] Params { get { return _params; } }
        public void Upgrade(Dictionary<string, object> p) { EffectSupport.ColorToColors(p); }

        static void Spawn(EffectState st, Cfg c, int i, bool initial)
        {
            st.A[i] = initial ? st.Rnd.NextDouble() * 1.6 - 0.4 : -0.2 - st.Rnd.NextDouble() * 0.9;   // head x (< 0 = not entered yet)
            // lane chosen so the slanted track actually crosses the visible area
            double lo = Math.Min(0, -c.Slant), hi = Math.Max(0, -c.Slant);
            st.B[i] = lo - 0.15 + st.Rnd.NextDouble() * (hi - lo + 1.3);
            st.C[i] = 0.7 + st.Rnd.NextDouble() * 0.8;           // per-meteor speed
            st.C[st.A.Length + i] = st.Tag++;                    // its number, for its color
        }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg();
                EffectParams p = ctx.Params;
                c.Colors = EffectSupport.Take(p.Colors("colors", new[] { "#8ad0ff" }), ParamSpec.MaxColors);
                c.Bg = p.Color("bg", "#02030a");
                c.Speed = p.Num("speed", 1.0);
                c.Tail = p.Num("tail", 0.35);
                c.Slant = p.Num("slant", 0.5);
                c.White = EffectSupport.Clamp(p.Num("headWhite", 0.7), 0, 1);
                c.Count = p.Int("count", 5);
                c.InvNorm = 1.0 / Math.Sqrt(1 + c.Slant * c.Slant);
                c.Width = EffectSupport.KeyPitch(ctx.Zone) * 0.95;   // a track at least one key wide
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            EffectState st = ctx.State;
            int n = c.Count;
            if (st.A == null || st.A.Length != n)
            {
                st.A = new double[n]; st.B = new double[n]; st.C = new double[2 * n];
                for (int i = 0; i < n; i++) Spawn(st, c, i, true);
            }
            double dt = ctx.Dt;
            // advance each meteor's own phase; A holds the head's place along x: a replacement starts at -0.2 .. -1.1
            // (Spawn), the layer's first ones anywhere from -0.4 to 1.2 (some of them over the zone already); a meteor is
            // drawn from -0.3 on and is replaced once it is past max(1.4, 1.05 + Tail)
            for (int i = 0; i < n; i++)
            {
                st.A[i] += dt * c.Speed * st.C[i] * 0.6;
                // a meteor is replaced once its TAIL has left too: a tail longer than 0.35 was still over the zone at 1.4 and vanished with the head's respawn
                if (st.A[i] > Math.Max(1.4, 1.05 + c.Tail)) Spawn(st, c, i, false);
            }
            LedPoint[] leds = ctx.Leds;
            byte[] rgb = ctx.Rgb;
            for (int j = 0; j < leds.Length; j++)
            {
                // the meteors' light and how much of the LED it covers, laid over
                // the sky at the end (ColorMath.Light) as Fireworks lays its sparks: it was added to the sky, so on a light
                // sky not one meteor showed and on a colored one a meteor was brighter than its color. Over black the
                // picture is the same.
                double r = 0, g = 0, b = 0, cover = 0;
                double lx = leds[j].X, ly = leds[j].Y;
                for (int i = 0; i < n; i++)
                {
                    double hx = st.A[i];
                    if (hx < -0.3) continue;
                    double hy = st.B[i] + hx * c.Slant;            // head y follows the track line y = B + slant·x
                    double dx = lx - hx;
                    double dyl = ly - hy;
                    // perpendicular distance to the track line (deviation = dy - slant·dx, normalised)
                    double perp = Math.Abs(dyl - dx * c.Slant) * c.InvNorm;
                    if (perp > c.Width) continue;
                    double along = -dx;                             // behind the head = positive
                    double edge = Math.Max(0, 1 - perp / c.Width);
                    double k = 0;
                    if (along >= 0 && along < c.Tail) k = (1 - along / c.Tail) * edge;
                    else if (along < 0 && along > -0.10) k = (along > -0.03 ? 1.0 : 1.0 - (-along - 0.03) / 0.07) * edge;   // the head, with a leading edge that glows up rather than switching on
                    if (k <= 0) continue;
                    double white = Math.Abs(along) < 0.045 ? c.White * (1.0 - Math.Abs(along) / 0.045) : 0;   // white-hot at the head, fading either way
                    // white MIXED into the color (col + (255 - col) × white), as the help
                    // says: 255 × white was added to it, past the mix (a head of #8ad0ff at the default 0.7 had a red of 255
                    // where the mix gives 219) - Matrix rain's head did the same
                    int[] col = EffectSupport.InTurn(c.Colors, (long)st.C[n + i]);
                    r += (col[0] + (255 - col[0]) * white) * k;
                    g += (col[1] + (255 - col[1]) * white) * k;
                    b += (col[2] + (255 - col[2]) * white) * k;
                    cover += k;
                }
                ColorMath.Light(rgb, j * 3, c.Bg, r, g, b, cover);
            }
        }
    }
}
