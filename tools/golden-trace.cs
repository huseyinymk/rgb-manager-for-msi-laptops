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

// Golden traces of the reference machine's behaviour (tools\golden-trace.ps1; the machine: tools\reference-machine.cs,
// the laptop the SteelSeries drivers were written on). The traces keep, byte for byte, what that laptop's devices get:
// a change anywhere in the app that changes it shows as a difference. A decided change of what the devices get is
// recorded anew, and its commit says why. It runs a set of scenarios on a VIRTUAL clock, one frame at a time,
// against a fake device link that plays the real writer's timing (one writer thread, 20 ms between packets, 250 ms busy
// after a commit, identical images skipped, two controllers written as a pair), and writes down everything the render
// loop hands to the devices: every frame (hash of its bytes), every hardware state (its full content), every mode
// change - with its virtual time.
//
//   record <dir>   writes one <scenario>.trace per scenario (tests\golden keeps them)
//   compare <dir>  runs the scenarios again and compares them with the traces in <dir>, line by line
//   dump <scenario> <from> <to>   prints the full content of the frames between two virtual times (debugging)
//
// The scenarios 01-23 use effects that are a function of time only (no random numbers, no wall clock - 23's start-up
// wait, the app's, reads the virtual clock too), so two runs of the same build give the same bytes; 90 and 91 give the
// random effects a fixed seed (7: the effect's own state in 90, EffectState.TestSeed in 91) and leave out, or write down
// as "unstable", what reads the clock or the machine. Touches no hardware.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using RgbManagerForMsiLaptops.Core;
using RgbManagerForMsiLaptops.Engine;
using RgbManagerForMsiLaptops.Packages.SteelSeries;

/// <summary>
/// The devices as the render loop sees them, on the harness's virtual clock. The writer is modelled after
/// SteelSeriesHub.WriterLoop / WriteStates: whatever is pending is taken at once (two pending states are a
/// pair), an image equal to the last one written is skipped unless forced, packets go out 20 ms apart, the commits
/// follow, and the writer (and the controllers it wrote) stay busy for 250 ms after them.
/// </summary>
class TraceLink : ISteelSeriesHub
{
    public Func<double> Clock;                       // virtual seconds
    public readonly List<string> Lines = new List<string>();
    public bool AlcPresent = true;
    public bool DumpFrames;                          // "dump": keep the full bytes of every frame
    public double DumpFrom, DumpTo;

    static readonly DateTime Epoch = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    public static DateTime ToUtc(double seconds) { return Epoch.AddTicks((long)Math.Round(seconds * TimeSpan.TicksPerSecond)); }

    readonly HardwareState[] _pending = new HardwareState[2];
    readonly bool[] _pendingForce = new bool[2];
    readonly double[] _pendingAt = new double[2];
    readonly byte[][] _lastImage = new byte[2][];
    readonly double[] _lastCommit = { -1, -1 };
    readonly int[] _highestSlot = new int[2];        // the highest program slot written so far (HighestSlotWritten)
    // the highest slot of the write in flight and its commit's time (-1: none): noted in
    // _highestSlot once the virtual clock reaches the commit (FoldSlots), as the hub notes them at its commit
    readonly int[] _slotInFlight = new int[2];
    readonly double[] _slotCommitAt = { -1, -1 };
    double _busyUntil = -1;                          // the writer thread is busy until then
    readonly bool[] _writing = new bool[2];          // ...with these controllers
    public int Frames, AlcFrames, Writes;

    public double Now { get { return Clock(); } }
    string T(double t) { return t.ToString("0.0000", CultureInfo.InvariantCulture); }

    // ---- frames ----
    public bool SendFrame(byte[] f) { return Frame(0, f); }
    public bool SendAlcFrame(byte[] f) { return Frame(1, f); }

    bool Frame(int dev, byte[] f)
    {
        Advance();
        if (dev == 1 && !AlcPresent) return false;
        if (Busy(dev)) return false;                 // the real hub's TryEnter fails while the writer holds the device
        if (dev == 0) Frames++; else AlcFrames++;
        double t = Now;
        Lines.Add(T(t) + " FRAME " + Name(dev) + " " + Fnv(f, 0, f.Length));
        if (DumpFrames && t >= DumpFrom - 1e-9 && t <= DumpTo + 1e-9) Lines.Add("        " + DescribeFrame(dev, f));
        return true;
    }

    // ---- states ----
    public void SetHardwareState(PhysicalDevice d, HardwareState s, bool force)
    {
        Advance();
        int i = (int)d;
        Lines.Add(T(Now) + " HAND " + Name(i) + (force ? " force" : "") + " " + Describe(i, s));
        Queue(i, s, force);
        Advance();
    }

    public void SetHardwareStates(HardwareState klc, HardwareState alc, bool forceKlc, bool forceAlc)
    {
        Advance();
        Lines.Add(T(Now) + " PAIR" + (klc != null ? " KLC" + (forceKlc ? "+force" : "") : "") + (alc != null ? " ALC" + (forceAlc ? "+force" : "") : ""));
        if (klc != null) { Lines.Add(T(Now) + " HAND KLC" + (forceKlc ? " force" : "") + " " + Describe(0, klc)); Queue(0, klc, forceKlc); }
        if (alc != null) { Lines.Add(T(Now) + " HAND ALC" + (forceAlc ? " force" : "") + " " + Describe(1, alc)); Queue(1, alc, forceAlc); }
        Advance();
    }

    void Queue(int i, HardwareState s, bool force)
    {
        if (i == 1 && !AlcPresent) return;
        _pending[i] = s; _pendingForce[i] = force; _pendingAt[i] = Now;
    }

    /// <summary>The writer thread, caught up to the virtual clock.</summary>
    public void Advance()
    {
        double now = Now;
        while (true)
        {
            if (_busyUntil >= 0 && now < _busyUntil) return;
            if (_busyUntil >= 0) { _writing[0] = _writing[1] = false; }
            if (_pending[0] == null && _pending[1] == null) { _busyUntil = -1; return; }
            // the writer picks the queue up the moment it is free (or the moment something was queued)
            double start = Math.Max(_busyUntil < 0 ? 0 : _busyUntil, Math.Min(_pending[0] != null ? _pendingAt[0] : double.MaxValue, _pending[1] != null ? _pendingAt[1] : double.MaxValue));
            FoldSlots(start);   // an earlier write's commit lies before this one's start
            var packets = new List<byte[]>[2];
            var images = new byte[2][];
            var slots = new int[2];
            int n = 0, total = 0;
            for (int i = 0; i < 2; i++)
            {
                if (_pending[i] == null) continue;
                HardwareState state = _pending[i];
                List<byte[]> p = BuildPackets(i, state);
                byte[] img = Concat(p);
                bool force = _pendingForce[i];
                _pending[i] = null; _pendingForce[i] = false;
                // the one byte comparison, as the hub it stands in for (it was SsProtocol.SameBytes)
                if (!force && Bytes.Same(img, _lastImage[i])) { Lines.Add(T(start) + " SKIP " + Name(i) + " (image unchanged)"); continue; }
                packets[i] = p; images[i] = img; n++; total += p.Count;
                // the slots the write fills - noted at its commit, as the hub notes
                // them (FoldSlots): they were noted here, at the write's start
                if (state.Programs != null) foreach (DeviceProgram dp in state.Programs) if (dp != null && dp.Slot > slots[i]) slots[i] = Math.Min((int)dp.Slot, SsProtocol.MaxProgramSlots);
            }
            if (n == 0) { _busyUntil = -1; continue; }
            double commitAt = start + total * SsProtocol.InterPacketDelayMs / 1000.0;
            for (int i = 0; i < 2; i++)
            {
                if (packets[i] == null) continue;
                _writing[i] = true;
                _lastImage[i] = images[i];
                _lastCommit[i] = commitAt;
                _slotInFlight[i] = slots[i]; _slotCommitAt[i] = commitAt;
                Writes++;
                Lines.Add(T(start) + " WRITE " + Name(i) + " packets=" + packets[i].Count + " commit=" + T(commitAt) + " image=" + Fnv(images[i], 0, images[i].Length));
            }
            _busyUntil = commitAt + SsProtocol.CommitBusyMs / 1000.0;
            if (now < _busyUntil) return;
        }
    }

    bool Busy(int dev) { Advance(); return _busyUntil >= 0 && Now < _busyUntil && _writing[dev]; }

