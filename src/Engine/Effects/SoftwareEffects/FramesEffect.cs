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
    /// Frame-by-frame animation. Params: frames = [ { duration: ms, fade: bool, bg: "#rrggbb", map: { idHex: "#rrggbb" } }, ... ],
    /// speed. Parsed frames are cached in State.Extra. A frame with fade = true blends linearly into the next one.
    /// </summary>
    public class FramesEffect : EffectBase, IContentPass
    {

        /// <summary>
        /// The shortest frame: one picture of the render loop at its highest rate, 60 a second (1000 / 60 = 16.7 ms),
        /// rounded up so that at that rate no frame is shorter than a picture and none is skipped. It was 50 ms (20 a
        /// second) at first, from the days of a slower loop: a GIF of 20 ms frames played 2.5 times too slowly.
        /// At a lower frame rate (Settings) a frame shorter than one picture may be skipped - the loop draws what is
        /// due when it draws.
        /// </summary>
        public const double MinFrameMs = 17;

        /// <summary>
        /// The longest frame, a minute: the frame editor's limit (FrameEditor's duration box), and
        /// the most a frame lasts in playback whatever its saved duration says.
        /// </summary>
        public const double MaxFrameMs = 60000;

        /// <summary>A frame's duration where none is given, or one that is no number.</summary>
        const double DefaultFrameMs = 500;

        static readonly ParamSpec[] _params =
        {
            // per-LED: the frame editor paints every zone, not only keyboards
            ParamSpec.Frames("frames", "Frames", "The frames, edited in the frame editor."),
            EffectSupport.Speed(1.0, "Playback speed multiplier (2 = twice as fast).")
        };

        /// <summary>One parsed frame (ParseFrames: its duration within MinFrameMs..MaxFrameMs).</summary>
        public class Frame
        {
            public double DurationMs = DefaultFrameMs;
            public bool Fade;
            public int[] Bg = { 0, 0, 0 };
            public Dictionary<int, int[]> Map = new Dictionary<int, int[]>();
        }

        class Cfg : EffectConfig { public List<Frame> Frames; public double Speed, TotalMs; }

        public override string Id { get { return "frames"; } }
        public override string Name { get { return "Frame animation"; } }
        public override string Category { get { return "Custom"; } }
        public override string Description { get { return "Plays your own hand-painted frames one after another, with optional cross-fades."; } }
        public override ParamSpec[] Params { get { return _params; } }

        /// <summary>
        /// Parses the JSON-shaped frame list; malformed entries are skipped, never thrown. A frame's
        /// duration is read as a layer's numbers are (EffectParams.NumberOf: no number, "NaN" or an infinity = 500 ms) and
        /// kept within MinFrameMs..MaxFrameMs: a hand-edited or imported "NaN" made every sum NaN - the animation stood on
        /// its first frame and its pass (CycleSeconds) was NaN -, and a duration of 1e300 ms was taken as it was.
        /// </summary>
        public static List<Frame> ParseFrames(List<object> items)
        {
            var list = new List<Frame>();
            if (items == null) return list;
            foreach (object o in items)
            {
                var d = o as Dictionary<string, object>;
                if (d == null) continue;
                var f = new Frame();
                object v;
                if (d.TryGetValue("duration", out v)) f.DurationMs = EffectParams.NumberOf(v, DefaultFrameMs);
                f.DurationMs = Math.Max(MinFrameMs, Math.Min(MaxFrameMs, f.DurationMs));
                if (d.TryGetValue("fade", out v))
                {
                    if (v is bool) f.Fade = (bool)v;
                    else { string s = v as string; f.Fade = s == "true" || s == "1"; }
                }
                if (d.TryGetValue("bg", out v)) { int[] c = EffectParams.ParseHex(v as string); if (c != null) f.Bg = c; }
                if (d.TryGetValue("map", out v)) PictureEffect.ParseMap(v as Dictionary<string, object>, f.Map);
                list.Add(f);
            }
            return list;
        }

        /// <summary>
        /// One run through the frames. The user's own frames are content (IContentPass): a
        /// trigger's "once" plays all of them however long they last - a pass of an animation counts only up to 30 s.
        /// </summary>
        public override double CycleSeconds(EffectParams p, ZoneInfo zone)
        {
            double ms = 0;
            foreach (Frame f in ParseFrames(p.List("frames"))) ms += f.DurationMs;   // (each within MinFrameMs..MaxFrameMs: ParseFrames)
            return ms / 1000.0 / p.Num("speed", 1.0);
        }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg();
                c.Frames = ParseFrames(ctx.Params.List("frames"));
                c.Speed = ctx.Params.Num("speed", 1.0);
                c.TotalMs = 0;
                foreach (Frame f in c.Frames) c.TotalMs += f.DurationMs;
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            byte[] rgb = ctx.Rgb;
            LedPoint[] leds = ctx.Leds;
            int count = c.Frames.Count;
            if (count == 0)   // (with a frame there is time: each lasts MinFrameMs at the least)
            {
                Array.Clear(rgb, 0, leds.Length * 3);
                return;
            }
            double pos = (ctx.T * 1000.0 * c.Speed) % c.TotalMs;   // never below 0: the layer clock starts at 0 and the speed's range keeps it above 0
            int idx = 0; double acc = 0, inFrame = 0;
            for (int i = 0; i < count; i++)
            {
                double dur = c.Frames[i].DurationMs;
                if (pos < acc + dur) { idx = i; inFrame = (pos - acc) / dur; break; }
                acc += dur;
            }
            Frame cur = c.Frames[idx];
            Frame next = c.Frames[(idx + 1) % count];
            double mix = cur.Fade ? inFrame : 0.0;
            for (int i = 0; i < leds.Length; i++)
            {
                int id = leds[i].Id;
                int[] a, b;
                if (!cur.Map.TryGetValue(id, out a)) a = cur.Bg;
                if (mix <= 0) { ColorMath.Set(rgb, i * 3, a, 1.0); continue; }
                if (!next.Map.TryGetValue(id, out b)) b = next.Bg;
                ColorMath.Mix(rgb, i * 3, a, b, mix);
            }
        }
    }
}
