// RGB Manager for MSI Laptops - lighting for the keyboards, light bars and lid logos of MSI laptops
// Copyright (C) 2026 Hüseyin Yamakoğlu <huseyin@yamakoglu.com>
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
using RgbManagerForMsiLaptops.Core;

namespace RgbManagerForMsiLaptops.Packages.MsiKeyboard
{
    /// <summary>
    /// The lights of one color, by their place in the protocol's order (0..255): one bit each, the lowest bit
    /// of the first byte is light 0 - which is also how the controllers that take a mask want it.
    /// </summary>
    public sealed class LightMask
    {
        public const int Size = 256;
        public readonly byte[] Bytes = new byte[Size / 8];

        public bool this[int light] { get { return (Bytes[light >> 3] & (1 << (light & 7))) != 0; } }
        public void Add(int light) { Bytes[light >> 3] |= (byte)(1 << (light & 7)); }

        /// <summary>The first lights lights.</summary>
        public static LightMask First(int lights)
        {
            var m = new LightMask();
            for (int i = 0; i < lights; i++) m.Add(i);
            return m;
        }
    }

    /// <summary>
    /// How a protocol's reports reach its controller: MsiKeyboardDevice's writer thread, with the times and the
    /// failures it counts. Every member is for that thread alone.
    /// </summary>
    public sealed class ReportPort
    {
        readonly Func<byte[], bool> _send, _read;
        readonly Action<int> _pause;
        /// <summary>The length of the controller's feature reports, report id included.</summary>
        readonly int _length;

        public ReportPort(int length, Func<byte[], bool> send, Func<byte[], bool> read, Action<int> pause) { _length = length; _send = send; _read = read; _pause = pause; }

        /// <summary>One feature report: these bytes, then zeros up to the controller's length. false when it did not go out.</summary>
        public bool Send(params byte[] bytes)
        {
            var r = new byte[_length];
            Buffer.BlockCopy(bytes, 0, r, 0, Math.Min(bytes.Length, r.Length));
            return _send(r);
        }

        /// <summary>The same, then the controller's feature report reportId read back (its content is not used): for a protocol that wants every command answered before the next.</summary>
        public bool SendAndRead(byte reportId, params byte[] bytes)
        {
            if (!Send(bytes)) return false;
            var answer = new byte[_length];
            answer[0] = reportId;
            return _read(answer);
        }

        /// <summary>Waits between two reports, where the protocol asks for it.</summary>
        public void Pause(int milliseconds) { _pause(milliseconds); }
    }

    /// <summary>
    /// The commands of one kind of MSI keyboard controller whose lights take a color in groups - "these lights, this
    /// color" -, in place of one report for the whole picture. MsiKeyboardDevice is the rest, the same for all of them: the
    /// writer thread, what changed, the memory, the controller that comes and goes. A protocol builds reports, and sends
    /// only those its summary explains.
    /// </summary>
    public abstract class MsiKeyboardProtocol
    {
        /// <summary>The device's name in the logs and Diagnostics: "MSI 24-zone keyboard".</summary>
        public abstract string Name { get; }

        /// <summary>How many lights there are to keep a color for (at most LightMask.Size).</summary>
        public abstract int Lights { get; }

        /// <summary>The light with a package's LED id, or -1: the ids start at 1 unless a protocol says otherwise.</summary>
        public virtual int LightOf(int ledId) { return ledId >= 1 && ledId <= Lights ? ledId - 1 : -1; }

        /// <summary>The controller's interface: it is one of this kind, and its feature reports are long enough for every command. Read only.</summary>
        public abstract bool Takes(HidInfo hid);

        /// <summary>The length of its feature reports when Windows does not give it.</summary>
        public abstract int ReportLength { get; }

        /// <summary>Pictures may come one after another. false: every color it takes is kept in its flash, so it gets a picture through a memory write alone.</summary>
        public virtual bool Streams { get { return true; } }

        /// <summary>A color can be kept for power-on (Save, or by itself where it does not stream).</summary>
        public virtual bool KeepsColors { get { return false; } }

        /// <summary>The most pictures a second the engine hands over.</summary>
        public virtual int MaxFps { get { return 60; } }

        /// <summary>How often an unchanged picture is written again whole: another program may have written the controller.</summary>
        public virtual double KeepAliveSeconds { get { return 2.0; } }

        /// <summary>
        /// The most colors a moving picture is written in, 0 = no limit: a controller that needs a few reports for each color
        /// would fall behind an animation of a hundred shades. The shades are brought together until they are this few, and
        /// the picture that stays is written in its own colors (MsiKeyboardDevice).
        /// </summary>
        public virtual int MaxMovingColors { get { return 0; } }

        /// <summary>What a controller gets right after it was opened, before its first picture. Nothing for most.</summary>
        public virtual bool Open(ReportPort port) { return true; }

        /// <summary>
        /// The color the controller has for this one: itself for most, the nearest of its own where it knows a few
        /// alone. The writer compares and groups these, and Color gets them.
        /// </summary>
        public virtual void Nearest(ref byte red, ref byte green, ref byte blue) { }

        /// <summary>The colors of a picture have all been sent: a controller that shows them only then gets its report for it.</summary>
        public virtual bool Show(ReportPort port) { return true; }

        /// <summary>
        /// How many reports in a row may fail before the controller counts as failing. One that now and then does
        /// not take a report would say "Error" and fill the log; the next picture writes what did not arrive.
        /// </summary>
        public virtual int MissesAllowed { get { return 0; } }

        /// <summary>These lights show this color from now on.</summary>
        public abstract bool Color(ReportPort port, LightMask lights, byte red, byte green, byte blue);

        /// <summary>
        /// The controller plays loops of colors by itself (Loop), with KeepsColors: the engine's "H" effects go into
        /// its memory, and on after the app is closed.
        /// </summary>
        public virtual bool PlaysLoops { get { return false; } }

        /// <summary>These lights play this loop from now on, by themselves (PlaysLoops).</summary>
        public virtual bool Loop(ReportPort port, LightMask lights, LightLoop loop) { return false; }

        /// <summary>
        /// The controller has a wave of its own (PlaysLoops too): a program's wave reaches Loop as one loop with its
        /// LoopWave for all the lights, in place of a loop for each light that begins elsewhere.
        /// </summary>
        public virtual bool PlaysWaves { get { return false; } }

        /// <summary>The color fades of a program the controller's effect report has room for (PlaysLoops): LightLoop.MaxSteps unless its report is shorter.</summary>
        public virtual int LoopSteps { get { return LightLoop.MaxSteps; } }

        /// <summary>The controller has a command that makes every light dark (Off): some glow on in black.</summary>
        public virtual bool HasOff { get { return false; } }

        /// <summary>Every light is dark (HasOff). It stays so until a light gets a color.</summary>
        public virtual bool Off(ReportPort port) { return false; }

        /// <summary>What the lights show now is kept for power-on (KeepsColors).</summary>
        public virtual bool Save(ReportPort port) { return true; }
    }
}