    /// <summary>
    /// When the writer is free again after what it has taken - the end of the busy time after
    /// its last commit -, as Advance left it: later than now while it writes or rests (a state handed over meanwhile waits
    /// in the queue for that moment), -1 once it is idle with nothing queued. Run.Leave goes on to it.
    /// </summary>
    public double BusyUntil { get { return _busyUntil; } }

    /// <summary>The slots of a write whose commit the virtual clock has reached (upTo) count as written, as LastCommitTime's commit does.</summary>
    void FoldSlots(double upTo)
    {
        for (int i = 0; i < 2; i++)
        {
            if (_slotCommitAt[i] < 0 || _slotCommitAt[i] > upTo) continue;
            if (_slotInFlight[i] > _highestSlot[i]) _highestSlot[i] = _slotInFlight[i];
            _slotCommitAt[i] = -1;
        }
    }

    // ---- the rest of ISteelSeriesHub ----
    public DeviceStatus GetStatus(PhysicalDevice d) { return d == PhysicalDevice.Alc && !AlcPresent ? DeviceStatus.Missing : DeviceStatus.Connected; }
    public bool IsPresent(PhysicalDevice d) { return d == PhysicalDevice.Klc || AlcPresent; }
    public string GetPath(PhysicalDevice d) { return "trace"; }
    public bool Flush(int ms) { Lines.Add(T(Now) + " FLUSH"); return true; }
    public void Rescan() { Lines.Add(T(Now) + " RESCAN"); }
    public void SetFullBrightness(PhysicalDevice d) { }
    public void TakeLightKey(Action<LightKeyPress> pressed) { }
    public bool DimsItself(PhysicalDevice d) { return false; }   // (the traces keep the brightness in the colors)
    public void SetBrightness(PhysicalDevice d, int level) { }
    public int StaysAt(PhysicalDevice d) { return -1; }
    public void SetColorScale(PhysicalDevice d, int r, int g, int b) { }   // (the traces make the device without its driver: no package's options, and the loop corrects the colors)
    public bool ColorScaleRefused(PhysicalDevice d) { return false; }
    public void ReapplyAll() { Lines.Add(T(Now) + " REAPPLY all"); }
    public void Reapply(PhysicalDevice d) { Lines.Add(T(Now) + " REAPPLY " + Name((int)d)); }
    public bool SendRaw(PhysicalDevice d, byte[] r, out string error) { error = null; Lines.Add(T(Now) + " RAW " + Name((int)d)); return true; }
    public int PendingJobs { get { return 0; } }
    public string LastError { get { return null; } }
    public long WritesCompleted { get { return Writes; } }
    public DateTime LastCommitTime(PhysicalDevice d)
    {
        Advance();
        double c = _lastCommit[(int)d];
        return c >= 0 && c <= Now ? ToUtc(c) : DateTime.MinValue;
    }
    public bool IsWriting(PhysicalDevice d) { return Busy((int)d); }
    public int HighestSlotWritten(PhysicalDevice d) { Advance(); FoldSlots(Now); return _highestSlot[(int)d]; }
    public string PowerStates(PhysicalDevice d) { return ""; }
    public void Dispose() { }

    // ---- content ----
    static string Name(int dev) { return dev == 0 ? "KLC" : "ALC"; }

    /// <summary>
    /// The packets the real writer builds for a state: the hub's own code (SteelSeriesHub.Packets).
    /// Never a copy of it, which a change of the real one would not reach.
    /// </summary>
    static List<byte[]> BuildPackets(int dev, HardwareState s)
    {
        return SteelSeriesHub.Packets(dev == 0 ? PhysicalDevice.Klc : PhysicalDevice.Alc, s);
    }

    static byte[] Concat(List<byte[]> packets)
    {
        var ms = new MemoryStream();
        foreach (byte[] p in packets) ms.Write(p, 0, p.Length);
        return ms.ToArray();
    }

    /// <summary>A state in words (Describe), for the compile trace.</summary>
    public static string DescribeState(int dev, HardwareState s) { return Describe(dev, s); }

    /// <summary>A state in words: the hash of its packets, then every record and every program (sorted by index).</summary>
    static string Describe(int dev, HardwareState s)
    {
        byte[] img = Concat(BuildPackets(dev, s));
        var sb = new StringBuilder();
        sb.Append("image=").Append(Fnv(img, 0, img.Length));
        var recs = new List<ColorRecord>(s.Records ?? new List<ColorRecord>());
        recs.Sort(delegate(ColorRecord a, ColorRecord b) { return a.Index.CompareTo(b.Index); });
        sb.Append(" records=").Append(recs.Count).Append(" [");
        for (int i = 0; i < recs.Count; i++)
        {
            ColorRecord r = recs[i];
            if (i > 0) sb.Append(' ');
            sb.Append(r.Index.ToString("X2"));
            if (r.Mode == SsProtocol.RecordModeStatic) sb.Append("=S").Append(Rgb(r.R, r.G, r.B));
            else if (r.Mode == SsProtocol.RecordModeProgram) sb.Append("=P").Append(r.Slot);
            else if (r.Mode == SsProtocol.RecordModeReactive) sb.Append("=R").Append(Rgb(r.R, r.G, r.B)).Append('/').Append(Rgb(r.RR, r.RG, r.RB)).Append('/').Append(r.ReactMs);
            else sb.Append("=M").Append(r.Mode);
        }
        sb.Append("] programs=").Append(s.Programs != null ? s.Programs.Count : 0);
        if (s.Programs != null)
            foreach (DeviceProgram p in s.Programs)
            {
                byte[] pk = SsProtocol.BuildProgramPacket(p);
                sb.Append(" {slot ").Append(p.Slot).Append(" start ").Append(Rgb(p.StartR, p.StartG, p.StartB)).Append(" steps");
                foreach (ProgramStep st in p.Steps) sb.Append(' ').Append(Rgb(st.R, st.G, st.B)).Append('/').Append(st.Duration);
                if (p.Wave != null && p.Wave.Enabled)
                    sb.Append(" wave ").Append(p.Wave.OriginX.ToString("0.###", CultureInfo.InvariantCulture)).Append(',').Append(p.Wave.OriginY.ToString("0.###", CultureInfo.InvariantCulture))
                      .Append(p.Wave.AxisX ? " x" : "").Append(p.Wave.AxisY ? " y" : "").Append(" repeats ").Append(p.Wave.Repeats.ToString("0.###", CultureInfo.InvariantCulture)).Append(p.Wave.Outward ? " out" : " in");
                sb.Append(" packet ").Append(Fnv(pk, 0, pk.Length)).Append('}');
            }
        return sb.ToString();
    }

    /// <summary>The records of a 0x0C frame in words (keyboard: id + color per slot; ALC: count then index + color).</summary>
    static string DescribeFrame(int dev, byte[] f)
    {
        var sb = new StringBuilder();
        int n = dev == 0 ? SsProtocol.MaxFrameRecords : f[3];
        for (int i = 0; i < n; i++)
        {
            int o = 5 + i * 4;
            if (dev == 0 && f[o] == SsProtocol.EmptySlotId) continue;
            sb.Append(f[o].ToString("X2")).Append('=').Append(Rgb(f[o + 1], f[o + 2], f[o + 3])).Append(' ');
        }
        return sb.ToString().TrimEnd();
    }

    static string Rgb(byte r, byte g, byte b) { return r.ToString("x2") + g.ToString("x2") + b.ToString("x2"); }

    public static string Fnv(byte[] data, int off, int len)
    {
        ulong h = 14695981039346656037UL;
        for (int i = off; i < off + len; i++) { h ^= data[i]; h *= 1099511628211UL; }
        return h.ToString("x16");
    }
}

/// <summary>
/// The app's own start-up wait for a scenario: its decision (RgbAppContext.StartupWhy, with
/// its StartupWait - private: by reflection) polled as the app polls it, over the loop's devices, on the link's commit
/// clock (TraceLink.ToUtc) and the virtual clock - so that the trace holds when the app starts the start-up clock.
/// </summary>
class AppStartupWait
{
    const System.Reflection.BindingFlags Hidden = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;
    static readonly Type App = typeof(RgbManagerForMsiLaptops.App.RgbAppContext);
    readonly System.Reflection.MethodInfo _decide = App.GetMethod("StartupWhy", Hidden);
    readonly object _wait = Activator.CreateInstance(App.GetNestedType("StartupWait", System.Reflection.BindingFlags.NonPublic), true);
    readonly List<ILightingDevice> _devices = new List<ILightingDevice>();
    readonly RenderLoop _loop;

