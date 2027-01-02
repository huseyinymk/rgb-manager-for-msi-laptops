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
    /// A ball bounces around the zone and leaves a glowing trail that fades behind it, ricocheting off all four
    /// edges. Distinct from Comet (which travels on one axis): this one moves in 2-D and changes direction on
    /// every wall. State: A = [x, y, vx, vy] - the place in 0..1 of the LED extent and the direction -, B = the fading
    /// trail brightness of every LED (a single light: the flash of the last bounce). The walls are the outermost LEDs -
    /// the ones its layer covers -, not the 0..1 edges of the zone: on a keyboard the top
    /// and bottom row centres sit half a row inside, and a ball turning beyond them vanished for a moment at every bounce
    /// (the same edge stall Comet and Collision had).
    /// </summary>
    public class BallEffect : EffectBase, IOverKeys, IUpgradesParams
    {
        static readonly ParamSpec[] _params =
        {
            EffectSupport.OneColorOrMore("Ball colors", "#ffffff", "Colors of the ball itself: it takes the next one each time it bounces."),
            ParamSpec.Color("trailColor", "Trail color", "#0080ff", "Color of the fading trail behind it.").InGroup("Colors"),
            EffectSupport.Background("#000000", "Color of the empty area."),
            EffectSupport.Speed(1.0, "How fast the ball travels."),
            // "on a keyboard": the size is a share of the zone - one key only where the zone is a
            // keyboard (the hint said "one key" on every zone, a strip's and a single light's too)
            ParamSpec.Number("size", "Ball size", 0.2, 0.05, 0.6, 0.01, "", "Soft radius of the ball (0.17 ≈ one key on a keyboard).").InGroup("Shape").OnRow(),
            ParamSpec.Number("trail", "Trail fade", 1.8, 0.2, 8, 0.1, "/s", "How quickly the trail fades (higher = shorter).").InGroup("Motion"),
            ParamSpec.Number("angle", "Start angle", 35, 5, 85, 1, "°", "Direction the ball starts in.").InGroup("Fine tuning")
        };

        class Cfg : EffectConfig
        {
            public List<int[]> Colors; public int[] Trail, Bg; public double Speed, Size, Fade, Angle, Aspect;
            public double VPace;   // the vertical pace against the horizontal one, in the zone's normalised units (see Render)
            public LedPoint[] Leds; public int[] Mask; public double MinX, MaxX, MinY, MaxY;   // LED extent (the walls), recomputed only when the LED set or the layer's mask changes
        }

        public override string Id { get { return "ball"; } }
        public override string Name { get { return "Bouncing ball"; } }
        public override string Description { get { return "A glowing ball bounces off the edges and leaves a fading trail."; } }
        public override ParamSpec[] Params { get { return _params; } }
        public void Upgrade(Dictionary<string, object> p) { EffectSupport.ColorToColors(p); }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg();
                EffectParams p = ctx.Params;
                c.Colors = EffectSupport.Take(p.Colors("colors", new[] { "#ffffff" }), ParamSpec.MaxColors);
                c.Trail = p.Color("trailColor", "#0080ff");
                c.Bg = p.Color("bg", "#000000");
                c.Speed = p.Num("speed", 1.0);
                c.Size = p.Num("size", 0.2);
                c.Fade = p.Num("trail", 1.8);
                c.Angle = p.Num("angle", 35);
                c.Aspect = EffectSupport.AspectX(ctx.Zone);
                // The ball crosses the height 1.7 times as fast (in 0..1 of it) as the width: tuned by eye on
                // the reference keyboard (EffectSupport.TunedAspect: 2.94 times as wide as it is tall as its package then
                // measured it, 3.01 since its places follow the real keyboard, the anchor followed), where the
                // ball moves up and down at about 0.6 of its sideways pace on the keys. The 1.7 was used on every zone:
                // on a square grid the ball raced up and down. It scales with the zone's shape now (EffectSupport.
                // ShapeScale), so every 2-D zone gets the physical pace of that keyboard - which keeps its 1.7 exactly. A
                // strip or a single light keeps 1.7: their LEDs lie on one line, the ball's height does not show there.
                c.VPace = 1.7 * EffectSupport.ShapeScale(ctx.Zone);
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            EffectState st = ctx.State;
            LedPoint[] leds = ctx.Leds;
            byte[] rgb = ctx.Rgb;
            int n = leds.Length;
            if (st.A == null || st.A.Length != 4)
            {
                double a = c.Angle * Math.PI / 180.0;
                st.A = new double[4];
                st.A[0] = 0.5; st.A[1] = 0.5;
                st.A[2] = Math.Cos(a); st.A[3] = Math.Sin(a);
            }
            if (st.B == null || st.B.Length != n) { st.B = new double[n]; if (n == 1) st.B[0] = 1; }   // a single light starts lit: the ball is thrown in
            if (!object.ReferenceEquals(c.Leds, leds) || !object.ReferenceEquals(c.Mask, ctx.Mask))
            {
                c.Leds = leds; c.Mask = ctx.Mask;
                // the walls are the outermost LEDs the layer covers (its mask), each way they
                // spread: the ball on the main keys bounced off the numpad's far side, out of sight -
                // each way they spread at least as wide as the ball (2 × Size, across in the zone's width:
                // Aspect): a narrower mask has the zone's walls that way, and its keys shine as the ball goes by
                EffectSupport.Extent(ctx, leds, false, out c.MinX, out c.MaxX, 2 * c.Size / c.Aspect);
                EffectSupport.Extent(ctx, leds, true, out c.MinY, out c.MaxY, 2 * c.Size);
            }

            double dt = ctx.Dt;
            double step = dt * c.Speed * 0.45;             // widths of the LED extent per second at speed 1 (A is in 0..1 of it)
            st.A[0] += st.A[2] * step;
            st.A[1] += st.A[3] * step * c.VPace;           // a wide zone: the height is crossed faster (see VPace)
            bool bouncedX = Fold(st.A, 0, 2), bouncedY = Fold(st.A, 1, 3);
            bool bounced = bouncedX || bouncedY;
            if (bounced) st.Tag++;   // the bounces so far: the next color
            int[] ball = EffectSupport.InTurn(c.Colors, st.Tag);

            // The trail fades by time: e^(-rate × dt) a frame, the same share over the same time at any
            // frame rate. It was 1 - rate × dt a frame, compounded: at a trail fade of 8 a quarter of a second
            // left 0.078 of the trail at 20 frames a second and 0.117 at 60, where e^-2 is 0.135.
            double decay = Math.Exp(-c.Fade * dt);
            if (n == 1)
            {
                // A single light: the ball is always on it (the walls are its one LED), and it showed the
                // ball's color for good. It flashes the ball's color at every bounce off a wall of the ball's box now,
                // and fades through the trail's color at the trail's pace, as the trail fades behind the ball.
                double f = st.B[0];
                f = bounced ? 1.0 : Math.Max(0, f - c.Fade * dt);
                st.B[0] = f;
                // the flash laid over the background at its level (ColorMath.Light),
                // as below
                ColorMath.Light(rgb, 0, c.Bg, (c.Trail[0] + (ball[0] - c.Trail[0]) * f) * f, (c.Trail[1] + (ball[1] - c.Trail[1]) * f) * f,
                    (c.Trail[2] + (ball[2] - c.Trail[2]) * f) * f, f);
                return;
            }
            double invSize = 1.0 / c.Size;
            // 0..1 of the extent → LED coordinates: the ball turns exactly on the outermost LEDs
            double bx = c.MinX + (c.MaxX - c.MinX) * st.A[0], by = c.MinY + (c.MaxY - c.MinY) * st.A[1];
            for (int i = 0; i < n; i++)
            {
                double dx = (leds[i].X - bx) * c.Aspect;    // physical distance: round on a wide zone
                double dy = leds[i].Y - by;
                double d = Math.Sqrt(dx * dx + dy * dy) * invSize;
                double hit = d < 1 ? (1 - d) : 0;
                double tr = st.B[i] * decay;
                if (hit > tr) tr = hit;
                st.B[i] = tr;
                // the trail color underneath, the ball color on top of the brightest core.
                // Laid over the background, which gives way under them (ColorMath.Light: the trail's and the core's
                // levels are what they cover) as Fireworks lays its sparks: they were added to it, so on a light background
                // the ball vanished and on a colored one it was brighter than its color; over black the same
                double core = hit;
                double glow = Math.Max(0, tr - core);
                ColorMath.Light(rgb, i * 3, c.Bg, c.Trail[0] * glow + ball[0] * core, c.Trail[1] * glow + ball[1] * core,
                    c.Trail[2] * glow + ball[2] * core, glow + core);
            }
        }

        /// <summary>
        /// The ball's place on one axis (a[place], in 0..1 of the LED extent) after a frame's
        /// move, folded back into 0..1 however far the move took it - the walls mirror it as often as it passed them, a
        /// triangle of period 2 -, and its direction there (a[dir]) turned when it comes back mirrored. true when it met a
        /// wall. It was mirrored once: a move longer than the extent - the height of a wide matrix, whose vertical pace grows
        /// with its width (VPace: 9 on a grid of 64 x 4), at the lowest frame rate (10 a second) and speed 5 - left it past the
        /// other wall, and the next frames took it farther out for good (its place reached 33.6 in 20 s, the
        /// ball seen in 1 of 201 frames).
        /// </summary>
        static bool Fold(double[] a, int place, int dir)
        {
            double x = a[place];
            if (!(x < 0 || x > 1)) return false;
            if (x >= -1 && x <= 2)
            {
                // one wall: mirrored once, as it always was (the same numbers, so a zone's pictures stay as they were)
                a[place] = x < 0 ? -x : 2.0 - x;
                a[dir] = -a[dir];
                return true;
            }
            double m = x % 2.0; if (m < 0) m += 2.0;   // where it is on the period of 2: 0..1 as it went (an even count of walls), 1..2 mirrored
            if (m > 1) { a[place] = 2.0 - m; a[dir] = -a[dir]; }
            else a[place] = m;
            return true;
        }
    }
}
