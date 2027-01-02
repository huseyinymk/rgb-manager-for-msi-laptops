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
using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace RgbManagerForMsiLaptops.Ui
{
    // The drawing half of the app's own window toolkit: the few classes the pages draw with, under the names and with the
    // ways of GDI+ they were written for - and SkiaSharp under them, which draws the same on Windows and Linux. Coordinates are
    // device pixels, a whole number the left or the top edge of a pixel (GDI+'s PixelOffsetMode.HighQuality, which every page
    // asked for). Color, Point, Size and Rectangle are .NET's own and need no window system.

    public enum SmoothingMode { Default, None, AntiAlias }
    public enum InterpolationMode { Default, NearestNeighbor, HighQualityBilinear, HighQualityBicubic }
    public enum CompositingMode { SourceOver, SourceCopy }
    public enum CombineMode { Replace, Intersect, Exclude }
    public enum LineCap { Flat, Round, Square }
    public enum LineJoin { Miter, Round, Bevel }
    public enum DashStyle { Solid, Dash, Dot }
    [Flags] public enum FontStyle { Regular = 0, Bold = 1, Italic = 2 }
    public enum StringAlignment { Near, Center, Far }

    static class Sk
    {
        public static SKColor Of(Color c) { return new SKColor(c.R, c.G, c.B, c.A); }
        public static SKRect Of(RectangleF r) { return new SKRect(r.Left, r.Top, r.Right, r.Bottom); }
    }

    // ------------------------------------------------------------------ brushes and pens

    public abstract class Brush : IDisposable
    {
        internal abstract void Apply(SKPaint paint);
        public virtual void Dispose() { }
    }

    public sealed class SolidBrush : Brush
    {
        public Color Color;
        public SolidBrush(Color color) { Color = color; }
        internal override void Apply(SKPaint paint) { paint.Color = Sk.Of(Color); }
    }

    public static class Brushes
    {
        public static readonly Brush White = new SolidBrush(Color.White), Black = new SolidBrush(Color.Black);
    }

    /// <summary>From one color to another between two points, each color going on beyond its end.</summary>
    public sealed class LinearGradientBrush : Brush
    {
        readonly SKShader _shader;
        public LinearGradientBrush(PointF a, PointF b, Color from, Color to)
        {
            _shader = SKShader.CreateLinearGradient(new SKPoint(a.X, a.Y), new SKPoint(b.X, b.Y), new[] { Sk.Of(from), Sk.Of(to) }, SKShaderTileMode.Clamp);
        }
        internal override void Apply(SKPaint paint) { paint.Shader = _shader; }
        public override void Dispose() { _shader.Dispose(); }
    }

    /// <summary>From the color in the middle of an ellipse to the one at its edge (nothing is drawn beyond it).</summary>
    public sealed class RadialBrush : Brush
    {
        readonly SKShader _shader;
        public RadialBrush(RectangleF ellipse, Color centre, Color edge)
        {
            float rx = Math.Max(0.01f, ellipse.Width / 2), ry = Math.Max(0.01f, ellipse.Height / 2), cx = ellipse.X + rx, cy = ellipse.Y + ry;
            SKMatrix m = SKMatrix.CreateScale(1, ry / rx, cx, cy);
            // the colors mixed with their transparency apart, as GDI+ mixes them: a glow keeps its color while it fades
            _shader = SKShader.CreateRadialGradient(new SKPoint(cx, cy), rx, new[] { Sk.Of(centre), Sk.Of(edge) }, null, SKShaderTileMode.Clamp, m);
        }
        internal override void Apply(SKPaint paint) { paint.Shader = _shader; }
        public override void Dispose() { _shader.Dispose(); }
    }

    public sealed class Pen : IDisposable
    {
        public Color Color;
        public float Width;
        public LineCap StartCap, EndCap;   // the two ends are drawn alike: the rounder of the two
        public LineJoin LineJoin;
        public DashStyle DashStyle;
        public Pen(Color color, float width = 1f) { Color = color; Width = width; }
        internal SKPaint Paint(bool smooth)
        {
            var p = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = Math.Max(Width, 0.01f), Color = Sk.Of(Color), IsAntialias = smooth, StrokeMiter = 10 };
            LineCap cap = StartCap == LineCap.Round || EndCap == LineCap.Round ? LineCap.Round : StartCap == LineCap.Square || EndCap == LineCap.Square ? LineCap.Square : LineCap.Flat;
            p.StrokeCap = cap == LineCap.Round ? SKStrokeCap.Round : cap == LineCap.Square ? SKStrokeCap.Square : SKStrokeCap.Butt;
            p.StrokeJoin = LineJoin == LineJoin.Round ? SKStrokeJoin.Round : LineJoin == LineJoin.Bevel ? SKStrokeJoin.Bevel : SKStrokeJoin.Miter;
            if (DashStyle != DashStyle.Solid)
            {
                float w = Math.Max(Width, 1f), on = DashStyle == DashStyle.Dash ? 3 * w : w;
                using (SKPathEffect dash = SKPathEffect.CreateDash(new[] { on, w }, 0)) p.PathEffect = dash;   // (the paint keeps a hold of its own)
            }
            return p;
        }
        public void Dispose() { }
    }

    // ------------------------------------------------------------------ paths

    public sealed class GraphicsPath : IDisposable
    {
        internal readonly SKPath Path = new SKPath { FillType = SKPathFillType.EvenOdd };
        bool _open;   // a figure is under way: the next piece is joined to it with a line
        void To(float x, float y) { if (_open) Path.LineTo(x, y); else { Path.MoveTo(x, y); _open = true; } }
        public void StartFigure() { _open = false; }
        public void CloseFigure() { if (_open) Path.Close(); _open = false; }
        public void AddLine(float x1, float y1, float x2, float y2) { To(x1, y1); Path.LineTo(x2, y2); }
        public void AddLines(PointF[] points) { foreach (PointF p in points) To(p.X, p.Y); }
        public void AddBezier(float x1, float y1, float x2, float y2, float x3, float y3, float x4, float y4) { To(x1, y1); Path.CubicTo(x2, y2, x3, y3, x4, y4); }
        public void AddBezier(PointF a, PointF b, PointF c, PointF d) { AddBezier(a.X, a.Y, b.X, b.Y, c.X, c.Y, d.X, d.Y); }
        public void AddArc(float x, float y, float w, float h, float start, float sweep)
        {
            Path.ArcTo(new SKRect(x, y, x + w, y + h), start, sweep, !_open);
            _open = true;
        }
        public void AddEllipse(float x, float y, float w, float h) { Path.AddOval(new SKRect(x, y, x + w, y + h)); _open = false; }
        public void AddEllipse(RectangleF r) { AddEllipse(r.X, r.Y, r.Width, r.Height); }
        public void AddRectangle(RectangleF r) { Path.AddRect(Sk.Of(r)); _open = false; }
        public void AddPolygon(PointF[] points) { StartFigure(); AddLines(points); CloseFigure(); }
        public void AddPath(GraphicsPath other, bool connect) { Path.AddPath(other.Path, connect ? SKPathAddMode.Extend : SKPathAddMode.Append); _open = false; }
        public RectangleF GetBounds() { SKRect b = Path.TightBounds; return new RectangleF(b.Left, b.Top, b.Width, b.Height); }
        public void Dispose() { Path.Dispose(); }
    }

    // ------------------------------------------------------------------ pictures

    /// <summary>
    /// A picture in memory: 32 bits a pixel, blue, green, red and how much it covers, premultiplied - what a surface takes
    /// without a conversion. Pixels that are opaque hold the colors as they are.
    /// </summary>
    public class Bitmap : IDisposable
    {
        internal readonly SKBitmap Sk;
        SKImage _image;   // the picture as the surface holds it, made again after a change (Changed)

        public Bitmap(int width, int height)
        {
            Sk = new SKBitmap(new SKImageInfo(Math.Max(1, width), Math.Max(1, height), SKColorType.Bgra8888, SKAlphaType.Premul));
            Sk.Erase(SKColors.Transparent);
        }
        /// <summary>A picture file (PNG, JPEG, BMP, WebP, GIF: its first picture), or an exception.</summary>
        public Bitmap(Stream file)
        {
            using (var data = SKData.Create(file)) Sk = Decode(data);
            if (Sk == null) throw new ArgumentException("not a picture this can read");
        }
        static SKBitmap Decode(SKData data)
        {
            using (SKCodec codec = data != null ? SKCodec.Create(data) : null)
            {
                if (codec == null) return null;
                var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
                var b = new SKBitmap(info);
                SKCodecResult r = codec.GetPixels(info, b.GetPixels());
                if (r == SKCodecResult.Success || r == SKCodecResult.IncompleteInput) return b;
                b.Dispose();
                return null;
            }
        }
        /// <summary>A picture of those pixels (see GetPixels).</summary>
        public static Bitmap FromPixels(int[] pixels, int width, int height) { var b = new Bitmap(width, height); b.SetPixels(pixels); return b; }
        public int Width { get { return Sk.Width; } }
        public int Height { get { return Sk.Height; } }
        /// <summary>The first pixel's address; Width × 4 bytes a row. Call Changed after writing.</summary>
        public IntPtr Scan0 { get { return Sk.GetPixels(); } }
        /// <summary>The pixels row after row, 0xAARRGGBB, the colors as they are - not multiplied by how much they cover.</summary>
        public int[] GetPixels()
        {
            var p = new int[Width * Height];
            Marshal.Copy(Scan0, p, 0, p.Length);
            for (int i = 0; i < p.Length; i++)
            {
                int v = p[i], a = (v >> 24) & 255;
                if (a == 255 || a == 0) continue;
                p[i] = (a << 24) | (Math.Min(255, (((v >> 16) & 255) * 255 + a / 2) / a) << 16) | (Math.Min(255, (((v >> 8) & 255) * 255 + a / 2) / a) << 8) | Math.Min(255, ((v & 255) * 255 + a / 2) / a);
            }
            return p;
        }
        /// <summary>Takes pixels as GetPixels gives them.</summary>
        public void SetPixels(int[] pixels)
        {
            var p = new int[Width * Height];
            for (int i = 0; i < p.Length; i++)
            {
                int v = pixels[i], a = (v >> 24) & 255;
                p[i] = a == 255 ? v : a == 0 ? 0 : (a << 24) | ((((v >> 16) & 255) * a + 127) / 255 << 16) | ((((v >> 8) & 255) * a + 127) / 255 << 8) | (((v & 255) * a + 127) / 255);
            }
            Marshal.Copy(p, 0, Scan0, p.Length);
            Changed();
        }
        public Color GetPixel(int x, int y) { SKColor c = Sk.GetPixel(x, y); return Color.FromArgb(c.Alpha, c.Red, c.Green, c.Blue); }
        public void SetPixel(int x, int y, Color c) { Sk.SetPixel(x, y, Ui.Sk.Of(c)); Changed(); }
        /// <summary>The pixels were written: what is drawn from now on is the new picture. A frame already recorded keeps the old one.</summary>
        public void Changed() { if (_image != null) { _image.Dispose(); _image = null; } }   // (what was recorded with it keeps it on its own)
        internal SKImage Image
        {
            get
            {
                // a copy, never the bitmap's own memory: the render thread draws it while the page writes the next picture
                if (_image == null) _image = SKImage.FromPixelCopy(Sk.Info, Sk.GetPixels(), Sk.RowBytes);
                return _image;
            }
        }
        public byte[] Png() { using (SKData d = Image.Encode(SKEncodedImageFormat.Png, 100)) return d.ToArray(); }
        public void SavePng(string file) { File.WriteAllBytes(file, Png()); }
        public void Dispose() { Changed(); Sk.Dispose(); }
    }

    /// <summary>Opaque pixels that change with every frame - a live view's. Each change is taken to the surface as one block.</summary>
    public sealed class LivePixels : IDisposable
    {
        SKImage _image;
        public readonly int Width, Height;
        /// <summary>0xRRGGBB, row by row. The byte above the red is the picture's own (Changed sets it).</summary>
        public readonly int[] Pixels;
        public LivePixels(int width, int height) { Width = Math.Max(1, width); Height = Math.Max(1, height); Pixels = new int[Width * Height]; }
        /// <summary>The pixels are drawn as they are now from here on.</summary>
        public unsafe void Changed()
        {
            const int opaque = unchecked((int)0xFF000000);
            Span<int> px = Pixels;
            Span<Vector<int>> wide = MemoryMarshal.Cast<int, Vector<int>>(px);
            var mask = new Vector<int>(opaque);
            for (int i = 0; i < wide.Length; i++) wide[i] |= mask;
            for (int i = wide.Length * Vector<int>.Count; i < px.Length; i++) px[i] |= opaque;
            if (_image != null) _image.Dispose();
            fixed (int* p = Pixels) _image = SKImage.FromPixelCopy(new SKImageInfo(Width, Height, SKColorType.Bgra8888, SKAlphaType.Opaque), (IntPtr)p, Width * 4);
        }
        /// <summary>A pixel mixed toward r, g, b by a / 255. (The byte above the red of the result is 0.)</summary>
        public static int Blend(int pixel, int r, int g, int b, int a)
        {
            int br = (pixel >> 16) & 255, bg = (pixel >> 8) & 255, bb = pixel & 255;
            br += (r - br) * a / 255; bg += (g - bg) * a / 255; bb += (b - bb) * a / 255;
            return (br << 16) | (bg << 8) | bb;
        }
        internal SKImage Image { get { if (_image == null) Changed(); return _image; } }
        /// <summary>Not drawn for a while: the copy the surface has goes (and is made again by the next drawing).</summary>
        public void Rest() { if (_image != null) { _image.Dispose(); _image = null; } }
        public void Dispose() { Rest(); }
    }

    /// <summary>A picture file and the pictures in it: one, or an animation's one after another.</summary>
    public sealed class PictureFile : IDisposable
    {
        readonly SKCodec _codec;
        readonly SKCodecFrameInfo[] _frames;
        SKBitmap _last;          // an animation's frame decoded last, as it is drawn: the next one may be drawn on a copy of it
        int _lastIndex = -1;
        /// <summary>ArgumentException: not a picture this can read; IOException: no file to read.</summary>
        public PictureFile(string path)
        {
            using (SKData data = SKData.CreateCopy(File.ReadAllBytes(path))) _codec = data.Size > 0 ? SKCodec.Create(data) : null;
            if (_codec == null) throw new ArgumentException("not a picture this can read");
            _frames = _codec.FrameInfo;
        }
        public int Width { get { return _codec.Info.Width; } }
        public int Height { get { return _codec.Info.Height; } }
        public int Count { get { return Math.Max(1, _frames.Length); } }
        /// <summary>Milliseconds a picture of an animation stands (0 = the file does not say).</summary>
        public int Delay(int frame) { return frame < _frames.Length ? _frames[frame].Duration : 0; }
        public Bitmap Frame(int frame)
        {
            var b = new Bitmap(Width, Height);
            var info = new SKImageInfo(Width, Height, SKColorType.Bgra8888, SKAlphaType.Premul);
            SKCodecResult r;
            if (_frames.Length > 1)
            {
                // a frame that changes a part of the one before it is drawn on a copy of that one as
                // it was decoded last. Left to the codec, each frame decoded every frame it stands on anew: a GIF of 200 frames
                // that each change a part of the last was 20 000 decodes where 200 do. (Skia: the prior frame may be any one from
                // the frame it requires on, but not one that is to be undone.)
                int prior = -1, required = frame < _frames.Length ? _frames[frame].RequiredFrame : -1;
                if (required >= 0 && _last != null && _lastIndex >= required && _lastIndex < frame
                    && _frames[_lastIndex].DisposalMethod != SKCodecAnimationDisposalMethod.RestorePrevious)
                {
                    _last.GetPixelSpan().CopyTo(b.Sk.GetPixelSpan());
                    prior = _lastIndex;
                }
                r = _codec.GetPixels(info, b.Scan0, new SKCodecOptions(frame, prior));
                if (r == SKCodecResult.Success || r == SKCodecResult.IncompleteInput || r == SKCodecResult.ErrorInInput)
                {
                    if (_last == null) _last = new SKBitmap(info);
                    b.Sk.GetPixelSpan().CopyTo(_last.GetPixelSpan());
                    _lastIndex = frame;
                }
            }
            else r = _codec.GetPixels(info, b.Scan0);
            b.Changed();
            if (r == SKCodecResult.Success || r == SKCodecResult.IncompleteInput || r == SKCodecResult.ErrorInInput) return b;   // (a file cut short: as much of it as there is)
            b.Dispose();
            throw new ArgumentException("the picture cannot be read: " + r);
        }
        public void Dispose() { _codec.Dispose(); if (_last != null) _last.Dispose(); }
    }

    /// <summary>A picture's colors multiplied on their way to the surface: each channel by a factor (a light's color on a white mask, its strength on the last).</summary>
    public sealed class Tint
    {
        internal readonly SKColorFilter Filter;
        public Tint(float r, float g, float b, float a)
        {
            Filter = SKColorFilter.CreateColorMatrix(new[] { r, 0, 0, 0, 0, 0, g, 0, 0, 0, 0, 0, b, 0, 0, 0, 0, 0, a, 0 });
        }
    }

    // ------------------------------------------------------------------ the drawing itself

    public sealed class GraphicsState { internal int Count; }

    public sealed class Graphics : IDisposable
    {
        internal readonly SKCanvas Canvas;
        readonly SKBitmap _target;      // a bitmap's drawing: its picture is taken anew afterwards
        readonly Bitmap _owner;
        public SmoothingMode SmoothingMode = SmoothingMode.AntiAlias;
        public InterpolationMode InterpolationMode = InterpolationMode.HighQualityBilinear;
        public CompositingMode CompositingMode = CompositingMode.SourceOver;

        /// <summary>
        /// What is drawn is turned around afterwards, as the whole window is in a language that runs from right to left
        /// (Control.Mirrored). Shapes and places are drawn as ever; texts and pictures are drawn turned, so that they come out right.
        /// </summary>
        public readonly bool Mirrored;
        internal Graphics(SKCanvas canvas, bool mirrored = false) { Canvas = canvas; Mirrored = mirrored; }
        /// <summary>What is drawn in this place until Restore is not turned around: a check mark, a clock.</summary>
        public GraphicsState Straight(RectangleF r)
        {
            GraphicsState s = Save();
            if (Mirrored) { Canvas.Translate(r.Left + r.Right, 0); Canvas.Scale(-1, 1); }
            return s;
        }
        Graphics(Bitmap b) { _owner = b; _target = b.Sk; Canvas = new SKCanvas(_target); }
        public static Graphics FromImage(Bitmap b) { return new Graphics(b); }
        public void Dispose() { if (_owner == null) return; Canvas.Flush(); Canvas.Dispose(); _owner.Changed(); }

        bool Smooth { get { return SmoothingMode == SmoothingMode.AntiAlias; } }
        SKBlendMode Blend { get { return CompositingMode == CompositingMode.SourceCopy ? SKBlendMode.Src : SKBlendMode.SrcOver; } }
        SKPaint Fill(Brush b) { var p = new SKPaint { IsAntialias = Smooth, BlendMode = Blend }; b.Apply(p); return p; }

        public void Clear(Color c) { Canvas.Clear(Sk.Of(c)); }
        public void FillRectangle(Brush b, RectangleF r) { if (r.Width > 0 && r.Height > 0) using (SKPaint p = Fill(b)) Canvas.DrawRect(Sk.Of(r), p); }
        public void FillRectangle(Brush b, float x, float y, float w, float h) { FillRectangle(b, new RectangleF(x, y, w, h)); }
        public void FillEllipse(Brush b, RectangleF r) { using (SKPaint p = Fill(b)) Canvas.DrawOval(Sk.Of(r), p); }
        public void FillEllipse(Brush b, float x, float y, float w, float h) { FillEllipse(b, new RectangleF(x, y, w, h)); }
        public void FillPath(Brush b, GraphicsPath path) { using (SKPaint p = Fill(b)) Canvas.DrawPath(path.Path, p); }
        public void FillPolygon(Brush b, PointF[] points) { using (var path = new GraphicsPath()) { path.AddPolygon(points); FillPath(b, path); } }
        public void DrawLine(Pen pen, float x1, float y1, float x2, float y2) { using (SKPaint p = pen.Paint(Smooth)) Canvas.DrawLine(x1, y1, x2, y2, p); }
        public void DrawLine(Pen pen, PointF a, PointF b) { DrawLine(pen, a.X, a.Y, b.X, b.Y); }
        public void DrawLines(Pen pen, PointF[] points) { using (var path = new GraphicsPath()) { path.AddLines(points); DrawPath(pen, path); } }
        public void DrawRectangle(Pen pen, float x, float y, float w, float h) { using (SKPaint p = pen.Paint(Smooth)) Canvas.DrawRect(x, y, w, h, p); }
        public void DrawEllipse(Pen pen, float x, float y, float w, float h) { using (SKPaint p = pen.Paint(Smooth)) Canvas.DrawOval(new SKRect(x, y, x + w, y + h), p); }
        public void DrawEllipse(Pen pen, RectangleF r) { DrawEllipse(pen, r.X, r.Y, r.Width, r.Height); }
        public void DrawArc(Pen pen, RectangleF r, float start, float sweep) { using (SKPaint p = pen.Paint(Smooth)) Canvas.DrawArc(Sk.Of(r), start, sweep, false, p); }
        public void DrawPath(Pen pen, GraphicsPath path) { using (SKPaint p = pen.Paint(Smooth)) Canvas.DrawPath(path.Path, p); }

        // ---- pictures
        SKSamplingOptions Sampling(float scale)
        {
            switch (InterpolationMode)
            {
                case InterpolationMode.NearestNeighbor: return new SKSamplingOptions(SKFilterMode.Nearest);
                // a smaller picture: the pixels under each one averaged (mipmaps), not a few of them picked
                case InterpolationMode.HighQualityBicubic: return scale < 1 ? new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear) : new SKSamplingOptions(SKCubicResampler.Mitchell);
                default: return new SKSamplingOptions(SKFilterMode.Linear, scale < 1 ? SKMipmapMode.Linear : SKMipmapMode.None);
            }
        }
        public void DrawImage(Bitmap image, RectangleF to) { DrawImage(image, to, new RectangleF(0, 0, image.Width, image.Height), null, 1f); }
        public void DrawImage(Bitmap image, RectangleF to, RectangleF from, Tint tint, float opacity)
        {
            if (to.Width <= 0 || to.Height <= 0 || from.Width <= 0 || from.Height <= 0) return;
            GraphicsState s = Mirrored ? Straight(to) : null;
            using (var p = new SKPaint { BlendMode = Blend })
            {
                if (tint != null) p.ColorFilter = tint.Filter;
                if (opacity < 1f) p.Color = new SKColor(255, 255, 255, (byte)Math.Round(Math.Max(0f, opacity) * 255));
                float scale = Math.Min(to.Width / from.Width, to.Height / from.Height);
                bool plain = to.Width == from.Width && to.Height == from.Height && to.X == Math.Floor(to.X) && to.Y == Math.Floor(to.Y);
                Canvas.DrawImage(image.Image, Sk.Of(from), Sk.Of(to), plain ? new SKSamplingOptions(SKFilterMode.Nearest) : Sampling(scale), p);
            }
            if (s != null) Restore(s);
        }
        /// <summary>Stretched over the place without any smoothing: one pixel becomes a square.</summary>
        public void DrawImage(LivePixels image, Rectangle to)
        {
            GraphicsState s = Mirrored ? Straight(to) : null;
            using (var p = new SKPaint { BlendMode = SKBlendMode.Src }) Canvas.DrawImage(image.Image, new SKRect(0, 0, image.Width, image.Height), Sk.Of((RectangleF)to), new SKSamplingOptions(SKFilterMode.Nearest), p);
            if (s != null) Restore(s);
        }
        public void DrawImageUnscaled(Bitmap image, int x, int y) { DrawImage(image, new RectangleF(x, y, image.Width, image.Height)); }

        // ---- what a part of a window looks like, at another place, fainter or in another size (a page on its way)
        public void DrawFrame(Frame f, float x, float y, double opacity) { DrawFrame(f, x, y, 1f, 1f, opacity); }
        /// <summary>The part of a frame stretched over another rectangle.</summary>
        public void DrawFrame(Frame f, RectangleF part, RectangleF at, double opacity)
        {
            if (part.Width <= 0 || part.Height <= 0) return;
            float sx = at.Width / part.Width, sy = at.Height / part.Height;
            int was = Canvas.Save();
            Canvas.ClipRect(Sk.Of(at));
            DrawFrame(f, at.X - part.X * sx, at.Y - part.Y * sy, sx, sy, opacity);
            Canvas.RestoreToCount(was);
        }
        void DrawFrame(Frame f, float x, float y, float sx, float sy, double opacity)
        {
            if (f == null || opacity <= 0) return;
            int was = Canvas.Save();
            Canvas.Translate(x, y);
            if (sx != 1f || sy != 1f) Canvas.Scale(sx, sy);
            if (opacity < 1) using (var p = new SKPaint { Color = new SKColor(0, 0, 0, (byte)Math.Round(opacity * 255)) }) Canvas.SaveLayer(p);
            Frame.Draw(Canvas, f);
            Canvas.RestoreToCount(was);
        }

        // ---- text of the pictures (a key's letters): the pages' own texts go through TextRenderer
        public void DrawString(string text, Font font, Brush brush, float x, float y) { DrawString(text, font, brush, new RectangleF(x, y, 0, 0), StringAlignment.Near, StringAlignment.Near); }
        public void DrawString(string text, Font font, Brush brush, RectangleF r, StringAlignment across, StringAlignment down)
        {
            if (string.IsNullOrEmpty(text)) return;
            float w = font.Width(text), h = font.Ascent + font.Descent;
            float x = across == StringAlignment.Near ? r.X : across == StringAlignment.Center ? r.X + (r.Width - w) / 2 : r.Right - w;
            float y = down == StringAlignment.Near ? r.Y : down == StringAlignment.Center ? r.Y + (r.Height - h) / 2 : r.Bottom - h;
            using (SKPaint p = Fill(brush)) font.Draw(Canvas, text, x, y + font.Ascent, p, false, Mirrored);
        }

        // ---- where it draws
        public GraphicsState Save() { return new GraphicsState { Count = Canvas.Save() }; }
        public void Restore(GraphicsState s) { Canvas.RestoreToCount(s.Count); }
        public void SetClip(RectangleF r) { Canvas.ClipRect(Sk.Of(r)); }
        public void SetClip(RectangleF r, CombineMode how) { Canvas.ClipRect(Sk.Of(r), how == CombineMode.Exclude ? SKClipOperation.Difference : SKClipOperation.Intersect, true); }
        public void SetClip(GraphicsPath p, CombineMode how) { Canvas.ClipPath(p.Path, how == CombineMode.Exclude ? SKClipOperation.Difference : SKClipOperation.Intersect, true); }
        public void TranslateTransform(float x, float y) { Canvas.Translate(x, y); }
    }
}