    /// <summary>The app's cap of its start-up hold (StartupHoldSeconds).</summary>
    public static double HoldSeconds { get { return (double)App.GetField("StartupHoldSeconds", Hidden).GetValue(null); } }

    /// <summary>The calm the streams must have at a boot or a sign-in (StartupCalmBootMs): a Windows start.</summary>
    public static int BootCalmMs { get { return (int)App.GetField("StartupCalmBootMs", Hidden).GetValue(null); } }

    public AppStartupWait(RenderLoop loop)
    {
        _loop = loop;
        foreach (ZoneInfo z in loop.Zones) { ILightingDevice d = loop.DeviceOf(z.Id); if (d != null && !_devices.Contains(d)) _devices.Add(d); }
    }

    /// <summary>One poll at virtual time t (the wait's clock from 0): why the start-up clock starts now, or null.</summary>
    public string Poll(double t, int needMs)
    {
        return (string)_decide.Invoke(null, new object[] { _wait, (long)Math.Round(t * 1000), TraceLink.ToUtc(t), _devices, (Func<double>)_loop.StreamCalmSeconds, needMs, false });
    }
}

/// <summary>One scenario: a design, actions at virtual times, a length. Runs the loop the way its thread would.</summary>
class Scenario
{
    public string Name;
    public double Length = 3.0;
    public Action<Run> Setup;
}

class Run
{
    public double T;                                  // virtual time
    public RenderLoop Loop;
    public TraceLink Link;
    readonly List<KeyValuePair<double, Action>> _actions = new List<KeyValuePair<double, Action>>();
    bool _stopped;

    public void At(double t, Action a) { _actions.Add(new KeyValuePair<double, Action>(t, a)); }

    /// <summary>The render thread: a frame, then the period the loop asks for; a configuration change wakes it at once.</summary>
    public void Go(double end)
    {
        // stable by time: actions given for the same moment run in the order they were given
        var order = new List<int>();
        for (int i = 0; i < _actions.Count; i++) order.Add(i);
        order.Sort(delegate(int a, int b) { int c = _actions[a].Key.CompareTo(_actions[b].Key); return c != 0 ? c : a.CompareTo(b); });
        int next = 0;
        double frameAt = 0;
        while (!_stopped)
        {
            if (next < order.Count && _actions[order[next]].Key <= frameAt + 1e-9)
            {
                double at = _actions[order[next]].Key;
                if (at > T) T = at;
                _actions[order[next]].Value();
                next++;
                if (_stopped) break;
                if (Loop.TestKicked) frameAt = T;       // the real loop's wait ends: a frame now
                continue;
            }
            if (frameAt > end + 1e-9) break;
            T = frameAt;
            Link.Advance();
            double period = Loop.TestStep(T);
            Link.Advance();
            frameAt = T + period;
        }
    }

    /// <summary>
    /// The app is closed (tray Exit, Windows shutdown): what Stop(mode) does after the thread ended - and, as the app's
    /// exit then waits for the writer (the devices' Flush), the virtual clock goes on until the link has written what was
    /// handed over and rested after it (TraceLink.BusyUntil). The clock stopped at the leave:
    /// a state queued behind another controller's write - KeepRunning hands the keyboard's and the bar's over one by one,
    /// and the bar's waited for the keyboard's 250 ms rest - was never written in the trace, nor said to be skipped
    /// (12-exit-keep-running had no WRITE ALC line).
    /// </summary>
    public void Leave(StopMode mode)
    {
        Link.Lines.Add(T.ToString("0.0000", CultureInfo.InvariantCulture) + " LEAVE " + mode);
        Loop.TestLeave(mode);
        Link.Advance();
        // each round takes the next write off the queue (the writer is free then); a few rounds are all there can be - two
        // controllers, each with at most one state queued
        for (int round = 0; round < 8 && Link.BusyUntil > T; round++)
        {
            T = Link.BusyUntil;
            Link.Advance();
        }
        _stopped = true;
    }
}

static class GoldenTrace
{
    // ---- design helpers ----
    static Layer L(string effect, params object[] kv)
    {
        var l = new Layer(); l.EffectId = effect;
        for (int i = 0; i + 1 < kv.Length; i += 2) l.Params[(string)kv[i]] = kv[i + 1];
        return l;
    }

    static DeviceDesign D(RenderMode mode, params Layer[] layers)
    {
        var d = new DeviceDesign(); d.Mode = mode;
        foreach (Layer l in layers) d.Layers.Add(l);
        return d;
    }

    static Profile P(DeviceDesign kb, DeviceDesign bar, DeviceDesign logo)
    {
        var p = new Profile(); p.Name = "trace"; p.MasterBrightness = 1.0;
        p.SetZoneDesign(ZoneIds.Keyboard, kb); p.SetZoneDesign(ZoneIds.Bar, bar); p.SetZoneDesign(ZoneIds.Logo, logo);
        return p;
    }

    static Layer Trigger(string kind, double value, params Layer[] children)
    {
        Layer t = Layer.NewTrigger(new TriggerCondition(kind, "", value));
        foreach (Layer c in children) t.Children.Add(c);
        return t;
    }

    static Layer Fade(Layer l, double enter, double exit)
    {
        if (enter > 0) l.Enter = new LayerTransition(TransitionKinds.Fade, enter, "");
        if (exit > 0) l.Exit = new LayerTransition(TransitionKinds.Fade, exit, "");
        return l;
    }

    static DeviceDesign Static(string hex, RenderMode mode) { return D(mode, L("static", "color", hex)); }

