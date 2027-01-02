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
using System.Drawing;
using RgbManagerForMsiLaptops.Core;
using RgbManagerForMsiLaptops.Engine;
using RgbManagerForMsiLaptops.Ui;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// Maps pictures onto a zone's LEDs: a still image becomes a color per LED, an animated GIF becomes the frames of
    /// a frame animation. The picture is stretched over the zone (its aspect is ignored on purpose — a zone may be far
    /// wider than tall, the reference machine's keyboard about three times, and a stretched picture is what people
    /// expect to see) and every LED takes the average color of the pixels in a box around it (SampleKeys: a key unit
    /// on a keyboard, a cell of a matrix, a LED of a strip, the whole picture on a single light). UI thread.
    /// </summary>
    public static class ImageSampler
    {
        /// <summary>One sampled animation frame: per-LED colors and the delay in milliseconds.</summary>
        public class SampledFrame
        {
            public Color[] Colors;
            public int DelayMs;
        }

        /// <summary>Color of every LED for one bitmap (index = LED index).</summary>
        static Color[] SampleKeys(Bitmap bmp, LedPoint[] leds, ZoneInfo zone)
        {
            var result = new Color[leds.Length];
            if (bmp == null || leds.Length == 0) return result;
            int w = bmp.Width, h = bmp.Height;
            int[] px = bmp.GetPixels();   // (opaque: Sample draws the picture on black)
            // box size: one key on a keyboard (one unit of the zone's size: the reference 16-inch keyboard is about
            // 16.9 x 5.6 key units), one cell of a matrix, one LED of a strip, the whole picture on a point
            double bw, bh;
            switch (zone.Type)
            {
                case ZoneType.Strip: bw = w / (double)Math.Max(1, zone.Leds.Length); bh = h; break;
                case ZoneType.Point: bw = w; bh = h; break;
                case ZoneType.Matrix: bw = w / (double)zone.Columns; bh = h / (double)zone.Rows; break;
                default: bw = w / zone.Width; bh = h / zone.Height; break;
            }
            int halfW = Math.Max(1, (int)(bw / 2)), halfH = Math.Max(1, (int)(bh / 2));
            for (int i = 0; i < leds.Length; i++)
            {
                int cx = (int)(leds[i].X * (w - 1)), cy = (int)(leds[i].PY * (h - 1));
                int x0 = Math.Max(0, cx - halfW), x1 = Math.Min(w - 1, cx + halfW);
                int y0 = Math.Max(0, cy - halfH), y1 = Math.Min(h - 1, cy + halfH);
                long r = 0, g = 0, b = 0, n = 0;
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        int v = px[y * w + x];
                        r += (v >> 16) & 255; g += (v >> 8) & 255; b += v & 255; n++;
                    }
                result[i] = n == 0 ? Color.Black : Color.FromArgb((int)(r / n), (int)(g / n), (int)(b / n));
            }
            return result;
        }

        /// <summary>
        /// The file is no picture the app can read, or one too large to draw. GDI+, which read them then, said "out of memory"
        /// for a file whose format it does not know: the pages put that message after "The picture could not be read:",
        /// and a text file named .png read "Resim okunamadı: Bellek yetersiz." ("not enough memory") on a Turkish Windows.
        /// The pages say it in words of their own; Message keeps the decoder's.
        /// </summary>
        public sealed class UnreadablePictureException : Exception
        {
            public UnreadablePictureException(Exception inner) : base(inner.Message, inner) { }
        }

        /// <summary>What the pages say of an UnreadablePictureException.</summary>
        public static string UnreadableText { get { return L.T("This file is not a picture the app can read (PNG, JPEG, BMP or GIF), or the picture is too large."); } }

        /// <summary>The longest side, in pixels, a frame is drawn at for its sampling (FramesFromFile).</summary>
        const int SampleSide = 512;

        /// <summary>
        /// Loads an image file. A still picture yields one frame; an animated GIF every frame with its own delay (GIF
        /// units of 10 ms; a delay of one unit or none - 10 ms or less - plays as 100 ms, as the browsers do, and so
        /// does every frame of a GIF without a delay table). maxFrames caps long animations; total = how many frames the
        /// file has. A GIF longer than maxFrames was cut without a word - the frame editor says so
        /// now -, and every frame was drawn at the picture's own size on the UI thread (a 1080p GIF: 8 MB and some 15 ms a
        /// frame): a frame is drawn at most SampleSide pixels on its longer side now - the box a LED averages is many pixels
        /// still (a keyboard's key some 30 across), and the drawing smooths what it leaves out. Throws
        /// UnreadablePictureException for a file that is no picture the app reads, or one too large to draw.
        /// </summary>
        public static List<SampledFrame> FramesFromFile(string path, LedPoint[] leds, ZoneInfo zone, int maxFrames, out int total)
        {
            try { return Frames(path, leds, zone, maxFrames, out total); }
            catch (OutOfMemoryException ex) { throw new UnreadablePictureException(ex); }
            catch (ArgumentException ex) { throw new UnreadablePictureException(ex); }
        }

        static List<SampledFrame> Frames(string path, LedPoint[] leds, ZoneInfo zone, int maxFrames, out int total)
        {
            var frames = new List<SampledFrame>();
            using (var file = new PictureFile(path))
            {
                total = file.Count;
                int take = Math.Min(total, Math.Max(1, maxFrames));
                double scale = Math.Min(1.0, SampleSide / (double)Math.Max(1, Math.Max(file.Width, file.Height)));
                int bw = Math.Max(1, (int)Math.Round(file.Width * scale)), bh = Math.Max(1, (int)Math.Round(file.Height * scale));
                for (int f = 0; f < take; f++)
                    using (Bitmap picture = file.Frame(f)) frames.Add(Sample(picture, bw, bh, leds, zone, total > 1 ? file.Delay(f) : 0));
            }
            return frames;
        }

        /// <summary>One frame of the picture (its active frame), drawn at bw x bh over black and sampled, with its delay.</summary>
        static SampledFrame Sample(Bitmap picture, int bw, int bh, LedPoint[] leds, ZoneInfo zone, int delay)
        {
            using (var bmp = new Bitmap(bw, bh))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.Black);
                    g.InterpolationMode = InterpolationMode.HighQualityBilinear;   // a smaller picture: its pixels averaged, not picked
                    g.DrawImage(picture, new Rectangle(0, 0, bw, bh));
                }
                var sf = new SampledFrame();
                sf.Colors = SampleKeys(bmp, leds, zone);
                sf.DelayMs = delay <= 10 ? 100 : delay;
                return sf;
            }
        }

    }
}
