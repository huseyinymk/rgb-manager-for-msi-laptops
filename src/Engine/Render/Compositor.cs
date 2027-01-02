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
    /// A stable copy of one zone's rendered LED colors for the UI (post-brightness). Only what the
    /// pages read: the zone's layout and a "streamed" flag rode along, written every frame and read by nothing.
    /// </summary>
    public class PreviewFrame
    {
        public byte[] Rgb;             // the zone's LEDs × 3, in the zone's order
        public long FrameNo;           // increases with every published frame of this zone
    }

    /// <summary>
    /// One device as the render loop drives it, in a RenderStats snapshot (Settings › Developers › Diagnostics lists them).
    /// The device's key, its own name and "present" went: set every second, read by nothing.
    /// </summary>
    public class DeviceStats
    {
        public string Label = "";      // the zones it drives, for a line: "keyboard", "bar + logo"
        public string[] ZoneIds = new string[0];
        public string[] Modes = new string[0];   // per zone: "software" (streamed) / "hardware" (plays from its memory) / "off"
        public bool Streaming;         // at least one of its zones was streamed in the last frame
        public long FramesSent, FramesSkipped, FramesFailed;
        public double GapMs;           // the longest time between two of its frames in the last second
        public double WriteMs;         // the longest it took to accept a frame in the last second
    }

    /// <summary>Snapshot of the render loop's health, replaced once per second.</summary>
    public class RenderStats
    {
        /// <summary>
        /// Every device the loop drives, in the order of their first zones - the first is the main device (the
        /// keyboard's, on a laptop that has one). At first fields of their own gave the reference machine's
        /// keyboard and its bar + logo controller ("KeyboardMode", "AlcMode", …): ModeOf and Main give the same of any
        /// machine.
        /// </summary>
        public DeviceStats[] Devices = new DeviceStats[0];
        public double Fps;             // measured frames per second of the render thread
        public double FrameMs;         // average work time per frame (without the sleep)
        public long FramesHeld;        // frames (every device) held back while a memory write was in progress

        /// <summary>
        /// What the zone does now: "software" (streamed), "hardware" (plays from its device's memory) or "off" - also for
        /// a zone the loop does not drive. The frames and the stutter of a zone's device are in its DeviceStats (GapMs:
        /// the longest time between two of its frames in the last second - 16.7 ms at 60 fps).
        /// </summary>
        public string ModeOf(string zoneId)
        {
            foreach (DeviceStats d in Devices)
            {
                if (d == null) continue;
                for (int i = 0; i < d.ZoneIds.Length && i < d.Modes.Length; i++) if (d.ZoneIds[i] == zoneId) return d.Modes[i] ?? "off";
            }
            return "off";
        }

        /// <summary>The main device's stats (the device of the first zone); null without devices.</summary>
        public DeviceStats Main { get { return Devices.Length > 0 ? Devices[0] : null; } }

        /// <summary>Every zone with its mode, "keyboard=software, bar=hardware, logo=hardware" (logs, the status command).</summary>
        public string ModesText()
        {
            var parts = new List<string>();
            foreach (DeviceStats d in Devices)
                if (d != null) for (int i = 0; i < d.ZoneIds.Length && i < d.Modes.Length; i++) parts.Add(d.ZoneIds[i] + "=" + (d.Modes[i] ?? "off"));
            return parts.Count == 0 ? "none" : string.Join(", ", parts.ToArray());
        }
    }

    /// <summary>
    /// Composites the layer stack of one zone (bottom → top) into an RGB buffer.
    ///
    /// Threading: every public member takes the internal lock, so SetDesign() may be called from any thread
    /// while Render() runs on the render thread. Render() returns the internal buffer (do not keep it across
    /// calls, do not write into it). The per-LED buffers are made when a layer first needs them - when a stack is built
    /// (SetDesign), at the first frame of a spatial transition, when a transition turns round - and used again after
    /// that: a new stack takes over the buffers of the one it replaces, and a layer that has left gives its own back.
    /// An in-device approximation (HardwareSimulation) is compiled at the first frame that shows
    /// it; the simulation's still picture (the one EvaluateStatic gives the device's memory) is kept until the stack
    /// changes. Brightness is NOT applied here (the RenderLoop does that).
    ///
    /// Layer clocks: a layer keeps its clock across parameter edits (a slider drag never restarts the animation).
    ///
    /// Entrance / exit animations (Layer.Enter / Layer.Exit): a layer that starts to SHOW - active and not
    /// hidden under an opaque full-cover layer - plays its entrance, a layer that stops showing plays its exit, and
    /// both begin in the same frame: SetDesign(design, animate: true) builds the new stack at
    /// once, and the layers that stop showing - gone from the new design, switched off, their trigger or their step
    /// over, or hidden now under a new opaque cover - go on rendering with their exits until those end. So the layer a
    /// trigger's exit uncovers plays its own entrance from the frame that exit begins, and the layer a new cover hides
    /// plays its exit while the cover enters. (Until then the exits played first while the old stack kept rendering -
    /// the "exit phase" -, the new stack waited for them, and an uncovered layer did not enter at all.) Each layer keeps
    /// its place: a layer of the design leaves where it stands, and one the new design has no place for (another
    /// profile) keeps its place among the layers both designs share; between two of those it is drawn above the ones
    /// that arrive - a profile switch shares none, and the old profile's layers leave above the new one's - so that its
    /// exit is seen whole, also when what arrives covers the zone at once (MergeGone). A transition is a per-LED
    /// visibility multiplied into the layer's opacity - it lights nothing by itself, and what lies under the layer
    /// shows through in the meantime, also under an opaque full-cover layer (UpdatePeek). A change that comes while
    /// transitions still play turns them round without a jump: a layer that must leave while it is still entering
    /// leaves from the visibility it reached, one that comes back while it is still leaving enters from where it is
    /// (Slot.From). Only real changes are animated (a profile switch, a trigger firing or ending, a sequence's step,
    /// the lights going off and on); edits on a device page never are, a page plays them on request (PlayTransition).
    /// Transitions need frames, so a design that carries any is streamed in Auto mode (HasTransitions) and they are
    /// off in Hardware mode and on a device that takes no frames (TransitionsEnabled). Their clock stands still while
    /// the loop says so (TransitionsPaused: the controller is not there yet, or a table write holds the frames back),
    /// so nobody misses the first half of a fade.
    /// </summary>
    public class Compositor
    {
        const double SoftEdge = 0.22;          // width of the soft front of the spatial transitions, as a share of the way it travels
        const double SparkleSoft = 0.30;       // the same for the sparkle (how long one LED takes to come up)
        const double ReplayPauseSeconds = 0.45;   // a page's exit preview: the layer stays away this long (what lies under it shows), then it comes back
        const byte KeyboardMiddleUsage = 0x0D;  // HID usage of the J key, where the hands rest: the wave's and the curtain's middle
        /// <summary>Per-layer runtime data. Only touched under _lock.</summary>
        class Slot
        {
            public Layer Layer;
            public IEffect Effect;
            public EffectState State;
            public RenderContext Ctx;      // reused every frame; Ctx.Rgb = Scratch
            public WideKeys.Drawing Wide;  // the picture over the zone's wide keys (IOverKeys), null = the LEDs as they are
            public byte[] Scratch;         // Leds.Length * 3
            public int[] MaskIdx;          // LED indices painted by this layer; null = all
            public bool CoversAll;
            public int OpacityQ;           // opacity * 256 (fixed point)
            public bool Add;               // BlendMode.Add
            public double Start;           // local clock origin (in the caller's time base)
            public bool StartPending;      // Start is set on the next Render()
            public double LastNow;         // for Dt
            public bool HasLastNow;
            public bool Claimed;           // this old slot's state has already been handed to a new slot
            public Slot Heir;              // Build: the slot of the new stack that took this one over (null = none: it is dropped, or it leaves - Gone)
            public bool Active;            // enabled AND every trigger it sits inside is active right now (false for a Gone one)
            public bool Hidden;            // active, but an opaque full-cover layer above it hides it completely (or it sits above TopLayer)
            public bool AboveTop;          // hidden because it sits above the page's focus layer (TopLayer): never drawn
            public bool Covers;            // an opaque full-cover layer: once it is fully there, nothing under it shows
            // the design has no place for the layer any more (another profile): it plays its exit
            // at its place (MergeGone) and is dropped when that is over (Prune)
            public bool Gone;
            public bool MayPeek;           // hidden, it may be drawn while a layer that covers it enters or exits: it was drawn when the change began (UpdatePeek)
            public bool Peek;              // …and in this frame it is drawn at full, showing through (a hidden layer that plays its exit is drawn as one that leaves)
            public bool Drawn;             // drawn in this frame (UpdatePeek): it shows, it plays its exit, or it shows through a covering layer's transition
            public bool WasDrawn;          // Build: the layer was drawn in the stack before this one
            public int Index;              // position in the flattened stack (bottom = 0; -1 for a Gone one)
            public string[] Groups;        // ids of the triggers the layer sits inside, outermost first (empty for a top-level layer)
            public bool IsHardware;        // effect implements IHardwareEffect and has the Hardware cap
            public bool IsStatic;          // effect has the Static cap
            public bool CanApprox;         // effect implements IHardwareApproximation (in-device approximation available)
            public DeviceProgram Approx;   // compiled approximation (HardwareSimulation previews), lazy
            public bool ApproxFailed;
            public byte[] StillPic;        // a key reaction's own picture at T = 0 - its rest colors - for HardwareSimulation (StillPicture)
            // ---- entrance / exit animation ----
            public LayerTransition Enter, Exit;   // the layer's, null when not set
            public bool EnterPending, Entering;   // pending = starts with the next rendered frame
            public double EnterStart;      // transition clock (_tnow)
            public bool ExitPending, Exiting;
            public double ExitStart;
            public bool Replay;            // a page's exit preview: once the exit is over the layer comes back (with its entrance)
            public float[] EnterPos, ExitPos;     // per LED: when the moving edge reaches it, 0..1 (null = the whole layer at once: a fade)
            public double EnterSoft, ExitSoft;
            public int[] TransQ;           // this frame's visibility per LED * 256 while a spatial transition runs (taken on first use)
            // the visibility the layer had when its transition turned round (Freeze): an exit that
            // began while it was still entering leaves from it, an entrance that began while it was still leaving comes from
            // it. One value (FromLevel), or one per LED it paints (From) when the transition that turned round went LED by LED.
            // HasFrom false: an exit leaves from full, an entrance comes from nothing. From is kept as a buffer like TransQ.
            public float[] From;
            public double FromLevel;
            public bool HasFrom;
            // the deck's link that draws this layer together with a front strip's (DeckScenes), null = drawn here;
            // asked again whenever the deck's links changed (DeckVersion). DeckDrew: its last picture came from the deck -
            // its own state stood still meanwhile (RenderCore renews it when the layer draws itself again)
            public object DeckLink;
            public int DeckVersion = -1;
            public bool DeckDrew;
            public bool Shown { get { return Active && !Hidden; } }
            /// <summary>Its entrance or exit is pending or playing: it is not fully there, whatever it covers shows through.</summary>
            public bool InTransition { get { return EnterPending || Entering || Exiting; } }
            /// <summary>It plays its exit to go - it no longer shows, or the lights go off - not as a page's exit preview.</summary>
            public bool Leaving { get { return Exiting && !Replay; } }
        }

        readonly object _lock = new object();
        readonly ZoneInfo _zone;
        readonly LedPoint[] _leds;
        readonly Func<string, IEffect> _resolve;
        readonly Dictionary<int, int> _indexById = new Dictionary<int, int>();
        readonly byte[] _out;

        List<Slot> _slots = new List<Slot>();
        bool _designTransitions;                           // the last Build's design carries an entrance or an exit on a layer that paints (HasTransitionsIn)
        bool _isStatic = true;
        bool _isHardwareCompilable = true;
        bool _isExactHardware = true;
        bool _hwSim;
        byte[] _still;                                     // the still picture the device's memory got (StillPicture), for HardwareSimulation
        bool _stillValid;                                  // …made for the current stack
        volatile string _lastError;
        static long _paramsVersionCounter;

        // key input (IInputEffect layers) and the render-rate / refresh hints of the current stack
        InputState _input;
        long _inputSeq;
        readonly InputFrame _inputFrame = new InputFrame();
        bool _wantsInput, _hasDynamicStatic, _inputDrivenOnly;
        bool _peekInput;            // a layer that shows through a covering layer's transition reacts to key presses (UpdatePeek)
        bool _listening;            // the stack reads the key events: _wantsInput || _peekInput (Listen)
        double _maxFpsHint, _dynamicRefresh;
        HashSet<string> _groups = new HashSet<string>();   // ids of the triggers that are active right now
        int _topLayer = -1;                                // index (flattened stack) of the topmost layer that renders (-1 = all): a device page's layer focus
        List<Layer> _activeLayers = new List<Layer>();     // the layers that render: active and not hidden, stack order
        DeckScenes _deck;                                  // the render loop's deck, for a compositor of a zone of it (Deck)

        // ---- entrance / exit animations ----
        bool _transitionsEnabled = true;                   // false: Hardware mode / screen-off keep-alive / no frames - nothing is animated
        bool _paused;                                      // the transition clock stands still (TransitionsPaused)
        double _tnow, _tLast;                              // the transition clock and the render time it was last advanced at
        bool _hasTLast;
        bool _leavePhase, _leaveRunning;                   // BeginLeave(): every showing layer exits and nothing follows (lights off) - dark until EndLeave(); running = not dark yet
        bool _inTransition;                                // something is animating: the loop renders at the full rate
        bool _hasTransitions;                              // an enabled layer of the design carries an entrance or an exit

        // ---- the slots' per-LED buffers, used again ----
        // A Build made a picture for every new layer and, for every layer with an entrance or an exit, the positions of
        // its LEDs along the way (and a distance array to work them out) - on a 4096-LED zone about 100 KB at every
        // profile switch or trigger (measured 95-128 KB), garbage a moment later. A slot now takes over the buffers of the
        // slot it replaces and fills them again; the buffers of the slots a Build drops wait here for the next new slot
        // (all of the zone's size). Under _lock, as everything else of the slots.
        readonly Stack<byte[]> _freePictures = new Stack<byte[]>();
        readonly Stack<float[]> _freePositions = new Stack<float[]>();
        readonly Stack<int[]> _freeVisibility = new Stack<int[]>();
        const int MaxFreeBuffers = 64;                     // of each kind: a design with more layers makes the rest anew
        double[] _distances;                               // PreparePositions' scratch: each LED's distance along the way

        /// <param name="zone">The zone the stack renders on (passed to effects in RenderContext.Zone); its LED array is kept by reference, never mutated.</param>
        /// <param name="resolve">Effect lookup by id (e.g. EffectRegistry.Get, or a zone's Capabilities.ResolverFor over it - the app's). A null result skips the layer.</param>
        public Compositor(ZoneInfo zone, Func<string, IEffect> resolve)
        {
            if (zone == null) throw new ArgumentNullException("zone");
            LedPoint[] leds = zone.Leds;
            _zone = zone;
            _leds = leds;
            _resolve = resolve;
            _out = new byte[leds.Length * 3];
            for (int i = 0; i < leds.Length; i++) _indexById[leds[i].Id] = i;
        }

        public LedPoint[] Leds { get { return _leds; } }

        public ZoneInfo Zone { get { return _zone; } }

        /// <summary>
        /// Last exception message raised by an effect or the resolver, "&lt;effect id&gt;: …", or null - also one met while the
        /// still picture of the device's memory was made (NoteError). The layer is left out while its effect throws; the
        /// render loop reads this every frame and makes a new message its own LastError and a line for the log
        /// (RenderLoop.NoteEffectErrors: until then only the self-test read it).
        /// </summary>
        public string LastError { get { return _lastError; } }

        /// <summary>
        /// An effect of this stack that threw outside a frame - StillBuilder asking a layer's program
        /// or key reaction for the device's memory: the message becomes LastError, as an effect's error in a frame does, so
        /// the render loop reports it (NoteEffectErrors). It was swallowed there, and the device got the layer's still color
        /// in place of its animation with nothing in Diagnostics or the log. Any thread.
        /// </summary>
        public void NoteError(string error) { if (error != null) _lastError = error; }

        // The stack's properties below go by the layers that show, as the stack settles: enabled,
        // inside active triggers (a sequence's current step), their effect known, a LED of the zone in their mask,
        // not hidden under an opaque full-cover
        // layer nor above the page's focus layer - ActiveLayers. A layer that is not there counts for nothing: an animation
        // under a static cover leaves the stack static. (They said "every enabled layer".)

        /// <summary>true when every layer that shows (ActiveLayers) has an effect with EffectCaps.Static (true for an empty stack).</summary>
        public bool IsStatic { get { lock (_lock) return _isStatic; } }

        /// <summary>
        /// true when every layer that shows is static, an exact hardware effect or has an in-device approximation: the
        /// device's memory can hold a form of the stack (Hardware mode and the screen-off keep-alive take it - mixed layers
        /// as StillBuilder gives them to the memory, see IsExactHardware).
        /// </summary>
        public bool IsHardwareCompilable { get { lock (_lock) return _isHardwareCompilable; } }

        /// <summary>
        /// true when every layer that shows is static or an EXACT hardware effect (IHardwareEffect), and the memory can
        /// hold how they mix: the device can play the stack itself with no loss, so Auto mode prefers the device over
        /// streaming. The memory gives a LED to the topmost layer there (StillBuilder): a program or
        /// a key reaction plays as it is, at its opacity over black, a still color is the stack's mix at T = 0. So a layer
        /// that moves under full opacity or added over a layer under it, and a still layer or a key reaction under full
        /// opacity or added over a layer that moves, make it false (DeviceMix) - until then Auto played such a stack from
        /// the memory: a red under a half-opaque Breathing was gone on the device, a Breathing under a half-opaque color
        /// stood still at its first picture, while the preview and the stream showed the mix.
        /// </summary>
        public bool IsExactHardware { get { lock (_lock) return _isExactHardware; } }

        /// <summary>
        /// true: Render() and RenderFrom() show what the device plays from its memory (the zone is in Hardware mode or
        /// played by its device in Auto mode): what StillBuilder gives the memory - the still picture (StillPicture), a
        /// program's layer as its program at its opacity over black (approximable software layers simulated by their
        /// device program), a key reaction over its still color (DeviceKind, ApplyDevice). It blended
        /// every layer with what lies under it as a stream does, and showed a mix of layers the device did not play.
        /// false (default): exact software rendering. Set only: the loop and the tools say what they want, nobody asks
        /// (the same for Input, TransitionsEnabled, ActiveGroups and TopLayer, whose get halves had no
        /// caller - ActiveGroups' made a copy for nobody).
        /// </summary>
        public bool HardwareSimulation
        {
            set { lock (_lock) _hwSim = value; }
        }

        /// <summary>
        /// The render loop's deck, handed to the compositors of its zones - the keyboard and
        /// the strips along the front edge -: a layer that both designs have plays once for them, and this compositor shows
        /// its zone's part of it (DeckScenes). Set once; null = every layer is drawn here, as for any other compositor.
        /// </summary>
        public DeckScenes Deck
        {
            set { lock (_lock) _deck = value; }
        }

        /// <summary>The key event bus the input-driven layers read from (set once by the render loop; null = no key input).</summary>
        public InputState Input
        {
            set { lock (_lock) { _input = value; _inputSeq = -1; } }
        }

        /// <summary>
        /// true when a layer that shows reacts to key presses (the app then listens through RawInput) - also one that only
        /// shows through a covering layer's entrance or exit right now.
        /// </summary>
        public bool WantsInput { get { lock (_lock) return _listening; } }

        /// <summary>
        /// true when the stack animates only in response to key presses (every non-static layer that shows is an
        /// IInputEffect, and there is one): once the keys have been quiet for a while nothing moves any more, so the loop
        /// may pace itself down until the next key event wakes it. Not while something else moves for a while: a transition,
        /// or a layer's burst (IBurstAnimation: with a key reaction in the stack the
        /// battery gauge's charging light, 30 fps, was paced down to 10 once the keys were quiet).
        /// </summary>
        public bool InputDrivenOnly { get { lock (_lock) return _inputDrivenOnly && !_inTransition && !Bursting(); } }

        /// <summary>Under _lock. A layer of the stack asks for frames of its own right now (its IBurstAnimation.BurstFps is above 0: a static layer that moves for a while, an indicator that pulses, a turning pattern).</summary>
        bool Bursting()
        {
            foreach (Slot s in _bursts) if (BurstFpsOf(s) > 0) return true;
            return false;
        }

        /// <summary>
        /// Under _lock. A layer's burst, asked at every frame (the burst begins and ends without a design push). An
        /// effect whose BurstFps throws counts as moving at the full rate - as an animated layer without a hint does - and
        /// its error is kept (LastError). It was asked bare from the render loop's pacing, outside the
        /// frame's guard: one throw ended the render thread for the session.
        /// </summary>
        double BurstFpsOf(Slot s)
        {
            // each layer by its own state: a battery gauge that shows no charging light no longer
            // asks for frames because another one does
            IBurstAnimation b = (IBurstAnimation)s.Effect;
            try { return b.BurstFps(s.State); }
            catch (Exception ex) { _lastError = b.Id + ": BurstFps: " + ex.Message; return double.PositiveInfinity; }
        }

        /// <summary>
        /// Highest frame rate the animated layers that show ask for: 0 when every layer that shows is static, +∞ when an
        /// animated one carries no IFrameRateHint (full rate), else the largest hint - and +∞ while a transition runs, at
        /// least a layer's burst while it lasts. Lets the loop stream a slow-changing stack (clock, indicators) at a
        /// few frames per second.
        /// </summary>
        public double MaxFpsHint
        {
            get
            {
                lock (_lock)
                {
                    if (_inTransition) return double.PositiveInfinity;
                    double f = _maxFpsHint;
                    // asked at every frame: the burst begins and ends without a design push
                    foreach (Slot s in _bursts) { double w = BurstFpsOf(s); if (w > f) f = w; }
                    return f;
                }
            }
        }

        /// <summary>
        /// true when an enabled layer of the design (inside an idle trigger too) that paints a LED of the zone has an
        /// entrance or an exit animation, and they are enabled - or while one plays. Such a design is streamed in Auto mode even when the
        /// device could play it by itself: a transition needs frames, and switching a controller between its own
        /// programs and a stream costs a dark table write - a black blink right where a fade should begin.
        /// "While one plays": the layers a new design has no place for leave with their exits
        /// beside it, and a design without transitions of its own - a static color the device could keep - is streamed
        /// until they are over, as the exit phase kept the old design streamed until then.
        /// </summary>
        public bool HasTransitions { get { lock (_lock) return _hasTransitions || _inTransition; } }

        /// <summary>
        /// true when an enabled trigger of the design asks for something that comes and goes many times an hour - a
        /// key held down, a timer (TriggerKinds.IsFrequent). Every change is a new picture: the loop streams
        /// such a zone in Auto mode, because played from the device's memory each change would be a flash write. A
        /// device that takes no stream cannot be streamed: there the trigger engine holds such conditions still instead
        /// (TriggerEngine.ZoneStreams).
        /// </summary>
        public bool ChangesOften { get { lock (_lock) return _changesOften; } }
        bool _changesOften;
        Slot[] _bursts = new Slot[0];   // the layers whose effect may ask for frames of its own (IBurstAnimation: the battery gauge while it charges, a pulse, a turning pattern)

        /// <summary>true while something is animating: an entrance, an exit, a leave, a page's preview.</summary>
        public bool InTransition { get { lock (_lock) return _inTransition; } }

        /// <summary>
        /// false: no entrance or exit is played (the zone is in Hardware mode, the screen-off keep-alive plays from the
        /// device memory, or the device takes no frames). Switching it off ends whatever is running at once, and
        /// HasTransitions follows at once, either way.
        /// </summary>
        public bool TransitionsEnabled
        {
            set
            {
                lock (_lock)
                {
                    if (_transitionsEnabled == value) return;
                    _transitionsEnabled = value;
                    if (!value) FinishTransitionsLocked();
                    // switched off, HasTransitions stayed true until the next SetDesign - only a
                    // running exit phase rebuilt it: an Auto design with an entrance or an exit stayed streamed through a
                    // screen-off keep-alive on a device without StandbyPrograms (the loop sets this every frame, without
                    // a design push)
                    _hasTransitions = value && _designTransitions;
                }
            }
        }

        /// <summary>
        /// true: the transition clock stands still (the effects' own clocks run on). The loop sets it while the
        /// controller is not there yet or a table write holds the frames back: a fade nobody can see has not begun.
        /// </summary>
        public bool TransitionsPaused { set { lock (_lock) _paused = value; } }

        /// <summary>
        /// Ends every running transition at once: entering layers are fully there, leaving ones are gone (the ones the
        /// design has no place for dropped), a leave is over (dark).
        /// </summary>
        public void FinishTransitions() { lock (_lock) FinishTransitionsLocked(); }

        void FinishTransitionsLocked()
        {
            foreach (Slot s in _slots)
            {
                s.EnterPending = false; s.Entering = false; s.Replay = false;
                // (a leave that is over keeps its exits, and what they left from: dark until EndLeave)
                if (!_leavePhase) { s.ExitPending = false; s.Exiting = false; ClearFrom(s); }
            }
            Prune();
            _leaveRunning = false;
            _inTransition = false;
            Repeek();   // every covering layer is fully there (or the zone is dark): nothing shows through any more
        }

        /// <summary>
        /// The lights go off (main brightness 0, the zone switched off). exits = they were on: every showing layer with
        /// an exit plays it and nothing follows; false = they were not on (the zone's first frame comes with the lights
        /// off - the app started at a main brightness of 0): nothing plays. Returns false when nothing plays - the caller
        /// darkens at once. Either way the stack is in its leave from now on: while Leaving is true the caller keeps
        /// rendering with the brightness from before, afterwards Render() is black until EndLeave(), which brings the
        /// layers that show back with their entrances. With nothing to play the stack did not
        /// enter its leave at all: when the lights came back there was no leave to end, and a layer with an entrance but
        /// no exit was simply there - also after a start with the lights off.
        /// </summary>
        public bool BeginLeave(bool exits)
        {
            lock (_lock)
            {
                if (_leavePhase) return _leaveRunning;   // in its leave already (the caller asks once per lights-off)
                bool any = false;
                if (exits && _transitionsEnabled)
                    foreach (Slot s in _slots)
                    {
                        if (!s.Drawn || s.Exit == null) continue;
                        // from the visibility it has now: one still entering leaves from where its entrance got
                        // to, one that leaves already - its trigger ended a moment ago - goes on
                        if (StartExit(s)) any = true;
                    }
                _leavePhase = true;
                // nothing to play: dark at once - the caller switches the zone off, which ends what was still moving
                // (FinishTransitions keeps the exits of a leave: EndLeave drops them)
                if (!any) { _leaveRunning = false; return false; }
                // a layer without an exit of its own goes with the last of the others: it stays until the phase ends.
                // Nothing follows a leave: only what is drawn now may show through the exits (a layer hidden until now would
                // flash up under them and vanish with the rest)
                foreach (Slot s in _slots) s.MayPeek = s.Drawn;
                _leaveRunning = true; _inTransition = true;
                Repeek();
                return true;
            }
        }

        /// <summary>true while a leave started by BeginLeave() is still playing.</summary>
        public bool Leaving { get { lock (_lock) return _leavePhase && _leaveRunning; } }

        /// <summary>
        /// The lights are back: the showing layers play their entrances. After a leave that was over - or one that had
        /// nothing to play, dark at once (BeginLeave) - they come from nothing, and every exit is dropped - the layers the
        /// design has no place for with them. Before it was over: a showing layer whose exit was
        /// still playing enters from where it is, one that had not begun to leave (no exit of its own: it stays until the
        /// others are gone) goes on as it is - each of them had its entrance start from nothing again (a flash to dark in
        /// the middle of the fade out, or out of full light) -, and a layer that does not show goes on leaving to the end
        /// of its exit: one that was leaving for a change when the lights went off (its trigger or its step over, the
        /// old profile's, hidden now under a new cover), or one that showed through a cover's transition and began to
        /// leave with the lights. Their exits were dropped with the others: the red of a trigger or
        /// a step that was over and the old profile's vanished at once, and a base under a new cover popped up to full
        /// through the cover's entrance. A showing layer without an entrance is there at once, as always.
        /// It took an "enter" flag for a leave that is called off without entrances; every caller
        /// passed true.
        /// </summary>
        public void EndLeave()
        {
            lock (_lock)
            {
                bool dark = _leavePhase && !_leaveRunning;   // the leave was over: nothing showed
                _leavePhase = false; _leaveRunning = false;
                bool any = false;
                foreach (Slot s in _slots)
                {
                    // what showed through the exits may go on showing through the entrances - after a finished leave nothing did
                    bool showing = !s.Gone && (s.Shown || (!dark && s.Peek));
                    s.MayPeek = !dark && s.Drawn;
                    bool enters = _transitionsEnabled && showing && s.Enter != null;
                    if (enters && dark) { DropTransitions(s); s.EnterPending = true; }
                    else if (enters && s.Exiting) ComeBack(s);
                    else if (s.Exiting && (showing || dark))
                    {
                        // its exit is dropped: it shows (there at once, no entrance), or the leave was over (gone)
                        s.ExitPending = false; s.Exiting = false; s.Replay = false;
                        if (!s.EnterPending && !s.Entering) ClearFrom(s);
                    }
                    // (one that does not show and was leaving goes on from where its exit is: AdvanceTransitions ends
                    // it, and drops it when the design has no place for it)
                    if (s.InTransition) any = true;
                }
                Prune();
                _inTransition = any;
                Repeek();
            }
        }

        /// <summary>
        /// A device page plays a layer's entrance or exit on request (edits themselves are never animated). The exit
        /// preview brings the layer back afterwards - with its entrance when it has one. False when the layer does
        /// not show right now, has no such transition, or transitions are off.
        /// </summary>
        public bool PlayTransition(string layerId, bool exit)
        {
            if (layerId == null) return false;
            lock (_lock)
            {
                if (!_transitionsEnabled || _leavePhase) return false;
                foreach (Slot s in _slots)
                {
                    if (s.Gone || s.Layer.Id != layerId || !(s.Shown || s.Peek)) continue;
                    if (exit)
                    {
                        if (s.Exit == null) return false;
                        if (s.Entering || s.EnterPending) Freeze(s); else ClearFrom(s);   // from where its entrance got to
                        s.EnterPending = false; s.Entering = false;
                        s.Exiting = true; s.ExitPending = true; s.Replay = true;
                    }
                    else
                    {
                        if (s.Enter == null) return false;
                        DropTransitions(s);
                        s.EnterPending = true;
                    }
                    // the preview shows the transition as the real one looks: over what lies under the layer (a trigger's
                    // layer arriving over the base, or leaving it)
                    foreach (Slot o in _slots) o.MayPeek = true;
                    _inTransition = true;
                    Repeek();
                    return true;
                }
                return false;
            }
        }

        /// <summary>
        /// Restarts the layers inside a trigger: fresh state, T = 0 at the next frame. A "times" run starts every
        /// pass this way, and the start-up trigger once the lighting controllers are reachable (at boot the
        /// reference machine's controllers enumerate a second or two after the app, and the sweep had passed before its
        /// keyboard was there). Any thread.
        /// </summary>
        public void RestartGroup(string triggerId) { RestartGroup(triggerId, false); }

        /// <summary>
        /// Like RestartGroup(triggerId); withEntrance = the layers' entrances start again as well - the start-up
        /// trigger, whose layers had been playing to a controller that was not there yet. A new pass of a "times" run
        /// does not: a layer enters once, when it arrives. A layer that is leaving is left as it
        /// is: its exit shows its animation running on - started afresh in the middle of it, its picture jumped.
        /// </summary>
        public void RestartGroup(string triggerId, bool withEntrance)
        {
            if (triggerId == null) return;
            lock (_lock)
            {
                bool entering = false;
                foreach (Slot s in _slots)
                {
                    if (s.Groups == null || Array.IndexOf(s.Groups, triggerId) < 0 || s.Leaving) continue;
                    s.State = new EffectState();
                    s.State.ParamsVersion = System.Threading.Interlocked.Increment(ref _paramsVersionCounter);
                    s.Ctx.State = s.State;
                    s.StartPending = true;
                    s.HasLastNow = false;
                    if (withEntrance && _transitionsEnabled && !_leavePhase && (s.Shown || s.Peek) && s.Enter != null && !s.Exiting)
                    {
                        s.Entering = false; s.EnterPending = true; ClearFrom(s); _inTransition = true; entering = true;
                    }
                }
                if (!entering) return;
                // what showed may show through the entrances, what did not (the start: nothing showed yet) stays hidden
                foreach (Slot s in _slots) s.MayPeek = s.Drawn;
                Repeek();
            }
        }

        /// <summary>Seconds between re-evaluations of the IDynamicStatic layers (0 = the stack has none).</summary>
        public double DynamicRefreshSeconds { get { lock (_lock) return _dynamicRefresh; } }

        /// <summary>
        /// true when an enabled static layer depends on outside state (IDynamicStatic): Auto mode streams it rather than
        /// write a table per change (RenderLoop.ZoneMode).
        /// </summary>
        public bool HasDynamicStatic { get { lock (_lock) return _hasDynamicStatic; } }

        /// <summary>
        /// Ids of the triggers that are active right now. A layer takes part when it is enabled and every trigger
        /// it sits inside is in this set; top-level layers always do. Set it (a copy is taken), then call SetDesign again.
        /// </summary>
        public ICollection<string> ActiveGroups
        {
            set { lock (_lock) _groups = value != null ? new HashSet<string>(value) : new HashSet<string>(); }
        }

        /// <summary>
        /// Index (into the flattened stack, DeviceDesign.Flatten, bottom = 0) of the topmost layer that renders, -1
        /// for all. A device page sets it to the layer being edited: the layers above are left out, so that layer
        /// is seen whatever sits on top of it. Set it, then call SetDesign again.
        /// </summary>
        public int TopLayer
        {
            set { lock (_lock) _topLayer = value; }
        }

        /// <summary>
        /// The layers that actually render, bottom → top: enabled, their triggers active, and not buried under
        /// an opaque full-cover layer (a static color on top of an animation hides it — and then neither the
        /// render nor the hardware compiler spends anything on it). The stack as it settles: while a covering layer
        /// enters or exits, Render() draws what it covers too, and the layers that stop showing
        /// while their exits play - none of them is here. Do not mutate.
        /// </summary>
        public IList<Layer> ActiveLayers { get { lock (_lock) return _activeLayers; } }

        /// <summary>The resolved effect of a layer of the current design (null when the layer is unknown or unresolved).</summary>
        public IEffect EffectOf(Layer l)
        {
            lock (_lock)
            {
                Slot s = FindSlot(l);
                return s == null ? null : s.Effect;
            }
        }

        /// <summary>
        /// The opacity a layer of the current design is drawn with, in 256ths (0 = not drawn): the frames' quantization
        /// (ChannelGain.Q), which StillBuilder gives the device's memory too (it looked at the layer's
        /// opacity only to leave out one of 0, and drew the rest at full). A layer the stack has no slot for: its own
        /// opacity, quantized the same way.
        /// </summary>
        public int OpacityQOf(Layer l)
        {
            if (l == null) return 0;
            lock (_lock)
            {
                Slot s = FindSlot(l);
                return s != null ? s.OpacityQ : ChannelGain.Q(l.Opacity);
            }
        }

        /// <summary>LED indices (into Leds) painted by the layer, or null when the layer covers every LED.</summary>
        public int[] MaskIndicesOf(Layer l)
        {
            lock (_lock)
            {
                Slot s = FindSlot(l);
                if (s == null) return MaskToIndices(l.Mask);
                return s.MaskIdx;
            }
        }

        /// <summary>Index of a LED id in Leds, or -1.</summary>
        public int IndexOf(int ledId)
        {
            int i;
            return _indexById.TryGetValue(ledId, out i) ? i : -1;
        }

        /// <summary>The slot of a layer of the current design (a Gone one - a layer of the design before, leaving - never).</summary>
        Slot FindSlot(Layer l)
        {
            if (l == null) return null;
            for (int i = 0; i < _slots.Count; i++)
            {
                Slot s = _slots[i];
                if (!s.Gone && ReferenceEquals(s.Layer, l)) return s;
            }
            for (int i = 0; i < _slots.Count; i++)
            {
                Slot s = _slots[i];
                if (!s.Gone && s.Layer.Id == l.Id) return s;
            }
            return null;
        }

        /// <summary>
        /// Replaces the layer stack. Any thread. The EffectState of a layer is kept when its Id, EffectId and
        /// Params are unchanged (Json.ValueEquals) - and through a parameter edit when the effect is an
        /// IKeepsStateOnEdit; otherwise the state is reset but the layer CLOCK continues
        /// (parameter edits never restart the animation). Opacity / Mask / Blend / Enabled edits never reset a
        /// layer. The design's layer objects are kept by reference — pass a snapshot the caller does not mutate.
        /// Nothing is animated: an edit shows at once - an exit that was playing ends, an entrance under way goes on.
        /// </summary>
        public void SetDesign(DeviceDesign design) { SetDesign(design, false, false); }

        /// <summary>
        /// Like SetDesign(design); animate = this is a real change of what the zone shows (a profile switch, a
        /// trigger firing or ending, a sequence's step): the new stack is there at once, and in the same frame
        /// the layers that stop showing begin their exits - they go on rendering until those are
        /// over - and the ones that start to show their entrances (see the class summary). skipExits = Windows is
        /// shutting down, and the seconds it grants belong to what comes: the layers that stop showing go at once,
        /// without their exits - the entrances still play (as they did when the exits made the new stack wait, and
        /// skipExits kept it from waiting).
        /// </summary>
        public void SetDesign(DeviceDesign design, bool animate, bool skipExits)
        {
            lock (_lock) Build(design, animate && _transitionsEnabled, skipExits);
        }

        /// <summary>
        /// Under _lock. Builds the slots of a design - at once, the stack the zone settles on. animate = the layers that
        /// start to show play their entrances and, unless skipExits (or the lights are going off: the leave has the
        /// stack), the ones that stop showing their exits, from the same frame; not animated (an edit), what
        /// shows is simply there: an exit that was playing ends, an entrance under way goes on.
        /// </summary>
        void Build(DeviceDesign design, bool animate, bool skipExits)
        {
            // the stack the compositor works with: the effect layers in order, each with the triggers it sits inside
            var layers = new List<Layer>();
            var groupsOf = new List<string[]>();
            var activeOf = new List<bool>();
            var slots = new List<Slot>();
            var active = new List<Layer>();
            var painting = new HashSet<Layer>();   // the layers that paint a LED of the zone: their effect known, a mask with its LEDs
            bool allStatic = true, allCompilable = true, allExact = true;
            bool wantsInput = false, hasDynamic = false, animatedOther = false;
            double maxFps = 0, refresh = 0;
            var bursts = new List<Slot>();
            {
                if (design != null && design.Layers != null) Flatten(design.Layers, new List<string>(), true, _groups, layers, groupsOf, activeOf);
                for (int i = 0; i < _slots.Count; i++) { _slots[i].Claimed = false; _slots[i].Heir = null; }
                for (int i = 0; i < layers.Count; i++)
                {
                    Layer l = layers[i];
                    IEffect fx = Resolve(l.EffectId);
                    if (fx == null) continue;

                    var s = new Slot();
                    s.Layer = l;
                    s.Effect = fx;
                    s.Index = i;
                    s.Groups = groupsOf[i];
                    s.CoversAll = l.CoversAll;
                    Slot old = FindOldSlot(l.Id);
                    if (old != null) old.Heir = s;
                    // an unchanged mask keeps the LED indices the old slot worked out
                    s.MaskIdx = s.CoversAll ? null : old != null && old.MaskIdx != null && SameMask(old.Layer.Mask, l.Mask) ? old.MaskIdx : MaskToIndices(l.Mask);
                    s.OpacityQ = ChannelGain.Q(l.Opacity);   // (0..1 in 256ths, the one quantization of every factor on the way to a device)
                    s.Add = l.Blend == BlendMode.Add;
                    // a layer whose keys were all let go (Layer.PaintsNothing) counts for nothing, as one switched off:
                    // it is not drawn, and it keeps no zone streamed nor from its memory. So does one
                    // whose mask names no LED of this zone (another zone's design taken for it, a package changed): it went
                    // on as an animation that drew nothing, and kept the zone streamed at the full rate
                    s.Active = l.Enabled && activeOf[i] && Paints(s);
                    if (Paints(s)) painting.Add(l);
                    // a layer that is only there at times (ISelfShowing: the volume meter) hides nothing: while it
                    // is away, what lies under it has to be rendered - over every LED it would have blacked the zone out
                    s.Covers = s.CoversAll && s.OpacityQ >= 256 && !s.Add && !(fx is ISelfShowing);
                    EffectCaps caps = fx.Caps;
                    s.IsStatic = (caps & EffectCaps.Static) != 0;
                    s.IsHardware = (caps & EffectCaps.Hardware) != 0 && (fx is IHardwareEffect || fx is IReactiveEffect);
                    s.CanApprox = fx is IHardwareApproximation;
                    s.Enter = l.Enter != null && l.Enter.IsSet ? l.Enter : null;
                    s.Exit = l.Exit != null && l.Exit.IsSet ? l.Exit : null;

                    bool keep = old != null && old.Effect.Id == fx.Id && string.Equals(old.Layer.EffectId, l.EffectId, StringComparison.Ordinal)
                                && Json.ValueEquals(old.Layer.Params, l.Params);
                    if (keep)
                    {
                        // same effect instance and value-equal params: keep the context, scratch buffer and the
                        // parameter bag (same Raw reference) so EffectConfig caches survive the design push
                        s.State = old.State;
                        s.Ctx = old.Ctx;
                        s.Scratch = old.Scratch;
                        s.Wide = old.Wide;
                        s.Ctx.Rgb = s.Scratch;
                        s.Approx = old.Approx; s.ApproxFailed = old.ApproxFailed;
                        if (!ReferenceEquals(old.Effect, fx) || s.Ctx.Params == null)
                            s.Ctx.Params = new EffectParams(EffectParams.WithDefaults(l.Params, fx.Params));
                    }
                    else
                    {
                        // an edit of an effect that says its running animation outlives one (IKeepsStateOnEdit) keeps
                        // the state; the new version rebuilds its parameter cache. Any other change starts afresh.
                        bool keepLive = old != null && fx is IKeepsStateOnEdit && old.Effect.Id == fx.Id
                                        && string.Equals(old.Layer.EffectId, l.EffectId, StringComparison.Ordinal);
                        s.State = keepLive ? old.State : new EffectState();
                        s.State.ParamsVersion = System.Threading.Interlocked.Increment(ref _paramsVersionCounter);
                        s.Scratch = old != null && old.Scratch != null ? old.Scratch : TakePicture();   // (it is cleared before every frame)
                        s.Ctx = new RenderContext();
                        s.Ctx.Leds = _leds;
                        s.Ctx.Rgb = s.Scratch;
                        s.Wide = WideKeys.Drawing.For(fx, _leds);
                        s.Ctx.Zone = _zone;
                        s.Ctx.State = s.State;
                        s.Ctx.Params = new EffectParams(EffectParams.WithDefaults(l.Params, fx.Params));
                        s.StartPending = true;
                        s.HasLastNow = false;
                    }
                    // the LEDs the layer covers (null = all): a meter fills across THESE (GaugeSteps), and
                    // a moving effect turns at the outermost of them (EffectSupport.Extent) -
                    // the same array while the mask stays the same (MaskIdx above), so it tells a new mask by the reference
                    s.Ctx.Mask = s.MaskIdx;
                    // clock continuity: an edited layer keeps running from where it was (but an effect that begins anew then: IStartsOnEdit)…
                    if (old != null)
                    {
                        s.Start = old.Start; s.StartPending = old.StartPending || !keep && fx is IStartsOnEdit;
                        s.LastNow = old.LastNow; s.HasLastNow = old.HasLastNow;
                        // …but a layer that (re)enters the stack — its trigger just fired, or it was switched on —
                        // starts from T = 0, as an animation should when it begins
                        if (!old.Active && s.Active)
                        {
                            s.StartPending = true; s.HasLastNow = false;
                            // …with a fresh state as well: effects keep deadlines in layer time - the next
                            // generation, the next strike, the end of a burn. With the clock back at 0 an old deadline
                            // lies minutes ahead, and the effect stood still until then (Life froze when its trigger
                            // fired a second time; RestartGroup always did it this way)
                            s.State = new EffectState();
                            s.State.ParamsVersion = System.Threading.Interlocked.Increment(ref _paramsVersionCounter);
                            s.Ctx.State = s.State;
                        }
                        // what was drawn counts, also a layer that showed through a covering layer's
                        // transition: one that goes on showing does not arrive again (an entrance would dip it to dark in
                        // the middle), and one that is covered now may go on showing through while the cover enters
                        s.WasDrawn = old.Drawn;
                        s.MayPeek = old.Drawn;
                        s.DeckDrew = old.DeckDrew;   // a kept or live-kept state (above) is the one that stood still
                        s.TransQ = old.TransQ;
                        s.StillPic = old.StillPic; old.StillPic = null;   // filled again with the still picture (StillPicture)
                        s.EnterPos = old.EnterPos; s.ExitPos = old.ExitPos;   // filled again below (PreparePositions)
                        // …with the widths of their edges: a transition that turns round below is read from them before that
                        // (Freeze) - with a width of 0 every LED of a wipe or a sparkle read as fully there or not at all
                        s.EnterSoft = old.EnterSoft; s.ExitSoft = old.ExitSoft;
                        // what is under way goes on (same transition: a changed one is simply there - an entrance done, an
                        // exit over). An exit goes on too: the layer is still leaving, and with the stack no
                        // longer waiting for it, dropping it made the leaving layer vanish in the middle of its fade
                        bool entering = (old.Entering || old.EnterPending) && s.Enter != null && LayerTransition.Same(old.Enter, s.Enter);
                        bool exiting = old.Exiting && s.Exit != null && LayerTransition.Same(old.Exit, s.Exit);
                        if (entering) { s.Entering = old.Entering; s.EnterPending = old.EnterPending; s.EnterStart = old.EnterStart; }
                        if (exiting) { s.Exiting = true; s.ExitPending = old.ExitPending; s.ExitStart = old.ExitStart; s.Replay = old.Replay; }
                        if ((entering || exiting) && old.HasFrom) { s.HasFrom = true; s.FromLevel = old.FromLevel; s.From = old.From; }
                        else Free(old.From);   // (the visibility a transition that is over turned round from: its buffer waits for the next)
                        old.From = null;
                    }
                    slots.Add(s);
                }

                // an opaque full-cover layer hides everything below it: those layers neither render nor count (while it
                // enters or exits they show through all the same - UpdatePeek - but the stack counts as it settles). The
                // layers above the page's focus layer (TopLayer) are left out the same way — without touching
                // Active, so their clocks keep running for when they come back
                bool covered = false;
                for (int i = slots.Count - 1; i >= 0; i--)
                {
                    Slot s = slots[i];
                    if (!s.Active) continue;
                    if (_topLayer >= 0 && s.Index > _topLayer) { s.Hidden = true; s.AboveTop = true; continue; }
                    s.Hidden = covered;
                    if (!covered && s.Covers) covered = true;
                }
                // what changes, all from the same frame: a layer that shows now and was not drawn
                // arrives with its entrance - also one a covering layer's exit uncovers -, one that comes back while it is
                // still leaving enters from where it is, and one that was drawn and shows no longer leaves with its exit:
                // switched off, its trigger or step over (inactive), or hidden under a new opaque cover. A covered one
                // without an exit goes on showing through while the cover enters (MayPeek); an inactive one without an
                // exit is gone at once. With exits off (Windows shutting down, the lights going off) the leaving ones go at
                // once, and so does an exit that was playing
                bool exits = animate && !skipExits && !_leavePhase;
                for (int i = 0; i < slots.Count; i++)
                {
                    Slot s = slots[i];
                    if (s.AboveTop) { DropTransitions(s); continue; }   // (the page's focus hides it: never drawn)
                    if (!animate)
                    {
                        // an edit: what shows is there at once - a layer that was leaving is gone, or simply there again
                        if (s.Leaving) EndExit(s);
                        continue;
                    }
                    if (s.Shown)
                    {
                        if (s.Leaving) { if (!_leavePhase) ComeBack(s); }   // (the lights going off keep their exits: EndLeave brings them back)
                        else if (!s.WasDrawn && s.Enter != null && !s.Entering && !s.EnterPending) { ClearFrom(s); s.EnterPending = true; }
                    }
                    else if (!s.Active)
                    {
                        if (!s.WasDrawn || !exits || !StartExit(s)) DropTransitions(s);
                    }
                    else if (s.WasDrawn && exits && s.Exit != null) StartExit(s);
                    else if (s.Leaving) EndExit(s);   // (exits off: a covered layer that was leaving is gone)
                }
                // the layers the new design has no place for (another profile): each one that was drawn and has an exit
                // plays it where it stood (MergeGone); the others are gone at once - their buffers wait for the next slots
                var gone = new List<Slot>();
                foreach (Slot o in _slots)
                {
                    if (o.Claimed) continue;
                    if (exits && o.Drawn && !o.Gone && o.Exit != null) { o.Active = false; o.Hidden = false; o.MayPeek = false; if (!StartExit(o)) { FreeBuffers(o); continue; } }
                    else if (!(exits && o.Gone && o.Leaving)) { FreeBuffers(o); continue; }   // (one that was leaving already goes on)
                    o.Gone = true; o.Index = -1;
                    gone.Add(o);
                }
                if (gone.Count > 0) slots = MergeGone(slots, gone);
                // (a layer that is not drawn forgets its entrance there; the listener follows once _wantsInput is the new
                // stack's, below - asked here, it went off and on again and the keys of the frame were lost)
                UpdatePeek(slots);

                // how the layers that show mix, LED by LED, against what the device's memory can hold of
                // it (DeviceMix): worked out only when one of them mixes at all - under full opacity, or added
                bool[] painted = null, movingAt = null;
                foreach (Slot s in slots)
                    if (s.Active && !s.Hidden && !s.Gone && s.OpacityQ > 0 && (s.OpacityQ < 256 || s.Add)) { painted = new bool[_leds.Length]; movingAt = new bool[_leds.Length]; break; }
                bool lossy = false;
                bool moving = false;
                for (int i = 0; i < slots.Count; i++)
                {
                    Slot s = slots[i];
                    if (s.InTransition) moving = true;
                    if (s.Gone) continue;   // (its positions are the ones it leaves by, worked out when it was built)
                    PreparePositions(s, false);
                    PreparePositions(s, true);
                    if (!s.Active || s.Hidden) continue;
                    active.Add(s.Layer);
                    IEffect fx = s.Effect;
                    if (!s.IsStatic) allStatic = false;
                    if (!s.IsStatic && !s.IsHardware && !s.CanApprox) allCompilable = false;
                    if (!s.IsStatic && !s.IsHardware) allExact = false;
                    if (painted != null && s.OpacityQ > 0 && DeviceMix(s, painted, movingAt)) lossy = true;
                    if (fx is IInputEffect) wantsInput = true;
                    else if (!s.IsStatic) animatedOther = true;
                    var dyn = fx as IDynamicStatic;
                    if (fx is IBurstAnimation) bursts.Add(s);
                    if (dyn != null && s.IsStatic)
                    {
                        hasDynamic = true;
                        double r = dyn.RefreshSeconds; if (r < 1) r = 1;
                        if (refresh <= 0 || r < refresh) refresh = r;
                    }
                    if (!s.IsStatic)
                    {
                        var hint = fx as IFrameRateHint;
                        double f = hint != null ? Math.Max(1, hint.MaxFps) : double.PositiveInfinity;
                        if (f > maxFps) maxFps = f;
                    }
                }
                // the old slots no new one took over gave their buffers to the free ones above - unless they leave
                _slots = slots;
                _activeLayers = active;
                _isStatic = allStatic;
                _isHardwareCompilable = allCompilable;
                _isExactHardware = allExact && !lossy;
                _stillValid = false;   // the still picture of this stack is made when it is asked for (StillPicture)
                _wantsInput = wantsInput;
                Listen();
                _inputDrivenOnly = wantsInput && !animatedOther;
                _hasDynamicStatic = hasDynamic;
                _maxFpsHint = maxFps;
                _dynamicRefresh = refresh;
                _designTransitions = design != null && design.Layers != null && HasTransitionsIn(design.Layers, painting);
                _hasTransitions = _transitionsEnabled && _designTransitions;
                _changesOften = design != null && design.Layers != null && ChangesOftenIn(design.Layers);
                _bursts = bursts.ToArray();
                if (_leavePhase) _leaveRunning = false;   // the stack that was leaving is gone: dark until the lights are back (EndLeave)
                _inTransition = moving || _leaveRunning;
            }
        }

        /// <summary>
        /// Under _lock (Build). The slots of the new stack with the layers the new design has no place for (gone, leaving
        /// with their exits) put in among them: each keeps its place among the layers both
        /// stacks share - it goes right under the nearest of them that stood above it -, and between two such layers
        /// it is drawn above the ones that arrive; one with no shared layer above it goes to the top. A profile switch
        /// shares no layer at all, and the old profile's layers leave above the new one's. Why above: the exit of the
        /// layer that leaves is then seen whole - also when what arrives covers the zone at once, without an entrance
        /// (under it, an opaque new layer would hide the exit from its first frame) - and what arrives shows as the exit
        /// uncovers it, entering meanwhile, as a trigger's layers leave above the base that comes back under them.
        /// </summary>
        List<Slot> MergeGone(List<Slot> slots, List<Slot> gone)
        {
            var under = new Dictionary<Slot, List<Slot>>();   // a shared layer's new slot -> the gone ones to draw right under it
            var waiting = new List<Slot>();
            foreach (Slot o in _slots)   // the old stack, bottom -> top
            {
                if (gone.Contains(o)) { waiting.Add(o); continue; }
                if (o.Heir == null || waiting.Count == 0) continue;
                under[o.Heir] = waiting;
                waiting = new List<Slot>();
            }
            var merged = new List<Slot>(slots.Count + gone.Count);
            foreach (Slot s in slots)
            {
                List<Slot> g;
                if (under.TryGetValue(s, out g)) merged.AddRange(g);
                merged.Add(s);
            }
            merged.AddRange(waiting);
            return merged;
        }

        /// <summary>
        /// Under _lock (Build). One layer that shows, bottom to top, over what the layers under it
        /// paint - painted: a layer under it paints the LED; moving: the LED's topmost layer so far moves (a program, a key
        /// reaction, an animation) -: true when the device's memory cannot hold how it mixes. The memory gives a LED to its
        /// topmost layer (StillBuilder): a layer that plays a program there plays it alone, at its opacity over black, so one
        /// under full opacity or added loses what it paints over; a still layer and a key reaction show the stack's mix at
        /// T = 0, so one under full opacity or added over a layer that moves freezes it. Then it marks its LEDs.
        /// </summary>
        bool DeviceMix(Slot s, bool[] painted, bool[] moving)
        {
            bool blends = s.OpacityQ < 256 || s.Add;
            bool program = !s.IsStatic && !(s.Effect is IReactiveEffect);
            bool lost = false;
            int[] idx = s.MaskIdx;
            int count = idx != null ? idx.Length : _leds.Length;
            for (int m = 0; m < count; m++)
            {
                int i = idx != null ? idx[m] : m;
                if (blends && (program ? painted[i] : moving[i])) lost = true;
                painted[i] = true;
                moving[i] = !s.IsStatic;
            }
            return lost;
        }

        /// <summary>
        /// Under _lock. Which layers are drawn in this frame (Drawn), and which of the hidden ones show through (Peek) -
        /// A transition is a visibility multiplied into the layer's opacity, and what
        /// lies under the layer shows through while it runs - also under an opaque full-cover layer: a layer it hides is
        /// drawn as long as every covering layer above it is in its entrance or its exit. Until that change such a layer was
        /// hidden throughout, and the transition faded over black - a red trigger layer entering over a blue base had
        /// every LED dark at a quarter of its fade and never showed the blue; the default case, a new layer covers the
        /// zone. Drawn are: a layer that shows; a layer that leaves, while its exit plays (inactive, gone, or hidden under
        /// a new cover - then only as long as the cover is not fully there); and a hidden one that may (MayPeek: it was
        /// drawn when the change began), at full. A hidden layer that was not drawn would flash up under the transition
        /// and vanish. Once a covering layer is fully there, what it hides is hidden for good: a leaving layer under it
        /// has left (its exit ends), one that showed through may no longer.
        /// The covering rule itself stays (Hidden, ActiveLayers): streaming, the idle pace of a stack that moves on key
        /// presses and the hardware compiler go by the stack as it settles - the loop renders every frame while something
        /// is in transition anyway. Only the key listener counts what is drawn beside it (WantsInput: _peekInput here,
        /// Listen() by the caller). A layer that is not drawn - inactive, above the page's focus layer, or hidden with
        /// nothing to show through - forgets its entrance, as Build always had it.
        /// </summary>
        void UpdatePeek(List<Slot> slots)
        {
            bool blocked = false, input = false;
            for (int i = slots.Count - 1; i >= 0; i--)
            {
                Slot s = slots[i];
                s.Peek = false; s.Drawn = false;
                // an inactive layer, or one above the focus layer, was skipped before its entrance was
                // cleared: an entrance Build carried over kept the stack "in transition" - at the full rate, not key-driven
                // only - until it ran out, and for as long as a pause lasted
                if (s.AboveTop || (!s.Active && !s.Leaving)) { DropTransitions(s); continue; }
                if (!s.Shown && blocked)
                {
                    if (s.Leaving) EndExit(s);
                    s.MayPeek = false; s.EnterPending = false; s.Entering = false; ClearFrom(s);
                    continue;
                }
                if (s.Shown || s.Leaving) s.Drawn = true;
                else if (s.MayPeek) { s.Drawn = true; s.Peek = true; }
                else { s.EnterPending = false; s.Entering = false; ClearFrom(s); continue; }
                if (!s.Shown && s.Effect is IInputEffect) input = true;
                // a covering layer that is fully there hides what lies under it; one in its entrance or exit does not
                if (s.Covers && !s.InTransition) blocked = true;
            }
            _peekInput = input;
        }

        // ---- the turns of a slot's transitions, under _lock ----

        /// <summary>
        /// The layer begins to leave, from the visibility it has: one still entering leaves from where its entrance got to
        /// (Freeze), one leaving already goes on, a page's exit preview under way becomes the real exit. false = it has no
        /// exit to play - or it never showed, its entrance not begun -: the caller lets it go at once.
        /// </summary>
        bool StartExit(Slot s)
        {
            if (s.Leaving) return true;
            if (s.Exit == null) return false;
            if (s.Replay) { s.Replay = false; return true; }
            if (s.EnterPending && !s.HasFrom) return false;
            if (s.Entering || s.EnterPending) Freeze(s); else ClearFrom(s);
            s.EnterPending = false; s.Entering = false;
            s.Exiting = true; s.ExitPending = true;
            return true;
        }

        /// <summary>
        /// A leaving layer shows again before its exit is over: it enters from where it is (Freeze) - no pop to full, no
        /// flash to dark. Without an entrance it is there at once, as a layer without one always is.
        /// </summary>
        void ComeBack(Slot s)
        {
            if (s.Enter == null) { EndExit(s); return; }
            Freeze(s);
            s.Exiting = false; s.ExitPending = false; s.Replay = false;
            s.Entering = false; s.EnterPending = true;
        }

        /// <summary>The exit is over (or dropped): the layer is no longer drawn as one that leaves.</summary>
        void EndExit(Slot s)
        {
            s.Exiting = false; s.ExitPending = false; s.Replay = false; s.MayPeek = false;
            ClearFrom(s);
        }

        /// <summary>No entrance, no exit: the layer is simply there - or simply not.</summary>
        void DropTransitions(Slot s)
        {
            s.EnterPending = false; s.Entering = false; s.ExitPending = false; s.Exiting = false; s.Replay = false;
            ClearFrom(s);
        }

        /// <summary>The visibility a transition turned round from no longer counts; its buffer waits for the next one.</summary>
        void ClearFrom(Slot s)
        {
            s.HasFrom = false;
            Free(s.From); s.From = null;
        }

        /// <summary>
        /// The layer's visibility in this frame (its entrance or exit as it stands, the opacity aside) becomes the one its
        /// next transition turns round from (Slot.From): one value when it is the same for every LED, else one per LED
        /// it paints.
        /// </summary>
        void Freeze(Slot s)
        {
            double level;
            float[] per = Levels(s, out level);
            if (per == null) { Free(s.From); s.From = null; s.FromLevel = level; s.HasFrom = true; return; }
            // Levels wrote them into a free array (or into From itself, LED by LED): it is From now
            if (!ReferenceEquals(per, s.From)) { Free(s.From); s.From = per; }
            s.HasFrom = true;
        }

        /// <summary>
        /// Under _lock. Removes the layers the design has no place for once their exits are over (Gone, not leaving any
        /// more); their buffers wait for the next slots.
        /// </summary>
        void Prune()
        {
            bool any = false;
            foreach (Slot s in _slots) if (s.Gone && !s.Exiting) { any = true; break; }
            if (!any) return;
            var kept = new List<Slot>(_slots.Count);
            foreach (Slot s in _slots)
            {
                if (s.Gone && !s.Exiting) FreeBuffers(s);
                else kept.Add(s);
            }
            _slots = kept;
        }

        /// <summary>Under _lock. After the transition states changed outside Build: what shows through now (UpdatePeek), and whether the stack listens (Listen).</summary>
        void Repeek()
        {
            UpdatePeek(_slots);
            Listen();
        }

        /// <summary>
        /// Under _lock. Whether the stack reads the key events: a layer that reacts to keys shows, or shows through a
        /// transition. A stack that starts to listen hears the strokes from now on. It began at sequence 0 - the
        /// whole ring: a second compositor made later (the picture of an unsaved edit with Live Preview off) was handed
        /// the last 64 strokes at once, and an effect that does not look at their age lit them all in one flash.
        /// </summary>
        void Listen()
        {
            bool listen = _wantsInput || _peekInput;
            if (listen && !_listening) _inputSeq = -1;
            _listening = listen;
        }

        /// <summary>
        /// true when an enabled effect layer that paints (painting: its effect known, a LED of the zone in its mask - Paints),
        /// inside enabled triggers only (active or not), carries an entrance or an exit - or a sequence has more than one
        /// step that can show. A layer on no key, one whose effect the zone cannot show and one whose
        /// mask names no LED of the zone counted as well, and kept an Auto zone streamed for transitions nobody sees.
        /// </summary>
        static bool HasTransitionsIn(List<Layer> list, HashSet<Layer> painting)
        {
            foreach (Layer l in list)
            {
                if (l == null || !l.Enabled) continue;
                if (l.IsGroup)
                {
                    // a sequence with more than one step changes what the zone shows every few seconds: it counts like a
                    // transition - streamed in Auto mode, where a step costs nothing; played from the device's
                    // memory every step would be a flash write (in Hardware mode the steps stand still: TriggerEngine)
                    if (l.IsSequence && ShowingSteps(l, painting) > 1) return true;
                    if (l.Children != null && HasTransitionsIn(l.Children, painting)) return true;
                    continue;
                }
                if (painting.Contains(l) && ((l.Enter != null && l.Enter.IsSet) || (l.Exit != null && l.Exit.IsSet))) return true;
            }
            return false;
        }

        /// <summary>The steps of a sequence that can show something: its enabled children that are groups or paint (0 for none).</summary>
        static int ShowingSteps(Layer sequence, HashSet<Layer> painting)
        {
            int n = 0;
            if (sequence != null && sequence.Children != null)
                foreach (Layer c in sequence.Children) if (c != null && c.Enabled && (c.IsGroup || painting.Contains(c))) n++;
            return n;
        }

        /// <summary>A slot paints a LED: its mask is every LED (null), or names one of the zone's (an empty mask, or ids the zone has none of, paint nothing).</summary>
        static bool Paints(Slot s) { return s.MaskIdx == null || s.MaskIdx.Length > 0; }

        static bool ChangesOftenIn(List<Layer> list)
        {
            foreach (Layer l in list)
            {
                if (l == null || !l.Enabled || !l.IsGroup) continue;
                if (l.IsTrigger && l.Conditions != null)
                    foreach (TriggerCondition c in l.Conditions)
                        if (c != null && TriggerKinds.IsFrequent(c.Kind)) return true;
                if (l.Children != null && ChangesOftenIn(l.Children)) return true;
            }
            return false;
        }

        /// <summary>
        /// Walks a layer list into the flattened stack: an effect layer is appended with the groups above it
        /// (outermost first) and whether it takes part - every trigger above it active, and inside a sequence only
        /// the child that has the step (Layer.CurrentStep); a group contributes its children in place.
        /// groupsOf may be null (the caller only wants the layers and their activity).
        /// </summary>
        static void Flatten(List<Layer> list, List<string> path, bool parentActive, ICollection<string> groups, List<Layer> layers, List<string[]> groupsOf, List<bool> activeOf)
        {
            Flatten(list, null, path, parentActive, groups, layers, groupsOf, activeOf);
        }

        static void Flatten(List<Layer> list, Layer owner, List<string> path, bool parentActive, ICollection<string> groups, List<Layer> layers, List<string[]> groupsOf, List<bool> activeOf)
        {
            bool steps = owner != null && owner.IsSequence;
            Layer step = steps && parentActive ? Layer.CurrentStep(owner, groups) : null;
            foreach (Layer l in list)
            {
                if (l == null) continue;
                bool gate = parentActive && (!steps || ReferenceEquals(l, step));
                if (l.IsGroup)
                {
                    if (l.Children == null) continue;
                    bool on = gate && l.Enabled && (l.IsSequence || (groups != null && groups.Contains(l.Id)));
                    path.Add(l.Id);
                    Flatten(l.Children, l, path, on, groups, layers, groupsOf, activeOf);
                    path.RemoveAt(path.Count - 1);
                    continue;
                }
                layers.Add(l);
                if (groupsOf != null) groupsOf.Add(path.ToArray());
                activeOf.Add(gate);
            }
        }

        /// <summary>
        /// The layers of a design that SHOW on a zone with these triggers active, bottom → top: enabled, inside active
        /// triggers, their effect known, a LED of the zone in their mask, and not under an opaque full-cover layer - the
        /// rule Build() applies to its slots, without building any (the stack as it settles: what shows through a covering
        /// layer's entrance or exit for its while, and what leaves while its exit plays, is not counted). A device page's
        /// trigger test run uses it to tell what the trigger's end brings back, and so how long the entrances then take.
        /// (the trigger engine used it to work out how long the exits before a run would make it
        /// wait - nothing waits for them any more. With them went the page's layer focus it was asked with.)
        /// The zone tells a mask that names none of its LEDs, as Build tells it.
        /// </summary>
        public static List<Layer> ShownLayers(DeviceDesign design, ICollection<string> groups, Func<string, IEffect> resolve, ZoneInfo zone)
        {
            var shown = new List<Layer>();
            if (design == null || design.Layers == null) return shown;
            var layers = new List<Layer>();
            var activeOf = new List<bool>();
            Flatten(design.Layers, new List<string>(), true, groups, layers, null, activeOf);
            HashSet<int> ids = null;   // the zone's LED ids, made when a mask is to be read
            bool covered = false;
            for (int i = layers.Count - 1; i >= 0; i--)
            {
                Layer l = layers[i];
                if (!l.Enabled || !activeOf[i] || l.PaintsNothing) continue;   // (a layer that paints no LED, as Build has it)
                if (l.Mask != null && zone != null)
                {
                    if (ids == null) { ids = new HashSet<int>(); foreach (LedPoint p in zone.Leds) ids.Add(p.Id); }
                    bool any = false;
                    foreach (int id in l.Mask) if (ids.Contains(id)) { any = true; break; }
                    if (!any) continue;   // (no LED of the zone in its mask: it paints nothing here either)
                }
                IEffect fx = null;
                try { fx = resolve != null && l.EffectId != null ? resolve(l.EffectId) : null; } catch { }
                if (fx == null) continue;   // an unknown effect makes no slot: it neither shows nor covers
                if (covered) continue;
                shown.Insert(0, l);
                if (l.CoversAll && ChannelGain.Q(l.Opacity) >= 256 && l.Blend != BlendMode.Add && !(fx is ISelfShowing)) covered = true;   // (the rule of Build(): a layer that is only there at times hides nothing)
            }
            return shown;
        }

        /// <summary>
        /// true when a design lets entrances and exits play at all: the zone is on and not in Hardware mode (there the
        /// device plays by itself and nothing is streamed). The design's part only: whether the zone's device takes
        /// frames is asked beside it - the render loop's TransitionsEnabled, the trigger engine's ZoneStreams.
        /// </summary>
        public static bool TransitionsApply(DeviceDesign design)
        {
            return design != null && design.Enabled && design.Mode != RenderMode.Hardware;
        }

        /// <summary>
        /// Under _lock. The order in which the moving edge of a spatial transition reaches the LEDs the layer paints
        /// (0 = first, 1 = last), measured over those LEDs only so the transition always uses its whole duration
        /// for the layer's own area. null = the whole layer at once (a fade, a single LED, a span of nothing) - or no
        /// transition at that end. Worked out into the slot's own array (the one of the slot it
        /// replaces, or a free one); an array the slot no longer needs goes back to the free ones.
        /// </summary>
        void PreparePositions(Slot s, bool exit)
        {
            LayerTransition t = exit ? s.Exit : s.Enter;
            float[] pos = exit ? s.ExitPos : s.EnterPos;
            if (t == null) { Free(pos); SetPositions(s, exit, null, SoftEdge); return; }
            double soft = SoftEdge;
            string kind = t.Kind;
            string dir = TransitionKinds.EffectiveDirection(t, exit, _zone.Type);
            int n = _leds.Length;
            int[] idx = s.MaskIdx;
            int count = idx != null ? idx.Length : n;
            if (kind != TransitionKinds.Fade && count > 1)
            {
                if (pos == null || pos.Length != n) pos = TakePositions();
                if (kind == TransitionKinds.Sparkle)
                {
                    soft = SparkleSoft;
                    unchecked
                    {
                        // a fixed order per layer (its id seeds it): the same sparkle every time, another one per layer
                        uint seed = 2166136261u;
                        string id = s.Layer.Id ?? "";
                        for (int c = 0; c < id.Length; c++) seed = (seed ^ id[c]) * 16777619u;
                        if (exit) seed ^= 0x9E3779B9u;   // the exit does not undo the entrance LED for LED
                        for (int m = 0; m < count; m++)
                        {
                            int i = idx != null ? idx[m] : m;
                            uint h = seed ^ ((uint)i * 2654435761u);
                            h ^= h >> 15; h *= 2246822519u; h ^= h >> 13; h *= 3266489917u; h ^= h >> 16;
                            pos[i] = (h & 0xFFFFFF) / (float)0x1000000;
                        }
                    }
                }
                else
                {
                    // the box of the painted LEDs, in physical proportions (the zone's Aspect: a laptop keyboard is
                    // about three times as wide as it is tall)
                    double aspect = _zone.Aspect;
                    double minX = double.MaxValue, maxX = double.MinValue, minY = double.MaxValue, maxY = double.MinValue;
                    for (int m = 0; m < count; m++)
                    {
                        LedPoint p = _leds[idx != null ? idx[m] : m];
                        double x = p.X * aspect, y = p.PY;
                        if (x < minX) minX = x; if (x > maxX) maxX = x;
                        if (y < minY) minY = y; if (y > maxY) maxY = y;
                    }
                    // the middle: on a keyboard layer that covers every key the J key (where the hands rest), else the middle of the box
                    double ox = (minX + maxX) / 2, oy = (minY + maxY) / 2;
                    if (_zone.Type == ZoneType.Keyboard && idx == null)
                    {
                        int j = MiddleKeyIndex();
                        if (j >= 0 && j < n) { ox = _leds[j].X * aspect; oy = _leds[j].PY; }
                    }
                    double span = 0;
                    if (_distances == null) _distances = new double[n];
                    double[] raw = _distances;
                    for (int m = 0; m < count; m++)
                    {
                        int i = idx != null ? idx[m] : m;
                        LedPoint p = _leds[i];
                        double x = p.X * aspect, y = p.PY, v;
                        if (kind == TransitionKinds.Wave) v = Math.Sqrt((x - ox) * (x - ox) + (y - oy) * (y - oy));
                        else if (kind == TransitionKinds.Curtain) v = Math.Abs(x - ox);
                        else if (dir == TransitionKinds.DirDown || dir == TransitionKinds.DirUp) v = y - minY;
                        else v = x - minX;
                        raw[i] = v;
                        if (v > span) span = v;
                    }
                    if (span < 1e-6) { Free(pos); pos = null; }   // every LED at the same place along the way: the layer comes as one
                    else
                    {
                        bool reverse = dir == TransitionKinds.DirIn || dir == TransitionKinds.DirLeft || dir == TransitionKinds.DirUp;
                        for (int m = 0; m < count; m++)
                        {
                            int i = idx != null ? idx[m] : m;
                            double v = raw[i] / span;
                            pos[i] = (float)(reverse ? 1.0 - v : v);
                        }
                    }
                }
            }
            else { Free(pos); pos = null; }   // a fade, or a single LED: the layer comes as one
            SetPositions(s, exit, pos, soft);
        }

        static void SetPositions(Slot s, bool exit, float[] pos, double soft)
        {
            if (exit) { s.ExitPos = pos; s.ExitSoft = soft; }
            else { s.EnterPos = pos; s.EnterSoft = soft; }
        }

        // ---- the free per-LED buffers: taken by a new slot, given back by a slot a Build drops. Under _lock ----

        byte[] TakePicture() { return _freePictures.Count > 0 ? _freePictures.Pop() : new byte[_leds.Length * 3]; }
        float[] TakePositions() { return _freePositions.Count > 0 ? _freePositions.Pop() : new float[_leds.Length]; }
        int[] TakeVisibility() { return _freeVisibility.Count > 0 ? _freeVisibility.Pop() : new int[_leds.Length]; }

        void Free(byte[] b) { if (b != null && b.Length == _leds.Length * 3 && _freePictures.Count < MaxFreeBuffers) _freePictures.Push(b); }
        void Free(float[] b) { if (b != null && b.Length == _leds.Length && _freePositions.Count < MaxFreeBuffers) _freePositions.Push(b); }
        void Free(int[] b) { if (b != null && b.Length == _leds.Length && _freeVisibility.Count < MaxFreeBuffers) _freeVisibility.Push(b); }

        /// <summary>A slot the new stack has no place for (or one that has left): its buffers go to the free ones (no other slot has them).</summary>
        void FreeBuffers(Slot s)
        {
            Free(s.Scratch); Free(s.EnterPos); Free(s.ExitPos); Free(s.TransQ); Free(s.From); Free(s.StillPic);
            s.Scratch = null; s.EnterPos = null; s.ExitPos = null; s.TransQ = null; s.From = null; s.StillPic = null;
        }

        /// <summary>
        /// Two masks of the same LED ids in the same order: null is every LED and an empty list none (Layer.Mask), so the
        /// two are not the same mask. This said "null or empty: none", the reading
        /// before.
        /// </summary>
        static bool SameMask(List<int> a, List<int> b)
        {
            if (ReferenceEquals(a, b)) return true;
            if (a == null || b == null) return false;   // all LEDs (null) is not none (an empty list)
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++) if (a[i] != b[i]) return false;
            return true;
        }

        /// <summary>
        /// The index (into Leds) of the J key, -1 when the zone has none. Found by what the key is - its HID usage, through
        /// the zone's layout, as the effects find keys (EffectSupport.KeyUsages): the LED id
        /// 0x0D is the J key only where LED ids are usage codes (e.g. the reference keyboard's driver) - on a zoned
        /// keyboard it is a zone somewhere, and the wave and the curtain started there.
        /// </summary>
        int MiddleKeyIndex()
        {
            KeyboardLayout layout = _zone.Layout;
            if (layout == null) return -1;   // no layout, no known keys: the wave starts at the middle of the zone (took the LED id for the usage)
            // the key's LED by the key: on a zone keyboard J's LED is its zone's, whose first key may be another
            int key = layout.KeyIndexOfUsage(KeyboardMiddleUsage);
            if (key < 0) return -1;
            int code = layout.Keys[key].Code;
            for (int i = 0; i < _leds.Length; i++) if (_leds[i].Id == code) return i;
            return -1;
        }

        /// <summary>
        /// The slot of the previous stack that carried this layer id, or null. Each old slot is handed out at most
        /// once: a design with two layers sharing an id (only reachable through a hand-edited profile) would
        /// otherwise give both new slots the same EffectState, RenderContext and scratch buffer.
        /// </summary>
        Slot FindOldSlot(string id)
        {
            if (id == null) return null;
            for (int i = 0; i < _slots.Count; i++)
            {
                Slot s = _slots[i];
                if (!s.Claimed && s.Layer.Id == id) { s.Claimed = true; return s; }
            }
            return null;
        }

        IEffect Resolve(string effectId)
        {
            if (_resolve == null || effectId == null) return null;
            try { return _resolve(effectId); }
            catch (Exception ex) { _lastError = effectId + ": the effect lookup: " + ex.Message; return null; }
        }

        /// <summary>The indices (into Leds) of a mask's LEDs: null for all (a null mask), none for an empty one (a layer whose keys were all let go).</summary>
        int[] MaskToIndices(List<int> mask)
        {
            if (mask == null) return null;
            var list = new List<int>(mask.Count);
            var seen = new HashSet<int>();
            for (int i = 0; i < mask.Count; i++)
            {
                int idx;
                if (_indexById.TryGetValue(mask[i], out idx) && seen.Add(idx)) list.Add(idx);
            }
            return list.ToArray();
        }

        // ------------------------------------------------------------------ rendering

        /// <summary>
        /// A layer not drawn for longer than this (seconds) starts with a fresh state (RenderCore): what it
        /// remembers is of then. Longer than any stall of the loop or a memory write that holds the pictures back.
        /// </summary>
        const double RestSeconds = 10;

        /// <summary>
        /// Render thread. Composites the layers that show (and, while transitions play, the ones that leave and the ones
        /// that show through a covering layer's entrance or exit) with each layer's own clock (T = now - layer start)
        /// into the internal buffer (Leds.Length * 3) and returns it. now = seconds of any monotonic clock, used
        /// consistently across calls.
        /// </summary>
        public byte[] Render(double now)
        {
            lock (_lock) { AdvanceTransitions(now); RenderCore(_out, now, 0, 0.0); }
            return _out;
        }

        /// <summary>
        /// Under _lock, once per Render(): moves the transition clock, starts what is pending, ends what is over - a
        /// layer that has played its exit is no longer drawn, and one the design has no place for is dropped (Prune).
        /// Only Render() animates: RenderFrom / EvaluateStatic show a zone the device plays by itself, where nothing is
        /// in transition.
        /// </summary>
        void AdvanceTransitions(double now)
        {
            double dt = _hasTLast ? now - _tLast : 0.0;
            if (dt < 0) dt = 0; if (dt > 0.25) dt = 0.25;   // a loop that stood still (a hidden preview) does not skip a transition
            _tLast = now; _hasTLast = true;
            if (!_inTransition) return;
            if (!_paused) _tnow += dt;
            bool any = false, ended = false;
            if (_leavePhase && _leaveRunning) { if (ExitsRunning()) any = true; else _leaveRunning = false; }
            List<Slot> slots = _slots;
            for (int i = 0; i < slots.Count; i++)
            {
                Slot s = slots[i];
                if (s.EnterPending)
                {
                    any = true;
                    if (_paused) continue;
                    s.EnterPending = false; s.Entering = true; s.EnterStart = _tnow;
                }
                if (s.Entering) { if (_tnow - s.EnterStart >= s.Enter.EffectiveSeconds) { s.Entering = false; ClearFrom(s); } else any = true; }
                if (s.Exiting && s.Replay)
                {
                    // a page's exit preview: the exit, a moment of nothing, then the layer is back (with its entrance)
                    any = true;
                    if (s.ExitPending) { if (_paused) continue; s.ExitPending = false; s.ExitStart = _tnow; }
                    if (_tnow - s.ExitStart >= s.Exit.EffectiveSeconds + ReplayPauseSeconds)
                    {
                        s.Exiting = false; s.Replay = false; ClearFrom(s);
                        if (s.Enter != null) { s.Entering = true; s.EnterStart = _tnow; }
                    }
                }
                else if (s.Exiting && !_leavePhase)
                {
                    // a layer that leaves - its trigger or step over, covered, or gone from the
                    // design - plays its exit beside what comes, from the frame the change came in
                    if (s.ExitPending) { any = true; if (_paused) continue; s.ExitPending = false; s.ExitStart = _tnow; }
                    if (_tnow - s.ExitStart < s.Exit.EffectiveSeconds) any = true;
                    else { EndExit(s); ended = true; }
                }
            }
            if (ended) Prune();
            _inTransition = any;
            Repeek();   // a covering layer that is fully there now hides what showed through it
        }

        /// <summary>Under _lock. Starts the pending exits of a leave (the lights going off) and tells whether any of them is still playing.</summary>
        bool ExitsRunning()
        {
            bool running = false;
            List<Slot> slots = _slots;
            for (int i = 0; i < slots.Count; i++)
            {
                Slot s = slots[i];
                if (!s.Exiting || s.Replay) continue;
                if (s.ExitPending) { running = true; if (_paused) continue; s.ExitPending = false; s.ExitStart = _tnow; }
                if (_tnow - s.ExitStart < s.Exit.EffectiveSeconds) running = true;
            }
            return running;
        }

        static double Clamp01(double v) { return v < 0 ? 0 : (v > 1 ? 1 : v); }

        /// <summary>Brightness of a fade at progress p: from 1 % to full, along a square curve - to the eye an even rise (a straight ramp of the LED value looks fast at first and then hardly moves).</summary>
        static double FadeLevel(double p) { return 0.01 + 0.99 * p * p; }

        /// <summary>How much of a LED at position pos (0 = reached first) the moving edge has uncovered at progress p; soft = the width of the edge.</summary>
        static double Reveal(double p, double pos, double soft)
        {
            double a = (p * (1.0 + soft) - pos) / soft;
            if (a <= 0) return 0;
            if (a >= 1) return 1;
            return a * a * (3.0 - 2.0 * a);
        }

        /// <summary>
        /// Under _lock. The visibility of a slot in transition for this frame, the layer's opacity included: one
        /// value for the whole layer (returns null, q) or one per LED it paints (returns the slot's TransQ).
        /// </summary>
        int[] Visibility(Slot s, out int q)
        {
            bool entering, exiting; double pe, px;
            Progress(s, out entering, out exiting, out pe, out px);
            if (!PerLed(s, entering, exiting) || (exiting && px >= 1)) { q = (int)Math.Round(s.OpacityQ * LevelAt(s, 0, entering, exiting, pe, px)); return null; }
            int n = _leds.Length;
            if (s.TransQ == null || s.TransQ.Length != n) s.TransQ = TakeVisibility();
            int[] tq = s.TransQ;
            int[] idx = s.MaskIdx;
            int count = idx != null ? idx.Length : n;
            for (int m = 0; m < count; m++)
            {
                int i = idx != null ? idx[m] : m;
                tq[i] = (int)(s.OpacityQ * LevelAt(s, i, entering, exiting, pe, px) + 0.5);
            }
            q = 0;
            return tq;
        }

        /// <summary>
        /// Under _lock. The share of the layer that shows in this frame - its entrance or exit as it stands, from where it
        /// turned round (Slot.From), the opacity aside: one value for the whole layer (returns null, level) or one per LED
        /// it paints (returns them in an array - Slot.From itself when that holds them, else a free one; Freeze keeps it).
        /// </summary>
        float[] Levels(Slot s, out double level)
        {
            bool entering, exiting; double pe, px;
            Progress(s, out entering, out exiting, out pe, out px);
            level = 1;
            if (!PerLed(s, entering, exiting)) { level = LevelAt(s, 0, entering, exiting, pe, px); return null; }
            float[] f = s.HasFrom && s.From != null ? s.From : TakePositions();
            int[] idx = s.MaskIdx;
            int count = idx != null ? idx.Length : _leds.Length;
            for (int m = 0; m < count; m++)
            {
                int i = idx != null ? idx[m] : m;
                f[i] = (float)LevelAt(s, i, entering, exiting, pe, px);   // (From[i] is read before it is written: the same LED)
            }
            return f;
        }

        /// <summary>Under _lock. Whether the slot's entrance and exit are under way (pending counts), and how far each has got (0..1).</summary>
        void Progress(Slot s, out bool entering, out bool exiting, out double pe, out double px)
        {
            entering = s.EnterPending || s.Entering;
            exiting = s.Exiting;
            pe = s.EnterPending ? 0 : (s.Entering ? Clamp01((_tnow - s.EnterStart) / s.Enter.EffectiveSeconds) : 1);
            px = !exiting || s.ExitPending ? 0 : Clamp01((_tnow - s.ExitStart) / s.Exit.EffectiveSeconds);
        }

        /// <summary>Whether the slot's visibility differs per LED: a transition that moves LED by LED, or a turn from such a visibility.</summary>
        static bool PerLed(Slot s, bool entering, bool exiting)
        {
            return (entering && s.EnterPos != null) || (exiting && s.ExitPos != null) || (s.HasFrom && s.From != null);
        }

        /// <summary>
        /// The share of the layer that shows at LED i (any LED when nothing differs per LED): an exit multiplies what the
        /// layer had when it began (full, or where it turned round) down to nothing - once it is over the layer is gone -,
        /// an entrance raises it from what it had (nothing, or where it turned round) to full. The
        /// turned-round starts; without them an entrance or an exit is what it always was.
        /// </summary>
        static double LevelAt(Slot s, int i, bool entering, bool exiting, double pe, double px)
        {
            double b = !s.HasFrom ? (exiting ? 1.0 : 0.0) : (s.From != null ? s.From[i] : s.FromLevel);
            if (exiting)
            {
                if (px >= 1) return 0;   // gone
                return b * (s.ExitPos != null ? 1.0 - Reveal(px, s.ExitPos[i], s.ExitSoft) : FadeLevel(1.0 - px));
            }
            if (entering) return b + (1.0 - b) * (s.EnterPos != null ? Reveal(pe, s.EnterPos[i], s.EnterSoft) : FadeLevel(pe));
            return 1;
        }

        /// <summary>
        /// Render thread. Like Render(now) but every layer uses the common clock origin start (T = now - start),
        /// e.g. the time of the last hardware commit so the preview matches the device programs.
        /// </summary>
        public byte[] RenderFrom(double now, double start)
        {
            lock (_lock) { RenderCore(_out, now, 1, start); }
            return _out;
        }

        /// <summary>
        /// Renders every layer that shows (ActiveLayers) with T = 0 (static compilation). rgbOut must be Leds.Length * 3.
        /// The picture is kept as the one the device's memory got: HardwareSimulation shows it.
        /// </summary>
        public void EvaluateStatic(byte[] rgbOut)
        {
            if (rgbOut == null || rgbOut.Length < _leds.Length * 3) throw new ArgumentException("rgbOut must be Leds.Length * 3 bytes");
            lock (_lock) { StillPicture(); Buffer.BlockCopy(_still, 0, rgbOut, 0, _leds.Length * 3); }
        }

        /// <summary>
        /// Under _lock. The stack's still picture - T = 0, before the brightness: what EvaluateStatic
        /// gives the device's memory - and every showing key reaction's own picture at T = 0 (its rest colors), kept for
        /// HardwareSimulation until the stack changes (Build) or the memory's picture is made again (EvaluateStatic). So the
        /// simulation shows the still colors the memory holds, a changing one (the clock) as often as the memory gets it.
        /// </summary>
        void StillPicture()
        {
            int n = _leds.Length * 3;
            if (_still == null) _still = new byte[n];
            RenderCore(_still, 0.0, 2, 0.0);
            foreach (Slot s in _slots)
            {
                if (s.Gone || !s.Shown || !(s.Effect is IReactiveEffect)) continue;
                if (s.StillPic == null) s.StillPic = TakePicture();
                Buffer.BlockCopy(s.Scratch, 0, s.StillPic, 0, n);   // (RenderCore drew its T = 0 picture there)
            }
            _stillValid = true;
        }

        /// <summary>
        /// What the device's memory makes of a layer at the LEDs it is the topmost layer of (StillBuilder): 1 = it plays the
        /// layer's program (an in-device effect, a software effect's approximation that compiled), 2 = the layer's key
        /// reaction, 0 = the still color of the stack (a still layer, or a moving one with no form in the device).
        /// </summary>
        static int DeviceKind(Slot s)
        {
            if (s.IsStatic) return 0;
            if (s.Effect is IReactiveEffect) return 2;
            if (s.IsHardware || (s.CanApprox && !s.ApproxFailed)) return 1;
            return 0;
        }

        /// <summary>
        /// Under _lock (HardwareSimulation). A layer's LEDs as the device's memory shows them
        /// (DeviceKind) - over what the layers under it put there, as the topmost layer of a LED owns it in the memory: a
        /// program's picture at the layer's opacity over black, a key reaction's press over the still color (as StillBuilder
        /// gives its press color: the still color plus the press's step from the rest color, at the opacity), the still
        /// color itself.
        /// </summary>
        void ApplyDevice(byte[] dst, byte[] src, Slot s)
        {
            int kind = DeviceKind(s), q = s.OpacityQ;
            byte[] still = _still, rest = s.StillPic;
            if (kind == 2 && rest == null) kind = 0;
            int[] idx = s.MaskIdx;
            int count = idx != null ? idx.Length : _leds.Length;
            for (int m = 0; m < count; m++)
            {
                int o = (idx != null ? idx[m] : m) * 3;
                for (int k = o; k < o + 3; k++)
                {
                    if (kind == 1) dst[k] = ChannelGain.Scale(src[k], q);
                    else if (kind == 2) { int v = still[k] + (((src[k] - rest[k]) * q) >> 8); dst[k] = (byte)(v < 0 ? 0 : (v > 255 ? 255 : v)); }
                    else dst[k] = still[k];
                }
            }
        }

        /// <summary>A layer that is only there at times (ISelfShowing) and is not part of the still picture owns nothing in the device's memory (StillBuilder leaves it out too).</summary>
        static bool InStill(Slot s)
        {
            var self = s.Effect as ISelfShowing;
            if (self == null) return true;
            try { return self.ShowsWhenStill(s.Ctx.Params); }
            catch { return true; }   // (as StillBuilder takes one that throws: part of the picture)
        }

        /// <summary>timeMode: 0 = per-layer clock, 1 = common start, 2 = T = 0 (static).</summary>
        void RenderCore(byte[] dst, double now, int timeMode, double start)
        {
            Array.Clear(dst, 0, _leds.Length * 3);
            if (timeMode == 0 && _leavePhase && !_leaveRunning) return;   // the lights went off with the layers' exits: dark until EndLeave()
            // HardwareSimulation: what the device's memory shows - its still picture, and each layer
            // in the form the memory has of it (ApplyDevice); the layers are rendered as ever, so their clocks and states go on
            bool device = _hwSim && timeMode != 2;
            if (device)
            {
                if (!_stillValid) StillPicture();
                Buffer.BlockCopy(_still, 0, dst, 0, _leds.Length * 3);
            }
            List<Slot> slots = _slots;
            // one key-event snapshot per frame, shared by every input-driven layer of this stack
            InputFrame input = _inputFrame;
            if (_listening && _input != null && timeMode != 2) _input.Snapshot(ref _inputSeq, input);
            else { input.Clear(); input.Held = null; input.VirtualHeld = null; }
            for (int i = 0; i < slots.Count; i++)
            {
                Slot s = slots[i];
                // Render() draws what UpdatePeek says - what shows, what leaves while its exit plays, what shows through a
                // covering layer's transition (Render() alone animates); the others the stack as it settles
                if (timeMode == 0 ? !s.Drawn : !s.Shown) continue;
                if (s.OpacityQ <= 0) continue;
                // entrance / exit: how much of the layer shows in this frame (Render() only - see AdvanceTransitions; the
                // device's memory has none)
                int q = s.OpacityQ;
                int[] perLed = null;
                if (timeMode == 0 && s.InTransition && !device) perLed = Visibility(s, out q);

                RenderContext ctx = s.Ctx;
                ctx.Input = input;
                bool rested = false;
                if (timeMode == 2)
                {
                    ctx.T = 0.0;
                    ctx.Dt = 0.0;
                }
                else
                {
                    if (s.StartPending) { s.Start = now; s.StartPending = false; }
                    double t = timeMode == 1 ? now - start : now - s.Start;
                    if (t < 0) t = 0;
                    ctx.T = t;
                    double dt = s.HasLastNow ? now - s.LastNow : 0.0;
                    rested = dt > RestSeconds;
                    if (dt < 0 || rested) dt = 0; if (dt > 0.25) dt = 0.25;
                    ctx.Dt = dt;
                    s.LastNow = now; s.HasLastNow = true;
                }

                byte[] src = s.Scratch;
                Array.Clear(src, 0, src.Length);
                bool rendered = false;
                if (device && !s.IsStatic && !s.IsHardware && s.CanApprox)
                    rendered = RenderApprox(s, ctx.T, src);
                // a layer the keyboard's design and a front strip's both have plays once for
                // both, on the deck: this zone's part of that picture (DeckScenes). Streamed pictures only - a zone that
                // plays from its device's memory, the static picture of that memory and its simulation are the zone's own.
                // A layer that leaves the stack (Gone) keeps the link it had, so its exit plays the picture it showed
                if (!rendered && timeMode == 0 && !_hwSim && _deck != null)
                {
                    if (s.DeckVersion != _deck.Version && !s.Gone) { s.DeckLink = _deck.LinkOf(_zone.Id, s.Layer.EffectId, ctx.Params.Raw, s.Groups.Length == 0); s.DeckVersion = _deck.Version; }
                    if (s.DeckLink != null && _deck.Render(s.DeckLink, _zone.Id, now, src)) { rendered = true; s.DeckDrew = true; }
                }
                if (!rendered)
                {
                    // a layer the deck drew until now draws itself again - its link went, it was edited, it
                    // left the top level, its zone plays from its memory -: its own state stood still all that time (the
                    // drops of the moment the link was made, maybe minutes ago), so it starts afresh, its clock running on.
                    // A layer that was not drawn for a while as well - the lights were off, a dark zone is not
                    // drawn -: a gauge glided from the reading of then to the one of now, the keys typed hot then were hot
                    if (s.DeckDrew || rested)
                    {
                        s.DeckDrew = false;
                        s.State = new EffectState();
                        s.State.ParamsVersion = System.Threading.Interlocked.Increment(ref _paramsVersionCounter);
                        ctx.State = s.State;
                    }
                    ctx.Show = 1.0;
                    try { if (s.Wide != null) s.Wide.Render(s.Effect, ctx); else s.Effect.Render(ctx); }
                    catch (Exception ex) { _lastError = s.Effect.Id + ": " + ex.Message; continue; }
                    // an effect that shows itself only for a while (the volume meter) says how much of it is
                    // there in this frame: at 0 what lies under the layer stays as it is (the device's memory holds what
                    // StillBuilder gave it, whatever this frame shows: below)
                    double show = ctx.Show;
                    if (show < 0.999 && !device)
                    {
                        if (show <= 0.001) continue;
                        if (perLed == null) q = (int)(q * show + 0.5);
                        else
                        {
                            int[] midx = s.MaskIdx;
                            int cnt = midx != null ? midx.Length : _leds.Length;
                            for (int m = 0; m < cnt; m++) { int li = midx != null ? midx[m] : m; perLed[li] = (int)(perLed[li] * show + 0.5); }
                        }
                    }
                }

                // HardwareSimulation: the layer as the device's memory has it (ApplyDevice) - one the still picture
                // leaves out (ISelfShowing) owns nothing there
                if (device) { if (InStill(s)) ApplyDevice(dst, src, s); continue; }
                // the effect was rendered even at visibility 0: its clock and state run on underneath, so what comes
                // into view is the running animation, not one that starts when the last LED is uncovered
                if (perLed != null) ApplyPerLed(dst, src, s, perLed, _leds.Length);
                else if (q > 0) Apply(dst, src, s, q);
            }
        }

        /// <summary>Simulates the layer's in-device approximation (what hardware mode plays) instead of the exact effect.</summary>
        bool RenderApprox(Slot s, double t, byte[] dst)
        {
            if (s.ApproxFailed) return false;
            if (s.Approx == null)
            {
                try
                {
                    ProgramLimits limits = EffectSupport.LimitsOf(_zone);
                    DeviceProgram prog = ((IHardwareApproximation)s.Effect).Approximate(s.Ctx.Params, _leds, _zone, limits);
                    if (prog == null) { s.ApproxFailed = true; return false; }
                    prog.FitTo(limits);   // what the device would play (StillBuilder fits it the same way)
                    prog.Compile();
                    s.Approx = prog;
                }
                catch (Exception ex) { _lastError = s.Effect.Id + " approx: " + ex.Message; s.ApproxFailed = true; return false; }
            }
            DeviceProgram p = s.Approx;
            for (int i = 0; i < _leds.Length; i++)
            {
                double ph = p.PhaseSecondsFor(_leds[i]);
                p.Evaluate(t, ph, dst, i * 3);
            }
            return true;
        }

        /// <summary>Blends a layer whose visibility differs per LED (tq = opacity × visibility × 256 for every LED it paints).</summary>
        static void ApplyPerLed(byte[] dst, byte[] src, Slot s, int[] tq, int ledCount)
        {
            int[] idx = s.MaskIdx;
            int count = idx != null ? idx.Length : ledCount;
            bool add = s.Add;
            for (int m = 0; m < count; m++)
            {
                int i = idx != null ? idx[m] : m;
                int q = tq[i];
                if (q <= 0) continue;
                int o = i * 3;
                if (add)
                {
                    for (int c = 0; c < 3; c++) { int v = dst[o + c] + ((src[o + c] * q) >> 8); dst[o + c] = (byte)(v > 255 ? 255 : v); }
                }
                else if (q >= 256)
                {
                    dst[o] = src[o]; dst[o + 1] = src[o + 1]; dst[o + 2] = src[o + 2];
                }
                else
                {
                    for (int c = 0; c < 3; c++) { int d = dst[o + c]; dst[o + c] = (byte)(d + (((src[o + c] - d) * q) >> 8)); }
                }
            }
        }

        /// <summary>Blends a layer at one opacity q (× 256) for every LED it paints.</summary>
        static void Apply(byte[] dst, byte[] src, Slot s, int q)
        {
            if (s.MaskIdx == null)
            {
                int n = Math.Min(dst.Length, src.Length);   // EvaluateStatic accepts a longer buffer than the LEDs need
                if (!s.Add && q >= 256) { Buffer.BlockCopy(src, 0, dst, 0, n); return; }
                if (s.Add)
                {
                    for (int k = 0; k < n; k++) { int v = dst[k] + ((src[k] * q) >> 8); dst[k] = (byte)(v > 255 ? 255 : v); }
                }
                else
                {
                    for (int k = 0; k < n; k++) { int d = dst[k]; dst[k] = (byte)(d + (((src[k] - d) * q) >> 8)); }
                }
                return;
            }
            int[] idx = s.MaskIdx;
            for (int m = 0; m < idx.Length; m++)
            {
                int o = idx[m] * 3;
                if (s.Add)
                {
                    for (int c = 0; c < 3; c++) { int v = dst[o + c] + ((src[o + c] * q) >> 8); dst[o + c] = (byte)(v > 255 ? 255 : v); }
                }
                else if (q >= 256)
                {
                    dst[o] = src[o]; dst[o + 1] = src[o + 1]; dst[o + 2] = src[o + 2];
                }
                else
                {
                    for (int c = 0; c < 3; c++) { int d = dst[o + c]; dst[o + c] = (byte)(d + (((src[o + c] - d) * q) >> 8)); }
                }
            }
        }
    }
}