    static List<Scenario> Scenarios()
    {
        var list = new List<Scenario>();
        Scenario s;

        // 01 - the start of the app with a start-up trigger on every zone: dark hold, the first tables, the clock
        // starts (restart with entrances), the trigger ends after four seconds, the normal lighting takes over
        s = new Scenario(); s.Name = "01-startup"; s.Length = 8.0;
        s.Setup = delegate(Run r)
        {
            Layer kT = Trigger(TriggerKinds.Startup, 0, Fade(L("carWelcome"), 0, 1));
            Layer bT = Trigger(TriggerKinds.Startup, 0, Fade(L("carWelcome"), 0, 1));
            Layer lT = Trigger(TriggerKinds.Startup, 0, Fade(L("carWelcome"), 0, 1));
            Profile p = P(D(RenderMode.Auto, Fade(L("rainbowWave"), 0, 1), kT),
                          D(RenderMode.Auto, Fade(L("spiral"), 0, 1), bT),
                          D(RenderMode.Auto, Fade(L("static", "color", "#ff00ff"), 0, 1), lT));
            string[] ids = { kT.Id, bT.Id, lT.Id };
            r.Loop.SetStartupHold(true);
            r.Loop.SetProfile(p);
            r.Loop.SetActiveGroups(ids);
            r.At(0.6, delegate { r.Loop.RestartGroups(ids, true); r.Loop.SetStartupHold(false); });
            r.At(4.6, delegate { r.Loop.SetActiveGroups(null); r.Loop.ForceNext(); });
        };
        list.Add(s);

        // 02 - static colors in Auto; two quick changes inside the settle time, one later
        s = new Scenario(); s.Name = "02-static-settle"; s.Length = 4.0;
        s.Setup = delegate(Run r)
        {
            r.Loop.SetProfile(P(Static("#ff0000", RenderMode.Auto), Static("#0000ff", RenderMode.Auto), Static("#00ff00", RenderMode.Auto)));
            r.At(1.0, delegate { r.Loop.SetDesign(ZoneIds.Keyboard, Static("#00ff00", RenderMode.Auto)); });
            r.At(1.1, delegate { r.Loop.SetDesign(ZoneIds.Keyboard, Static("#0000ff", RenderMode.Auto)); });
            r.At(2.5, delegate { r.Loop.SetDesign(ZoneIds.Bar, Static("#ffffff", RenderMode.Auto)); r.Loop.SetDesign(ZoneIds.Logo, Static("#ff8000", RenderMode.Auto)); });
        };
        list.Add(s);

        // 03 - software effects streamed on the keyboard and the bar, a static logo riding along
        s = new Scenario(); s.Name = "03-stream"; s.Length = 2.5;
        s.Setup = delegate(Run r)
        {
            r.Loop.SetProfile(P(D(RenderMode.Software, L("rainbowWave")), D(RenderMode.Software, L("gradientScroll")), Static("#ff00ff", RenderMode.Auto)));
        };
        list.Add(s);

        // 04 - the bar streams, the logo plays a program; then the bar's stream ends and the table follows
        s = new Scenario(); s.Name = "04-alc-mixed"; s.Length = 4.0;
        s.Setup = delegate(Run r)
        {
            r.Loop.SetProfile(P(Static("#202020", RenderMode.Auto), D(RenderMode.Auto, L("spiral")), D(RenderMode.Auto, L("breathing"))));
            r.At(1.5, delegate { r.Loop.SetDesign(ZoneIds.Bar, Static("#ff0000", RenderMode.Auto)); });
        };
        list.Add(s);

        // 05 - a profile switch while the keyboard streams: the cross-fade
        s = new Scenario(); s.Name = "05-crossfade"; s.Length = 2.5;
        s.Setup = delegate(Run r)
        {
            r.Loop.SetProfile(P(D(RenderMode.Software, L("rainbowWave")), Static("#000080", RenderMode.Auto), Static("#000080", RenderMode.Auto)));
            r.At(1.0, delegate { r.Loop.SetProfile(P(D(RenderMode.Software, L("sinewave")), Static("#800000", RenderMode.Auto), Static("#800000", RenderMode.Auto))); });
        };
        list.Add(s);

        // 06 - a trigger with entrance and exit animations comes and goes
        s = new Scenario(); s.Name = "06-trigger-transitions"; s.Length = 5.0;
        s.Setup = delegate(Run r)
        {
            Layer t = Trigger(TriggerKinds.Plugged, 0, Fade(L("static", "color", "#ff0000"), 1.0, 1.0));
            r.Loop.SetProfile(P(D(RenderMode.Auto, L("static", "color", "#0000ff"), t), Static("#0000ff", RenderMode.Auto), Static("#0000ff", RenderMode.Auto)));
            r.At(0.5, delegate { r.Loop.SetActiveGroups(new[] { t.Id }); r.Loop.ForceNext(); });
            r.At(2.5, delegate { r.Loop.SetActiveGroups(null); r.Loop.ForceNext(); });
        };
        list.Add(s);

        // 07 - a trigger that changes often (every 10 s) makes an Auto zone stream
        s = new Scenario(); s.Name = "07-frequent-trigger"; s.Length = 3.0;
        s.Setup = delegate(Run r)
        {
            Layer t = Trigger(TriggerKinds.Every, 10, L("static", "color", "#ffffff"));
            r.Loop.SetProfile(P(D(RenderMode.Auto, L("static", "color", "#004000"), t), Static("#004000", RenderMode.Auto), Static("#004000", RenderMode.Auto)));
            r.At(0.5, delegate { r.Loop.SetActiveGroups(new[] { t.Id }); r.Loop.ForceNext(); });
            r.At(1.5, delegate { r.Loop.SetActiveGroups(null); r.Loop.ForceNext(); });
        };
        list.Add(s);

        // 08 - effects the device plays by itself in Auto (programs), and a change of one of them
        s = new Scenario(); s.Name = "08-device-programs"; s.Length = 3.0;
        s.Setup = delegate(Run r)
        {
            r.Loop.SetProfile(P(D(RenderMode.Auto, L("breathing")), D(RenderMode.Auto, L("colorCycle")), D(RenderMode.Auto, L("breathing"))));
            r.At(1.0, delegate { r.Loop.SetDesign(ZoneIds.Keyboard, D(RenderMode.Auto, L("breathing", "fadeSeconds", 2.0))); });
        };
        list.Add(s);

        // 09 - the keyboard's in-device reactive mode (records of mode 8)
        s = new Scenario(); s.Name = "09-reactive-hardware"; s.Length = 1.5;
        s.Setup = delegate(Run r)
        {
            r.Loop.SetProfile(P(D(RenderMode.Hardware, L("hwReactive")), Static("#000000", RenderMode.Auto), Static("#000000", RenderMode.Auto)));
        };
        list.Add(s);

        // 10 - the display goes off (keep-alive programs, the write held) and comes back (forced rewrite)
        s = new Scenario(); s.Name = "10-screen-off"; s.Length = 7.0;
        s.Setup = delegate(Run r)
        {
            r.Loop.SetProfile(P(Static("#ff0000", RenderMode.Auto), Static("#00ff00", RenderMode.Auto), Static("#0000ff", RenderMode.Auto)));
            r.At(1.0, delegate { r.Loop.SetScreenOffMode(true); r.Loop.HoldHardwareWrites(3.0); });
            r.At(5.0, delegate { r.Loop.SetScreenOffMode(false); r.Loop.ForceWakeRewrite(); });
        };
        list.Add(s);

        // 11 - the end of a stream: the last frame, then the table
        s = new Scenario(); s.Name = "11-stream-end"; s.Length = 3.5;
        s.Setup = delegate(Run r)
        {
            r.Loop.SetProfile(P(D(RenderMode.Software, L("rainbowWave")), D(RenderMode.Software, L("gradientScroll")), Static("#ffff00", RenderMode.Auto)));
            r.At(1.5, delegate { r.Loop.SetDesign(ZoneIds.Keyboard, Static("#ff0000", RenderMode.Auto)); r.Loop.SetDesign(ZoneIds.Bar, D(RenderMode.Auto, L("breathing"))); });
        };
        list.Add(s);

        // 12 - tray Exit while streaming: the in-device versions of the streamed zones are written
        s = new Scenario(); s.Name = "12-exit-keep-running"; s.Length = 5.0;
        s.Setup = delegate(Run r)
        {
            r.Loop.SetProfile(P(D(RenderMode.Software, L("rainbowWave")), D(RenderMode.Software, L("spiral")), Static("#ff00ff", RenderMode.Auto)));
            r.At(2.0, delegate { r.Leave(StopMode.KeepRunning); });
        };
        list.Add(s);

        // 13 - Windows shutdown with "dark"
        s = new Scenario(); s.Name = "13-exit-dark"; s.Length = 5.0;
        s.Setup = delegate(Run r)
        {
            r.Loop.SetProfile(P(D(RenderMode.Auto, L("breathing")), Static("#00ff00", RenderMode.Auto), Static("#0000ff", RenderMode.Auto)));
            r.At(1.5, delegate { r.Leave(StopMode.Dark); });
        };
        list.Add(s);

        // 14 - Windows shutdown leaving the normal lighting behind (compiled from the profile)
        s = new Scenario(); s.Name = "14-exit-leave-behind"; s.Length = 5.0;
        s.Setup = delegate(Run r)
        {
            Profile p = P(Static("#ff8000", RenderMode.Auto), D(RenderMode.Software, L("spiral")), Static("#00ffff", RenderMode.Auto));
            r.Loop.SetProfile(p);
            r.At(1.0, delegate { r.Loop.SetLeaveBehind(p, new List<string>()); });
            r.At(1.5, delegate { r.Leave(StopMode.LeaveBehind); });
        };
        list.Add(s);

        // 15 - the test color, color correction and the master brightness (down, off, back). The
        // brightness steps are 1.5 s apart: longer than the bar controller's settle time (0.8 s) and the idle step of a
        // loop whose zones are all off - 0.5 s apart, the bar's and the logo's tables of the half brightness and of the
        // lights off were never written, and the trace held no memory write of them
        s = new Scenario(); s.Name = "15-test-color-brightness"; s.Length = 7.5;
        s.Setup = delegate(Run r)
        {
            r.Loop.SetProfile(P(D(RenderMode.Software, L("rainbowWave")), Static("#ffffff", RenderMode.Auto), Static("#ffffff", RenderMode.Auto)));
            r.At(0.5, delegate { r.Loop.SetColorCorrection(ZoneIds.Keyboard, new ChannelGain(1, 1, 0.5)); });
            r.At(1.0, delegate { r.Loop.SetTestColor(new int[] { 255, 80, 160 }); });
            r.At(1.5, delegate { r.Loop.SetColorCorrection(ZoneIds.Bar, new ChannelGain(0.8, 1, 1)); });
            r.At(2.5, delegate { r.Loop.SetTestColor(null); });
            r.At(3.0, delegate { r.Loop.SetMasterBrightness(0.5); });
            r.At(4.5, delegate { r.Loop.SetMasterBrightness(0); });
            r.At(6.0, delegate { r.Loop.SetMasterBrightness(1.0); });
        };
        list.Add(s);

        // 16 - the bar controller shows up two seconds late (at boot it enumerates after the keyboard)
        s = new Scenario(); s.Name = "16-alc-late"; s.Length = 4.0;
        s.Setup = delegate(Run r)
        {
            r.Link.AlcPresent = false;
            r.Loop.SetProfile(P(Static("#ff0000", RenderMode.Auto), D(RenderMode.Auto, L("spiral")), Static("#00ff00", RenderMode.Auto)));
            r.At(2.0, delegate { r.Link.AlcPresent = true; });
        };
        list.Add(s);

        // 17 - Hardware mode: software effects as one-program approximations
        s = new Scenario(); s.Name = "17-hardware-approximations"; s.Length = 2.0;
        s.Setup = delegate(Run r)
        {
            r.Loop.SetProfile(P(D(RenderMode.Hardware, L("carWelcome")), D(RenderMode.Hardware, L("comet")), Static("#ff0000", RenderMode.Hardware)));
        };
        list.Add(s);

        // 18 - editing with Live Preview on: the edits drive the device, then the design is saved
        s = new Scenario(); s.Name = "18-live-edit"; s.Length = 3.5;
        s.Setup = delegate(Run r)
        {
            r.Loop.SetProfile(P(Static("#ff0000", RenderMode.Auto), Static("#ff0000", RenderMode.Auto), Static("#ff0000", RenderMode.Auto)));
            r.At(0.5, delegate { r.Loop.SetLivePreview(true); r.Loop.SetEditDesign(ZoneIds.Keyboard, Static("#00ff00", RenderMode.Auto)); });
            r.At(0.8, delegate { r.Loop.SetEditDesign(ZoneIds.Keyboard, Static("#0000ff", RenderMode.Auto)); });
            r.At(2.0, delegate { r.Loop.SetDesign(ZoneIds.Keyboard, Static("#0000ff", RenderMode.Auto)); r.Loop.SetEditDesign(ZoneIds.Keyboard, null); });
        };
        list.Add(s);

        // 19 - the keyboard and the front bar play the same Rainbow wave at the top level: one picture
        // across them (DeckScenes); a trigger covers the keyboard's with white from 1 s to 2.5 s - the bar's goes on -
        // and when it ends the keyboard is back in the bar's rainbow. No trace held what the link sends the devices. The
        // wave runs at 45 degrees, so that a LED's height counts: on the deck the keyboard's rows are squeezed into the
        // deck's height and the bar is a row below them, each zone alone has its own heights.
        // Left to right, as first written, every LED's color hangs on its X alone - the same on the deck and
        // off it - and the scenario recorded the same bytes with no deck at all: it held nothing of the link
        s = new Scenario(); s.Name = "19-deck-link"; s.Length = 4.0;
        s.Setup = delegate(Run r)
        {
            Layer t = Trigger(TriggerKinds.Plugged, 0, L("static", "color", "#ffffff"));
            r.Loop.SetProfile(P(D(RenderMode.Software, L("rainbowWave", "angle", 45.0), t), D(RenderMode.Software, L("rainbowWave", "angle", 45.0)), Static("#ff00ff", RenderMode.Auto)));
            r.At(1.0, delegate { r.Loop.SetActiveGroups(new[] { t.Id }); });
            r.At(2.5, delegate { r.Loop.SetActiveGroups(null); });
        };
        list.Add(s);

        // 20 - the end of a Windows session: a shutdown trigger with a sweep of one 1 s pass on
        // every zone over a streamed Rainbow wave; at WM_QUERYENDSESSION (0.5 s) it fires - urgent - and the loop is told it
        // plays for the session's end (RenderLoop.BeginSessionEnd); its run ends at 1.5 s and the app hands the set without
        // it: the lights go black with the cross-fade, and once they are black every controller gets its dark leave state;
        // WM_ENDSESSION comes late (3.5 s), and its Stop(Dark) writes nothing more. Before, the run's end brought the Rainbow
        // wave back until the Stop
        s = new Scenario(); s.Name = "20-session-end-dark"; s.Length = 5.0;
        s.Setup = delegate(Run r)
        {
            Layer[] ts = new Layer[3];
            for (int i = 0; i < 3; i++) { ts[i] = Trigger(TriggerKinds.Shutdown, 0, L("welcomeSweep", "pass", 1.0)); ts[i].Run = TriggerRun.Once; }
            r.Loop.SetProfile(P(D(RenderMode.Software, L("rainbowWave"), ts[0]), D(RenderMode.Software, L("rainbowWave"), ts[1]), D(RenderMode.Software, L("rainbowWave"), ts[2])));
            string[] ids = { ts[0].Id, ts[1].Id, ts[2].Id };
            r.At(0.5, delegate { r.Loop.SetActiveGroups(ids, true); r.Loop.ForceNext(); r.Loop.BeginSessionEnd(ids); });
            r.At(1.5, delegate { r.Loop.SetActiveGroups(null); });
            r.At(3.5, delegate { r.Leave(StopMode.Dark); });
        };
        list.Add(s);

        // 21 - the same with a run of 2 s whose red fades out for 1 s ("seconds": it lets go at 1.5 s, by the
        // length of its exit): the red's exit plays over black, then the dark leave state; WM_ENDSESSION at 3.5 s writes
        // nothing more
        s = new Scenario(); s.Name = "21-session-end-exit"; s.Length = 5.0;
        s.Setup = delegate(Run r)
        {
            Layer[] ts = new Layer[3];
            for (int i = 0; i < 3; i++)
            {
                ts[i] = Trigger(TriggerKinds.Shutdown, 0, Fade(L("static", "color", "#ff0000"), 0, 1.0));
                ts[i].Run = TriggerRun.Seconds; ts[i].RunValue = 2.0;
            }
            r.Loop.SetProfile(P(D(RenderMode.Software, L("rainbowWave"), ts[0]), D(RenderMode.Software, L("rainbowWave"), ts[1]), D(RenderMode.Software, L("rainbowWave"), ts[2])));
            string[] ids = { ts[0].Id, ts[1].Id, ts[2].Id };
            r.At(0.5, delegate { r.Loop.SetActiveGroups(ids, true); r.Loop.ForceNext(); r.Loop.BeginSessionEnd(ids); });
            r.At(1.5, delegate { r.Loop.SetActiveGroups(null); });
            r.At(3.5, delegate { r.Leave(StopMode.Dark); });
        };
        list.Add(s);

        // 22 - Windows calls the end off (WM_ENDSESSION with FALSE) at 2.5 s, after the dark of scenario 20:
        // the keyboard's streamed Rainbow wave comes back, and the static green the bar and the logo play from their memory
        // is written to it again (the dark leave state was there)
        s = new Scenario(); s.Name = "22-session-end-canceled"; s.Length = 4.0;
        s.Setup = delegate(Run r)
        {
            Layer[] ts = new Layer[3];
            for (int i = 0; i < 3; i++) { ts[i] = Trigger(TriggerKinds.Shutdown, 0, L("welcomeSweep", "pass", 1.0)); ts[i].Run = TriggerRun.Once; }
            r.Loop.SetProfile(P(D(RenderMode.Software, L("rainbowWave"), ts[0]), D(RenderMode.Auto, L("static", "color", "#00ff00"), ts[1]), D(RenderMode.Auto, L("static", "color", "#00ff00"), ts[2])));
            string[] ids = { ts[0].Id, ts[1].Id, ts[2].Id };
            r.At(0.5, delegate { r.Loop.SetActiveGroups(ids, true); r.Loop.ForceNext(); r.Loop.BeginSessionEnd(ids); });
            r.At(1.5, delegate { r.Loop.SetActiveGroups(null); });
            r.At(2.5, delegate { r.Loop.CancelSessionEnd(); });
        };
        list.Add(s);

        // 23 - the start of the app at a Windows start with a start-up trigger on
        // every zone (01's designs), the bar + logo controller 1.5 s late. The app's own wait decides when the start-up clock
        // starts (AppStartupWait, polled every 30 ms, with a boot's calm): after the bar's first table and its first frames -
        // a line "ARM" with the app's words -, then the restart with entrances and the hold let go, as the app's ArmStartup
        // does; the triggers end four seconds on and the normal lighting takes over. No trace held the start-up trigger with a
        // late controller (16 has no trigger, 01 no late controller)
        s = new Scenario(); s.Name = "23-startup-alc-late"; s.Length = 9.0;
        s.Setup = delegate(Run r)
        {
            Layer kT = Trigger(TriggerKinds.Startup, 0, Fade(L("carWelcome"), 0, 1));
            Layer bT = Trigger(TriggerKinds.Startup, 0, Fade(L("carWelcome"), 0, 1));
            Layer lT = Trigger(TriggerKinds.Startup, 0, Fade(L("carWelcome"), 0, 1));
            Profile p = P(D(RenderMode.Auto, Fade(L("rainbowWave"), 0, 1), kT),
                          D(RenderMode.Auto, Fade(L("spiral"), 0, 1), bT),
                          D(RenderMode.Auto, Fade(L("static", "color", "#ff00ff"), 0, 1), lT));
            string[] ids = { kT.Id, bT.Id, lT.Id };
            r.Link.AlcPresent = false;
            r.Loop.SetStartupHold(true, AppStartupWait.HoldSeconds);
            r.Loop.SetProfile(p);
            r.Loop.SetActiveGroups(ids);
            var wait = new AppStartupWait(r.Loop);
            double armedAt = -1;
            bool over = false;
            r.At(1.5, delegate { r.Link.AlcPresent = true; });
            for (int i = 1; i * 0.03 <= 9.0 + 1e-9; i++)
                r.At(i * 0.03, delegate
                {
                    if (armedAt < 0)
                    {
                        string why = wait.Poll(r.T, AppStartupWait.BootCalmMs);
                        if (why == null) return;
                        armedAt = r.T;
                        r.Link.Lines.Add(r.T.ToString("0.0000", CultureInfo.InvariantCulture) + " ARM " + why);
                        r.Loop.RestartGroups(ids, true);
                        r.Loop.SetStartupHold(false);
                    }
                    else if (!over && r.T >= armedAt + 4.0 - 1e-9) { over = true; r.Loop.SetActiveGroups(null); r.Loop.ForceNext(); }
                });
        };
        list.Add(s);

        // 90 - every effect on its own (EffectsTrace)
        s = new Scenario(); s.Name = EffectsScenario;
        list.Add(s);

        // 91 - what the controllers' memory gets for each of the sample profiles (CompileTrace)
        s = new Scenario(); s.Name = CompileScenario;
        list.Add(s);

        return list;
    }

