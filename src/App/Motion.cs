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
using System.Diagnostics;
using RgbManagerForMsiLaptops.Ui;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// The motion of the user interface: one clock and one set of durations and curves for everything that moves - a
    /// border that fades in under the pointer, a switch that slides, a page that comes in from the side. One design language:
    /// no control picks a duration or a curve of its own.
    ///
    /// Everything is driven by TIME, never by counting frames: a value asks the clock where it should be when it is
    /// painted. A slow computer or a very large window paints fewer pictures of a movement, but the movement takes
    /// exactly as long and ends in exactly the same place; a fast one paints more. Nothing here depends on the
    /// screen it was written on.
    ///
    /// The steps come with the frames themselves: while something moves, its window asks for the screen's next picture,
    /// and right before that picture is put together every movement takes its step (Form.FrameStarts) - one step for each
    /// picture the screen shows, whatever its rate. A thread of its own with a timer of its own did it until then, beside the
    /// screen's beat. A window that shows nothing (minimized) gives no frames: a slow timer ends its movements. UI thread only.
    /// </summary>
    public static class Motion
    {
        // ---- the durations, in seconds at the "Normal" speed (Settings > Advanced > Performance > Interface animations) ----
        /// <summary>A highlight coming up under the pointer.</summary>
        public const double HoverIn = 0.18;
        /// <summary>...and going away again: slower than it came, which is where the softness is.</summary>
        public const double HoverOut = 0.36;
        public const double PressIn = 0.06, PressOut = 0.20;
        /// <summary>A switch, a check mark, a selection that moves from one row to another.</summary>
        public const double Switch = 0.22;
        /// <summary>A drop-down list or an explanation coming up.</summary>
        public const double Popup = 0.14;
        /// <summary>One notch of the mouse wheel.</summary>
        public const double Scroll = 0.24;
        /// <summary>A page sliding in; a page of the settings.</summary>
        public const double Page = 0.34, Tab = 0.28;
        /// <summary>The picture of a zone flying from its card to its page and back.</summary>
        public const double Hero = 0.50;

        static readonly Stopwatch Clock = Stopwatch.StartNew();
        static readonly List<IMotionItem> Active = new List<IMotionItem>();     // UI thread only
        static readonly List<IMotionItem> Scratch = new List<IMotionItem>();
        static Timer _guard;                     // runs while something moves: a window without frames must not keep a movement half-way
        static double _lastStep;
        static double _scale = 1.0;
        static bool _on = true, _system = true, _force;

        /// <summary>Seconds on the UI's own clock.</summary>
        public static double Now { get { return Clock.Elapsed.TotalSeconds; } }

        /// <summary>
        /// false: every change is shown at once - the setting is "Off", the system's own
        /// animations are switched off (Windows: Settings > Accessibility > Visual effects; the app does what the
        /// system says), or this is the UI shots instance, whose pictures must not depend on when they are taken.
        /// </summary>
        public static bool Enabled { get { return _force || (_on && _system && !UiTest.Enabled); } }

        /// <summary>false when the system's own animations are switched off (the settings page says so).</summary>
        public static bool SystemAllows { get { return _system; } }

        /// <summary>UI shots: measures and pictures real movements although the instance shows none otherwise.</summary>
        public static bool TestForce { get { return _force; } set { _force = value; } }

        /// <summary>
        /// true while a picture of the state a page is GOING to be in is taken (PageTransition): every fading value
        /// reads as already arrived - a button caught half-way would otherwise stay half-way in the picture. The
        /// picture is shown for as long as the transition lasts (Tab 0.28 s, Page 0.34 s, Hero 0.50 s, a quick one 0.65
        /// of that; the speed setting scales these and the fades alike) and then makes way for the page itself. Most of
        /// the page's small fades are over by then; one that lasts longer jumps back from the arrived value to where it
        /// really is at that moment: a whole hover going away (HoverOut 0.36 s) outlasts every tab and page slide and a
        /// quick flight, a switch (Switch 0.22 s) and a released press (PressOut 0.20 s) outlast a quick tab (0.18 s).
        /// (Computed from the durations, not recorded on the screen.)
        /// </summary>
        internal static bool Settled;

        /// <summary>"off" / "fast" / "normal" / "slow" (AppSettings.UiMotion); anything else = normal.</summary>
        public static void Configure(string speed)
        {
            string s = (speed ?? "").Trim().ToLowerInvariant();
            _on = s != "off";
            _scale = s == "fast" ? 0.6 : (s == "slow" ? 1.6 : 1.0);
            ReadSystem();
            if (!Enabled) FinishAll();
        }

        /// <summary>Reads what the system says about animations: at the start (Configure) and each time the window comes to the front.</summary>
        public static void ReadSystem() { _system = Application.Platform.Animations; }

        /// <summary>A duration of the table above at the speed the user chose.</summary>
        public static double Seconds(double baseSeconds) { return baseSeconds * _scale; }

        // ---- the curves ----
        static double Clamp01(double t) { return t < 0 ? 0 : (t > 1 ? 1 : t); }
        /// <summary>Fast first, then settling: something that arrives (a highlight, a page coming in).</summary>
        public static double EaseOut(double t) { t = 1 - Clamp01(t); return 1 - t * t * t; }
        /// <summary>Settling harder: a page that slides over the whole width.</summary>
        public static double EaseOutStrong(double t) { t = 1 - Clamp01(t); return 1 - t * t * t * t * t; }
        /// <summary>Slow, fast, slow: something that travels from one place to another.</summary>
        public static double EaseInOut(double t) { t = Clamp01(t); return t < 0.5 ? 4 * t * t * t : 1 - Math.Pow(-2 * t + 2, 3) / 2; }

        // ---- the steps ----
        internal static void Add(IMotionItem item)
        {
            if (item == null || Active.Contains(item)) return;
            if (_guard == null)
            {
                _guard = new Timer { Interval = 150 };
                _guard.Tick += delegate { if (Now - _lastStep > 0.12) Step(); };
                Form.FrameStarts += Step;
            }
            if (Active.Count == 0) { _lastStep = Now; _guard.Start(); }
            Active.Add(item);
            NextFrameOf(item);
        }

        static void NextFrameOf(IMotionItem item)
        {
            Control c = item.Owner;
            Form f = c != null && !c.IsDisposed ? c.FindForm() : null;
            if (f != null) f.NextFrame();
        }

        internal static void Remove(IMotionItem item) { Active.Remove(item); }

        /// <summary>true when a movement can be shown right now (else the caller jumps to the end state).</summary>
        internal static bool CanAnimate { get { return Enabled; } }

        static void Step()
        {
            if (Active.Count == 0) return;
            _lastStep = Now;
            Scratch.Clear(); Scratch.AddRange(Active);   // a step may start or end other movements
            foreach (IMotionItem m in Scratch)
            {
                bool more;
                // a movement that fails must still END: a page transition that simply stopped would leave its layer
                // over the page for good
                try { more = m.Step(_lastStep); } catch { more = false; try { m.End(); } catch { } }
                if (!more) Active.Remove(m);
            }
            Scratch.Clear();
            if (Active.Count == 0) { _guard.Stop(); return; }
            foreach (IMotionItem m in Active) NextFrameOf(m);
        }

        /// <summary>Ends every movement at its end state (the setting was switched off).</summary>
        static void FinishAll()
        {
            Scratch.Clear(); Scratch.AddRange(Active);
            foreach (IMotionItem m in Scratch) { try { m.End(); } catch { } }
            Scratch.Clear(); Active.Clear();
        }
    }

    interface IMotionItem
    {
        /// <summary>One step; false = finished (the item is taken off the list).</summary>
        bool Step(double now);
        /// <summary>Jump to the end state now.</summary>
        void End();
        /// <summary>The control the movement is seen in (its window gives the frames), or null.</summary>
        Control Owner { get; }
    }

    /// <summary>
    /// A movement without an end: show is given the seconds since it began with each picture of the screen, sixty a second
    /// at the most, and 0 - the control at rest - when the control is not seen or the animations are off. Unseen it costs one look
    /// at the control ten times a second.
    /// </summary>
    sealed class Endless : IMotionItem, IDisposable
    {
        readonly Control _owner;
        readonly Action<double> _show;
        readonly Timer _wait = new Timer { Interval = 100 };
        readonly double _start = Motion.Now;
        double _last;

        public Endless(Control owner, Action<double> show)
        {
            _owner = owner; _show = show;
            _wait.Tick += delegate { if (Motion.CanAnimate && _owner.Visible) Motion.Add(this); };
            _wait.Start();
        }

        bool IMotionItem.Step(double now)
        {
            bool seen = _owner.Visible && Motion.CanAnimate;
            if (seen && now - _last < 0.015) return true;
            _last = now;
            _show(seen ? now - _start : 0);
            return seen;
        }
        void IMotionItem.End() { _show(0); }
        Control IMotionItem.Owner { get { return _owner; } }
        public void Dispose() { _wait.Dispose(); Motion.Remove(this); }
    }

    /// <summary>
    /// A number that moves to its target over a duration instead of jumping there: how much of a highlight shows
    /// (0..1), where a switch knob is, how far a list is scrolled. Painting code reads Value, which is computed
    /// from the clock at that moment. Turning round half-way starts from where the value is and takes the share of
    /// the duration that is left to go, so a pointer that only brushes a button does not start a full fade.
    /// </summary>
    public sealed class Fade : IMotionItem
    {
        readonly Control _owner;
        readonly Action _changed;
        double _from, _to, _start, _seconds;
        bool _active;

        /// <summary>owner is repainted while the value moves; changed (may be null) replaces that repaint.</summary>
        public Fade(Control owner, double initial, Action changed) { _owner = owner; _from = _to = initial; _changed = changed; }
        public Fade(Control owner, double initial) : this(owner, initial, null) { }

        public double Target { get { return _to; } }
        public bool IsMoving { get { return _active; } }
        /// <summary>The control the value belongs to (its window gives the frames).</summary>
        Control IMotionItem.Owner { get { return _owner; } }

        public double Value
        {
            get
            {
                if (!_active || Motion.Settled) return _to;
                double t = (Motion.Now - _start) / _seconds;
                if (t >= 1) return _to;
                return _from + (_to - _from) * Motion.EaseOut(t);
            }
        }

        /// <summary>Moves to target; baseSeconds = the time a full 0..1 move takes (a Motion constant), span = what "full" is for this value.</summary>
        public void To(double target, double baseSeconds, double span)
        {
            double cur = Value;
            if (Math.Abs(target - _to) < 1e-9 && (_active || Math.Abs(cur - target) < 1e-9)) return;
            bool show = Motion.CanAnimate && _owner != null && !_owner.IsDisposed && _owner.IsHandleCreated && _owner.Visible;
            double share = span > 0 ? Math.Min(1.0, Math.Abs(target - cur) / span) : 1.0;
            double seconds = Motion.Seconds(baseSeconds) * Math.Max(0.35, share);
            if (!show || seconds < 0.005) { Jump(target); return; }
            _from = cur; _to = target; _start = Motion.Now; _seconds = seconds; _active = true;
            Motion.Add(this);
        }

        public void To(double target, double baseSeconds) { To(target, baseSeconds, 1.0); }

        /// <summary>Sets the value at once.</summary>
        public void Jump(double target)
        {
            bool was = _active || Math.Abs(_to - target) > 1e-9;
            _active = false; _from = _to = target;
            Motion.Remove(this);
            if (was) Notify();
        }

        void Notify()
        {
            if (_owner != null && _owner.IsDisposed) return;
            if (_changed != null) _changed();
            else if (_owner != null) _owner.Invalidate();
        }

        bool IMotionItem.Step(double now)
        {
            if (!_active) return false;
            if (_owner != null && _owner.IsDisposed) { _active = false; return false; }
            bool more = now - _start < _seconds;
            if (!more) { _active = false; _from = _to; }
            Notify();
            return more;
        }

        void IMotionItem.End() { _active = false; _from = _to; Notify(); }
    }

    /// <summary>
    /// The mouse wheel of a control that scrolls (ScrollHost, ParamPanel, DarkListView): a whole notch glides - the
    /// place moves to the new one over a moment, and further notches while it is on its way add to where it is going;
    /// the small steps a precision touchpad sends (a few units instead of 120, many times a second) move it at once and
    /// exactly - the fingers are the easing there. (Before, those steps were lost: delta / 120 in whole numbers is
    /// 0.) The position is a function of time (Fade), so a slow repaint shows fewer steps of a glide, never a longer one.
    /// The three controls each carried a copy of this, and a fix to the glide had to be made three
    /// times; they say where they are, how far they go, how they move at once and how they show a place of the glide.
    /// </summary>
    public sealed class WheelGlide
    {
        readonly Control _owner;
        readonly Func<int> _position, _max;
        readonly Action<int> _step, _show;
        Fade _fade;
        double _rest;   // the fraction of a pixel a small wheel step left over

        /// <summary>position: the scroll now; max: the furthest; step: a move at once by that many pixels; show: a place of the glide.</summary>
        public WheelGlide(Control owner, Func<int> position, Func<int> max, Action<int> step, Action<int> show)
        {
            _owner = owner; _position = position; _max = max; _step = step; _show = show;
        }

        /// <summary>A wheel message: delta in wheel units (120 = a notch), notchPx = how far a notch goes, span = the glide's full move (Fade.To).</summary>
        public void Wheel(int delta, int notchPx, int span)
        {
            if (Math.Abs(delta) >= 120) { _rest = 0; GlideBy((int)Math.Round(-(delta / 120.0) * notchPx), span); return; }
            double px = -(delta / 120.0) * notchPx + _rest;
            int whole = (int)Math.Truncate(px);
            _rest = px - whole;
            if (whole != 0) _step(whole);
        }

        void GlideBy(int px, int span)
        {
            int from = _fade != null && _fade.IsMoving ? (int)Math.Round(_fade.Target) : _position();
            int to = Math.Max(0, Math.Min(_max(), from + px));
            if (_fade == null) _fade = new Fade(_owner, _position(), delegate { _show((int)Math.Round(_fade.Value)); });
            else if (!_fade.IsMoving) _fade.Jump(_position());
            _fade.To(to, Motion.Scroll, span);
        }

        /// <summary>Every other way of scrolling is immediate: a glide on its way ends at v.</summary>
        public void Stop(int v) { if (_fade != null && _fade.IsMoving) _fade.Jump(v); }
    }

    /// <summary>
    /// The fading levels of the numbered parts of one control - the rows of a list: the highlight under the pointer
    /// leaves the row it was on while it comes up on the next, the selection likewise. A part without an entry is
    /// simply on or off; entries are made when a part changes and dropped once they have come to rest at "off".
    /// </summary>
    public sealed class FadeSet
    {
        readonly Control _owner;
        readonly Dictionary<int, Fade> _fades = new Dictionary<int, Fade>();

        /// <summary>The owner is painted anew on every tick while a part of it fades.</summary>
        public FadeSet(Control owner) { _owner = owner; }

        /// <summary>How much of the "on" look part `key` shows; `on` = its state, used while it has no fade.</summary>
        public double Level(int key, bool on)
        {
            Fade f;
            // a fade at rest says nothing: the state is what counts (it may have changed without passing through Set)
            return _fades.TryGetValue(key, out f) && f.IsMoving ? f.Value : (on ? 1.0 : 0.0);
        }

        /// <summary>Part `key` (ignored when negative) goes on or off.</summary>
        public void Set(int key, bool on, double secondsIn, double secondsOut)
        {
            if (key < 0) return;
            Fade f;
            if (!_fades.TryGetValue(key, out f))
            {
                if (_fades.Count > 24) Prune();
                f = new Fade(_owner, on ? 0.0 : 1.0);
                _fades[key] = f;
            }
            f.To(on ? 1.0 : 0.0, on ? secondsIn : secondsOut);
        }

        void Prune()
        {
            var rest = new List<int>();
            foreach (KeyValuePair<int, Fade> kv in _fades) if (!kv.Value.IsMoving && kv.Value.Target < 0.5) rest.Add(kv.Key);
            foreach (int k in rest) _fades.Remove(k);
        }

        /// <summary>The numbers mean other parts now (the list was filled again): every level is simply on or off.</summary>
        public void Clear()
        {
            foreach (Fade f in _fades.Values) f.Jump(f.Target);
            _fades.Clear();
        }
    }

    /// <summary>A movement with a picture of its own per tick (a page transition): frame(0..1, linear) on every tick, done() once at the end.</summary>
    public sealed class Tween : IMotionItem
    {
        readonly Control _owner;
        readonly Action<double> _frame;
        readonly Action _done;
        readonly double _seconds;
        readonly double _start;
        bool _ended;

        Tween(Control owner, double seconds, Action<double> frame, Action done) { _owner = owner; _seconds = seconds; _frame = frame; _done = done; _start = Motion.Now; }

        /// <summary>
        /// Starts a movement seen in owner (its window gives the frames); null when nothing can be shown (the caller goes to
        /// the end state itself).
        /// </summary>
        public static Tween Run(Control owner, double baseSeconds, Action<double> frame, Action done)
        {
            if (!Motion.CanAnimate) return null;
            var t = new Tween(owner, Math.Max(0.01, Motion.Seconds(baseSeconds)), frame, done);
            Motion.Add(t);
            return t;
        }

        Control IMotionItem.Owner { get { return _owner; } }

        public bool Ended { get { return _ended; } }

        /// <summary>Ends the movement now: done() runs, no further frame.</summary>
        public void Finish()
        {
            if (_ended) return;
            _ended = true;
            Motion.Remove(this);
            if (_done != null) _done();
        }

        bool IMotionItem.Step(double now)
        {
            if (_ended) return false;
            double p = (now - _start) / _seconds;
            if (p >= 1) { Finish(); return false; }
            if (_frame != null) _frame(p);
            return !_ended;
        }

        void IMotionItem.End() { Finish(); }
    }
}
