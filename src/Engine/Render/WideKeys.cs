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
using System.Runtime.CompilerServices;
using RgbManagerForMsiLaptops.Core;

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>
    /// An effect that draws things over the keys - a drop, a ring, a beam, a snake -, not one that
    /// colors each key by its place. A key lights when such a thing is anywhere over it. Every LED was one point, the middle of
    /// its key, which serves a letter key; a drop that fell past one end of the Enter key, or of a whole zone of a zone keyboard,
    /// left it dark. The compositor has such an effect draw the wide keys in several places (LedPoint.Parts) and shows of
    /// each the place where there is most to see (WideKeys). A line that sweeps across the zone measures from the key's edges
    /// itself (EffectSupport.LineOff).
    /// </summary>
    public interface IOverKeys : IEffect { }

    /// <summary>
    /// A zone's LEDs with the places of its wide keys behind them, as an IOverKeys effect gets them: the LEDs
    /// themselves come first, so an index that names a LED names the same one.
    /// </summary>
    public sealed class WideKeys
    {
        readonly int[] _first;      // per LED: where its places begin in _leds (_first[i + 1]: where they end)
        readonly LedPoint[] _leds;

        WideKeys(LedPoint[] leds)
        {
            var all = new List<LedPoint>(leds);
            _first = new int[leds.Length + 1];
            for (int i = 0; i < leds.Length; i++)
            {
                _first[i] = all.Count;
                if (leds[i].Parts != null) all.AddRange(leds[i].Parts);
            }
            _first[leds.Length] = all.Count;
            _leds = all.ToArray();
        }

        static readonly ConditionalWeakTable<LedPoint[], WideKeys> _made = new ConditionalWeakTable<LedPoint[], WideKeys>();

        /// <summary>The places of these LEDs, worked out once for each array; null when every LED is one place.</summary>
        static WideKeys Of(LedPoint[] leds)
        {
            if (leds == null || Array.FindIndex(leds, p => p.Parts != null) < 0) return null;
            WideKeys w;
            if (_made.TryGetValue(leds, out w)) return w;
            lock (_made)
            {
                if (!_made.TryGetValue(leds, out w)) _made.Add(leds, w = new WideKeys(leds));
                return w;
            }
        }

        /// <summary>The same LEDs of a layer's mask with their places (null stays null: every LED).</summary>
        int[] WithPlaces(int[] mask)
        {
            if (mask == null) return null;
            var all = new List<int>(mask);
            foreach (int i in mask)
            {
                if (i < 0 || i + 1 >= _first.Length) continue;
                for (int p = _first[i]; p < _first[i + 1]; p++) all.Add(p);
            }
            return all.ToArray();
        }

        /// <summary>Each LED's color out of its places' (from): the one that differs most from the effect's background - where the thing is.</summary>
        void Gather(byte[] from, byte[] rgb, int[] ground)
        {
            for (int i = 0; i + 1 < _first.Length; i++)
            {
                int best = i * 3, o = best;
                if (_first[i] < _first[i + 1])
                {
                    int most = Off(from, best, ground);
                    for (int p = _first[i]; p < _first[i + 1]; p++)
                    {
                        int off = Off(from, p * 3, ground);
                        if (off > most) { most = off; best = p * 3; }
                    }
                }
                rgb[o] = from[best]; rgb[o + 1] = from[best + 1]; rgb[o + 2] = from[best + 2];
            }
        }

        static int Off(byte[] c, int o, int[] ground)
        {
            int r = c[o] - ground[0], g = c[o + 1] - ground[1], b = c[o + 2] - ground[2];
            return r * r + g * g + b * b;
        }

        /// <summary>One layer's drawing over the wide keys: the picture with their places, kept from frame to frame. The compositor's, under its lock - and the deck's.</summary>
        public sealed class Drawing
        {
            static readonly int[] Black = new int[3];
            readonly WideKeys _keys;
            readonly byte[] _rgb;
            int[] _mask, _maskOf;          // the places of the layer's mask, and the mask they are of
            int[] _ground;
            EffectParams _groundOf;        // the parameters the background is of

            Drawing(WideKeys keys) { _keys = keys; _rgb = new byte[keys._leds.Length * 3]; }

            /// <summary>For an effect on these LEDs; null when the effect draws them as they are (not IOverKeys, or no wide key).</summary>
            public static Drawing For(IEffect effect, LedPoint[] leds)
            {
                WideKeys w = effect is IOverKeys ? WideKeys.Of(leds) : null;
                return w != null ? new Drawing(w) : null;
            }

            /// <summary>The effect's picture of this frame into ctx.Rgb. ctx is the LEDs' own before and after.</summary>
            public void Render(IEffect effect, RenderContext ctx)
            {
                LedPoint[] leds = ctx.Leds; byte[] rgb = ctx.Rgb; int[] mask = ctx.Mask;
                if (!ReferenceEquals(mask, _maskOf)) { _maskOf = mask; _mask = _keys.WithPlaces(mask); }
                if (!ReferenceEquals(ctx.Params, _groundOf)) { _groundOf = ctx.Params; _ground = effect.Params != null && Array.Exists(effect.Params, s => s.Key == "bg") ? ctx.Params.Color("bg", "#000000") : Black; }
                Array.Clear(_rgb, 0, _rgb.Length);
                ctx.Leds = _keys._leds; ctx.Rgb = _rgb; ctx.Mask = _mask;
                try { effect.Render(ctx); }
                finally { ctx.Leds = leds; ctx.Rgb = rgb; ctx.Mask = mask; }
                _keys.Gather(_rgb, rgb, _ground);
            }
        }
    }
}