    const string EffectsScenario = "90-effects";
    const string CompileScenario = "91-compile";

    // ---- the sample profiles compiled for the controllers' memory ---- The scenarios above compile a dozen designs
    // inside the whole loop. This one compiles the 25 sample profiles (SampleProfiles; with and without their triggers)
    // and a stack with more programs than the 18 slots, at three brightnesses and three color corrections, with and
    // without approximations and stand-by, for every combination of streamed bar and logo, and the leaves (black
    // programs past the new state's slots, the dark leave). One line per profile, trigger setting and controller: the
    // number of cases and programs and a hash over the packets of every case. Recorded anew with every decided change
    // of the in-device programs. The random effects draw from a fixed seed (EffectState.TestSeed); a stack that still
    // differs between two runs (one that reads the clock) is written down as "unstable".
    static List<string> CompileTrace()
    {
        EffectState.TestSeed = 7;   // the random effects draw the same numbers on every run
        try { return CompileTraceSeeded(); }
        finally { EffectState.TestSeed = 0; }
    }

    static List<string> CompileTraceSeeded()
    {
        var lines = new List<string>();
        List<Profile> profiles = SelfTestShared.SampleProfiles.All();
        profiles.Add(SlotOverflowProfile());
        var gains = new ChannelGain[] { ChannelGain.One, new ChannelGain(1, 1, 0.5), new ChannelGain(0.8, 0.6, 0.25) };
        double[] brights = { 1.0, 0.55, 0.0 };
        var link = new TraceLink(); link.Clock = delegate { return 0.0; };
        var group = new RgbManagerForMsiLaptops.Packages.SteelSeries.SteelSeriesGroup(link);
        var klc = new RgbManagerForMsiLaptops.Packages.SteelSeries.KlcDevice(link, group, ReferenceMachine.KlcKey, false);
        var alc = new RgbManagerForMsiLaptops.Packages.SteelSeries.AlcDevice(link, group, ReferenceMachine.AlcKey, RgbManagerForMsiLaptops.Packages.SteelSeries.SsProtocol.AlcReferenceLights);
        foreach (Profile p in profiles)
            for (int tg = 0; tg < 2; tg++)
            {
                var groups = new List<string>();
                if (tg == 1)
                    foreach (string zoneId in ZoneIds.Standard)
                    {
                        DeviceDesign zd = p.ZoneDesign(zoneId);
                        if (zd != null) foreach (Layer t in zd.AllLayers()) if (t.IsTrigger && t.Enabled) groups.Add(t.Id);
                    }
                if (tg == 1 && groups.Count == 0) continue;
                string head = p.Name + (tg == 1 ? " triggers" : "");
                string k1 = CompileKeyboardCases(p, groups, gains, brights, klc), k2 = CompileKeyboardCases(p, groups, gains, brights, klc);
                lines.Add("COMPILE " + head + " KLC " + (k1 == k2 ? k1 : "unstable"));
                string a1 = CompileAlcCases(p, groups, gains, brights, alc), a2 = CompileAlcCases(p, groups, gains, brights, alc);
                lines.Add("COMPILE " + head + " ALC " + (a1 == a2 ? a1 : "unstable"));
            }
        return lines;
    }

