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
using System.Drawing;

namespace RgbManagerForMsiLaptops.Ui
{
    // What the keyboard and the mouse say, under the names the pages know.

    [Flags] public enum MouseButtons { None = 0, Left = 1, Right = 2, Middle = 4, XButton1 = 8, XButton2 = 16 }

    /// <summary>
    /// The keys, numbered as Windows numbers them (virtual-key codes) on every system: the hotkeys of the settings file are saved
    /// by these numbers.
    /// </summary>
    [Flags]
    public enum Keys
    {
        None = 0, LButton = 1, RButton = 2, Cancel = 3, MButton = 4, XButton1 = 5, XButton2 = 6, Back = 8, Tab = 9, Enter = 13, Return = 13,
        ShiftKey = 16, ControlKey = 17, Menu = 18, Pause = 19, Capital = 20, CapsLock = 20, Escape = 27, Space = 32, PageUp = 33, Prior = 33, PageDown = 34, Next = 34,
        End = 35, Home = 36, Left = 37, Up = 38, Right = 39, Down = 40, Snapshot = 44, PrintScreen = 44, Insert = 45, Delete = 46,
        D0 = 48, D1 = 49, D2 = 50, D3 = 51, D4 = 52, D5 = 53, D6 = 54, D7 = 55, D8 = 56, D9 = 57,
        A = 65, B = 66, C = 67, D = 68, E = 69, F = 70, G = 71, H = 72, I = 73, J = 74, K = 75, L = 76, M = 77, N = 78, O = 79, P = 80, Q = 81, R = 82, S = 83,
        T = 84, U = 85, V = 86, W = 87, X = 88, Y = 89, Z = 90, LWin = 91, RWin = 92, Apps = 93, Sleep = 95,
        NumPad0 = 96, NumPad1 = 97, NumPad2 = 98, NumPad3 = 99, NumPad4 = 100, NumPad5 = 101, NumPad6 = 102, NumPad7 = 103, NumPad8 = 104, NumPad9 = 105,
        Multiply = 106, Add = 107, Separator = 108, Subtract = 109, Decimal = 110, Divide = 111,
        F1 = 112, F2 = 113, F3 = 114, F4 = 115, F5 = 116, F6 = 117, F7 = 118, F8 = 119, F9 = 120, F10 = 121, F11 = 122, F12 = 123,
        F13 = 124, F14 = 125, F15 = 126, F16 = 127, F17 = 128, F18 = 129, F19 = 130, F20 = 131, F21 = 132, F22 = 133, F23 = 134, F24 = 135,
        NumLock = 144, Scroll = 145, LShiftKey = 160, RShiftKey = 161, LControlKey = 162, RControlKey = 163, LMenu = 164, RMenu = 165,
        BrowserBack = 166, BrowserForward = 167, BrowserRefresh = 168, BrowserStop = 169, BrowserSearch = 170, BrowserFavorites = 171, BrowserHome = 172,
        VolumeMute = 173, VolumeDown = 174, VolumeUp = 175, MediaNextTrack = 176, MediaPreviousTrack = 177, MediaStop = 178, MediaPlayPause = 179,
        LaunchMail = 180, SelectMedia = 181, LaunchApplication1 = 182, LaunchApplication2 = 183,
        Oem1 = 186, OemSemicolon = 186, Oemplus = 187, Oemcomma = 188, OemMinus = 189, OemPeriod = 190, Oem2 = 191, OemQuestion = 191, Oem3 = 192, Oemtilde = 192,
        Oem4 = 219, OemOpenBrackets = 219, Oem5 = 220, OemPipe = 220, Oem6 = 221, OemCloseBrackets = 221, Oem7 = 222, OemQuotes = 222, Oem8 = 223, Oem102 = 226, OemBackslash = 226,
        KeyCode = 0xFFFF, Shift = 0x10000, Control = 0x20000, Alt = 0x40000, Modifiers = unchecked((int)0xFFFF0000)
    }

    public class KeyEventArgs : EventArgs
    {
        public readonly Keys KeyData;
        public bool Handled, SuppressKeyPress;
        public KeyEventArgs(Keys keyData) { KeyData = keyData; }
        public Keys KeyCode { get { return KeyData & Keys.KeyCode; } }
        public Keys Modifiers { get { return KeyData & Keys.Modifiers; } }
        public bool Control { get { return (KeyData & Keys.Control) != 0; } }
        public bool Shift { get { return (KeyData & Keys.Shift) != 0; } }
        public bool Alt { get { return (KeyData & Keys.Alt) != 0; } }
    }

    public class KeyPressEventArgs : EventArgs
    {
        public char KeyChar; public bool Handled;
        public KeyPressEventArgs(char c) { KeyChar = c; }
    }

    public class MouseEventArgs : EventArgs
    {
        public readonly MouseButtons Button; public readonly int Clicks, X, Y, Delta;
        /// <summary>A turn of the wheel nobody has used yet goes on to the control around this one.</summary>
        public bool Handled;
        public MouseEventArgs(MouseButtons button, int clicks, int x, int y, int delta) { Button = button; Clicks = clicks; X = x; Y = y; Delta = delta; }
        public Point Location { get { return new Point(X, Y); } }

        /// <summary>
        /// Whole wheel notches in a wheel event: a mouse sends 120 units per notch, a precision touchpad a few units
        /// many times a second. Counting every event as a step made a value race away under two fingers; the units
        /// are added up in acc and a step is taken per full notch (a change of direction starts again from zero).
        /// </summary>
        public static int Notches(ref int acc, int delta)
        {
            if ((acc > 0 && delta < 0) || (acc < 0 && delta > 0)) acc = 0;
            acc += delta;
            int n = acc / 120;
            acc -= n * 120;
            return n;
        }
    }

    /// <summary>What a control draws on (Control.OnPaint); no event carries it.</summary>
    public sealed class PaintEventArgs
    {
        public readonly Graphics Graphics; public readonly Rectangle ClipRectangle;
        public PaintEventArgs(Graphics g, Rectangle clip) { Graphics = g; ClipRectangle = clip; }
    }

    public enum InputKind { MouseDown, MouseUp, MouseMove, Wheel, KeyDown, KeyUp, KeyPress }

    /// <summary>One event of the keyboard or the mouse as it reaches a window, before any control has it: what an input filter sees.</summary>
    public sealed class InputEvent
    {
        public InputKind Kind; public Form Window;
        public Control Target;            // the control under the mouse, or the one with the focus
        public Point At;                  // in the window
        public int Delta; public Keys Key;
    }

    /// <summary>Sees every event of the app's windows first (Application.AddFilter): true = it is used up.</summary>
    public interface IInputFilter { bool Filter(InputEvent e); }

    public enum CursorShape { Default, Hand, Help, Wait, SizeAll, SizeWE, SizeNS, SizeNWSE, SizeNESW, IBeam, No, Cross }
}