    static Compositor CompileComp(string zoneId, DeviceDesign d, ICollection<string> groups)
    {
        var c = new Compositor(ReferenceMachine.Zone(zoneId), EffectRegistry.Get);
        c.ActiveGroups = groups;
        c.HardwareSimulation = true;
        if (d != null) c.SetDesign(d);
        return c;
    }

    /// <summary>"cases=N programs=M hash=H": every keyboard case of a profile (fresh compositors, so a run does not depend on the one before).</summary>
    static string CompileKeyboardCases(Profile p, List<string> groups, ChannelGain[] gains, double[] brights, ILightingDevice klc)
    {
        Compositor k = CompileComp(ZoneIds.Keyboard, p.ZoneDesign(ZoneIds.Keyboard), groups);
        var acc = new CaseHash();
        DeviceState prev = null;
        foreach (ChannelGain g in gains)
            foreach (double br in brights)
                for (int ap = 0; ap < 2; ap++)
                    for (int sb = 0; sb < 2; sb++)
                    {
                        bool approx = ap == 1, standby = sb == 1;
                        var still = new StillDescription(); still.Standby = standby;
                        still.Zones.Add(ReferenceMachine.Still(k, br, g, approx));
                        DeviceState st = klc.Compile(still);
                        acc.Add(0, st);
                        if (prev != null && !standby)
                        {
                            var still2 = new StillDescription(); still2.Zones.Add(ReferenceMachine.Still(k, br, g, approx));
                            acc.Add(0, klc.CompileLeave(still2, prev));
                            var still3 = new StillDescription(); still3.Zones.Add(StillBuilder.Dark(k.Zone));
                            acc.Add(0, klc.CompileLeave(still3, prev));
                        }
                        prev = st;
                    }
        return acc.ToString();
    }

    static string CompileAlcCases(Profile p, List<string> groups, ChannelGain[] gains, double[] brights, ILightingDevice alc)
    {
        Compositor b = CompileComp(ZoneIds.Bar, p.ZoneDesign(ZoneIds.Bar), groups), l = CompileComp(ZoneIds.Logo, p.ZoneDesign(ZoneIds.Logo), groups);
        var acc = new CaseHash();
        DeviceState prev = null;
        foreach (ChannelGain g in gains)
            foreach (double br in brights)
                for (int sb = 0; sb < 2; sb++)
                    for (int sm = 0; sm < 4; sm++)
                    {
                        bool standby = sb == 1, bs = (sm & 1) != 0, ls = (sm & 2) != 0;
                        double lb = br == 1.0 ? 0.55 : 1.0;   // the logo at another brightness than the bar
                        var sa = new StillDescription(); sa.Standby = standby;
                        sa.Zones.Add(br > 0 && !bs ? ReferenceMachine.Still(b, br, g, true) : StillBuilder.Dark(b.Zone));
                        sa.Zones.Add(lb > 0 && !ls ? ReferenceMachine.Still(l, lb, g, true) : StillBuilder.Dark(l.Zone));
                        DeviceState st = alc.Compile(sa);
                        acc.Add(1, st);
                        if (prev != null && sm == 0 && !standby)
                        {
                            var sd = new StillDescription(); sd.Zones.Add(StillBuilder.Dark(b.Zone)); sd.Zones.Add(StillBuilder.Dark(l.Zone));
                            acc.Add(1, alc.CompileLeave(sd, prev));
                        }
                        if (sm == 0) prev = st;
                    }
        return acc.ToString();
    }

    /// <summary>Case count, program count and a running hash over the packets the writer would send for each case.</summary>
    class CaseHash
    {
        int _cases, _programs;
        ulong _h = 14695981039346656037UL;

        public void Add(int dev, DeviceState s)
        {
            var hw = ((RgbManagerForMsiLaptops.Packages.SteelSeries.SteelSeriesState)s).Hw;
            _cases++; _programs += hw.Programs.Count;
            string d = TraceLink.DescribeState(dev, hw);
            foreach (char c in d) { _h ^= c; _h *= 1099511628211UL; }
        }

        public override string ToString() { return "cases=" + _cases + " programs=" + _programs + " hash=" + _h.ToString("x16"); }
    }

    /// <summary>More animated layers than a controller has program slots: 20 on the keyboard, 12 on the bar and 8 on the logo (see-through, so none hides another).</summary>
    static Profile SlotOverflowProfile()
    {
        var p = new Profile(); p.Name = "slot overflow"; p.MasterBrightness = 1.0;
        DeviceDesign kbDesign = new DeviceDesign(), barDesign = new DeviceDesign(), logoDesign = new DeviceDesign();
        p.SetZoneDesign(ZoneIds.Keyboard, kbDesign); p.SetZoneDesign(ZoneIds.Bar, barDesign); p.SetZoneDesign(ZoneIds.Logo, logoDesign);
        LedPoint[] kb = ReferenceMachine.Zone(ZoneIds.Keyboard).CopyLeds(), bar = ReferenceMachine.Zone(ZoneIds.Bar).CopyLeds();
        for (int i = 0; i < 20; i++)
        {
            var l = new Layer(); l.EffectId = i % 2 == 0 ? "breathing" : "colorCycle"; l.Opacity = 0.9;
            l.Params["fadeSeconds"] = 1.0 + i * 0.1;
            l.Mask = new List<int>(); for (int j = i; j < kb.Length; j += 5) l.Mask.Add(kb[j].Id);
            kbDesign.Layers.Add(l);
        }
        for (int i = 0; i < 12; i++)
        {
            var l = new Layer(); l.EffectId = i % 3 == 0 ? "colorCycle" : "breathing"; l.Opacity = 0.9;
            l.Params["fadeSeconds"] = 0.8 + i * 0.15;
            l.Mask = new List<int>(); for (int j = i; j < bar.Length; j += 4) l.Mask.Add(bar[j].Id);
            barDesign.Layers.Add(l);
        }
        for (int i = 0; i < 8; i++)
        {
            var l = new Layer(); l.EffectId = "breathing"; l.Opacity = 0.9; l.Params["fadeSeconds"] = 0.7 + i * 0.2;
            logoDesign.Layers.Add(l);
        }
        return p;
    }

    // ---- every effect on its own ----
    // The scenarios above cover a dozen effects inside the whole loop. The rework also touches every effect file
    // (zones instead of device kinds, program limits instead of protocol constants), so every effect is rendered
    // on its own as well: default parameters, a fixed random seed, the reference machine's three zones, its pictures at
    // fixed times (rendered at 60 frames a second up to them: RenderEffect) - and its in-device program, its pass length
    // and its reactive colors. Effects that read the clock, the battery, the sound, the screen or the sensors change from
    // run to run and are left out; an effect whose two runs differ within one recording is written down as "unstable" and
    // not compared.
    static readonly string[] SystemDependent =
    {
        "lockKeys", "audioBars", "audioPulse", "battery", "clock", "daylight", "levelMeter", "screenMirror",
        "temperature", "fanSpeed", "gpuLoad", "netActivity", "diskActivity", "laptopReading", "sysload", "microphone"
    };
    static readonly double[] EffectTimes = { 0, 0.05, 0.3, 1.0, 2.2, 4.9, 9.7 };

    /// <summary>
    /// An effect's pictures at the fixed times (EffectTimes), each a short hash. It is rendered at
    /// 60 frames a second from T = 0 up to each of them, as the app renders it, and written down at them: one frame per
    /// time, its step cut to 0.25 s, took the effects that move by their steps (particles, games) 1.3 s in 9.7 s - several
    /// showed the same picture at every time, and what shows after a while showed nowhere.
    /// </summary>
    static string RenderEffect(IEffect fx, string zoneId, LedPoint[] leds)
    {
        const double Step = 1.0 / 60;
        var ctx = new RenderContext();
        ctx.Leds = leds; ctx.Rgb = new byte[leds.Length * 3]; ctx.Zone = ReferenceMachine.Zone(zoneId, leds);
        ctx.State = new EffectState(); ctx.State.Rnd = new Random(7);
        ctx.Params = new EffectParams(EffectParams.WithDefaults(null, fx.Params));
        var sb = new StringBuilder();
        double prev = 0;
        bool first = true;
        for (int i = 0; i < EffectTimes.Length; i++)
        {
            double at = EffectTimes[i];
            while (true)
            {
                // steps of 1/60 s, the last one ending on the sample time itself: the picture written down is the one at
                // exactly that T. A sum of steps a hair below it ended the walk there, and
                // effects that are a function of T alone (Rainbow wave, Breathing) changed a color by a step at 2.2 s
                double t = first ? 0 : (prev + Step >= at - 1e-9 ? at : prev + Step);
                Array.Clear(ctx.Rgb, 0, ctx.Rgb.Length);
                ctx.T = t; ctx.Dt = first ? 0 : t - prev; ctx.Show = 1.0;
                fx.Render(ctx);
                first = false; prev = t;
                if (t == at) break;
            }
            if (i > 0) sb.Append(',');
            sb.Append(TraceLink.Fnv(ctx.Rgb, 0, ctx.Rgb.Length).Substring(0, 12));
        }
        return sb.ToString();
    }

    static string ProgramText(DeviceProgram p)
    {
        if (p == null) return "none";
        byte[] pk = SsProtocol.BuildProgramPacket(p);
        return TraceLink.Fnv(pk, 0, pk.Length).Substring(0, 12);
    }

    static List<string> EffectsTrace()
    {
        var lines = new List<string>();
        // the zones by id: their ids are the very words the trace always wrote (it wrote the old
        // enum's names in lower case), so the trace stays the same line for line
        foreach (string zoneId in ReferenceMachine.Ids)
        {
            LedPoint[] leds = ReferenceMachine.Zone(zoneId).CopyLeds();
            var ids = new List<string>();
            foreach (IEffect e in EffectRegistry.For(ReferenceMachine.Zone(zoneId).Type)) ids.Add(e.Id);
            ids.Sort(StringComparer.Ordinal);
            lines.Add("ZONE " + zoneId + " leds=" + leds.Length + " effects=" + ids.Count + " " + string.Join(" ", ids.ToArray()));
            foreach (string id in ids)
            {
                IEffect fx = EffectRegistry.Get(id);
                string head = "FX " + id + " " + zoneId;
                if (Array.IndexOf(SystemDependent, id) >= 0) { lines.Add(head + " skipped (reads the system)"); continue; }
                string a, b;
                try { a = RenderEffect(fx, zoneId, leds); b = RenderEffect(fx, zoneId, leds); }
                catch (Exception ex) { lines.Add(head + " render-error " + ex.GetType().Name); continue; }
                if (a != b) { lines.Add(head + " unstable"); continue; }
                var sb = new StringBuilder(head);
                sb.Append(" caps=").Append((int)fx.Caps).Append(" frames=").Append(a);
                var p = new EffectParams(EffectParams.WithDefaults(null, fx.Params));
                var hw = fx as IHardwareEffect;
                if (hw != null) { try { sb.Append(" compile=").Append(ProgramText(hw.Compile(p, leds, ReferenceMachine.Zone(zoneId, leds), ProgramLimits.Model))); } catch (Exception ex) { sb.Append(" compile-error=").Append(ex.GetType().Name); } }
                var ap = fx as IHardwareApproximation;
                if (ap != null) { try { sb.Append(" approx=").Append(ProgramText(ap.Approximate(p, leds, ReferenceMachine.Zone(zoneId, leds), ProgramLimits.Model))); } catch (Exception ex) { sb.Append(" approx-error=").Append(ex.GetType().Name); } }
                var cy = fx as ICycleLength;
                if (cy != null) { try { sb.Append(" cycle=").Append(cy.CycleSeconds(p, ReferenceMachine.Zone(zoneId, leds)).ToString("R", CultureInfo.InvariantCulture)); } catch (Exception ex) { sb.Append(" cycle-error=").Append(ex.GetType().Name); } }
                var re = fx as IReactiveEffect;
                if (re != null)
                {
                    int[] rc = re.ReactiveColor(p);
                    sb.Append(" react=").Append(rc != null ? string.Join(".", Array.ConvertAll(rc, delegate(int v) { return v.ToString(CultureInfo.InvariantCulture); })) : "none").Append('/').Append(re.ReactiveMs(p));
                    var rk = fx as IReactivePerKey;
                    if (rk != null) { var buf = new byte[leds.Length * 3]; rk.ReactiveColors(p, leds, buf); sb.Append(" perkey=").Append(TraceLink.Fnv(buf, 0, buf.Length).Substring(0, 12)); }
                }
                lines.Add(sb.ToString());
            }
        }
        return lines;
    }

    static List<string> RunScenario(Scenario sc, bool dump, double from, double to)
    {
        if (sc.Name == EffectsScenario) return EffectsTrace();
        if (sc.Name == CompileScenario) return CompileTrace();
        var settings = new AppSettings();
        settings.Fps = 60; settings.PreviewFps = 20; settings.TransitionMs = 400;
        var run = new Run();
        var link = new TraceLink();
        link.Clock = delegate { return run.T; };
        link.DumpFrames = dump; link.DumpFrom = from; link.DumpTo = to;
        var loop = new RenderLoop(ReferenceMachine.Zones(link), settings, EffectRegistry.Get);
        loop.TestClock = delegate { return run.T; };
        loop.TestUtcNow = delegate { return TraceLink.ToUtc(run.T); };
        loop.SetPreviewEnabled(false);
        loop.ModeChanged += delegate(string k, string mode) { link.Lines.Add(run.T.ToString("0.0000", CultureInfo.InvariantCulture) + " MODE " + k + " " + mode); };   // the zone id: "keyboard", "bar", "logo"
        run.Loop = loop; run.Link = link;
        sc.Setup(run);
        run.Go(sc.Length);
        link.Lines.Add("END frames KLC=" + link.Frames + " ALC=" + link.AlcFrames + " writes=" + link.Writes + " error=" + (loop.LastError ?? ""));
        loop.Dispose();   // the pacer's waitable timer of every scenario's loop; the loop never ran, so nothing is written
        return link.Lines;
    }

    /// <summary>
    /// The link notes the program slots a write fills when the write commits, as the hub does
    /// (SteelSeriesHub.NoteCommitted): a state with a program in slot 3, handed at 0 s, goes out as a write whose packets
    /// take 20 ms each before its commit - asked halfway there the highest slot written is still 0, just after the commit
    /// it is 3. The link noted them when the write began, and an exit state built in between (SteelSeriesDevice reads
    /// HighestSlotWritten) would have darkened slots the device did not have yet - a trace the real hub could not give.
    /// null when it holds, else what the link said.
    /// </summary>
    static string SlotsAtCommit()
    {
        double now = 0;
        var link = new TraceLink();
        link.Clock = delegate { return now; };
        var s = new HardwareState();
        var p = new DeviceProgram();
        p.Slot = 3;
        p.StartR = 255;
        p.Steps.Add(new ProgramStep(255, 0, 0, 13 * DeviceProgram.TickUnits));
        p.Wave = new WaveSettings();
        s.Programs.Add(p);
        s.Records.Add(ColorRecord.Program(0x04, 3));
        link.SetHardwareState(PhysicalDevice.Klc, s, true);
        // the write's commit, as the link wrote it down ("... WRITE KLC packets=2 commit=0.0400 image=...")
        double commit = -1;
        foreach (string line in link.Lines)
        {
            int at = line.IndexOf(" commit=", StringComparison.Ordinal);
            if (line.Contains(" WRITE KLC ") && at > 0) commit = double.Parse(line.Substring(at + 8).Split(' ')[0], CultureInfo.InvariantCulture);
        }
        if (commit <= 0) return "the trace link wrote the state at no commit (" + string.Join(" | ", link.Lines.ToArray()) + ")";
        now = commit / 2; int during = link.HighestSlotWritten(PhysicalDevice.Klc);
        now = commit + 0.001; int after = link.HighestSlotWritten(PhysicalDevice.Klc);
        return during == 0 && after == 3 ? null : "the trace link's highest slot written: " + during + " halfway to the write's commit at " + commit.ToString("0.000", CultureInfo.InvariantCulture)
            + " s (0 wanted), " + after + " just after it (3 wanted)";
    }

    static int Main(string[] args)
    {
        ReferenceMachine.MakeCurrent();   // the machine the scenarios run on, as the app has its zones after recognition
        if (args.Length < 1) { Console.WriteLine("usage: golden-trace record <dir> | compare <dir> | dump <scenario> <from> <to>"); return 2; }
        // a link that no longer stands in for the hub records and compares nothing: exit code 2, it cannot run
        string link = SlotsAtCommit();
        if (link != null) { Console.WriteLine(link); return 2; }
        string cmd = args[0].ToLowerInvariant();
        List<Scenario> all = Scenarios();
        if (cmd == "dump")
        {
            if (args.Length < 4) { Console.WriteLine("usage: golden-trace dump <scenario> <from> <to>"); return 2; }   // (an IndexOutOfRangeException before)
            Scenario sc = all.Find(delegate(Scenario x) { return x.Name == args[1]; });
            if (sc == null) { Console.WriteLine("no scenario " + args[1]); return 2; }
            double from = double.Parse(args[2], CultureInfo.InvariantCulture), to = double.Parse(args[3], CultureInfo.InvariantCulture);
            foreach (string line in RunScenario(sc, true, from, to))
            {
                double t;
                string head = line.Split(' ')[0];
                if (!double.TryParse(head, NumberStyles.Float, CultureInfo.InvariantCulture, out t) || (t >= from - 1e-9 && t <= to + 1e-9)) Console.WriteLine(line);
            }
            return 0;
        }
        if (args.Length < 2) { Console.WriteLine("a folder is needed"); return 2; }
        string dir = args[1];
        if (cmd == "record")
        {
            Directory.CreateDirectory(dir);
            foreach (Scenario sc in all)
            {
                List<string> lines = RunScenario(sc, false, 0, 0);
                File.WriteAllText(Path.Combine(dir, sc.Name + ".trace"), string.Join("\n", lines.ToArray()) + "\n", new UTF8Encoding(false));
                Console.WriteLine("recorded  " + sc.Name + "  (" + lines.Count + " lines; " + lines[lines.Count - 1] + ")");
            }
            return 0;
        }
        if (cmd == "compare")
        {
            int failed = 0;
            foreach (Scenario sc in all)
            {
                string file = Path.Combine(dir, sc.Name + ".trace");
                if (!File.Exists(file)) { Console.WriteLine("MISSING   " + sc.Name); failed++; continue; }
                string[] gold = File.ReadAllText(file).Replace("\r\n", "\n").TrimEnd('\n').Split('\n');
                List<string> now = RunScenario(sc, false, 0, 0);
                int n = Math.Min(gold.Length, now.Count), diff = -1;
                for (int i = 0; i < n; i++) if (gold[i] != now[i]) { diff = i; break; }
                if (diff < 0 && gold.Length != now.Count) diff = n;
                if (diff < 0) { Console.WriteLine("ok        " + sc.Name + "  (" + now.Count + " lines)"); continue; }
                failed++;
                Console.WriteLine("DIFFERENT " + sc.Name + "  first difference at line " + (diff + 1));
                for (int i = Math.Max(0, diff - 2); i < Math.Min(Math.Max(gold.Length, now.Count), diff + 3); i++)
                {
                    Console.WriteLine("   gold " + (i < gold.Length ? Cut(gold[i]) : "(end)"));
                    Console.WriteLine("   now  " + (i < now.Count ? Cut(now[i]) : "(end)"));
                }
            }
            Console.WriteLine(failed == 0 ? "TRACES OK (" + all.Count + " scenarios)" : "TRACES DIFFERENT (" + failed + " of " + all.Count + ")");
            return failed == 0 ? 0 : 1;
        }
        Console.WriteLine("unknown command " + cmd);
        return 2;
    }

    static string Cut(string s) { return s.Length > 240 ? s.Substring(0, 240) + " …" : s; }
}
