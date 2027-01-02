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

// Headless self-test of the effects and what is built from them. Compiled against bin\rgb-manager-for-msi-laptops_windows.exe (see
// tools\effect-selftest.ps1); it touches no hardware - the effects render into the engine's own buffers - and
// holds the machine's readings still for the whole run (HoldReadings: the CPU and memory
// loads, the battery, the Clock effect's time of day, and SelfTestShared.HeldReadings - the volume, the screen's brightness,
// the GPU, network and disk meters, the sound's and the microphone's mute, the touchpad, the discrete GPU, the screen
// and the sound playing): no sound, screen, WMI or performance counter of the machine is read. What stays the
// machine's: the lock keys' states (Windows' GetKeyState), which the lock-key effect shows;
// Daylight's hour, the wall clock's (DateTime.Now) in every run of it that leaves its preview hour
// at the default, -1 (no hook holds it: HoldReadings holds the Clock effect's time alone); and the kernel calls of
// Windows' CPU, memory and battery sampler (SystemStats), which runs while a gauge asks for a held meter and whose
// numbers no effect reads here. In the order Main runs them:
// - every registered effect renders 400 frames on each zone of the reference machine (keyboard, bar and logo:
//   tools\reference-machine.cs) with its defaults and with every kind of setting at its edges (the texts, the
//   per-LED maps, the frames and the steps a profile file may carry, broken ones too - WildShapes), and compiles its
//   in-device program for the whole program model and for a device with 4 steps and no wave: any exception, any program
//   the controller would reject, any effect that never lights up fails;
// - the reference keyboard's key-scan map and key groups, and the app's profile (DefaultProfile) and the
//   sample profiles (SampleProfiles) on each zone;
// - TriggerTests: the trigger engine;
// - StageTests: a staged effect lets what it started finish (no fade cut off at the end of its stage);
// - EdgeTurnTests: the moving effects reach the end LEDs of a strip,
//   turn on their centres and stay near them as long as their turns are meant to (Juggle's and Scanner's soft turn about
//   an inner LED's time, a sharp turn half of it); their walls are the LEDs the layer's mask covers; the Bouncing ball
//   stays within its walls when a frame moves it farther than the zone;
// - OtherShapes: every effect on the other zone shapes a package may give (a matrix with holes, a long strip, a strip of
//   two, a point, the generic keyboard);
// - PassLoops, PasslessLoops: a trigger's pass is the effect's loop, and an effect that loops exactly has one;
// - ReactiveRange, UnitsFloor, OwnClamps: a key reaction's time is the device's range, no floor before a tick,
//   no bound of an effect's own on a setting beside the setting's range;
// - ReachRule, ProgramHues, ProgramFollowsStream: the in-device programs reach their colors, turn them
//   the way the stream does and follow the stream's loop, brightness, colors and single-light swing (and
//   a pass effect's flashes there); ListLoopsKeepPace: a program of a color list's
//   gradient keeps its round at every speed, playing fewer colors where it must;
// - WildValues: numbers far outside their range, as a damaged profile may carry them, and counts between two whole
//   numbers (a half rounds away from zero, as the settings panel shows it);
// - ZoneTunedTests, RowTests, ZoneWordsTests: numbers and words that come from the zone, not the reference machine;
// - SingleLightTests, EffectBugTests: every effect moves on a single light (a crowd's brightness swings);
// the classes of the bugs;
// - FrameRateTests: every effect and the compositor at 20 and at 60 frames a second, and no byte allocated in
//   their frames;
// - MeltByTime: the cell pictures and Game of Life melt, step and move by time - their pictures at 20 and
//   at 60 frames a second agree within a level; GameOutcomes, PerFrameEasing (its follow-ups): the games come to the
//   same at every frame rate, and Invaders' shot passes over no invader; no effect eases by a frame's time step;
//   TicksAtLateness: the games move evenly as the app's frames come, a hair late;
// - DeadCodeTests, InsideOnlyTests, NamedLimitTests, CancellingTermTests and GaugeFieldTests,
// TextTruthTests and PanelRowTests, PackWordTests, ZoneTextTests and
//   LegacyWordTests: the effects' own code and words - no dead code, no member public for nothing, limits
//   by name, no guarded value that cancels, the gauges' own fields, texts true of the code, the panel's rows and
//   headings, the language pack's words, what the texts say of the zone and no "legacy";
// - GaugesAlikeTests, CountdownTests, ShortcutGuideTests, ArrowWindTests: every gauge offers what the others do,
//   a countdown's own pass, what lights for a combination of held keys, an arrow's wind along its arrow;
// - LostReleaseTests: a held key whose release nobody told is let go once it is seen up;
// - SettingTests: every setting the panel shows changes the picture, one it hides changes nothing;
// - CommentWordTests: the effects' comments name no stage of the deleted plan, no page the app lost, no old
//   name, no claim that is false, and call the zone a zone;
// - StepClockTests: every step clock of the cell effects and the games follows the effect's pace;
// - TrademarkNames: the effect names that were other makers' trademarks stay changed;
// - GuideEffectNames: the guides spell an effect's name as the app does;
// - SceneShapeTests: a strip's crowd of sparks, drops or planets never adds up to
//   white, its sparks, drops and bubbles come into its sight without a jump, the scenes' sizes along it are the
//   reference keyboard's, and Newton's
//   cradle shows its swinging balls within every zone shape; PlacedStripTests: every effect that draws along
//   a strip runs along an upright strip and a ring in the order of its LEDs; CanvasRowTests: a keyboard's canvas has a row per
//   key row, whatever its height; EnumFallbackTests: a list setting's value off its list plays as its default;
//   FieldShapeTests: Waving flag shows its bands on a strip and a single light, Synthwave's pass there;
//   GameShapeTests: Muncher's way steps back to its start without crossing the board, the Clock
//   shows the time on small matrices, Heart monitor's trace on a screen of one or two columns;
//   HighwayShapeTests: Night highway shows both directions on a strip and a single light; RateUnitTests:
// a count a second or a minute shows its unit; EventAllocationTests: no byte allocated at a
//   key press or a new board;
// - LetterTests: letters with a mark as their base letter, in Scrolling text and Morse code, and
//   Scrolling text's help lists the characters its font draws;
// - AuditEffectTests (findings on the effect core, the key effects and the in-device and system
//   effects): each class it found, with a check that fails if it comes back;
// - KeyAreaTests: a line lights a key by the area the key takes;
// - LongTimeTests: every effect from layer times of days - it ends its frames and keeps moving.
// Exit code 0 = every check passed, 1 = one failed (each failure is a FAIL line - a section that let an exception out,
// or ran past its time limit, too: Section).
using System;
using System.Collections.Generic;
using System.Globalization;
using RgbManagerForMsiLaptops.Core;
using RgbManagerForMsiLaptops.Engine;
using RgbManagerForMsiLaptops.Packages.SteelSeries;

static class EffectSelfTest
{
    static int _fail;

    /// <summary>args: the other self-tests' assemblies, for the checks of the effects' own code (tools\effect-selftest.ps1 compiles them).</summary>
    static int Main(string[] args)
    {
        _otherTests = args ?? new string[0];
        ReferenceMachine.MakeCurrent();   // the machine the checks run on, as the app has its zones after recognition
        HoldReadings(true);   // the machine's readings held still for the whole run, from its first section on
        IList<IEffect> all = EffectRegistry.All;
        Console.WriteLine("Effects registered: " + all.Count);

        Section("every effect at its settings' edges", delegate
        {
            foreach (IEffect fx in all)
            {
                foreach (string zoneId in ReferenceMachine.Ids)   // its zones by id
                {
                    LedPoint[] leds = LedsOf(zoneId);
                    Dictionary<string, object> def = EffectParams.Defaults(fx.Params);
                    Run(fx, zoneId, leds, def, "defaults");
                    foreach (ParamSpec spec in fx.Params)
                    {
                        // every kind of setting at its edges, not only the numbers: each choice of a
                        // list, both states of a switch, color lists that are empty / one color / longer than any
                        // device program, a black color and one that is not a color at all - rendered AND compiled
                        // (an in-device program with no transition in it must never be built, whatever the settings)
                        switch (spec.Type)
                        {
                            case ParamType.Number:
                                Run(fx, zoneId, leds, With(def, spec.Key, spec.Min), "min " + spec.Key);
                                Run(fx, zoneId, leds, With(def, spec.Key, spec.Max), "max " + spec.Key);
                                break;
                            case ParamType.Angle:
                                Run(fx, zoneId, leds, With(def, spec.Key, 0.0), "angle 0 " + spec.Key);
                                Run(fx, zoneId, leds, With(def, spec.Key, 359.0), "angle 359 " + spec.Key);
                                break;
                            case ParamType.Bool:
                                Run(fx, zoneId, leds, With(def, spec.Key, !(spec.Default is bool && (bool)spec.Default)), "flipped " + spec.Key);
                                break;
                            case ParamType.Enum:
                                if (spec.Options != null) foreach (string o in spec.Options) if (!Equals(o, spec.Default)) Run(fx, zoneId, leds, With(def, spec.Key, o), spec.Key + " = " + o);
                                break;
                            case ParamType.ColorList:
                                Run(fx, zoneId, leds, With(def, spec.Key, new string[0]), "no colors " + spec.Key, true);
                                Run(fx, zoneId, leds, With(def, spec.Key, new string[] { "#00ff00" }), "one color " + spec.Key);
                                Run(fx, zoneId, leds, With(def, spec.Key, ManyColors), "24 colors " + spec.Key);
                                break;
                            case ParamType.Color:
                                Run(fx, zoneId, leds, With(def, spec.Key, "#000000"), "black " + spec.Key, true);
                                Run(fx, zoneId, leds, With(def, spec.Key, "not a color"), "garbage " + spec.Key);
                                break;
                            // the settings a profile file or an import hands over as they are - a text,
                            // a per-LED map, an animation's frames, a program's steps -, broken ones too (WildShapes); they
                            // may leave the LEDs dark
                            case ParamType.Text:
                            case ParamType.KeyMap:
                            case ParamType.Frames:
                            case ParamType.Steps:
                            case ParamType.Shortcuts:
                                foreach (KeyValuePair<string, object> w in WildShapes(spec.Type))
                                    Run(fx, zoneId, leds, With(def, spec.Key, w.Value), w.Key + " " + spec.Key, true);
                                break;
                        }
                    }
                }
            }
        });

        Section("the key-scan map", delegate
        {
            // The key-press path, on the reference keyboard: every scan code must map to one of its LEDs (or -1), never
            // throw, and every key group (KeyboardLayout.GroupNames: WASD, arrows, letters ...) must resolve to its LEDs.
            try
            {
                LedPoint[] kb = ReferenceMachine.Zone(ZoneIds.Keyboard).CopyLeds();
                int mapped = 0;
                for (int e0 = 0; e0 < 2; e0++)
                    for (int sc = 0; sc < 0x80; sc++)
                    {
                        int li = ReferenceMachine.Keyboard.Layout.LedIndexFromScan(sc, e0 == 1);
                        if (li < -1 || li >= kb.Length) Fail("scan " + sc + (e0 == 1 ? " E0" : ""), "LED index out of range: " + li);
                        if (li >= 0) mapped++;
                    }
                if (mapped < 80) Fail("scan map", "only " + mapped + " scan codes map to a LED");
                foreach (string g in KeyboardLayout.GroupNames)
                {
                    List<int> ids = ReferenceMachine.Keyboard.Layout.KeyGroup(g);
                    if (ids == null || ids.Count == 0) { Fail("key group " + g, "empty"); continue; }
                    foreach (int id in ids) if (ReferenceMachine.Keyboard.Layout.LedIndexOfCode(id) < 0) Fail("key group " + g, "key id " + id + " is not in the keyboard layout");
                }
                Console.WriteLine("Scan codes mapped: " + mapped + ", key groups: " + KeyboardLayout.GroupNames.Length);
            }
            catch (Exception ex) { Fail("scan map", ex.GetType().Name + ": " + ex.Message); }
        });

        Section("the profiles", delegate
        {
            List<Profile> profiles = SelfTestShared.SampleProfiles.All();
            profiles.Add(DefaultProfile.Build());
            Console.WriteLine("Profiles: " + profiles.Count);
            foreach (Profile p in profiles)
                foreach (string zoneId in ZoneIds.Standard)
                    CheckDesign(p.Name + " / " + zoneId, p.ZoneDesign(zoneId), zoneId);   // " / keyboard", " / bar", " / logo"
        });

        Section("TriggerTests", TriggerTests);
        Section("StageTests", StageTests);
        Section("EdgeTurnTests", EdgeTurnTests);
        Section("OtherShapes", OtherShapes);
        Section("PassLoops", PassLoops);
        Section("PasslessLoops", PasslessLoops);
        Section("ReactiveRange", ReactiveRange);
        Section("UnitsFloor", UnitsFloor);
        Section("OwnClamps", OwnClamps);
        Section("ReachRule", ReachRule);
        Section("ProgramHues", ProgramHues);
        Section("ProgramFollowsStream", ProgramFollowsStream);
        Section("ListLoopsKeepPace", ListLoopsKeepPace);
        Section("WildValues", WildValues);
        Section("ZoneTunedTests", ZoneTunedTests);
        Section("RowTests", RowTests);
        Section("ZoneWordsTests", ZoneWordsTests);
        Section("SingleLightTests", SingleLightTests);
        Section("EffectBugTests", EffectBugTests);
        Section("FrameRateTests", FrameRateTests);
        Section("MeltByTime", MeltByTime);
        Section("GameOutcomes", GameOutcomes);
        Section("PerFrameEasing", PerFrameEasing);
        Section("TicksAtLateness", TicksAtLateness);
        Section("DeadCodeTests", DeadCodeTests);
        Section("InsideOnlyTests", InsideOnlyTests);
        Section("NamedLimitTests", NamedLimitTests);
        Section("CancellingTermTests", CancellingTermTests);
        Section("GaugeFieldTests", GaugeFieldTests);
        Section("TextTruthTests", TextTruthTests);
        Section("PanelRowTests", PanelRowTests);
        Section("SettingTests", SettingTests);
        Section("GaugesAlikeTests", GaugesAlikeTests);
        Section("CountdownTests", CountdownTests);
        Section("ShortcutGuideTests", ShortcutGuideTests);
        Section("ArrowWindTests", ArrowWindTests);
        Section("LostReleaseTests", LostReleaseTests);
        Section("PackWordTests", PackWordTests);
        Section("ZoneTextTests", ZoneTextTests);
        Section("LegacyWordTests", LegacyWordTests);
        Section("CommentWordTests", CommentWordTests);
        Section("StepClockTests", StepClockTests);
        Section("TrademarkNames", TrademarkNames);
        Section("GuideEffectNames", GuideEffectNames);
        Section("SceneShapeTests", SceneShapeTests);
        Section("PlacedStripTests", PlacedStripTests);
        Section("CanvasRowTests", CanvasRowTests);
        Section("EnumFallbackTests", EnumFallbackTests);
        Section("FieldShapeTests", FieldShapeTests);
        Section("GameShapeTests", GameShapeTests);
        Section("HighwayShapeTests", HighwayShapeTests);
        Section("RateUnitTests", RateUnitTests);
        Section("EventAllocationTests", EventAllocationTests);
        Section("LetterTests", LetterTests);
        Section("AuditEffectTests", AuditEffectTests);
        Section("KeyAreaTests", KeyAreaTests);
        Section("LongTimeTests", LongTimeTests);   // last: an effect that hangs leaves its thread turning until the run ends

        ReleaseReadings();
        Console.WriteLine(_fail == 0 ? "SELFTEST OK" : "SELFTEST FAILED (" + _fail + ")");
        return _fail == 0 ? 0 : 1;
    }

    /// <summary>
    /// One section of Main: an exception it lets out - an effect or a setting renamed
    /// (EffectRegistry.Get null), a reflected field's name, a folder that is not there - is a FAIL line of its own and the
    /// next section runs; it ended the whole run until then, without "SELFTEST FAILED" and with the CLR's exit code (a
    /// copy run outside the repository stopped in OwnClamps, and 27 sections never ran). The section runs under the
    /// watchdog's time limit (SelfTestShared.Watchdog): one that hangs ends the run with a FAIL line and exit code 1.
    /// And what the sections share is held against what the section left: the readings the
    /// run holds (HeldState), the machine's zones and the signal bus's drivers that differ from before it are put back -
    /// also when it threw - and are a FAIL line of their own (a section that let an exception out between a change and
    /// its undoing left the change to every section after it).
    /// </summary>
    static void Section(string name, Action part)
    {
        SelfTestShared.Watchdog.Enter(name);
        string held = HeldState();
        int seed = EffectState.TestSeed;
        List<ZoneInfo> zones = ZoneInfo.CurrentAll();
        ISignalDriver[] bus = SignalBus.Drivers;
        try { part(); }
        catch (Exception ex) { Exception e = ex.InnerException ?? ex; Fail(name, "the section stopped: " + e.GetType().Name + ": " + e.Message); }
        finally
        {
            SelfTestShared.Watchdog.Leave();
            var left = new List<string>();
            string now = HeldState();
            if (now != held) { left.Add("the readings the run holds otherwise (" + now + ")"); HoldReadings(true); }
            if (EffectState.TestSeed != seed) { left.Add("the random effects' fixed seed"); EffectState.TestSeed = seed; }
            if (!SameZones(ZoneInfo.CurrentAll(), zones)) { left.Add("other zones as the machine's"); ZoneInfo.SetCurrent(zones); }
            foreach (ISignalDriver d in SignalBus.Drivers) if (Array.IndexOf(bus, d) < 0) { left.Add("a signal driver on the bus"); SignalBus.Unregister(d); }
            if (left.Count > 0) Fail(name, "the section leaves what the sections share as it found it - it left " + string.Join(", ", left.ToArray()) + " (put back for the sections after it)");
        }
    }

    /// <summary>The readings the run holds (HoldReadings), as a text: the engine's samplers' (SelfTestShared.HeldReadings.State), the gauges' and the clock's own.</summary>
    static string HeldState()
    {
        return SelfTestShared.HeldReadings.State() + ", cpu " + SystemLoadEffect.TestCpu.ToString("R", Invariant) + ", memory " + SystemLoadEffect.TestMemory.ToString("R", Invariant)
               + ", battery " + BatteryGaugeEffect.TestPercent + (BatteryGaugeEffect.TestCharging == true ? " charging" : BatteryGaugeEffect.TestCharging == false ? " not charging" : " the machine's")
               + ", clock " + (ClockEffect.TestNow.HasValue ? ClockEffect.TestNow.Value.ToString("o", Invariant) : "the machine's");
    }

    /// <summary>The same zones, the same objects in the same order (null for null).</summary>
    static bool SameZones(List<ZoneInfo> a, List<ZoneInfo> b)
    {
        if (a == null || b == null) return a == null && b == null;
        if (a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++) if (!ReferenceEquals(a[i], b[i])) return false;
        return true;
    }

    // ------------------------------------------------------------------ triggers

    static void Expect(bool ok, string what) { if (!ok) Fail("trigger", what); }

    static Layer Static(string hex) { var l = new Layer(); l.EffectId = "static"; l.Params["color"] = hex; return l; }

    static Layer Trig(string run, double runValue, params TriggerCondition[] conds)
    {
        Layer t = Layer.NewTrigger(null);
        foreach (TriggerCondition c in conds) t.Conditions.Add(c);
        t.Run = run; t.RunValue = runValue;
        return t;
    }

    static TriggerCondition C(string kind) { return new TriggerCondition(kind, "", TriggerKinds.DefaultValue(kind)); }
    static TriggerCondition C(string kind, double v) { return new TriggerCondition(kind, "", v); }
    static TriggerCondition C(string kind, string text) { return new TriggerCondition(kind, text, 0); }

    /// <summary>The trigger engine, headless and deterministic.</summary>
    static void TriggerTests()
    {
        int before = _fail;

        // the engine: states, events, run policies, nesting
        var eng = new TriggerEngine(EffectRegistry.Get);
        var prof = new Profile();
        Layer battery = Trig(TriggerRun.While, 1, C(TriggerKinds.OnBattery)); battery.Children.Add(Static("#ff0000"));
        Layer startup = Trig(TriggerRun.Seconds, 3, C(TriggerKinds.Startup)); startup.Children.Add(Static("#00ff00"));
        Layer mixed = Trig(TriggerRun.Once, 1, C(TriggerKinds.Unplugged), C(TriggerKinds.BatteryBelow, 20)); mixed.Children.Add(Static("#ffff00"));
        Layer parent = Trig(TriggerRun.While, 1, C(TriggerKinds.ProgramRunning, "cs2.exe"));
        Layer child = Trig(TriggerRun.While, 1, C(TriggerKinds.WifiOn)); child.Children.Add(Static("#0000ff")); parent.Children.Add(child);
        Layer times = Trig(TriggerRun.Times, 2, C(TriggerKinds.Locked));
        var strobe = new Layer(); strobe.EffectId = "strobe"; strobe.Params["rate"] = 4.0; times.Children.Add(strobe);   // one flash = 0.25 s
        Layer spent = Trig(TriggerRun.Seconds, 1, C(TriggerKinds.PluggedIn)); spent.Children.Add(Static("#ff00ff"));
        DeviceDesign profKb = prof.ZoneDesign(ZoneIds.Keyboard), profBar = prof.ZoneDesign(ZoneIds.Bar);
        profKb.Layers.Add(battery); profKb.Layers.Add(startup); profKb.Layers.Add(mixed);
        profBar.Layers.Add(parent); profBar.Layers.Add(times); prof.ZoneDesign(ZoneIds.Logo).Layers.Add(spent);
        AppStore.NormalizeProfile(prof);

        var snap = new TriggerSnapshot();
        snap.OnAc = true; snap.BatteryPercent = 80; snap.Running = new HashSet<string>(); snap.WifiUp = false;
        double now = 100;
        bool changed = eng.Evaluate(prof, snap, now);
        HashSet<string> act = eng.Active;
        Expect(changed && act.Count == 1 && act.Contains(spent.Id), "plugged in at the start: only the plugged-in trigger fires (" + act.Count + " active)");
        Expect(eng.NextDue > now && eng.NextDue <= now + 1.001, "a 1 s run reports when it ends (" + (eng.NextDue - now).ToString("0.00", CultureInfo.InvariantCulture) + " s)");

        // the 1 s run ends by itself and does not fire again while plugged in stays true (spent)
        now += 1.2; snap = new TriggerSnapshot(); snap.OnAc = true; snap.BatteryPercent = 80; snap.Running = new HashSet<string>();
        changed = eng.Evaluate(prof, snap, now);
        Expect(changed && eng.Active.Count == 0, "the run ended after its second (" + eng.Active.Count + " active)");
        now += 1; changed = eng.Evaluate(prof, snap, now);
        Expect(!changed && eng.Active.Count == 0, "a finished state trigger stays quiet while its state holds");

        // a profile switch (AppContext.ApplyProfile) resets the engine: the finished trigger fires afresh, and "changed"
        // then refers to the emptied set - the app compares the result with what the loop was driving with, not with it
        eng.Reset();
        Expect(eng.Active.Count == 0 && eng.NextDue < 0, "Reset empties the active set");
        now += 1; changed = eng.Evaluate(prof, snap, now);
        Expect(changed && eng.Active.Count == 1 && eng.Active.Contains(spent.Id), "after Reset the finished state trigger fires afresh (a new profile starts from nothing)");
        now += 1.2; changed = eng.Evaluate(prof, snap, now);
        Expect(changed && eng.Active.Count == 0, "...and ends after its second again");

        // on battery: the state trigger fires; the charger event fires the mixed trigger only with the battery below 20 %
        now += 1; snap = new TriggerSnapshot(); snap.OnAc = false; snap.BatteryPercent = 50; snap.Running = new HashSet<string>(); snap.Events.Add(TriggerKinds.Unplugged);
        eng.Evaluate(prof, snap, now); act = eng.Active;
        Expect(act.Contains(battery.Id) && !act.Contains(mixed.Id), "unplugged at 50 %: the on-battery trigger fires, the low-battery one does not");
        now += 1; snap = new TriggerSnapshot(); snap.OnAc = false; snap.BatteryPercent = 15; snap.Running = new HashSet<string>();
        eng.Evaluate(prof, snap, now); act = eng.Active;
        Expect(act.Contains(battery.Id) && !act.Contains(mixed.Id), "the charge dropping below 20 % without the event does not fire an event trigger");
        now += 1; snap = new TriggerSnapshot(); snap.OnAc = false; snap.BatteryPercent = 15; snap.Running = new HashSet<string>(); snap.Events.Add(TriggerKinds.Unplugged);
        eng.Evaluate(prof, snap, now); act = eng.Active;
        Expect(act.Contains(mixed.Id), "unplugged at 15 %: the event + state trigger fires");
        // the pass of an effect without one: TriggerEngine.EndlessPassSeconds, 30 s (it was 5 s)
        Expect(Math.Abs(eng.NextDue - (now + TriggerEngine.EndlessPassSeconds)) < 0.001 && TriggerEngine.EndlessPassSeconds == 30,
               "\"once\" of a static layer runs one default pass of 30 s (" + (eng.NextDue - now).ToString("0.0", CultureInfo.InvariantCulture) + " s)");
        // back on mains: every battery trigger drops out at once, whatever its run says
        now += 1; snap = new TriggerSnapshot(); snap.OnAc = true; snap.BatteryPercent = 15; snap.Running = new HashSet<string>();
        eng.Evaluate(prof, snap, now); act = eng.Active;
        Expect(!act.Contains(battery.Id), "plugged in again: the on-battery trigger ends (its state let go)");
        Expect(act.Contains(mixed.Id), "plugged in again: the unplugged-EVENT trigger finishes its pass (battery below 20 % still holds; \"On battery\" as a state would stop it)");
        Expect(act.Contains(spent.Id), "plugged in again: the plugged-in trigger fires afresh (its state went false and true again)");

        // the start-up event with the clock held until the controllers are there
        now += 2; snap = new TriggerSnapshot(); snap.OnAc = true; snap.BatteryPercent = 15; snap.Running = new HashSet<string>(); snap.StartupPending = true; snap.Events.Add(TriggerKinds.Startup);
        eng.Evaluate(prof, snap, now);
        Expect(eng.Active.Contains(startup.Id), "the start-up trigger fires on the start-up event");
        now += 30; snap = new TriggerSnapshot(); snap.OnAc = true; snap.BatteryPercent = 15; snap.Running = new HashSet<string>(); snap.StartupPending = true;
        eng.Evaluate(prof, snap, now);
        Expect(eng.Active.Contains(startup.Id), "while the controllers are awaited the start-up trigger does not end");
        List<string> restarted = eng.RestartEvent(prof, TriggerKinds.Startup, now);
        Expect(restarted.Count == 1 && restarted[0] == startup.Id, "arming the start-up restarts its trigger");
        snap = new TriggerSnapshot(); snap.OnAc = true; snap.BatteryPercent = 15; snap.Running = new HashSet<string>();
        now += 2.9; eng.Evaluate(prof, snap, now);
        Expect(eng.Active.Contains(startup.Id), "2.9 s after arming the 3 s start-up trigger still plays");
        now += 0.2; eng.Evaluate(prof, snap, now);
        Expect(!eng.Active.Contains(startup.Id), "3.1 s after arming it has ended");

        // nesting: the child fires only while its parent is active
        now += 1; snap = new TriggerSnapshot(); snap.OnAc = true; snap.BatteryPercent = 15; snap.WifiUp = true; snap.Running = new HashSet<string>();
        eng.Evaluate(prof, snap, now);
        Expect(!eng.Active.Contains(child.Id), "Wi-Fi on but the game not running: the nested trigger stays off");
        now += 1; snap.Running.Add("cs2"); snap.Events.Add(TriggerKinds.ProgramStarted); snap.Events.Add(TriggerKinds.ProgramStarted + ":cs2");
        eng.Evaluate(prof, snap, now); act = eng.Active;
        Expect(act.Contains(parent.Id) && act.Contains(child.Id), "the game runs (bare name, no .exe) and Wi-Fi is on: parent and child are active");
        now += 1; snap.WifiUp = false; eng.Evaluate(prof, snap, now); act = eng.Active;
        Expect(act.Contains(parent.Id) && !act.Contains(child.Id), "Wi-Fi off: the child ends, the parent stays");
        now += 1; snap.WifiUp = true; snap.Running.Clear(); eng.Evaluate(prof, snap, now); act = eng.Active;
        Expect(!act.Contains(parent.Id) && !act.Contains(child.Id), "the game exits: parent and child end together");

        // "2 times": the strobe's one flash (0.25 s) starts again once, then the trigger ends
        now += 1; snap = new TriggerSnapshot(); snap.OnAc = true; snap.BatteryPercent = 15; snap.Locked = true; snap.Running = new HashSet<string>();
        eng.Evaluate(prof, snap, now);
        Expect(eng.Active.Contains(times.Id), "locked: the 2-times trigger fires");
        Expect(Math.Abs(eng.NextDue - (now + 0.25)) < 0.02, "the next pass is due after one flash (" + (eng.NextDue - now).ToString("0.000", CultureInfo.InvariantCulture) + " s)");
        now += 0.3; eng.Evaluate(prof, snap, now);
        Expect(eng.Active.Contains(times.Id) && eng.Restarted.Count == 1 && eng.Restarted[0] == times.Id, "after the first pass the layers restart for the second");
        now += 0.3; eng.Evaluate(prof, snap, now);
        Expect(!eng.Active.Contains(times.Id), "after the second pass the trigger ends");
        now += 1; eng.Evaluate(prof, snap, now);
        Expect(!eng.Active.Contains(times.Id), "…and stays ended while the session is still locked");
        now += 1; snap.Locked = false; eng.Evaluate(prof, snap, now); now += 1; snap.Locked = true; eng.Evaluate(prof, snap, now);
        Expect(eng.Active.Contains(times.Id), "unlocked and locked again: it fires again");

        // 3. the condition catalogue
        var s2 = new TriggerSnapshot();
        s2.Now = new DateTime(2026, 9, 11, 23, 30, 0);
        Expect(TriggerEngine.StateHolds(C(TriggerKinds.TimeBetween, "22:00-07:00"), s2), "23:30 is between 22:00 and 07:00 (past midnight)");
        s2.Now = new DateTime(2026, 9, 11, 12, 0, 0);
        Expect(!TriggerEngine.StateHolds(C(TriggerKinds.TimeBetween, "22:00-07:00"), s2), "12:00 is not between 22:00 and 07:00");
        Expect(!TriggerEngine.StateHolds(C(TriggerKinds.TimeBetween, "nonsense"), s2), "a malformed time range never holds");
        s2.ScreenOff = true; s2.OnAc = false;
        Expect(!TriggerEngine.StateHolds(C(TriggerKinds.ScreenOff, 0), s2), "screen off on battery without \"also on battery\" does not hold");
        Expect(TriggerEngine.StateHolds(C(TriggerKinds.ScreenOff, 1), s2), "screen off on battery with \"also on battery\" holds");
        s2.ForegroundExe = "C:\\Games\\CS2.EXE";
        Expect(TriggerEngine.StateHolds(C(TriggerKinds.ProgramInFront, "cs2.exe"), s2), "program in front matches a full path, any case");
        // names with an I, on a Turkish thread culture: a culture's lower case makes "DISCORD"
        // "dıscord" there, and the user's "Program in front / running / started" would never fire. "CS2.EXE" has no I.
        CultureInfo cultureBefore = System.Threading.Thread.CurrentThread.CurrentCulture;
        System.Threading.Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
        try
        {
            s2.ForegroundExe = "C:\\Games\\DISCORD.EXE";
            Expect(TriggerEngine.StateHolds(C(TriggerKinds.ProgramInFront, "discord.exe"), s2), "program in front matches DISCORD.EXE to discord.exe on a Turkish Windows");
            s2.Running = new HashSet<string> { TriggerKinds.BareProcess("Discord.exe") };
            Expect(TriggerEngine.StateHolds(C(TriggerKinds.ProgramRunning, "DISCORD.EXE"), s2) && TriggerKinds.BareProcess("C:\\Program Files\\DISCORD.EXE") == "discord"
                   && TriggerKinds.BareProcess("STEAMWEBHELPER.EXE") == "steamwebhelper", "a running program's name and a started one's take the invariant lower case on a Turkish Windows (" + TriggerKinds.BareProcess("DISCORD.EXE") + ")");
        }
        finally { System.Threading.Thread.CurrentThread.CurrentCulture = cultureBefore; }
        s2.Running = null; s2.ForegroundExe = "C:\\Games\\CS2.EXE";   // (the snapshot as the checks below had it)
        s2.IdleSeconds = 599;
        Expect(!TriggerEngine.StateHolds(C(TriggerKinds.Idle, 10), s2) && TriggerEngine.StateHolds(C(TriggerKinds.Idle, 9), s2), "idle minutes compare in seconds");
        foreach (string kind in TriggerKinds.All)
        {
            // a kind with a number has no bare name: its words come with the number (the summary's phrase, the
            // editor's row), and TriggerKinds.Name gives its id
            bool named = TriggerKinds.ParamOf(kind) == TriggerParam.Number ? TriggerKinds.Name(kind) == kind : TriggerKinds.Name(kind).Length > 0 && TriggerKinds.Name(kind) != kind;
            Expect(named && TriggerKinds.Description(kind).Length > 0, "kind " + kind + " has a name (a kind with a number: none) and a description");
            Expect(TriggerKinds.IsKnown(kind), "kind " + kind + " is known");
        }
        Expect(TriggerKinds.All.Length == 39, "39 kinds in the catalogue (" + TriggerKinds.All.Length + ")");

        // 4. the compositor: the layers inside an inactive trigger neither render nor count; inside an active one they do
        {
            var d = new DeviceDesign();
            d.Layers.Add(Static("#ff0000"));
            Layer t = Trig(TriggerRun.While, 1, C(TriggerKinds.Locked)); t.Children.Add(Static("#0000ff")); d.Layers.Add(t);
            var comp = new Compositor(ReferenceMachine.Zone(ZoneIds.Keyboard, ReferenceMachine.Zone(ZoneIds.Keyboard).CopyLeds()), EffectRegistry.Get);
            comp.SetDesign(d);
            byte[] rgb = comp.Render(1.0);
            Expect(comp.ActiveLayers.Count == 1 && rgb[0] == 255 && rgb[2] == 0, "inactive trigger: the base layer alone renders (" + comp.ActiveLayers.Count + " active)");
            comp.ActiveGroups = new[] { t.Id };
            comp.SetDesign(d);
            rgb = comp.Render(2.0);
            Expect(comp.ActiveLayers.Count == 1 && rgb[0] == 0 && rgb[2] == 255, "active trigger: its opaque layer covers the base (" + comp.ActiveLayers.Count + " active)");
            comp.RestartGroup(t.Id);
            rgb = comp.Render(3.0);
            Expect(rgb[2] == 255, "restarting the trigger's layers keeps rendering them");
        }

        Console.WriteLine("Trigger tests: " + (_fail == before ? "ok" : (_fail - before) + " failed"));
    }

    static void CheckDesign(string what, DeviceDesign d, string zoneId)
    {
        if (d == null || d.Layers == null || d.Layers.Count == 0) { Fail(what, "no layers"); return; }
        List<Layer> leaves = d.Flatten();   // the effect layers, the ones inside triggers included
        if (leaves.Count == 0) { Fail(what, "no effect layers"); return; }
        foreach (Layer l in leaves)
        {
            IEffect fx = EffectRegistry.Get(l.EffectId);
            if (fx == null) { Fail(what, "unknown effect id '" + l.EffectId + "'"); continue; }
            Run(fx, zoneId, LedsOf(zoneId), l.Params, "profile params");
        }
    }

    static Dictionary<string, object> With(Dictionary<string, object> src, string key, object v)
    {
        var d = new Dictionary<string, object>(src, StringComparer.Ordinal);
        d[key] = v;
        return d;
    }

    /// <summary>A copy of the LEDs of the reference machine's zone with this id.</summary>
    static LedPoint[] LedsOf(string zoneId) { return ReferenceMachine.Zone(zoneId).CopyLeds(); }

    static readonly string[] ManyColors = { "#ff0000", "#00ff00", "#0000ff", "#ffff00", "#ff00ff", "#00ffff", "#ffffff", "#000000", "#804000", "#408000", "#004080", "#800040",
                                             "#ff8000", "#80ff00", "#0080ff", "#8000ff", "#ff0080", "#00ff80", "#404040", "#c0c0c0", "#602000", "#206000", "#002060", "#600020" };

    /// <summary>
    /// Values of the settings a profile file or an import hands over as they are - a text, a
    /// per-LED map (KeyMap), an animation's frames, a program's steps -, most of them broken: Main runs each, and the
    /// effect must render and build its program without failing. No self-test tried them until then, while this file's
    /// header said "every kind of setting at its edges"; a run of the same 96 kinds found the engine holding,
    /// and these keep it so.
    /// </summary>
    static List<KeyValuePair<string, object>> WildShapes(ParamType type)
    {
        var list = new List<KeyValuePair<string, object>>();
        Action<string, object> add = delegate(string what, object v) { list.Add(new KeyValuePair<string, object>(what, v)); };
        add("null", null);
        add("a number for", 5.0);
        switch (type)
        {
            case ParamType.Text:
                add("empty", ""); add("blank", "   "); add("Turkish letters in", "ÇĞİÖŞÜ çğıöşü"); add("lower case", "hello world");
                add("two emoji for", char.ConvertFromUtf32(0x1F600) + char.ConvertFromUtf32(0x1F389));
                add("20000 letters of", new string('W', 20000)); add("a list for", new List<object> { "a" });
                break;
            case ParamType.KeyMap:
                var badKey = new Dictionary<string, object>(); badKey["zz"] = "#ff0000";
                var noLed = new Dictionary<string, object>(); noLed["7fff"] = "#00ff00";
                var noColor = new Dictionary<string, object>(); noColor["1"] = "not a color";
                var numberColor = new Dictionary<string, object>(); numberColor["1"] = 5.0;
                add("an empty", new Dictionary<string, object>()); add("a broken LED id in the", badKey); add("a LED the zone has not in the", noLed);
                add("no color in the", noColor); add("a number for a color in the", numberColor); add("a text for", "nope");
                break;
            case ParamType.Frames:
                Func<object, object, Dictionary<string, object>> frame = delegate(object duration, object map)
                {
                    var f = new Dictionary<string, object>(); f["duration"] = duration; f["map"] = map; f["bg"] = "#102030"; f["fade"] = true; return f;
                };
                var lit = new Dictionary<string, object>(); lit["1"] = "#ff0000";
                var many = new List<object>(); for (int i = 0; i < 500; i++) many.Add(frame(16.0, lit));
                add("no", new List<object>()); add("a text in the list of", new List<object> { "nope" });
                add("a negative duration in the", new List<object> { frame(-5.0, lit) }); add("a NaN duration in the", new List<object> { frame(double.NaN, lit) });
                add("a duration of 1e12 ms in the", new List<object> { frame(1e12, lit) }); add("a text for the map in the", new List<object> { frame(100.0, "nope") });
                add("500", many); add("a text for", "nope");
                break;
            case ParamType.Shortcuts:
                Func<object, object, Dictionary<string, object>> shortcuts = delegate(object held, object keys)
                {
                    return new Dictionary<string, object> { { "held", held }, { "keys", keys }, { "color", "nope" }, { "program", 5.0 } };
                };
                add("no", new List<object>()); add("a text in the", new List<object> { "nope" }); add("a text for", "nope");
                add("a list without held keys in the", new List<object> { shortcuts("", new List<object> { 4.0 }) }); add("an unknown held key in the", new List<object> { shortcuts("hyper+ctrl", new List<object> { 4.0 }) });
                add("a NaN key in the", new List<object> { shortcuts("ctrl", new List<object> { double.NaN, -1.0, 1e9, "x", null }) }); add("a text for the keys in the", new List<object> { shortcuts("ctrl", "ABC") });
                break;
            case ParamType.Steps:
                Func<object, object, Dictionary<string, object>> step = delegate(object color, object seconds)
                {
                    var s = new Dictionary<string, object>(); s["color"] = color; s["seconds"] = seconds; return s;
                };
                var hundred = new List<object>(); for (int i = 0; i < 100; i++) hundred.Add(step(i % 2 == 0 ? "#ff0000" : "#0000ff", 0.5));
                add("100", hundred); add("no", new List<object>());
                add("a NaN time in the", new List<object> { step("#ff0000", double.NaN), step("#00ff00", 1.0) });
                add("a negative time in the", new List<object> { step("#ff0000", -5.0), step("#00ff00", 1.0) });
                add("a time of 1e12 s in the", new List<object> { step("#ff0000", 1e12), step("#00ff00", 1.0) });
                add("no color in the", new List<object> { step("nope", 1.0), step("#00ff00", 1.0) });
                add("a text in the list of", new List<object> { "nope", step("#00ff00", 1.0) });
                add("a text for", "nope");
                break;
        }
        return list;
    }

    static void Run(IEffect fx, string zoneId, LedPoint[] leds, Dictionary<string, object> prm, string what) { Run(fx, zoneId, leds, prm, what, false); }

    /// <summary>mayBeDark = these settings may leave every LED dark by right (a black color, no colors at all).</summary>
    static void Run(IEffect fx, string zoneId, LedPoint[] leds, Dictionary<string, object> prm, string what, bool mayBeDark)
    {
        RunZone(fx, ReferenceMachine.Zone(zoneId, leds), zoneId, prm, what, mayBeDark);
    }

    /// <summary>
    /// One effect with these settings on a zone: 400 frames (with key presses for the effects that take them), the
    /// frame-rate hints, and its in-device program for the whole program model (ProgramLimits.Model; its packet
    /// built as the SteelSeries driver builds it) and for a device with 4 steps and no wave.
    /// </summary>
    static void RunZone(IEffect fx, ZoneInfo zone, string where, Dictionary<string, object> prm, string what, bool mayBeDark)
    {
        string tag = fx.Id + " [" + where + "] " + what;
        LedPoint[] leds = zone.Leds;
        // a fixed seed - deterministic: a sparse effect must not fail the run on an unlucky seed
        RenderContext ctx = NewCtx(zone, leds, new EffectParams(EffectParams.WithDefaults(prm, fx.Params)), 1234);
        KeyboardLayout layout = zone.Layout;
        bool anyLit = false;
        // A few effects are legitimately dark with these parameters: Paint with no key map, Frames with no frames, any
        // static layer set to black, and the effects that follow a system source that may give them nothing to show
        // (the run holds the sources - HoldReadings -, the sound as silence, the indicators
        // off; the lock keys are the machine's). System load, the
        // battery gauge and Screen mirror are no longer among them: the held loads (55 % and 35 %) and battery (64 %)
        // always give the two gauges a fill, and the held screen - a still picture of colors, black at its top-left corner
        // alone (SelfTestShared.HeldReadings) - lights the mirror on every zone; their being let off left a regression that
        // darkened one of them unseen. Reactive typing
        // is not among them: it takes key presses (IInputEffect), and the run below hands it some on every zone - it
        // lights, and one that stays dark fails. Nor the Focus timer: its fill lights the layer's first LED as
        // soon as the period has begun (GaugeSteps), and every run of it lit LEDs - it was let off as "a fill that has not
        // reached its first LED", from when the fill went by the zone's positions.
        bool darkOk = fx.Id == "picture" || fx.Id == "frames"
                      || fx.Id == "audioBars" || fx.Id == "audioPulse" || fx.Id == "lockKeys"
                      || fx.Id == "levelMeter"   // there only while the volume or the brightness moves - the loop self-test turns them (V214Tests)
                      || fx.Id == "shortcuts" && !ctx.Params.Bool("common", true)   // no list of its own either: there is nothing to show
                      // the static effect's own default (StaticEffect: #ff0000), not a color of its own
                      || (fx.Id == "static" && IsBlack(ctx.Params.Color("color", "#ff0000")));
        // Reactive effects get synthetic key presses: one key-down every 10 frames, released on the next frame,
        // plus a typing rate, exactly the way the render loop hands them the InputState snapshot.
        bool wantsInput = fx is IInputEffect;
        InputFrame input = wantsInput ? new InputFrame() : null;
        if (input != null) { input.Held = new bool[leds.Length]; input.PressesPerMinute = 120; }
        var pressRnd = new Random(99);
        int heldLed = -1;
        try
        {
            double t = 0;
            for (int frame = 0; frame < 400; frame++)
            {
                ctx.Dt = frame == 0 ? 0 : 1.0 / 30.0;
                t += ctx.Dt;
                ctx.T = t;
                if (input != null)
                {
                    input.Count = 0;
                    if (heldLed >= 0)
                    {
                        input.Led[0] = heldLed; input.Down[0] = false; input.Age[0] = 0.01; input.Count = 1;
                        input.X[0] = leds[heldLed].X; input.Y[0] = leds[heldLed].Y; input.HalfW[0] = 0.03f;
                        input.Held[heldLed] = false; heldLed = -1;
                    }
                    if (frame % 10 == 5)
                    {
                        heldLed = pressRnd.Next(leds.Length);
                        // Arrow wind answers to eight keys of a hundred: every fourth press is one of them
                        if (fx.Id == "shortcuts") heldLed = Math.Max(0, Array.IndexOf(EffectSupport.KeyUsages(ctx), 0xE0));   // (and the guide to the left Ctrl)
                        if (fx.Id == "arrowWind" && frame % 40 == 5) heldLed = Math.Max(0, Array.IndexOf(EffectSupport.KeyUsages(ctx), frame % 80 == 5 ? 0x52 : 0x1A));
                        int e = input.Count++;
                        input.Led[e] = heldLed; input.Down[e] = true; input.Age[e] = 0.005;
                        input.X[e] = leds[heldLed].X; input.Y[e] = leds[heldLed].Y; input.HalfW[e] = 0.03f;
                        input.Held[heldLed] = true;
                        input.LastPressAge = 0;
                    }
                    else if (frame % 40 == 22 && layout != null && layout.VirtualKeyCount > 0)
                    {
                        // a LED-less wide key with a position (the space bar): position + half-width, no LED index
                        // (the frame was 15 % 40 - always 5 % 10, taken by the press above: this
                        // event never reached an effect). The zone's own layout: the space bar where it has one, else
                        // its first key without a LED
                        int vSpace = layout.VirtualKeyFromScan(0x39, false);
                        if (vSpace < 0) vSpace = 0;
                        LedPoint sp = layout.VirtualPoint(vSpace);
                        int e = input.Count++;
                        input.Led[e] = -1; input.Down[e] = true; input.Age[e] = 0.005; input.X[e] = sp.X; input.Y[e] = sp.Y;
                        input.HalfW[e] = layout.VirtualHalfWidth(vSpace);
                        input.LastPressAge = 0;
                    }
                    else input.LastPressAge += ctx.Dt;
                    ctx.Input = input;
                }
                Array.Clear(ctx.Rgb, 0, ctx.Rgb.Length);
                fx.Render(ctx);
                for (int i = 0; i < ctx.Rgb.Length; i++) if (ctx.Rgb[i] != 0) { anyLit = true; break; }
            }
        }
        catch (Exception ex) { Fail(tag, "Render: " + ex.GetType().Name + ": " + ex.Message); return; }
        // an effect a zone of this kind is never given (EffectRegistry.For: Scrolling text on a strip or a
        // single light) only has to run there without failing - what it would draw there is drawn nowhere
        bool offered = new List<IEffect>(EffectRegistry.For(zone.Type)).Contains(fx);
        // The clock's day fill - its "Day progress" display, and
        // what a zone that is not 2-D shows in every display - lights the layer's first LED from the day's first second on
        // (GaugeSteps: the first step begins at 0 and a LED is lit above it), and with "Show seconds" on, the seconds light
        // runs over the fill: only a run inside the day's first second, with the seconds off (and the background black),
        // draws nothing. It is judged after the run, on the clock the frames read (the test is run at any hour; one that
        // began at 23:59:59 ends after midnight). The exemption is a run that ends within the day's
        // first two seconds - the second for the run's own length -, whatever its seconds and background: such a run may
        // draw nothing, and the test does not ask which settings it had. Before that change the exemption went by the zone's
        // leftmost LED, as the fill did, and lasted until 00:45 on the reference keyboard, 00:14 on the bar and 12:14 on
        // the logo: a dark day then passed unseen. The clock the frames read
        // is the run's held time (ClockEffect.TestNow, HoldReadings: 10:30:15, never in the first seconds) - the machine's
        // only where nothing holds it: the exemption looked at the wall clock, and a run in the night's first two seconds
        // let a dark clock pass that its frames, at 10:30:15, would have lit
        DateTime clockNow = ClockEffect.TestNow ?? DateTime.Now;
        bool firstSecond = fx.Id == "clock" && (!zone.Is2D || ctx.Params.Enum("mode", "rows", new[] { "rows", "binary", "day" }) == "day")
                           && clockNow.TimeOfDay.TotalSeconds < 2;
        if (!anyLit && !darkOk && !firstSecond && !mayBeDark && offered) Fail(tag, "never lit a single LED in 400 frames");

        // Frame-rate hints and dynamic-static refresh periods must be sane numbers (the render loop divides by them).
        var hint = fx as IFrameRateHint;
        if (hint != null && !(hint.MaxFps > 0 && hint.MaxFps <= 120)) Fail(tag, "MaxFps hint out of range: " + Inv(hint.MaxFps));
        var dyn = fx as IDynamicStatic;
        if (dyn != null && !(dyn.RefreshSeconds >= 1 && dyn.RefreshSeconds <= 3600)) Fail(tag, "RefreshSeconds out of range: " + Inv(dyn.RefreshSeconds));
        // a pass's length times a trigger's "once" / "N times" and a sequence's step: what
        // the trigger engine takes from the effect - one pass of a trigger that holds this layer - must be a time it
        // can wait for (the engine keeps it within a day whatever the effect says: "period": 1e9 kept a trigger on).
        // And at most TriggerEngine.EndlessPassSeconds unless the pass is the user's content
        // (IContentPass): a longer pass of an animation counts 30 s, the upper limit - for every effect, every variant here
        if (fx is ICycleLength)
        {
            Layer holder = Layer.NewTrigger(null);
            var inner = new Layer(); inner.EffectId = fx.Id; inner.Params = new Dictionary<string, object>(prm ?? new Dictionary<string, object>());
            holder.Children.Add(inner);
            double pass;
            try { pass = TriggerEngine.PassSeconds(holder, zone, delegate(string id) { return id == fx.Id ? fx : EffectRegistry.Get(id); }); }
            catch (Exception ex) { Fail(tag, "PassSeconds: " + ex.GetType().Name + ": " + ex.Message); pass = 1; }
            double most = fx is IContentPass ? 86400 : TriggerEngine.EndlessPassSeconds;
            if (double.IsNaN(pass) || double.IsInfinity(pass) || pass <= 0 || pass > most)
                Fail(tag, "a pass the trigger engine cannot wait for: " + Inv(pass) + " s (at most " + Inv(most) + " s" + (fx is IContentPass ? ", a content pass" : "") + ")");
        }

        var approx = fx as IHardwareApproximation;
        if (approx != null)
        {
            try
            {
                DeviceProgram prog = approx.Approximate(ctx.Params, leds, zone, ProgramLimits.Model);
                if (prog == null) { Fail(tag, "Approximate returned null"); return; }
                if (prog.Steps.Count < 1) { Fail(tag, "Approximate produced 0 transitions (would brick the backlight)"); return; }
                // the engine's own limit (DeviceProgram), not the SteelSeries driver's copy of it
                if (prog.Steps.Count > DeviceProgram.MaxSteps) { Fail(tag, "Approximate produced " + prog.Steps.Count + " transitions (max " + DeviceProgram.MaxSteps + ")"); return; }
                CheckTicks(tag, prog);
                SsProtocol.BuildProgramPacket(prog);
                CheckReach(tag, "Approximate", prog);
                CheckFitted(tag, "Approximate", approx.Approximate(ctx.Params, leds, zone, FewSteps));
            }
            catch (Exception ex) { Fail(tag, "Approximate: " + ex.GetType().Name + ": " + ex.Message); }
        }

        var hw = fx as IHardwareEffect;
        if (hw != null)
        {
            try
            {
                DeviceProgram prog = hw.Compile(ctx.Params, leds, zone, ProgramLimits.Model);
                if (prog != null)
                {
                    if (prog.Steps.Count < 1) { Fail(tag, "Compile produced 0 transitions (would brick the backlight)"); return; }
                    CheckTicks(tag, prog);
                    SsProtocol.BuildProgramPacket(prog);
                    CheckReach(tag, "Compile", prog);
                    CheckFitted(tag, "Compile", hw.Compile(ctx.Params, leds, zone, FewSteps));
                }
            }
            catch (Exception ex) { Fail(tag, "Compile: " + ex.GetType().Name + ": " + ex.Message); }
        }
    }

    /// <summary>A device of another kind: programs of at most 4 steps, no wave.</summary>
    static readonly ProgramLimits FewSteps = new ProgramLimits(4, false);

    /// <summary>A program made for FewSteps, as the engine hands it on (FitTo): 1..4 steps, no wave, a period that is a number.</summary>
    static void CheckFitted(string tag, string what, DeviceProgram prog)
    {
        if (prog == null) return;   // the effect offers no program for such a device: it is streamed there
        DeviceProgram fitted = prog.Clone().FitTo(FewSteps);
        fitted.Compile();
        if (fitted.Steps.Count < 1 || fitted.Steps.Count > FewSteps.MaxSteps) Fail(tag, what + " for 4 steps: " + fitted.Steps.Count + " steps after FitTo");
        else if (fitted.Wave != null && fitted.Wave.Enabled) Fail(tag, what + " for a device without the wave: the wave is still on after FitTo");
        else if (double.IsNaN(fitted.PeriodSeconds) || double.IsInfinity(fitted.PeriodSeconds) || fitted.PeriodSeconds <= 0) Fail(tag, what + " for 4 steps: period " + Inv(fitted.PeriodSeconds));
        else CheckReach(tag, what + " for 4 steps", fitted);
    }

    /// <summary>
    /// The rule itself (DeviceProgram.Compile): a full swing takes two ticks; a flash too short for
    /// its color takes the ticks it lacks from the step after it while that one has ticks to spare - the loop keeps its
    /// length -, else the loop grows by them; a step that needs no more than it has is left alone.
    /// Not for a hand-made list (DeviceProgram.AsWritten, the Custom program): 0.16 / 0.16 / 1.5 / 1.5 s of white, black,
    /// red and black stay 1 / 1 / 9 / 9 ticks (measured before: 2 / 2 / 8 / 9: the fade to red gave a tick to the
    /// flash before it, and the loop grew from 3.20 to 3.36 s).
    /// </summary>
    static void ReachRule()
    {
        int before = _fail;
        if (DeviceProgram.ReachTicks(0, 0, 0, 255, 255, 255) != 2 || DeviceProgram.ReachTicks(0, 0, 0, 128, 0, 0) != 1 || DeviceProgram.ReachTicks(0, 0, 0, 129, 0, 0) != 2 || DeviceProgram.ReachTicks(9, 9, 9, 9, 9, 9) != 1)
            Fail("reach", "ReachTicks: black to white " + DeviceProgram.ReachTicks(0, 0, 0, 255, 255, 255) + ", to 128 " + DeviceProgram.ReachTicks(0, 0, 0, 128, 0, 0) + ", to 129 " + DeviceProgram.ReachTicks(0, 0, 0, 129, 0, 0) + ", gray to itself " + DeviceProgram.ReachTicks(9, 9, 9, 9, 9, 9) + " (want 2, 1, 2, 1)");   // (the fourth was checked, not shown)
        string[] cases = { "1,4 -> 2,3", "1,1 -> 2,2", "1,1,1 -> 2,2,2", "3,3 -> 3,3" };
        int[][] asked = { new[] { 1, 4 }, new[] { 1, 1 }, new[] { 1, 1, 1 }, new[] { 3, 3 } };
        int[][] want = { new[] { 2, 3 }, new[] { 2, 2 }, new[] { 2, 2, 2 }, new[] { 3, 3 } };
        for (int k = 0; k < cases.Length; k++)
        {
            var prog = new DeviceProgram();
            for (int i = 0; i < asked[k].Length; i++)
            {
                int v = i % 2 == 0 ? 255 : 0;   // white, black, white: every step a full swing
                prog.Steps.Add(new ProgramStep(v, v, v, asked[k][i] * DeviceProgram.TickUnits));
            }
            if (asked[k].Length == 3) prog.Steps[2] = new ProgramStep(0, 0, 255, DeviceProgram.TickUnits);   // white, black, blue
            EffectSupport.StartFromLastStep(prog);
            prog.Compile();
            var got = new List<string>();
            for (int i = 0; i < prog.CompiledSteps; i++) got.Add((prog.StepUnits(i) / DeviceProgram.TickUnits).ToString());
            var wantText = new List<string>();
            foreach (int w in want[k]) wantText.Add(w.ToString());
            if (string.Join(",", got.ToArray()) != string.Join(",", wantText.ToArray())) Fail("reach", "steps of " + cases[k] + " ticks became " + string.Join(",", got.ToArray()));
        }
        // a hand-made list, through the effect that plays it (as the page hands it its steps)
        {
            IEffect custom = EffectRegistry.Get("hwProgram");
            var list = new List<object> { HwProgramEffect.Step("#ffffff", 0.16), HwProgramEffect.Step("#000000", 0.16), HwProgramEffect.Step("#ff0000", 1.5), HwProgramEffect.Step("#000000", 1.5) };
            var prm = new Dictionary<string, object>(); prm["steps"] = list;
            DeviceProgram prog = ((IHardwareEffect)custom).Compile(new EffectParams(EffectParams.WithDefaults(prm, custom.Params)), ReferenceMachine.Keyboard.Leds, ReferenceMachine.Keyboard, ProgramLimits.Model);
            prog.Compile();
            var got = new List<string>();
            for (int i = 0; i < prog.CompiledSteps; i++) got.Add((prog.StepUnits(i) / DeviceProgram.TickUnits).ToString());
            if (!prog.AsWritten || string.Join(",", got.ToArray()) != "1,1,9,9")
                Fail("reach", "the Custom program's steps of 0.16 / 0.16 / 1.5 / 1.5 s became " + string.Join(",", got.ToArray()) + " ticks (want 1,1,9,9: as typed)");
        }
        Console.WriteLine("Reach rule: " + (_fail == before ? "ok" : (_fail - before) + " failed"));
    }

    /// <summary>
    /// Every step of a compiled program reaches its color within one level where the device's
    /// limit of a channel's change a tick (DeviceProgram.MaxTickChange) is what holds it back: a step too short for its
    /// change ended half way - a one-tick flash from black to white at #7f7f7f, and 21 effects flashed at half brightness
    /// or in a wrong hue on the device. DeviceProgram.Compile gives every step the ticks it needs (ReachTicks). (How near a
    /// long slow fade comes to its color is its rounding, not this limit. A hand-made list keeps its steps as typed,
    /// DeviceProgram.AsWritten: ReachRule.)
    /// </summary>
    static void CheckReach(string tag, string what, DeviceProgram prog)
    {
        prog.Compile();
        if (prog.AsWritten) return;
        int[] at = { prog.StartR, prog.StartG, prog.StartB };
        for (int i = 0; i < prog.CompiledSteps; i++)
        {
            int ticks = prog.StepUnits(i) / DeviceProgram.TickUnits;
            int[] delta = { prog.DeltaR(i), prog.DeltaG(i), prog.DeltaB(i) };
            ProgramStep s = prog.Steps[i];
            int[] want = { s.R, s.G, s.B };
            for (int c = 0; c < 3; c++)
            {
                int end = Math.Max(0, Math.Min(255, at[c] + delta[c] * ticks));
                if (Math.Abs(delta[c]) == DeviceProgram.MaxTickChange && Math.Abs(end - want[c]) > 1)
                {
                    Fail(tag, what + ": step " + i + " of " + ticks + " tick(s) ends " + (end - want[c]) + " levels short of its color (" + at[c] + " -> " + want[c] + " at most " + DeviceProgram.MaxTickChange + " a tick)");
                    return;
                }
                at[c] = end;
            }
        }
    }

    // ------------------------------------------------------------------ the zones of other laptops

    /// <summary>
    /// Every effect on the shapes a device package may give, not only the reference machine's three: a matrix with holes, a long
    /// strip, a strip of two, a point, the generic keyboard - each effect whose shape fits the zone (a device that
    /// streams, keeps colors, plays programs and reacts to keys: every effect the shape allows), with its defaults,
    /// each number at both ends, each other choice of a list and its color lists empty and of 24 colors (the angles,
    /// switches and single colors at their edges are Main's, on the reference zones), rendered with key presses where
    /// it takes them, and compiled for the whole program model and for a device with 4 steps and no wave.
    /// </summary>
    static void OtherShapes()
    {
        int before = _fail, runs = 0;
        List<ZoneInfo> zones = ShapeZones();
        if (zones == null) return;
        foreach (ZoneInfo zone in zones)
        {
            string where = zone.Id + " " + zone.Leds.Length;
            // a zone of a few LEDs far apart: a thing drawn at the smallest (or largest) size a setting allows may fall
            // between them for the whole run - a thin laser fan that swings little on a strip of two lights up nothing,
            // which is geometry, not a fault. Such a run may stay dark; it still has to render and compile cleanly.
            bool sparse = zone.Leds.Length <= 4;
            foreach (IEffect fx in EffectRegistry.All)
            {
                if (!Capabilities.Fits(fx, zone, AllCaps)) continue;
                Dictionary<string, object> def = EffectParams.Defaults(fx.Params);
                RunZone(fx, zone, where, def, "defaults", false); runs++;
                foreach (ParamSpec spec in fx.Params)
                {
                    switch (spec.Type)
                    {
                        case ParamType.Number:
                            RunZone(fx, zone, where, With(def, spec.Key, spec.Min), "min " + spec.Key, sparse);
                            RunZone(fx, zone, where, With(def, spec.Key, spec.Max), "max " + spec.Key, sparse);
                            runs += 2;
                            break;
                        case ParamType.Enum:
                            if (spec.Options != null) foreach (string o in spec.Options) if (!Equals(o, spec.Default)) { RunZone(fx, zone, where, With(def, spec.Key, o), spec.Key + " = " + o, false); runs++; }
                            break;
                        case ParamType.ColorList:
                            RunZone(fx, zone, where, With(def, spec.Key, new string[0]), "no colors " + spec.Key, true);
                            RunZone(fx, zone, where, With(def, spec.Key, ManyColors), "24 colors " + spec.Key, false);
                            runs += 2;
                            break;
                    }
                }
            }
        }
        Console.WriteLine("Other shapes: " + (_fail == before ? "ok" : (_fail - before) + " failed") + " (" + runs + " runs on " + zones.Count + " zones)");
    }

    /// <summary>A device that streams, keeps colors, plays programs and reacts to keys: every effect the shape allows.</summary>
    const LightCaps AllCaps = LightCaps.Stream | LightCaps.PersistentTable | LightCaps.DevicePrograms | LightCaps.Reactive;

    /// <summary>
    /// The zone shapes another device package may give (OtherShapes, and the checks of every zone shape): a matrix with
    /// holes, a long strip, a strip of two, a point and the generic keyboard. null (after a failure) when one cannot be made.
    /// </summary>
    static List<ZoneInfo> ShapeZones()
    {
        const string head = "\"type\": \"device\", \"name\": \"Shapes\", \"version\": \"1.0.0\", \"requires\": { \"driver\": \"simulator\" }";
        var cells = new List<string>();
        for (int i = 0; i < 80; i++) cells.Add(i == 17 || i == 62 ? "null" : i.ToString());
        var longIds = new List<string>();
        for (int i = 0; i < 120; i++) longIds.Add((100 + i).ToString());
        Package shapes = Package.FromJson("{ \"id\": \"shapes\", " + head + ", \"zones\": [ "
            + "{ \"id\": \"matrix\", \"type\": \"matrix\", \"size\": [16, 5], \"rows\": 5, \"columns\": 16, \"leds\": [" + string.Join(", ", cells.ToArray()) + "] }, "
            + "{ \"id\": \"long\", \"type\": \"strip\", \"size\": [120, 1], \"leds\": [" + string.Join(", ", longIds.ToArray()) + "] }, "
            + "{ \"id\": \"two\", \"type\": \"strip\", \"size\": [2, 1], \"leds\": [300, 301] }, "
            + "{ \"id\": \"point\", \"type\": \"point\", \"size\": [1, 1], \"leds\": [400] } ] }", PackageSource.Embedded, "test", null);
        var zones = new List<ZoneInfo>();
        string err = null;
        foreach (string id in new[] { "matrix", "long", "two", "point" })
        {
            ZoneInfo z = DevicePackages.Zone(shapes, id, ProgramLimits.Model, out err);
            if (z == null) { Fail("shapes", id + ": " + err); return null; }
            zones.Add(z);
        }
        ZoneInfo generic = DevicePackages.Zone(PackageStore.BuiltIn.Find("keyboard-generic"), "keyboard", ProgramLimits.Model, out err);
        if (generic == null) { Fail("shapes", "the generic keyboard: " + err); return null; }
        zones.Add(generic);
        return zones;
    }

    /// <summary>The reference machine's three zones and every other shape (ShapeZones); null when a shape cannot be made.</summary>
    static List<ZoneInfo> EveryShape()
    {
        List<ZoneInfo> other = ShapeZones();
        if (other == null) return null;
        var zones = new List<ZoneInfo>();
        foreach (string id in ReferenceMachine.Ids) zones.Add(ReferenceMachine.Zone(id, LedsOf(id)));
        zones.AddRange(other);
        return zones;
    }

    // ------------------------------------------------------------------ a pass is a loop

    /// <summary>
    /// What ICycleLength promises, for every effect with a pass on every zone shape, with its
    /// defaults, each number at both ends and at 0.37 of the way, each angle at 137 degrees, each other choice of a list,
    /// each switch flipped, one, three and five colors, another text, and a slow speed with every switch flipped
    /// (PassVariants: the 0.37 and the angle were not named): a trigger plays "once" / "N
    /// times" and a sequence step "one pass" by starting every pass from T = 0 with a fresh state, so a pass must be a
    /// whole loop - a fresh frame a pass later is the frame it was (at 0.14 % of the pass and at five points after it;
    /// not exactly at 0: a frame exactly at a boundary is decided by the last bit of a double) - or the loop without the
    /// rest it ends in: from the end of the pass the effect stands still until it starts over as it started, and the
    /// pass and that rest are then the loop played on (or it stands still for good). Until then 12 effects' passes were
    /// not loops (Breathing gave one breath of its first color, Wipe one wipe, Cascade one run, Comet and Sweep a bounce's
    /// way there, Plaid, Police, Chase, Pixel icons ...), and the scrollers that loop exactly (Tunnel, Synthwave, Vortex,
    /// Candy stripes, Morse code) had no pass at all: 5 s, cut mid-pattern (PasslessLoops looks for more of those).
    /// </summary>
    static void PassLoops()
    {
        int before = _fail, rows = 0, loops = 0, rests = 0, forGood = 0;
        List<ZoneInfo> zones = EveryShape();
        if (zones == null) return;
        foreach (IEffect fx in EffectRegistry.All)
        {
            var cl = fx as ICycleLength;
            if (cl == null || fx.Id == "countdown") continue;   // (a countdown's pass is up to a day long and ends for good, or begins anew: CountdownTests)
            foreach (ZoneInfo zone in zones)
            {
                if (!Capabilities.Fits(fx, zone, AllCaps)) continue;
                foreach (KeyValuePair<string, Dictionary<string, object>> v in PassVariants(fx))
                {
                    string tag = fx.Id + " [" + zone.Id + " " + zone.Leds.Length + "] " + v.Key;
                    try
                    {
                        double pass = cl.CycleSeconds(new EffectParams(EffectParams.WithDefaults(v.Value, fx.Params)), zone);
                        if (!(pass > 0.05)) continue;   // no pass (the triggers count TriggerEngine.EndlessPassSeconds, 30 s)
                        rows++;
                        int kind;
                        string why = PassProblem(fx, zone, v.Value, pass, out kind);
                        if (why != null) Fail(tag, "a pass of " + pass.ToString("0.###", CultureInfo.InvariantCulture) + " s is not a loop: " + why);
                        else if (kind == 0) loops++; else if (kind == 1) rests++; else forGood++;
                    }
                    catch (Exception ex) { Fail(tag, "pass: " + ex.GetType().Name + ": " + ex.Message); }
                }
            }
        }
        // Car welcome lights with Repeat off end lit: the pass ends with the hold, not with the switch-off it never plays
        IEffect cw = EffectRegistry.Get("carWelcome");
        var once = new Dictionary<string, object>(); once["loop"] = false;
        double cwPass = ((ICycleLength)cw).CycleSeconds(new EffectParams(EffectParams.WithDefaults(once, cw.Params)), ReferenceMachine.Bar);
        if (Math.Abs(cwPass - (0.55 + 0.55 + 0.55 + 2.5)) > 1e-9) Fail("carWelcome [bar] loop off", "the pass is " + Inv(cwPass) + " s, not the greeting up to the end of its hold (4.55 s)");
        Console.WriteLine("Passes: " + (_fail == before ? "ok" : (_fail - before) + " failed") + " (" + rows + " passes: " + loops + " loops, " + rests + " end in a rest, " + forGood + " rest for good)");
    }

    /// <summary>
    /// The other side of PassLoops: an effect whose picture comes back exactly but that
    /// declares no pass, so a trigger cuts it after 30 s (TriggerEngine.EndlessPassSeconds; 5 s until that change)
    /// wherever it is. On the reference machine's zones, with its defaults, every effect without a pass whose fresh
    /// frame follows T (not the System ones: they show the machine) is searched for a loop of up to
    /// EndlessPassSeconds (60 s until that change: a longer loop plays 30 s alone whether it is declared or not):
    /// the fresh frame at 0.37 s against the fresh frames 1/120 s apart after it;
    /// every close return (the picture has gone more than 20 levels away and comes within 60 again, a local minimum) is
    /// looked at in 1/7680 s steps around it; a return within PassTolerance at 0.37 s, at 16 moments over 26 s and then at
    /// every 30th of a second over 26 s is a loop the effect should declare. Oscilloscope (0.5 s), Ocean and Waving flag
    /// (31.4 s), Mirror ball (19 s, 3.8 s on a strip), Lissajous on a strip (2.3 s) and Heart monitor (15 s: its point;
    /// the trace behind it is drawn from state and starts on an empty screen with every pass, as the layer does) had none.
    /// Effects that draw only from a state of their own (a simulation, random sparks) have no fresh frame that follows T
    /// and are not searched; a loop longer than EndlessPassSeconds counts 30 s where it is declared (Ocean's and Waving
    /// flag's 31.4 s, the upper limit) and as endless where it is not (Lissajous on a keyboard: 628 s at the defaults).
    /// </summary>
    static void PasslessLoops()
    {
        int before = _fail, searched = 0;
        int span = (int)Math.Round(TriggerEngine.EndlessPassSeconds * 120);   // the steps of 1/120 s searched
        foreach (string zoneId in ReferenceMachine.Ids)
        {
            ZoneInfo zone = ReferenceMachine.Zone(zoneId, LedsOf(zoneId));
            foreach (IEffect fx in EffectRegistry.For(zone.Type))
            {
                if (fx.Category == "System") continue;
                string tag = fx.Id + " [" + zoneId + "] defaults";
                try
                {
                    Dictionary<string, object> def = EffectParams.Defaults(fx.Params);
                    var cl = fx as ICycleLength;
                    if (cl != null && cl.CycleSeconds(new EffectParams(EffectParams.WithDefaults(def, fx.Params)), zone) > 0) continue;
                    const double t0 = 0.37;
                    byte[] f0 = FreshFrame(fx, zone, def, t0);
                    var d = new int[span + 2];
                    int moves = 0;
                    for (int k = 1; k <= 240; k++) { d[k] = FrameDiff(FreshFrame(fx, zone, def, t0 + k / 120.0), f0); moves = Math.Max(moves, d[k]); }
                    if (moves <= 2) continue;   // a fresh frame that does not follow T
                    searched++;
                    for (int k = 241; k <= span + 1; k++) d[k] = FrameDiff(FreshFrame(fx, zone, def, t0 + k / 120.0), f0);
                    var times = new double[16];
                    var frames = new byte[16][];
                    for (int s = 0; s < 16; s++) { times[s] = 0.113 + s * 1.737; frames[s] = FreshFrame(fx, zone, def, times[s]); }
                    bool away = false;
                    double loop = 0;
                    for (int k = 2; k <= span && loop == 0; k++)
                    {
                        if (d[k - 1] > 20) away = true;
                        if (!away || d[k] > 60 || d[k] > d[k - 1] || d[k] > d[k + 1]) continue;
                        for (int j = -64; j <= 64 && loop == 0; j++)
                        {
                            double p = k / 120.0 + j / 7680.0;
                            if (FrameDiff(FreshFrame(fx, zone, def, t0 + p), f0) > PassTolerance) continue;
                            bool all = true;
                            for (int s = 0; s < 16 && all; s++) all = FrameDiff(FreshFrame(fx, zone, def, times[s] + p), frames[s]) <= PassTolerance;
                            // and at every 30th of a second over 26 s: a picture that is dark
                            // most of the time (Juggle's dots crossing a single light now and then) matched at 17 moments
                            // that all fell between its flashes - 21.6 s, where no dot is back in its place
                            for (double s = 0; s < 26 && all; s += 1.0 / 30) all = FrameDiff(FreshFrame(fx, zone, def, s + p), FreshFrame(fx, zone, def, s)) <= PassTolerance;
                            if (all) loop = p;
                        }
                    }
                    if (loop > 0) Fail(tag, "the picture comes back every " + loop.ToString("0.###", CultureInfo.InvariantCulture) + " s, but the effect declares no pass: a trigger cuts it after " + Inv(TriggerEngine.EndlessPassSeconds) + " s");
                }
                catch (Exception ex) { Fail(tag, "loop search: " + ex.GetType().Name + ": " + ex.Message); }
            }
        }
        Console.WriteLine("Loops without a pass: " + (_fail == before ? "none" : (_fail - before) + " failed") + " (" + searched + " effects and zones searched)");
    }

    const int PassTolerance = 3;   // levels of 255: a double's last bit may round a channel the other way
    // odd shares of the pass: a round share of a long pass lands on a whole number of an effect's steps (0.13 of Police's
    // 200 s is 26 s, a side swap), where the last bit of a double decides which side of it a frame is
    static readonly double[] PassPoints = { 0.00137, 0.13171, 0.37139, 0.61297, 0.89213, 0.99863 };

    /// <summary>
    /// null when the pass is a loop (kind 0), the loop without the rest it ends in (kind 1) or ends at rest for good
    /// (kind 2); else what is wrong. Every frame fresh, as a trigger's new pass starts it.
    /// </summary>
    static string PassProblem(IEffect fx, ZoneInfo zone, Dictionary<string, object> prm, double pass, out int kind)
    {
        kind = 0;
        int worst = 0; double at = 0;
        foreach (double s in PassPoints)
        {
            int d = FrameDiff(FreshFrame(fx, zone, prm, s * pass), FreshFrame(fx, zone, prm, (1 + s) * pass));
            if (d > worst) { worst = d; at = s; }
        }
        if (worst <= PassTolerance) return null;
        string off = worst + " levels off a pass later, " + (at * pass).ToString("0.###", CultureInfo.InvariantCulture) + " s into it";
        // the loop without a rest: the effect stands still from the end of the pass - for 3 % of it, at most 0.1 s (a few
        // frames) on a pass longer than 3.3 s
        byte[] end = FreshFrame(fx, zone, prm, pass);
        double moves = FirstChange(fx, zone, prm, end, pass, 150 + 2 * pass);
        if (moves - pass < Math.Min(0.1, 0.03 * pass)) return off + ", and it does not rest at the end of the pass";
        if (double.IsPositiveInfinity(moves)) { kind = 2; return null; }
        int start = FrameDiff(end, FreshFrame(fx, zone, prm, 0));
        if (start > PassTolerance) return off + ", and it rests in another picture than it starts with (" + start + " levels)";
        double first = FirstChange(fx, zone, prm, FreshFrame(fx, zone, prm, 0), 0, pass);
        double loop = moves - (double.IsPositiveInfinity(first) ? 0 : first);   // from its first move to the next one: the pass and its rest
        int w2 = 0; double at2 = 0;
        foreach (double s in PassPoints)
        {
            int d = FrameDiff(FreshFrame(fx, zone, prm, s * pass), FreshFrame(fx, zone, prm, s * pass + loop));
            if (d > w2) { w2 = d; at2 = s; }
        }
        if (w2 > PassTolerance)
            return "with the rest after it (" + loop.ToString("0.###", CultureInfo.InvariantCulture) + " s) it is not the loop played on: " + w2 + " levels off, "
                   + (at2 * pass).ToString("0.###", CultureInfo.InvariantCulture) + " s into the pass";
        kind = 1;
        return null;
    }

    /// <summary>The first moment after `from` (within `span` s) at which the frame is no longer `still`, to a nanosecond; +infinity when it never is.</summary>
    static double FirstChange(IEffect fx, ZoneInfo zone, Dictionary<string, object> prm, byte[] still, double from, double span)
    {
        const double step = 1.0 / 240;   // a quarter of a 60 fps frame: no flash the app could show is stepped over
        double lo = from, hi = double.PositiveInfinity;
        for (double t = from + step; t <= from + span; t += step)
        {
            if (FrameDiff(still, FreshFrame(fx, zone, prm, t)) > PassTolerance) { hi = t; break; }
            lo = t;
        }
        if (double.IsPositiveInfinity(hi)) return hi;
        for (int i = 0; i < 40; i++)
        {
            double mid = 0.5 * (lo + hi);
            if (FrameDiff(still, FreshFrame(fx, zone, prm, mid)) > PassTolerance) hi = mid; else lo = mid;
        }
        return hi;
    }

    // ------------------------------------------------------------------ the device's program follows the stream

    /// <summary>
    /// An in-device program (IHardwareApproximation) plays the colors at a LED in the order the
    /// stream does: every approximation, on a zone of each type (a keyboard, a strip, a single light, a matrix), with its
    /// defaults, with its color lists as the six hues of the circle, and on those with every switch flipped, every other
    /// choice of a list and a slow and a fast speed. Where the streamed colors turn round the hue circle at a LED - on
    /// average at least 20 degrees a second, at least 80 % of the way in one direction -, the program's turn the same way.
    /// Until then six programs turned the other way (Chevron, Pinwheel, Radial outward, Color wipe, and Gradient scroll and
    /// Rainbow wave with Reverse; Scrolling text left to right was found by this check).
    /// A program of fewer than three colorful hues has no way round the circle to turn: two colors
    /// go there and back whatever they are (Snake at speed 3 with six hues plays two of them, red and cyan - its body
    /// passes in too few ticks for more), so such a run is counted apart and not judged by its direction.
    /// The slow and fast speeds were never tried until then: the speed's "else" belonged to the "if" inside the list's loop.
    /// </summary>
    static void ProgramHues()
    {
        int before = _fail, turning = 0, paced = 0, runs = 0, twoHues = 0, speedRuns = 0;
        List<ZoneInfo> other = ShapeZones();
        if (other == null) return;
        var zones = new List<ZoneInfo>();
        foreach (string id in ReferenceMachine.Ids) zones.Add(ReferenceMachine.Zone(id, LedsOf(id)));
        zones.Add(other[0]);   // the matrix
        foreach (IEffect fx in EffectRegistry.All)
        {
            var ap = fx as IHardwareApproximation;
            if (ap == null || fx is HardwareEffectBase) continue;   // an in-device effect is its own program: Render plays it
            foreach (ZoneInfo zone in zones)
            {
                if (!Capabilities.Fits(fx, zone, AllCaps)) continue;
                foreach (KeyValuePair<string, Dictionary<string, object>> v in HueVariants(fx))
                {
                    string tag = fx.Id + " [" + zone.Id + "] " + v.Key;
                    runs++;
                    if (v.Key.StartsWith("six hues, speed ", StringComparison.Ordinal)) speedRuns++;
                    try
                    {
                        StreamAndProgram sp = Compare(fx, ap, zone, v.Value);
                        if (!(Math.Abs(sp.StreamTurn) >= 20 && Math.Abs(sp.StreamSteady) >= 0.8)) continue;
                        turning++;
                        if (ProgramHueCount(sp.Program) < 3) { twoHues++; continue; }   // there and back: no direction
                        if (Math.Sign(sp.ProgramTurn) != Math.Sign(sp.StreamTurn) || Math.Abs(sp.ProgramSteady) < 0.5)
                            Fail(tag, "the device's program turns the colors " + sp.ProgramTurn.ToString("0", CultureInfo.InvariantCulture) + " deg/s at a LED, the stream " + sp.StreamTurn.ToString("0", CultureInfo.InvariantCulture) + " deg/s");
                        else if (Math.Abs(sp.StreamSteady) >= 0.95 && Math.Abs(sp.ProgramSteady) >= 0.95 && IsLoop(fx, zone, v.Value))
                        {
                            // a steady turn of an effect whose pass is a loop: the loop at a LED is 360 degrees over the
                            // turn - the program's is the stream's, or slower only where the device cannot go faster
                            paced++;
                            double pace = sp.ProgramTurn / sp.StreamTurn;
                            if (pace > 1.25 || (pace < 0.8 && MinLoop(sp.Program) <= 1.25 * 360 / Math.Abs(sp.StreamTurn)))
                                Fail(tag, "the device's program turns the colors at " + pace.ToString("0.00", CultureInfo.InvariantCulture) + " times the stream's pace (" + sp.ProgramTurn.ToString("0", CultureInfo.InvariantCulture) + " against " + sp.StreamTurn.ToString("0", CultureInfo.InvariantCulture) + " deg/s at a LED)" + (pace < 1 ? ", and it could go faster" : ""));
                        }
                    }
                    catch (Exception ex) { Fail(tag, ex.GetType().Name + ": " + ex.Message); }
                }
            }
        }
        // the slow and fast speeds are tried: none was, and nothing said so
        if (speedRuns < 20) Fail("program hues", "only " + speedRuns + " runs at a slow or a fast speed: HueVariants no longer makes them");
        Console.WriteLine("Program hues: " + (_fail == before ? "ok" : (_fail - before) + " failed") + " (" + runs + " runs, " + speedRuns + " at a slow or a fast speed, " + turning + " turn the colors, "
                          + paced + " at a pace, " + twoHues + " whose program has fewer than three hues)");
    }

    /// <summary>
    /// How many hues a compiled program's colorful steps hold (ProgramHues): steps as grey or as
    /// dark as HueWalk skips them are no hue, and two hues closer than 15 degrees are one.
    /// </summary>
    static int ProgramHueCount(DeviceProgram prog)
    {
        var hues = new List<double>();
        for (int i = 0; i < prog.CompiledSteps; i++)
        {
            ProgramStep s = prog.Steps[i];
            double h, sat, val;
            ColorMath.RgbToHsv(s.R, s.G, s.B, out h, out sat, out val);
            if (sat < 0.3 || val < 0.2) continue;
            bool known = false;
            foreach (double k in hues)
            {
                double d = Math.Abs(h - k) % 360;
                if (Math.Min(d, 360 - d) < 15) { known = true; break; }
            }
            if (!known) hues.Add(h);
        }
        return hues.Count;
    }

    /// <summary>
    /// The in-device programs against the stream, on a zone of each type. The classes go over every
    /// in-device program of the registry (IHardwareApproximation; an in-device effect is its own program, Render plays
    /// it), not over lists of effects made by hand - every class has members such a
    /// list had left out (Collide, Fireworks, Ripple and Plaid added their colors to the background, Juggle's dots never
    /// left a single light), and the run over all of them found more, named with each check:
    /// - the loop: for every effect whose pass is one loop at a LED (IsLoop; PassLoops checks that it is the stream's
    ///   loop), with its defaults, six hues, 24 colors and every number at both ends and at 0.13 of the way (LoopVariants),
    ///   the program's loop is the pass or a whole share of it (the program plays its loop a whole number of times in a
    ///   pass) within a tenth of the pass or a tick, or
    ///   longer only where the device cannot play it faster (MinLoop) - Spiral's ran four times as fast, Heartbeat's 60 bpm
    ///   at 75, and colors rounded one by one moved the loop by up to 28 %;
    /// - the brightest channel: the program's flashes as bright as the stream's (ProgramPeaks);
    /// - the colors over a background: stream and program stay between the background and the colors (ProgramBackgrounds);
    /// - a single light: the program swings as far as the stream (ProgramSingleLight), and
    ///   the effects whose pass carries a light across flash as often in both, there and on the bar swept up and down
    ///   (PassEffects, PassFlashes) - and Collision on a strip placed upright, its
    ///   program taking the LEDs as the stream lays them;
    /// - Oscilloscope: a flash every crossing of the trace (0.25 / speed s), or the device's floor; TV glow: the loop
    ///   follows Pace and at no Colorfulness every scene is a shade of white;
    /// - Aurora: the program as bright as the stream on average (within 15 %; it was 2.3 times);
    /// - Matrix rain, Fire and Stack on a strip: its LEDs are not all in step (every LED of the reference bar blinked as one);
    /// - Clock: the fades reach the hour and the minute color (a 30 s fade ended at a dark magenta).
    /// </summary>
    static void ProgramFollowsStream()
    {
        int before = _fail, loops = 0, programs = 0;
        List<ZoneInfo> other = ShapeZones();
        if (other == null) return;
        var zones = new List<ZoneInfo>();
        foreach (string id in ReferenceMachine.Ids) zones.Add(ReferenceMachine.Zone(id, LedsOf(id)));
        zones.Add(other[0]);   // the matrix
        // the reference zones of the list, not a second set of them
        ZoneInfo kb = zones.Find(delegate(ZoneInfo zi) { return zi.Id == ZoneIds.Keyboard; }), bar = zones.Find(delegate(ZoneInfo zi) { return zi.Id == ZoneIds.Bar; }),
                 logo = zones.Find(delegate(ZoneInfo zi) { return zi.Id == ZoneIds.Logo; });
        foreach (IEffect fx in EffectRegistry.All)
        {
            var ap = fx as IHardwareApproximation;
            if (ap == null || fx is HardwareEffectBase) continue;   // an in-device effect is its own program: Render plays it
            programs++;
            var cl = fx as ICycleLength;
            if (cl != null)
                foreach (ZoneInfo zone in zones)
                {
                    if (!Capabilities.Fits(fx, zone, AllCaps)) continue;
                    foreach (KeyValuePair<string, Dictionary<string, object>> v in LoopVariants(fx))
                    {
                        string tag = fx.Id + " [" + zone.Id + "] " + v.Key;
                        try
                        {
                            if (!IsLoop(fx, zone, v.Value)) continue;
                            var p = new EffectParams(EffectParams.WithDefaults(v.Value, fx.Params));
                            double pass = cl.CycleSeconds(p, zone);
                            DeviceProgram prog = ap.Approximate(p, zone.Leds, zone, ProgramLimits.Model);
                            prog.FitTo(ProgramLimits.Model); prog.Compile();
                            loops++;
                            string why = LoopProblem(fx, prog, pass, v.Value);
                            if (why != null) Fail(tag, why);
                        }
                        catch (Exception ex) { Fail(tag, "loop: " + ex.GetType().Name + ": " + ex.Message); }
                    }
                }
            foreach (ZoneInfo zone in new[] { kb, bar, logo })
                if (Capabilities.Fits(fx, zone, AllCaps)) ProgramPeaks(fx, zone);
            if (HasBackground(fx)) ProgramBackgrounds(fx, zones);
            // (the System effects show the machine: on a single light the Clock turns over the day, far longer than a program
            // can be - 655 s -, and its program stands in with an hour pulse, ClockEffect.Approximate)
            if (fx.Category != "System")
                foreach (ZoneInfo zone in new[] { logo, other[3] })   // the reference logo and a package's point
                    if (Capabilities.Fits(fx, zone, AllCaps)) ProgramSingleLight(fx, zone);
            // (Snake's single-light program) its pulse is the board of two cells':
            // with Columns 20 the light sees the body pass and the board's dark between, and so must the program
            if (fx.Id == "snake")
                foreach (ZoneInfo zone in new[] { logo, other[3] })
                    ProgramSingleLight(fx, zone, With(new Dictionary<string, object>(), "columns", 20.0), fx.Id + " [" + zone.Id + "] columns = 20");
            // the reference bar swept up and down: its LEDs all at one place along the axis, each
            // passed as a single light is
            if (Array.IndexOf(PassEffects, fx.Id) >= 0)
                PassFlashes(fx, bar, fx.Id == "sweep" ? With(new Dictionary<string, object>(), "direction", "top-bottom") : With(new Dictionary<string, object>(), "axis", "y"), fx.Id + " [" + bar.Id + "] up and down");
        }
        // Collision's program on a strip placed upright takes its LEDs as
        // the stream lays them (SceneKit.SceneLeds: a row along the strip, its height the middle): swept up and down they are
        // at one place - the loop of a pass, and as many flashes as the stream -, swept across they run along it - a travel
        // time's loop (2.08 s at the default 2 s). The zone's own places gave the two the other way round
        {
            ZoneInfo upright = UprightStrip(20);
            PassFlashes(EffectRegistry.Get("collide"), upright, With(new Dictionary<string, object>(), "axis", "y"), "collide [upright strip of 20] up and down");
            DeviceProgram across = Program("collide", upright, "axis", "x");
            if (across.PeriodSeconds > 3.0)
                Fail("collide [upright strip of 20] across", "the device's loop is " + across.PeriodSeconds.ToString("0.00", Invariant) + " s, a pass: the stream runs its pulses along the strip there (a travel time's loop, 2.08 s)");
        }
        // Oscilloscope: a flash and its gap every crossing of the trace
        foreach (double speed in new[] { 0.1, 0.3, 1.0 })
        {
            DeviceProgram osc = Program("sinewave", bar, "speed", speed);
            double crossing = osc.PeriodSeconds / (osc.Steps.Count / 2);
            double off = Math.Max(0.1 * 0.25 / speed, DeviceProgram.TickSeconds);
            if (Math.Abs(crossing - 0.25 / speed) > off && !(crossing > 0.25 / speed && MinLoop(osc) / (osc.Steps.Count / 2) > 0.25 / speed + off))
                Fail("sinewave [bar] speed " + Inv(speed), "a flash every " + crossing.ToString("0.00", CultureInfo.InvariantCulture) + " s on the device, a crossing every " + (0.25 / speed).ToString("0.00", CultureInfo.InvariantCulture) + " s in the stream");
        }
        // Color wipe: one front at a time on the device - along a strip at most two colors of the list at any moment (the
        // one wiping in and the one under it), where the old program's wave laid every color on it at once as stripes
        {
            DeviceProgram wipe = Program("wipe", bar, null, 0);
            var list = new List<int[]>();
            foreach (string hex in new[] { "#ff0040", "#ff9000", "#00c8ff", "#8000ff" }) list.Add(EffectParams.ParseHex(hex));
            var px = new byte[3];
            for (int s = 0; s < 20; s++)
            {
                double t = wipe.PeriodSeconds * s / 20.0;
                var seen = new HashSet<int>();
                foreach (LedPoint l in bar.Leds)
                {
                    wipe.Evaluate(t, wipe.PhaseSecondsFor(l), px, 0);
                    int nearest = 0, best = int.MaxValue;
                    for (int k = 0; k < list.Count; k++) { int d = Math.Abs(px[0] - list[k][0]) + Math.Abs(px[1] - list[k][1]) + Math.Abs(px[2] - list[k][2]); if (d < best) { best = d; nearest = k; } }
                    seen.Add(nearest);
                }
                if (seen.Count > 2) { Fail("wipe [bar]", "at " + t.ToString("0.00", CultureInfo.InvariantCulture) + " s the device shows " + seen.Count + " of the colors along the strip at once (one front shows two)"); break; }
            }
        }
        // TV glow: its pace and its colorfulness
        double tvSlow = Program("tvGlow", bar, "pace", 0.6).PeriodSeconds, tvFast = Program("tvGlow", bar, "pace", 2.4).PeriodSeconds;
        if (Math.Abs(tvSlow / tvFast - 4) > 0.5) Fail("tvGlow [bar]", "the loop at pace 0.6 is " + tvSlow.ToString("0.00", CultureInfo.InvariantCulture) + " s, at 2.4 " + tvFast.ToString("0.00", CultureInfo.InvariantCulture) + " s (want four times as long)");
        foreach (ProgramStep s in Program("tvGlow", bar, "saturation", 0.0).Steps)
            if (Math.Max(Math.Abs(s.R - s.G), Math.Max(Math.Abs(s.G - s.B), Math.Abs(s.R - s.B))) > 1) { Fail("tvGlow [bar] no colorfulness", "a scene of " + s.R + "," + s.G + "," + s.B + " is not a shade of white"); break; }
        // Aurora: as bright on average - within 15 % over the LEDs of a zone, within 30 % on a single light, whose one
        // LED sees the two color waves and the shimmer move together (they share a term), not their average
        foreach (ZoneInfo zone in new[] { kb, bar, logo, other[0] })
            foreach (KeyValuePair<string, Dictionary<string, object>> v in new[] { Variant("defaults", null), Variant("no base glow", With(new Dictionary<string, object>(), "floor", 0.0)), Variant("even", With(new Dictionary<string, object>(), "topBright", false)) })
            {
                double s, q;
                MeanLevels(EffectRegistry.Get("aurora"), zone, v.Value, 90, out s, out q);
                if (Math.Abs(q - s) > (zone.Leds.Length == 1 ? 0.3 : 0.15) * s) Fail("aurora [" + zone.Id + "] " + v.Key, "the device's program is " + (q / s).ToString("0.00", CultureInfo.InvariantCulture) + " times as bright as the stream on average");
            }
        // on a strip the LEDs are not all in step
        foreach (string id in new[] { "matrixRain", "fire", "stack" })
        {
            DeviceProgram prog = Program(id, bar, null, 0);
            var phases = new HashSet<double>();
            foreach (LedPoint l in bar.Leds) phases.Add(Math.Round(prog.PhaseSecondsFor(l), 6));
            if (phases.Count < bar.Leds.Length / 2) Fail(id + " [bar]", "only " + phases.Count + " phases over the strip's " + bar.Leds.Length + " LEDs");
        }
        // Clock: its fades reach the colors
        {
            DeviceProgram clock = Program("clock", kb, null, 0);
            var px = new byte[3];
            int[] want = EffectParams.ParseHex("#ffa000"), from = EffectParams.ParseHex("#ff0030");
            double half = 0;
            for (int i = 0; i < clock.CompiledSteps && half < 29; i++) half += clock.StepUnits(i) * DeviceProgram.UnitSeconds;
            clock.Evaluate(half, 0, px, 0);
            if (Math.Abs(px[0] - want[0]) > 1 || Math.Abs(px[1] - want[1]) > 1 || Math.Abs(px[2] - want[2]) > 1) Fail("clock", "the fade to the hour color ends at " + px[0] + "," + px[1] + "," + px[2] + " (want 255,160,0)");
            clock.Evaluate(clock.PeriodSeconds - 1e-6, 0, px, 0);
            if (Math.Abs(px[0] - from[0]) > 1 || Math.Abs(px[1] - from[1]) > 1 || Math.Abs(px[2] - from[2]) > 1) Fail("clock", "the fade back ends at " + px[0] + "," + px[1] + "," + px[2] + " (want the minute color 255,0,48)");
        }
        Console.WriteLine("Programs follow the stream: " + (_fail == before ? "ok" : (_fail - before) + " failed") + " (" + programs + " programs, " + loops + " loops)");
    }

    /// <summary>
    /// null when a compiled program's loop follows a pass that is one loop of the stream (else what is
    /// wrong): the loop is the pass or a whole share of it - the program plays it a whole number of times in a pass (a
    /// bouncing Comet's program is one way across, its pass there and back) - within a tenth of the pass or a tick; or it
    /// is longer than that share only where the device cannot play the share (MinLoop: every step as short as it reaches
    /// its color), or it is as long as a program can be (655 s: a Focus timer's pass is longer); or the program uses all its
    /// steps and still holds fewer of the colors than the list gives (Chase keeps eight, two steps each): it plays as many
    /// as it can, not the stream's loop. Welcome sweep's loop is the device's own (its pass times the longest wave over
    /// the zone's wave units - its "gap" says the device's pause cannot be set): it follows no stream loop. Over the whole
    /// registry Comet with a long tail or no glow and Scanner with a narrow or a wide eye played 2.24
    /// to 2.40 s for 2, Car welcome lights with no rest 6.24 s for 5.15, Checkerboard at its slowest 17.92 s for 20 and
    /// Sunrise's shortest day 4.48 s for 4.
    /// </summary>
    static string LoopProblem(IEffect fx, DeviceProgram prog, double pass, Dictionary<string, object> prm)
    {
        if (fx.Id == "welcomeSweep") return null;
        double played = prog.PeriodSeconds;
        double off = Math.Max(0.1 * pass, DeviceProgram.TickSeconds);
        int times = Math.Max(1, (int)Math.Round(pass / played));   // the program's loops in a pass
        if (Math.Abs(times * played - pass) <= off) return null;
        int share = Math.Max(1, (int)Math.Ceiling(pass / played - 1e-9));   // the largest share of the pass the loop is longer than
        if (played > pass / share && MinLoop(prog) > pass / share + off / share) return null;
        if (prog.TotalUnits >= DeviceProgram.MaxLoopUnits) return null;
        if (prog.Steps.Count >= DeviceProgram.MaxSteps && StepColors(prog) < ListColors(prm)) return null;
        return "the device's loop is " + played.ToString("0.00", Invariant) + " s, the stream's " + pass.ToString("0.00", Invariant) + " s" + (times > 1 ? " (" + times + " of the device's loops)" : "")
               + (played > pass / times ? ", and it could go faster" : "");
    }

    /// <summary>
    /// The in-device programs that play a color list's gradient - or the hue circle - over a loop
    /// their speed sets. At every speed, the highest too, each loops at its round within a tick of the device (160 ms):
    /// where the loop is too fast for every color to be reached, fewer of them play, spread evenly over the list
    /// (EffectSupport.ThinLoop, AddHueLoop). Chevron's six default hues at speed 5 played in 1.92 s where the stream loops
    /// in 0.6 s. The round (ListRound): the pass, or the one the program stands for - Aurora's first color wave (its
    /// program plays one or two rounds), Plasma's hue loop of 8 s at speed 1, Snake's body passing and the board.
    /// </summary>
    static readonly string[] ListLoops = { "aurora", "chevron", "gradientScroll", "pinwheel", "plasma", "radial", "rainbowWave", "snake", "spiral", "textScroll" };

    /// <summary>
    /// The in-device programs of a color list that play a color an event - a dot, a launch, a
    /// ring, a wipe -, each at the device's floor, which fewer colors would not bring sooner: they are not thinned
    /// (ListLoopsKeepPace holds that every program of a color list is either here or on ListLoops).
    /// </summary>
    static readonly Dictionary<string, string> ListEvents = new Dictionary<string, string>
    {
        { "cascade", "a run down the rows in each color: its flash, its fade and the rest" },
        { "comet", "a comet of each color passing a LED: its head, its trail and the dark after it" },
        { "fire", "the flames' heats in turn: the colors of one's own are a scale from cool to hot" },
        { "fireflies", "a firefly of each color glowing, and the dark after it" },
        { "matrixRain", "a drop of each color falling: its head, its tail and the dark after it" },
        { "scanner", "a crossing of the eye in each color: the eye, its glow and the dark after it" },
        { "strobe", "a flash of each color and the gap after it" },
        { "sweep", "a pass of the band in each color, and the rest after it" },
        { "chase", "a dot of each color and the dark gap after it at a LED: the dots pass a LED at the pace of one dot and its gap, whatever the colors" },
        { "confetti", "a piece of each color and the dark after it" },
        { "dissolve", "the whole device dissolving into each color: a step of 0.3 s at the least, two ticks - what any color needs" },
        { "equalizer", "a kick in the list's top color falling through its middle one: no loop through the list" },
        { "eyes", "a pair of eyes of each color opening, blinking and closing: a second at the least" },
        { "fireworks", "a launch of each color and the night after it" },
        { "glitch", "a glitch of each color: back to the color, a calm and the break" },
        { "juggle", "a dot of each color passing a LED, lit and then dark" },
        { "mosaic", "a tile fading to each color" },
        { "ripple", "a ring of each color: its flash, its fade and the rest" },
        { "sinewave", "a flash of each color and its gap at each crossing of the trace" },
        { "stack", "a block of each color landing" },
        { "starlight", "a star of each color twinkling, and the dark sky after it" },
        { "wipe", "a wipe of each color over the one before" }
    };

    /// <summary>The round a program of ListLoops is held to (ListLoopsKeepPace), with these settings on this zone.</summary>
    static double ListRound(IEffect fx, EffectParams p, ZoneInfo z)
    {
        double speed = p.Num("speed", 1.0);
        switch (fx.Id)
        {
            case "aurora": return 2 * Math.PI / (0.7 * speed);                                   // its first color wave (AuroraEffect.Approximate)
            case "plasma": return 8.0 / speed;                                                   // its hue loop (PlasmaEffect.Approximate)
            case "snake": return 2.4 * Math.Max(2, p.Num("length", 10)) / (6.0 * speed);          // the body passing, then the board (1.4 of it)
            default: return ((ICycleLength)fx).CycleSeconds(p, z);
        }
    }

    /// <summary>The programs of ListLoops keep their round at every speed; every program of a color list is classed.</summary>
    static void ListLoopsKeepPace()
    {
        int before = _fail, runs = 0;
        foreach (IEffect fx in EffectRegistry.All)
        {
            if (!(fx is IHardwareApproximation) || fx is HardwareEffectBase) continue;   // an in-device effect is its own program: Render plays it
            bool list = false;
            foreach (ParamSpec s in fx.Params) if (s.Type == ParamType.ColorList) list = true;
            if (list && Array.IndexOf(ListLoops, fx.Id) < 0 && !ListEvents.ContainsKey(fx.Id))
                Fail(fx.Id, "an in-device program of a color list that is neither held to the stream's pace (ListLoops) nor named for playing a color an event (ListEvents)");
        }
        foreach (string id in ListLoops)
        {
            IEffect fx = EffectRegistry.Get(id);
            if (fx == null) { Fail(id, "is on ListLoops, but there is no such effect"); continue; }
            ParamSpec speed = SpecOf(fx, "speed"), colors = null;
            foreach (ParamSpec s in fx.Params) if (s.Type == ParamType.ColorList) colors = s;
            var lists = new List<string[]> { null };
            if (colors != null) { lists.Add(EffectSupport.RainbowSix); lists.Add(ManyColors); }
            foreach (ZoneInfo z in new[] { ReferenceMachine.Keyboard, ReferenceMachine.Bar })
            {
                if (!Capabilities.Fits(fx, z, AllCaps)) continue;
                foreach (string[] l in lists)
                    for (int i = 0; i <= 8; i++)
                    {
                        double s = speed.Min + (speed.Max - speed.Min) * i / 8;
                        var prm = new Dictionary<string, object>(); prm["speed"] = s;
                        if (l != null) prm[colors.Key] = l;
                        var p = new EffectParams(EffectParams.WithDefaults(prm, fx.Params));
                        DeviceProgram prog = ((IHardwareApproximation)fx).Approximate(p, z.Leds, z, ProgramLimits.Model);
                        prog.FitTo(ProgramLimits.Model); prog.Compile();
                        double round = ListRound(fx, p, z), played = prog.PeriodSeconds;
                        // one round a loop - Aurora's program plays an odd palette twice round, bright and dim in turn
                        int rounds = id == "aurora" ? Math.Max(1, Math.Min(2, (int)Math.Round(played / round))) : 1;
                        runs++;
                        if (Math.Abs(played - rounds * round) > DeviceProgram.TickSeconds + 1e-9)
                            Fail(id + " [" + z.Id + "]", "at speed " + s.ToString("0.###", Invariant) + (l == null ? " with its defaults" : " with " + l.Length + " colors") + " the device loops in " + played.ToString("0.00", Invariant)
                                 + " s where its round is " + round.ToString("0.00", Invariant) + " s" + (rounds > 1 ? " (" + rounds + " rounds)" : "") + ": more than a tick off the stream's pace");
                    }
            }
        }
        // the speed changes how many colors play, never how many loops lie across the keyboard: Chevron and Spiral
        // measured the room by the colors left, so a fast device showed more bands than a slow one, and than the stream
        foreach (string id in new[] { "chevron", "spiral" })
        {
            IEffect fx = EffectRegistry.Get(id); var loops = new List<double>();
            foreach (double s in new[] { 1.0, 5.0 })
            {
                var p = new EffectParams(EffectParams.WithDefaults(With(With(With(new Dictionary<string, object>(), "speed", s), "bands", 4.0), "twist", 4.0), fx.Params));
                loops.Add(((IHardwareApproximation)fx).Approximate(p, ReferenceMachine.Keyboard.Leds, ReferenceMachine.Keyboard, ProgramLimits.Model).Wave.Repeats);
            }
            if (Math.Abs(loops[0] - loops[1]) > 1e-6) Fail(id, "the device shows " + loops[0].ToString("0.00", Invariant) + " loops across the keyboard at speed 1 and " + loops[1].ToString("0.00", Invariant) + " at speed 5");
        }
        Console.WriteLine("Color lists at a speed: " + (_fail == before ? "ok" : (_fail - before) + " failed") + " (" + runs + " programs, " + ListLoops.Length + " effects held to their round, " + ListEvents.Count + " play a color an event)");
    }

    /// <summary>The different colors of a program's steps.</summary>
    static int StepColors(DeviceProgram prog)
    {
        var seen = new HashSet<int>();
        foreach (ProgramStep s in prog.Steps) seen.Add((s.R << 16) | (s.G << 8) | s.B);
        return seen.Count;
    }

    /// <summary>The colors of the longest color list among these settings (0 without one).</summary>
    static int ListColors(Dictionary<string, object> prm)
    {
        int most = 0;
        if (prm != null) foreach (object v in prm.Values) { var list = v as string[]; if (list != null) most = Math.Max(most, list.Length); }
        return most;
    }

    /// <summary>
    /// The brightest channel of the program against the stream's at a typical LED (ProgramFollowsStream, Peaks): the
    /// program's flashes at least three quarters as bright (a program may keep a flash a little lower, Ripple's rings at
    /// 0.8); one-tick flashes peaked at half (Strobe 127 of 255, Chase 127, Confetti 127 of 236, Heartbeat 148, Lightning
    /// 139), Starlight's stars at 0.55 of their level and Aurora's colors at the shimmer's mean.
    /// </summary>
    static void ProgramPeaks(IEffect fx, ZoneInfo zone)
    {
        try
        {
            int s, q;
            Peaks(fx, zone, 20, out s, out q);
            if (q < 0.75 * s) Fail(fx.Id + " [" + zone.Id + "]", "the device's program peaks at " + q + ", the stream at " + s + " (the brightest channel)");
        }
        catch (Exception ex) { Fail(fx.Id + " [" + zone.Id + "]", "peaks: " + ex.GetType().Name + ": " + ex.Message); }
    }

    /// <summary>The effect has a background color setting (EffectSupport.Background: "bg").</summary>
    static bool HasBackground(IEffect fx)
    {
        foreach (ParamSpec spec in fx.Params) if (spec.Key == "bg" && spec.Type == ParamType.Color) return true;
        return false;
    }

    /// <summary>
    /// The colors over a background (ProgramFollowsStream): with a grey background (#303030), every
    /// color list of two colors (#a02000, #20a000) and every other color #a02000, on every zone the effect fits, the
    /// stream (10 s) and every step of the program stay between the background and the effect's own light in every
    /// channel - no lower than the least of the background and the colors, no higher than the most of the background, the
    /// colors and what the same LED shows at the same moment over a black background (the light an effect makes of its
    /// colors by design: Plaid's crossing stripes add up to a third color; the program: the most of that over the run).
    /// A color added to the background went past all of them - on white every piece of confetti vanished - where the
    /// device's program played the plain color (Comet, Confetti, Juggle; Collide, Fireworks, Ripple and Plaid at
    /// first), crossing streaks moved the background on beyond their color (Warp), and a color scaled down on its own
    /// dipped below the background: program steps (Comet's tail, Ripple's rings, Scanner's, Car welcome's, Fireflies'
    /// and Warp's glows) and the Clock's scale glow.
    /// </summary>
    static void ProgramBackgrounds(IEffect fx, List<ZoneInfo> zones)
    {
        var prm = new Dictionary<string, object>(); prm["bg"] = "#303030";
        foreach (ParamSpec spec in fx.Params) { if (spec.Type == ParamType.ColorList) prm[spec.Key] = new[] { "#a02000", "#20a000" }; else if (spec.Type == ParamType.Color && spec.Key != "bg") prm[spec.Key] = "#a02000"; }
        var black = new Dictionary<string, object>(prm); black["bg"] = "#000000";
        foreach (ZoneInfo zone in zones)
        {
            if (!Capabilities.Fits(fx, zone, AllCaps)) continue;
            string where = null;
            try
            {
                int[] lo = { 0x20, 0x20, 0x00 }, hi = { 0xa0, 0xa0, 0x30 };   // per channel the least and the most of the background and the colors
                List<byte[]> own = Frames(fx, zone, black, 300), shown = Frames(fx, zone, prm, 300);
                int[] most = (int[])hi.Clone();
                for (int f = 0; f < shown.Count && where == null; f++)
                    for (int i = 0; i < shown[f].Length && where == null; i++)
                    {
                        int top = Math.Max(hi[i % 3], own[f][i]);
                        most[i % 3] = Math.Max(most[i % 3], top);
                        if (shown[f][i] < lo[i % 3] || shown[f][i] > top)
                            where = "the stream's LED " + (i / 3) + " at " + (f / 30.0).ToString("0.00", CultureInfo.InvariantCulture) + " s has " + shown[f][i] + " in channel " + (i % 3) + " (" + lo[i % 3] + ".." + top + ")";
                    }
                var p = new EffectParams(EffectParams.WithDefaults(prm, fx.Params));
                foreach (ProgramStep s in ((IHardwareApproximation)fx).Approximate(p, zone.Leds, zone, ProgramLimits.Model).Steps)
                    if (where == null && (s.R < lo[0] || s.R > most[0] || s.G < lo[1] || s.G > most[1] || s.B < lo[2] || s.B > most[2])) where = "a step of the device's program is " + s.R + "," + s.G + "," + s.B;
            }
            catch (Exception ex) { where = ex.GetType().Name + ": " + ex.Message; }
            if (where != null) Fail(fx.Id + " [" + zone.Id + "] on #303030", where + " - outside the background and the effect's own light");
        }
    }

    /// <summary>An effect's frames on a zone with these settings (30 a second, the state going on, a fixed seed): each a copy.</summary>
    static List<byte[]> Frames(IEffect fx, ZoneInfo zone, Dictionary<string, object> prm, int count)
    {
        RenderContext ctx = NewCtx(zone, zone.Leds, new EffectParams(EffectParams.WithDefaults(prm, fx.Params)), 5);
        var frames = new List<byte[]>(count);
        for (int f = 0; f < count; f++)
        {
            ctx.T = f / 30.0; ctx.Dt = f == 0 ? 0 : 1 / 30.0;
            Array.Clear(ctx.Rgb, 0, ctx.Rgb.Length);
            fx.Render(ctx);
            frames.Add((byte[])ctx.Rgb.Clone());
        }
        return frames;
    }

    /// <summary>
    /// A single light (ProgramFollowsStream): the program flashes where the stream flashes and glows
    /// where it glows. With its defaults, the swing of the brightest channel - between its ends about the 2nd and the 98th
    /// percentile (Edge), so a rare spark of a random effect is not taken for its look - over 40 s of the stream (30
    /// frames a second, the state going on, SingleLightSeeds seeds) and over the program's loop: the larger may be at most
    /// twice the smaller, or 64 levels more.
    /// Comet's head never left its one light (a steady light, where the device flashed every pass), and Juggle's dots did
    /// not either; Aurora's and Helix's programs glowed where the stream swung, Candle's and Glitch's dipped far deeper
    /// than the stream, and Lava's and Hyperspace's flashed where the stream glows.
    /// And the effects of PassEffects flash as often in the stream as in the program (PassFlashes).
    /// </summary>
    static void ProgramSingleLight(IEffect fx, ZoneInfo zone) { ProgramSingleLight(fx, zone, null, fx.Id + " [" + zone.Id + "]"); }

    /// <summary>ProgramSingleLight with settings of its own over the defaults (prm; null = none), its lines named tag.</summary>
    static void ProgramSingleLight(IEffect fx, ZoneInfo zone, Dictionary<string, object> prm, string tag)
    {
        try
        {
            var p = new EffectParams(EffectParams.WithDefaults(prm, fx.Params));
            DeviceProgram prog = ((IHardwareApproximation)fx).Approximate(p, zone.Leds, zone, ProgramLimits.Model);
            prog.FitTo(ProgramLimits.Model); prog.Compile();
            var s = new List<int>();
            for (int seed = 1; seed <= SingleLightSeeds; seed++)
            {
                RenderContext ctx = NewCtx(zone, zone.Leds, p, seed);
                for (int f = 0; f < 1200; f++)
                {
                    ctx.T = f / 30.0; ctx.Dt = f == 0 ? 0 : 1 / 30.0;
                    Array.Clear(ctx.Rgb, 0, ctx.Rgb.Length);
                    fx.Render(ctx);
                    s.Add(Math.Max(ctx.Rgb[0], Math.Max(ctx.Rgb[1], ctx.Rgb[2])));
                }
            }
            var q = new List<int>();
            var px = new byte[3];
            for (int k = 0; k < 960; k++)
            {
                prog.Evaluate(prog.PeriodSeconds * k / 960.0, prog.PhaseSecondsFor(zone.Leds[0]), px, 0);
                q.Add(Math.Max(px[0], Math.Max(px[1], px[2])));
            }
            int sLow = Edge(s, false), sHigh = Edge(s, true), qLow = Edge(q, false), qHigh = Edge(q, true);
            int stream = sHigh - sLow, program = qHigh - qLow;
            int more = Math.Max(stream, program), less = Math.Min(stream, program);
            if (more > 2 * less && more - less > 64)
                Fail(tag, "on a single light the stream swings " + stream + " levels (" + sLow + ".." + sHigh + "), the device's program " + program + " (" + qLow + ".." + qHigh + ")");
            if (Array.IndexOf(PassEffects, fx.Id) >= 0) PassFlashes(fx, zone, prm, tag);
        }
        catch (Exception ex) { Fail(tag, "single light: " + ex.GetType().Name + ": " + ex.Message); }
    }

    /// <summary>
    /// The effects whose pass carries a light across the zone - and back where it bounces -
    /// that a single light sees go by: their stream and their device's program flash there as often (PassFlashes).
    /// </summary>
    static readonly string[] PassEffects = { "comet", "scanner", "sweep", "collide" };

    /// <summary>
    /// A single light - or a strip swept across its height, every LED at one place along the
    /// axis - flashes as often in the stream as in the device's program: over 40 s at 30 frames a second, the times the
    /// brightest channel of the first LED rises through the middle of its swing (Edge's low and high ends), the stream's
    /// from the layer's start and the program's from its loop's; the more at most one and a half times the fewer, or two
    /// more, and at least three of each. ProgramSingleLight compared the swing alone, and a light that flashed fully
    /// half as often passed: Scanner's eye on its own place passed the reference logo at one turn only, once a
    /// there-and-back (every 4 s at speed 1, its program every 2 s), and Collision's program, bouncing back, flashed every
    /// 2.08 s where the stream's pulses meet there every 4 s (measured: 10 and 20, 10 and 19 flashes in 40 s).
    /// </summary>
    static void PassFlashes(IEffect fx, ZoneInfo zone, Dictionary<string, object> prm, string tag)
    {
        try
        {
            var p = new EffectParams(EffectParams.WithDefaults(prm, fx.Params));
            DeviceProgram prog = ((IHardwareApproximation)fx).Approximate(p, zone.Leds, zone, ProgramLimits.Model);
            prog.FitTo(ProgramLimits.Model); prog.Compile();
            RenderContext ctx = NewCtx(zone, zone.Leds, p, 1);
            double phase = prog.PhaseSecondsFor(zone.Leds[0]);
            var s = new List<int>(); var q = new List<int>();
            var px = new byte[3];
            for (int f = 0; f < 1200; f++)
            {
                ctx.T = f / 30.0; ctx.Dt = f == 0 ? 0 : 1 / 30.0;
                Array.Clear(ctx.Rgb, 0, ctx.Rgb.Length);
                fx.Render(ctx);
                s.Add(Math.Max(ctx.Rgb[0], Math.Max(ctx.Rgb[1], ctx.Rgb[2])));
                prog.Evaluate(f / 30.0, phase, px, 0);
                q.Add(Math.Max(px[0], Math.Max(px[1], px[2])));
            }
            int streamFlashes = Rises(s), programFlashes = Rises(q);
            int more = Math.Max(streamFlashes, programFlashes), less = Math.Min(streamFlashes, programFlashes);
            if (less < 3 || (more > 1.5 * less && more - less > 2))
                Fail(tag, "in 40 s the stream flashes " + streamFlashes + " times, the device's program " + programFlashes + " (as often within a half, and three times at least)");
        }
        catch (Exception ex) { Fail(tag, "flashes: " + ex.GetType().Name + ": " + ex.Message); }
    }

    /// <summary>How often levels rise through the middle of their swing (Edge's low and high ends): PassFlashes' count.</summary>
    static int Rises(List<int> levels)
    {
        int mid = (Edge(new List<int>(levels), false) + Edge(new List<int>(levels), true)) / 2, rises = 0;   // (Edge sorts the list it is given)
        for (int k = 1; k < levels.Count; k++) if (levels[k - 1] < mid && levels[k] >= mid) rises++;
        return rises;
    }

    /// <summary>
    /// The seeds of a single light's stream (ProgramSingleLight), 40 s each. Three
    /// were too few for a random effect: Glitch's black-outs are 2.08 % of its time on a single light (measured over 128
    /// seeds), so the 2nd percentile of three seeds' frames fell anywhere from 0 to 143 (measured on disjoint groups of
    /// three) and the check passed or failed on how the effect happened to draw its random numbers.
    /// </summary>
    const int SingleLightSeeds = 12;

    /// <summary>
    /// The low (or high) end of a single light's levels: the mean of the 1st, 2nd and 3rd percentiles (97th, 98th, 99th).
    /// One percentile is a step where an effect spends about that share of its time at a level: Glitch's black-outs
    /// (2.08 %) put its 2nd percentile at 0 or at about 110, the whole swing of the check, on a sampling difference.
    /// </summary>
    static int Edge(List<int> values, bool high)
    {
        double sum = 0;
        for (int k = 1; k <= 3; k++) sum += Percentile(values, high ? 1 - k / 100.0 : k / 100.0);
        return (int)Math.Round(sum / 3);
    }

    /// <summary>The value below which this share of the values lie (the list is sorted).</summary>
    static int Percentile(List<int> values, double share)
    {
        values.Sort();
        return values[(int)Math.Round(share * (values.Count - 1))];
    }

    /// <summary>The settings a program's loop is compared with its pass in (ProgramFollowsStream): the defaults, each color list as six hues and as 24 colors, every number at both ends and at 0.13 of the way.</summary>
    static List<KeyValuePair<string, Dictionary<string, object>>> LoopVariants(IEffect fx)
    {
        var list = new List<KeyValuePair<string, Dictionary<string, object>>>();
        Dictionary<string, object> def = EffectParams.Defaults(fx.Params);
        list.Add(Variant("defaults", def));
        foreach (ParamSpec spec in fx.Params)
        {
            if (spec.Type == ParamType.ColorList)
            {
                list.Add(Variant("six hues " + spec.Key, With(def, spec.Key, EffectSupport.RainbowSix)));
                list.Add(Variant("24 colors " + spec.Key, With(def, spec.Key, ManyColors)));   // (16 play: each rounded to a tick on its own, the loop was 28 % off)
            }
            else if (spec.Type == ParamType.Number)
            {
                list.Add(Variant("min " + spec.Key, With(def, spec.Key, spec.Min))); list.Add(Variant("max " + spec.Key, With(def, spec.Key, spec.Max)));
                list.Add(Variant("0.13 of " + spec.Key, With(def, spec.Key, spec.Min + 0.13 * (spec.Max - spec.Min))));   // (Heartbeat: 41 bpm, where its loop was 15 % short)
            }
        }
        return list;
    }

    /// <summary>An effect's program on a zone with its defaults and one setting (key may be null), fitted to the model and compiled.</summary>
    static DeviceProgram Program(string id, ZoneInfo zone, string key, object value) { return Program(id, zone, key, value, ProgramLimits.Model); }

    /// <summary>The same for a device with these limits.</summary>
    static DeviceProgram Program(string id, ZoneInfo zone, string key, object value, ProgramLimits limits)
    {
        IEffect fx = EffectRegistry.Get(id);
        var prm = new Dictionary<string, object>(); if (key != null) prm[key] = value;
        var p = new EffectParams(EffectParams.WithDefaults(prm, fx.Params));
        DeviceProgram prog = ((IHardwareApproximation)fx).Approximate(p, zone.Leds, zone, limits);
        prog.FitTo(limits); prog.Compile();
        return prog;
    }

    /// <summary>
    /// The brightest channel at a typical LED: every LED's brightest moment, the stream's over `seconds` (60 frames a
    /// second, the state going on) and the program's over its loop (the defaults; 240 moments of the loop at every LED),
    /// the median of them over the LEDs. It was the brightest of any LED: a stream brighter
    /// in some rows than in others by design (Aurora's "Brighter at top") was held against the one program every row
    /// plays, which can only be the zone's typical LED.
    /// </summary>
    static void Peaks(IEffect fx, ZoneInfo zone, double seconds, out int stream, out int program)
    {
        var p = new EffectParams(EffectParams.WithDefaults(null, fx.Params));
        DeviceProgram prog = ((IHardwareApproximation)fx).Approximate(p, zone.Leds, zone, ProgramLimits.Model);
        prog.FitTo(ProgramLimits.Model); prog.Compile();
        RenderContext ctx = NewCtx(zone, zone.Leds, p, 1234);
        int n = zone.Leds.Length;
        var s = new int[n]; var q = new int[n];
        for (int f = 0; f < seconds * 60; f++)
        {
            ctx.T = f / 60.0; ctx.Dt = f == 0 ? 0 : 1 / 60.0;
            Array.Clear(ctx.Rgb, 0, ctx.Rgb.Length);
            fx.Render(ctx);
            for (int i = 0; i < n; i++) s[i] = Math.Max(s[i], Math.Max(ctx.Rgb[i * 3], Math.Max(ctx.Rgb[i * 3 + 1], ctx.Rgb[i * 3 + 2])));
        }
        var px = new byte[3];
        for (int k = 0; k < 240; k++)
            for (int i = 0; i < n; i++)
            {
                prog.Evaluate(prog.PeriodSeconds * k / 240.0, prog.PhaseSecondsFor(zone.Leds[i]), px, 0);
                q[i] = Math.Max(q[i], Math.Max(px[0], Math.Max(px[1], px[2])));
            }
        stream = Percentile(new List<int>(s), 0.5);
        program = Percentile(new List<int>(q), 0.5);
    }

    /// <summary>The mean of the brightest channel over every LED for `seconds` (10 frames a second): the stream's and the program's, 0..1.</summary>
    static void MeanLevels(IEffect fx, ZoneInfo zone, Dictionary<string, object> prm, double seconds, out double stream, out double program)
    {
        var p = new EffectParams(EffectParams.WithDefaults(prm, fx.Params));
        DeviceProgram prog = ((IHardwareApproximation)fx).Approximate(p, zone.Leds, zone, ProgramLimits.Model);
        prog.FitTo(ProgramLimits.Model); prog.Compile();
        RenderContext ctx = NewCtx(zone, zone.Leds, p, 1234);
        var px = new byte[3];
        double s = 0, q = 0; int n = 0;
        for (int f = 0; f < seconds * 10; f++)
        {
            ctx.T = f / 10.0; ctx.Dt = f == 0 ? 0 : 1 / 10.0;
            Array.Clear(ctx.Rgb, 0, ctx.Rgb.Length);
            fx.Render(ctx);
            for (int i = 0; i < zone.Leds.Length; i++)
            {
                s += Math.Max(ctx.Rgb[i * 3], Math.Max(ctx.Rgb[i * 3 + 1], ctx.Rgb[i * 3 + 2]));
                prog.Evaluate(ctx.T, prog.PhaseSecondsFor(zone.Leds[i]), px, 0);
                q += Math.Max(px[0], Math.Max(px[1], px[2]));
                n++;
            }
        }
        stream = s / n / 255; program = q / n / 255;
    }

    /// <summary>The effect has a pass and the pass is a loop (PassProblem kind 0): its stream repeats.</summary>
    static bool IsLoop(IEffect fx, ZoneInfo zone, Dictionary<string, object> prm)
    {
        var cl = fx as ICycleLength;
        if (cl == null) return false;
        double pass = cl.CycleSeconds(new EffectParams(EffectParams.WithDefaults(prm, fx.Params)), zone);
        int kind;
        return pass > 0.05 && PassProblem(fx, zone, prm, pass, out kind) == null && kind == 0;
    }

    /// <summary>
    /// The shortest loop a compiled program's steps could have: each as short as the device can
    /// reach its color in (DeviceProgram.ReachTicks from where the step starts, at least a tick) - the device's floor. A
    /// loop slower than the stream's is the device's only where this is slower too.
    /// </summary>
    static double MinLoop(DeviceProgram prog)
    {
        prog.Compile();
        int r = prog.StartR, g = prog.StartG, b = prog.StartB, least = 0;
        for (int i = 0; i < prog.CompiledSteps; i++)
        {
            ProgramStep s = prog.Steps[i];
            int ticks = prog.StepUnits(i) / DeviceProgram.TickUnits;
            least += DeviceProgram.ReachTicks(r, g, b, s.R, s.G, s.B);
            r = Math.Max(0, Math.Min(255, r + prog.DeltaR(i) * ticks)); g = Math.Max(0, Math.Min(255, g + prog.DeltaG(i) * ticks)); b = Math.Max(0, Math.Min(255, b + prog.DeltaB(i) * ticks));
        }
        return least * DeviceProgram.TickSeconds;
    }

    /// <summary>The settings the programs are compared with the stream in (ProgramHues).</summary>
    static List<KeyValuePair<string, Dictionary<string, object>>> HueVariants(IEffect fx)
    {
        var list = new List<KeyValuePair<string, Dictionary<string, object>>>();
        Dictionary<string, object> def = EffectParams.Defaults(fx.Params);
        list.Add(Variant("defaults", def));
        Dictionary<string, object> hues = new Dictionary<string, object>(def);
        foreach (ParamSpec spec in fx.Params) if (spec.Type == ParamType.ColorList) hues[spec.Key] = EffectSupport.RainbowSix;
        list.Add(Variant("six hues", hues));
        foreach (ParamSpec spec in fx.Params)
        {
            // the list's choices in braces of their own: without them the "else" of the speed
            // belonged to the "if" inside the foreach, ran only on a list's default choice (where the setting is no
            // number) and no effect was ever tried slow and fast
            if (spec.Type == ParamType.Bool) list.Add(Variant("six hues, flipped " + spec.Key, With(hues, spec.Key, !(spec.Default is bool && (bool)spec.Default))));
            else if (spec.Type == ParamType.Enum && spec.Options != null)
            {
                foreach (string o in spec.Options) if (!Equals(o, spec.Default)) list.Add(Variant("six hues, " + spec.Key + " = " + o, With(hues, spec.Key, o)));
            }
            else if (spec.Key == "speed" && spec.Type == ParamType.Number) { list.Add(Variant("six hues, speed 0.3", With(hues, spec.Key, 0.3))); list.Add(Variant("six hues, speed 3", With(hues, spec.Key, 3.0))); }
        }
        return list;
    }

    /// <summary>What the stream and the device's program show at a few LEDs over the same seconds (Compare).</summary>
    sealed class StreamAndProgram
    {
        public double StreamTurn, ProgramTurn;       // the mean turn of the hue at a LED, deg/s (+ = rising)
        public double StreamSteady, ProgramSteady;   // how much of the turning goes one way: 1 / -1 all of it, 0 back and forth
        public DeviceProgram Program;                // fitted to the model and compiled
    }

    /// <summary>
    /// Plays an effect on a zone for 1.5 loops of its program (4 to 12 s, 30 frames a second, the state going on as in the
    /// app) and its program at the same times, both at up to twelve LEDs spread over the zone.
    /// </summary>
    static StreamAndProgram Compare(IEffect fx, IHardwareApproximation ap, ZoneInfo zone, Dictionary<string, object> prm)
    {
        var p = new EffectParams(EffectParams.WithDefaults(prm, fx.Params));
        DeviceProgram prog = ap.Approximate(p, zone.Leds, zone, ProgramLimits.Model);
        prog.FitTo(ProgramLimits.Model); prog.Compile();
        const double dt = 1.0 / 30;
        int n = (int)(Math.Min(12, Math.Max(4, 1.5 * prog.PeriodSeconds)) / dt);
        LedPoint[] leds = zone.Leds;
        int picks = Math.Min(12, leds.Length);
        RenderContext ctx = NewCtx(zone, leds, p, 1234);
        var s = new HueWalk[picks]; var q = new HueWalk[picks];
        for (int k = 0; k < picks; k++) { s[k] = new HueWalk(); q[k] = new HueWalk(); }
        var px = new byte[3];
        for (int f = 0; f < n; f++)
        {
            double t = f * dt;
            ctx.T = t; ctx.Dt = f == 0 ? 0 : dt;
            Array.Clear(ctx.Rgb, 0, ctx.Rgb.Length);
            fx.Render(ctx);
            for (int k = 0; k < picks; k++)
            {
                int i = picks == 1 ? 0 : (int)Math.Round(k * (leds.Length - 1) / (double)(picks - 1));
                s[k].Add(ctx.Rgb[i * 3], ctx.Rgb[i * 3 + 1], ctx.Rgb[i * 3 + 2]);
                prog.Evaluate(t, prog.PhaseSecondsFor(leds[i]), px, 0);
                q[k].Add(px[0], px[1], px[2]);
            }
        }
        var r = new StreamAndProgram(); r.Program = prog;
        double sSum = 0, sAbs = 0, pSum = 0, pAbs = 0;
        for (int k = 0; k < picks; k++) { sSum += s[k].Sum; sAbs += s[k].Abs; pSum += q[k].Sum; pAbs += q[k].Abs; }
        double secs = n * dt * picks;
        r.StreamTurn = sSum / secs; r.ProgramTurn = pSum / secs;
        r.StreamSteady = sAbs > 0 ? sSum / sAbs : 0; r.ProgramSteady = pAbs > 0 ? pSum / pAbs : 0;
        return r;
    }

    /// <summary>The hue's turning at one LED: the change from one colorful frame to the next (dark and grey frames skipped).</summary>
    sealed class HueWalk
    {
        public double Sum, Abs;
        double _last = double.NaN;
        public void Add(int r, int g, int b)
        {
            double h, sat, val;
            ColorMath.RgbToHsv(r, g, b, out h, out sat, out val);
            if (sat < 0.3 || val < 0.2) return;
            if (!double.IsNaN(_last))
            {
                double d = h - _last;
                while (d > 180) d -= 360;
                while (d < -180) d += 360;
                Sum += d; Abs += Math.Abs(d);
            }
            _last = h;
        }
    }

    /// <summary>
    /// A key reaction's time is the device's range, not the model's: on a zone whose device
    /// holds a press 50..2000 ms the row offers that range, a layer's 2000 ms and 60 ms come through EffectParams
    /// .WithDefaults as they are and reach the device as they are; the reference keyboard's row is its 100..1000 ms. (The
    /// row said 100..1000 on every zone, and WithDefaults cut 2000 to 1000 and 60 to 100 before the device was asked.)
    /// </summary>
    static void ReactiveRange()
    {
        int before = _fail;
        IEffect fx = EffectRegistry.Get("hwReactive");
        var wide = new ProgramLimits(DeviceProgram.MaxSteps, true, 50, 2000, null);
        ZoneInfo kb = ReferenceMachine.Keyboard;
        ZoneInfo zone = new ZoneInfo("keyboard", ZoneType.Keyboard, kb.Leds, kb.Width, kb.Height, kb.Rows, kb.Columns, wide, kb.Layout, null, null);
        foreach (KeyValuePair<ZoneInfo, int[]> z in new[] { new KeyValuePair<ZoneInfo, int[]>(zone, new[] { 50, 2000 }), new KeyValuePair<ZoneInfo, int[]>(kb, new[] { 100, 1000 }) })
        {
            // the row is found, once on each zone: a renamed key passed the check without a word
            int rows = 0;
            foreach (ParamSpec row in EffectRegistry.ParamsFor(fx, z.Key, ""))
            {
                if (row.Key != "durationMs") continue;
                rows++;
                if (row.Min != z.Value[0] || row.Max != z.Value[1])
                    Fail("hwReactive", "the duration row offers " + Inv(row.Min) + ".." + Inv(row.Max) + " ms on a device of " + z.Value[0] + ".." + z.Value[1]);
            }
            if (rows != 1) Fail("hwReactive", rows + " duration rows (durationMs) on a device of " + z.Value[0] + ".." + z.Value[1] + ", not one: the check no longer finds the row");
        }
        foreach (int ms in new[] { 2000, 60 })
        {
            var prm = new Dictionary<string, object>(); prm["durationMs"] = (double)ms;
            int got = wide.ClampReactiveMs(((IReactiveEffect)fx).ReactiveMs(new EffectParams(EffectParams.WithDefaults(prm, fx.Params))));
            if (got != ms) Fail("hwReactive", "a layer's " + ms + " ms reaches a device of 50..2000 ms as " + got + " ms");
        }
        Console.WriteLine("Key reaction range: " + (_fail == before ? "ok" : (_fail - before) + " failed"));
    }

    /// <summary>
    /// EffectSupport.Units is at least one tick for any time, so a floor of a tick or less in
    /// front of it changes nothing: Units(x) == Units(Math.Max(f, x)) for the floors the effects had written (0.08, 0.16,
    /// 0.2 s, DeviceProgram.TickSeconds) and every x from -0.01 to 10 s in steps of a quarter of a unit. The 29 such floors
    /// went (loop-selftest keeps them from coming back); a floor longer than a tick (Eyes' 0.32) is a choice and stays.
    /// </summary>
    static void UnitsFloor()
    {
        int before = _fail;
        foreach (double f in new[] { 0.08, 0.16, 0.2, DeviceProgram.TickSeconds })
            for (int k = -40; k <= 40000; k++)
            {
                double x = k * 0.00025;
                if (EffectSupport.Units(x) != EffectSupport.Units(Math.Max(f, x))) { Fail("units", "Units(" + x.ToString("R", CultureInfo.InvariantCulture) + ") is not Units(Math.Max(" + f.ToString("R", CultureInfo.InvariantCulture) + ", it))"); break; }
            }
        Console.WriteLine("Units floors: " + (_fail == before ? "ok" : (_fail - before) + " failed"));
    }

    /// <summary>
    /// An effect's own bound on one of its number settings is the setting's range or none.
    /// EffectParams.WithDefaults keeps every value in its range before an effect reads it, so a Clamp, Math.Max or
    /// Math.Min straight around a read (p.Num / p.Int, also through Math.Round, Math.Abs or a cast) whose bound is a
    /// number or a constant must name the range's own end: a looser bound does nothing and tells a reader of another
    /// range (Ripple's rings said 1..64 beside a slider of 1..12), a stricter one would cut the slider short without
    /// saying so. A bound that is no constant (another setting, the zone's LEDs) is the effect's own business and is left;
    /// a Math.Abs around a setting that is never negative fails too, and so does a read whose fallback (what a stored
    /// value that is no number reads as: WithDefaults leaves such a value alone) lies outside the range - with no
    /// bounds of their own the effects count on both. The sources are read from src\Engine\Effects of the repository the
    /// self-test reads (SelfTestShared.Repo.Root: RMFML_REPO, which tools\effect-selftest.ps1 sets - the test runs
    /// from a folder of its own under TEMP); a read counts for every registered effect of the class it is written in (in a
    /// base class: for every effect built on it). No effect offers a controller's raw wavelength.
    /// </summary>
    static void OwnClamps()
    {
        int before = _fail, reads = 0, bounds = 0, fallbacks = 0;
        string root = SelfTestShared.Repo.Root;
        OwnClampsIn(System.IO.Path.Combine(root, @"src\Engine\Effects"), ref reads, ref bounds, ref fallbacks);
        if (reads < 500 || bounds < 100) Fail("own clamps", "the scan found only " + reads + " reads and " + bounds + " bounds: it no longer reads the sources");
        foreach (IEffect fx in EffectRegistry.All)
            foreach (ParamSpec s in fx.Params)
                if (s.Key == "wavelength") Fail(fx.Id, "offers a controller's raw wavelength, whose bands depend on the loop's length (want the repeats: WaveRows)");
        Console.WriteLine("Own clamps: " + (_fail == before ? "ok" : (_fail - before) + " failed") + " (" + reads + " reads of a setting, " + bounds + " bounds on one, " + fallbacks + " fallbacks)");
    }

    /// <summary>The scan of OwnClamps over one folder of effect sources.</summary>
    static void OwnClampsIn(string dir, ref int reads, ref int bounds, ref int fallbacks)
    {
        // the effects each class counts for: its own, or those of the effects built on it
        var byClass = new Dictionary<string, List<IEffect>>();
        foreach (IEffect fx in EffectRegistry.All)
            for (Type t = fx.GetType(); t != null && t != typeof(object); t = t.BaseType)
            {
                if (!byClass.ContainsKey(t.Name)) byClass[t.Name] = new List<IEffect>();
                byClass[t.Name].Add(fx);
            }
        var topClass = new System.Text.RegularExpressions.Regex(@"^    (?:(?:public|internal|static|sealed|abstract|partial)\s+)*class\s+(\w+)", System.Text.RegularExpressions.RegexOptions.Multiline);
        var readRx = new System.Text.RegularExpressions.Regex(@"\b[A-Za-z_][\w.]*\.(Num|Int)\(\s*""(\w+)""");
        foreach (string file in System.IO.Directory.GetFiles(dir, "*.cs", System.IO.SearchOption.AllDirectories))
        {
            string text = System.IO.File.ReadAllText(file, System.Text.Encoding.UTF8);
            string code = Masked(text);   // comments blank, string contents blank: the parentheses and commas of code only
            string name = System.IO.Path.GetFileName(file);
            var classes = new List<KeyValuePair<int, List<IEffect>>>();
            foreach (System.Text.RegularExpressions.Match m in topClass.Matches(text))
                if (code[m.Index + 4] == text[m.Index + 4])   // not in a comment
                    classes.Add(new KeyValuePair<int, List<IEffect>>(m.Index, byClass.ContainsKey(m.Groups[1].Value) ? byClass[m.Groups[1].Value] : new List<IEffect>()));
            foreach (System.Text.RegularExpressions.Match m in readRx.Matches(text))
            {
                if (code[m.Index] != text[m.Index]) continue;   // in a comment or a string
                List<IEffect> effects = null;
                foreach (KeyValuePair<int, List<IEffect>> c in classes) if (c.Key < m.Index) effects = c.Value;
                if (effects == null || effects.Count == 0) continue;
                string key = m.Groups[2].Value;
                int start = m.Index, end = Close(code, m.Groups[1].Index + 3);   // "Num" / "Int", then its parenthesis
                if (end < 0) continue;
                reads++;
                // the read's fallback - what a stored value that is no number reads as (WithDefaults leaves such a value
                // as it is) - lies in the range too, or that value would read outside it
                int comma = -1, inner = 0;
                for (int i = m.Groups[1].Index + 4; i < end && comma < 0; i++)
                {
                    if (code[i] == '(') inner++;
                    else if (code[i] == ')') inner--;
                    else if (code[i] == ',' && inner == 0) comma = i;
                }
                if (comma > 0)
                {
                    string fallback = text.Substring(comma + 1, end - comma - 1).Trim();
                    foreach (IEffect fx in effects)
                    {
                        ParamSpec spec = NumberSpec(fx, key);
                        double v;
                        if (spec == null || !Constant(fallback, fx.GetType(), out v)) continue;
                        fallbacks++;
                        if (v < spec.Min || v > spec.Max) Fail(fx.Id, name + ": \"" + key + "\" falls back to " + fallback + ", outside its range " + Inv(spec.Min) + ".." + Inv(spec.Max));
                    }
                }
                // wrappers the read may sit in: a cast, Math.Round, Math.Abs
                bool abs = false;
                while (true)
                {
                    string head = code.Substring(0, start).TrimEnd();
                    string tail = code.Substring(end + 1).TrimStart();
                    string[] calls = { "Math.Round(", "Math.Abs(" };
                    string call = null;
                    foreach (string w in calls) if (head.EndsWith(w, StringComparison.Ordinal)) call = w;
                    if (call != null && tail.StartsWith(")", StringComparison.Ordinal))
                    {
                        if (call == "Math.Abs(") abs = true;
                        start = head.Length - call.Length;
                        end = code.IndexOf(')', end + 1);
                        continue;
                    }
                    string[] casts = { "(int)", "(long)", "(double)" };
                    string cast = null;
                    foreach (string w in casts) if (head.EndsWith(w, StringComparison.Ordinal)) cast = w;
                    if (cast != null) { start = head.Length - cast.Length; continue; }
                    break;
                }
                if (abs) AbsCheck(name, effects, key);
                // the call the read (with its wrappers) is a whole argument of
                int depth = 0, callOpen = -1;
                for (int i = start - 1; i >= 0; i--)
                {
                    char ch = code[i];
                    if (ch == ')') depth++;
                    else if (ch == '(') { if (depth == 0) { callOpen = i; break; } depth--; }
                    else if (depth == 0 && (ch == ';' || ch == '{' || ch == '}')) break;
                }
                if (callOpen < 0) continue;
                int nameEnd = callOpen;
                while (nameEnd > 0 && char.IsWhiteSpace(code[nameEnd - 1])) nameEnd--;
                int nameStart = nameEnd;
                while (nameStart > 0 && (char.IsLetterOrDigit(code[nameStart - 1]) || code[nameStart - 1] == '_' || code[nameStart - 1] == '.')) nameStart--;
                string fn = code.Substring(nameStart, nameEnd - nameStart);
                bool clamp = fn == "Clamp" || fn.EndsWith(".Clamp", StringComparison.Ordinal), max = fn == "Math.Max", min = fn == "Math.Min";
                if (!clamp && !max && !min) continue;
                int callClose = Close(code, callOpen);
                if (callClose < 0) continue;
                var args = new List<int[]>();   // [from, to] of each argument, trimmed
                int from = callOpen + 1; depth = 0;
                for (int i = callOpen + 1; i <= callClose; i++)
                {
                    char ch = code[i];
                    if (ch == '(') depth++;
                    else if (ch == ')' && depth > 0) depth--;
                    else if ((ch == ',' && depth == 0) || i == callClose)
                    {
                        int a = from, b = i - 1;
                        while (a <= b && char.IsWhiteSpace(code[a])) a++;
                        while (b >= a && char.IsWhiteSpace(code[b])) b--;
                        args.Add(new[] { a, b });
                        from = i + 1;
                    }
                }
                int self = -1;
                for (int k = 0; k < args.Count; k++) if (args[k][0] == start && args[k][1] == end) self = k;
                if (self < 0) continue;   // part of a larger argument: not a bound on the setting
                if (clamp && (args.Count != 3 || self != 0)) continue;
                if ((max || min) && args.Count != 2) continue;
                string lo = null, hi = null;
                if (clamp) { lo = Arg(text, args[1]); hi = Arg(text, args[2]); }
                else if (max) lo = Arg(text, args[1 - self]);
                else hi = Arg(text, args[1 - self]);
                foreach (IEffect fx in effects)
                {
                    ParamSpec spec = NumberSpec(fx, key);
                    if (spec == null) continue;
                    double v;
                    if (lo != null && Constant(lo, fx.GetType(), out v))
                    {
                        bounds++;
                        if (v != spec.Min) Fail(fx.Id, name + ": \"" + key + "\" is bounded below at " + lo + ", its range starts at " + Inv(spec.Min));
                    }
                    if (hi != null && Constant(hi, fx.GetType(), out v))
                    {
                        bounds++;
                        if (v != spec.Max) Fail(fx.Id, name + ": \"" + key + "\" is bounded above at " + hi + ", its range ends at " + Inv(spec.Max));
                    }
                }
            }
        }
    }

    /// <summary>The effect's Number setting of this key with a range (what WithDefaults keeps in it: an angle is only
    /// wrapped into 0..360 when a profile loads, AppStore.NormalizeLayer), or null.</summary>
    static ParamSpec NumberSpec(IEffect fx, string key)
    {
        foreach (ParamSpec s in fx.Params) if (s != null && s.Key == key && s.Type == ParamType.Number && s.Max > s.Min) return s;
        return null;
    }

    static void AbsCheck(string file, List<IEffect> effects, string key)
    {
        foreach (IEffect fx in effects)
        {
            ParamSpec s = NumberSpec(fx, key);
            if (s != null && s.Min >= 0) Fail(fx.Id, file + ": Math.Abs around \"" + key + "\", which is never negative (" + Inv(s.Min) + ".." + Inv(s.Max) + ")");
        }
    }

    static string Arg(string text, int[] span) { return text.Substring(span[0], span[1] - span[0] + 1).Trim(); }

    /// <summary>The index of the parenthesis that closes the one at open (in masked code), or -1.</summary>
    static int Close(string code, int open)
    {
        if (open < 0 || open >= code.Length || code[open] != '(') return -1;
        int depth = 0;
        for (int i = open; i < code.Length; i++)
        {
            if (code[i] == '(') depth++;
            else if (code[i] == ')') { depth--; if (depth == 0) return i; }
        }
        return -1;
    }

    static Dictionary<string, List<Type>> _typesByName;

    /// <summary>A bound's value when it is a constant: a number (a minus sign allowed) or a const / static readonly field
    /// of the effect's class, its base classes or a named class of the app ("DeviceProgram.MaxTotalUnits").</summary>
    static bool Constant(string s, Type owner, out double v)
    {
        s = s.Trim();
        if (double.TryParse(s, System.Globalization.NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return true;
        bool negative = s.StartsWith("-", StringComparison.Ordinal);
        if (negative) s = s.Substring(1).Trim();
        if (!System.Text.RegularExpressions.Regex.IsMatch(s, @"^[A-Za-z_]\w*(\.[A-Za-z_]\w*)?$")) { v = double.NaN; return false; }
        const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly;
        System.Reflection.FieldInfo f = null;
        int dot = s.IndexOf('.');
        if (dot < 0)
        {
            for (Type t = owner; t != null && f == null; t = t.BaseType) f = t.GetField(s, any);   // its own class or a base class, private ones too
        }
        else
        {
            if (_typesByName == null)
            {
                _typesByName = new Dictionary<string, List<Type>>();
                foreach (Type t in owner.Assembly.GetTypes())
                {
                    if (!_typesByName.ContainsKey(t.Name)) _typesByName[t.Name] = new List<Type>();
                    _typesByName[t.Name].Add(t);
                }
            }
            List<Type> named;
            if (_typesByName.TryGetValue(s.Substring(0, dot), out named))
                foreach (Type t in named) { f = t.GetField(s.Substring(dot + 1), any); if (f != null) break; }
        }
        if (f == null || !(f.IsLiteral || f.IsInitOnly)) { v = double.NaN; return false; }
        try { v = Convert.ToDouble(f.GetValue(null), CultureInfo.InvariantCulture); }
        catch { v = double.NaN; return false; }
        if (negative) v = -v;
        return true;
    }

    /// <summary>C# source with its comments blanked and the insides of its string and character literals blanked
    /// (the same length, line breaks kept): what is left of the parentheses and commas are the code's.</summary>
    static string Masked(string s)
    {
        var sb = new System.Text.StringBuilder(s);
        int i = 0;
        while (i < s.Length)
        {
            char c = s[i];
            if (c == '/' && i + 1 < s.Length && s[i + 1] == '/')
            {
                while (i < s.Length && s[i] != '\n') { sb[i] = ' '; i++; }
            }
            else if (c == '/' && i + 1 < s.Length && s[i + 1] == '*')
            {
                int e = s.IndexOf("*/", i + 2, StringComparison.Ordinal); if (e < 0) e = s.Length - 2;
                for (int k = i; k < e + 2; k++) if (s[k] != '\n') sb[k] = ' ';
                i = e + 2;
            }
            else if (c == '@' && i + 1 < s.Length && s[i + 1] == '"')
            {
                i += 2;
                while (i < s.Length) { if (s[i] == '"') { if (i + 1 < s.Length && s[i + 1] == '"') { sb[i] = '_'; sb[i + 1] = '_'; i += 2; continue; } break; } if (s[i] != '\n') sb[i] = '_'; i++; }
                i++;
            }
            else if (c == '"' || c == '\'')
            {
                i++;
                while (i < s.Length && s[i] != c && s[i] != '\n') { if (s[i] == '\\' && i + 1 < s.Length) { sb[i] = '_'; i++; } sb[i] = '_'; i++; }
                i++;
            }
            else i++;
        }
        return sb.ToString();
    }

    /// <summary>The settings a pass is checked with (PassLoops).</summary>
    static List<KeyValuePair<string, Dictionary<string, object>>> PassVariants(IEffect fx)
    {
        var list = new List<KeyValuePair<string, Dictionary<string, object>>>();
        Dictionary<string, object> def = EffectParams.Defaults(fx.Params);
        list.Add(new KeyValuePair<string, Dictionary<string, object>>("defaults", def));
        foreach (ParamSpec spec in fx.Params)
        {
            switch (spec.Type)
            {
                case ParamType.Number:
                    list.Add(Variant("min " + spec.Key, With(def, spec.Key, spec.Min)));
                    list.Add(Variant("max " + spec.Key, With(def, spec.Key, spec.Max)));
                    list.Add(Variant("0.37 of " + spec.Key, With(def, spec.Key, spec.Min + (spec.Max - spec.Min) * 0.37)));
                    break;
                case ParamType.Angle:
                    list.Add(Variant("angle 137 " + spec.Key, With(def, spec.Key, 137.0)));
                    break;
                case ParamType.Bool:
                    list.Add(Variant("flipped " + spec.Key, With(def, spec.Key, !(spec.Default is bool && (bool)spec.Default))));
                    break;
                case ParamType.Enum:
                    if (spec.Options != null) foreach (string o in spec.Options) if (!Equals(o, spec.Default)) list.Add(Variant(spec.Key + " = " + o, With(def, spec.Key, o)));
                    break;
                case ParamType.ColorList:
                    list.Add(Variant("one color " + spec.Key, With(def, spec.Key, new string[] { "#00ff00" })));
                    list.Add(Variant("three colors " + spec.Key, With(def, spec.Key, new string[] { "#ff0000", "#00ff00", "#0000ff" })));
                    list.Add(Variant("five colors " + spec.Key, With(def, spec.Key, new string[] { "#ff0000", "#ffff00", "#00ff00", "#0000ff", "#ff00ff" })));
                    break;
                case ParamType.Text:
                    list.Add(Variant("text " + spec.Key, With(def, spec.Key, "HELLO 42")));
                    break;
            }
        }
        // two settings together where a pass follows both (a bounce and a speed)
        Dictionary<string, object> slow = With(def, "speed", 0.37);
        foreach (ParamSpec s in fx.Params) if (s.Type == ParamType.Bool) slow[s.Key] = !(s.Default is bool && (bool)s.Default);
        list.Add(Variant("speed 0.37, every switch flipped", slow));
        return list;
    }

    static KeyValuePair<string, Dictionary<string, object>> Variant(string what, Dictionary<string, object> prm) { return new KeyValuePair<string, Dictionary<string, object>>(what, prm); }

    /// <summary>KeyAreaTests' effect: one dot of light, red on its background. In two kinds, drawn over the keys (IOverKeys) and not.</summary>
    class DotEffect : EffectBase
    {
        public double X, Y, Reach;
        public override string Id { get { return "testDot"; } }
        public override string Name { get { return "Dot"; } }
        public override ParamSpec[] Params { get { return new[] { ParamSpec.Color("bg", "Background", "#000000", "") }; } }
        public override void Render(RenderContext ctx)
        {
            int[] bg = ctx.Params.Color("bg", "#000000");
            for (int i = 0; i < ctx.Leds.Length; i++)
            {
                bool on = Math.Abs(ctx.Leds[i].X - X) < Reach && Math.Abs(ctx.Leds[i].Y - Y) < Reach;
                ctx.Rgb[i * 3] = (byte)(on ? 255 : bg[0]); ctx.Rgb[i * 3 + 1] = (byte)(on ? 0 : bg[1]); ctx.Rgb[i * 3 + 2] = (byte)(on ? 0 : bg[2]);
            }
        }
    }
    class DotOverKeysEffect : DotEffect, IOverKeys { }

    /// <summary>
    /// The keys' areas: a line lights a key by the area the key takes, not by its middle.
    /// A key and a zone of keys carry the places their size has (a letter key one); a band that sweeps over the keyboard keeps
    /// a key fully lit as long as it touches it - the time goes with the key's width -, with no moment at which the row it is
    /// over has no key fully lit, and still falls off softly beside it; and a thing drawn over the keys shows on a wide key and on a
    /// zone wherever it is over it, on a light background too. Car welcome lights' width and trail do what they say.
    /// </summary>
    static void KeyAreaTests()
    {
        int before = _fail;
        ZoneInfo kb = ReferenceMachine.Keyboard;
        KeyboardLayout layout = kb.Layout;
        LedPoint[] leds = kb.Leds;
        int wide = 0;
        for (int i = 0; i < layout.Keys.Count; i++)
        {
            KeyDef k = layout.Keys[i];
            LedPoint p = leds[i];
            int want = (k.W < 1.25 ? 1 : (int)Math.Ceiling(k.W - 1e-6)) * (k.H < 1.25 ? 1 : (int)Math.Ceiling(k.H - 1e-6));
            if ((p.Parts == null ? 1 : p.Parts.Length) != want) Fail("key areas", k.Label + " (" + k.W.ToString("R", Invariant) + " x " + k.H.ToString("R", Invariant) + ") is drawn in " + want + " place(s), not " + (p.Parts == null ? 1 : p.Parts.Length));
            if (p.Parts == null) continue;
            wide++;
            foreach (LedPoint part in p.Parts)
                if (part.X < p.X - p.Left || part.X > p.X + p.Right || part.Y < p.Y - p.Top - 0.01 || part.Y > p.Y + p.Bottom + 0.01) Fail("key areas", "a place of " + k.Label + " is off the key");
        }
        if (wide < 8) Fail("key areas", "the reference keyboard has " + wide + " wide keys only");

        // the sweep over the row with the widest differences: full light as long as the band touches the key
        IEffect sweep = EffectRegistry.Get("sweep");
        var prm = new Dictionary<string, object> { { "direction", "right" }, { "bounce", false }, { "haloLevel", 0.0 }, { "color", "#ffffff" }, { "bg", "#000000" } };
        const int steps = 4000;
        double pass = ((EffectBase)sweep).CycleSeconds(new EffectParams(EffectParams.WithDefaults(prm, sweep.Params)), kb);
        int[] full = new int[leds.Length], lit = new int[leds.Length];
        int nothingFull = 0, soft = 0;
        int widest = 0, row = leds[layout.LedIndexOfCode(layout.KeyGroup("numbers")[0])].Row;
        for (int s = 0; s < steps; s++)
        {
            byte[] rgb = FreshFrame(sweep, kb, prm, pass * s / steps);
            bool any = false, some = false;
            for (int i = 0; i < leds.Length; i++)
            {
                if (rgb[i * 3] >= 254) { full[i]++; if (leds[i].Row == row) any = true; }
                if (rgb[i * 3] > 8) { lit[i]++; if (leds[i].Row == row) some = true; }
                if (leds[i].Row == row && rgb[i * 3] > 25 && rgb[i * 3] < 230) soft++;
            }
            if (some && !any) nothingFull++;
        }
        int letter = layout.LedIndexOfCode(layout.KeyGroup("letters")[0]);
        for (int i = 0; i < leds.Length; i++)
        {
            double w = layout.Keys[i].W / layout.Keys[letter].W, t = full[i] / (double)Math.Max(1, full[letter]);
            if (Math.Abs(t - w) > 0.12 * w) Fail("key areas", "the band keeps " + layout.Keys[i].Label + ", " + w.ToString("0.00", Invariant) + " letter keys wide, fully lit " + t.ToString("0.00", Invariant) + " times as long as a letter key");
            if (layout.Keys[i].W > layout.Keys[widest].W) widest = i;
        }
        if (soft == 0) Fail("key areas", "the band has no soft edge: no key near it is lit in part");
        // before the first key and after the last one the light only comes and goes: the rest of the pass has a key fully lit
        int comes = 2 * (lit[letter] - full[letter]);
        if (nothingFull > comes) Fail("key areas", "in " + nothingFull + " of " + steps + " moments the band is over the number row and lights none of its keys fully (it comes and goes in " + comes + ")");

        // a dot near one end of the widest key, and over a zone of a zone keyboard that is not its middle
        ZoneInfo zoned = ZoneInfo.OfPackage("24-zone-rgb-keyboard-1st-version", ZoneIds.Keyboard);
        foreach (var at in new[] { Tuple.Create(kb, widest, 0.35 * (leds[widest].Left + leds[widest].Right)), Tuple.Create(zoned, 1, 0.3 * (zoned.Leds[1].Left + zoned.Leds[1].Right)) })
        {
            LedPoint p = at.Item1.Leds[at.Item2];
            foreach (string bg in new[] { "#000000", "#ffffff", "#400000" })
            {
                var over = new DotOverKeysEffect(); var plain = new DotEffect();
                over.X = plain.X = p.X + at.Item3; over.Y = plain.Y = p.Y; over.Reach = plain.Reach = 0.55 / layout.TotalW;
                if (at.Item1 == zoned) over.Y = plain.Y = p.Parts[0].Y;
                if (at.Item1 == zoned) over.X = plain.X = p.Parts[0].X;
                RenderContext ctx = NewCtx(at.Item1, at.Item1.Leds, new EffectParams(new Dictionary<string, object> { { "bg", bg } }), 1);
                string where = (at.Item1 == zoned ? "a zone of the zone keyboard" : layout.Keys[widest].Label) + " on " + bg;
                if (WideKeys.Drawing.For(plain, ctx.Leds) != null) Fail("key areas", "an effect that is not drawn over the keys gets the keys' places");
                LedPoint[] own = ctx.Leds; byte[] rgb = ctx.Rgb;
                WideKeys.Drawing.For(over, ctx.Leds).Render(over, ctx);
                if (ctx.Leds != own || ctx.Rgb != rgb) Fail("key areas", "the context is not the LEDs' own after the drawing");
                if (rgb[at.Item2 * 3] != 255 || rgb[at.Item2 * 3 + 1] != 0) Fail("key areas", "a red dot over one end of " + where + " does not show");
                plain.Render(ctx);
                if (rgb[at.Item2 * 3] == 255 && rgb[at.Item2 * 3 + 1] == 0) Fail("key areas", "the check itself: the dot is over the middle of " + where);
            }
        }
        if (zoned.Leds.Length < 2 || zoned.Leds[1].Parts == null || zoned.Leds[1].Parts.Length < zoned.Layout.KeysOfLed(1).Count) Fail("key areas", "a zone of keys has the places of its keys");
        LedPoint single = ZoneInfo.OfPackage("one-color-rgb-keyboard-generic", ZoneIds.Keyboard).Leds[0];
        if (single.Parts != null || single.Left + single.Right > 0) Fail("key areas", "the one LED of a keyboard lit as a whole is a point");

        // Car welcome lights: a wider light covers more keys at once, a longer trail leaves more of them glowing
        IEffect car = EffectRegistry.Get("carWelcome");
        Func<double, double, int> keysLit = delegate (double width, double trail)
        {
            int n = 0;
            for (int s = 0; s < 40; s++)
            {
                byte[] rgb = FreshFrame(car, kb, new Dictionary<string, object> { { "lightWidth", width }, { "trail", trail }, { "color", "#ffffff" } }, 0.02 * s);
                for (int i = 0; i < leds.Length; i++) if (rgb[i * 3] > 40) n++;
            }
            return n;
        };
        int usual = keysLit(0.1, 0.3), wider = keysLit(0.3, 0.3), longer = keysLit(0.1, 0.9);
        if (wider < 1.15 * usual || longer < 1.15 * usual) Fail("key areas", "Car welcome lights: " + usual + " lit keys as it was, " + wider + " with a light three times as wide, " + longer + " with a trail three times as long");
        Console.WriteLine("Keys by their area: " + (_fail == before ? "ok" : "FAILED") + " (" + wide + " wide keys)");
    }

    /// <summary>One frame of an effect at t seconds with a fresh state (as a trigger's new pass starts it).</summary>
    static byte[] FreshFrame(IEffect fx, ZoneInfo zone, Dictionary<string, object> prm, double t)
    {
        RenderContext ctx = NewCtx(zone, zone.Leds, new EffectParams(EffectParams.WithDefaults(prm, fx.Params)), 1234);
        ctx.T = t; ctx.Dt = 0;
        fx.Render(ctx);
        return ctx.Rgb;
    }

    /// <summary>The largest difference of one channel between two frames.</summary>
    static int FrameDiff(byte[] a, byte[] b)
    {
        int w = 0;
        for (int i = 0; i < a.Length; i++) { int d = Math.Abs(a[i] - b[i]); if (d > w) w = d; }
        return w;
    }

    /// <summary>
    /// The numbers a hand-edited or damaged profile may carry: every number of every effect
    /// is tried far outside its range (and at 0) on the keyboard and the bar, through EffectParams.WithDefaults as the
    /// engine hands them over (it brings them into the range, and the effects keep no
    /// bounds of their own beside it: OwnClamps). The picture may be dark; nothing may throw, the frame-rate hints must
    /// stay sane, and every program must still be a valid one for the device (at least one step, whole ticks, a packet
    /// that builds). And a count between two whole numbers, as such a profile may hold it:
    /// EffectParams.Int rounds a half away from zero, as the settings panel's slider shows the value (Slider.Snap) - it
    /// took a half to the even number, 2.5 played 2 where the panel showed 3 -, and Juggle and Eyes in the dark round
    /// their counts with it (they cut 2.6 off to 2).
    /// </summary>
    static void WildValues()
    {
        int before = _fail, runs = 0;
        double[] wild = { -1e9, -1, 0, 1e9 };
        foreach (string zoneId in new[] { ZoneIds.Keyboard, ZoneIds.Bar })
        {
            ZoneInfo zone = ReferenceMachine.Zone(zoneId, LedsOf(zoneId));
            foreach (IEffect fx in EffectRegistry.For(zone.Type))
            {
                Dictionary<string, object> def = EffectParams.Defaults(fx.Params);
                foreach (ParamSpec spec in fx.Params)
                {
                    if (spec.Type != ParamType.Number && spec.Type != ParamType.Angle) continue;
                    foreach (double v in wild)
                    {
                        RunZone(fx, zone, zoneId, With(def, spec.Key, v), spec.Key + " = " + v.ToString("R", CultureInfo.InvariantCulture), true);
                        runs++;
                    }
                }
            }
        }
        // counts between two whole numbers: a half away from zero, and Juggle's and Eyes in the
        // dark's counts rounded so too
        {
            var halves = new Dictionary<string, object>(); halves["a"] = 2.5; halves["b"] = 3.5; halves["c"] = -2.5; halves["d"] = 2.4;
            var read = new EffectParams(halves);
            string ints = read.Int("a", 0).ToString(CultureInfo.InvariantCulture) + " " + read.Int("b", 0).ToString(CultureInfo.InvariantCulture) + " "
                        + read.Int("c", 0).ToString(CultureInfo.InvariantCulture) + " " + read.Int("d", 0).ToString(CultureInfo.InvariantCulture);
            if (ints != "3 4 -3 2") Fail("counts", "EffectParams.Int reads 2.5, 3.5, -2.5 and 2.4 as " + ints + " (want 3 4 -3 2: a half away from zero, as the settings panel's slider shows them)");
            ZoneInfo strip = ReferenceMachine.Bar;
            string counts = CfgValue("juggle", strip, "count", 2.6, "Count") + " " + CfgValue("juggle", strip, "count", 2.5, "Count") + " "
                          + CfgValue("eyes", strip, "count", 2.6, "Count") + " " + CfgValue("eyes", strip, "count", 2.5, "Count");
            if (counts != "3 3 3 3") Fail("counts", "Juggle's and Eyes in the dark's counts of 2.6 and 2.5 are " + counts + " (want 3 3 3 3: rounded as every other count is)");
        }
        Console.WriteLine("Wild values: " + (_fail == before ? "ok" : (_fail - before) + " failed") + " (" + runs + " runs)");
    }

    /// <summary>
    /// Numbers tuned on the reference machine that now come from the zone
    /// or from the device, the reference machine's result unchanged (the golden traces keep it byte for byte):
    /// - the shape numbers (EffectSupport.ShapeScale) are exactly 1 on the reference zones, and a LED at the same
    ///   physical offset from the centre gets the same color from Pinwheel and Radar on a zone of the reference
    ///   keyboard's shape and on a square one (with the fixed 1.8 of before the square one's were other colors);
    /// - Welcome sweep's in-device loop: the pulse crosses the device in one pass, whatever wave units it counts;
    /// - Scrolling text: a strip lays the letters at the size they have on a 52-LED strip, a single light as before;
    /// - Clock: the seconds sweep ends at the numpad (on the reference keyboard: the same keys as with the 0.86 of
    ///   before, each within a second of the second it had), at the right end of a keyboard without one;
    /// - Car welcome lights, Melting, Pendulum wave: their counts within the zone's LEDs, a single light as before;
    /// - the default profile: the keyboard's start-up sweep waits only where a bar plays it as a device program (in-device
    ///   programs and no frames);
    /// - Orbits: the outermost planet stays on the zone and swings to both ends of it on keyboards,
    ///   strips and matrices of every shape (its orbit's width came from the reference keyboard's aspect);
    /// - Music pulse's Radial: the light reaches the zone's farthest LED as the level reaches 1 and
    ///   not before (it divided by the reference keyboard's corner distance, and a strip was all lit from a third up).
    /// </summary>
    static void ZoneTunedTests()
    {
        int before = _fail;
        ZoneInfo kb = ReferenceMachine.Keyboard, bar = ReferenceMachine.Bar, logo = ReferenceMachine.Logo;
        if (EffectSupport.ShapeScale(kb) != 1.0 || EffectSupport.ShapeScale(bar) != 1.0 || EffectSupport.ShapeScale(logo) != 1.0)
            Fail("shape scale", "not exactly 1 on the reference zones (keyboard " + EffectSupport.ShapeScale(kb).ToString("R", CultureInfo.InvariantCulture) + ", bar " + EffectSupport.ShapeScale(bar).ToString("R", CultureInfo.InvariantCulture) + ", logo " + EffectSupport.ShapeScale(logo).ToString("R", CultureInfo.InvariantCulture) + ")");

        // the same physical offsets (in key units) from the centre on a zone of the reference keyboard's shape and on a square one
        // the reference keyboard's own size (17 × 5.6, its places a regular grid; 16.892 × 5.608 with
        // its places following the real keyboard, and 17.64 × 6, before)
        ZoneInfo tuned = OffsetZone(kb.Width, kb.Height), square = OffsetZone(6.0, 6.0);
        foreach (string id in new[] { "pinwheel", "radar" })
        {
            byte[] a = FrameAt(id, tuned, null, 0.7), b = FrameAt(id, square, null, 0.7);
            int worst = 0;
            for (int i = 0; i < a.Length; i++) worst = Math.Max(worst, Math.Abs(a[i] - b[i]));
            if (worst > 3) Fail(id, "a LED at the same physical offset from the centre is " + worst + " levels off on a square zone");
        }

        // Radar with Reverse: the beam turns the other way - it comes to a LED as long before a full turn as it
        // came to it after the start - and leaves its glow behind it. It turned the same way, with the glow ahead of it
        {
            const double Period = 3, Step = 0.01;
            var way = new Dictionary<string, object>[2];
            for (int k = 0; k < 2; k++) { way[k] = new Dictionary<string, object>(); way[k]["period"] = Period; way[k]["reverse"] = k == 1; }
            for (int i = 0; i < square.Leds.Length; i++)
            {
                var comes = new double[2];
                for (int k = 0; k < 2; k++)
                {
                    int f = 1;
                    while (f < 700 && !(FrameAt("radar", square, way[k], f * Step)[i * 3 + 1] == 255 && FrameAt("radar", square, way[k], (f - 1) * Step)[i * 3 + 1] < 255)) f++;
                    comes[k] = f * Step;
                    if (FrameAt("radar", square, way[k], Period + comes[k] - 0.15)[i * 3 + 1] >= FrameAt("radar", square, way[k], Period + comes[k] + 0.3)[i * 3 + 1])
                        Fail("radar", (k == 1 ? "with Reverse" : "forward") + " its glow is not behind the beam at LED " + i);
                }
                double turns = (comes[0] + comes[1]) / Period;
                if (Math.Abs(turns - Math.Round(turns)) > 0.02) Fail("radar", "with Reverse the beam comes to LED " + i + " after " + Inv(comes[1]) + " s, forward after " + Inv(comes[0]) + " s: it does not turn the other way");
            }
        }

        // Welcome sweep in the device: the pulse crosses the width in one pass, and rests for the pause the setting gives - as far
        // as the device's waves reach (19.25 passes by the share of the loop, any loop by a ruler)
        IEffect sweep = EffectRegistry.Get("welcomeSweep");
        foreach (double gap in new[] { 5.0, 40.0, 120.0 })
            foreach (WaveRuler ruler in new[] { null, WaveRuler.Row(40) })
            {
                var lim = new ProgramLimits(DeviceProgram.MaxSteps, true, DeviceProgram.ReactiveMinMs, DeviceProgram.ReactiveMaxMs, ruler).For(bar.Leds, bar.Width, bar.Height);
                var prm = new Dictionary<string, object>(); prm["gap"] = gap;
                DeviceProgram prog = ((IHardwareApproximation)sweep).Approximate(new EffectParams(EffectParams.WithDefaults(prm, sweep.Params)), bar.Leds, bar, lim);
                prog.FitTo(lim); prog.Compile();
                LedPoint left = bar.Leds[0], right = bar.Leds[bar.Leds.Length - 1];
                double pass = (prog.PhaseSecondsFor(left) - prog.PhaseSecondsFor(right)) / (right.X - left.X), want = ruler == null ? Math.Min(2.08 + gap, 19.25 * 2.08) : 2.08 + gap;
                if (Math.Abs(pass - 2.08) > 0.05 || Math.Abs(prog.PeriodSeconds - want) > 0.5)
                    Fail("welcomeSweep", "in the device" + (ruler == null ? "" : " with a ruler") + " the pulse crosses in " + Inv(Math.Round(pass, 3)) + " s and comes again after " + Inv(Math.Round(prog.PeriodSeconds, 2)) + " s (want the 2.08 s pass, every " + Inv(want) + " s)");
            }

        // Scrolling text: "HELLO WORLD" is 44 columns, the gap 6, then the board's columns - 4 columns a second.
        // The boards it is drawn on: the reference keyboard (17 key units: 17 columns), a grid of 20 columns
        // (its columns whatever units its size is given in), and no zone at all (no board); a strip and a single light are
        // never given it (IRowsEffect)
        var scroll = (ICycleLength)EffectRegistry.Get("textScroll");
        var scrollParams = new EffectParams(EffectParams.WithDefaults(null, EffectRegistry.Get("textScroll").Params));
        // (the numbers: "16.75", whatever the machine's culture - Invariant)
        string cycles = scroll.CycleSeconds(scrollParams, kb).ToString("R", Invariant) + " " + scroll.CycleSeconds(scrollParams, GridZone(20, 6, 1)).ToString("R", Invariant) + " "
                      + scroll.CycleSeconds(scrollParams, GridZone(20, 6, 10)).ToString("R", Invariant) + " " + scroll.CycleSeconds(scrollParams, null).ToString("R", Invariant);
        if (cycles != "16.75 17.5 17.5 12.5") Fail("textScroll", "cycles on the reference keyboard, a 20 x 6 grid (in cells and in ten times them) and without a zone: " + cycles + " (want 16.75 17.5 17.5 12.5)");

        // Clock: where the seconds sweep ends
        {
            double end = EffectSupport.MainWidth(kb);
            // its numpad's left edge: the "*" key at 14.5 of 17 key units on its regular grid. 14.49 of
            // 16.892 key units since its places followed the real
            // keyboard (15.12 of 17.64 before - 0.8578 against 0.8571: the same bottom-row keys sweep, checked below)
            if (Math.Abs(end - 14.5 / 17.0) > 1e-9) Fail("clock", "the reference keyboard's sweep ends at " + end.ToString("R", CultureInfo.InvariantCulture) + ", not at its numpad (14.5 / 17)");
            // the seconds within one of 0.86's: the keys' places moved with the real
            // keyboard, and a key a hair past a second's boundary lights a second later - the left Ctrl at 59 × 0.0583 /
            // 0.86 = 3.996 s, / 0.8578 = 4.007 s since its cell reaches to the middle of the gap to Win. The same keys
            // sweep, and none a second off more than that
            int bottom = kb.Rows - 1, keys = 0;
            foreach (LedPoint p in kb.Leds)
            {
                if (p.Row != bottom) continue;
                bool was = p.X < 0.86, now = p.X < end;
                if (was) keys++;
                if (was != now || (was && Math.Abs(Math.Ceiling(59.0 * p.X / 0.86) - Math.Ceiling(59.0 * p.X / end)) > 1))
                    Fail("clock", "the bottom-row key at " + p.X.ToString("0.000", CultureInfo.InvariantCulture) + " lights " + (was != now ? (now ? "now" : "no more") : "at another second") + " on the reference keyboard");
            }
            if (keys < 5) Fail("clock", "only " + keys + " bottom-row keys in the reference keyboard's sweep");
            ZoneInfo noPad = ZoneInfo.OfPackage("4-zone-rgb-keyboard-stealth-version", "keyboard");
            double endNoPad = EffectSupport.MainWidth(noPad);
            if (endNoPad != 1.0) Fail("clock", "a keyboard without a numpad ends its sweep at " + endNoPad.ToString("R", CultureInfo.InvariantCulture) + ", not at its right end");
        }

        // counts within the zone's LEDs (a single light as before)
        ZoneInfo two = StripZone(2);
        string counts = CfgValue("carWelcome", two, "segments", 12.0, "Segments") + " " + CfgValue("carWelcome", logo, "segments", 12.0, "Segments") + " "
                      + CfgValue("carWelcome", bar, "segments", 52.0, "Segments") + " " + CfgValue("carWelcome", bar, "segments", 60.0, "Segments") + " "
                      + CfgValue("carWelcome", kb, "segments", 60.0, "Segments") + " | "
                      + CfgValue("melting", two, "columns", 14.0, "Columns") + " " + CfgValue("melting", logo, "columns", 30.0, "Columns") + " "
                      + CfgValue("melting", bar, "columns", 52.0, "Columns") + " " + CfgValue("melting", bar, "columns", 80.0, "Columns") + " | "
                      + CfgValue("pendulum", two, "pendulums", 15.0, "N") + " " + CfgValue("pendulum", logo, "pendulums", 26.0, "N") + " "
                      + CfgValue("pendulum", bar, "pendulums", 26.0, "N");
        if (counts != "2 12 52 52 60 | 2 30 52 52 | 2 26 26") Fail("counts", counts + " (want 2 12 52 52 60 | 2 30 52 52 | 2 26 26)");

        // the default profile's start-up, read back from the file a fresh installation gets: the keyboard waits for a bar that
        // plays the sweep as a device program - one with programs that takes no frames: the
        // reference machine's bar takes frames and streams the sweep, and its keyboard's band left 0.45 s after the bar's
        try
        {
            string[] barAndLogo = { ZoneIds.Bar, ZoneIds.Logo }, keyboardOnly = { ZoneIds.Keyboard };
            string waits = StarterFileWait(new[] { kb, bar, logo }, null) + " " + StarterFileWait(new[] { kb }, null) + " "
                         + StarterFileWait(new[] { kb, new ZoneInfo(ZoneIds.Bar, ZoneType.Strip, bar.Leds, 52, 1, 1, null) }, null) + " " + StarterFileWait(new[] { kb, bar, logo }, barAndLogo);
            if (waits != "0 0 0 0.45") Fail("default profile", "the keyboard's start-up waits " + waits + " (want 0 0 0 0.45: the reference machine, no bar, a bar without programs, a bar with programs and no frames)");
            // a keyboard whose device takes no frames and plays no programs (MSI's one-color keyboards) is white:
            // the disco, an animation, showed nothing there. One that streams, or plays programs, keeps it
            var colors = new ZoneInfo(ZoneIds.Keyboard, ZoneType.Keyboard, kb.Leds, kb.Width, kb.Height, kb.Rows, kb.Columns, null, kb.Layout, null, null);
            Func<string> keyboard = delegate { List<Layer> l = DefaultProfile.Build().ZoneDesign(ZoneIds.Keyboard).Layers; object c; return l.Count + " " + l[0].EffectId + (l[0].Params.TryGetValue("color", out c) ? " " + c : "") + " " + DefaultProfile.Build().ZoneDesign(ZoneIds.Keyboard).Mode; };
            ZoneInfo.SetCurrent(new[] { colors }, keyboardOnly);
            string still = keyboard();
            ZoneInfo.SetCurrent(new[] { colors });
            string streams = keyboard();
            // and Software mode, the first installation's, only where the device takes frames: the other has no such mode
            if (still != "1 static #ffffff Auto" || streams != "2 hwDisco Software") Fail("default profile", "a keyboard that only keeps colors gets " + still + " (want 1 static #ffffff Auto), one that takes frames " + streams + " (want 2 hwDisco Software)");
        }
        finally { ReferenceMachine.MakeCurrent(); }

        // Orbits: the outermost planet is on the zone in every frame and swings to both of its ends.
        // Its place is checked on every zone; that it lights a LED in every frame on the strips and grids, whose LEDs cover
        // them evenly (the keyboard has gaps between its key blocks and above its function row, which the planet crosses)
        var planet = new Dictionary<string, object>(); planet["count"] = 1.0; planet["trail"] = 0.0; planet["sun"] = "#000000"; planet["bg"] = "#000000";
        IEffect orbits = EffectRegistry.Get("orbits");
        foreach (ZoneInfo z in new[] { kb, bar, StripZone(52), GridZone(8, 8, 1), GridZone(20, 6, 1), GridZone(6, 20, 1) })
        {
            RenderContext c = Ctx(orbits, z, planet);
            int empty = 0, off = 0; bool left = false, right = false;
            for (int f = 0; f < 600; f++)
            {
                StepAt(orbits, c, f / 10.0, f == 0 ? 0 : 0.1);
                double px = ((double[])c.State.Extra.GetType().GetField("Px").GetValue(c.State.Extra))[0];
                double py = ((double[])c.State.Extra.GetType().GetField("Py").GetValue(c.State.Extra))[0];
                if (px < 0 || px > 1 || py < 0 || py > 1) off++;
                bool any = false;
                for (int i = 0; i < z.Leds.Length; i++)
                {
                    if (c.Rgb[i * 3] + c.Rgb[i * 3 + 1] + c.Rgb[i * 3 + 2] <= 30) continue;
                    any = true;
                    if (z.Leds[i].X < 0.2) left = true;
                    if (z.Leds[i].X > 0.8) right = true;
                }
                if (!any) empty++;
            }
            string where = "orbits [" + (z.Type == ZoneType.Matrix ? "grid " + z.Columns + " x " + z.Rows : z.Id + ", " + z.Leds.Length + " LEDs") + "]";
            if (off > 0) Fail(where, "the outermost planet is off the zone in " + off + " of 600 frames");
            if (empty > 0 && z.Type != ZoneType.Keyboard) Fail(where, "the outermost planet lights no LED in " + empty + " of 600 frames");
            if (!left || !right) Fail(where, "the outermost planet never reaches the zone's " + (left ? "right" : "left") + " fifth");
        }

        // Music pulse's Radial: the light reaches the farthest LED as the level reaches 1, not before
        // (the level held in the effect's state; the gain so low that what the laptop plays cannot lift it)
        var pulse = new Dictionary<string, object>(); pulse["radial"] = true; pulse["floor"] = 0.0; pulse["gain"] = 0.2; pulse["beatColor"] = "#000000";
        pulse["colors"] = new List<object> { "#ffffff" };
        IEffect audio = EffectRegistry.Get("audioPulse");
        foreach (ZoneInfo z in new[] { kb, bar, logo, StripZone(52), GridZone(8, 8, 1), GridZone(20, 6, 1), GridZone(6, 20, 1) })
        {
            string where = "audioPulse [" + (z.Type == ZoneType.Matrix ? "grid " + z.Columns + " x " + z.Rows : z.Id + ", " + z.Leds.Length + " LEDs") + "]";
            foreach (double level in new[] { 0.5, 0.95, 1.0 })
            {
                RenderContext c = Ctx(audio, z, pulse);
                c.State.A = new[] { level, 0.0, 0.0 };
                StepAt(audio, c, 1, 0);
                int full = (int)(255 * level), below = 0, at = 0;
                for (int i = 0; i < z.Leds.Length; i++) { if (c.Rgb[i * 3] >= full) at++; else if (c.Rgb[i * 3] < full - 2) below++; }
                string lv = level.ToString(Invariant);
                if (at == 0) Fail(where, "at level " + lv + " no LED is lit at the level");
                if (level < 1 && below == 0 && z.Leds.Length > 1) Fail(where, "at level " + lv + " the whole zone is lit: the light reached the farthest LED before the level reached 1");
                if (level >= 1 && below > 0) Fail(where, "at level 1 " + below + " LEDs are still below it");
            }
        }

        Console.WriteLine("Zone-tuned numbers: " + (_fail == before ? "ok" : (_fail - before) + " failed"));
    }

    /// <summary>
    /// Effects that mean "one key row" on a keyboard whose rows are not all 1 high - the
    /// reference keyboard's: a function row 0.61 high and main rows 1 apart within thousandths:
    /// - the peak marker's row stretch (EffectSupport.RowStretch, Equalizer and Music spectrum): at every height exactly
    ///   one row of LEDs holds it (half a key unit either way - 1 / 5.608 of the height there - left 0.0004 of the height
    ///   between the two main rows 1.0025 apart to none, lit two rows together over as much between the rows 0.9975
    ///   apart, and the function row and the number row together over 0.035 of it: measured over 200,000
    ///   heights); a zone without key rows keeps half a key unit either way;
    /// - a row down (EffectSupport.RowPitch): the largest step between two rows' centres there, a key unit elsewhere;
    /// - on the regular grid of its package the main rows are exactly 1 apart, the function row 0.6
    ///   high: a row down is a key unit there too (it was 1.0025 of one), and the edge between the function row and the
    ///   number row is 0.125 of the height exactly - one of the 1999 heights below, which lit both rows while a row's
    ///   edges were worked out from its LED's Y, a float (RowStretch takes the middle of the rows' centres now);
    /// - Key glow's space bar: the keys along its top edge and its ends glow in its place (the row above was out of reach).
    /// </summary>
    static void RowTests()
    {
        int before = _fail;
        ZoneInfo kb = ReferenceMachine.Keyboard;
        LedPoint[] leds = kb.Leds;
        int none = 0, several = 0;
        for (int s = 1; s < 2000; s++)
        {
            double y = s / 2000.0;
            var rows = new HashSet<int>();
            foreach (LedPoint p in leds)
            {
                double top, bottom;
                EffectSupport.RowStretch(kb, p, out top, out bottom);
                if (y >= top && y < bottom) rows.Add(p.Row);
            }
            if (rows.Count == 0) none++;
            else if (rows.Count > 1) several++;
        }
        if (none > 0 || several > 0)
            Fail("row stretch", "on the reference keyboard " + none + " of 1999 heights are held by no key row and " + several + " by more than one");
        ZoneInfo square = OffsetZone(6.0, 6.0);
        double t0, b0;
        EffectSupport.RowStretch(square, square.Leds[0], out t0, out b0);
        double half = EffectSupport.KeyPitch(square) * 0.5;
        if (t0 != square.Leds[0].Y - half || b0 != square.Leds[0].Y + half)
            Fail("row stretch", "a matrix does not keep half a key unit either way (" + t0.ToString("R", CultureInfo.InvariantCulture) + " .. " + b0.ToString("R", CultureInfo.InvariantCulture) + ")");
        double most = 0;
        for (int r = 1; r < kb.Rows; r++) most = Math.Max(most, kb.Layout.RowCentre(r) - kb.Layout.RowCentre(r - 1));
        if (Math.Abs(EffectSupport.RowPitch(kb) - most / kb.Height) > 1e-12 || EffectSupport.RowPitch(kb) < EffectSupport.KeyPitch(kb) - 1e-12
            || EffectSupport.RowPitch(square) != EffectSupport.KeyPitch(square))
            Fail("row pitch", "the reference keyboard's row " + EffectSupport.RowPitch(kb).ToString("R", CultureInfo.InvariantCulture) + " (its largest step " + (most / kb.Height).ToString("R", CultureInfo.InvariantCulture)
                 + ", a key unit " + EffectSupport.KeyPitch(kb).ToString("R", CultureInfo.InvariantCulture) + "), a matrix's " + EffectSupport.RowPitch(square).ToString("R", CultureInfo.InvariantCulture));

        // Key glow: the space bar pressed, one frame - the keys that glow in its place
        IEffect glow = EffectRegistry.Get("keyGlow");
        RenderContext ctx = NewCtx(kb, leds, new EffectParams(EffectParams.WithDefaults(null, glow.Params)), 1234);
        var input = new InputFrame();
        input.Held = new bool[leds.Length];
        int vSpace = kb.Layout.VirtualKeyFromScan(0x39, false);
        LedPoint sp = kb.Layout.VirtualPoint(vSpace);
        input.Led[0] = -1; input.Down[0] = true; input.Age[0] = 0.005; input.X[0] = sp.X; input.Y[0] = sp.Y;
        input.HalfW[0] = kb.Layout.VirtualHalfWidth(vSpace); input.Count = 1;
        ctx.Input = input; ctx.T = 0; ctx.Dt = 0;
        glow.Render(ctx);
        var lit = new List<string>();
        for (int i = 0; i < leds.Length; i++)
            if (ctx.Rgb[i * 3] + ctx.Rgb[i * 3 + 1] + ctx.Rgb[i * 3 + 2] > 0)
            {
                KeyDef k = SelfTestShared.KeyLookup.OfLed(kb.Layout, leds[i].Id);
                lit.Add(k != null ? k.Label : "#" + leds[i].Id);
            }
        lit.Sort(StringComparer.Ordinal);
        string got = string.Join(" ", lit.ToArray());
        if (got != "Alt AltGr B C M N V")
            Fail("keyGlow", "the space bar of the reference keyboard lights " + (got.Length > 0 ? got : "nothing") + " (want Alt, C…M and AltGr: the keys along its top edge and its ends)");

        Console.WriteLine("Key rows: " + (_fail == before ? "ok" : (_fail - before) + " failed"));
    }

    /// <summary>A matrix of the given size whose LEDs lie at the same physical offsets (key units) from its centre.</summary>
    static ZoneInfo OffsetZone(double w, double h)
    {
        double[,] off = { { 2.5, 1 }, { -2, 1.5 }, { 1, -2 }, { -2.8, -0.5 }, { 0.5, 2.5 }, { 2, 0.2 }, { -1, -1 }, { 0.3, -2.7 } };
        var leds = new LedPoint[off.GetLength(0)];
        for (int i = 0; i < leds.Length; i++)
        {
            var p = new LedPoint();
            p.Id = i; p.X = (float)(0.5 + off[i, 0] / w); p.PY = (float)(0.5 + off[i, 1] / h); p.Y = p.PY;
            p.Row = (int)Math.Min(5, Math.Floor(p.PY * 6));
            leds[i] = p;
        }
        return new ZoneInfo("offsets", ZoneType.Matrix, leds, w, h, 6, null);
    }

    /// <summary>A strip of n LEDs spread evenly, as a package's plain id list gives it.</summary>
    static ZoneInfo StripZone(int n)
    {
        var leds = new LedPoint[n];
        for (int i = 0; i < n; i++) { var p = new LedPoint(); p.Id = i; p.X = n > 1 ? (float)i / (n - 1) : 0.5f; p.Y = 0.5f; p.PY = 0.5f; leds[i] = p; }
        return new ZoneInfo("strip", ZoneType.Strip, leds, n, 1, 1, null);
    }

    /// <summary>
    /// A strip of n LEDs a package places upright - each at x 0.5 and one under the
    /// other, in a size of 1 x n (the devices guide lets a package place a strip's LEDs; PlacedStripTests makes its own).
    /// </summary>
    static ZoneInfo UprightStrip(int n)
    {
        var leds = new List<string>();
        for (int i = 0; i < n; i++) leds.Add("{ \"led\": " + i.ToString(Invariant) + ", \"x\": 0.5, \"y\": " + (i + 0.5).ToString(Invariant) + " }");
        Package pk = Package.FromJson("{ \"id\": \"upright\", \"type\": \"device\", \"name\": \"Upright\", \"version\": \"1.0.0\", \"requires\": { \"driver\": \"simulator\" }, \"zones\": [ "
            + "{ \"id\": \"upright\", \"type\": \"strip\", \"size\": [1, " + n.ToString(Invariant) + "], \"leds\": [" + string.Join(", ", leds.ToArray()) + "] } ] }", PackageSource.Embedded, "test", null);
        string err;
        ZoneInfo z = DevicePackages.Zone(pk, "upright", ProgramLimits.Model, out err);
        if (z == null) throw new InvalidOperationException(err);
        return z;
    }

    /// <summary>One frame of an effect at t seconds, fresh state, the defaults with one setting changed (key may be null).</summary>
    static byte[] FrameAt(string id, ZoneInfo zone, Dictionary<string, object> prm, double t)
    {
        IEffect fx = EffectRegistry.Get(id);
        RenderContext ctx = NewCtx(zone, zone.Leds, new EffectParams(EffectParams.WithDefaults(prm, fx.Params)), 1234);
        ctx.T = t;
        fx.Render(ctx);
        return ctx.Rgb;
    }

    /// <summary>A field of the parameter cache an effect keeps in EffectState.Extra after one frame with key = value.</summary>
    static string CfgValue(string id, ZoneInfo zone, string key, double value, string field)
    {
        IEffect fx = EffectRegistry.Get(id);
        var prm = new Dictionary<string, object>(); prm[key] = value;
        RenderContext ctx = NewCtx(zone, zone.Leds, new EffectParams(EffectParams.WithDefaults(prm, fx.Params)), 7);
        fx.Render(ctx);
        object extra = ctx.State.Extra;
        System.Reflection.FieldInfo f = extra != null ? extra.GetType().GetField(field) : null;
        if (f == null && extra != null)
        {
            // an effect that keeps its live data beside the cache (a Live object, IKeepsStateOnEdit): its Cfg
            System.Reflection.FieldInfo inner = extra.GetType().GetField("Cfg");
            extra = inner != null ? inner.GetValue(extra) : null;
            f = extra != null ? extra.GetType().GetField(field) : null;
        }
        return f != null ? Convert.ToString(f.GetValue(extra), CultureInfo.InvariantCulture) : "?";
    }

    /// <summary>A number of an effect's parameter cache (its Cfg) on a zone, at its defaults (CfgValue).</summary>
    static double CfgNumber(string id, ZoneInfo zone, string field)
    {
        return double.Parse(CfgValue(id, zone, "speed", 1.0, field), CultureInfo.InvariantCulture);
    }

    /// <summary>The start delay of the welcome sweep in a profile's keyboard start-up trigger ("0" without one).</summary>
    static string StartupWait(Profile p)
    {
        foreach (Layer l in p.ZoneDesign(ZoneIds.Keyboard).Layers)
            if (l.IsTrigger && l.HasCondition(TriggerKinds.Startup))
                foreach (Layer c in l.Children)
                {
                    object v;
                    if (c.EffectId == "welcomeSweep") return c.Params != null && c.Params.TryGetValue("delay", out v) ? Convert.ToString(v, CultureInfo.InvariantCulture) : "0";
                }
        return "none";
    }

    /// <summary>
    /// As the app starts (AppContext): the machine's zones are set (recognition), then a fresh
    /// installation's folder gets its profile, and the start-up wait of that file is read back. A temporary data folder of its own, removed afterwards; the caller sets the zones back. noFrames:
    /// the zones whose device takes no frames (null: none), as the app gives them.
    /// </summary>
    static string StarterFileWait(ZoneInfo[] zones, string[] noFrames)
    {
        string tmp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "rgbm-starter-test-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        try
        {
            ZoneInfo.SetCurrent(zones, noFrames);
            string name = new AppStore(tmp).FirstProfile();
            Profile p = new AppStore(tmp).LoadProfile(name);   // read from the file, as the next start does
            return p != null ? StartupWait(p) : "unreadable";
        }
        catch (Exception ex) { return "(" + ex.Message + ")"; }
        finally { try { System.IO.Directory.Delete(tmp, true); } catch { } }
    }

    /// <summary>
    /// A staged effect must let what it started finish: no fade may be cut off by the end of its stage and
    /// jump when the next one begins. Dissolve "hitches for a moment right at the color changes" -
    /// its count of converted LEDs stopped at the number of LEDs, so the LEDs that started last (14 of 98 keys with
    /// the default softness, all but one at softness 1) hung between two colors for the whole rest and snapped to
    /// the new color the instant the next dissolve began. The same class, found by scanning every effect for frames
    /// in which many LEDs jump at once: a Sweep that restarts at the first edge cut its halo off (36 keys), a Comet
    /// that wraps around its head, the Car Welcome sweeps their trails at the turn and at the end (9 keys).
    /// </summary>
    static void StageTests()
    {
        int before = _fail;
        foreach (string zoneId in new[] { ZoneIds.Keyboard, ZoneIds.Bar })
        {
            NoMassJump("dissolve", zoneId, null, null);
            NoMassJump("dissolve", zoneId, "softness", 1.0);
            NoMassJump("dissolve", zoneId, "softness", 0.5);
            NoMassJump("sweep", zoneId, null, null);
            NoMassJump("sweep", zoneId, "bounce", true);
            NoMassJump("comet", zoneId, null, null);
            NoMassJump("comet", zoneId, "bounce", false);
            NoMassJump("carWelcome", zoneId, null, null);
            NoMassJump("carWelcome", zoneId, "segments", 12.0);
            DissolveCompletes(zoneId, 0.15);
            DissolveCompletes(zoneId, 1.0);
            // the same class in effects whose lights come up crisply by design - so only a DROP is
            // a fault there: what was lit may fade, it may not be switched off half-way
            NoMassDrop("cascade", zoneId, null, null);
            NoMassDrop("cascade", zoneId, "fade", 4.0);
            NoMassDrop("cascade", zoneId, "gap", 0.0);
            NoMassDrop("welcomeSweep", zoneId, "width", 0.3);
            NoMassDrop("meteor", zoneId, "tail", 1.0);
            NoMassDrop("warp", zoneId, "length", 0.8);
            NoMassDrop("candle", zoneId, "depth", 1.0);
        }
        Console.WriteLine("Stage tests: " + (_fail == before ? "ok" : (_fail - before) + " failed"));
    }

    /// <summary>Twenty seconds at 120 fps: in no frame may more than one LED change by more than 120 of 765.</summary>
    static void NoMassJump(string id, string zoneId, string key, object value)
    {
        string tag = id + " [" + zoneId + "] " + (key == null ? "defaults" : key + " = " + Convert.ToString(value, CultureInfo.InvariantCulture));   // ("softness = 0,5" on a Turkish Windows)
        try
        {
            LedPoint[] leds = LedsOf(zoneId);
            IEffect fx = EffectRegistry.Get(id);
            var prm = new Dictionary<string, object>(); if (key != null) prm[key] = value;
            RenderContext ctx = NewCtx(ReferenceMachine.Zone(zoneId, leds), leds, new EffectParams(EffectParams.WithDefaults(prm, fx.Params)), 11);
            byte[] prev = null; int worst = 0; double at = 0;
            for (int f = 0; f < 2400; f++)
            {
                ctx.T = f / 120.0; ctx.Dt = 1 / 120.0;
                Array.Clear(ctx.Rgb, 0, ctx.Rgb.Length);
                fx.Render(ctx);
                if (prev != null)
                {
                    int jumped = 0;
                    for (int i = 0; i < leds.Length; i++)
                    {
                        int o = i * 3;
                        if (Math.Abs(prev[o] - ctx.Rgb[o]) + Math.Abs(prev[o + 1] - ctx.Rgb[o + 1]) + Math.Abs(prev[o + 2] - ctx.Rgb[o + 2]) > 120) jumped++;
                    }
                    if (jumped > worst) { worst = jumped; at = ctx.T; }
                }
                prev = (byte[])ctx.Rgb.Clone();
            }
            if (worst > 1) Fail(tag, worst + " LEDs jump at once at t = " + at.ToString("0.00", CultureInfo.InvariantCulture) + " s (a fade cut off at a stage boundary)");
        }
        catch (Exception ex) { Fail(tag, ex.GetType().Name + ": " + ex.Message); }
    }

    /// <summary>Twenty seconds at 60 fps: in no frame may a twelfth of the LEDs (at least four) lose more than 120 of 765 at once.</summary>
    static void NoMassDrop(string id, string zoneId, string key, object value)
    {
        string tag = id + " [" + zoneId + "] " + (key == null ? "defaults" : key + " = " + Convert.ToString(value, CultureInfo.InvariantCulture));   // ("softness = 0,5" on a Turkish Windows)
        try
        {
            LedPoint[] leds = LedsOf(zoneId);
            IEffect fx = EffectRegistry.Get(id);
            var prm = new Dictionary<string, object>(); if (key != null) prm[key] = value;
            RenderContext ctx = NewCtx(ReferenceMachine.Zone(zoneId, leds), leds, new EffectParams(EffectParams.WithDefaults(prm, fx.Params)), 4242);
            byte[] prev = null; int worst = 0; double at = 0;
            for (int f = 0; f < 1200; f++)
            {
                ctx.T = f / 60.0; ctx.Dt = f == 0 ? 0 : 1 / 60.0;
                Array.Clear(ctx.Rgb, 0, ctx.Rgb.Length);
                fx.Render(ctx);
                if (prev != null)
                {
                    int dropped = 0;
                    for (int i = 0; i < leds.Length; i++)
                    {
                        int o = i * 3;
                        int down = Math.Max(0, prev[o] - ctx.Rgb[o]) + Math.Max(0, prev[o + 1] - ctx.Rgb[o + 1]) + Math.Max(0, prev[o + 2] - ctx.Rgb[o + 2]);
                        int up = Math.Max(0, ctx.Rgb[o] - prev[o]) + Math.Max(0, ctx.Rgb[o + 1] - prev[o + 1]) + Math.Max(0, ctx.Rgb[o + 2] - prev[o + 2]);
                        if (down > 120 && down > up) dropped++;
                    }
                    if (dropped > worst) { worst = dropped; at = ctx.T; }
                }
                prev = (byte[])ctx.Rgb.Clone();
            }
            if (worst >= Math.Max(4, leds.Length / 12)) Fail(tag, worst + " LEDs lose their light at once at t = " + at.ToString("0.00", CultureInfo.InvariantCulture) + " s (something that was still glowing was switched off)");
        }
        catch (Exception ex) { Fail(tag, ex.GetType().Name + ": " + ex.Message); }
    }

    /// <summary>During Dissolve's rest every LED wears the one new color.</summary>
    static void DissolveCompletes(string zoneId, double softness)
    {
        string tag = "dissolve [" + zoneId + "] softness " + Inv(softness) + ": rest";
        try
        {
            LedPoint[] leds = LedsOf(zoneId);
            IEffect fx = EffectRegistry.Get("dissolve");
            var prm = new Dictionary<string, object>(); prm["softness"] = softness;
            RenderContext ctx = NewCtx(ReferenceMachine.Zone(zoneId, leds), leds, new EffectParams(EffectParams.WithDefaults(prm, fx.Params)), 7);
            const double period = 2.0, cycle = 2.6;   // the defaults: 2.0 s per dissolve + 0.6 s rest
            for (int f = 0; f < (int)(cycle * 3 * 60); f++)
            {
                double t = f / 60.0;
                ctx.T = t; ctx.Dt = 1 / 60.0;
                fx.Render(ctx);
                double inCycle = t - Math.Floor(t / cycle) * cycle;
                if (inCycle < period + 0.02 || inCycle > cycle - 0.02) continue;
                for (int i = 1; i < leds.Length; i++)
                    if (ctx.Rgb[i * 3] != ctx.Rgb[0] || ctx.Rgb[i * 3 + 1] != ctx.Rgb[1] || ctx.Rgb[i * 3 + 2] != ctx.Rgb[2])
                    { Fail(tag, "LED " + i + " has not reached the new color at t = " + t.ToString("0.00", CultureInfo.InvariantCulture) + " s (it would snap when the next dissolve starts)"); return; }
            }
        }
        catch (Exception ex) { Fail(tag, ex.GetType().Name + ": " + ex.Message); }
    }

    // ------------------------------------------------------------------ where the moving effects turn

    /// <summary>
    /// (Juggle's dots waited too long at the far left and right of the
    /// keyboard) Where the moving effects turn, and how long they stay near an end. On a strip of 52 LEDs (StripZone), 60 s
    /// at 120 frames a second with their defaults - Juggle with one dot, Sweep bouncing, Scanner with and without its ease
    /// -, the LED a moving thing lights brightest in each frame (by its brightest channel; Collision's two pulses by their
    /// own, the left one's red and the right one's blue - EdgeCheck):
    /// - it reaches the first and the last LED (Collision's left pulse the first, its right one the last);
    /// - it turns on the end LED's centre: while the end LED is the brightest its level rises to one peak and falls (a dip
    ///   between two peaks is a thing that went on past the LED and came back), and that peak is as bright as the ones it
    ///   gives the LEDs inside as it passes them (one that turned before the end LED lit it less);
    /// - its dwell near an end: how many frames the end LED is the brightest against an inner LED's share of the other
    ///   frames. A sharp turn at a constant pace gives half (the end LED is passed once a there-and-back, an inner one
    ///   twice): Comet, Sweep, Scanner without its ease, Collision, Bouncing ball - 0.3 to 0.75. Juggle's soft turn and
    ///   Scanner's eased one (EffectSupport.SoftTurn) about 1: on this strip half a LED is 0.0098 of the
    ///   way, within which SoftTurn stays 1.94 % of a swing, an inner LED's share 1.92 % - 0.75 to 1.5, where the pendulum
    ///   they swung like stayed 6.3 % and a sharp turn 0.98 % (0.5).
    /// Screensaver and Paddle ball are games on a picture of cells, the strip's 52 x 3 (they are not offered on a strip,
    /// but run there - IRowsEffect -, and their walls are the same on every picture), whose things are several equally
    /// bright cells - the block's four, the ball beside the paddles: their own state is read (GameEdgeCheck), the block's
    /// left edge and the ball's centre in cells, the strip's LEDs one a cell; with a
    /// mask they play inside the box of its cells (GameMaskCheck). And the walls are the LEDs a layer
    /// covers: with the mask on LEDs 10 to 40 the things stay on them and reach both ends (WallsOfMask), and the effects'
    /// walls are those LEDs' places, again after the mask changes; Car welcome lights' soft
    /// front is as many LEDs wide there as without a mask, and it has no more segments than the LEDs it covers;
    /// a mask narrower than the moving thing (LEDs 24 to 26) gives Juggle, Comet,
    /// Sweep and the ball the strip's walls, and Scanner, Collision and Car welcome lights - whose things grow with their
    /// walls - the mask's (WallsUnder). And Bouncing ball stays within its walls on a grid of 64 x 4 at 10
    /// frames a second and speed 5, where a frame moves it farther than the grid's height.
    /// </summary>
    static void EdgeTurnTests()
    {
        int before = _fail;
        ZoneInfo strip = StripZone(52);
        var oneDot = new Dictionary<string, object>(); oneDot["count"] = 1.0;
        var bouncing = new Dictionary<string, object>(); bouncing["bounce"] = true;
        var noEase = new Dictionary<string, object>(); noEase["ease"] = false;
        const double SharpLow = 0.3, SharpHigh = 0.75, SoftLow = 0.75, SoftHigh = 1.5;
        EdgeCheck("juggle", strip, oneDot, -1, SoftLow, SoftHigh);
        EdgeCheck("scanner", strip, null, -1, SoftLow, SoftHigh);
        EdgeCheck("scanner", strip, noEase, -1, SharpLow, SharpHigh);
        EdgeCheck("comet", strip, null, -1, SharpLow, SharpHigh);
        EdgeCheck("sweep", strip, bouncing, -1, SharpLow, SharpHigh);
        EdgeCheck("ball", strip, null, -1, SharpLow, SharpHigh);
        EdgeCheck("collide", strip, null, 0, SharpLow, SharpHigh);   // the left pulse, by its red
        EdgeCheck("collide", strip, null, 2, SharpLow, SharpHigh);   // the right one, by its blue
        GameEdgeCheck("dvd", strip, 0, 48, null);                    // the block's left edge: four cells wide on 52
        GameEdgeCheck("pong", strip, 1, 50, "Flash");                // the ball between the paddles, while it is in play
        GameMaskCheck("dvd", strip);                                 // inside the box of a mask's cells
        GameMaskCheck("pong", strip);
        foreach (string id in new[] { "juggle", "comet", "scanner", "sweep", "collide", "ball", "carWelcome" }) WallsOfMask(id, strip);
        // Car welcome lights with the mask on LEDs 10 to 40 and 40 segments asked: its soft
        // front is as many LEDs wide as without a mask (1.5 / 52 of the strip's 51 LED steps, 1.47 LEDs - it was 0.87),
        // and it has no more segments than the 31 LEDs it covers (it kept 40: nine without a LED of their own)
        {
            IEffect welcome = EffectRegistry.Get("carWelcome");
            var asked = new Dictionary<string, object>(); asked["segments"] = 40.0;
            RenderContext ctx = Ctx(welcome, strip, asked);
            var covered = new int[31];
            for (int k = 0; k < covered.Length; k++) covered[k] = 10 + k;
            ctx.Mask = covered;
            StepAt(welcome, ctx, 0, 0);
            object c = ctx.State.Extra;
            double soft = (double)c.GetType().GetField("Soft").GetValue(c), min = (double)c.GetType().GetField("Min").GetValue(c);
            double max = (double)c.GetType().GetField("Max").GetValue(c), segments = (double)c.GetType().GetField("Segments").GetValue(c);
            double frontLeds = soft * (max - min) / (strip.Leds[1].X - strip.Leds[0].X);   // the front's width ("along" × the walls' span) in LED steps
            if (Math.Abs(frontLeds - 1.5 * 51 / 52) > 1e-4 || segments != 31)
                Fail("carWelcome [strip of 52, a mask on LEDs 10 to 40, 40 segments]", "its soft front is " + frontLeds.ToString("0.000", Invariant) + " LEDs wide (want " + (1.5 * 51 / 52).ToString("0.000", Invariant)
                     + ", as without a mask) and it has " + Inv(segments) + " segments (want 31: the LEDs it covers)");
        }
        // a mask narrower than the moving thing - LEDs 24 to 26, 0.039 of
        // the strip: Juggle's dot (0.1 wide), Comet's head (0.12), Sweep's band (0.12) and the ball (0.4) take the strip's
        // walls, as before that change, and the three LEDs shine as they pass; Scanner, Collision and Car welcome lights, whose
        // things grow with their walls, take the mask's - it spreads over two LED steps, more than the one they need
        foreach (string id in new[] { "juggle", "comet", "sweep", "ball", "scanner", "collide", "carWelcome" })
        {
            bool whole = id == "juggle" || id == "comet" || id == "sweep" || id == "ball";
            double low, high;
            WallsUnder(id, strip, 24, 26, out low, out high);
            double wantLow = whole ? strip.Leds[0].X : strip.Leds[24].X, wantHigh = whole ? strip.Leds[strip.Leds.Length - 1].X : strip.Leds[26].X;
            if (low != wantLow || high != wantHigh)
                Fail(id + " [strip of 52, a mask on LEDs 24 to 26]", "its walls are " + Inv(low) + " .. " + Inv(high) + ", not " + Inv(wantLow) + " .. " + Inv(wantHigh)
                     + (whole ? " (the strip's: the mask is narrower than what moves)" : " (the mask's)"));
        }
        // a frame that moves the ball farther than the extent: its place stays in 0..1 on both axes
        {
            IEffect ball = EffectRegistry.Get("ball");
            var fast = new Dictionary<string, object>(); fast["speed"] = 5.0;
            RenderContext ctx = Ctx(ball, GridZone(64, 4, 1), fast);
            int outside = 0; double low = 1, high = 0;
            for (int f = 0; f <= 200; f++)
            {
                StepAt(ball, ctx, f / 10.0, f == 0 ? 0 : 0.1);
                double[] a = ctx.State.A;
                if (a[0] < 0 || a[0] > 1 || a[1] < 0 || a[1] > 1) outside++;
                low = Math.Min(low, a[1]); high = Math.Max(high, a[1]);
            }
            if (outside > 0 || low > 0.25 || high < 0.75)
                Fail("ball [grid 64 x 4, 10 fps, speed 5]", "the ball's place is outside its walls in " + outside + " of 201 frames (its height went " + Inv(low) + " .. " + Inv(high) + "): a frame's move is folded back however far it goes");
        }
        Console.WriteLine("Edge turns: " + (_fail == before ? "ok" : (_fail - before) + " failed"));
    }

    /// <summary>
    /// One moving thing on a strip (EdgeTurnTests): 60 s at 120 frames a second; channel = the channel it is known by (0
    /// red, 2 blue: Collision's left and right pulse, whose wall is the first and the last LED - the right one's ties go
    /// to the LED nearer that end) or -1 for the brightest of the three (it reaches and turns on both ends); low .. high =
    /// the range its dwell near an end must lie in.
    /// </summary>
    static void EdgeCheck(string id, ZoneInfo zone, Dictionary<string, object> prm, int channel, double low, double high)
    {
        string tag = id + " [strip of " + zone.Leds.Length + "]";
        if (prm != null) foreach (KeyValuePair<string, object> kv in prm) tag += " " + kv.Key + " = " + Convert.ToString(kv.Value, CultureInfo.InvariantCulture);
        if (channel == 0) tag += ", the left pulse"; else if (channel == 2) tag += ", the right pulse";
        try
        {
            IEffect fx = EffectRegistry.Get(id);
            RenderContext ctx = Ctx(fx, zone, prm);
            int n = zone.Leds.Length;
            bool right = channel == 2;
            var at = new List<int>(); var level = new List<int>();
            for (int f = 0; f <= 7200; f++)
            {
                StepAt(fx, ctx, f / 120.0, f == 0 ? 0 : 1 / 120.0);
                int v;
                at.Add(BrightestLed(ctx.Rgb, channel, right, out v));
                level.Add(v);
            }
            var ends = new List<int>();
            if (channel != 2) ends.Add(0);
            if (channel != 0) ends.Add(n - 1);
            // every LED's frames as the brightest, and the highest level it had then
            var frames = new int[n]; var peak = new int[n];
            for (int k = 0; k < at.Count; k++) { frames[at[k]]++; peak[at[k]] = Math.Max(peak[at[k]], level[k]); }
            int innerFrames = 0, innerLeds = 0;
            var innerPeaks = new List<int>();
            for (int i = 1; i < n - 1; i++) if (frames[i] > 0) { innerFrames += frames[i]; innerLeds++; innerPeaks.Add(peak[i]); }
            if (innerLeds == 0) { Fail(tag, "the brightest LED never is one inside the strip"); return; }
            int innerPeak = Percentile(innerPeaks, 0.5);
            foreach (int end in ends)
            {
                string which = end == 0 ? "first" : "last";
                if (frames[end] == 0) { Fail(tag, "never reaches the " + which + " LED"); continue; }
                // a dip while the end LED is the brightest: below the highest level before it and the highest after it in
                // the same run of frames, by more than 6 levels
                string dip = null;
                for (int k = 0; k < at.Count && dip == null; )
                {
                    if (at[k] != end) { k++; continue; }
                    int start = k;
                    while (k < at.Count && at[k] == end) k++;
                    var after = new int[k - start + 1];
                    for (int j = k - 1; j >= start; j--) after[j - start] = Math.Max(after[j - start + 1], level[j]);
                    int highest = -1;
                    for (int j = start; j < k; j++)
                    {
                        if (level[j] + 6 < Math.Min(highest, after[j - start + 1])) { dip = "its level dips to " + level[j] + " between " + highest + " and " + after[j - start + 1] + " at t = " + Inv(Math.Round(j / 120.0, 2)) + " s"; break; }
                        highest = Math.Max(highest, level[j]);
                    }
                }
                if (dip != null) Fail(tag, "goes on past the " + which + " LED's centre and comes back while that LED is the brightest: " + dip);
                if (peak[end] < 0.92 * innerPeak) Fail(tag, "turns before the " + which + " LED's centre: it lights that LED up to " + peak[end] + ", the LEDs inside up to " + innerPeak + " (the median of their highest)");
                double dwell = frames[end] / ((double)innerFrames / innerLeds);
                if (dwell < low || dwell > high)
                    Fail(tag, "near the " + which + " LED: that LED is the brightest " + dwell.ToString("0.00", Invariant) + " times as long as an inner LED (" + frames[end] + " frames of " + at.Count + ", an inner LED " + ((double)innerFrames / innerLeds).ToString("0.0", Invariant)
                         + "; want " + Inv(low) + " .. " + Inv(high) + ")");
            }
        }
        catch (Exception ex) { Fail(tag, ex.GetType().Name + ": " + ex.Message); }
    }

    /// <summary>
    /// The LED a moving thing lights brightest in a frame and its level: by one channel (0 .. 2) or by the brightest of the
    /// three (-1); of two as bright the first - or, fromRight, the last.
    /// </summary>
    static int BrightestLed(byte[] rgb, int channel, bool fromRight, out int level)
    {
        int n = rgb.Length / 3, best = 0;
        level = -1;
        for (int k = 0; k < n; k++)
        {
            int i = fromRight ? n - 1 - k : k, o = i * 3;
            int v = channel >= 0 ? rgb[o + channel] : Math.Max(rgb[o], Math.Max(rgb[o + 1], rgb[o + 2]));
            if (v > level) { level = v; best = i; }
        }
        return best;
    }

    /// <summary>
    /// A game's moving thing on a strip, by its state (EdgeTurnTests): its X (cells; the strip's LEDs one a cell) over 60 s
    /// at 120 frames a second stays within lo .. hi, reaches both within a twentieth of a cell, and its dwell near each -
    /// the frames within half a cell of it against an inner cell's - is a sharp turn's at its pace (0.25 to 0.8). playField
    /// = a field above 0 while the thing is not in play (Paddle ball's Flash: the side that missed lights up), or null.
    /// </summary>
    static void GameEdgeCheck(string id, ZoneInfo zone, int lo, int hi, string playField)
    {
        string tag = id + " [strip of " + zone.Leds.Length + "]";
        try
        {
            IEffect fx = EffectRegistry.Get(id);
            RenderContext ctx = Ctx(fx, zone, null);
            var cells = new int[hi - lo + 1];   // the frames at each cell: the first and the last are half a cell (the walls)
            int outside = 0;
            double least = double.MaxValue, most = double.MinValue;
            for (int f = 0; f <= 7200; f++)
            {
                StepAt(fx, ctx, f / 120.0, f == 0 ? 0 : 1 / 120.0);
                object c = ctx.State.Extra;
                if (playField != null && (double)c.GetType().GetField(playField).GetValue(c) > 0) continue;
                double x = (double)c.GetType().GetField("X").GetValue(c);
                if (x < lo - 1e-9 || x > hi + 1e-9) outside++;
                least = Math.Min(least, x); most = Math.Max(most, x);
                cells[Math.Max(0, Math.Min(cells.Length - 1, (int)Math.Round(x - lo)))]++;
            }
            if (outside > 0) Fail(tag, "its place is past its walls (" + lo + " .. " + hi + ") in " + outside + " frames (it went " + Inv(least) + " .. " + Inv(most) + ")");
            if (least > lo + 0.05 || most < hi - 0.05) Fail(tag, "never reaches its walls: it went " + Inv(least) + " .. " + Inv(most) + " of " + lo + " .. " + hi);
            int inner = 0;
            for (int k = 1; k < cells.Length - 1; k++) inner += cells[k];
            double cell = (double)inner / (cells.Length - 2);
            foreach (int k in new[] { 0, cells.Length - 1 })
            {
                double dwell = cells[k] / cell;
                if (dwell < 0.25 || dwell > 0.8) Fail(tag, "near its wall at " + (lo + k) + ": " + cells[k] + " frames, " + dwell.ToString("0.00", Invariant) + " times an inner cell's " + cell.ToString("0.0", Invariant) + " (want 0.25 .. 0.8)");
            }
        }
        catch (Exception ex) { Fail(tag, ex.GetType().Name + ": " + ex.Message); }
    }

    /// <summary>
    /// Screensaver and Paddle ball on a strip of 52 with a layer's mask
    /// on LEDs 10 to 40 (EdgeTurnTests): 60 s at 60 frames a second, they light no LED off the covered ones (above 40 on its
    /// brightest channel: the backgrounds are darker) and light both of their ends - the block's cells and the paddles stand
    /// on LEDs 10 and 40. They played over the whole strip, the mask a window on them.
    /// </summary>
    static void GameMaskCheck(string id, ZoneInfo zone)
    {
        string tag = id + " [strip of " + zone.Leds.Length + ", a mask on LEDs 10 to 40]";
        try
        {
            IEffect fx = EffectRegistry.Get(id);
            RenderContext ctx = Ctx(fx, zone, null);
            var mask = new int[31];
            for (int k = 0; k < mask.Length; k++) mask[k] = 10 + k;
            ctx.Mask = mask;
            int outside = 0;
            bool first = false, last = false;
            for (int f = 0; f <= 3600; f++)
            {
                StepAt(fx, ctx, f / 60.0, f == 0 ? 0 : 1 / 60.0);
                for (int i = 0; i < zone.Leds.Length; i++)
                {
                    int o = i * 3, v = Math.Max(ctx.Rgb[o], Math.Max(ctx.Rgb[o + 1], ctx.Rgb[o + 2]));
                    if (v <= 40) continue;
                    if (i < 10 || i > 40) outside++;
                    if (i == 10) first = true;
                    if (i == 40) last = true;
                }
            }
            if (outside > 0 || !first || !last)
                Fail(tag, "it lights LEDs off the covered ones " + outside + " times in 60 s" + (first && last ? "" : ", and never LED " + (first ? "40" : "10"))
                     + " (want inside LEDs 10 to 40, both of their ends lit)");
        }
        catch (Exception ex) { Fail(tag, ex.GetType().Name + ": " + ex.Message); }
    }

    /// <summary>
    /// A moving effect on a strip of 52 with a layer's mask on LEDs 10 to 40 (EdgeTurnTests):
    /// its walls - its cache's Min and Max, the ball's MinX and MaxX - are those LEDs' places, and after the mask changes to
    /// LEDs 5 to 30 (another array, as the compositor makes one) theirs; 30 s at 120 frames a second with the first mask,
    /// the LED it lights brightest stays on the covered ones and reaches both of their ends (Collision's pulses by their
    /// channels, as EdgeCheck has them; Car welcome lights' sweeps run on past the ends by design - its walls are read).
    /// </summary>
    static void WallsOfMask(string id, ZoneInfo zone)
    {
        string tag = id + " [strip of " + zone.Leds.Length + ", a mask on LEDs 10 to 40]";
        try
        {
            IEffect fx = EffectRegistry.Get(id);
            var prm = new Dictionary<string, object>();
            if (id == "juggle") prm["count"] = 1.0;
            if (id == "sweep") prm["bounce"] = true;
            RenderContext ctx = Ctx(fx, zone, prm);
            var mask = new int[31];
            for (int k = 0; k < mask.Length; k++) mask[k] = 10 + k;
            ctx.Mask = mask;
            string minField = id == "ball" ? "MinX" : "Min", maxField = id == "ball" ? "MaxX" : "Max";
            bool track = id != "carWelcome";
            int[] lowest = { int.MaxValue, int.MaxValue }, highest = { -1, -1 };
            int off = 0;
            for (int f = 0; f <= 3600; f++)
            {
                StepAt(fx, ctx, f / 120.0, f == 0 ? 0 : 1 / 120.0);
                if (!track) continue;
                for (int p = 0; p < (id == "collide" ? 2 : 1); p++)
                {
                    int channel = id == "collide" ? (p == 0 ? 0 : 2) : -1, v;
                    int led = BrightestLed(ctx.Rgb, channel, channel == 2, out v);
                    if (led < 10 || led > 40) off++;
                    lowest[p] = Math.Min(lowest[p], led); highest[p] = Math.Max(highest[p], led);
                }
            }
            object c = ctx.State.Extra;
            double min = (double)c.GetType().GetField(minField).GetValue(c), max = (double)c.GetType().GetField(maxField).GetValue(c);
            if (min != zone.Leds[10].X || max != zone.Leds[40].X)
                Fail(tag, "its walls are " + Inv(min) + " .. " + Inv(max) + ", not the covered LEDs' " + Inv(zone.Leds[10].X) + " .. " + Inv(zone.Leds[40].X));
            if (track)
            {
                bool ends = id == "collide" ? lowest[0] == 10 && highest[1] == 40 : lowest[0] == 10 && highest[0] == 40;
                if (off > 0 || !ends)
                    Fail(tag, "the LED it lights brightest is off the covered ones in " + off + " frames" + (id == "collide" ? ", the left pulse from LED " + lowest[0] + ", the right one to LED " + highest[1] : ", from LED " + lowest[0] + " to LED " + highest[0]) + " (want 10 .. 40, both reached)");
            }
            var other = new int[26];
            for (int k = 0; k < other.Length; k++) other[k] = 5 + k;
            ctx.Mask = other;
            StepAt(fx, ctx, 30 + 1 / 120.0, 1 / 120.0);
            c = ctx.State.Extra;
            min = (double)c.GetType().GetField(minField).GetValue(c); max = (double)c.GetType().GetField(maxField).GetValue(c);
            if (min != zone.Leds[5].X || max != zone.Leds[30].X)
                Fail(tag, "after the mask changed to LEDs 5 to 30 its walls are " + Inv(min) + " .. " + Inv(max) + ", not " + Inv(zone.Leds[5].X) + " .. " + Inv(zone.Leds[30].X));
        }
        catch (Exception ex) { Fail(tag, ex.GetType().Name + ": " + ex.Message); }
    }

    /// <summary>
    /// A moving effect's walls (its cache's Min and Max, the ball's MinX and MaxX) after
    /// one frame on a zone with a layer's mask on the LEDs from .. to (indices); its settings as WallsOfMask has them (Juggle
    /// with one dot, Sweep bouncing). NaN where the effect keeps no such walls.
    /// </summary>
    static void WallsUnder(string id, ZoneInfo zone, int from, int to, out double min, out double max)
    {
        min = double.NaN; max = double.NaN;
        IEffect fx = EffectRegistry.Get(id);
        var prm = new Dictionary<string, object>();
        if (id == "juggle") prm["count"] = 1.0;
        if (id == "sweep") prm["bounce"] = true;
        RenderContext ctx = Ctx(fx, zone, prm);
        var mask = new int[to - from + 1];
        for (int k = 0; k < mask.Length; k++) mask[k] = from + k;
        ctx.Mask = mask;
        StepAt(fx, ctx, 0, 0);
        object c = ctx.State.Extra;
        System.Reflection.FieldInfo low = c != null ? c.GetType().GetField(id == "ball" ? "MinX" : "Min") : null, high = c != null ? c.GetType().GetField(id == "ball" ? "MaxX" : "Max") : null;
        if (low == null || high == null) return;
        min = (double)low.GetValue(c); max = (double)high.GetValue(c);
    }

    /// <summary>
    /// Every step of an in-device program is a whole number of the firmware's 160 ms ticks AS AUTHORED (before
    /// DeviceProgram.Compile rounds what is left): the controller changes a color once per tick, so the rest of a
    /// step is a standstill at every color change - 55 of the 59 programs had one once. The tick is
    /// the engine's (DeviceProgram.TickUnits), not the SteelSeries driver's copy of it.
    /// </summary>
    static void CheckTicks(string tag, DeviceProgram prog)
    {
        foreach (ProgramStep s in prog.Steps)
            if (s.Duration < DeviceProgram.TickUnits || s.Duration % DeviceProgram.TickUnits != 0)
            {
                Fail(tag, "a program step of " + s.Duration + " units is not a whole number of " + DeviceProgram.TickUnits + "-unit ticks (the rest is a standstill at its color change)");
                return;
            }
    }

    static bool IsBlack(int[] c) { return c != null && c.Length >= 3 && c[0] == 0 && c[1] == 0 && c[2] == 0; }

    // ------------------------------------------------------------------ the words of the effects

    // a key or a keyboard; "a keyboard" as the case a text names ("≈ one key on a keyboard"); the zone called a keyboard.
    // Case aside in no culture (CultureInvariant): in the Turkish one "I" is not the capital of "i"
    static readonly System.Text.RegularExpressions.Regex KeyWords = new System.Text.RegularExpressions.Regex(@"(?i)\bkeys?\b|\bkeyboards?\b|\bkey-|-keys?\b", System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    static readonly System.Text.RegularExpressions.Regex AKeyboard = new System.Text.RegularExpressions.Regex(@"(?i)\ba keyboard\b", System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    static readonly System.Text.RegularExpressions.Regex TheKeyboard = new System.Text.RegularExpressions.Regex(@"(?i)\bthe keyboard\b|\bthe keys\b", System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    // a vendor's program or one laptop's zones: "GG's Disco Mode", "on the bar", "the bar and the logo", "the lid logo" ...
    static readonly System.Text.RegularExpressions.Regex ReferenceWords = new System.Text.RegularExpressions.Regex(@"\bGG\b|SteelSeries|\bMSI\b|(?i:light bar|on the bar\b|the bar and|\blogo\b|\blid\b|vendor program|favourite)", System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    // the zone called a strip ("How long the strip stays fully lit", "Color of the strip the eye runs
    // along") - "on a strip", a strip's case, is fine; and a share "of the device" that does not say of which size (Fireworks'
    // burst was a share of the device's height, its text said "fraction of the device")
    static readonly System.Text.RegularExpressions.Regex TheStrip = new System.Text.RegularExpressions.Regex(@"(?i)\bthe strip\b", System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    static readonly System.Text.RegularExpressions.Regex AStrip = new System.Text.RegularExpressions.Regex(@"(?i)\ba strip\b", System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    static readonly System.Text.RegularExpressions.Regex BareShare = new System.Text.RegularExpressions.Regex(@"(?i)\bfraction of the (device|zone)\b(?!'s (width|height)| (width|height))", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>
    /// What an effect tells the user must be true on every zone it is offered on. An effect a strip,
    /// a matrix or a single light is offered as well (not Capabilities.NeedsKeys: IRowsEffect ones too, a matrix has no
    /// keys) speaks of LEDs, lights and the zone - "key" and "keyboard" only as a keyboard's case ("0.17 ≈ one key on a
    /// keyboard", "on a keyboard: ..."), never as the zone itself ("the keyboard pulses", "across the keys"); and no effect
    /// names a vendor's program or one laptop's zones (GG, SteelSeries, MSI, "the bar", "the logo"). The texts checked are
    /// the ones the pages show: the name, the description and every setting's label, help, group and choice - and the
    /// transitions' names and help. Until then 68 of these texts broke the rule (66 of the effects', 2 of the transitions',
    /// counted with this rule on the build before) - the reference machine's keyboard, bar and logo on every zone. A
    /// guard for the words, not a proof of the sense: a text may still be wrong in other ways ("the Esc/F row" was a
    /// six-row keyboard's). Nor does an effect every zone is offered call the zone a strip ("the
    /// strip"), and no share "of the device" leaves out whether it is of the width or of the height.
    /// </summary>
    static void ZoneWordsTests()
    {
        int texts = 0, before = _fail;
        foreach (IEffect fx in EffectRegistry.All)
        {
            bool keyboardOnly = Capabilities.NeedsKeys(fx);
            var list = new List<string>();
            list.Add(fx.Name); list.Add(fx.Description);
            foreach (ParamSpec p in fx.Params)
            {
                list.Add(p.Label); list.Add(p.Description); list.Add(p.Group);
                if (p.OptionLabels != null) list.AddRange(p.OptionLabels);
            }
            foreach (string t in list) { if (string.IsNullOrEmpty(t)) continue; texts++; CheckWords("effect " + fx.Id, t, keyboardOnly); }
        }
        foreach (string kind in TransitionKinds.All)
            foreach (bool exit in new[] { false, true })
            {
                texts += 2;
                CheckWords("transition " + kind, TransitionKinds.Name(kind, exit), false);
                CheckWords("transition " + kind, TransitionKinds.Description(kind, exit), false);
            }
        // ok or failed, as every other section's line: it gave the count alone
        Console.WriteLine("Zone words: " + (_fail == before ? "ok" : (_fail - before) + " failed") + " (" + texts + " effect and transition texts)");
    }

    static void CheckWords(string tag, string text, bool keyboardOnly)
    {
        if (ReferenceWords.IsMatch(text)) Fail(tag, "names a vendor's program or one laptop's zones: \"" + text + "\"");
        if (BareShare.IsMatch(text)) Fail(tag, "a share of the device without its size (width or height): \"" + text + "\"");
        // "the strip" only after "a strip": no effect is a strip's alone (Car welcome lights and Scanner called every zone so)
        if (TheStrip.IsMatch(text) && !AStrip.IsMatch(text)) Fail(tag, "calls the zone a strip, but every zone is offered it: \"" + text + "\"");
        if (keyboardOnly) return;
        if (TheKeyboard.IsMatch(text)) Fail(tag, "calls the zone a keyboard, but every zone is offered it: \"" + text + "\"");
        else if (KeyWords.IsMatch(text) && !AKeyboard.IsMatch(text)) Fail(tag, "speaks of keys, but every zone is offered it (say LEDs, or \"on a keyboard\"): \"" + text + "\"");
    }

    // ------------------------------------------------------------------ the effects' own code (21, 26, 7 / 18)

    /// <summary>The top-level type a type is declared in: a Cfg, a Live and a lambda's class count as their effect's code.</summary>
    static Type TopOf(Type t) { while (t.DeclaringType != null) t = t.DeclaringType; return t; }

    /// <summary>
    /// What the IL of one side - the app, or the self-tests - references: every method, constructor and field a method
    /// body calls, reads, writes or takes the address of (From: with the top-level types whose code does it), the fields
    /// some code reads - not only writes (Read) -, and per top-level type the EffectState fields its code writes and reads.
    /// </summary>
    sealed class IlUse
    {
        public readonly Dictionary<System.Reflection.MemberInfo, HashSet<Type>> From = new Dictionary<System.Reflection.MemberInfo, HashSet<Type>>();
        public readonly HashSet<System.Reflection.MemberInfo> Read = new HashSet<System.Reflection.MemberInfo>();
        public readonly Dictionary<Type, HashSet<string>> StateStored = new Dictionary<Type, HashSet<string>>(), StateLoaded = new Dictionary<Type, HashSet<string>>();
    }

    /// <summary>
    /// Walks the method bodies of an assembly's types and records what they reference: in `app` for the app's own
    /// assembly and for the guides' template drivers (compiled into the loop self-test; a driver is app code, and the
    /// templates are the code a package's author starts from), in `tests` for every other type of a self-test. The bodies
    /// are read through the self-tests' one reader of IL bytes (tools\selftest-shared.cs): this scan had a
    /// loop over the bytes and a table of the opcodes of its own until then, the loop self-test's reader beside it.
    /// </summary>
    static void ScanIl(System.Reflection.Assembly asm, IlUse app, IlUse tests)
    {
        Type[] types;
        try { types = asm.GetTypes(); }
        catch (System.Reflection.ReflectionTypeLoadException ex) { var ok = new List<Type>(); foreach (Type t in ex.Types) if (t != null) ok.Add(t); types = ok.ToArray(); }
        const System.Reflection.BindingFlags all = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance
                                                 | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.DeclaredOnly;
        foreach (Type t in types)
        {
            var bodies = new List<System.Reflection.MethodBase>();
            bodies.AddRange(t.GetMethods(all)); bodies.AddRange(t.GetConstructors(all));
            Type top = TopOf(t);
            IlUse use = asm == typeof(EffectRegistry).Assembly || (top.Namespace ?? "").StartsWith("RgbManagerForMsiLaptops.Packages.", StringComparison.Ordinal) ? app : tests;
            foreach (System.Reflection.MethodBase m in bodies)
            {
                System.Reflection.MethodBody body;
                try { body = m.GetMethodBody(); } catch { continue; }
                if (body == null) continue;
                byte[] il = body.GetILAsByteArray();
                foreach (SelfTestShared.Il.Ins ins in SelfTestShared.Il.Decode(il, m))
                {
                    System.Reflection.Emit.OpCode op = ins.Op;
                    if (op.OperandType == System.Reflection.Emit.OperandType.InlineMethod || op.OperandType == System.Reflection.Emit.OperandType.InlineField || op.OperandType == System.Reflection.Emit.OperandType.InlineTok)
                    {
                        System.Reflection.MemberInfo mi = null;
                        try { mi = m.Module.ResolveMember(SelfTestShared.Il.Token(il, ins), t.IsGenericType ? t.GetGenericArguments() : null, m.IsGenericMethod ? m.GetGenericArguments() : null); } catch { }
                        var gm = mi as System.Reflection.MethodInfo;
                        if (gm != null && gm.IsGenericMethod && !gm.IsGenericMethodDefinition) mi = gm.GetGenericMethodDefinition();
                        if (mi != null)
                        {
                            HashSet<Type> from;
                            if (!use.From.TryGetValue(mi, out from)) use.From[mi] = from = new HashSet<Type>();
                            from.Add(top);
                            bool store = op == System.Reflection.Emit.OpCodes.Stfld || op == System.Reflection.Emit.OpCodes.Stsfld;
                            if (mi is System.Reflection.FieldInfo && !store) use.Read.Add(mi);
                            if (mi is System.Reflection.FieldInfo && mi.DeclaringType == typeof(EffectState))
                            {
                                Dictionary<Type, HashSet<string>> map = store ? use.StateStored : use.StateLoaded;
                                HashSet<string> names;
                                if (!map.TryGetValue(top, out names)) map[top] = names = new HashSet<string>();
                                names.Add(mi.Name);
                            }
                        }
                    }
                }
            }
        }
    }

    /// <summary>The top-level types declared in src\Engine\Effects - the effects and their kit - by name, from the sources of the repository the self-test reads (SelfTestShared.Repo.Root).</summary>
    static HashSet<string> EffectTypeNames(string root)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        var rx = new System.Text.RegularExpressions.Regex(@"^    (?:(?:public|internal|static|sealed|abstract|partial)\s+)*(?:class|struct|interface|enum)\s+(\w+)", System.Text.RegularExpressions.RegexOptions.Multiline);
        foreach (string file in System.IO.Directory.GetFiles(System.IO.Path.Combine(root, @"src\Engine\Effects"), "*.cs", System.IO.SearchOption.AllDirectories))
            foreach (System.Text.RegularExpressions.Match m in rx.Matches(Masked(System.IO.File.ReadAllText(file, System.Text.Encoding.UTF8)))) names.Add(m.Groups[1].Value);
        return names;
    }

    /// <summary>
    /// An override, or the implementation of an interface's member: its callers call it through the base or the
    /// interface. An interface's own member is neither - its callers name it: it is
    /// judged as any member is. Every member of an interface of the kit was left out until then (IBurstAnimation,
    /// ISelfShowing, ...), so one that nothing called, or only a self-test, passed this scan, and the loop self-test's
    /// scans left them out too.
    /// </summary>
    static bool CalledThroughAnother(Type t, System.Reflection.MethodInfo m)
    {
        if (m.GetBaseDefinition() != m) return true;
        foreach (Type i in t.GetInterfaces())
        {
            System.Reflection.InterfaceMapping map;
            try { map = t.GetInterfaceMap(i); } catch { continue; }
            foreach (System.Reflection.MethodInfo tm in map.TargetMethods) if (tm == m) return true;
        }
        return false;
    }

    /// <summary>
    /// No dead code in the effects and their kit (the types declared in src\Engine\Effects), where
    /// the build's dead-code scan (tools\dead-code.cs, build\check.ps1 -All) cannot see it: that scan counts the names of
    /// private and internal members; this one reads the IL. Every member written public or protected (the app's contract
    /// for that scan, left alone there), every method with overloads (a name used once hides a dead overload there) and
    /// every constructor with parameters is used by the app's code (its IL; a guide's template driver counts as app code) -
    /// a use by a self-test counts only for a test hook, a member on the list of tests\test-hooks.txt (the loop
    /// self-test's TestHookTests holds that list, every hook's use by a self-test with it); every
    /// field the app writes, it also reads (a name scan sees the write as a use, and the compiler warns only of constants
    /// written: Tmp buffers that were only allocated, a press count only the loop self-test read); an effect's code reads
    /// every EffectState field it writes (Meteor shower wrote a spawn time nobody read); and no effect sets a program's
    /// Slot: the driver that writes the program chooses the device's slot (SteelSeriesCompiler), and five effects wrote
    /// the default there, which read as if an effect picked one. The self-tests' IL is read from the assemblies
    /// tools\effect-selftest.ps1 compiles for it (the loop self-test with the guides' templates, the golden trace) and this
    /// one's. Until then these were found by reading and more by this check: EffectSupport's own
    /// helper for a LED's place along an axis, which nothing called, and three the self-tests alone used
    /// (EffectSupport.KeyIndex, which the loop self-test called and the app no more; EffectRegistry.For(ZoneInfo), the
    /// self-tests' own way to For(ZoneType); InputFrame.TotalPresses, which the key bus wrote and only the loop self-test
    /// read). The hooks were a list of this self-test's until then (TestHooks): they are on the
    /// one list of the app's test hooks now.
    /// Overrides, the methods that implement an interface's member (their callers name the interface's, which is judged),
    /// constants (the compiler copies them into their users: no IL shows them) and parameterless constructors (the
    /// registry makes the effects) are left out. A floor: a condition that is always true or a branch no zone reaches is
    /// not seen here.
    /// </summary>
    static void DeadCodeTests()
    {
        int before = _fail, members = 0, looked = 0;
        CodeFacts facts = Facts();
        if (!facts.AllTests) Fail("dead code", "the other self-tests' assemblies were not given: run tools\\effect-selftest.ps1, which compiles them");
        foreach (EffectMember m in facts.Members)
        {
            members++;
            if (m.Hook != null) continue;
            if (m.Contract || m.Overload || m.Ctor)
            {
                looked++;
                if (m.AppUsed.Count == 0)
                {
                    Fail("dead code", m.What + (m.TestUsed ? " is used only by the self-tests, not by the app, and is no test hook: delete it and the tests' use, or name it in tests\\test-hooks.txt with why a self-test needs it"
                                                           : " is never used: delete it"));
                    continue;
                }
            }
            if (m.AppUsed.Count > 0 && !m.AppRead)
                Fail("dead code", m.What + (m.TestRead ? " is written by the app and read only by the self-tests: delete it, or name it in tests\\test-hooks.txt with why a self-test needs it" : " is written but never read: delete it"));
        }
        foreach (string p in facts.HookProblems) Fail("dead code", p);   // (whether each hook is one: the loop self-test's TestHookTests)
        foreach (KeyValuePair<Type, HashSet<string>> kv in facts.App.StateStored)
        {
            if (!facts.EffectTypes.Contains(kv.Key.Name) || kv.Key == typeof(EffectState)) continue;   // (its own constructor sets the random numbers the effects draw)
            HashSet<string> loaded;
            facts.App.StateLoaded.TryGetValue(kv.Key, out loaded);
            foreach (string f in kv.Value)
                if (loaded == null || !loaded.Contains(f)) Fail("dead code", kv.Key.Name + " writes EffectState." + f + " and never reads it: delete the write");
        }
        if (members < 500 || looked < 300) Fail("dead code", "the scan saw only " + members + " members, " + looked + " of them public, protected, overloaded or constructors: it no longer finds them");
        foreach (KeyValuePair<string, string> file in facts.Sources)
            if (System.Text.RegularExpressions.Regex.IsMatch(Masked(file.Value), @"\.Slot\s*=[^=]")) Fail("dead code", file.Key + " sets a program's Slot: the driver that writes the program chooses the slot");
        Console.WriteLine("Effects' dead code: " + (_fail == before ? "ok" : (_fail - before) + " failed") + " (" + members + " members, " + looked + " the build's scan leaves to this one)");
    }

    /// <summary>One method, property, constructor with parameters or field of a type declared in src\Engine\Effects (not an override, an interface's implementation or a constant).</summary>
    sealed class EffectMember
    {
        public Type Type;                  // the type that declares it (maybe nested)
        public string What;                // "Effect.Member" / "Effect.Nested.Member"
        public HashSet<Type> AppUsed;      // the app's top-level types whose IL references it
        public bool TestUsed;              // a self-test's IL references it
        public bool AppRead, TestRead;     // a field: the app's / a self-test's IL reads it (not only writes it); AppRead true for the others
        public bool Open;                  // public or internal, in types others can reach
        public bool Contract;              // written public or protected: the build's dead-code scan leaves it alone
        public bool Overload;              // a method with others of its name in its type: the build's scan cannot tell them apart
        public bool Ctor;                  // a constructor with parameters: the build's scan does not look at constructors
        public string Hook;                // why the self-tests may reach it (tests\test-hooks.txt); null for every other member
    }

    /// <summary>What the checks of the effects' own code read: the effect types, their members and who uses them, the effect sources.</summary>
    sealed class CodeFacts
    {
        public HashSet<string> EffectTypes;
        public IlUse App, Tests;
        public bool AllTests;              // the other self-tests' assemblies were given (tools\effect-selftest.ps1)
        public List<EffectMember> Members = new List<EffectMember>();
        public List<KeyValuePair<string, string>> Sources = new List<KeyValuePair<string, string>>();   // file name, text (src\Engine\Effects)
        public string Root;
        public List<string> HookProblems = new List<string>();   // the lines of the list of test hooks that do not read
    }

    static CodeFacts _facts;

    /// <summary>The other self-tests' assemblies, compiled for their IL by tools\effect-selftest.ps1 (the program's arguments).</summary>
    static string[] _otherTests = new string[0];

    static CodeFacts Facts()
    {
        if (_facts != null) return _facts;
        var facts = new CodeFacts();
        facts.Root = SelfTestShared.Repo.Root;
        facts.EffectTypes = EffectTypeNames(facts.Root);
        foreach (string file in System.IO.Directory.GetFiles(System.IO.Path.Combine(facts.Root, @"src\Engine\Effects"), "*.cs", System.IO.SearchOption.AllDirectories))
            facts.Sources.Add(new KeyValuePair<string, string>(System.IO.Path.GetFileName(file), System.IO.File.ReadAllText(file, System.Text.Encoding.UTF8)));
        facts.App = new IlUse(); facts.Tests = new IlUse();
        System.Reflection.Assembly app = typeof(EffectRegistry).Assembly;
        ScanIl(app, facts.App, facts.Tests);
        ScanIl(typeof(EffectSelfTest).Assembly, facts.App, facts.Tests);
        foreach (string path in _otherTests) ScanIl(System.Reflection.Assembly.LoadFrom(path), facts.App, facts.Tests);
        facts.AllTests = _otherTests.Length >= 2;
        // the test hooks: the one list of the app's (SelfTestShared.TestHooks), by the names it gives
        Dictionary<string, string> hooks = SelfTestShared.TestHooks.Read(facts.Root, facts.HookProblems);
        const System.Reflection.BindingFlags all = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance
                                                 | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.DeclaredOnly;
        foreach (Type t in app.GetTypes())
        {
            Type top = TopOf(t);
            if (top.Namespace != "RgbManagerForMsiLaptops.Engine" || !facts.EffectTypes.Contains(top.Name) || t.Name.Contains("<")) continue;
            bool reachable = true;
            for (Type x = t; x != null; x = x.DeclaringType) if (!(x.IsPublic || x.IsNestedPublic || x.IsNestedAssembly || (!x.IsNested && x.IsNotPublic))) reachable = false;
            var names = new Dictionary<string, int>(StringComparer.Ordinal);   // methods of each name: an overload has others
            foreach (System.Reflection.MethodInfo mi in t.GetMethods(all)) { int k; names.TryGetValue(mi.Name, out k); names[mi.Name] = k + 1; }
            foreach (System.Reflection.MemberInfo mi in t.GetMembers(all))
            {
                if (mi is Type || mi.Name.Contains("<") || mi.Name == "value__") continue;
                var meth = mi as System.Reflection.MethodBase;
                if (meth is System.Reflection.MethodInfo && (meth.IsSpecialName || CalledThroughAnother(t, (System.Reflection.MethodInfo)meth))) continue;   // accessors count through their property
                if (meth is System.Reflection.ConstructorInfo && (meth.IsStatic || meth.GetParameters().Length == 0)) continue;
                var field = mi as System.Reflection.FieldInfo;
                if (field != null && field.IsLiteral) continue;
                var m = new EffectMember();
                m.AppUsed = new HashSet<Type>();
                bool open = false, contract = false;
                var prop = mi as System.Reflection.PropertyInfo;
                var refs = new List<System.Reflection.MemberInfo>();   // what the IL references: the member, or a property's accessors
                if (prop != null)
                {
                    bool through = false;
                    foreach (System.Reflection.MethodInfo acc in prop.GetAccessors(true))
                    {
                        if (CalledThroughAnother(t, acc)) through = true;
                        if (acc.IsPublic || acc.IsAssembly) open = true;
                        if (acc.IsPublic || acc.IsFamily || acc.IsFamilyOrAssembly) contract = true;
                        refs.Add(acc);
                    }
                    if (through) continue;
                }
                else
                {
                    refs.Add(mi);
                    open = field != null ? field.IsPublic || field.IsAssembly : meth.IsPublic || meth.IsAssembly;
                    contract = field != null ? field.IsPublic || field.IsFamily || field.IsFamilyOrAssembly : meth.IsPublic || meth.IsFamily || meth.IsFamilyOrAssembly;
                }
                foreach (System.Reflection.MemberInfo r in refs)
                {
                    HashSet<Type> f;
                    if (facts.App.From.TryGetValue(r, out f)) m.AppUsed.UnionWith(f);
                    if (facts.Tests.From.ContainsKey(r)) m.TestUsed = true;
                }
                m.Type = t; m.Open = open && reachable; m.Contract = contract;
                m.Overload = meth is System.Reflection.MethodInfo && names[mi.Name] > 1;
                m.Ctor = meth is System.Reflection.ConstructorInfo;
                m.AppRead = field == null || facts.App.Read.Contains(field);
                m.TestRead = field != null && facts.Tests.Read.Contains(field);
                m.What = (t == top ? t.Name : top.Name + "." + t.Name) + "." + mi.Name;
                if (m.Overload)
                {
                    var types = new List<string>();
                    foreach (System.Reflection.ParameterInfo pi in meth.GetParameters()) types.Add(pi.ParameterType.Name);
                    m.What += "(" + string.Join(", ", types.ToArray()) + ")";   // which of them: "EffectRegistry.For(ZoneInfo)"
                }
                string why; if (hooks.TryGetValue(SelfTestShared.TestHooks.KeyOf(mi), out why)) m.Hook = why;
                facts.Members.Add(m);
            }
        }
        _facts = facts;
        return facts;
    }

    /// <summary>
    /// What only its own class uses is private: every public or internal method, property and field
    /// of a type declared in src\Engine\Effects (in a type others can reach) that the app uses is used by the app's code
    /// outside its top-level type (its IL) - a self-test's use keeps a member open only when it is a test hook of
    /// tests\test-hooks.txt (a member the app does not use at all is DeadCodeTests' or the build's dead-code scan's); and every
    /// public or internal constant of such a type - the compiler copies a constant into its users, so no IL shows them - is
    /// named with its class in another file of src, packages or the guides' code ("FramesEffect.MinFrameMs"), not
    /// only in a self-test's. Members that were open for a
    /// self-test alone: Key indicators' default mode color, both merged effects' default fade, the registry's category rank
    /// and default effect, the rounding to whole ticks, a color reader of the parameters, Sweep's directions, the cell
    /// pictures' shown canvas and the gauges' brightness floor; and, since a self-test's name no longer
    /// counts, the prefix of Key indicators' mode color keys (the loop self-test writes "mode:" as a layer stores
    /// it). Overrides and the methods that implement an interface's member are left out: they are called through their
    /// base or the interface.
    /// </summary>
    static void InsideOnlyTests()
    {
        int before = _fail, open = 0, consts = 0;
        CodeFacts facts = Facts();
        foreach (EffectMember m in facts.Members)
        {
            if (!m.Open || m.Hook != null || m.AppUsed.Count == 0) continue;
            open++;
            bool outside = false;
            foreach (Type u in m.AppUsed) if (u != TopOf(m.Type)) outside = true;
            if (!outside) Fail("private", m.What + " is public or internal but only its own class uses it" + (m.TestUsed ? " (and the self-tests)" : "") + ": make it private");
        }
        // the constants: named "Class.Name" in another file of src, packages or the guides' code, or in another top-level class of their own file
        var elsewhere = new List<KeyValuePair<string, string>>();
        foreach (string dir in new[] { "src", "packages", @"docs\guides" })
        {
            string path = System.IO.Path.Combine(facts.Root, dir);
            if (!System.IO.Directory.Exists(path)) continue;
            foreach (string file in System.IO.Directory.GetFiles(path, "*.cs", System.IO.SearchOption.AllDirectories))
                elsewhere.Add(new KeyValuePair<string, string>(file, Masked(System.IO.File.ReadAllText(file, System.Text.Encoding.UTF8))));
        }
        var classRx = new System.Text.RegularExpressions.Regex(@"^    (?:(?:public|internal|static|sealed|abstract|partial)\s+)*(?:class|struct|interface|enum)\s+(\w+)", System.Text.RegularExpressions.RegexOptions.Multiline);
        var constRx = new System.Text.RegularExpressions.Regex(@"^        (?:public|internal)\s+const\s+[\w\[\]<>.]+\s+([^;]+);", System.Text.RegularExpressions.RegexOptions.Multiline);
        var nameRx = new System.Text.RegularExpressions.Regex(@"(?:^|,)\s*(\w+)\s*=");
        foreach (KeyValuePair<string, string> src in facts.Sources)
        {
            string code = Masked(src.Value);
            System.Text.RegularExpressions.MatchCollection classes = classRx.Matches(code);
            foreach (System.Text.RegularExpressions.Match c in constRx.Matches(code))
            {
                string owner = null; int ownerAt = -1, nextAt = code.Length;
                foreach (System.Text.RegularExpressions.Match k in classes)
                {
                    if (k.Index < c.Index) { owner = k.Groups[1].Value; ownerAt = k.Index; }
                    else { nextAt = k.Index; break; }
                }
                if (owner == null) continue;
                foreach (System.Text.RegularExpressions.Match n in nameRx.Matches(c.Groups[1].Value))
                {
                    consts++;
                    string q = owner + "." + n.Groups[1].Value;
                    bool found = code.Substring(0, ownerAt).Contains(q) || code.Substring(nextAt).Contains(q);   // another class of the same file
                    foreach (KeyValuePair<string, string> e in elsewhere)
                        if (!found && !string.Equals(System.IO.Path.GetFileName(e.Key), src.Key, StringComparison.OrdinalIgnoreCase) && e.Value.Contains(q)) found = true;
                    if (!found) Fail("private", q + " is a public or internal constant only its own class uses: make it private");
                }
            }
        }
        if (open < 100 || consts < 10) Fail("private", "the scan saw only " + open + " open members and " + consts + " constants: it no longer finds them");
        Console.WriteLine("Effects' private members: " + (_fail == before ? "ok" : (_fail - before) + " failed") + " (" + open + " open members, " + consts + " open constants)");
    }

    /// <summary>
    /// The limits of a program and of a color list have names, and the effects use them: no bare
    /// 0xFFFF (DeviceProgram.MaxTotalUnits), 0xFFF0 or 655 s (DeviceProgram.MaxLoopUnits) or 16 as a color list's cap
    /// (ParamSpec.MaxColors) in the code of src\Engine\Effects, nor 0xFFF0 or 655 in DeviceProgram's; and the named limit
    /// holds: EffectSupport.Units never gives a step more than the longest whole-tick program, which the 16 bits hold, and
    /// sixteen such steps fit after FitProgram and compile within it. Until then FitProgram wrote 0xFFFF four times, Units
    /// capped at a bare 655 s (a tick short of the limit), Compile and the timer wrote 0xFFF0, and 52 lines capped a color
    /// list with a bare 16. Every cap of a color list is named, not only 16: Eyes' program took its
    /// colors with a bare 3 (EyesEffect.ProgramColors now).
    /// </summary>
    static void NamedLimitTests()
    {
        int before = _fail;
        CodeFacts facts = Facts();
        var bare = new System.Text.RegularExpressions.Regex(@"\b0[xX][fF]{4}\b|\b0[xX][fF]{3}0\b|\b655(?:\.\d+)?\b|Take\([^;]*,\s*\d+\s*\)");
        foreach (KeyValuePair<string, string> src in facts.Sources)
            foreach (System.Text.RegularExpressions.Match m in bare.Matches(Masked(src.Value)))
                Fail("named limits", src.Key + " writes " + m.Value + ": name the limit (DeviceProgram.MaxTotalUnits or MaxLoopUnits, ParamSpec.MaxColors, a program's own count of colors)");
        string model = Masked(System.IO.File.ReadAllText(System.IO.Path.Combine(facts.Root, @"src\Engine\Model\DeviceProgram.cs"), System.Text.Encoding.UTF8));
        foreach (System.Text.RegularExpressions.Match m in new System.Text.RegularExpressions.Regex(@"\b0[xX][fF]{3}0\b|\b655(?:\.\d+)?\b").Matches(model))
            Fail("named limits", "DeviceProgram.cs writes " + m.Value + ": the longest whole-tick program is DeviceProgram.MaxLoopUnits");
        int longest = EffectSupport.Units(1e9);
        if (longest != DeviceProgram.MaxLoopUnits || DeviceProgram.MaxLoopUnits % DeviceProgram.TickUnits != 0 || DeviceProgram.MaxLoopUnits > DeviceProgram.MaxTotalUnits
            || DeviceProgram.MaxLoopUnits + DeviceProgram.TickUnits <= DeviceProgram.MaxTotalUnits)
            Fail("named limits", "the longest step is " + longest + " units, the longest whole-tick program " + DeviceProgram.MaxLoopUnits + " (the most whole ticks within " + DeviceProgram.MaxTotalUnits + ")");
        var prog = new DeviceProgram();
        for (int i = 0; i < DeviceProgram.MaxSteps; i++) prog.Steps.Add(new ProgramStep(i % 2 == 0 ? 255 : 0, 0, 0, longest));
        EffectSupport.FitProgram(prog);
        try { prog.Compile(); if (prog.TotalUnits > DeviceProgram.MaxLoopUnits) Fail("named limits", "sixteen of the longest steps come to " + prog.TotalUnits + " units after FitProgram"); }
        catch (Exception ex) { Fail("named limits", "sixteen of the longest steps do not compile after FitProgram: " + ex.Message); }
        Console.WriteLine("Named limits: " + (_fail == before ? "ok" : (_fail - before) + " failed"));
    }

    /// <summary>
    /// No expression of the effects divides by a value kept off zero and multiplies by the
    /// value again (or the other way round): the two cancel, and the expression reads as if the value mattered. Orbits'
    /// ghost spacing was "Trail / Math.Max(0.05, speed) × speed" - the speed is at least its setting's 0.1, so it was Trail.
    /// Only the guarded form is looked for: "x / n * n" is how the integer code rounds down to whole ticks.
    /// </summary>
    static void CancellingTermTests()
    {
        int before = _fail;
        var cancel = new System.Text.RegularExpressions.Regex(@"/\s*Math\.Max\([^,()]+,\s*(?<v>[A-Za-z_][\w.]*)\)\s*\*\s*\k<v>\b(?!\s*[\(\[])|\*\s*(?<w>[A-Za-z_][\w.]*)\s*/\s*Math\.Max\([^,()]+,\s*\k<w>\)");
        foreach (KeyValuePair<string, string> src in Facts().Sources)
            foreach (System.Text.RegularExpressions.Match m in cancel.Matches(Masked(src.Value)))
                Fail("cancelling terms", src.Key + ": \"" + m.Value + "\" divides by a value and multiplies by it again");
        Console.WriteLine("Cancelling terms: " + (_fail == before ? "ok" : (_fail - before) + " failed"));
    }

    /// <summary>
    /// Every gauge built on MeterEffectBase keeps its own settings in fields named for them: the
    /// temperature's scale in Low and High, Fan speed's arms in Blades, Network activity's direction and full scale in
    /// Traffic and FullScale - and none of them in another gauge's. Fan speed kept its arms in the temperature's low mark
    /// and Network activity its direction and its full scale in the source and the high mark.
    /// </summary>
    static void GaugeFieldTests()
    {
        int before = _fail;
        ZoneInfo kb = ReferenceMachine.Keyboard;
        string temp = CfgValue("temperature", kb, "low", 50.0, "Low") + " " + CfgValue("temperature", kb, "low", 50.0, "Blades") + " " + CfgValue("temperature", kb, "low", 50.0, "FullScale");
        string fan = CfgValue("fanSpeed", kb, "blades", 5.0, "Blades") + " " + CfgValue("fanSpeed", kb, "blades", 5.0, "Low") + " " + CfgValue("fanSpeed", kb, "blades", 5.0, "High");
        string net = CfgValue("netActivity", kb, "full", 10.0, "FullScale") + " " + CfgValue("netActivity", kb, "full", 10.0, "Traffic") + " " + CfgValue("netActivity", kb, "full", 10.0, "High")
                     + " [" + CfgValue("netActivity", kb, "full", 10.0, "Source") + "]";
        if (temp != "50 0 0") Fail("gauge fields", "Temperature's low mark, arms and full scale: " + temp + " (want 50 0 0)");
        if (fan != "5 0 0") Fail("gauge fields", "Fan speed's arms, low and high marks: " + fan + " (want 5 0 0)");
        if (net != "1250000 both 0 []") Fail("gauge fields", "Network activity's full scale, direction, high mark and source: " + net + " (want 1250000 both 0 [])");
        Console.WriteLine("Gauge fields: " + (_fail == before ? "ok" : (_fail - before) + " failed"));
    }

    // ------------------------------------------------------------------ the effects' words against their code

    /// <summary>The spec of an effect's setting, null when it has none.</summary>
    static ParamSpec SpecOf(IEffect fx, string key)
    {
        foreach (ParamSpec p in fx.Params) if (p.Key == key) return p;
        return null;
    }

    /// <summary>A failure when a text of an effect does not hold a phrase its code makes true (what the check measured).</summary>
    static void Says(string tag, string text, string phrase)
    {
        if (text == null || text.IndexOf(phrase, StringComparison.Ordinal) < 0) Fail(tag, "the text should say what the code does (\"" + phrase + "\"): \"" + text + "\"");
    }

    /// <summary>The different list colors among a compiled program's steps.</summary>
    static int ListColorsIn(DeviceProgram prog, string[] list)
    {
        var seen = new HashSet<string>();
        foreach (ProgramStep s in prog.Steps)
            foreach (string h in list) { int[] c = EffectParams.ParseHex(h); if (c[0] == s.R && c[1] == s.G && c[2] == s.B) seen.Add(h); }
        return seen.Count;
    }

    /// <summary>
    /// What an effect's texts say about a number, a unit or a shape its code decides is measured
    /// here, and the text must say what was measured - the cases the second analysis found wrong
    /// where a text can be checked against the code:
    /// - Breathing keeps 8 colors, 5 with one hold time, 4 with both - it said 4 with both and nothing of one (6 to 8
    ///   were dropped without a word); its list stops at 8; Color cycle 16, 8 with a hold time;
    /// - Key ripple's ring grows about five keys a second on the reference keyboard ("across the keyboard in about a
    ///   second" was a third of its width); its "by key position" takes the list's colors (it said "rainbow"), where Key
    ///   glow's and Reactive typing's are the hue circle;
    /// - Collision's pulse reaches the middle in one travel time when it bounces back and the other end when it passes
    ///   through, and a trigger's pass is two of them;
    /// - a program's wave over both axes spreads in rings ("Both (radial)"; Disco said diagonal bands);
    /// - Police flashes half as often a second as its strobe setting switches (8 said Hz, it flashed 4 times);
    /// - Tunnel shows about as many bright frames from the middle to the rim as its setting says where its LEDs lie close
    ///   together, and one or two on a keyboard ("about this many" was measured on a long line alone);
    /// - Starlight's stars lose about three quarters of the fade rate a second, all of them (a new draw every
    ///   frame, not a pace of each star's own);
    /// - a device's own program that plays the first few colors of a list plays as many on a keyboard as on a bar
    ///   (Eyes 4, Starlight 5, Chase 8 ...) - and Neon sign's plays 6 of its 12
    ///   false starts; the helps said so once; Game of Life's world on a strip is taller than its
    ///   row, not wider;
    ///   Fireworks' burst is a fraction of the zone's height (on a strip about a third of that
    ///   fraction of its length, as across the reference keyboard: where its LED gaps are no
    ///   longer than a key of that keyboard, from 18 LEDs on, and a bigger share the fewer LEDs a strip has below that);
    /// - Snake crawls six cells a second at speed 1, its body as many cells as its length - on a strip of more than
    ///   twenty LEDs with the automatic board both count twentieths of the strip;
    /// - Fire's five rising cells over the height are about a key row each on the reference keyboard, and they rise in
    ///   cells a second.
    /// </summary>
    static void TextTruthTests()
    {
        int before = _fail;
        ZoneInfo kb = ReferenceMachine.Keyboard, bar = ReferenceMachine.Bar;

        // Breathing and Color cycle: the colors of a long list their programs keep
        string[] eight = { "#ff0000", "#00ff00", "#0000ff", "#ffff00", "#ff00ff", "#00ffff", "#ffffff", "#ff8000" };
        var many = new List<string>(eight); many.AddRange(new[] { "#800000", "#008000", "#000080", "#808000", "#800080", "#008080", "#808080", "#ff0080" });
        IEffect breathing = EffectRegistry.Get("breathing");
        var kept = new int[4];
        for (int k = 0; k < 4; k++)
        {
            var prm = new Dictionary<string, object>(); prm["colors"] = new List<object>(many.ToArray()); prm["holdSeconds"] = (k & 1) != 0 ? 1.0 : 0.0; prm["darkSeconds"] = (k & 2) != 0 ? 1.0 : 0.0;
            kept[k] = ListColorsIn(((IHardwareEffect)breathing).Compile(new EffectParams(EffectParams.WithDefaults(prm, breathing.Params)), kb.Leds, kb, ProgramLimits.Model), many.ToArray());
        }
        if (kept[1] != kept[2]) Fail("breathing", "one hold time keeps " + kept[1] + " colors at the peak and " + kept[2] + " at the bottom");
        if (SpecOf(breathing, "colors").Max != kept[0]) Fail("breathing", "its list takes " + Inv(SpecOf(breathing, "colors").Max) + " colors, the program " + kept[0]);
        IEffect cycle = EffectRegistry.Get("colorCycle");
        var cycleKept = new int[2];
        for (int k = 0; k < 2; k++)
        {
            var prm = new Dictionary<string, object>(); prm["colors"] = new List<object>(many.ToArray()); prm["holdSeconds"] = k == 1 ? 1.0 : 0.0;
            cycleKept[k] = ListColorsIn(((IHardwareEffect)cycle).Compile(new EffectParams(EffectParams.WithDefaults(prm, cycle.Params)), kb.Leds, kb, ProgramLimits.Model), many.ToArray());
        }
        Says("colorCycle", SpecOf(cycle, "colors").Description, "max " + cycleKept[0] + ", or " + cycleKept[1] + " when a hold time is set");

        // Key ripple: the ring's reach after a second on the reference keyboard, in key units (the press on the middle row's left)
        IEffect ripple = EffectRegistry.Get("keyRipple");
        {
            int press = -1; double best = 9;
            for (int i = 0; i < kb.Leds.Length; i++) { double d = Math.Abs(kb.Leds[i].X - 0.05) + Math.Abs(kb.Leds[i].Y - 0.5); if (d < best) { best = d; press = i; } }
            var prm = new Dictionary<string, object>(); prm["keyFlash"] = false; prm["life"] = 4.0; prm["maxRadius"] = 20.0;
            RenderContext ctx = Ctx(ripple, kb, prm);
            double reach = 0;
            for (int f = 0; f <= 60; f++)
            {
                ctx.Input.Count = 0;
                if (f == 0) { ctx.Input.Count = 1; ctx.Input.Led[0] = press; ctx.Input.Down[0] = true; ctx.Input.Age[0] = 0; ctx.Input.X[0] = kb.Leds[press].X; ctx.Input.Y[0] = kb.Leds[press].Y; ctx.Input.HalfW[0] = 0; }
                StepAt(ripple, ctx, f / 60.0, f == 0 ? 0 : 1 / 60.0);
            }
            int bestK = 0;
            for (int i = 0; i < kb.Leds.Length; i++)
            {
                if (kb.Leds[i].Row != kb.Leds[press].Row || kb.Leds[i].X <= kb.Leds[press].X) continue;
                int k = ctx.Rgb[i * 3] + ctx.Rgb[i * 3 + 1] + ctx.Rgb[i * 3 + 2];
                if (k > bestK) { bestK = k; reach = (kb.Leds[i].X - kb.Leds[press].X) * kb.Width; }
            }
            int keys = (int)Math.Round(reach);
            if (reach < 4 || reach > 6.5) Fail("keyRipple", "a ring at speed 1 is " + reach.ToString("0.00", Invariant) + " key units out after a second");
        }
        // "by key position": Key ripple's colors come from its list, Key glow's and Reactive typing's round the hue circle
        foreach (string id in new[] { "keyRipple", "keyGlow", "hwReactive" })
        {
            IEffect fx = EffectRegistry.Get(id);
            ParamSpec mode = SpecOf(fx, "colorMode");
            int at = Array.IndexOf(mode.Options, "position");
            string label = mode.OptionLabels[at];
            bool rainbow = label.IndexOf("Rainbow", StringComparison.OrdinalIgnoreCase) >= 0;
            // the color of a press at the left edge with the list green, blue: the hue circle's at the key's place, or the list's
            var prm = new Dictionary<string, object>(); prm["colorMode"] = "position"; prm["colors"] = new List<object> { "#00ff00", "#0000ff" };
            double x;
            byte[] got = PressColor(fx, kb, prm, out x);
            byte[] hue = new byte[3], list = new byte[3];
            ColorMath.HsvToRgb(x * 360.0, 1, 1, hue, 0);
            ColorMath.Gradient(new List<int[]> { new[] { 0, 255, 0 }, new[] { 0, 0, 255 } }, x, list, 0);
            bool isHue = SameColor(got, hue), isList = SameColor(got, list);
            if (rainbow && !isHue) Fail(id, "\"" + label + "\" gives a press at x " + x.ToString("0.00", Invariant) + " " + got[0] + "," + got[1] + "," + got[2] + ", not the hue circle's color there");
            if (!rainbow && !isList) Fail(id, "\"" + label + "\" gives a press at x " + x.ToString("0.00", Invariant) + " " + got[0] + "," + got[1] + "," + got[2] + ", not the list's color there");
        }

        // Collision: where pulse A is after one travel time, bouncing back and passing through; a pass is two of them
        IEffect collide = EffectRegistry.Get("collide");
        {
            double period = (double)SpecOf(collide, "period").Default;
            var at = new int[2];
            for (int b = 0; b < 2; b++)
            {
                var prm = new Dictionary<string, object>(); prm["meetInMiddle"] = b == 0; prm["colorB"] = "#000000"; prm["flash"] = "#000000";
                byte[] rgb = FrameAt("collide", bar, prm, period);
                int bestV = -1;
                for (int i = 0; i < bar.Leds.Length; i++) if (rgb[i * 3] > bestV) { bestV = rgb[i * 3]; at[b] = i; }
            }
            int last = bar.Leds.Length - 1;
            if (Math.Abs(at[0] - last / 2.0) > 1.5 || at[1] < last - 1) Fail("collide", "after one travel time the pulse is at LED " + at[0] + " bouncing back and " + at[1] + " passing through (of 0.." + last + ")");
            double pass = ((ICycleLength)collide).CycleSeconds(new EffectParams(EffectParams.WithDefaults(null, collide.Params)), bar);
            if (Math.Abs(pass - 2 * period) > 1e-9) Fail("collide", "a pass is " + Inv(pass) + " s for a travel time of " + Inv(period) + " s");
            if (SpecOf(collide, "period").Label.IndexOf("pass", StringComparison.OrdinalIgnoreCase) >= 0) Fail("collide", "the travel time's label calls it a pass: " + SpecOf(collide, "period").Label);
        }

        // a program's wave over both axes spreads in rings: the same phase at the same distance in four directions
        int xyPrograms = 0;   // (a check that finds nothing says so)
        foreach (IEffect fx in EffectRegistry.All)
        {
            var hw = fx as IHardwareEffect;
            ParamSpec axis = SpecOf(fx, "axis");
            if (hw == null || axis == null || axis.Options == null || Array.IndexOf(axis.Options, "xy") < 0) continue;
            xyPrograms++;
            var prm = new Dictionary<string, object>(); prm["axis"] = "xy"; prm["originX"] = 0.5; prm["originY"] = 0.5;
            DeviceProgram prog = hw.Compile(new EffectParams(EffectParams.WithDefaults(prm, fx.Params)), kb.Leds, kb, ProgramLimits.Model);
            prog.FitTo(ProgramLimits.Model); prog.Compile();
            double r = 0.3, d = r / Math.Sqrt(2);
            Func<double, double, double> at = (x, y) => prog.PhaseSecondsFor(new LedPoint { X = (float)x, Y = (float)y, PY = (float)y });
            double[] ph = { at(0.5 + r, 0.5), at(0.5 - r, 0.5), at(0.5, 0.5 + r), at(0.5 + d, 0.5 + d) };
            bool rings = Math.Abs(ph[0] - ph[1]) < 1e-5 && Math.Abs(ph[0] - ph[2]) < 1e-5 && Math.Abs(ph[0] - ph[3]) < 1e-5;
            string label = axis.OptionLabels[Array.IndexOf(axis.Options, "xy")];
            if (!rings || label != "Circular") Fail(fx.Id, "both axes spread the wave in rings, the choice says \"" + label + "\"");
        }
        if (xyPrograms == 0) Fail("both axes", "no in-device program offers a wave over both axes (\"xy\"): the check no longer finds them");

        // Police: flashes a second at its default strobe setting
        IEffect police = EffectRegistry.Get("police");
        {
            ParamSpec rate = SpecOf(police, "flashRate");
            double def = (double)rate.Default;
            var prm = new Dictionary<string, object>(); prm["swapRate"] = 0.1;
            RenderContext ctx = Ctx(police, bar, prm);
            int rises = 0; bool lit = false;
            for (int f = 0; f < 240 * 4; f++)
            {
                StepAt(police, ctx, f / 240.0, f == 0 ? 0 : 1 / 240.0);
                bool now = ctx.Rgb[0] + ctx.Rgb[1] + ctx.Rgb[2] > 200;
                if (now && !lit) rises++;
                lit = now;
            }
            double flashes = rises / 4.0;
            if (Math.Abs(flashes - def / 2) > 0.26) Fail("police", "the strobe setting " + Inv(def) + " flashes " + Inv(flashes) + " times a second");
            if (rate.Unit == "Hz") Fail("police", "the strobe setting's unit says Hz, but it flashes half as often a second as it says");
        }

        // Tunnel: bright frames from the middle to the rim along the middle, at a few moments - about as many as the setting
        // on a line of LEDs close together, more for a higher setting on the reference bar, and one or two at every
        // setting on the reference keyboard's middle row, whose 8 keys from the middle to the edge show no more
        // (the help said "about this many" of every zone, measured on the long line alone)
        IEffect tunnel = EffectRegistry.Get("tunnel");
        {
            foreach (ZoneInfo z in new[] { StripZone(2001), bar, kb })
            {
                var means = new List<double>();
                foreach (double rings in new[] { 2.0, 5.0, 12.0 })
                {
                    double mean = BrightFrames(z, rings);
                    means.Add(mean);
                    if (z.Leds.Length > 1000 && Math.Abs(mean - rings) > 0.25 * rings) Fail("tunnel", "at " + Inv(rings) + " frames in sight " + mean.ToString("0.00", Invariant) + " bright frames show from the middle to the rim of a long line");
                    if (z.Type == ZoneType.Keyboard && (mean < 0.9 || mean > 2.2)) Fail("tunnel", "at " + Inv(rings) + " frames in sight the reference keyboard's middle row shows " + mean.ToString("0.00", Invariant) + " bright frames from the middle to the edge, not one or two");
                }
                if (z.Id == bar.Id && !(means[0] < means[1] && means[1] < means[2])) Fail("tunnel", "the reference bar shows " + means[0].ToString("0.00", Invariant) + " / " + means[1].ToString("0.00", Invariant) + " / " + means[2].ToString("0.00", Invariant) + " bright frames at 2 / 5 / 12: not more for a higher setting");
            }
        }

        // a pattern on a keyboard holds together: a key's neighbor to the right has
        // something to do with it. The mean step in color between keys side by side in a row, against the step between any two
        // keys: chance is 1; the patterns that read as one stay well below it. Tunnel, Spiral, Chevron, Moiré and the wave of the
        // in-device programs were near chance - every key a piece of its own
        foreach (string id in new[] { "tunnel", "spiral", "chevron", "moire", "hwWave", "kaleidoscope", "radial", "rainbowWave", "vortex", "plasma" })
        {
            IEffect fx = EffectRegistry.Get(id);
            RenderContext ctx = Ctx(fx, kb, EffectParams.Defaults(EffectRegistry.ParamsFor(fx, kb, "")));
            double near = 0, any = 0; int nears = 0, anys = 0;
            var drawn = WideKeys.Drawing.For(fx, kb.Leds);
            for (int f = 0; f < 60 * 8; f++)
            {
                ctx.T = f / 60.0; ctx.Dt = f == 0 ? 0 : 1 / 60.0;
                if (drawn != null) drawn.Render(fx, ctx); else fx.Render(ctx);
                if (f % 40 != 39) continue;
                for (int i = 0; i < kb.Leds.Length; i++)
                    for (int j = 0; j < kb.Leds.Length; j++)
                    {
                        if (i == j) continue;
                        double d = 0; for (int ch = 0; ch < 3; ch++) d += Math.Abs(ctx.Rgb[i * 3 + ch] - ctx.Rgb[j * 3 + ch]);
                        any += d; anys++;
                        if (kb.Leds[i].Row == kb.Leds[j].Row && kb.Leds[j].X > kb.Leds[i].X && (kb.Leds[j].X - kb.Leds[i].X) * kb.Width < 1.3) { near += d; nears++; }
                    }
            }
            double share = near / nears / (any / anys);
            if (share > 0.62) Fail(id + " [keyboard]", "keys side by side differ by " + share.ToString("0.00", Invariant) + " of what any two keys do: no pattern can be seen");
        }

        // Starlight: what each star loses over one whole second, against the fade rate - Render takes a new share of 0.5 to
        // 1 every frame, so every star loses about three quarters (the help said each star had a pace of its
        // own between half and all of it, measured one frame at a time): at 60 frames a second all but a few stars lose
        // 0.70 to 0.80 and none less than 0.62 or more than 0.88, at 20 the mean is still three quarters
        IEffect star = EffectRegistry.Get("starlight");
        foreach (int fps in new[] { 60, 20 })
        {
            var prm = new Dictionary<string, object>(); prm["density"] = 0.02; prm["minLevel"] = 1.0; prm["maxLevel"] = 1.0; prm["fade"] = 0.5;
            ZoneInfo sky = StripZone(200);
            RenderContext ctx = Ctx(star, sky, prm);
            var born = new int[sky.Leds.Length]; var start = new double[sky.Leds.Length];
            for (int i = 0; i < born.Length; i++) born[i] = -1;
            double[] prev = new double[sky.Leds.Length];
            int stars = 0, near = 0; double sum = 0, lo = 9, hi = 0;
            for (int f = 0; f < fps * 60; f++)
            {
                StepAt(star, ctx, f / (double)fps, f == 0 ? 0 : 1.0 / fps);
                double[] a = ctx.State.A;
                for (int i = 0; i < a.Length; i++)
                {
                    if (a[i] > prev[i]) { born[i] = f; start[i] = a[i]; }   // a new star
                    else if (born[i] >= 0 && f - born[i] == fps)
                    {
                        if (a[i] > 0)
                        {
                            double loss = (start[i] - a[i]) / 0.5;
                            stars++; sum += loss; lo = Math.Min(lo, loss); hi = Math.Max(hi, loss);
                            if (loss >= 0.70 && loss <= 0.80) near++;
                        }
                        born[i] = -1;
                    }
                    prev[i] = a[i];
                }
            }
            double mean = stars > 0 ? sum / stars : 0;
            bool spread = fps == 60 && (near < 0.95 * stars || lo < 0.62 || hi > 0.88);
            if (stars < 200 || Math.Abs(mean - 0.75) > 0.03 || spread)
                Fail("starlight", "at " + fps + " frames a second a star loses " + mean.ToString("0.000", Invariant) + " of the fade rate over a second on average (" + lo.ToString("0.00", Invariant) + " to "
                     + hi.ToString("0.00", Invariant) + ", " + near + " of " + stars + " stars between 0.70 and 0.80)");
        }

        // the colors a device's own program plays of a color list (Eyes' program played 3 of
        // up to 16 and its help said nothing of it): a list of white with red at one place, every single color black - the
        // program plays that place when one of its steps (or its start) is not grey. Where it plays the first N of a list
        // that takes more, (shorter explanations) the help says nothing of it. A program that
        // samples the list's gradient (Equalizer's) plays no first N and is left out. Measured on the reference keyboard
        // and bar: the same count on both.
        int capped = 0;
        foreach (IEffect fx in EffectRegistry.All)
        {
            var ap = fx as IHardwareApproximation;
            if (ap == null) continue;
            foreach (ParamSpec list in fx.Params)
            {
                if (list.Type != ParamType.ColorList) continue;
                int most = list.Max > 0 ? (int)list.Max : ParamSpec.MaxColors;
                var firsts = new List<int>();
                foreach (ZoneInfo z in new[] { kb, bar })
                {
                    int first = 0; bool later = false;
                    for (int n = 0; n < most; n++)
                    {
                        bool plays = PlaysListColor(fx, ap, list, most, n, z);
                        if (plays && first == n) first = n + 1; else if (plays) later = true;
                    }
                    firsts.Add(later ? -1 : first);
                }
                if (firsts[0] != firsts[1]) { Fail(fx.Id, "the device's program plays " + firsts[0] + " colors of " + list.Key + " on the reference keyboard and " + firsts[1] + " on its bar"); continue; }
                // Eyes' program plays four colors of a longer list - as many as its 16 steps hold,
                // four steps a color: it played three until then
                if (fx.Id == "eyes" && firsts[0] != 4) Fail(fx.Id, "the device's program plays " + firsts[0] + " colors of " + list.Key + " (want 4: four steps a color fill its 16)");
                if (firsts[0] > 0 && firsts[0] < most) capped++;
            }
        }
        if (capped < 10) Fail("program colors", "only " + capped + " color lists whose program plays their first few: the check no longer finds them");

        // Neon sign's program plays as many of its false starts as its steps hold - two steps a
        // start beside the catch, the hold and the moment out (Approximate): 6 of the setting's 12 (7 to 12 play as 6 in
        // Hardware mode)
        {
            IEffect neon = EffectRegistry.Get("neon");
            var allStarts = new Dictionary<string, object>(); allStarts["starts"] = SpecOf(neon, "starts").Max;
            DeviceProgram prog = ((IHardwareApproximation)neon).Approximate(new EffectParams(EffectParams.WithDefaults(allStarts, neon.Params)), bar.Leds, bar, ProgramLimits.Model);
            int played = (prog.Steps.Count - 3) / 2;
            if (played < 1 || played >= SpecOf(neon, "starts").Max) Fail("neon", "its program plays " + played + " of " + Inv(SpecOf(neon, "starts").Max) + " false starts (" + prog.Steps.Count + " steps)");
        }

        // Game of Life: a strip's world is as wide as the strip and six rows high - taller than its one row
        // (the description said "wider")
        {
            IEffect life = EffectRegistry.Get("life");
            string w = CfgValue("life", StripZone(52), "density", 0.35, "W"), h = CfgValue("life", StripZone(52), "density", 0.35, "H");
            if (w != "52" || h != "6") Fail("life", "a 52-LED strip's world is " + w + " x " + h + " cells (want 52 x 6)");
        }

        // Fireworks: the widest span of lit LEDs over a run with one shell of burst size 0.3 is about twice that in the zone's
        // height on the reference keyboard (not its width: 0.6 of it would be 1.8 heights; "fraction of the
        // device"). And so on the reference bar, a row of the reference keyboard to the effect
        // (SceneKit.AspectOf: the span along it in the keyboard's heights) - a row below the bursts' middles, so a little less
        // (worked out: about 0.5); its aspect of 1 made the fraction one of the bar's length: a burst of 0.3 lit 0.75 of it.
        // The share of a strip's length a burst reaches is its fraction over
        // the effect's aspect there (Cfg.Aspect: a distance along the strip × it is one in heights): about a third on a strip
        // whose LED gaps are no longer than a key of the reference keyboard (18 LEDs and more), and the bigger the fewer LEDs
        // a strip has below that - each gap is a key there (SceneKit.AspectOf). The help said "about a third" on every
        // strip, where one of 10 LEDs takes 0.62 of the fraction
        {
            IEffect fw = EffectRegistry.Get("fireworks");
            foreach (ZoneInfo z in new[] { kb, bar })
            {
                double span = WidestLit(fw, z, 0.3) * SceneKit.AspectOf(z);
                if (span < (z.Is2D ? 0.45 : 0.3) || span > 0.9)
                    Fail("fireworks", "a burst of 0.3 lights at most " + span.ToString("0.00", Invariant) + (z.Is2D ? " of the reference keyboard's height" : " of a height of the reference keyboard along the bar") + " across (want about 0.6)");
            }
            double share = 1 / CfgNumber("fireworks", StripZone(120), "Aspect");   // of the fraction, along a strip of many LEDs
            if (share < 0.3 || share > 0.36) Fail("fireworks", "a burst reaches " + share.ToString("0.000", Invariant) + " of its fraction of the length of a strip of 120 LEDs (want about a third)");
            int fromLeds = 0;
            double fewer = double.MaxValue;   // the share on a strip of one LED fewer
            for (int n = 2; n <= 120 && fromLeds == 0; n++)
            {
                double onN = 1 / CfgNumber("fireworks", StripZone(n), "Aspect");
                if (Math.Abs(onN - share) <= 1e-9 * share) fromLeds = n;
                else if (onN <= share || onN >= fewer)
                    Fail("fireworks", "a burst reaches " + onN.ToString("0.000", Invariant) + " of its fraction of the length of a strip of " + n + " LEDs (want " + (n > 2 ? "less than on " + (n - 1) + " LEDs and " : "") + "more than on many, " + share.ToString("0.000", Invariant) + ")");
                fewer = onN;
            }
            if (fromLeds == 0) Fail("fireworks", "no strip of up to 120 LEDs takes a burst as a strip of 120 does");
        }

        // Snake: cells a second and body length on a grid and on strips of 10, 20, 52 and 120 LEDs (speed 1, length 10)
        {
            var got = new List<string>();
            foreach (ZoneInfo z in new[] { GridZone(20, 6, 1), StripZone(10), StripZone(20), StripZone(52), StripZone(120) })
            {
                var ctx = Ctx(EffectRegistry.Get("snake"), z, null);
                StepAt(EffectRegistry.Get("snake"), ctx, 0, 0);
                object cfg = ctx.State.Extra;
                double scale = (double)cfg.GetType().GetField("Scale").GetValue(cfg);
                int len = (int)cfg.GetType().GetField("Len").GetValue(cfg);
                got.Add((6 * scale).ToString("0.0", Invariant) + "/" + len);
            }
            string all = string.Join(" ", got.ToArray());
            if (all != "6.0/10 6.0/10 6.0/10 15.6/26 36.0/60") Fail("snake", "cells a second / body cells on a 20 x 6 grid and strips of 10, 20, 52, 120 LEDs: " + all + " (want 6.0/10 6.0/10 6.0/10 15.6/26 36.0/60)");
        }

        // Fire: five rising cells over the height are about a key row each on the reference keyboard, and they rise in cells
        {
            IEffect fire = EffectRegistry.Get("fire");
            double cell = 1.0 / (double)SpecOf(fire, "riseScale").Default, row = EffectSupport.RowPitch(kb);
            if (cell / row < 0.8 || cell / row > 1.25) Fail("fire", "a rising cell is " + (cell / row).ToString("0.00", Invariant) + " key rows of the reference keyboard");
            if (SpecOf(fire, "riseSpeed").Unit != "cells/s") Fail("fire", "the rise's unit is " + SpecOf(fire, "riseSpeed").Unit + ": it moves the rising cells");
        }
        Console.WriteLine("Texts against the code: " + (_fail == before ? "ok" : (_fail - before) + " failed"));
    }

    /// <summary>
    /// Tunnel's bright frames (runs of LEDs at half level and more, one color: white) from the middle to the right edge
    /// along the middle of a zone - a keyboard's row nearest the middle height -, the mean of six moments.
    /// </summary>
    static double BrightFrames(ZoneInfo z, double rings)
    {
        var path = new List<int>();
        int row = -1; double best = 9;
        if (z.Is2D) foreach (LedPoint p in z.Leds) if (Math.Abs(p.Y - 0.5) < best) { best = Math.Abs(p.Y - 0.5); row = p.Row; }
        for (int i = 0; i < z.Leds.Length; i++) if (z.Leds[i].X >= 0.5 && (!z.Is2D || z.Leds[i].Row == row)) path.Add(i);
        path.Sort(delegate(int a, int b) { return z.Leds[a].X.CompareTo(z.Leds[b].X); });
        double sum = 0; int moments = 0;
        foreach (double t in new[] { 0.0, 0.3, 0.7, 1.1, 1.6, 2.2 })
        {
            var prm = new Dictionary<string, object>(); prm["rings"] = rings; prm["colors"] = new List<object> { "#ffffff" };
            byte[] rgb = FrameAt("tunnel", z, prm, t);
            int bright = 0; bool inB = false;
            foreach (int i in path) { bool b = rgb[i * 3] >= 128; if (b && !inB) bright++; inB = b; }
            sum += bright; moments++;
        }
        return sum / moments;
    }

    /// <summary>
    /// Whether an effect's in-device program plays the color at place n of a list: the list all white but red at n (most
    /// colors long), every single color setting black - a step (or the start) that is not grey is the red one. At the
    /// slowest speed: where a loop is too fast for every color, fewer play, spread evenly over
    /// the list (EffectSupport.ThinLoop) - the colors the program holds at all are what is counted.
    /// </summary>
    static bool PlaysListColor(IEffect fx, IHardwareApproximation ap, ParamSpec list, int most, int n, ZoneInfo zone)
    {
        var prm = new Dictionary<string, object>();
        foreach (ParamSpec p in fx.Params) if (p.Type == ParamType.Color) prm[p.Key] = "#000000";
        foreach (ParamSpec p in fx.Params) if (p.Key == "speed" && p.Type == ParamType.Number) prm[p.Key] = p.Min;
        var colors = new List<object>();
        for (int i = 0; i < most; i++) colors.Add(i == n ? "#ff0000" : "#ffffff");
        prm[list.Key] = colors;
        DeviceProgram prog = ap.Approximate(new EffectParams(EffectParams.WithDefaults(prm, fx.Params)), zone.Leds, zone, ProgramLimits.Model);
        if (prog == null) return false;
        if (prog.StartR != prog.StartG || prog.StartR != prog.StartB) return true;
        foreach (ProgramStep s in prog.Steps) if (s.R != s.G || s.R != s.B) return true;
        return false;
    }

    /// <summary>Fireworks with one shell of this burst size and no droop, 30 s at 60 frames a second: the widest span of lit LEDs across the zone, in its normalised width.</summary>
    static double WidestLit(IEffect fw, ZoneInfo z, double burst)
    {
        var prm = new Dictionary<string, object>(); prm["burst"] = burst; prm["shells"] = 1.0; prm["gravity"] = 0.0; prm["bg"] = "#000000";
        RenderContext ctx = Ctx(fw, z, prm);
        double widest = 0;
        for (int f = 0; f < 60 * 30; f++)
        {
            StepAt(fw, ctx, f / 60.0, f == 0 ? 0 : 1 / 60.0);
            double lo = 9, hi = -9;
            for (int i = 0; i < z.Leds.Length; i++)
                if (ctx.Rgb[i * 3] + ctx.Rgb[i * 3 + 1] + ctx.Rgb[i * 3 + 2] > 60) { lo = Math.Min(lo, z.Leds[i].X); hi = Math.Max(hi, z.Leds[i].X); }
            if (hi > lo) widest = Math.Max(widest, hi - lo);
        }
        return widest;
    }

    /// <summary>The color a press at the zone's left edge (middle row) gets with these settings, 0.1 s after it, at full level; x = the key's place.</summary>
    static byte[] PressColor(IEffect fx, ZoneInfo zone, Dictionary<string, object> prm, out double x)
    {
        int press = -1; double best = 9;
        for (int i = 0; i < zone.Leds.Length; i++) { double d = zone.Leds[i].X + Math.Abs(zone.Leds[i].Y - 0.5); if (d < best) { best = d; press = i; } }
        x = zone.Leds[press].X;
        var rip = fx as IReactivePerKey;
        if (rip != null)
        {
            var buf = new byte[zone.Leds.Length * 3];
            rip.ReactiveColors(new EffectParams(EffectParams.WithDefaults(prm, fx.Params)), zone.Leds, buf);
            return Full(new[] { buf[press * 3], buf[press * 3 + 1], buf[press * 3 + 2] });
        }
        RenderContext ctx = Ctx(fx, zone, prm);
        for (int f = 0; f <= 6; f++)
        {
            ctx.Input.Count = 0;
            if (f == 0) { ctx.Input.Count = 1; ctx.Input.Led[0] = press; ctx.Input.Down[0] = true; ctx.Input.Age[0] = 0; ctx.Input.X[0] = zone.Leds[press].X; ctx.Input.Y[0] = zone.Leds[press].Y; ctx.Input.HalfW[0] = 0; }
            StepAt(fx, ctx, f / 60.0, f == 0 ? 0 : 1 / 60.0);
        }
        int o = press * 3;
        return Full(new[] { ctx.Rgb[o], ctx.Rgb[o + 1], ctx.Rgb[o + 2] });
    }

    /// <summary>A color brought to full level (its brightest channel 255): the color, not how bright it is at the moment.</summary>
    static byte[] Full(byte[] c)
    {
        int m = Math.Max(c[0], Math.Max(c[1], c[2]));
        if (m == 0) return new byte[3];
        return new[] { (byte)(c[0] * 255 / m), (byte)(c[1] * 255 / m), (byte)(c[2] * 255 / m) };
    }

    /// <summary>Two colors alike within a few levels a channel once both are at full level.</summary>
    static bool SameColor(byte[] a, byte[] b)
    {
        byte[] fa = Full(a), fb = Full(b);
        for (int i = 0; i < 3; i++) if (Math.Abs(fa[i] - fb[i]) > 12) return false;
        return true;
    }

    /// <summary>Readings that stay where they are, for the gauges of SettingTests.</summary>
    sealed class HeldSensors : ISignalDriver
    {
        static readonly string[] Names = { SignalNames.CpuTemp, SignalNames.GpuTemp, SignalNames.CpuFan, SignalNames.GpuFan, SignalNames.DgpuActive, SignalNames.FnLock };
        public string Id { get { return "held-sensors"; } }
        public Disclosure Disclosure { get { return new Disclosure(); } }
        public string[] Signals { get { return Names; } }
        public SignalAccess Access(out string reason) { reason = null; return SignalAccess.Available; }
        public SignalInfo[] Probe() { return null; }
        public bool TryGet(string signal, out double value)
        {
            value = signal == SignalNames.CpuTemp ? 63 : signal == SignalNames.GpuTemp ? 71 : signal == SignalNames.CpuFan ? 40 : signal == SignalNames.GpuFan ? 55 : 1;
            return Array.IndexOf(Names, signal) >= 0;
        }
        public event Action<string> SignalEvent { add { } remove { } }
        public string Diagnostics() { return ""; }
    }

    /// <summary>
    /// SettingTests: the settings whose work the pictures of half a minute with held readings cannot show, and why.
    /// "effect.setting", or "effect" for all of an effect's.
    /// </summary>
    static readonly Dictionary<string, string> SeenLater = new Dictionary<string, string>
    {
        { "audioBars", "the sound is held silent" }, { "audioPulse", "the sound is held silent" }, { "laptopReading", "no package gives a reading here" },
        { "lockKeys", "what it shows is the machine's state" }, { "frames", "no pictures" }, { "picture", "no picture" },
        { "levelMeter", "the levels are held: the meter shows while they move" }, { "microphone", "the sound is held silent (GaugesAlikeTests gives it a loudness)" },
        { "countdown.end", "its end is minutes away (CountdownTests)" }, { "countdown.alarm", "as its end" }, { "countdown.alarmColor", "as its end" },
        { "levelMeter.muteColor", "the sound is not muted" },
        { "battery.colors", "held charging" }, { "battery.gradient", "held charging" }, { "battery.lowColor", "not low" }, { "battery.lowLevel", "held charging" },
        { "daylight", "the clock is held at one time of the day" },
        { "timer.rest", "the first break is 25 minutes away" }, { "timer.restColor", "as the break" }, { "timer.flashColor", "as the break" }, { "timer.flashSeconds", "as the break" },
        { "temperature.smooth", "the readings are held" }, { "fanSpeed.smooth", "the readings are held" }, { "gpuLoad.smooth", "the readings are held" },
        { "netActivity.smooth", "the readings are held" }, { "diskActivity.smooth", "the readings are held" },
        { "screenMirror.fps", "the screen is held" }, { "screenMirror.floor", "the held screen is not dark" },
        { "slots.jackpot", "a matter of luck" }, { "stack.flash", "a full stack takes longer" },
        { "keyGlow.hold", "the presses are short" }, { "keyCharge.tremble", "as Key glow's" }, { "arrowWind.repeat", "as Key glow's" },
        { "temperature.bg", "shows with Color while there is no reading" }, { "netActivity.bg", "as the temperature's" }, { "diskActivity.bg", "as the temperature's" },
        { "carWelcome.hold", "with Repeat off the length of a trigger's pass" },
    };

    /// <summary>Settings a zone is not offered that still move something there, and why they are left out all the same.</summary>
    static readonly Dictionary<string, string> NoUseThere = new Dictionary<string, string>
    {
        { "hwWave", "on a single light the wave's places only shift when the loop begins" }, { "hwDisco", "as the wave's" }, { "hwProgram", "as the wave's" },
        { "helix.reverse", "a single light sees the two strands pass, whichever way they turn" }, { "lissajous.b", "a single light has no height to swing in" },
    };

    /// <summary>Values that differ from a setting's default, the far ones first; null for a row without a value of its own.</summary>
    static List<object> OtherValues(ParamSpec p)
    {
        var l = new List<object>();
        switch (p.Type)
        {
            case ParamType.Number:
            case ParamType.Angle:
                double def = Convert.ToDouble(p.Default, Invariant);
                if (p.Max != def) l.Add(p.Max);
                if (p.Min != def) l.Add(p.Min);
                l.Add(p.Min + (p.Max - p.Min) * 0.37);
                return l;
            case ParamType.Bool: l.Add(!(bool)p.Default); return l;
            case ParamType.Color: l.Add("#12c4f6"); l.Add("#fe1cb0"); return l;
            case ParamType.ColorList: l.Add(new List<object> { "#12c4f6", "#fe1cb0" }); l.Add(new List<object> { "#fe1cb0", "#22ff00", "#4040ff" }); return l;
            case ParamType.Enum: foreach (string o in p.Options) if (o != (string)p.Default) l.Add(o); return l;
            case ParamType.Text: l.Add("TX"); return l;
            case ParamType.Steps: l.Add(new List<object> { Step("#12c4f6", 0.5), Step("#fe1cb0", 0.7) }); return l;
            case ParamType.Shortcuts: l.Add(new List<object> { new ShortcutList { Held = ShortcutList.Ctrl, Keys = { 0x14, 0x1A }, Color = "#12c4f6" }.ToObject() }); return l;
        }
        return null;
    }

    /// <summary>
    /// Every effect that shows a level has the same
    /// displays, the same directions, the peak mark and the colors along the meter - and each of them changes its picture.
    /// The level here is the microphone's, which the test sets.
    /// </summary>
    static void GaugesAlikeTests()
    {
        int before = _fail, gauges = 0;
        string[] directions = null;
        foreach (IEffect fx in EffectRegistry.All)
        {
            ParamSpec display = Array.Find(fx.Params, p => p.Key == "display");
            if (display == null || Array.IndexOf(display.Options, GaugeDisplay.Fill) < 0) continue;
            gauges++;
            foreach (string o in GaugeDisplay.All) if (Array.IndexOf(display.Options, o) < 0) Fail(fx.Id + ".display", "does not offer " + o);
            ParamSpec way = Array.Find(fx.Params, p => p.Key == "fillDirection");
            if (way == null) { Fail(fx.Id, "has displays and no direction"); continue; }
            directions = directions ?? way.Options;
            if (string.Join(",", way.Options) != string.Join(",", directions)) Fail(fx.Id + ".fillDirection", string.Join(",", way.Options) + ", another gauge has " + string.Join(",", directions));
            foreach (string key in new[] { "peakColor", "gradient", "bg" })
                if (Array.Find(fx.Params, p => p.Key == key) == null && !(key == "peakColor" && (fx.Id == "clock" || fx.Id == "countdown" || fx.Id == "timer"))   // (time has no peaks)
                    && !(key == "gradient" && fx.Id == "timer")) Fail(fx.Id, "has no " + key);   // (each of its periods has one color)
        }
        if (gauges < 12) Fail("gauges", "only " + gauges + " effects show a level as a gauge");
        var mic = EffectRegistry.Get("microphone");
        var seen = new Dictionary<string, string>();
        try
        {
            foreach (string d in GaugeDisplay.All)
                foreach (string way in directions)
                {
                    RenderContext ctx = Ctx(mic, ReferenceMachine.Keyboard, With(With(new Dictionary<string, object>(), "display", d), "fillDirection", way));
                    for (int f = 0; f < 40; f++) { MicrophoneEffect.TestLoudness = f < 20 ? 0.1 : 0.02; Step(mic, ctx, f, 20); }
                    string picture = Convert.ToBase64String(ctx.Rgb), other;
                    bool alongNothing = d == GaugeDisplay.Brightness || d == GaugeDisplay.Color || d == GaugeDisplay.Number;   // one light for all LEDs, or a number: no direction
                    if (alongNothing) { if (way == directions[0]) seen[picture] = d; else if (!seen.ContainsKey(picture)) Fail("microphone." + d, "changes with the direction " + way); continue; }
                    if (seen.TryGetValue(picture, out other)) Fail("microphone." + d, "with the direction " + way + " looks like " + other);
                    seen[picture] = d + " " + way;
                }
            // the peak mark stays behind where the sound was and sinks back
            RenderContext mark = Ctx(mic, ReferenceMachine.Bar, With(With(new Dictionary<string, object>(), "peakColor", "#0000ff"), "bg", "#000000"));
            var at = new List<int>();
            for (int f = 0; f < 100; f++)
            {
                MicrophoneEffect.TestLoudness = f < 10 ? 0.2 : 0.005; Step(mic, mark, f, 20);
                if (f != 18 && f != 40 && f != 99) continue;
                int top = -1; for (int i = 0; i < mark.Leds.Length; i++) if (mark.Rgb[i * 3 + 2] == 255 && mark.Rgb[i * 3] == 0) top = i;
                at.Add(top);
            }
            if (!(at[0] > at[1] && at[1] > 0 && at[2] < 0)) Fail("microphone.peakColor", "the mark's last LED 0.4 s, 1.5 s and 4.5 s after the sound: " + string.Join(", ", at.ConvertAll(n => n.ToString(Invariant))));
            // and it asks for frames of its own only while it stands off the value: on the bar, a level that rests at 0.6, falls to 0.2 and rests again
            var peaked = new GaugeLook(new EffectParams(With(With(new Dictionary<string, object>(), "peakColor", "#0000ff"), "display", GaugeDisplay.Fill)), mic.Params, ReferenceMachine.Bar);
            RenderContext on = Ctx(mic, ReferenceMachine.Bar);
            var asks = new List<double>();
            for (int f = 0; f < 100; f++)
            {
                on.T = f / 20.0; on.Dt = f == 0 ? 0 : 0.05;
                double level = f < 40 ? 0.6 : 0.2;
                peaked.Paint(on, level, level * 100, new List<int[]> { new[] { 0, 255, 0 } }, null, new[] { 0, 0, 0 }, true);
                if (f == 30 || f == 50 || f == 99) asks.Add(peaked.Fps);
            }
            if (asks[0] != 0 || asks[1] != 20 || asks[2] != 0) Fail("gauge.peakColor", "the frames asked for with the mark on the value, off it and on it again: " + string.Join(", ", asks.ConvertAll(Inv)) + ", not 0, 20, 0");
            // quieter is less light, silence none, and the sensitivity lifts it
            double[] sums = new double[4];
            for (int k = 0; k < 4; k++)
            {
                RenderContext ctx = Ctx(mic, ReferenceMachine.Bar, With(With(new Dictionary<string, object>(), "peakColor", "#000000"), "gain", k == 3 ? 12.0 : 0.0));
                for (int f = 0; f < 60; f++) { MicrophoneEffect.TestLoudness = new[] { 0.0, 0.01, 0.1, 0.01 }[k]; Step(mic, ctx, f, 20); }
                foreach (byte b in ctx.Rgb) sums[k] += b;
            }
            if (!(sums[0] < sums[1] && sums[1] < sums[3] && sums[1] < sums[2])) Fail("microphone", "silence, quiet, loud, quiet with +12 dB light " + string.Join(", ", Array.ConvertAll(sums, Inv)));
        }
        finally { MicrophoneEffect.TestLoudness = -1; }
        if (_fail == before) Console.WriteLine("Gauges: " + gauges + " effects show a level, all with the same " + GaugeDisplay.All.Length + " displays and " + directions.Length + " directions");
    }

    /// <summary>The countdown: its length is its own, it empties evenly, flashes at the end, and then goes, stays or begins anew.</summary>
    static void CountdownTests()
    {
        int before = _fail;
        var fx = EffectRegistry.Get("countdown");
        var hour = With(With(With(new Dictionary<string, object>(), "hours", 1.0), "minutes", 2.0), "seconds", 3.0);
        double pass = ((ICycleLength)fx).CycleSeconds(new EffectParams(EffectParams.WithDefaults(hour, fx.Params)), ReferenceMachine.Keyboard);
        if (pass != 3723 + 5) Fail("countdown", "1 h 2 min 3 s and 5 s of alarm are one pass of " + Inv(pass) + " s");
        if (!(fx is IContentPass)) Fail("countdown", "a trigger would cut its pass short");
        var ten = With(With(With(new Dictionary<string, object>(), "minutes", 0.0), "seconds", 10.0), "alarm", 2.0);
        foreach (string end in new[] { "leave", "stay", "again" })
        {
            RenderContext ctx = Ctx(fx, ReferenceMachine.Bar, With(ten, "end", end));
            var said = new System.Text.StringBuilder();
            foreach (double t in new[] { 0.0, 5.0, 10.1, 10.3, 12.5 })
            {
                StepAt(fx, ctx, t, 0.1);
                int lit = 0; for (int i = 0; i < ctx.Leds.Length; i++) if (ctx.Rgb[i * 3] + ctx.Rgb[i * 3 + 1] + ctx.Rgb[i * 3 + 2] > 40) lit++;
                said.Append(ctx.Show <= 0 ? "gone " : Inv(Math.Round(10.0 * lit / ctx.Leds.Length)) + " ");
            }
            string want = "10 5 10 0 " + (end == "leave" ? "gone " : end == "stay" ? "0 " : "10 ");
            if (said.ToString() != want) Fail("countdown", "tenths lit at 0, 5, 10.1, 10.3 and 12.5 s of ten with \"" + end + "\": " + said + "- want " + want);
        }
        if (_fail == before) Console.WriteLine("Countdown: its own length is its pass, it empties, flashes, and goes / stays / begins anew");
    }

    /// <summary>
    /// The shortcut guide: what lights for a combination - the common shortcuts, the user's lists beside them, a
    /// program's list in their place while it is in front -, the Ctrl that Windows sends along with AltGr, a letter where
    /// the layout has it, and nothing at all without a held key or for a combination nobody filled.
    /// </summary>
    static void ShortcutGuideTests()
    {
        int before = _fail;
        var fx = EffectRegistry.Get("shortcuts"); ZoneInfo kb = ReferenceMachine.Keyboard;
        const int A = 0x04, C = 0x06, G = 0x0A, Q = 0x14, E = 0x08, LCtrl = 0xE0, Shift = 0xE1, Alt = 0xE2, AltGr = 0xE6;
        var lists = new List<object>
        {
            new ShortcutList { Held = ShortcutList.Ctrl, Keys = { Q }, Color = "#00ff00" }.ToObject(),
            new ShortcutList { Held = ShortcutList.Ctrl, Keys = { G }, Color = "#0000ff", Program = "Blender" }.ToObject(),
            new ShortcutList { Held = ShortcutList.AltGr, Keys = { E }, Color = "#ff0000" }.ToObject()
        };
        Func<bool, string, int[], string> lit = delegate(bool own, string program, int[] held)
        {
            var prm = With(With(new Dictionary<string, object>(), "fade", 0.0), "heldColor", "#000000");
            RenderContext ctx = Ctx(fx, kb, own ? With(prm, "lists", lists) : prm);
            int[] usages = EffectSupport.KeyUsages(ctx);
            foreach (int u in held) ctx.Input.Held[Array.IndexOf(usages, u)] = true;
            ShortcutGuideEffect.ProgramInFront = program;
            StepAt(fx, ctx, 1, 0.1);
            if (ctx.Show <= 0) return "nothing";
            var s = new System.Text.StringBuilder();
            foreach (int u in new[] { A, C, G, Q, E }) { int i = Array.IndexOf(usages, u) * 3; s.Append(ctx.Rgb[i] + ctx.Rgb[i + 1] + ctx.Rgb[i + 2] > 60 ? (char)('A' + u - A) : '-'); }
            return s.ToString();
        };
        Func<char, int> place = ShortcutGuideEffect.KeyOfLetter;
        try
        {
            ShortcutGuideEffect.KeyOfLetter = null;
            Action<string, string, string> want = delegate(string what, string got, string expected) { if (got != expected) Fail("shortcuts", what + ": " + got + ", want " + expected); };
            want("nothing held", lit(true, "", new int[0]), "nothing");
            want("Ctrl, the common shortcuts", lit(false, "", new[] { LCtrl }), "AC---");
            want("Ctrl with a list for every program", lit(true, "notepad.exe", new[] { LCtrl }), "AC-Q-");
            want("Ctrl with the program's own list", lit(true, "blender.exe", new[] { LCtrl }), "--GQ-");
            want("Ctrl + Alt + Shift, which nobody filled", lit(true, "", new[] { LCtrl, Alt, Shift }), "nothing");
            want("AltGr as the keyboard sends it", lit(true, "", new[] { AltGr }), "----E");
            want("AltGr with the Ctrl Windows sends along", lit(true, "", new[] { LCtrl, AltGr }), "----E");
            ShortcutGuideEffect.KeyOfLetter = letter => letter == 'A' ? Q : letter == 'Q' ? A : 0;
            want("Ctrl in a layout with A where Q is", lit(false, "", new[] { LCtrl }), "-C-Q-");
            // the layout changes under the held key, or between two holds: the letters lit where the layout before had them
            RenderContext on = Ctx(fx, kb, With(With(new Dictionary<string, object>(), "fade", 0.0), "heldColor", "#000000")); int[] all = EffectSupport.KeyUsages(on);
            on.Input.Held[Array.IndexOf(all, LCtrl)] = true;
            Func<double, string> shows = delegate(double at) { StepAt(fx, on, at, 0.1); string s = ""; foreach (int u in new[] { A, Q }) { int i = Array.IndexOf(all, u) * 3; s += on.Rgb[i] + on.Rgb[i + 1] + on.Rgb[i + 2] > 60 ? (char)('A' + u - A) : '-'; } return s; };
            ShortcutGuideEffect.Layout = () => 1; string french = shows(1);
            ShortcutGuideEffect.KeyOfLetter = null; ShortcutGuideEffect.Layout = () => 2; string american = shows(1.1);
            want("another layout under the held Ctrl", french + " " + american, "-Q A-");
            // the held key has its own color from the first frame on: it was painted as the hold before had it, dark for a frame
            RenderContext first = Ctx(fx, kb, With(With(new Dictionary<string, object>(), "fade", 0.0), "heldColor", "#ff0000")); int ctrl = Array.IndexOf(all, LCtrl);
            first.Input.Held[ctrl] = true; StepAt(fx, first, 1, 0.1);
            want("the held Ctrl in its first frame", first.Rgb[ctrl * 3] + " " + first.Rgb[ctrl * 3 + 1] + " " + first.Rgb[ctrl * 3 + 2], "255 0 0");
            if (!((IFollowsProgram)fx).NeedsProgram(new EffectParams(With(new Dictionary<string, object>(), "lists", lists))) || ((IFollowsProgram)fx).NeedsProgram(new EffectParams(null))) Fail("shortcuts", "the program in front is watched when no list asks for it, or not when one does");
            // a list survives the file: as an object, through the text of a profile
            ShortcutList back = ShortcutList.From(Json.DeserializeObject(Json.Serialize(lists[1])));
            if (back == null || back.Held != ShortcutList.Ctrl || back.Keys.Count != 1 || back.Keys[0] != G || back.Color != "#0000ff" || back.Program != "Blender") Fail("shortcuts", "a list comes back from its text changed");
        }
        finally { ShortcutGuideEffect.KeyOfLetter = place; ShortcutGuideEffect.Layout = null; ShortcutGuideEffect.ProgramInFront = ""; }
        if (_fail == before) Console.WriteLine("Shortcut guide: common shortcuts, own lists, a program's list, AltGr, the layout's letters");
    }

    /// <summary>
    /// Arrow wind from the Up arrow lights the keys above it - Enter's neighbours up to Delete's
    /// row -, not the ones below or far beside, reaches the edge, and goes out.
    /// </summary>
    static void ArrowWindTests()
    {
        int before = _fail;
        var fx = EffectRegistry.Get("arrowWind"); ZoneInfo kb = ReferenceMachine.Keyboard;
        foreach (int key in new[] { 0x52, 0x50 })   // Up, Left
        {
            RenderContext ctx = Ctx(fx, kb, null);
            int[] usages = EffectSupport.KeyUsages(ctx); int at = Array.IndexOf(usages, key);
            var most = new int[ctx.Leds.Length]; int last = 0;
            for (int f = 0; f < 90; f++)
            {
                ctx.Input.Count = 0;
                if (f == 1) { ctx.Input.Led[0] = at; ctx.Input.Down[0] = true; ctx.Input.Age[0] = 0; ctx.Input.X[0] = ctx.Leds[at].X; ctx.Input.Y[0] = ctx.Leds[at].Y; ctx.Input.HalfW[0] = 0; ctx.Input.Count = 1; }
                StepAt(fx, ctx, f / 30.0, f == 0 ? 0 : 1 / 30.0);
                last = 0;
                for (int i = 0; i < most.Length; i++) { int s = ctx.Rgb[i * 3] + ctx.Rgb[i * 3 + 1] + ctx.Rgb[i * 3 + 2]; most[i] = Math.Max(most[i], s); last = Math.Max(last, s); }
            }
            int inWay = 0, wrong = 0; double farthest = 1;
            for (int i = 0; i < most.Length; i++)
            {
                if (most[i] < 120) continue;
                double dx = ctx.Leds[i].X - ctx.Leds[at].X, dy = ctx.Leds[i].Y - ctx.Leds[at].Y;
                if (key == 0x52 ? dy > 0.05 || Math.Abs(dx) > 0.12 : dx > 0.05 || Math.Abs(dy) > 0.25) wrong++; else inWay++;
                farthest = Math.Min(farthest, key == 0x52 ? ctx.Leds[i].Y : ctx.Leds[i].X);
            }
            if (inWay < 4 || wrong > 0 || farthest > 0.1 || last > 40) Fail("arrowWind", "from key " + key.ToString("X") + ": " + inWay + " keys in its way, " + wrong + " beside it, the farthest at " + farthest.ToString("0.00", Invariant) + ", still lit at the end " + last);
        }
        if (_fail == before) Console.WriteLine("Arrow wind: blows from its key to the edge, along its arrow, and goes out");
    }

    /// <summary>
    /// A key without a LED - the space bar of a keyboard with none under it - whose release nobody told (the session was
    /// locked while it was down: InputState.ReleaseAll) is let go by Key charge once it is seen up, as a key with a LED is, and
    /// its light goes out; while such a key is down it stays. It was not looked at, and stayed charged for good.
    /// </summary>
    static void LostReleaseTests()
    {
        int before = _fail;
        IEffect fx = EffectRegistry.Get("keyCharge"); ZoneInfo kb = ReferenceMachine.Keyboard;
        foreach (int led in new[] { 40, -1 })
        {
            RenderContext ctx = Ctx(fx, kb);
            ctx.Input.VirtualHeld = new bool[1];
            int held = 0, after = 0;
            for (int f = 0; f < 120; f++)
            {
                ctx.Input.Count = 0;
                if (f == 1) { ctx.Input.Led[0] = led; ctx.Input.Down[0] = true; ctx.Input.Age[0] = 0; ctx.Input.X[0] = 0.5f; ctx.Input.Y[0] = 0.5f; ctx.Input.HalfW[0] = 0; ctx.Input.Count = 1; }
                bool down = f >= 1 && f < 60;   // two seconds down, then up without a word
                if (led >= 0) ctx.Input.Held[led] = down; else ctx.Input.VirtualHeld[0] = down;
                StepAt(fx, ctx, f / 30.0, f == 0 ? 0 : 1 / 30.0);
                if (f != 59 && f != 119) continue;
                int sum = 0; foreach (byte b in ctx.Rgb) sum += b;
                if (f == 59) held = sum; else after = sum;
            }
            if (held < 300 || after > 0) Fail("keyCharge", (led < 0 ? "a key without a LED" : "a key") + " lights " + held + " while it is down, and " + after + " two seconds after it came up without an event (0 expected)");
        }
        if (_fail == before) Console.WriteLine("Lost release: a key seen up is let go, with a LED or without");
    }

    static Dictionary<string, object> Step(string color, double seconds) { return new Dictionary<string, object> { { "color", color }, { "seconds", seconds } }; }

    /// <summary>Whether the pictures of an effect's first seconds change with a setting's value, beside these other settings.</summary>
    static bool DoesSomething(IEffect fx, ZoneInfo zone, Dictionary<string, object> basis, ParamSpec p, double seconds)
    {
        RenderContext a = Ctx(fx, zone, basis);
        var runs = new List<RenderContext>();
        foreach (object v in OtherValues(p)) runs.Add(Ctx(fx, zone, With(basis, p.Key, v)));
        for (int f = 0; f < seconds * 20; f++)
        {
            Step(fx, a, f, 20);
            foreach (RenderContext b in runs)
            {
                Step(fx, b, f, 20);
                if (a.Show != b.Show) return true;   // (how far the layer is there)
                for (int i = 0; i < a.Rgb.Length; i++) if (a.Rgb[i] != b.Rgb[i]) return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Every setting the panel shows changes the picture, and one it
    /// does not show changes nothing: on a keyboard, a light bar and a single light, for every setting of every effect -
    /// those that depend on another one (ParamSpec.When) with the values they are shown for and with all the others, and
    /// those a zone of that kind is not offered (OnRow, OnArea). Found by it: the arms of Spiral, the softness of
    /// Marquee chase and the key's flash of Key ripple did nothing on a keyboard, and a single light was offered some sixty
    /// settings of places and directions.
    /// </summary>
    static void SettingTests()
    {
        int before = _fail, shown = 0, kept = 0;
        var sensors = new HeldSensors();
        SignalBus.Register(sensors);
        try
        {
            foreach (ZoneInfo zone in new[] { ReferenceMachine.Keyboard, ReferenceMachine.Bar, ReferenceMachine.Logo })
                foreach (IEffect fx in EffectRegistry.For(zone.Type))
                {
                    if (SeenLater.ContainsKey(fx.Id)) continue;
                    ParamSpec[] rows = EffectRegistry.ParamsFor(fx, zone, "");
                    foreach (ParamSpec p in rows)
                    {
                        if (OtherValues(p) == null || p.Key == "peakColor") continue;   // (the readings are held, so a peak never stands off its value: GaugesAlikeTests)
                        string tag = fx.Id + "." + p.Key + " [" + zone.Id + "]";
                        var basis = new Dictionary<string, object>();
                        if (p.WhenKey != null)
                        {
                            ParamSpec on = Array.Find(rows, r => r.Key == p.WhenKey);
                            if (on != null)
                            {
                                var values = new List<object>();
                                if (on.Type == ParamType.Bool) { values.Add(true); values.Add(false); } else foreach (string o in on.Options) values.Add(o);
                                bool met = false;
                                foreach (object v in values)
                                {
                                    var with = With(basis, on.Key, v);
                                    if (ParamSpec.Applies(p, rows, new EffectParams(with))) { if (!met) { met = true; basis = with; } continue; }
                                    kept++;
                                    if (DoesSomething(fx, zone, with, p, 6)) Fail(tag, "does something with " + on.Key + " = " + v + ", and the panel hides it then");
                                }
                                if (!met) Fail(tag, "no value of " + on.Key + " shows it");
                            }
                        }
                        shown++;
                        if (!SeenLater.ContainsKey(fx.Id + "." + p.Key) && !DoesSomething(fx, zone, basis, p, 30)) Fail(tag, "changes no picture of half a minute, and the panel shows it");
                    }
                    if (NoUseThere.ContainsKey(fx.Id)) continue;
                    foreach (ParamSpec p in fx.Params)
                    {
                        if (p.Zone == 0 || Array.Exists(rows, r => r.Key == p.Key) || NoUseThere.ContainsKey(fx.Id + "." + p.Key)) continue;
                        kept++;
                        if (DoesSomething(fx, zone, new Dictionary<string, object>(), p, 6)) Fail(fx.Id + "." + p.Key + " [" + zone.Id + "]", "does something there, and the zone is not offered it");
                    }
                }
        }
        finally { SignalBus.Unregister(sensors); }
        // a number in large digits is a choice where there is room for one: not on a strip, nor where a LED lights several keys
        // (there a layer copied from a keyboard fills); and the single color of old is the list's first
        var gauge = EffectRegistry.Get("battery");
        var number = new List<string>();
        ZoneInfo shared = ZoneInfo.OfPackage("24-zone-rgb-keyboard-1st-version", "keyboard");
        foreach (ZoneInfo zone in new[] { ReferenceMachine.Keyboard, ReferenceMachine.Bar, shared, GridZone(16, 5, 1), GridZone(6, 5, 1) })
        {
            ParamSpec display = Array.Find(EffectRegistry.ParamsFor(gauge, zone, ""), r => r.Key == "display");
            bool offered = display != null && Array.IndexOf(display.Options, GaugeDisplay.Number) >= 0 && display.OptionLabels.Length == display.Options.Length;
            string drawn = GaugeDisplay.DisplayOf(new EffectParams(With(new Dictionary<string, object>(), "display", GaugeDisplay.Number)), GaugeDisplay.Fill, GaugeDisplay.All, zone);
            number.Add((offered ? "offered" : "not offered") + ", drawn as " + drawn);
        }
        string numbers = string.Join("; ", number.ToArray());
        if (numbers != "offered, drawn as number; not offered, drawn as fill; not offered, drawn as fill; offered, drawn as number; not offered, drawn as fill")
            Fail("battery.display", "a number on a keyboard, a strip, a keyboard lit in zones, a matrix of 16 x 5 and one of 6 x 5: " + numbers);
        foreach (string id in new[] { "ball", "comet", "scanner", "meteor", "matrixRain", "fireflies", "strobe", "sweep", "keyLightning" })
        {
            var fx = EffectRegistry.Get(id);
            var old = With(new Dictionary<string, object>(), "color", "#123456");
            ((IUpgradesParams)fx).Upgrade(old); ((IUpgradesParams)fx).Upgrade(old);
            var list = new EffectParams(old).List("colors");
            if (old.ContainsKey("color") || list == null || list.Count != 1 || (string)list[0] != "#123456" || SpecOf(fx, "colors") == null) Fail(id, "an older layer's one color is not its list's one color");
        }
        if (shown < 1500 || kept < 200) Fail("settings", "only " + shown + " shown and " + kept + " hidden settings looked at");
        Console.WriteLine("Settings that do something: " + (_fail == before ? "ok" : (_fail - before) + " failed") + " (" + shown + " shown, " + kept + " times one hidden)");
    }

    /// <summary>
    /// The settings panel of every effect reads as it is meant to: every row stands under a
    /// heading (ParamPanel shows none above the rows without a group, and orders the groups by their first row - a
    /// color row without one stood above COLORS, or under the heading of the group before it), but for the frame
    /// animation's own editor row; no two rows of one effect share a label (Circuit board's color and count were both
    /// "Tracks", Plaid's colors and counts both "Row stripes" / "Column stripes"); and Key indicators' switches
    /// stand under a heading of their own, as its performance mode's rows do (they were under "Shape"). The rows
    /// of every kind of zone the effect is offered on, as the panel gets them (EffectRegistry.ParamsFor): the reference
    /// keyboard, its bar and its logo, and a matrix - a row an effect gives a strip or a single light alone, named with
    /// that zone's words, was never looked at (only the keyboard's were).
    /// </summary>
    static void PanelRowTests()
    {
        int before = _fail, rows = 0, zones = 0;
        foreach (ZoneInfo zone in new[] { ReferenceMachine.Keyboard, ReferenceMachine.Bar, ReferenceMachine.Logo, GridZone(16, 5, 1) })
        {
            zones++;
            foreach (IEffect fx in EffectRegistry.For(zone.Type))
            {
                var labels = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (ParamSpec p in EffectRegistry.ParamsFor(fx, zone, ""))
                {
                    if (p.Type == ParamType.Note || p.Type == ParamType.Action) continue;
                    rows++;
                    string tag = fx.Id + " [" + zone.Id + "]";
                    if (string.IsNullOrEmpty(p.Group) && p.Type != ParamType.Frames) Fail(tag, "the row \"" + p.Label + "\" has no heading (group)");
                    string label = p.LabelArgs != null ? string.Format(p.Label, p.LabelArgs) : p.Label;
                    string other;
                    if (labels.TryGetValue(label, out other)) Fail(tag, "two rows are labelled \"" + label + "\": " + other + " and " + p.Key);
                    else labels[label] = p.Key;
                }
            }
        }
        int lockSwitches = 0;   // (a check that finds nothing says so)
        foreach (ParamSpec p in EffectRegistry.Get("lockKeys").Params)
        {
            if (p.Type != ParamType.Bool || p.Signals == null) continue;
            lockSwitches++;
            if (p.Key != "perfMode" && p.Group == "Shape") Fail("lockKeys", "the switch \"" + p.Label + "\" stands under Shape");
        }
        if (lockSwitches < 3) Fail("lockKeys", "only " + lockSwitches + " switches with signals: the check of their group no longer finds them");
        Console.WriteLine("Panel rows: " + (_fail == before ? "ok" : (_fail - before) + " failed") + " (" + rows + " rows on " + zones + " kinds of zone)");
    }

    /// <summary>
    /// The English words the Turkish pack translates once each: a label is one key in the pack, so a
    /// label two kinds of rows share gets one translation for both. Kept for one meaning: "Fade time" - a fade from one
    /// color to another (Breathing, Color cycle, Wave: "Geçiş süresi"); a fade away is "Fade-out time" (Key glow's, Key
    /// cross's and Key paint's were "Fade time", a transition in Turkish); "Frames" - the frame animation's pictures
    /// (Tunnel's frames were "Kareler"); "Segments" - Car welcome lights' chunks (Kaleidoscope's wedges were "Bölümler");
    /// and no label is a day or a month of the schedule's ("Sun", Sunrise's sun color, was "Paz", Sunday). And a row of
    /// LEDs or keys is "satır" in the pack, never "sıra" - the sequence layer's word: every effect text whose
    /// English speaks of a row has "satır" in its Turkish, the keyboard's number row too ("rakam satırı" - "Rakam satırı"
    /// at the start of a sentence - and no "rakam sırası" beside it, as the app's other texts say it: Clock's and
    /// Scrolling text's said "rakam sırası", which this check let through at first), but for a row of things that
    /// is not a row of the zone (the pendulums, the steel balls, the sorted bars, the mirror ball's rows of mirrors).
    /// No label that speaks of switching is a "geçiş" (a fade), and Strobe's rate and Sunrise's sky say in
    /// Turkish what their English says. The pack is read from languages\tr.json of the repository the self-test
    /// reads (SelfTestShared.Repo.Root).
    /// </summary>
    static void PackWordTests()
    {
        int before = _fail, rows = 0;
        var reserved = new Dictionary<string, string[]>
        {
            { "Fade time", new[] { "breathing.fadeSeconds", "colorCycle.fadeSeconds", "hwWave.fadeSeconds" } },
            { "Frames", new[] { "frames.frames" } },
            { "Segments", new[] { "carWelcome.segments" } }
        };
        var calendar = new HashSet<string>(new[] { "Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday",
            "Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec" }, StringComparer.Ordinal);
        string root = SelfTestShared.Repo.Root;
        var pack = new Dictionary<string, string>(StringComparer.Ordinal);
        var entry = new System.Text.RegularExpressions.Regex(@"^\s*""((?:[^""\\]|\\.)*)""\s*:\s*""((?:[^""\\]|\\.)*)""");
        foreach (string line in System.IO.File.ReadAllLines(System.IO.Path.Combine(root, @"languages\tr.json"), System.Text.Encoding.UTF8))
        {
            System.Text.RegularExpressions.Match m = entry.Match(line);
            if (m.Success) pack[System.Text.RegularExpressions.Regex.Unescape(m.Groups[1].Value)] = System.Text.RegularExpressions.Regex.Unescape(m.Groups[2].Value);
        }
        var rowWord = new System.Text.RegularExpressions.Regex(@"(?i)\brows?\b", System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        var notZoneRows = new System.Text.RegularExpressions.Regex(@"(?i)row of bars|row of pendulums|row of steel balls|in the row\b|row of the ball|Rows of small light spots|Spots per row", System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        var numberRow = new System.Text.RegularExpressions.Regex(@"(?i)\bnumber row\b", System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        // the pack's name for it and the old one, case aside in no culture (the invariant lower case keeps "ı" apart from "i")
        var numberRowName = new System.Text.RegularExpressions.Regex(@"(?i)\brakam\s+satır", System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        var numberRowOld = new System.Text.RegularExpressions.Regex(@"(?i)\brakam\s+sıra", System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        int numberRows = 0;
        foreach (IEffect fx in EffectRegistry.All)
        {
            var texts = new List<string> { fx.Name, fx.Description };
            foreach (ParamSpec p in fx.Params)
            {
                string[] allowed;
                if (reserved.TryGetValue(p.Label ?? "", out allowed) && Array.IndexOf(allowed, fx.Id + "." + p.Key) < 0)
                    Fail(fx.Id, "the row " + p.Key + " is labelled \"" + p.Label + "\", which the pack keeps for another setting (" + string.Join(", ", allowed) + ")");
                if (p.Label != null && calendar.Contains(p.Label)) Fail(fx.Id, "the row " + p.Key + " is labelled \"" + p.Label + "\", a day or a month of the schedule in the pack");
                texts.Add(p.Label); texts.Add(p.Description); texts.Add(p.Group);
                if (p.OptionLabels != null) texts.AddRange(p.OptionLabels);
            }
            foreach (string s in texts)
            {
                if (string.IsNullOrEmpty(s) || !rowWord.IsMatch(notZoneRows.Replace(s, ""))) continue;
                string tr;
                if (!pack.TryGetValue(s, out tr)) continue;   // (lang-check reports a text without a translation)
                rows++;
                if (tr.IndexOf("satır", StringComparison.OrdinalIgnoreCase) < 0) Fail(fx.Id, "a row is not \"satır\" in the pack: \"" + s + "\" = \"" + tr + "\"");
                // the number row by its one name: a text that has another row in it ("Satırlar ... rakam sırası") passed
                // the rule above with the number row still a "sıra". Whatever the case of its first
                // letter (a sentence may begin with it), and no "rakam sıra" left beside it: a text that named the number
                // row twice passed with one of them the old word
                if (numberRow.IsMatch(s))
                {
                    numberRows++;
                    if (!numberRowName.IsMatch(tr) || numberRowOld.IsMatch(tr)) Fail(fx.Id, "the number row is not \"rakam satırı\" in the pack: \"" + s + "\" = \"" + tr + "\"");
                }
            }
        }
        if (numberRows < 1) Fail("pack words", "found " + numberRows + " effect texts about the number row (Clock's): the check no longer finds them");
        // a hard switch is no fade: "geçiş" is the pack's word for a fade ("Fade time" = "Geçiş süresi"), so no
        // label that speaks of switching uses it (Police's "Strobe switches" was "Flaş geçişleri"); and two translations
        // that said less than their English: Strobe's rate is a count of flashes ("Saniyedeki flaş." is a
        // fragment, which the shorter texts had brought back), Sunrise's sky changes color (it "turned" - "döner",
        // rotates)
        int switches = 0;
        foreach (IEffect fx in EffectRegistry.All)
            foreach (ParamSpec p in fx.Params)
            {
                string tr;
                if (p.Label == null || p.Label.IndexOf("switch", StringComparison.OrdinalIgnoreCase) < 0 || !pack.TryGetValue(p.Label, out tr)) continue;
                switches++;
                if (tr.IndexOf("geçiş", StringComparison.OrdinalIgnoreCase) >= 0) Fail(fx.Id, "a switch is not \"geçiş\" (a fade) in the pack: \"" + p.Label + "\" = \"" + tr + "\"");
            }
        if (switches < 1) Fail("pack words", "no label speaks of switching: the check no longer finds Police's \"Strobe switches\"");
        string strobe, sunrise;
        pack.TryGetValue(SpecOf(EffectRegistry.Get("strobe"), "rate").Description, out strobe);
        pack.TryGetValue(EffectRegistry.Get("sunrise").Description, out sunrise);
        if (strobe == null || !strobe.StartsWith("Saniyedeki flaş sayısı.", StringComparison.Ordinal)) Fail("strobe", "the rate's help in the pack is not a count of flashes: \"" + strobe + "\"");
        if (sunrise == null || sunrise.IndexOf("gökyüzünün rengi değişir", StringComparison.Ordinal) < 0) Fail("sunrise", "the sky changes color in the description, the pack says: \"" + sunrise + "\"");
        if (pack.Count < 1000 || rows < 20) Fail("pack words", "read " + pack.Count + " pack entries and " + rows + " texts about rows: the check no longer finds them");
        Console.WriteLine("Pack words: " + (_fail == before ? "ok" : (_fail - before) + " failed") + " (" + rows + " texts about rows)");
    }

    /// <summary>
    /// What an effect says about the zone holds on every kind of zone it is offered on:
    /// - a gauge (an effect with a fill direction: it paints the LEDs of its layer, and asks for them to be chosen)
    ///   never says the zone shows, flashes or fades something, nor "the whole zone" (the temperature's ends, the note of
    ///   a blocked reading, the meters' background and the timer's alarm said so);
    /// - Aurora's "Brighter at top" fades the lower rows of a keyboard or a matrix and leaves a strip and a single light
    ///   as bright (every LED of theirs sits at the middle height: it dimmed them to 72.5 % with no gradient);
    /// - Lightning's bolt at width 1 lights about the whole device, not all of it: on average between 80 and 99 % of a
    ///   strip's LEDs rise above the sky when a bolt strikes (it said "1 = whole device");
    /// - Fire's cooling drops from row to row only on a keyboard or a matrix (the help said a drop from the bottom
    ///   row to the top on every zone) and leaves a strip and a single light as
    ///   bright - it lowered every LED of theirs alike; on a keyboard or a matrix it burns hottest at the
    ///   bottom and its heat rises (FireDirection);
    /// - no gauge's help ties its lowest or highest value to the first or the last color: in a fill they are the
    ///   background and the whole gradient (Temperature's low and high marks did).
    /// </summary>
    static void ZoneTextTests()
    {
        int before = _fail;
        var zoneShows = new System.Text.RegularExpressions.Regex(@"(?i)\bthe (whole )?zone (shows|flashes|fades|is)\b|\bthe whole zone\b", System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        int gaugeTexts = 0;   // (a check that finds nothing says so)
        foreach (IEffect fx in EffectRegistry.All)
        {
            bool gauge = false;
            foreach (ParamSpec p in fx.Params) if (p.Key == "fillDirection") gauge = true;
            if (!gauge) continue;
            gaugeTexts++;
            var texts = new List<string> { fx.Description };
            foreach (ParamSpec p in fx.Params) { texts.Add(p.Label); texts.Add(p.Description); }
            foreach (string s in texts) if (s != null && zoneShows.IsMatch(s)) Fail(fx.Id, "a gauge paints the LEDs of its layer, the text says the zone: \"" + s + "\"");
        }
        if (gaugeTexts < 6) Fail("gauges", "only " + gaugeTexts + " gauges (a fillDirection setting): the check of their texts no longer finds them");
        // Aurora: the same pictures with and without "Brighter at top" where there are no rows, other ones on a keyboard
        foreach (ZoneInfo z in new[] { StripZone(10), ReferenceMachine.Logo, ReferenceMachine.Keyboard })
        {
            var on = new Dictionary<string, object>(); on["topBright"] = true;
            var off = new Dictionary<string, object>(); off["topBright"] = false;
            int worst = 0;
            foreach (double t in new[] { 0.4, 1.3, 2.9 })
            {
                byte[] a = FrameAt("aurora", z, on, t), b = FrameAt("aurora", z, off, t);
                for (int i = 0; i < a.Length; i++) worst = Math.Max(worst, Math.Abs(a[i] - b[i]));
            }
            if (z.Is2D && worst == 0) Fail("aurora [" + z.Id + "]", "\"Brighter at top\" changes nothing on a zone with rows");
            if (!z.Is2D && worst > 0) Fail("aurora [" + z.Id + "]", "\"Brighter at top\" changes a zone without rows by " + worst + " levels");
        }
        // Fire's cooling: on a keyboard it cools the rows unevenly (the row it cools most loses at least 0.3 of its
        // light more than the one it cools least); the help said a drop from row to row on every zone.
        // On a strip and a single light, whose LEDs all sit at the middle height, it changes
        // nothing - it lowered every LED's heat alike there (to about 66 % of the light at the default, with no drop
        // anywhere), as Aurora's "Brighter at top" dimmed them. And the direction, on the reference
        // keyboard and a matrix: hottest at the bottom, the heat rising (FireDirection)
        {
            IEffect fire = EffectRegistry.Get("fire");
            foreach (ZoneInfo z in new[] { StripZone(10), ReferenceMachine.Bar, ReferenceMachine.Logo })
            {
                int changed = 0;
                foreach (double t in new[] { 0.4, 1.3, 2.9 })
                {
                    var cooled = new Dictionary<string, object>(); cooled["coolTop"] = 1.0;
                    var none = new Dictionary<string, object>(); none["coolTop"] = 0.0;
                    byte[] a = FrameAt("fire", z, cooled, t), c = FrameAt("fire", z, none, t), d = FrameAt("fire", z, null, t);
                    for (int i = 0; i < a.Length; i++) { if (a[i] != c[i]) changed++; if (d[i] != c[i]) changed++; }
                }
                if (changed > 0) Fail("fire [" + z.Id + "]", "the cooling changes a zone without rows (" + changed + " bytes at cooling 1 or at the default unlike without cooling)");
            }
            ZoneInfo keys = ReferenceMachine.Keyboard;
            {
                var on = new double[keys.Rows]; var off = new double[keys.Rows];
                foreach (double t in new[] { 0.4, 1.3, 2.9, 4.1 })
                {
                    var cooled = new Dictionary<string, object>(); cooled["coolTop"] = 1.0;
                    var none = new Dictionary<string, object>(); none["coolTop"] = 0.0;
                    byte[] a = FrameAt("fire", keys, cooled, t), c = FrameAt("fire", keys, none, t);
                    for (int i = 0; i < keys.Leds.Length; i++) { int r = keys.Leds[i].Row; on[r] += a[i * 3] + a[i * 3 + 1] + a[i * 3 + 2]; off[r] += c[i * 3] + c[i * 3 + 1] + c[i * 3 + 2]; }
                }
                double most = 0, least = 1;
                for (int r = 0; r < keys.Rows; r++) if (off[r] > 0) { double loss = 1 - on[r] / off[r]; most = Math.Max(most, loss); least = Math.Min(least, loss); }
                if (most - least < 0.3) Fail("fire [keyboard]", "the cooling takes " + least.ToString("0.00", Invariant) + " to " + most.ToString("0.00", Invariant) + " of the rows' light: not a drop from row to row");
            }
            FireDirection(ReferenceMachine.Keyboard);
            FireDirection(GridZone(16, 8, 1));
        }
        // a gauge's lowest and highest values are no color of its list: in a fill the lowest is an empty meter (the
        // background) and the highest the whole gradient, in Brightness the lowest is its dimmest - the first and the last
        // color are the Color display's alone (the temperature's low and high marks said "(the first color)" and "(the
        // last color)")
        {
            ZoneInfo strip = StripZone(10);
            var ctx = new RenderContext(); ctx.Leds = strip.Leds; ctx.Rgb = new byte[strip.Leds.Length * 3]; ctx.Zone = strip;
            var scale = new List<int[]> { new[] { 255, 0, 0 }, new[] { 0, 0, 255 } };
            int[] dark = { 0, 0, 0 };
            GaugeSteps steps = GaugeSteps.For(null, ctx, GaugeDisplay.Right);
            GaugeDisplay.Paint(ctx, steps, GaugeDisplay.Fill, 0, scale, null, dark, true, true, new byte[6]);
            bool emptyAtLowest = AllAt(ctx.Rgb, 0, 0, 0);
            Array.Clear(ctx.Rgb, 0, ctx.Rgb.Length);
            GaugeDisplay.Paint(ctx, steps, GaugeDisplay.Fill, 1, scale, null, dark, true, true, new byte[6]);
            bool gradientAtHighest = !AllAt(ctx.Rgb, 0, 0, 255);
            if (!emptyAtLowest || !gradientAtHighest) Fail("gauges", "a fill at its lowest value is " + (emptyAtLowest ? "" : "not ") + "the background, at its highest " + (gradientAtHighest ? "" : "not ") + "the gradient");
            var colorWord = new System.Text.RegularExpressions.Regex(@"(?i)\b(first|last) colou?r\b", System.Text.RegularExpressions.RegexOptions.CultureInvariant);
            int helped = 0;   // (a check that finds nothing says so)
            foreach (IEffect fx in EffectRegistry.All)
            {
                bool gauge = false;
                foreach (ParamSpec p in fx.Params) if (p.Key == "fillDirection") gauge = true;
                if (!gauge) continue;
                helped++;
                foreach (ParamSpec p in fx.Params)
                    if (p.Description != null && colorWord.IsMatch(p.Description) && p.Key != "display")
                        Fail(fx.Id, "the help of " + p.Key + " ties a value to the first or the last color, which only the Color display shows: \"" + p.Description + "\"");
            }
            if (helped < 6) Fail("gauges", "only " + helped + " gauges (a fillDirection setting): the check of their helps no longer finds them");
        }
        // Lightning at width 1: the share of a strip's LEDs above the sky when a bolt strikes
        {
            IEffect lightning = EffectRegistry.Get("lightning");
            var prm = new Dictionary<string, object>(); prm["width"] = 1.0; prm["afterglow"] = 0.0; prm["bg"] = "#000000"; prm["bolt"] = "#ffffff";
            ZoneInfo strip = StripZone(200);
            RenderContext ctx = Ctx(lightning, strip, prm);
            double share = 0, least = 1, lastEnd = -1; int bolts = 0;
            for (int f = 0; f < 60 * 120; f++)
            {
                StepAt(lightning, ctx, f / 60.0, f == 0 ? 0 : 1 / 60.0);
                double end = ctx.State.A[0];
                if (end == lastEnd || end <= f / 60.0) continue;
                lastEnd = end; bolts++;
                int lit = 0; for (int i = 0; i < strip.Leds.Length; i++) if (ctx.Rgb[i * 3] > 0) lit++;
                share += lit / (double)strip.Leds.Length; least = Math.Min(least, lit / (double)strip.Leds.Length);
            }
            share /= Math.Max(1, bolts);
            if (bolts < 50 || share < 0.8 || share > 0.99 || least >= 1) Fail("lightning", "at width 1 a bolt lights " + share.ToString("0.00", Invariant) + " of a strip on average, at least " + least.ToString("0.00", Invariant) + " (" + bolts + " bolts)");
        }
        Console.WriteLine("Zone texts: " + (_fail == before ? "ok" : (_fail - before) + " failed"));
    }

    /// <summary>
    /// Fire burns hottest at the bottom and its heat rises, on a keyboard as on a matrix. With its
    /// defaults the bottom row gives at least twice the light of the top row (over five moments). And with the rising cells
    /// alone - no flicker (Rise / flicker mix 1), no cooling, one column of cells a half of the zone (Cell columns 1) - a
    /// LED shows, a rise's time later, what a LED one row lower in its half showed (the rise's time: the two LEDs' heights
    /// apart × Rise cell height / Rise speed), within a level a channel on average, and not what a LED one row higher
    /// showed. It burned upside down until then (measured on the reference keyboard: the F-key row brightest, the cells
    /// moving down), while the device's program sends its heat up.
    /// </summary>
    static void FireDirection(ZoneInfo z)
    {
        string tag = "fire [" + z.Id + " " + z.Columns + " x " + z.Rows + "]";
        double topLight = 0, bottomLight = 0; int topLeds = 0, bottomLeds = 0;
        foreach (double t in new[] { 0.4, 1.3, 2.9, 4.1, 6.7 })
        {
            byte[] f = FrameAt("fire", z, null, t);
            for (int i = 0; i < z.Leds.Length; i++)
            {
                int light = f[i * 3] + f[i * 3 + 1] + f[i * 3 + 2];
                if (z.Leds[i].Row == 0) { topLight += light; topLeds++; }
                else if (z.Leds[i].Row == z.Rows - 1) { bottomLight += light; bottomLeds++; }
            }
        }
        double top = topLight / Math.Max(1, topLeds), bottom = bottomLight / Math.Max(1, bottomLeds);
        if (topLeds == 0 || bottomLeds == 0 || bottom < 2 * top) Fail(tag, "the bottom row gives " + bottom.ToString("0", Invariant) + " a LED, the top row " + top.ToString("0", Invariant) + " (want the bottom at least twice the top: the flames burn hottest at the bottom)");
        IEffect fire = EffectRegistry.Get("fire");
        var prm = new Dictionary<string, object>(); prm["noiseMix"] = 1.0; prm["coolTop"] = 0.0; prm["cellScaleX"] = 1.0;
        double perSecond = (double)SpecOf(fire, "riseSpeed").Default / (double)SpecOf(fire, "riseScale").Default;   // heights a second at speed 1
        double up = 0, down = 0; int pairs = 0;
        for (int u = 0; u < z.Leds.Length; u++)
            for (int l = 0; l < z.Leds.Length; l++)
            {
                LedPoint a = z.Leds[u], b = z.Leds[l];
                if (b.Row != a.Row + 1 || (a.X < 0.5) != (b.X < 0.5)) continue;   // u one row above l, in the same half
                double lag = (b.Y - a.Y) / perSecond;
                foreach (double t in new[] { 0.7, 2.3 })
                {
                    byte[] now = FrameAt("fire", z, prm, t), later = FrameAt("fire", z, prm, t + lag);
                    for (int ch = 0; ch < 3; ch++) { up += Math.Abs(later[u * 3 + ch] - now[l * 3 + ch]); down += Math.Abs(later[l * 3 + ch] - now[u * 3 + ch]); }
                }
                pairs++;
            }
        up /= Math.Max(1, pairs * 6); down /= Math.Max(1, pairs * 6);
        if (pairs < 20 || up > 1 || down < 10) Fail(tag, "a rise's time later a LED shows, on average, " + up.ToString("0.0", Invariant) + " levels a channel off what the LED below it showed and " + down.ToString("0.0", Invariant) + " off what the LED above it showed (" + pairs + " pairs; want the heat to rise: within 1, and 10 or more)");
    }

    /// <summary>
    /// No text or comment of the effects calls a number "legacy": the early app it meant is
    /// nothing a reader of this repository knows - a comment says what the number is ("a pass every 2 s at speed 1").
    /// Comet, Fire (its rise cells' help too), Gradient scroll, Police, Rainbow wave and Ripple said so.
    /// </summary>
    static void LegacyWordTests()
    {
        int before = _fail;
        var legacy = new System.Text.RegularExpressions.Regex(@"(?i)\blegacy\b", System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        foreach (KeyValuePair<string, string> src in Facts().Sources)
            foreach (string line in src.Value.Split('\n'))
                if (legacy.IsMatch(line)) Fail("legacy", src.Key + ": " + line.Trim());
        Console.WriteLine("Legacy words: " + (_fail == before ? "ok" : (_fail - before) + " failed"));
    }

    /// <summary>
    /// The effects' comments stay true of the code in the ways they were found false, the classes
    /// of its findings: no number of a stage of the deleted modular plan, nor the plan's name for the work (nobody
    /// can read the plan); no page the app no longer has (the Debug page); the Focus timer by its name, not by the
    /// trademark it was named after; no "keyboard-focused" or "needs the 2-D area" on an effect offered on every zone
    /// (Meteor shower, Snowfall), no "every other effect is a function of time" or "nothing else in the roster
    /// moves in steps" (Stack, Snake: the cell games step and keep what they built too); the reference
    /// keyboard's rows as its package has them (a function row 0.61 high, main rows 1 apart), not 1.08 apart as
    /// they were once; and the zone called the zone - an effect draws on one zone, and a device may drive several
    /// (one controller has the bar and the logo): the device a thing moves across, along, down, up, round, through,
    /// outside or above, crosses, leaves, climbs, walks, fills or covers; the device that stays, rests or looks some
    /// way, or is tiled or split; the whole device, the middle, the edges, the width, a fraction or most of the device,
    /// the keys, LEDs or positions of a device, device widths and device units are the zone's. "On the device" is
    /// left alone - it names the controller that plays a program - and so is something that runs inside it.
    /// Tried on the effects' comments of before the item (3f6a888), read as this check reads them: these words
    /// find 109 places there and none now; the item changed three more that they do not find, which said "on the
    /// device" or "on all devices" (Glitch's blocks, Snake's pace on a strip, Static's tables). The first form of the
    /// rule, a handful of prepositions, found 70 places there. The Focus timer's old name is found in any spelling (4
    /// places before the item), but in the trademark note ("POMODORO is a registered trademark"). Only comments are
    /// read - a string is a text of the app, whose pages call a zone a device - with the comment marks taken out and the
    /// lines run together, so a phrase broken over two lines is found too; a comment that quotes an old text of the app
    /// says what it said in its own words.
    /// </summary>
    static void CommentWordTests()
    {
        int before = _fail, files = 0, chars = 0;
        // { the pattern, what it finds } - the letters' case set aside, in no culture (the Focus timer's old name as well:
        // until that change it was looked for in one spelling only, and "pomodoro" went through)
        string[][] rules =
        {
            new[] { @"\bstage\s+\d|modular\s+rework", "a stage of the deleted modular plan" },   // (\s+ so that a plain search for the plan's words does not find this line)
            new[] { @"\bdebug page\b", "a page the app no longer has" },
            new[] { @"\bpomodoro\b(?!\s+is\s+a\s+registered\s+trademark)", "the Focus timer by its old name, a trademark" },   // (but the trademark note)
            new[] { @"keyboard-focused|needs the 2-D area", "a keyboard-only claim of an effect every zone is offered" },
            new[] { @"every other effect is\b|nothing else in the roster|nothing else here accumulates", "a claim about every other effect" },
            new[] { @"1\.08 apart|since its package's 1\.2\.0", "the reference keyboard's rows of an earlier version of its package" },
            // the device for the zone: what a thing does to it (or goes round it by: Cascade's "down (or up) the device"),
            // where it is inside it (not a program that runs inside the device), what the device does or is, its parts and
            // its measures
            new[] { @"\b(across|along|over|round|around|fills?|down|up|cross(es|ing)?|outside|above|below|leaves?|leaving|climbs?|walks?|cover(s|ed|ing)?|through|faces?|snap(s|ped)?|anywhere on|somewhere on)\)? (the|a) device\b"
                    + @"|(?<!\bruns? )\binside (the|a) device\b|\b(the|a) device (stays|rests|looks|wears|spans?)\b|\bthe device is (tiled|split|dark|lit|covered|filled|a tank)\b"
                    + @"|\bwhole[- ]device\b|\b(middle|centre|center|edges?|width|height|length|fraction|fifth|half|most|top|bottom|side|ends?) of (the|a) device\b"
                    + @"|\bdevice (width|height|length|unit|edge)s?\b|\bon a wide device\b|\b(keys?|LEDs?|positions?) of (the|a) device\b", "the device for the zone" }
        };
        var regexes = new System.Text.RegularExpressions.Regex[rules.Length];
        for (int k = 0; k < rules.Length; k++)
            regexes[k] = new System.Text.RegularExpressions.Regex(rules[k][0], System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        var marks = new System.Text.RegularExpressions.Regex(@"/{2,}|/\*|\*/");
        var blanks = new System.Text.RegularExpressions.Regex(@"\s+");
        foreach (KeyValuePair<string, string> src in Facts().Sources)
        {
            files++;
            // the comments alone: what Masked blanks (it writes a space for a comment, '_' for a string) and was not blank
            string text = src.Value, masked = Masked(text);
            var sb = new System.Text.StringBuilder(text.Length);
            for (int i = 0; i < text.Length; i++) sb.Append(masked[i] == ' ' && !char.IsWhiteSpace(text[i]) ? text[i] : ' ');
            string comments = blanks.Replace(marks.Replace(sb.ToString(), " "), " ");
            chars += comments.Length;
            for (int k = 0; k < rules.Length; k++)
                foreach (System.Text.RegularExpressions.Match m in regexes[k].Matches(comments))
                {
                    int from = Math.Max(0, m.Index - 40), to = Math.Min(comments.Length, m.Index + m.Length + 40);
                    Fail("comment words", src.Key + ": " + rules[k][1] + " - \"…" + comments.Substring(from, to - from).Trim() + "…\"");
                }
        }
        if (files < 80 || chars < 200000) Fail("comment words", "read " + files + " files and " + chars + " characters of comments: the check no longer finds the effects' sources");
        Console.WriteLine("Comment words: " + (_fail == before ? "ok" : (_fail - before) + " failed") + " (" + files + " files, " + chars + " characters of comments)");
    }

    /// <summary>
    /// A step clock follows the effect's pace: the step time of every CellCfg.Due call is
    /// divided by the effect's pace setting - its Speed, or Paint splatter's Blobs per second, which it has instead. Invaders'
    /// march was not, while its cannon, its shot and its flash moved at the game's pace: at speed 0.25 a wave still landed
    /// within 9 s with 1 to 3 of its 18 invaders hit, and at speed 4 every wave was cleared (measured on the reference
    /// keyboard) - the setting changed the game's outcome, not its pace. Read from the effects' code (comments and strings
    /// left out): the second argument of each call must end with "/ c.Speed" or "/ c.Rate".
    /// </summary>
    static void StepClockTests()
    {
        int before = _fail, calls = 0;
        var paced = new System.Text.RegularExpressions.Regex(@"/\s*c\.(Speed|Rate)\s*$");
        foreach (KeyValuePair<string, string> src in Facts().Sources)
        {
            string code = Masked(src.Value);
            for (int at = code.IndexOf(".Due(", StringComparison.Ordinal); at >= 0; at = code.IndexOf(".Due(", at + 5, StringComparison.Ordinal))
            {
                // the call's arguments, to its closing parenthesis
                int open = at + 4, depth = 0, end = open;
                for (; end < code.Length; end++) { if (code[end] == '(') depth++; else if (code[end] == ')' && --depth == 0) break; }
                string args = code.Substring(open + 1, Math.Max(0, end - open - 1));
                int comma = args.IndexOf(',');
                calls++;
                if (comma < 0 || !paced.IsMatch(args.Substring(comma + 1)))
                    Fail("step clock", src.Key + ": Due(" + System.Text.RegularExpressions.Regex.Replace(args, @"\s+", " ").Trim() + ") - its step time is not divided by the effect's pace");
            }
        }
        if (calls < 8) Fail("step clock", "found " + calls + " calls of CellCfg.Due (the seven cell effects that step and Invaders): the check no longer finds them");
        Console.WriteLine("Step clocks: " + (_fail == before ? "ok" : (_fail - before) + " failed") + " (" + calls + " calls)");
    }

    // ------------------------------------------------------------------ a single light

    /// <summary>
    /// The effects a single light may show standing still - with the reason. Everything else offered there must move.
    /// The static ones stand still by definition; the gauges and the clock show a reading or the time, which a run of
    /// simulated seconds does not change (the loop self-test's GaugeTests set the gauges' readings); the timer's period
    /// is minutes long (GaugeTests again), and so is the countdown's; Daylight follows the hour of the day; Frames and
    /// Picture show what the user made, of which the defaults have none; Music pulse, Music spectrum and Microphone move
    /// with the sound, Screen mirror with the screen.
    /// </summary>
    static readonly string[] StillOnOneLight =
    {
        "static", "gradient", "picture", "daylight", "battery", "clock", "sysload", "levelMeter", "temperature", "fanSpeed", "gpuLoad",
        "netActivity", "diskActivity", "laptopReading", "timer", "frames", "audioPulse", "audioBars", "screenMirror", "microphone", "countdown"
    };

    /// <summary>
    /// The effects whose single light looks at a crowd - sparks, bubbles, drops, birds, balls, a
    /// pane of drops: they added it up to one color that only shimmered (Embers at full red and green, Bubbles' luma 177 to
    /// 197, Newton's cradle 227 to 254, Rain on glass within 18 levels), which the 24 levels of SingleLightTests let pass.
    /// Their brightness (luma) after the first second must span at least a fifth of its mean. Fountain, Flock and
    /// Lissajous, made to look through a window, are held to it too.
    /// </summary>
    static readonly string[] CrowdsOnOneLight = { "embers", "bubbles", "cradle", "rainGlass", "fountain", "flock", "lissajous" };

    /// <summary>
    /// Every effect offered on a single light moves there: over ten seconds at 30 pictures a second
    /// after its first second (a first picture unlike the rest passed a light that stood still),
    /// with its defaults, the light's color spans at least 24 levels (R + G + B), and it is full white for at most 80 % of
    /// the time - Pool caustics' and Liquid's slow
    /// drift, the slowest of them, span 32 and more. Until then thirteen effects showed one color for good on the
    /// reference machine's logo (Bouncing ball, Binary counter, Four corners, Flock, Fountain, Lissajous, Moiré, Orbits,
    /// Pendulum wave, Plasma globe, Turning gradient, Cube shift, Synthwave), and the golden trace recorded it. On the
    /// reference logo and on a package's point zone. Also: Game of Life's soft changes hold on a single light - no frame
    /// moves a channel faster than a full swing per 70 % of a generation (it stepped every generation there).
    /// And the effects of CrowdsOnOneLight swing their brightness by at least a fifth of its mean.
    /// And an effect with a flash color of its own shows it a fifth of the time at most.
    /// </summary>
    static void SingleLightTests()
    {
        int before = _fail, runs = 0;
        string err;
        Package pk = Package.FromJson("{ \"id\": \"one\", \"type\": \"device\", \"name\": \"One\", \"version\": \"1.0.0\", \"requires\": { \"driver\": \"simulator\" }, \"zones\": [ "
            + "{ \"id\": \"point\", \"type\": \"point\", \"size\": [1, 1], \"leds\": [7] } ] }", PackageSource.Embedded, "test", null);
        ZoneInfo point = DevicePackages.Zone(pk, "point", ProgramLimits.Model, out err);
        if (point == null) { Fail("single light", "the point zone: " + err); return; }
        foreach (ZoneInfo zone in new[] { ReferenceMachine.Logo, point })
            foreach (IEffect fx in EffectRegistry.For(zone.Type))
            {
                if (Array.IndexOf(StillOnOneLight, fx.Id) >= 0) continue;
                RenderContext ctx = NewCtx(zone, zone.Leds, new EffectParams(EffectParams.WithDefaults(null, fx.Params)), 7);   // (a single light: 3 bytes)
                int[] lo = { 255, 255, 255 }, hi = { 0, 0, 0 };
                double lumaLo = 255, lumaHi = 0, lumaSum = 0;   // after the first second (CrowdsOnOneLight)
                int measured = 0, white = 0;
                // an effect with a flash color of its own (a "flash" color setting: Stack's clear,
                // Collision's meeting, Newton's cradle's clack): the frames that show it
                int[] flash = null;
                foreach (ParamSpec ps in fx.Params) if (ps.Key == "flash" && ps.Type == ParamType.Color) flash = ctx.Params.Color("flash", "#ffffff");
                int flashed = 0;
                try
                {
                    for (int f = 0; f <= 330; f++)
                    {
                        ctx.T = f / 30.0; ctx.Dt = f == 0 ? 0 : 1 / 30.0; ctx.Show = 1;
                        Array.Clear(ctx.Rgb, 0, 3);
                        fx.Render(ctx);
                        // the span from the second second on: a first picture unlike the rest let
                        // Rain on glass pass standing still (198 levels from frame 0, 18 from frame 30); and a light that
                        // stays full white most of the time does not show the effect either (Embers: about 85 %)
                        if (f < 30) continue;
                        measured++;
                        if (ctx.Rgb[0] >= 250 && ctx.Rgb[1] >= 250 && ctx.Rgb[2] >= 250) white++;
                        if (flash != null && Math.Abs(ctx.Rgb[0] - flash[0]) <= 5 && Math.Abs(ctx.Rgb[1] - flash[1]) <= 5 && Math.Abs(ctx.Rgb[2] - flash[2]) <= 5) flashed++;
                        for (int ch = 0; ch < 3; ch++) { lo[ch] = Math.Min(lo[ch], ctx.Rgb[ch]); hi[ch] = Math.Max(hi[ch], ctx.Rgb[ch]); }
                        double luma = 0.30 * ctx.Rgb[0] + 0.59 * ctx.Rgb[1] + 0.11 * ctx.Rgb[2];
                        lumaLo = Math.Min(lumaLo, luma); lumaHi = Math.Max(lumaHi, luma); lumaSum += luma;
                    }
                }
                catch (Exception ex) { Fail(fx.Id + " [" + zone.Id + "]", ex.GetType().Name + ": " + ex.Message); continue; }
                int span = hi[0] - lo[0] + hi[1] - lo[1] + hi[2] - lo[2];
                runs++;
                if (span < 24) Fail(fx.Id + " [" + zone.Id + "]", "a single light stands still for ten seconds (its color spans " + span + " levels after the first second)");
                if (white > 0.8 * measured) Fail(fx.Id + " [" + zone.Id + "]", "a single light is full white " + (100 * white / measured) + "% of ten seconds: the effect does not show there");
                // a flash is a moment of the effect: on a single light it shows a fifth of the time at most -
                // Stack's showed two thirds of it (a well of one cell: a block, six steps of the flash, again)
                if (flashed > 0.2 * measured) Fail(fx.Id + " [" + zone.Id + "]", "a single light shows the effect's flash color " + (100 * flashed / measured) + "% of ten seconds (a fifth at most): the flash is what the effect shows there");
                double lumaMean = lumaSum / measured;
                if (Array.IndexOf(CrowdsOnOneLight, fx.Id) >= 0 && lumaHi - lumaLo < 0.2 * lumaMean)
                    Fail(fx.Id + " [" + zone.Id + "]", "a single light hardly moves: after the first second its brightness spans " + (lumaHi - lumaLo).ToString("0.0", CultureInfo.InvariantCulture)
                         + " of a mean of " + lumaMean.ToString("0.0", CultureInfo.InvariantCulture) + " (at least a fifth of it) - a crowd that adds up to one color");
            }

        // Game of Life: soft changes on a single light
        {
            IEffect life = EffectRegistry.Get("life");
            RenderContext ctx = NewCtx(point, point.Leds, new EffectParams(EffectParams.WithDefaults(null, life.Params)), 3);   // (a single light: 3 bytes)
            // the default generation's 70 % - its default from the effect's own setting: the
            // 0.35 s written out here left the bound as loose as before when the default grew, and the check passed
            double fadeLen = (double)SpecOf(life, "step").Default * 0.7;
            int worst = 0; byte[] prev = null;
            for (int f = 0; f < 1800; f++)
            {
                ctx.T = f / 60.0; ctx.Dt = f == 0 ? 0 : 1 / 60.0;
                Array.Clear(ctx.Rgb, 0, 3);
                life.Render(ctx);
                if (prev != null) for (int ch = 0; ch < 3; ch++) worst = Math.Max(worst, Math.Abs(ctx.Rgb[ch] - prev[ch]));
                prev = (byte[])ctx.Rgb.Clone();
            }
            int allowed = (int)Math.Ceiling(255.0 / 60.0 / fadeLen) + 1;
            if (worst > allowed) Fail("life [point]", "soft changes: a channel moves " + worst + " levels in one frame at 60 fps (a full swing takes 70 % of a generation: at most " + allowed + ")");
        }
        Console.WriteLine("Single light: " + (_fail == before ? "ok" : (_fail - before) + " failed") + " (" + runs + " effects move there)");
    }

    // ------------------------------------------------------------------ effect bugs

    /// <summary>
    /// The classes of the effect bugs, each with a check that fails if it comes back:
    /// - a matrix's size may be given in any units: every effect offered on a grid shows the same pictures whether its
    ///   package gives the size in cells or in ten times (or a tenth of) that - Life took its world from the size, and
    ///   everything sized by EffectSupport.KeyPitch / RowPitch (fourteen effects) was drawn ten times too thin;
    /// - what the typing built outlives a parameter edit: every effect that reacts to keys keeps its state through an
    ///   edit (IKeepsStateOnEdit), and a parameter cache rebuilt with the same values does not change its picture;
    /// - Fireworks: the speed counts once in a shell's flight, and a launch never takes the slot of a burst in the air;
    ///   nor does a ring of Ripple take the slot of a ring still alive;
    /// and the device's own programs of both play a ring or a launch as often as the
    ///   stream on average, where it waits for a slot too;
    /// - Frost: every cell reaches full ice during the hold;
    /// - Screensaver: an axis without room makes no bounces; Paddle ball keeps the ball and
    ///   the paddles on a court one cell high;
    /// - the automatic column count of a grid effect is the zone's own, however many LEDs a strip has - and
    /// Equalizer's in-device program reads it as Render does.
    /// </summary>
    static void EffectBugTests()
    {
        int before = _fail;
        // a matrix in its cells and in other units
        foreach (double scale in new[] { 10.0, 0.1 })
        {
            ZoneInfo a = GridZone(16, 5, 1), b = GridZone(16, 5, scale);
            foreach (IEffect fx in EffectRegistry.For(a.Type))
            {
                RenderContext ca = Ctx(fx, a), cb = Ctx(fx, b);
                int worst = 0;
                for (int f = 0; f < 90; f++)
                {
                    Step(fx, ca, f); Step(fx, cb, f);   // side by side: an effect that reads the clock reads the same second
                    for (int i = 0; i < ca.Rgb.Length; i++) worst = Math.Max(worst, Math.Abs(ca.Rgb[i] - cb.Rgb[i]));
                }
                if (worst > 0) Fail(fx.Id + " [grid 16 x 5]", "the picture changes when the grid's size is given at " + scale.ToString(CultureInfo.InvariantCulture) + " times its cells (" + worst + " levels)");
            }
        }

        // every effect that reacts to keys keeps what the typing built through an edit - and a rebuilt cache changes nothing
        foreach (IEffect fx in EffectRegistry.All)
        {
            if (fx is IInputEffect && !(fx is IKeepsStateOnEdit)) Fail(fx.Id, "reacts to keys but loses its state on a parameter edit (not IKeepsStateOnEdit)");
            if (!(fx is IKeepsStateOnEdit)) continue;
            ZoneInfo kb = ReferenceMachine.Keyboard;
            RenderContext plain = Ctx(fx, kb), edited = Ctx(fx, kb);
            int worst = 0; double at = 0;
            for (int f = 0; f < 120; f++)
            {
                if (f == 60)
                {
                    // the compositor's edit: the same state, a new parameter dictionary, a new version
                    edited.Params = new EffectParams(EffectParams.WithDefaults(new Dictionary<string, object>(edited.Params.Raw), fx.Params));
                    edited.State.ParamsVersion++;
                }
                Step(fx, plain, f); Step(fx, edited, f);
                for (int i = 0; i < plain.Rgb.Length; i++) { int d = Math.Abs(plain.Rgb[i] - edited.Rgb[i]); if (d > worst) { worst = d; at = f / 30.0; } }
            }
            if (worst > 0) Fail(fx.Id, "a parameter edit with the same values changes the picture (" + worst + " levels at t = " + at.ToString("0.00", CultureInfo.InvariantCulture) + " s): something it built was in the parameter cache");
        }

        // Fireworks: one shell at speed 0.5 flies 4.1 s (0.55 + 1.5, at half speed), not 8.2; two shells never cut a burst off
        {
            IEffect fw = EffectRegistry.Get("fireworks");
            ZoneInfo kb = ReferenceMachine.Keyboard;
            var one = new Dictionary<string, object>(); one["speed"] = 0.5; one["shells"] = 1.0; one["launchRate"] = 4.0;
            RenderContext c1 = Ctx(fw, kb, one);
            bool litAt2 = false, darkAt5 = false;
            for (int f = 0; f <= 60 * 5; f++)
            {
                StepAt(fw, c1, f / 60.0, f == 0 ? 0 : 1 / 60.0);
                if (f == 120) litAt2 = !AllAt(c1.Rgb, 2, 3, 10);
                if (f == 300) darkAt5 = AllAt(c1.Rgb, 2, 3, 10);
            }
            if (!litAt2 || !darkAt5) Fail("fireworks", "at speed 0.5 a shell should burst by 2 s and be gone by 5 s (4.1 s of flight): " + (litAt2 ? "" : "nothing at 2 s ") + (darkAt5 ? "" : "still there at 5 s"));
            var two = new Dictionary<string, object>(); two["shells"] = 2.0; two["launchRate"] = 0.3;
            RenderContext c2 = Ctx(fw, kb, two);
            int cut = 0, launches = 0;
            double[] last = null;
            for (int f = 0; f <= 60 * 30; f++)
            {
                StepAt(fw, c2, f / 60.0, f == 0 ? 0 : 1 / 60.0);
                double[] a = c2.State.A;
                if (last != null)
                    for (int s = 0; s < a.Length; s++)
                        if (a[s] != last[s])
                        {
                            launches++;
                            if (!double.IsNegativeInfinity(last[s]) && (a[s] - last[s]) < 0.55 + 1.5 - 1e-9) cut++;
                        }
                last = (double[])a.Clone();
            }
            if (cut > 0 || launches < 10) Fail("fireworks", "two shells, a launch every 0.3 s: " + cut + " of " + launches + " launches took the slot of a burst still in the air");
        }

        // Ripple's rings as Fireworks' bursts: a new ring never takes the slot of a ring still
        // alive - one ring every 2 s (its life 2.8 s), four every 0.4 s - and waits for one to fade, so no LED drops by more
        // than 80 levels from a frame to the next (a ring cut off at its brightest dropped 117); at the defaults,
        // four every 2 s, one is born every interval as before (15 in 30 s). State: A = each slot's birth time
        {
            IEffect ripple = EffectRegistry.Get("ripple");
            ZoneInfo kb = ReferenceMachine.Keyboard;
            double life = (double)SpecOf(ripple, "life").Default;
            foreach (double[] cs in new[] { new[] { 1.0, 2.0 }, new[] { 4.0, 0.4 }, new[] { 4.0, 2.0 } })
            {
                var prm = new Dictionary<string, object>(); prm["maxRings"] = cs[0]; prm["interval"] = cs[1];
                RenderContext c = Ctx(ripple, kb, prm);
                int cut = 0, born = 0, worst = 0;
                double[] last = null;
                byte[] lastRgb = new byte[c.Rgb.Length];
                for (int f = 0; f <= 60 * 30; f++)
                {
                    double t = f / 60.0;
                    StepAt(ripple, c, t, f == 0 ? 0 : 1 / 60.0);
                    double[] a = c.State.A;
                    if (last == null)
                    {
                        for (int s = 0; s < a.Length; s++) if (a[s] > -50) born++;   // the first ring, at once
                    }
                    else
                    {
                        for (int s = 0; s < a.Length; s++)
                            if (a[s] != last[s]) { born++; if (last[s] > -50 && t - last[s] <= life) cut++; }
                        for (int i = 0; i < c.Rgb.Length; i++) worst = Math.Max(worst, lastRgb[i] - c.Rgb[i]);
                    }
                    last = (double[])a.Clone();
                    Array.Copy(c.Rgb, lastRgb, lastRgb.Length);
                }
                string tag = "ripple [" + Inv(cs[0]) + " rings every " + Inv(cs[1]) + " s]";
                if (cut > 0 || worst > 80) Fail(tag, cut + " of " + born + " rings in 30 s took the slot of a ring still alive (a LED dropped by " + worst + " levels in a frame)");
                bool defaults = cs[0] == 4 && cs[1] == 2;
                if (defaults ? born != 15 : born < (cs[0] == 1 ? 10 : 40)) Fail(tag, born + " rings were born in 30 s (want " + (defaults ? "15: one every 2 s" : cs[0] == 1 ? "at least 10: one each time the last has faded" : "at least 40: four each 2.8 s") + ")");
            }
        }

        // Ripple's and Fireworks' own programs on the
        // device play a ring or a launch as often as the stream does on average. Where every slot is taken when the next is
        // due (Max rings × Spawn interval under Ring life, Max rockets × Launch interval under a shell's flight of 2.05 s) the
        // stream waits for a slot (above), and the programs played one every interval: one ring every 2.08 s on the device
        // where the stream had one every 2.8 s, two rings every 0.5 s 0.64 s (the device's floor) for 1.4, one shell 0.69 s
        // for 2.05, two shells every 0.3 s 0.64 s for 1.03. The stream's mean time between two births over 120 s (State: A
        // = each slot's birth) against the program's loop over its flashes (its steps off the background), a tick and a
        // tenth of the stream's apart at most - at the defaults too, whose programs are as they were
        {
            object[][] paced =
            {
                new object[] { "ripple", "maxRings", 1.0, "interval", 2.0 }, new object[] { "ripple", "maxRings", 2.0, "interval", 0.5 },
                new object[] { "ripple", null, 0.0, null, 0.0 },
                new object[] { "fireworks", "shells", 1.0, "launchRate", 0.7 }, new object[] { "fireworks", "shells", 2.0, "launchRate", 0.3 },
                new object[] { "fireworks", null, 0.0, null, 0.0 }
            };
            ZoneInfo kb = ReferenceMachine.Keyboard;
            foreach (object[] pc in paced)
            {
                IEffect fx = EffectRegistry.Get((string)pc[0]);
                var prm = new Dictionary<string, object>();
                if (pc[1] != null) { prm[(string)pc[1]] = pc[2]; prm[(string)pc[3]] = pc[4]; }
                RenderContext c = Ctx(fx, kb, prm);
                double firstBirth = double.NaN, lastBirth = double.NaN;
                int births = 0;
                double[] was = null;
                for (int f = 0; f <= 30 * 120; f++)
                {
                    StepAt(fx, c, f / 30.0, f == 0 ? 0 : 1 / 30.0);
                    double[] a = c.State.A;
                    for (int s = 0; s < a.Length; s++)
                    {
                        // a slot never born holds -100 (Ripple) or -infinity (Fireworks)
                        if (a[s] < -50 || (was != null && a[s] == was[s])) continue;
                        births++;
                        if (double.IsNaN(firstBirth) || a[s] < firstBirth) firstBirth = a[s];
                        if (double.IsNaN(lastBirth) || a[s] > lastBirth) lastBirth = a[s];
                    }
                    was = (double[])a.Clone();
                }
                double stream = births > 1 ? (lastBirth - firstBirth) / (births - 1) : double.NaN;
                var ep = new EffectParams(EffectParams.WithDefaults(prm, fx.Params));
                DeviceProgram prog = ((IHardwareApproximation)fx).Approximate(ep, kb.Leds, kb, ProgramLimits.Model);
                prog.FitTo(ProgramLimits.Model); prog.Compile();
                int[] dark = ep.Color("bg", "#000000");
                int flashes = 0;
                foreach (ProgramStep ps in prog.Steps) if (ps.R != dark[0] || ps.G != dark[1] || ps.B != dark[2]) flashes++;
                double device = flashes > 0 ? prog.PeriodSeconds / flashes : double.NaN;
                string tag = pc[0] + (pc[1] == null ? " [defaults]" : " [" + Inv((double)pc[2]) + " " + pc[1] + ", " + pc[3] + " " + Inv((double)pc[4]) + " s]");
                if (!(Math.Abs(device - stream) <= DeviceProgram.TickSeconds + 0.1 * stream))
                    Fail(tag, "the device's program plays a ring or a launch every " + device.ToString("0.00", Invariant) + " s, the stream every " + stream.ToString("0.00", Invariant) + " s on average (" + births + " in 120 s): not as often");
            }
        }

        // Frost: during the hold every cell is full ice
        {
            IEffect frost = EffectRegistry.Get("frost");
            RenderContext c = Ctx(frost, ReferenceMachine.Keyboard);
            int holds = 0, short_ = 0;
            bool seen = false;   // this round's hold was looked at
            for (int f = 0; f < 60 * 120 && holds < 3; f++)
            {
                StepAt(frost, c, f / 60.0, f == 0 ? 0 : 1 / 60.0);
                object cfg = c.State.Extra;
                // the hold's seconds at speed 1: from the moment the ice became whole (HoldFrom)
                double[] level = (double[])cfg.GetType().GetField("Level").GetValue(cfg);
                bool whole = (int)cfg.GetType().GetField("Count").GetValue(cfg) >= level.Length;
                double hold = whole ? (c.T - (double)cfg.GetType().GetField("HoldFrom").GetValue(cfg)) * (double)cfg.GetType().GetField("Speed").GetValue(cfg) : 0;
                if (hold == 0) { seen = false; continue; }
                if (seen || hold < 1.9 || hold > 2.0) continue;
                holds++; seen = true;
                foreach (double l in level) if (l < 1) short_++;
            }
            if (holds == 0 || short_ > 0) Fail("frost", "at the end of the hold " + short_ + " cells are not full ice (" + holds + " rounds seen)");
        }

        // Screensaver on grids without room on one axis: no bounces there
        foreach (int[] wh in new[] { new[] { 4, 6 }, new[] { 20, 2 } })
        {
            IEffect dvd = EffectRegistry.Get("dvd");
            RenderContext c = Ctx(dvd, GridZone(wh[0], wh[1], 1));
            for (int f = 0; f < 600; f++) StepAt(dvd, c, f / 60.0, f == 0 ? 0 : 1 / 60.0);
            int hits = (int)c.State.Extra.GetType().GetField("Hits").GetValue(c.State.Extra);
            if (hits > 12) Fail("dvd [grid " + wh[0] + " x " + wh[1] + "]", hits + " bounces in 10 s: it bounces on an axis it fills");
        }
        // Paddle ball on a court one cell high (a matrix of one row), as Screensaver above: the
        // ball and the paddles stay on the row (Cfg.Y, Pl and Pr 0), and the paddles' cells - the row's first and last LED -
        // are lit in every frame. Its Y kept its sign and grew a tick at a time, the paddles followed it off the row
        {
            IEffect pong = EffectRegistry.Get("pong");
            RenderContext ctx = Ctx(pong, GridZone(20, 1, 1));
            int off = 0, dark = 0;
            double far = 0;
            for (int f = 0; f < 600; f++)
            {
                StepAt(pong, ctx, f / 60.0, f == 0 ? 0 : 1 / 60.0);
                object cfg = ctx.State.Extra;
                double y = (double)cfg.GetType().GetField("Y").GetValue(cfg), pl = (double)cfg.GetType().GetField("Pl").GetValue(cfg), pr = (double)cfg.GetType().GetField("Pr").GetValue(cfg);
                if (y != 0 || pl != 0 || pr != 0) off++;
                far = Math.Max(far, Math.Max(Math.Abs(y), Math.Max(Math.Abs(pl), Math.Abs(pr))));
                byte[] rgb = ctx.Rgb;
                int last = rgb.Length - 3;
                if (Math.Max(rgb[0], Math.Max(rgb[1], rgb[2])) < 200 || Math.Max(rgb[last], Math.Max(rgb[last + 1], rgb[last + 2])) < 200) dark++;
            }
            if (off > 0 || dark > 0)
                Fail("pong [grid 20 x 1]", "the ball or a paddle is off the one row in " + off + " of 600 frames (as far as " + far.ToString("0.00", Invariant) + " cells), a paddle's cell is dark in " + dark + ": the court has no room up and down");
        }

        // the automatic columns of a long strip: one per LED
        foreach (int n in new[] { 120, 4096 })
        {
            ZoneInfo strip = StripZone(n);
            string got = CfgValue("snake", strip, "speed", 1.0, "Cols") + " " + CfgValue("stack", strip, "speed", 1.0, "Cols") + " " + CfgValue("equalizer", strip, "speed", 1.0, "Columns")
                         + " " + CfgValue("fire", strip, "speed", 1.0, "CellX") + " " + CfgValue("matrixRain", strip, "speed", 1.0, "Columns");
            string want = n + " " + n + " " + n + " " + n + " " + n;
            if (got != want) Fail("columns [strip " + n + "]", "the automatic columns of Snake, Stack, Equalizer, Fire and Matrix rain are " + got + " (want one per LED: " + want + ")");
            // Equalizer's program reads them as Render does: a wave cycle for four bars
            // (it capped them at 64 of its own: 16 cycles on every strip longer than that)
            IEffect eq = EffectRegistry.Get("equalizer");
            DeviceProgram eqProg = ((IHardwareApproximation)eq).Approximate(new EffectParams(EffectParams.WithDefaults(null, eq.Params)), strip.Leds, strip, ProgramLimits.Model);
            if (eqProg.Wave.Repeats != n / 4.0)
                Fail("equalizer [strip " + n + "]", "the program's wave has " + Inv(eqProg.Wave.Repeats) + " repeats where Render's " + n + " bars make " + Inv(n / 4.0) + " (a wave cycle for four bars)");
        }
        Console.WriteLine("Effect bugs: " + (_fail == before ? "ok" : (_fail - before) + " failed"));
    }

    // ------------------------------------------------------------------ 20 and 60 frames a second

    // Why an effect's pictures may differ at the same moment between 20 and 60 frames a second (FrameStepped). Measured:
    // ChanceEachFrame by the random numbers drawn a second (about three times as many
    // at 60 frames a second as at 20), EventsByFrame by the same count at both rates; the others are read in the
    // effects' code. The cell pictures (CellCfg) and Game of Life left the list: they melt, step
    // and move by time now, and MeltByTime holds them to it.
    const string ChanceEachFrame = "draws a random chance every frame (its rate × dt: the same on average at every frame rate), so the random numbers - and all they make - differ";
    const string EventsByFrame = "what falls due between two frames (a drop back at the rim, a spark burnt out, a new round) is taken on the frame that finds it, and the next random numbers go to it in that order";
    const string Stepped = "moves by its speed × dt a frame, and turns or stops on the frame that finds it past a wall, a paddle, a mark or its neighbours: its path drifts by up to a frame at each";
    const string SlewLimited = "slew-limited (EffectSupport.SlewLimit): it follows the pictures of the frames at a limited pace, and a thin line that crosses a LED within a frame reaches other levels at 20 and at 60 frames a second";
    const string StampedTrail = "its trail is stamped where the thing is at each frame and fades between them: denser at 60 frames a second";
    const string FromTheFrame = "a short event - a bolt, a strike, a false start - shows from the frame that finds it due (the bolt's flash, SceneKit.FrameFlash), so no frame rate loses one: up to 50 ms later at 20 frames a second than at 60";
    const string PressAtFrame = "a key press shows from the frame that sees it, at its full strength: up to 50 ms later at 20 frames a second than at 60";

    /// <summary>
    /// The effects whose pictures differ at the same moment between
    /// 20 and 60 frames a second, each with what makes them differ - everything else must agree within 3 levels. An effect
    /// whose pictures differ and is not here fails, and one here whose pictures agree fails too: the list is the truth, and
    /// FrameRateTests prints it. The motion of these is still by time: their statistics must agree (MotionVerdict). At
    /// first the list filled itself - any effect whose pictures differed was taken - and its statistics could not see
    /// noise drawn anew every frame or a flash that 20 frames a second missed (Neon sign, TV glow).
    /// </summary>
    static readonly Dictionary<string, string> FrameStepped = new Dictionary<string, string>
    {
        { "ball", StampedTrail },
        { "bubbles", EventsByFrame },
        { "confetti", ChanceEachFrame + "; " + SlewLimited },
        { "embers", EventsByFrame },
        { "equalizer", EventsByFrame + "; " + SlewLimited },
        { "eyes", ChanceEachFrame },
        { "flock", Stepped },
        { "fountain", EventsByFrame + "; " + Stepped },
        { "glitch", ChanceEachFrame },
        { "juggle", StampedTrail + "; " + SlewLimited },
        { "keyCharge", PressAtFrame },
        { "keyDrops", PressAtFrame + "; " + Stepped },
        { "keyEqualizer", PressAtFrame },
        { "keyGlow", PressAtFrame },
        { "keyLightning", PressAtFrame },
        { "lightning", FromTheFrame },
        { "matrixRain", EventsByFrame + "; " + SlewLimited },
        { "meteor", EventsByFrame },
        { "mosaic", ChanceEachFrame },
        { "neon", FromTheFrame },
        { "sinewave", SlewLimited },
        { "starlight", ChanceEachFrame + "; " + SlewLimited },
        { "warp", EventsByFrame + "; " + Stepped },
        { "wildfire", PressAtFrame + "; " + EventsByFrame }
    };

    /// <summary>
    /// The effects whose pictures at the same moments agree between 20 and 60 frames a second but
    /// that change faster, between those moments, than 20 frames a second can show - with the reason: their change a
    /// second is lower at 20 (MotionVerdict does not hold it to MostChangeRatio). An effect here whose pictures differ, or
    /// whose change a second agrees (within ListedChangeRatio), fails: the list is the truth.
    /// </summary>
    static readonly Dictionary<string, string> FasterThanTwenty = new Dictionary<string, string>
    {
        { "binary", "its lower rows count up to 36 times a second at speed 1 on a keyboard's six rows, so their right-hand bits flicker faster than 20 frames a second can show (at 60 frames a second the change a second is 1.35 times that at 20 - measured: 1.352 on the reference keyboard, 1.18 on the bar; ListedChangeRatio holds it)" }
    };

    /// <summary>The effects of FasterThanTwenty whose change a second did differ (MotionVerdict), on some zone.</summary>
    static readonly HashSet<string> FasterSeen = new HashSet<string>();

    /// <summary>
    /// The effects whose picture is a live reading that had no hook to hold it still in a test: two
    /// runs saw other values whatever the frame rate. The readings with a hook (the CPU load, the battery, the volume and
    /// the screen's brightness, the GPU, network and disk, the Clock effect's time of day) are held still instead
    /// (FrameRateTests).
    /// The screen and the sound have hooks now, and the run holds them (a still picture,
    /// silence: SelfTestShared.HeldReadings): these effects stay out of the comparisons all the same - one still picture or
    /// none says nothing of how they move, which is the screen's and the sound's in the app.
    /// Daylight's hour has no hook: it is the wall clock's, which moves its color once a minute at most - two
    /// runs in the same minute agree.
    /// </summary>
    static readonly Dictionary<string, string> LiveReadings = new Dictionary<string, string>
    {
        { "screenMirror", "its colors are the screen's at each frame (ScreenSampler)" },
        { "audioBars", "its bars are the sound playing at each frame (AudioCapture)" },
        { "audioPulse", "its pulse is the sound playing at each frame (AudioCapture)" },
        { "microphone", "its level is the sound at each frame (AudioCapture)" }
    };

    /// <summary>
    /// The machine's readings held still for the checks that compare pictures: the CPU and
    /// memory loads at 55 % and 35 %, the battery at 64 % (charging: its light runs, or not), the Clock effect's time of
    /// day (ClockEffect.TestNow, 2026-09-25 10:30:15 - Daylight's hour is the wall clock's still: the file's header), and
    /// what the engine's samplers read (SelfTestShared.HeldReadings: the volume at 60 % and not muted, the
    /// screen's brightness at 40 %, the GPU, network and disk meters, the sound's and the microphone's mute, the touchpad,
    /// the discrete GPU, the screen's picture and the sound playing). FrameRateTests, PlacedStripTests, EnumFallbackTests
    /// and two of AuditEffectTests' checks each wrote these settings out and set them back by hand - a hook added to one copy
    /// would have been left out of the others. Main holds them so for the whole run, first: every
    /// section renders on them - the first rendered levelMeter, the audio effects, Screen mirror, the gauges and the
    /// lock-key effect on the machine's live readings (its sound, its screen, WMI's brightness, the performance counters).
    /// A section that holds them otherwise puts the run's back after it (HoldReadings(true), in a finally).
    /// </summary>
    static void HoldReadings(bool charging)
    {
        SystemLoadEffect.TestCpu = 0.55; SystemLoadEffect.TestMemory = 0.35;
        BatteryGaugeEffect.TestPercent = 64; BatteryGaugeEffect.TestCharging = charging;
        ClockEffect.TestNow = new DateTime(2026, 9, 25, 10, 30, 15);
        SelfTestShared.HeldReadings.Hold();
    }

    /// <summary>The readings HoldReadings held, the machine's again: at the end of Main.</summary>
    static void ReleaseReadings()
    {
        SystemLoadEffect.TestCpu = -1; SystemLoadEffect.TestMemory = -1;
        BatteryGaugeEffect.TestPercent = -1; BatteryGaugeEffect.TestCharging = null;
        ClockEffect.TestNow = null;
        SelfTestShared.HeldReadings.Release();
    }

    /// <summary>
    /// The effects that flash the whole zone - a strobe, a tube, a bolt, a cut of the picture: their
    /// flashes a second (the zone's mean level rising past 60 % of its span after falling below 30 %) must agree between
    /// 20 and 60 frames a second within 15 %. A flash that 20 frames a second missed shows here: Neon sign's strikes were
    /// 22 at 20 and 50 at 60 in 60 s.
    /// </summary>
    static readonly string[] Flashing = { "strobe", "police", "neon", "lightning", "storm", "tvGlow" };

    /// <summary>
    /// The effects that draw their random numbers at their events only - a strike, a kick, a ring, a
    /// launch, a scene - each planned from when the one before was due: their random numbers a second (so their events a
    /// second) must agree between 20 and 60 frames a second within 1 % and two draws. An event planned from the frame that
    /// found the last one due comes later by up to a frame each time: Equalizer's kicks drew 225 numbers a second at 20
    /// frames a second and 233 at 60 before that change.
    /// </summary>
    static readonly string[] EventDraws = { "lightning", "neon", "storm", "equalizer", "ripple", "fireworks", "tvGlow" };

    /// <summary>
    /// How far the change a second (the sum of every LED's change from frame to frame, a second) may
    /// differ between 20 and 60 frames a second: noise drawn anew every frame changes three times as often at 60, a
    /// flicker faster than half of 20 frames a second is seen half as often at 20. Measured at first: Lissajous
    /// 2.03, TV glow 1.93, Neon sign 1.91, Thunderstorm 1.43; the largest after it: Fountain 1.26 (its drops, fast and a
    /// LED wide, are seen less often at 20 frames a second).
    /// </summary>
    const double MostChangeRatio = 1.35;

    /// <summary>
    /// The change-a-second ratio an effect on FasterThanTwenty keeps its place with: below
    /// MostChangeRatio, so that a small change of the effect or of a zone that does not change what it does - Binary counter
    /// measured 1.352 against the 1.35 on the reference keyboard - cannot turn the verdict to "take it off". An effect off
    /// the list is held to MostChangeRatio itself.
    /// </summary>
    const double ListedChangeRatio = 1.2;

    /// <summary>
    /// Every effect and every feature runs at the frame rate that is set.
    /// Every effect, and the compositor with transitions and a trigger, at 20
    /// and at 60 frames a second:
    /// - the time a frame takes: the 99th percentile of two seconds of frames (best of three runs, the machine may be
    ///   busy) must stay within a quarter of the frame's time (4.2 ms at 60, 12.5 ms at 20) for one layer, half of it for
    ///   the compositor with four layers - on the reference machine's zones, the largest built-in ones (the generic
    ///   keyboard's 103 keys, the simulator's 20 x 6 grid) and the largest the package rules allow (a strip of 4096 LEDs, a
    ///   64 x 64 grid, a 64 x 16 keyboard of 4096 keys) - and the deck of the reference keyboard
    ///   and a front strip of 4096 LEDs (DeckScenes), a keyboard without a layout. Mirror ball took 10 ms on 4096 LEDs,
    ///   Lissajous 8, Orbits 7, Bokeh 5: their things were worked out again for every LED; Equalizer 26.5 ms on a deck of
    ///   5120 LEDs: its key rows were measured from every LED, for every LED. Prints every effect's worst share of a frame;
    /// - no byte allocated in the frames (the garbage collector's background collections off while they are counted):
    ///   the compositor's at both rates, and every effect's on every zone for twelve seconds;
    /// - motion by time, not by frames (MotionVerdict): on the reference keyboard and bar the pictures at the same
    ///   moments agree, or the effect is on FrameStepped with its reason; the change a second agrees (MostChangeRatio);
    ///   a flashing effect's flashes a second agree (Flashing), and the events of one that draws its random numbers at its
    ///   events only (EventDraws) - the machine's readings held still, the live readings without a hook left out
    ///   (LiveReadings);
    /// - the flashes at the ends of their settings: a flash as fast as the frames can show it or
    ///   faster flashes at half the frame rate - never a steady light - and one slower at its own rate (Strobe, Police),
    ///   and two of Neon sign's strikes never run into one at its fastest.
    /// </summary>
    static void FrameRateTests()
    {
        int before = _fail;
        string err;
        var ids = new List<string>(); for (int i = 0; i < 4096; i++) ids.Add(i.ToString());
        string head = "{ \"id\": \"big\", \"type\": \"device\", \"name\": \"Big\", \"version\": \"1.0.0\", \"requires\": { \"driver\": \"simulator\" }, \"zones\": [ ";
        var keys = new List<string>();
        for (int r = 0; r < 32; r++)
            for (int col = 0; col < 128; col++)
            {
                int i = r * 128 + col;
                keys.Add("{ \"led\": " + i + ", \"key\": " + (4 + i % 200) + ", \"x\": " + (col * 0.5).ToString(Invariant) + ", \"y\": " + (r * 0.5).ToString(Invariant) + ", \"w\": 0.5, \"h\": 0.5 }");
            }
        Package big = Package.FromJson(head + "{ \"id\": \"strip\", \"type\": \"strip\", \"size\": [4096, 1], \"leds\": [" + string.Join(",", ids.ToArray()) + "] }, "
            + "{ \"id\": \"grid\", \"type\": \"matrix\", \"size\": [64, 64], \"rows\": 64, \"columns\": 64, \"leds\": [" + string.Join(",", ids.ToArray()) + "] }, "
            + "{ \"id\": \"keys\", \"type\": \"keyboard\", \"size\": [64, 16], \"rows\": 16, \"keys\": [" + string.Join(",", keys.ToArray()) + "] }, "
            + "{ \"id\": \"front\", \"type\": \"strip\", \"size\": [4096, 1], \"edge\": \"front\", \"leds\": [" + string.Join(",", ids.ToArray()) + "] } ] }", PackageSource.Embedded, "test", null);
        var zones = new List<ZoneInfo> { ReferenceMachine.Keyboard, ReferenceMachine.Bar, ReferenceMachine.Logo };
        // each zone checked as it is made, with its own reason: one err for all five said the
        // last call's (null on success) and no zone's name
        var made = new List<KeyValuePair<string, KeyValuePair<Package, string>>>
        {
            new KeyValuePair<string, KeyValuePair<Package, string>>("keyboard-generic / keyboard", new KeyValuePair<Package, string>(PackageStore.BuiltIn.Find("keyboard-generic"), "keyboard")),
            new KeyValuePair<string, KeyValuePair<Package, string>>("simulator-matrix / matrix", new KeyValuePair<Package, string>(PackageStore.BuiltIn.Find("simulator-matrix"), "matrix"))
        };
        foreach (string id in new[] { "strip", "grid", "keys" }) made.Add(new KeyValuePair<string, KeyValuePair<Package, string>>("big / " + id, new KeyValuePair<Package, string>(big, id)));
        // the compositor's runs below take the strip and the keyboard of 4096 LEDs by these
        // names: they took zones[5] and zones[7], and a zone made in another order would have been timed in their place
        ZoneInfo bigStrip = null, bigKeys = null;
        foreach (KeyValuePair<string, KeyValuePair<Package, string>> m in made)
        {
            ZoneInfo z = DevicePackages.Zone(m.Value.Key, m.Value.Value, ProgramLimits.Model, out err);
            if (z == null) { Fail("frame rate", "the zone " + m.Key + " could not be made: " + (err ?? "no package")); return; }
            zones.Add(z);
            if (m.Key == "big / strip") bigStrip = z;
            else if (m.Key == "big / keys") bigKeys = z;
        }
        // the deck of the reference keyboard and a strip of 4096 LEDs along its front edge
        // (DeckScenes: the picture a linked effect draws on - a keyboard of 4194 LEDs without a layout, whose key rows are
        // measured from its LEDs, EffectSupport.RowStretch / RowPitch): timed with the zones above. Each row's centre was a
        // pass over every LED, three for every LED of a frame of Equalizer or Music spectrum - 26.5 ms a frame on a
        // deck of 5120 LEDs. Not in the allocation runs below: its frames are a keyboard's and a strip's, which they count already.
        ZoneInfo front = DevicePackages.Zone(big, "front", ProgramLimits.Model, out err);
        DeckScenes deckOf = front == null ? null : DeckScenes.For(new[] { ReferenceMachine.Keyboard, front });
        if (deckOf == null) { Fail("frame rate", "the deck of the reference keyboard and a front strip of 4096 LEDs could not be made: " + (err ?? "no deck")); return; }
        var timed = new List<ZoneInfo>(zones);
        timed.Add(deckOf.Zone);

        // the time a frame takes
        var table = new List<KeyValuePair<double, string>>();
        foreach (IEffect fx in EffectRegistry.All)
        {
            double worst = 0; string where = "";
            foreach (ZoneInfo z in timed)
            {
                if (!Capabilities.Fits(fx, z, AllCaps)) continue;
                foreach (int fps in new[] { 20, 60 })
                {
                    double budget = 1000.0 / fps / 4, p99 = double.MaxValue;
                    for (int run = 0; run < 3 && p99 > budget; run++) p99 = Math.Min(p99, P99(fx, z, fps));
                    double share = p99 / (1000.0 / fps);
                    if (share > worst) { worst = share; where = z.Id + " " + z.Leds.Length + " at " + fps + " fps: " + p99.ToString("0.00", Invariant) + " ms"; }
                    if (p99 > budget) Fail(fx.Id + " [" + z.Id + " " + z.Leds.Length + "]", "a frame at " + fps + " fps takes " + p99.ToString("0.00", Invariant) + " ms (99th percentile), more than a quarter of the frame's " + (1000.0 / fps).ToString("0.0", Invariant) + " ms" + MaybeBusy);
                }
            }
            table.Add(new KeyValuePair<double, string>(worst, fx.Id + " - " + where));
        }
        // every effect's worst share of a frame, the slowest first - the whole table, not the first five
        table.Sort(delegate(KeyValuePair<double, string> a, KeyValuePair<double, string> b) { return b.Key.CompareTo(a.Key); });
        Console.WriteLine("  The 99th percentile of a frame's time, every effect at its worst (zone, frame rate), of " + table.Count + ":");
        foreach (KeyValuePair<double, string> row in table) Console.WriteLine("    " + (row.Key * 100).ToString("0.0", Invariant).PadLeft(5) + " % of a frame - " + row.Value);

        // The bytes the frames allocate are counted with the garbage collector's background
        // collections off (GCLatencyMode.Batch, for the compositor's frames and the effects' below): while one runs, this
        // thread's count moved by 1 to 8 KB on frames that allocate nothing - any effect, any frame (measured with every
        // effect on four zones, three passes: 6 and 8 such frames with them on, none in two runs with them off, set from
        // code or by COMPlus_gcConcurrent=0). That was the "slots" / "rubik" failure of the first pass, whose
        // way round it - the fewest bytes of three windows - let an effect pass that allocates at an event of its own (a
        // new round every few seconds) whenever one window missed the event. A collection already running ends first.
        System.Runtime.GCLatencyMode latency = System.Runtime.GCSettings.LatencyMode;
        System.Runtime.GCSettings.LatencyMode = System.Runtime.GCLatencyMode.Batch;
        GC.Collect();
        int fastRuns = 0;   // the allocation runs at an effect's fastest speed (below)
        try
        {
            // the compositor: four layers, an entrance, a trigger that comes and goes, at both rates - on the strip and the
            // keyboard of 4096 LEDs and on the reference keyboard
            foreach (ZoneInfo z in new[] { bigStrip, bigKeys, ReferenceMachine.Keyboard })
            {
                byte[][] at20 = null; long bytes20 = 0;
                foreach (int fps in new[] { 20, 60 })
                {
                    double p99 = double.MaxValue; byte[][] frames = null; long bytes = 0;
                    for (int run = 0; run < 3 && p99 > 1000.0 / fps / 2; run++) { byte[][] f; p99 = Math.Min(p99, CompositorRun(z, fps, out f, out bytes)); frames = f; }
                    if (p99 > 1000.0 / fps / 2) Fail("compositor [" + z.Id + " " + z.Leds.Length + "]", "a frame of four layers at " + fps + " fps takes " + p99.ToString("0.00", Invariant) + " ms, more than half of the frame" + MaybeBusy);
                    Console.WriteLine("  compositor, four layers and a trigger, " + z.Id + " " + z.Leds.Length + " at " + fps + " fps: " + p99.ToString("0.00", Invariant) + " ms (99th percentile)");
                    // what a transition sets up when it begins may allocate (the same at both rates); three times the frames may not add a byte
                    if (fps == 60 && bytes > bytes20) Fail("compositor [" + z.Id + " " + z.Leds.Length + "]", "its frames allocate: " + bytes20 + " bytes in 5 s at 20 fps, " + bytes + " at 60 fps");
                    if (fps == 20) { at20 = frames; bytes20 = bytes; }
                    else
                    {
                        int worst = 0; double when = 0;
                        for (int k = 0; k < at20.Length; k++) for (int i = 0; i < at20[k].Length; i++) { int d = Math.Abs(at20[k][i] - frames[k][i]); if (d > worst) { worst = d; when = k * 0.1 + 0.05; } }
                        if (worst > 3) Fail("compositor [" + z.Id + "]", "the transitions and the trigger run by frames, not by time: at " + when.ToString("0.0", Invariant) + " s the pictures at 20 and 60 fps differ by " + worst + " levels");
                    }
                }
            }

            // nothing allocated per frame: every effect on every zone, twelve seconds (or its whole round) after two to settle,
            // with key presses for one that takes them, the defaults
            // (the colors of Binary counter, Cell rows, Sorting and Four corners, Frost's and Cell rows' step
            // lists, Light cycles' white, Fuse's bang, and the arrays and objects of the rounds of Sorting, Light cycles,
            // Invaders, Storm, Rain on glass, Cube shift, TV glow and Glitch - up to 160 KB a frame on a long strip). Every
            // byte counts: twelve seconds hold the rounds of the effects that have them (Slot machine's
            // 5.5 s, Cube shift's 10 s), and the first frames that allocate are named, with their bytes.
            foreach (IEffect fx in EffectRegistry.All)
                foreach (ZoneInfo z in zones)
                {
                    if (!Capabilities.Fits(fx, z, AllCaps)) continue;
                    // and at the effect's fastest speed: a round of the
                    // effect's own that no pass declares is not in a window of its pass - Circuit board lays out a new
                    // board every 45 s at speed 1 and declares no pass (its CycleSeconds is EffectBase's 0), so the window
                    // stayed twelve seconds and its new boards' lists and arrays were never counted. At the slider's end
                    // (5x) its board comes every 9 s, inside the window; so does any round that scales with the speed.
                    ParamSpec speed = null;
                    foreach (ParamSpec ps in fx.Params) if (ps.Key == "speed" && ps.Type == ParamType.Number) speed = ps;
                    foreach (bool fast in speed == null ? new[] { false } : new[] { false, true })
                    {
                        RenderContext ctx = fast ? Ctx(fx, z, new Dictionary<string, object> { { "speed", speed.Max } }) : Ctx(fx, z);
                        if (fast) fastRuns++;
                        // the frames as FrameAt gives them - a key press every half second to an
                        // effect that takes them (StepAt gave none, and the presses of Key lightning and Key drops allocated
                        // unseen) -, and a window that holds the effect's whole pass where it declares one of 10 to 120 s
                        for (int f = 0; f < 120; f++) FrameAt(fx, ctx, f, 60);
                        double window = 12;
                        var cycle = fx as ICycleLength;
                        if (cycle != null) { double pass = cycle.CycleSeconds(ctx.Params, z); if (pass > 10 && pass <= 120) window = Math.Max(window, pass + 2); }
                        int end = 120 + (int)Math.Ceiling(window * 60);
                        long bytes = 0; int hits = 0;
                        int[] at = new int[3]; long[] size = new long[3];   // made before the frames: the count is of the frames alone
                        for (int f = 120; f < end; f++)
                        {
                            long counted = GC.GetAllocatedBytesForCurrentThread();
                            FrameAt(fx, ctx, f, 60);
                            long d = GC.GetAllocatedBytesForCurrentThread() - counted;
                            if (d <= 0) continue;
                            if (hits < at.Length) { at[hits] = f; size[hits] = d; }
                            bytes += d; hits++;
                        }
                        if (bytes == 0) continue;
                        var first = new List<string>();
                        for (int k = 0; k < Math.Min(hits, at.Length); k++) first.Add("frame " + at[k] + ": " + size[k] + " bytes");
                        Fail(fx.Id + " [" + z.Id + " " + z.Leds.Length + (fast ? ", speed " + Inv(speed.Max) : "") + "]", "allocates " + bytes + " bytes in " + Inv(window) + " s, on " + hits + " of " + (end - 120) + " frames (" + string.Join(", ", first.ToArray()) + ") - a new object or array in its frames");
                    }
                }
            // the fast runs are made: an effect list without a speed slider, or a key renamed, would leave them out unseen
            if (fastRuns < 100) Fail("allocations", "only " + fastRuns + " runs at an effect's fastest speed: the check no longer finds the speed slider");
        }
        finally { System.Runtime.GCSettings.LatencyMode = latency; }

        // motion by time, the machine's readings held still (two runs of a live reading see other values: System load's
        // CPU load differed by 190 levels) - the battery charging, so that its light runs. The time of day too:
        // the clock read the machine's, and a run whose two frame rates fell on two sides of a second failed (its pictures
        // "differ by 225 levels" on the bar, once in eight runs)
        var differ = new HashSet<string>();
        HoldReadings(true);
        try
        {
            foreach (IEffect fx in EffectRegistry.All)
                foreach (ZoneInfo z in new[] { ReferenceMachine.Keyboard, ReferenceMachine.Bar })
                {
                    if (!Capabilities.Fits(fx, z, AllCaps) || LiveReadings.ContainsKey(fx.Id)) continue;
                    string verdict = MotionVerdict(fx, z, differ);
                    if (verdict != null) Fail(fx.Id + " [" + z.Id + "]", verdict);
                }
        }
        finally { HoldReadings(true); }   // (the run's hold again: Main holds the readings for the whole run)
        foreach (KeyValuePair<string, string> kv in LiveReadings) Console.WriteLine("  not compared between frame rates: " + kv.Key + " - " + kv.Value);
        foreach (KeyValuePair<string, string> kv in FrameStepped)
        {
            if (EffectRegistry.Get(kv.Key) == null) Fail(kv.Key, "is on the list of effects whose pictures may differ between frame rates (FrameStepped), but there is no such effect");
            else if (!differ.Contains(kv.Key)) Fail(kv.Key, "is on the list of effects whose pictures may differ between frame rates (FrameStepped), but its pictures agree: take it off");
        }
        // the list of effects that change faster than 20 frames a second can show is the truth too
        foreach (KeyValuePair<string, string> kv in FasterThanTwenty)
        {
            if (EffectRegistry.Get(kv.Key) == null) Fail(kv.Key, "is on the list of effects that change faster than 20 frames a second can show (FasterThanTwenty), but there is no such effect");
            else if (differ.Contains(kv.Key)) Fail(kv.Key, "is on FasterThanTwenty, but its pictures at the same moments differ between 20 and 60 frames a second: that is FrameStepped's list, with its reason");
            else if (!FasterSeen.Contains(kv.Key)) Fail(kv.Key, "is on FasterThanTwenty, but its change a second agrees between 20 and 60 frames a second: take it off");
            else Console.WriteLine("  changes faster than 20 frames a second can show (its pictures agree): " + kv.Key + " - " + kv.Value);
        }
        Console.WriteLine("  The effects whose pictures differ at the same moment between 20 and 60 frames a second, and why (" + FrameStepped.Count + "):");
        var listed = new List<string>(FrameStepped.Keys);
        listed.Sort(StringComparer.Ordinal);
        foreach (string id in listed) Console.WriteLine("    " + id + ": " + FrameStepped[id]);

        FlashExtremes();
        Console.WriteLine("Frame rates 20 / 60: " + (_fail == before ? "ok" : (_fail - before) + " failed") + " (allocations counted at the defaults and in " + fastRuns + " runs at the fastest speed)");
    }

    /// <summary>
    /// The flashes at the ends of their settings, in flashes a second over 20 s: a strobe of 20 Hz
    /// flashes 10 times a second at 20 frames a second (every other frame: it was an almost steady light) and 20 times at
    /// 60; one of 15 Hz 10 and 15; one of 7 Hz 7 at both (20 frames a second showed 4); 4 Hz on for 90 % goes dark 4
    /// times a second at both (at 20 frames a second it never did). Police at its fastest flash rate (30: 15 flashes a
    /// second) flashes 10 times a second at 20 frames a second and 15 at 60; at speed 5 (the default flash, 20 a second)
    /// 10 and 20. Neon sign at its fastest (speed 5, twelve false starts): never two frames in a row lit by two strikes.
    /// Slot machine at speed 5 with a jackpot every round: at most five flashes a second while it
    /// flashes, at both rates (it flashed 17.5 times a second there).
    /// </summary>
    static void FlashExtremes()
    {
        ZoneInfo bar = ReferenceMachine.Bar;
        object[][] cases =
        {
            new object[] { "strobe", "rate", 20.0, null, null, 10.0, 20.0 },
            new object[] { "strobe", "rate", 15.0, null, null, 10.0, 15.0 },
            new object[] { "strobe", "rate", 7.0, null, null, 7.0, 7.0 },
            new object[] { "strobe", "onTime", 0.9, null, null, 4.0, 4.0 },
            new object[] { "police", "flashRate", 30.0, null, null, 10.0, 15.0 },
            new object[] { "police", "speed", 5.0, "swapRate", 0.1, 10.0, 20.0 }
        };
        foreach (object[] cs in cases)
        {
            IEffect fx = EffectRegistry.Get((string)cs[0]);
            var prm = new Dictionary<string, object>(); prm[(string)cs[1]] = cs[2];
            if (cs[3] != null) prm[(string)cs[3]] = cs[4];
            string what = cs[0] + " " + cs[1] + " " + Convert.ToString(cs[2], Invariant) + (cs[3] != null ? " " + cs[3] + " " + Convert.ToString(cs[4], Invariant) : "");
            for (int r = 0; r < 2; r++)
            {
                int fps = r == 0 ? 20 : 60;
                double want = (double)cs[5 + r];
                RenderContext ctx = Ctx(fx, bar, prm);
                var means = new List<double>();
                for (int f = 0; f <= 20 * fps; f++) { FrameAt(fx, ctx, f, fps); means.Add(Mean(ctx.Rgb)); }
                double lo = double.MaxValue, hi = double.MinValue;
                foreach (double m in means) { lo = Math.Min(lo, m); hi = Math.Max(hi, m); }
                double got = Flashes(means, lo, hi) / 20.0;
                if (Math.Abs(got - want) > 0.5) Fail(what, "at " + fps + " fps it flashes " + got.ToString("0.0", Invariant) + " times a second, not " + want.ToString("0.#", Invariant) + (want * 2 >= fps ? " (at most half the frame rate - every other frame)" : ""));
            }
        }
        // Neon sign at its fastest: the frames of a start-up never show two strikes in a row
        {
            IEffect neon = EffectRegistry.Get("neon");
            var prm = new Dictionary<string, object>(); prm["speed"] = 5.0; prm["starts"] = 12.0;
            foreach (int fps in new[] { 20, 60 })
            {
                RenderContext ctx = Ctx(neon, bar, prm);
                int touching = 0, strikes = 0; double lastAttempt = -1; bool lastLit = false;
                for (int f = 0; f <= 30 * fps; f++)
                {
                    FrameAt(neon, ctx, f, fps);
                    double[] a = ctx.State.A;   // A[0] = the phase (0 = starting), A[4] = the attempt (NeonEffect)
                    if (a == null || a.Length < 7) { touching = -1; break; }
                    // lit by a strike: the tube's mean level is 37 at its residual glow, 127 and more in a strike
                    bool starting = a[0] < 0.5, lit = starting && Mean(ctx.Rgb) > 80;
                    if (lit) { strikes++; if (lastLit && a[4] != lastAttempt) touching++; }
                    lastLit = lit; lastAttempt = a[4];
                }
                if (touching < 0) Fail("neon speed 5 starts 12", "its state has no attempt number (A[4]) and no strike state (A[5..6]): not the Neon sign this check knows");
                else if (touching > 0 || strikes == 0) Fail("neon speed 5 starts 12", "at " + fps + " fps " + touching + " frames showed a strike right after the strike of another attempt (" + strikes + " lit frames in the start-ups)");
            }
        }
        // Slot machine's jackpot at its fastest pace and a jackpot every round: at least a flash a
        // round and at most five a second while it flashes (with one more a round for its ends), at 20 and at 60 frames a
        // second - it flashed 3.5 x speed times a second, 17.5 at speed 5, which 20 frames a second showed as 2.5
        {
            IEffect slots = EffectRegistry.Get("slots");
            var prm = new Dictionary<string, object>(); prm["speed"] = 5.0; prm["luck"] = 1.0;
            // a round of three reels: 1.4 + 0.55 x 3 + 0.6 + 1.8 s of the game's clock, the flash its last 2.35 (after the
            // last reel has settled) - at speed 5 a fifth of that in seconds
            double rounds = 20 * 5.0 / 5.45, most = rounds * (2.35 / 5.0 * 5 + 1);
            foreach (int fps in new[] { 20, 60 })
            {
                RenderContext ctx = Ctx(slots, bar, prm);
                var means = new List<double>();
                for (int f = 0; f <= 20 * fps; f++) { FrameAt(slots, ctx, f, fps); means.Add(Mean(ctx.Rgb)); }
                double lo = double.MaxValue, hi = double.MinValue;
                foreach (double m in means) { lo = Math.Min(lo, m); hi = Math.Max(hi, m); }
                int n = Flashes(means, lo, hi);
                if (n > most || n < Math.Floor(rounds))
                    Fail("slots speed 5 luck 1", "at " + fps + " fps its jackpot flashes " + n + " times in 20 s, over about " + Math.Floor(rounds).ToString("0", CultureInfo.InvariantCulture) + " rounds (at least one a round, at most " + Math.Floor(most).ToString("0", CultureInfo.InvariantCulture) + ": five a second while it flashes)");
            }
        }
        Console.WriteLine("  Flashes at the ends of their settings: " + cases.Length + " strobe and police settings, Neon sign at its fastest, Slot machine's jackpot at its fastest");
    }

    // ------------------------------------------------------------------ melts and games by time

    /// <summary>
    /// The effects whose pictures eased toward each new picture by min(1, dt × rate) a frame - the
    /// cell pictures (CellCfg.Show) of NewCellEffects and NewGameEffects - and Game of Life (EffectSupport.SlewLimit).
    /// </summary>
    static readonly string[] MeltedByTime =
    {
        "sand", "frost", "splatter", "cellRows", "binary", "sorting", "slots", "rubik", "circuit", "lightCycles", "fuse",
        "rainGlass", "storm", "pacman", "pong", "invaders", "pixelIcons", "dvd", "ecg", "life"
    };

    /// <summary>
    /// How far (levels) the pictures of MeltedByTime may differ between 20 and 60 frames a second: 1. Measured on
    /// five zones (the reference keyboard, bar and logo, a strip of 10, a 16 x 8 grid), with three seeds, the defaults and
    /// the fastest pace, at 20 and at 30 against 60 frames a second over 20 s: 1 at the worst, 0 but for a melt from a
    /// step's moment. Such a melt over one span and over three spans of a third comes to the same share up to the floating
    /// point's rounding (1e-13 of a level), and a value that close to half a level rounds up at the one rate and down at
    /// the other. Before that change the pictures were up to 255 levels apart.
    /// </summary>
    const int MeltTolerance = 1;

    /// <summary>
    /// Each of MeltedByTime at 20 and at 60 frames a second on the reference keyboard and bar,
    /// with its defaults and at its fastest pace (the extremes of its step clock, its ticks and its melt): the pictures
    /// agree within MeltTolerance at every moment the two rates share, every 0.05 s for 10 s.
    /// </summary>
    static void MeltByTime()
    {
        int before = _fail, runs = 0, worstAll = 0;
        foreach (string id in MeltedByTime)
        {
            IEffect fx = EffectRegistry.Get(id);
            if (fx == null) { Fail(id, "is on MeltedByTime, but there is no such effect"); continue; }
            // its fastest pace: the settings that set how often it steps or how fast it moves, at their fast ends
            var fast = new Dictionary<string, object>();
            foreach (ParamSpec s in fx.Params)
            {
                if (s.Key == "speed" || s.Key == "rate" || s.Key == "bpm" || s.Key == "rain") fast[s.Key] = s.Max;
                else if (s.Key == "step" || s.Key == "seconds" || s.Key == "strikes") fast[s.Key] = s.Min;
            }
            foreach (Dictionary<string, object> prm in new[] { null, fast })
                foreach (ZoneInfo z in new[] { ReferenceMachine.Keyboard, ReferenceMachine.Bar })
                {
                    RenderContext a = Ctx(fx, z, prm), b = Ctx(fx, z, prm);
                    int worst = 0; double when = 0;
                    for (int k = 0; k <= 200; k++)
                    {
                        FrameAt(fx, a, k, 20);
                        for (int j = k == 0 ? 0 : 3 * k - 2; j <= 3 * k; j++) FrameAt(fx, b, j, 60);
                        for (int i = 0; i < a.Rgb.Length; i++) { int d = Math.Abs(a.Rgb[i] - b.Rgb[i]); if (d > worst) { worst = d; when = k / 20.0; } }
                    }
                    runs++; worstAll = Math.Max(worstAll, worst);
                    if (worst > MeltTolerance)
                        Fail(id + " [" + z.Id + (prm == null ? ", defaults" : ", fastest") + "]", "its pictures at 20 and at 60 fps differ by " + worst + " levels at " + when.ToString("0.00", Invariant) + " s (at most " + MeltTolerance + "): it melts, steps or moves by frames");
                }
        }
        Console.WriteLine("Melts by time: " + (_fail == before ? "ok" : (_fail - before) + " failed") + " (" + MeltedByTime.Length + " effects, " + runs + " runs at 20 and 60 fps, worst " + worstAll + " level" + (worstAll == 1 ? "" : "s") + ")");
    }

    /// <summary>
    /// The games move a tick a frame at 60 frames a second and three at 20 as the app's frames
    /// come - each frame starts 0 to 1 ms after its planned moment (the render loop's lateness), the layer's clock from its
    /// first frame: Muncher's way (6.5 cells a second at speed 1) grows by a tick's share in every frame that is not the
    /// board's flash, over 10 s. A frame took the ticks up to the one before its moment: one a hair before a tick took
    /// none and the next frame two, and the games stood still and jumped in 2 of 5 frames at 60 frames a second.
    /// </summary>
    static void TicksAtLateness()
    {
        int before = _fail;
        IEffect fx = EffectRegistry.Get("pacman");
        foreach (int fps in new[] { 60, 20 })
        {
            RenderContext ctx = Ctx(fx, ReferenceMachine.Keyboard);
            var late = new Random(3);
            double tick = 6.5 / 60, lastT = 0, lastPos = double.NaN, lastFlash = 0;
            int uneven = 0, frames = 0, perFrame = 60 / fps;
            for (int k = 0; k <= 10 * fps; k++)
            {
                double t = k == 0 ? 0 : k / (double)fps + late.NextDouble() * 1e-3 - 0.5e-3;   // (the first frame's lateness is the clock's 0)
                StepAt(fx, ctx, t, t - lastT);
                lastT = t;
                object c = ctx.State.Extra;
                double pos = (double)c.GetType().GetField("Pos").GetValue(c), flash = (double)c.GetType().GetField("Flash").GetValue(c);
                // the frames of the board's flash, and the one it ends in, stand still by design
                if (!double.IsNaN(lastPos) && !(flash > 0) && !(lastFlash > 0))
                {
                    frames++;
                    if (Math.Abs((pos - lastPos) / tick - perFrame) > 0.01) uneven++;
                }
                lastPos = pos; lastFlash = flash;
            }
            if (frames < 5 * fps || uneven > 0) Fail("pacman [" + fps + " fps, frames 0 to 1 ms late]", uneven + " of " + frames + " frames moved the chase by other than " + perFrame + " tick" + (perFrame == 1 ? "" : "s") + ": the games stand still and jump as the app's frames come");
        }
        Console.WriteLine("Ticks at the app's frames: " + (_fail == before ? "ok" : (_fail - before) + " failed") + " (Muncher at 60 and 20 fps, each frame 0 to 1 ms late)");
    }

    /// <summary>
    /// No effect eases by a frame's time step: no min(1, dt × rate) is left in the
    /// effects' code (the sources, their comments and strings left out) - a share of the way a frame is not the same over
    /// the same time at every frame rate; EffectSupport.EaseShare is the easing by time. It was in the cell pictures'
    /// melt (CellCfg.Show), Paddle ball's paddles and Flock's cruising speed. Nor a fade by a
    /// factor of 1 - rate × dt a frame (compounded, it leaves another share over the same time at another frame rate:
    /// Math.Exp(-rate × dt) is the fade by time): Bouncing ball's trail faded so.
    /// </summary>
    static void PerFrameEasing()
    {
        int before = _fail, files = 0;
        var perFrame = new System.Text.RegularExpressions.Regex(@"Math\.Min\(\s*1(\.0+)?\s*,\s*((dt|SceneKit\.Dt\(ctx\)|ctx\.Dt)\s*\*\s*[\w.]+|[\w.]+\s*\*\s*(dt|SceneKit\.Dt\(ctx\)|ctx\.Dt))\s*\)");
        var fadeFrame = new System.Text.RegularExpressions.Regex(@"(?<![\w.])1(\.0+)?\s*-\s*((dt|SceneKit\.Dt\(ctx\)|ctx\.Dt)\s*\*\s*[\w.]+|[\w.]+\s*\*\s*(dt|SceneKit\.Dt\(ctx\)|ctx\.Dt))(?![\w.(])");
        foreach (KeyValuePair<string, string> src in Facts().Sources)
        {
            files++;
            string code = Masked(src.Value);
            foreach (System.Text.RegularExpressions.Match m in perFrame.Matches(code))
                Fail("per-frame easing", src.Key + ": " + m.Value + " - a share of the way a frame, not the same over the same time at every frame rate (EffectSupport.EaseShare)");
            foreach (System.Text.RegularExpressions.Match m in fadeFrame.Matches(code))
                Fail("per-frame easing", src.Key + ": " + m.Value + " - a fade by a factor a frame, not the same over the same time at every frame rate (Math.Exp(-rate * dt))");
        }
        if (files < 80) Fail("per-frame easing", "read " + files + " files: the check no longer finds the effects' sources");
        Console.WriteLine("Easing by time: " + (_fail == before ? "ok" : (_fail - before) + " failed") + " (" + files + " sources read)");
    }

    /// <summary>
    /// What the games come to is the same at every frame rate - over 60 s at 20 and
    /// at 60 frames a second: Muncher's boards cleared and power pellets eaten (the reference keyboard at speed 5: 6 and 27
    /// at 20 frames a second, 17 and 71 at 60 before - it ate the cell it stood on in each frame, and passed over dots
    /// from more than a cell a frame); Invaders' waves, waves cleared and hits (an 8 x 8 grid at speed 1: 3 of 59 waves
    /// cleared at 20 frames a second, 47 of 55 at 60; an 8 x 4 grid at speed 5: no invader hit at 20 - its shot was tested
    /// on the row it was on in each frame). And Invaders' shot passes over no invader: at speed 5 it crosses more than a
    /// row in a tick (a frame at 60 frames a second), and every row it crossed must have been tested.
    /// </summary>
    static void GameOutcomes()
    {
        int before = _fail;
        {
            IEffect fx = EffectRegistry.Get("pacman");
            var prm = new Dictionary<string, object>(); prm["speed"] = 5.0;
            var seen = new string[2];
            for (int r = 0; r < 2; r++)
            {
                int fps = r == 0 ? 20 : 60, clears = 0, pellets = 0;
                RenderContext ctx = Ctx(fx, ReferenceMachine.Keyboard, prm);
                double lastFlash = 0, lastPower = 0;
                for (int f = 0; f <= 60 * fps; f++)
                {
                    FrameAt(fx, ctx, f, fps);
                    object c = ctx.State.Extra;
                    double flash = (double)c.GetType().GetField("Flash").GetValue(c), power = (double)c.GetType().GetField("Power").GetValue(c);
                    if (flash > 0 && !(lastFlash > 0)) clears++;
                    if (power > lastPower + 0.5) pellets++;
                    lastFlash = flash; lastPower = power;
                }
                seen[r] = clears + " boards cleared and " + pellets + " power pellets eaten";
                if (clears == 0 || pellets == 0) Fail("pacman [speed 5]", "at " + fps + " fps in 60 s: " + seen[r] + " - the check no longer sees the game");
            }
            if (seen[0] != seen[1]) Fail("pacman [speed 5]", "in 60 s at 20 fps " + seen[0] + ", at 60 fps " + seen[1] + ": the chase depends on the frame rate");
        }
        foreach (int[] cs in new[] { new[] { 8, 8, 1 }, new[] { 8, 4, 5 } })
        {
            IEffect fx = EffectRegistry.Get("invaders");
            ZoneInfo z = GridZone(cs[0], cs[1], 1);
            var prm = new Dictionary<string, object>(); prm["speed"] = (double)cs[2];
            string what = "invaders [grid " + cs[0] + " x " + cs[1] + ", speed " + cs[2] + "]";
            var seen = new string[2];
            for (int r = 0; r < 2; r++)
            {
                int fps = r == 0 ? 20 : 60, waves = 0, cleared = 0, hits = 0, passedOver = 0;
                RenderContext ctx = Ctx(fx, z, prm);
                double lastOver = 0, lastY = 0; bool lastShot = false;
                for (int f = 0; f <= 60 * fps; f++)
                {
                    FrameAt(fx, ctx, f, fps);
                    object c = ctx.State.Extra;
                    Type t = c.GetType();
                    double over = (double)t.GetField("Over").GetValue(c);
                    bool[] alive = (bool[])t.GetField("Alive").GetValue(c);
                    if (over > 0 && !(lastOver > 0))
                    {
                        int dead = 0; foreach (bool a in alive) if (!a) dead++;
                        waves++; hits += dead; if (dead == alive.Length) cleared++;
                    }
                    lastOver = over;
                    // at 60 fps a frame is one tick: the rows the shot crossed in it hold no invader it passed over
                    bool shot = (bool)t.GetField("Shot").GetValue(c);
                    double y = (double)t.GetField("ShotY").GetValue(c);
                    if (fps == 60 && shot && !(over > 0))
                    {
                        int sx = (int)(double)t.GetField("ShotX").GetValue(c), ox = (int)t.GetField("Ox").GetValue(c), oy = (int)t.GetField("Oy").GetValue(c), cols = (int)t.GetField("Cols").GetValue(c);
                        int from = lastShot && y < lastY ? (int)Math.Round(lastY) : z.Rows - 1, to = (int)Math.Round(y);   // (a shot just fired: from the cannon's row)
                        for (int sy = Math.Max(to, from - 1); sy >= to; sy--)
                            for (int i = 0; i < alive.Length; i++)
                                if (alive[i] && ox + (i % cols) * 2 == sx && oy + i / cols == sy) passedOver++;
                    }
                    lastShot = shot; lastY = y;
                }
                seen[r] = waves + " waves, " + cleared + " cleared, " + hits + " invaders hit";
                if (waves < 3 || hits == 0) Fail(what, "at " + fps + " fps in 60 s: " + seen[r] + " - the check no longer sees the game");
                if (passedOver > 0) Fail(what, "the shot passed over an invader " + passedOver + " times in 60 s: a row it crossed in a tick was not tested");
            }
            if (seen[0] != seen[1]) Fail(what, "in 60 s at 20 fps " + seen[0] + ", at 60 fps " + seen[1] + ": the game depends on the frame rate");
        }
        Console.WriteLine("Game outcomes: " + (_fail == before ? "ok" : (_fail - before) + " failed") + " (Muncher at speed 5, Invaders on two grids, at 20 and 60 fps)");
    }

    /// <summary>The picture's mean level (R, G and B of every LED).</summary>
    static double Mean(byte[] rgb)
    {
        double s = 0;
        for (int i = 0; i < rgb.Length; i++) s += rgb[i];
        return rgb.Length > 0 ? s / rgb.Length : 0;
    }

    /// <summary>How many times a series of mean levels rises past 60 % of the span lo..hi after falling below 30 % of it: a flash each.</summary>
    static int Flashes(List<double> means, double lo, double hi)
    {
        if (hi - lo < 2) return 0;
        double up = lo + 0.6 * (hi - lo), down = lo + 0.3 * (hi - lo);
        int n = 0; bool high = true;
        foreach (double v in means)
        {
            if (high && v < down) high = false;
            else if (!high && v > up) { high = true; n++; }
        }
        return n;
    }

    /// <summary>
    /// What a FAIL line of a frame's time adds: the time is the machine's, and one that is busy
    /// with something else - a game, a build, Windows Update - slows the best of three runs as well; the line says so, and
    /// to run the test again on a quiet machine before a cause is looked for in the effect.
    /// </summary>
    const string MaybeBusy = " (the best of three runs - the machine may have been busy: run the test again on a quiet machine before you look for a cause)";

    /// <summary>The 99th percentile of a frame's time (ms) over two seconds at the rate, after ten frames to settle.</summary>
    static double P99(IEffect fx, ZoneInfo z, int fps)
    {
        RenderContext ctx = Ctx(fx, z);
        var times = new List<double>();
        var sw = new System.Diagnostics.Stopwatch();
        for (int f = 0; f < 10 + fps * 2; f++)
        {
            sw.Restart();
            FrameAt(fx, ctx, f, fps);
            sw.Stop();
            if (f >= 10) times.Add(sw.Elapsed.TotalMilliseconds);
        }
        times.Sort();
        return times[(int)Math.Ceiling(times.Count * 0.99) - 1];
    }

    /// <summary>Frame f at the rate; for an effect that takes keys, a press every half second (on the frame at or after it, its age the frame's lateness).</summary>
    static void FrameAt(IEffect fx, RenderContext ctx, int f, int fps)
    {
        double t = f / (double)fps;
        InputFrame input = ctx.Input;
        if (input != null)
        {
            input.Count = 0;
            double mark = Math.Floor(t * 2) / 2;
            if (f == 0 || Math.Floor(t * 2) != Math.Floor((f - 1) / (double)fps * 2))
            {
                int li = ((int)Math.Floor(t * 2) * 37) % ctx.Leds.Length;
                input.Led[0] = li; input.Down[0] = true; input.Age[0] = t - mark; input.X[0] = ctx.Leds[li].X; input.Y[0] = ctx.Leds[li].Y; input.HalfW[0] = 0;
                input.Count = 1;
            }
            input.LastPressAge = t - mark;
        }
        StepAt(fx, ctx, t, f == 0 ? 0 : 1.0 / fps);
    }

    /// <summary>
    /// null when the effect moves by time, else what differs. The pictures of a 20 and a 60 fps run at the same moments
    /// (every 0.05 s for 10 s) agree within 3 levels, or the effect is on FrameStepped (differ collects the effects whose
    /// pictures differ); the change a second agrees within MostChangeRatio - of those two runs, or for an effect on
    /// FrameStepped, Flashing or EventDraws the means of three runs of 20 s with other random seeds; an effect on
    /// FrameStepped also keeps its mean level and its change over a quarter of a second within 25 % (the moments the two
    /// rates share); one on Flashing its flashes a second within 15 %; one on EventDraws its random numbers a second
    /// within 1 %.
    /// </summary>
    static string MotionVerdict(IEffect fx, ZoneInfo z, HashSet<string> differ)
    {
        RenderContext a = Ctx(fx, z), b = Ctx(fx, z);
        int n = 200, len = a.Rgb.Length;
        byte[] lastA = new byte[len], lastB = new byte[len];
        double changeA = 0, changeB = 0;
        int worst = 0;
        for (int k = 0; k <= n; k++)
        {
            FrameAt(fx, a, k, 20);
            if (k > 0) changeA += Change(a.Rgb, lastA);
            Buffer.BlockCopy(a.Rgb, 0, lastA, 0, len);
            for (int j = k == 0 ? 0 : 3 * k - 2; j <= 3 * k; j++)   // side by side: an effect that reads the clock reads the same second
            {
                FrameAt(fx, b, j, 60);
                if (j > 0) changeB += Change(b.Rgb, lastB);
                Buffer.BlockCopy(b.Rgb, 0, lastB, 0, len);
            }
            for (int i = 0; i < len; i++) worst = Math.Max(worst, Math.Abs(a.Rgb[i] - b.Rgb[i]));
        }
        bool stepped = FrameStepped.ContainsKey(fx.Id), flashing = Array.IndexOf(Flashing, fx.Id) >= 0;
        if (worst > 3)
        {
            differ.Add(fx.Id);
            if (!stepped) return "its pictures at the same moments differ by " + worst + " levels between 20 and 60 fps, and it is not on the list of effects that may (FrameStepped, each with its reason)";
        }
        changeA /= 10.0 * len; changeB /= 10.0 * len;
        bool events = Array.IndexOf(EventDraws, fx.Id) >= 0;
        double la = 0, lb = 0, qa = 0, qb = 0, fa = 0, fb = 0, da = 0, db = 0;
        if (stepped || flashing || events)
        {
            // the means of three runs of 20 s each (one run of 10 s varies from seed to seed by more than a third - a burst of Glitch more or less)
            changeA = 0; changeB = 0;
            for (int seed = 1; seed <= 3; seed++)
            {
                Stats sa = Statistics(fx, z, 20, seed), sb = Statistics(fx, z, 60, seed);
                la += sa.Level / 3; lb += sb.Level / 3; qa += sa.Quarter / 3; qb += sb.Quarter / 3; changeA += sa.Change / 3; changeB += sb.Change / 3;
                double lo = Math.Min(sa.Lo, sb.Lo), hi = Math.Max(sa.Hi, sb.Hi);
                fa += Flashes(sa.Means, lo, hi); fb += Flashes(sb.Means, lo, hi);
                da += sa.Draws; db += sb.Draws;
            }
        }
        var why = new List<string>();
        if (stepped && !Near(la, lb, 0.25)) why.Add("the mean level is " + la.ToString("0.0", Invariant) + " at 20 fps, " + lb.ToString("0.0", Invariant) + " at 60");
        if (stepped && !Near(qa, qb, 0.25)) why.Add("the change over a quarter of a second is " + qa.ToString("0.0", Invariant) + " at 20 fps, " + qb.ToString("0.0", Invariant) + " at 60");
        // pictures that agree, of an effect that changes faster than 20 frames a second can show:
        // one on FasterThanTwenty keeps its place above ListedChangeRatio, not MostChangeRatio
        bool faster = Math.Max(changeA, changeB) >= 1 && Math.Max(changeA, changeB) > ListedChangeRatio * Math.Min(changeA, changeB);
        if (faster && worst <= 3 && FasterThanTwenty.ContainsKey(fx.Id)) FasterSeen.Add(fx.Id);
        else if (Math.Max(changeA, changeB) >= 1 && Math.Max(changeA, changeB) > MostChangeRatio * Math.Min(changeA, changeB))
        {
            why.Add("the change a second is " + changeA.ToString("0.0", Invariant) + " at 20 fps, " + changeB.ToString("0.0", Invariant) + " at 60 (noise drawn every frame, or a flash or flicker that 20 frames a second cannot show)");
        }
        if (flashing && Math.Abs(fa - fb) > Math.Max(2, 0.15 * Math.Max(fa, fb))) why.Add("it flashes " + Inv(fa) + " times in 60 s at 20 fps, " + Inv(fb) + " at 60");
        if (events && Math.Abs(da - db) > 2 + 0.01 * Math.Max(da, db)) why.Add("it draws " + Inv(da) + " random numbers in 60 s at 20 fps, " + Inv(db) + " at 60: its events come less or more often (planned from the frame that found the last one due?)");
        return why.Count == 0 ? null : "moves by frames, not by time: " + string.Join("; ", why.ToArray()) + (worst > 3 ? " (pictures " + worst + " levels apart)" : "");
    }

    /// <summary>true when two values agree within a share of the larger (or both are below 2).</summary>
    static bool Near(double a, double b, double share) { return Math.Max(a, b) < 2 || Math.Abs(a - b) <= share * Math.Max(a, b); }

    /// <summary>The sum of every channel's change between two pictures.</summary>
    static double Change(byte[] now, byte[] then)
    {
        double s = 0;
        for (int i = 0; i < now.Length; i++) s += Math.Abs(now[i] - then[i]);
        return s;
    }

    /// <summary>What a run shows (Statistics): per channel, the mean level, the mean change over a quarter of a second and the change a second; the mean level of every frame, its lowest and its highest; the random numbers drawn.</summary>
    sealed class Stats
    {
        public double Level, Quarter, Change, Lo = double.MaxValue, Hi = double.MinValue;
        public long Draws;
        public readonly List<double> Means = new List<double>();
    }

    /// <summary>A Random that counts the numbers drawn from it (EventDraws).</summary>
    sealed class CountingRandom : Random
    {
        public long Draws;
        public CountingRandom(int seed) : base(seed) { }
        public override int Next() { Draws++; return base.Next(); }
        public override int Next(int max) { Draws++; return base.Next(max); }
        public override int Next(int min, int max) { Draws++; return base.Next(min, max); }
        public override double NextDouble() { Draws++; return base.NextDouble(); }
        public override void NextBytes(byte[] buffer) { Draws++; base.NextBytes(buffer); }
    }

    /// <summary>
    /// A run of 20 s at a rate with a seed: the mean level and the mean change over a quarter of a second, both looked at
    /// every 0.05 s (the moments the two rates share); the change a second over every frame; every frame's mean level.
    /// </summary>
    static Stats Statistics(IEffect fx, ZoneInfo z, int fps, int seed)
    {
        RenderContext ctx = Ctx(fx, z);
        var rnd = new CountingRandom(seed);
        ctx.State.Rnd = rnd;
        int step = fps / 20, n = 400, len = ctx.Rgb.Length;
        var ring = new byte[6][];
        byte[] last = new byte[len];
        var s = new Stats();
        for (int f = 0; f <= n * step; f++)
        {
            FrameAt(fx, ctx, f, fps);
            double m = Mean(ctx.Rgb);
            s.Means.Add(m); s.Lo = Math.Min(s.Lo, m); s.Hi = Math.Max(s.Hi, m);
            if (f > 0) s.Change += Change(ctx.Rgb, last);
            Buffer.BlockCopy(ctx.Rgb, 0, last, 0, len);
            if (f % step != 0) continue;
            int k = f / step;
            byte[] now = ring[k % 6] ?? (ring[k % 6] = new byte[len]);
            Buffer.BlockCopy(ctx.Rgb, 0, now, 0, len);
            if (k < 5) continue;
            byte[] then = ring[(k - 5) % 6];
            for (int i = 0; i < len; i++) { s.Level += now[i]; s.Quarter += Math.Abs(now[i] - then[i]); }
        }
        s.Level /= (n - 4.0) * len; s.Quarter /= (n - 4.0) * len; s.Change /= 20.0 * len;
        s.Draws = rnd.Draws;
        return s;
    }

    /// <summary>
    /// The compositor at a rate for five seconds: a Rainbow wave, a Timer on half of the LEDs, a Gradient scroll added on
    /// top, and a trigger whose Static layer enters with a wave at 1 s and leaves with a fade at 3 s. The 99th percentile
    /// of a frame's time (ms); frames = the pictures at 0.05, 0.15 ... 4.95 s.
    /// </summary>
    static double CompositorRun(ZoneInfo zone, int fps, out byte[][] frames, out long allocated)
    {
        var d = new DeviceDesign(); d.Mode = RenderMode.Software;
        var wave = new Layer(); wave.Id = "wave"; wave.EffectId = "rainbowWave"; d.Layers.Add(wave);
        var timer = new Layer(); timer.Id = "timer"; timer.EffectId = "timer"; timer.Params["work"] = 1.0; timer.Mask = new List<int>();
        for (int i = 0; i < zone.Leds.Length; i += 2) timer.Mask.Add(zone.Leds[i].Id);
        d.Layers.Add(timer);
        var over = new Layer(); over.Id = "over"; over.EffectId = "gradientScroll"; over.Blend = BlendMode.Add; over.Opacity = 0.4; d.Layers.Add(over);
        Layer trig = Layer.NewTrigger(new TriggerCondition(TriggerKinds.Locked, "", 0)); trig.Id = "trig";
        var inside = new Layer(); inside.Id = "inside"; inside.EffectId = "static"; inside.Params["color"] = "#ffffff";
        inside.Enter = new LayerTransition(TransitionKinds.Wave, 1.0, ""); inside.Exit = new LayerTransition(TransitionKinds.Fade, 1.0, "");
        trig.Children.Add(inside); d.Layers.Add(trig);
        var comp = new Compositor(zone.WithLeds(zone.CopyLeds()), EffectRegistry.Get);
        comp.SetDesign(d, true, false);
        var times = new List<double>();
        var shots = new List<byte[]>();
        var sw = new System.Diagnostics.Stopwatch();
        allocated = 0;
        for (int f = 0; f <= fps * 5; f++)
        {
            double t = f / (double)fps;
            bool pushed = f == fps * 1 || f == fps * 3;   // the trigger comes / goes: a new design is handed over (it may allocate; the frames may not)
            if (f == fps * 1) { comp.ActiveGroups = new[] { trig.Id }; comp.SetDesign(d, true, false); }
            if (f == fps * 3) { comp.ActiveGroups = new string[0]; comp.SetDesign(d, true, false); }
            long before = GC.GetAllocatedBytesForCurrentThread();
            sw.Restart();
            byte[] rgb = comp.Render(t);
            sw.Stop();
            if (f >= 10 && !pushed) allocated += GC.GetAllocatedBytesForCurrentThread() - before;
            if (f >= 10) times.Add(sw.Elapsed.TotalMilliseconds);
            // between the tenths (0.05, 0.15 ...): a transition that ends on a tenth may end a frame later at one rate - its
            // clock adds up the frames' seconds, and twenty times 0.05 falls a hair short of 1
            if (f % (fps / 10) == fps / 20) shots.Add((byte[])rgb.Clone());
        }
        frames = shots.ToArray();
        times.Sort();
        return times[(int)Math.Ceiling(times.Count * 0.99) - 1];
    }

    /// <summary>A matrix of cols x rows LEDs whose package gives its size at `scale` times its cells.</summary>
    static ZoneInfo GridZone(int cols, int rows, double scale)
    {
        var ids = new List<string>();
        for (int i = 0; i < cols * rows; i++) ids.Add(i.ToString());
        string json = "{ \"id\": \"grid\", \"type\": \"device\", \"name\": \"Grid\", \"version\": \"1.0.0\", \"requires\": { \"driver\": \"simulator\" }, \"zones\": [ "
            + "{ \"id\": \"m\", \"type\": \"matrix\", \"size\": [" + (cols * scale).ToString(Invariant) + ", " + (rows * scale).ToString(Invariant) + "], \"rows\": " + rows + ", \"columns\": " + cols
            + ", \"leds\": [" + string.Join(", ", ids.ToArray()) + "] } ] }";
        string err;
        ZoneInfo z = DevicePackages.Zone(Package.FromJson(json, PackageSource.Embedded, "test", null), "m", ProgramLimits.Model, out err);
        if (z == null) throw new InvalidOperationException(err);
        return z;
    }

    static RenderContext Ctx(IEffect fx, ZoneInfo zone) { return Ctx(fx, zone, null); }

    /// <summary>A fresh context for an effect on a zone, its defaults with these settings, a fixed seed; key presses for one that takes them.</summary>
    static RenderContext Ctx(IEffect fx, ZoneInfo zone, Dictionary<string, object> prm)
    {
        RenderContext ctx = NewCtx(zone, zone.Leds, new EffectParams(EffectParams.WithDefaults(prm, fx.Params)), 7);
        if (fx is IInputEffect) { ctx.Input = new InputFrame(); ctx.Input.Held = new bool[zone.Leds.Length]; ctx.Input.PressesPerMinute = 150; }
        return ctx;
    }

    /// <summary>
    /// A fresh context on a zone - these LEDs, the settings p, a state drawing its random numbers
    /// from this seed - without key presses: Ctx and the checks that build their own context share it. Twelve checks wrote
    /// it out, with stray differences: three set no ParamsVersion (EffectConfig compares it with its own stamp only, so
    /// any fixed value does), one gave no random numbers.
    /// </summary>
    static RenderContext NewCtx(ZoneInfo zone, LedPoint[] leds, EffectParams p, int seed)
    {
        var ctx = new RenderContext();
        ctx.Leds = leds; ctx.Rgb = new byte[leds.Length * 3]; ctx.Zone = zone; ctx.Params = p;
        ctx.State = new EffectState(); ctx.State.Rnd = new Random(seed); ctx.State.ParamsVersion = 1;
        return ctx;
    }

    /// <summary>Frame f at 30 fps; an effect that takes keys gets a press every tenth frame, one LED further each time.</summary>
    static void Step(IEffect fx, RenderContext ctx, int f) { Step(fx, ctx, f, 30); }

    /// <summary>The same at another frame rate (a press every tenth frame still).</summary>
    static void Step(IEffect fx, RenderContext ctx, int f, double fps)
    {
        InputFrame input = ctx.Input;
        if (input != null)
        {
            input.Count = 0;
            if (fx.Id == "shortcuts") input.Held[Math.Max(0, Array.IndexOf(EffectSupport.KeyUsages(ctx), 0xE0))] = f > 5;   // the guide shows what Ctrl does while it is held
            if (f % 10 == 5)
            {
                int li = (f * 7) % ctx.Leds.Length;
                input.Led[0] = li; input.Down[0] = true; input.Age[0] = 0; input.X[0] = ctx.Leds[li].X; input.Y[0] = ctx.Leds[li].Y; input.HalfW[0] = 0;
                input.Count = 1; input.LastPressAge = 0;
            }
            else input.LastPressAge += 1 / fps;
        }
        StepAt(fx, ctx, f / fps, f == 0 ? 0 : 1 / fps);
    }

    static void StepAt(IEffect fx, RenderContext ctx, double t, double dt)
    {
        ctx.T = t; ctx.Dt = dt; ctx.Show = 1;
        Array.Clear(ctx.Rgb, 0, ctx.Rgb.Length);
        fx.Render(ctx);
    }

    /// <summary>true when every LED shows this color.</summary>
    static bool AllAt(byte[] rgb, int r, int g, int b)
    {
        for (int i = 0; i < rgb.Length; i += 3) if (rgb[i] != r || rgb[i + 1] != g || rgb[i + 2] != b) return false;
        return true;
    }

    /// <summary>
    /// The effect names that were other makers' trademarks stay changed: each id's effect has
    /// the new name, and no effect's name or description and no text of a language pack (languages\*.json, key or
    /// translation) says an old one. The ids stayed, so that saved profiles find their effects. The
    /// list stood in TRADEMARKS.md and was read from there: no reader of that page needs it, so it stands here.
    /// </summary>
    static void TrademarkNames()
    {
        int before = _fail;
        string root = SelfTestShared.Repo.Root;   // the repository the self-test reads (RMFML_REPO, set by tools\effect-selftest.ps1)
        // id, the old name, the new one ("Pomodoro": a registered trademark of Francesco Cirillo)
        string[][] renames = { new[] { "pacman", "Pac-Man", "Muncher" }, new[] { "pong", "Pong", "Paddle ball" }, new[] { "rubik", "Rubik shift", "Cube shift" }, new[] { "timer", "Pomodoro timer", "Focus timer" } };
        var packs = new List<string>();
        foreach (string f in System.IO.Directory.GetFiles(System.IO.Path.Combine(root, "languages"), "*.json"))
            packs.Add(System.IO.File.ReadAllText(f, System.Text.Encoding.UTF8));
        var said = new List<string>();
        foreach (string[] r in renames)
        {
            string id = r[0], old = r[1], now = r[2];
            said.Add(id + ": " + old + " -> " + now);
            IEffect fx = EffectRegistry.Get(id);
            if (fx == null || fx.Name != now) Fail("trademark names", "the effect '" + id + "' is " + (fx == null ? "not registered" : "named \"" + fx.Name + "\"") + ", not \"" + now + "\"");
            // case aside in no culture: in the Turkish one IgnoreCase alone does not take "I" for the capital of "i"
            var word = new System.Text.RegularExpressions.Regex("(?<![A-Za-z])" + System.Text.RegularExpressions.Regex.Escape(old) + "(?![A-Za-z])", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
            foreach (IEffect e in EffectRegistry.All)
                if (word.IsMatch(e.Name) || word.IsMatch(e.Description ?? "")) Fail("trademark names", "the effect '" + e.Id + "' says \"" + old + "\" again");
            foreach (string pack in packs)
                if (word.IsMatch(pack)) Fail("trademark names", "a language pack says \"" + old + "\" again");
        }
        Console.WriteLine("Trademark names: " + (_fail == before ? "ok" : (_fail - before) + " failed") + " (" + string.Join("; ", said.ToArray()) + ")");
    }

    /// <summary>
    /// The guides and TRADEMARKS.md name an effect as the app does: where a guide writes an effect's
    /// name of two words or more with a capital ("Colour cycle"), it is the name the effect list shows ("Color cycle"),
    /// letter for letter - "colour" and "color" count as one word here, so the old spelling is found. Written small it is
    /// a phrase of the text ("a color cycle plays"), left alone. Names of one word are words of the text too often
    /// ("Wave", "Static") to be told apart.
    /// </summary>
    static void GuideEffectNames()
    {
        int before = _fail, names = 0;
        string root = SelfTestShared.Repo.Root;
        var files = new List<string>(System.IO.Directory.GetFiles(System.IO.Path.Combine(root, @"docs\guides"), "*.md"));
        files.Add(System.IO.Path.Combine(root, "TRADEMARKS.md"));
        foreach (IEffect fx in EffectRegistry.All)
        {
            if (fx.Name.IndexOf(' ') < 0) continue;
            names++;
            // case aside in no culture (CultureInvariant), as in TrademarkNames
            string pattern = "(?<![A-Za-z])" + System.Text.RegularExpressions.Regex.Replace(System.Text.RegularExpressions.Regex.Escape(fx.Name), "(?i)colou?r", "colou?r", System.Text.RegularExpressions.RegexOptions.CultureInvariant) + "(?![A-Za-z])";
            foreach (string file in files)
                foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(System.IO.File.ReadAllText(file), pattern, System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant))
                    if (char.IsUpper(m.Value[0]) && m.Value != fx.Name) Fail("guide names", System.IO.Path.GetFileName(file) + " writes \"" + m.Value + "\" for the effect \"" + fx.Name + "\"");
        }
        Console.WriteLine("Effect names in the guides: " + (_fail == before ? "ok" : (_fail - before) + " failed") + " (" + names + " names of two words or more, " + files.Count + " files)");
    }

    // ------------------------------------------------------------------ crowds on a strip, the cradle on every zone

    /// <summary>
    /// The scenes on a strip and on the other zone shapes:
    /// - a strip sees Embers', Fountain's and Orbits' scene from the side, and a crowd of their sparks, drops or planets
    ///   does not add up to white: no LED of the reference bar, of a strip of 120 or (Embers) of the reference logo shows
    ///   every channel at 200 or more in 20 s - their colors have none such (Fountain run with red, green and blue drops),
    ///   so only adding could make one. Measured: 54 % of the bar's LEDs near white with Embers, 55 % with Orbits,
    ///   42 % with Fountain. And they still show their things there: a channel at 60 or more in 5 % of the LEDs' frames;
    /// - and a strip sees Embers' sparks, Fountain's drops and Bubbles' bubbles come up out
    ///   of the scene's bottom edge (Fountain's drops go back into it) over a stretch of their way: no LED of the reference
    ///   bar or of a strip of 120 jumps by more than 100 levels from a frame to the next in a minute at 60 frames a second,
    ///   but where a bubble pops;
    /// - Fireworks', Hyperspace's, Snowfall's, Lava lamp's, Spotlights' and Bokeh's sizes along
    ///   a strip are the reference keyboard's - its key units across its width -, on a keyboard and a single light as they
    ///   were; and Mirror ball's, Laser fan's and Plasma globe's;
    /// - Newton's cradle swings its end balls within the zone and shows them: on strips of 8, 20, 52 (the reference bar)
    ///   and 120 LEDs, square, small and wide matrices (8 x 8, 16 x 5, 30 x 1, 78 x 1, 52 x 2, 78 x 3, 26 x 4, 5 x 5,
    ///   6 x 6, 12 x 12) and the reference keyboard, with 3, 5, 7 and 9 balls and the swings 0.05, 0.22 and 0.4, its
    ///   pictures with the right ball out (the outer half of its swing, 0.25 to 0.75 s) and with the left one out as far
    ///   (a second later) differ by 64 levels somewhere - on a strip and a square grid the end balls swung off the zone
    ///   (nine balls stood from -0.19 to 1.19 of the width), on the wide matrices the balls hung between the rows and
    ///   nothing showed, and on the small grids and the strip of 8 the swing shrank under a
    ///   LED's spacing; and on the strips of 52 and 120 LEDs and the keyboard every ball stays on the zone (Cfg.Px within
    ///   a ball's radius of 0 .. 1).
    /// </summary>
    static void SceneShapeTests()
    {
        int before = _fail;
        ZoneInfo strip120 = StripZone(120);
        var rgb = new Dictionary<string, object>(); rgb["colors"] = new[] { "#ff0000", "#00ff00", "#0000ff" };
        object[][] crowds = { new object[] { "embers", null }, new object[] { "orbits", null }, new object[] { "fountain", rgb } };
        foreach (object[] cs in crowds)
            foreach (ZoneInfo z in (string)cs[0] == "embers" ? new[] { ReferenceMachine.Bar, strip120, ReferenceMachine.Logo } : new[] { ReferenceMachine.Bar, strip120 })
            {
                IEffect fx = EffectRegistry.Get((string)cs[0]);
                RenderContext ctx = Ctx(fx, z, (Dictionary<string, object>)cs[1]);
                int white = 0, lit = 0, all = 0;
                for (int f = 0; f <= 600; f++)
                {
                    StepAt(fx, ctx, f / 30.0, f == 0 ? 0 : 1 / 30.0);
                    for (int i = 0; i < ctx.Rgb.Length; i += 3)
                    {
                        all++;
                        if (Math.Min(ctx.Rgb[i], Math.Min(ctx.Rgb[i + 1], ctx.Rgb[i + 2])) >= 200) white++;
                        if (Math.Max(ctx.Rgb[i], Math.Max(ctx.Rgb[i + 1], ctx.Rgb[i + 2])) >= 60) lit++;
                    }
                }
                string tag = fx.Id + " [" + z.Id + " " + z.Leds.Length + "]";
                if (white > 0) Fail(tag, white + " of " + all + " LED frames are near white in 20 s: the sparks, drops or planets a LED sees are added up");
                if (lit < 0.05 * all) Fail(tag, "only " + lit + " of " + all + " LED frames show anything in 20 s (a channel at 60 or more)");
            }

        // seen from the side, a strip sees Embers' sparks, Fountain's drops and Bubbles' bubbles
        // come up out of the scene's bottom edge - and Fountain's drops go back into it - over a stretch of their way, as a
        // keyboard's bottom row sees them come and go: with the defaults, over a minute at 60 frames a second, no channel of
        // a LED of the reference bar or of a strip of 120 moves by more than 100 levels from one frame to the next - but in a
        // frame where a bubble pops (its ring flies apart from its full light, as on a keyboard: Cfg.Pop goes up from 0). The
        // counted on the bar: 342 such jumps with Embers (a spark born at its full heat), 542 with Fountain (a drop that
        // fell past the edge went out at once, a new one shot up at once) and 86 with Bubbles (a bubble born below the edge
        // was there at once)
        foreach (string id in new[] { "embers", "fountain", "bubbles" })
            foreach (ZoneInfo z in new[] { ReferenceMachine.Bar, strip120 })
            {
                IEffect fx = EffectRegistry.Get(id);
                RenderContext ctx = Ctx(fx, z);
                var prev = new byte[ctx.Rgb.Length];
                int jumps = 0, worst = 0, pops = 0;
                for (int f = 0; f <= 60 * 60; f++)
                {
                    object cfg = ctx.State.Extra;
                    double[] popWas = id == "bubbles" && cfg != null ? (double[])((double[])cfg.GetType().GetField("Pop").GetValue(cfg)).Clone() : null;
                    StepAt(fx, ctx, f / 60.0, f == 0 ? 0 : 1 / 60.0);
                    bool popped = false;
                    if (popWas != null)
                    {
                        double[] pop = (double[])ctx.State.Extra.GetType().GetField("Pop").GetValue(ctx.State.Extra);
                        for (int k = 0; k < pop.Length && k < popWas.Length; k++) if (popWas[k] <= 0 && pop[k] > 0) popped = true;
                    }
                    if (popped) pops++;
                    else if (f > 0)
                        for (int i = 0; i < ctx.Rgb.Length; i++) { int d = Math.Abs(ctx.Rgb[i] - prev[i]); if (d > 100) jumps++; if (d > worst) worst = d; }
                    Array.Copy(ctx.Rgb, prev, prev.Length);
                }
                if (jumps > 0) Fail(fx.Id + " [" + z.Id + " " + z.Leds.Length + "]", jumps + " channels of a LED move by more than 100 levels from one frame to the next in a minute (the most " + worst + (id == "bubbles" ? "; " + pops + " frames of a pop left out" : "") + "): a thing comes into a strip's sight, or out of it, at once");
            }

        // Fireworks, Hyperspace, Snowfall, Lava lamp, Spotlights and Bokeh draw a strip as a row
        // of the reference keyboard, as an earlier change measured the scene effects' reach along a strip in its key units: the
        // reference bar with that keyboard's aspect (SceneKit.AspectOf: their things as long along it as across the keyboard)
        // and its key unit (SceneKit.KeyHeight: a spark ring 1.1 of them thick, a streak 1.05 wide); a strip of 8, whose LED
        // gap is longer than such a key, with a gap a key; the reference keyboard and the logo as they were (their own aspect
        // and KeyPitch). With a strip's aspect of 1 and its key of a quarter of its height their things were shares of the
        // strip's LENGTH: Snowfall's flakes lit some 17 of the bar's 52 LEDs, Lava lamp's blobs the bar 70 % of the time.
        // And Mirror ball, Laser fan and Plasma globe, their spots, beams,
        // core and arcs: a spot of Mirror ball lit six LEDs either way of the bar's 52, two thirds of a key on the keyboard
        {
            ZoneInfo kbz = ReferenceMachine.Keyboard, logo = ReferenceMachine.Logo;
            ZoneInfo[] onZones = { ReferenceMachine.Bar, StripZone(8), kbz, logo };
            string[] onNames = { "the reference bar", "a strip of 8", "the reference keyboard", "the reference logo" };
            double[] aspect = { kbz.Width / kbz.Height, 7 / kbz.Height, kbz.Aspect, 1 };
            double[] key = { 1 / kbz.Height, 1 / kbz.Height, EffectSupport.KeyPitch(kbz), EffectSupport.KeyPitch(logo) };   // a key unit in heights
            foreach (string id in new[] { "fireworks", "warp", "snow", "lava", "spotlights", "bokeh", "mirrorBall", "laserFan", "plasmaGlobe" })
                for (int k = 0; k < onZones.Length; k++)
                {
                    double got = CfgNumber(id, onZones[k], "Aspect");
                    if (Math.Abs(got - aspect[k]) > 1e-6 * aspect[k])
                        Fail(id + " [aspect]", "is " + got.ToString("0.0000", Invariant) + " on " + onNames[k] + " (want " + aspect[k].ToString("0.0000", Invariant) + (k < 2 ? ": the reference keyboard's, a strip as a row of it" : ": as it was") + ")");
                }
            foreach (object[] sz in new[] { new object[] { "fireworks", "Ring", 1.1 }, new object[] { "warp", "Width", 1.05 } })
                for (int k = 0; k < onZones.Length; k++)
                {
                    double got = CfgNumber((string)sz[0], onZones[k], (string)sz[1]), want = (double)sz[2] * key[k];
                    if (Math.Abs(got - want) > 1e-6 * want)
                        Fail(sz[0] + " [" + sz[1] + "]", "is " + got.ToString("0.0000", Invariant) + " on " + onNames[k] + " (want " + want.ToString("0.0000", Invariant) + (k < 2 ? ": the reference keyboard's key along the strip" : ": as it was") + ")");
                }
        }

        // Newton's cradle on every shape
        var shapes = new List<ZoneInfo> { StripZone(8), StripZone(20), ReferenceMachine.Bar, strip120, ReferenceMachine.Keyboard };
        foreach (int[] cr in new[] { new[] { 8, 8 }, new[] { 16, 5 }, new[] { 30, 1 }, new[] { 78, 1 }, new[] { 52, 2 }, new[] { 78, 3 }, new[] { 26, 4 }, new[] { 5, 5 }, new[] { 6, 6 }, new[] { 12, 12 } })
            shapes.Add(GridZone(cr[0], cr[1], 1));
        IEffect cradle = EffectRegistry.Get("cradle");
        foreach (ZoneInfo z in shapes)
            foreach (int balls in new[] { 3, 5, 7, 9 })
                foreach (double swing in new[] { 0.05, 0.22, 0.4 })
                {
                    var prm = new Dictionary<string, object>(); prm["balls"] = (double)balls; prm["swing"] = swing;
                    string tag = "cradle [" + z.Id + " " + z.Leds.Length + (z.Type == ZoneType.Matrix ? " as " + z.Columns + " x " + z.Rows : "") + ", " + balls + " balls, swing " + Inv(swing) + "]";
                    // the pictures over the outer half of the swing, a moment and the moment a
                    // swing later (the other ball out as far): the top of the swing alone can fall between the rows of a
                    // keyboard, whose balls stay as they were tuned (0.45 of a key unit) - nine balls swung 0.4 out lit 42
                    // levels there and 233 on their way up
                    int most = 0;
                    for (int k = 0; k <= 15; k++)
                    {
                        RenderContext right = Ctx(cradle, z, prm), left = Ctx(cradle, z, prm);
                        StepAt(cradle, right, 0.25 + k / 30.0, 0);
                        StepAt(cradle, left, 1.25 + k / 30.0, 0);
                        most = Math.Max(most, FrameDiff(right.Rgb, left.Rgb));
                    }
                    if (most < 64) Fail(tag, "the pictures with the right and with the left ball out differ by " + most + " levels at the most (at least 64): the swinging balls are not seen");
                    // every ball on the zone at the top of the swing - but on a strip too short and a matrix too small for the
                    // row (its balls at least three quarters of a LED's spacing, its swing a LED's spacing), where they may
                    // stand past the ends
                    if (!(z.Type == ZoneType.Keyboard || (z.Type == ZoneType.Strip && z.Leds.Length >= 50))) continue;
                    for (int side = 0; side < 2; side++)
                    {
                        RenderContext ctx = Ctx(cradle, z, prm);
                        StepAt(cradle, ctx, side == 0 ? 0.5 : 1.5, 0);
                        object c = ctx.State.Extra;
                        double[] px = (double[])c.GetType().GetField("Px").GetValue(c);
                        double size = (double)c.GetType().GetField("Size").GetValue(c), ax = (double)c.GetType().GetField("Ax").GetValue(c);
                        double across = (bool)c.GetType().GetField("Side").GetValue(c) ? size : size / ax;   // a ball's radius in the width
                        foreach (double x in px)
                            if (x - across < -1e-9 || x + across > 1 + 1e-9) { Fail(tag, "a ball stands at " + Inv(x) + " of the width with a radius of " + Inv(across) + ": past the zone's end"); break; }
                    }
                }
        Console.WriteLine("Scenes on the zone shapes: " + (_fail == before ? "ok" : (_fail - before) + " failed"));
    }

    /// <summary>
    /// A package may place a strip's LEDs (the devices guide: "a ring of LEDs: place them on a
    /// circle, in the order they run"), and the effects that draw along a strip lay their picture along it in the order
    /// its LEDs run (SceneKit.SceneLeds). Every effect offered on a strip - not the nine scene
    /// effects of that check alone: Marquee chase, Comet, Scanner, Color wipe, Snake, Cascade, Car welcome lights, Welcome sweep,
    /// Equalizer, Juggle, Collision, Sweep, Gradient scroll, Rainbow wave, Police, Lightning, TV glow, Stack, the gauges' fills, Music spectrum
    /// and Fan speed's turning still read the LEDs' x alone. With the machine's readings held (the battery charging at
    /// 64 %, the load, the levels), over ten seconds at 30 pictures a second and with its defaults, an effect whose
    /// picture on a straight strip of 20 LEDs has more than one color in some frame
    /// - has more than one color in some frame on an upright strip of 20 LEDs (one that reads x alone: the same for all of
    ///   them, one color in every frame), and
    /// - on a ring of 12 LEDs, LED k and LED 12 - k (k = 1 .. 5) are not all alike in nine of ten of the frames whose LEDs
    ///   1 .. 11 are not one color, of 30 at least (a picture of x alone is mirrored on the ring's two halves; a frame of
    ///   one color says nothing of it) - but for MirroredInThePlane, pictures of the plane that are
    ///   themselves the same to either side of the zone's middle line, each with why; Cell rows plays Rule 30, as its
    ///   default Rule 90 is itself the same to either side of its first cell;
    /// - where the picture is a pattern across the whole straight strip in every frame (a
    ///   channel spans PatternSpread levels or more over its LEDs: not things that come and go - nor things over the
    ///   effect's background, where the upright strip shows the background alone in a frame), it spreads at least a third
    ///   as much across the upright strip, on average (Spread) - Ocean's crests and Glitch's gradient read the LEDs' x, and a
    ///   term of their height alone shaded an upright strip: nearly one color, which the check above let pass; Glitch is run
    ///   without its scan line, whose roll down an upright strip spreads it by itself.
    /// An in-device program (HardwareEffectBase: Wave, Custom program, Disco ...) is left out of both: the device plays it on the places
    /// of its LEDs, and its preview shows what the device plays (the devices guide says so); so is a picture of the screen
    /// or the sound of the moment (LiveReadings: Screen mirror shows the screen at the LEDs' places). A strip along one line across
    /// keeps its own LEDs (the reference bar: SceneLeds hands back the very array) - so does
    /// one whose places are a hair off the line, listed from its right end; and a strip laid out along its LEDs that leads
    /// across from right to left as it is listed runs from left to right (its first LED at x 1).
    /// </summary>
    static void PlacedStripTests()
    {
        int before = _fail;
        var upright = new List<string>(); for (int i = 0; i < 20; i++) upright.Add("{ \"led\": " + i + ", \"x\": 0.5, \"y\": " + (i + 0.5).ToString(Invariant) + " }");
        var straight = new List<string>(); for (int i = 0; i < 20; i++) straight.Add((200 + i).ToString(Invariant));
        var ring = new List<string>();
        for (int i = 0; i < 12; i++) { double a = i * 2 * Math.PI / 12; ring.Add("{ \"led\": " + (100 + i) + ", \"x\": " + (5 + 4.5 * Math.Cos(a)).ToString(Invariant) + ", \"y\": " + (5 + 4.5 * Math.Sin(a)).ToString(Invariant) + " }"); }
        Package pk = Package.FromJson("{ \"id\": \"placed\", \"type\": \"device\", \"name\": \"Placed\", \"version\": \"1.0.0\", \"requires\": { \"driver\": \"simulator\" }, \"zones\": [ "
            + "{ \"id\": \"upright\", \"type\": \"strip\", \"size\": [1, 20], \"leds\": [" + string.Join(", ", upright.ToArray()) + "] }, "
            + "{ \"id\": \"straight\", \"type\": \"strip\", \"size\": [20, 1], \"leds\": [" + string.Join(", ", straight.ToArray()) + "] }, "
            + "{ \"id\": \"ring\", \"type\": \"strip\", \"size\": [10, 10], \"leds\": [" + string.Join(", ", ring.ToArray()) + "] } ] }", PackageSource.Embedded, "test", null);
        string err;
        ZoneInfo up = DevicePackages.Zone(pk, "upright", ProgramLimits.Model, out err);
        ZoneInfo line = up != null ? DevicePackages.Zone(pk, "straight", ProgramLimits.Model, out err) : null;
        ZoneInfo round = line != null ? DevicePackages.Zone(pk, "ring", ProgramLimits.Model, out err) : null;
        if (up == null || line == null || round == null) { Fail("placed strips", "the zones could not be made: " + err); return; }
        int checkedCount = 0, spreadChecked = 0;
        var mirrorSeen = new HashSet<string>();
        // the machine's readings held, as the motion checks hold them (FrameRateTests): a gauge shows a level
        HoldReadings(true);
        try
        {
            foreach (IEffect fx in EffectRegistry.For(ZoneType.Strip))
            {
                if (fx is HardwareEffectBase) continue;   // an in-device program: the device's places (see above)
                if (LiveReadings.ContainsKey(fx.Id)) continue;   // the screen's or the sound's picture of the moment (see above)
                // Cell rows with Rule 30: its default Rule 90 grows from a cell in the middle of
                // the row and is the same to either side of it - on the ring of twelve, LED k and LED 12 - k for good, as
                // the picture itself is; Rule 30 is not the same mirrored
                Dictionary<string, object> prm = null;
                if (fx.Id == "cellRows") { prm = new Dictionary<string, object>(); prm["rule"] = "30"; }
                // Glitch without its scan line: the line rolls down the zone - up an upright
                // strip, whose whole spread it then is, where it darkens a straight one all at once - and hid that the
                // gradient stood still there (66 levels across the upright strip with it, 12 without)
                if (fx.Id == "glitch") { prm = new Dictionary<string, object>(); prm["scan"] = false; }
                RenderContext s = Ctx(fx, line, prm), a = Ctx(fx, up, prm), b = Ctx(fx, round, prm);
                int lineVaried = 0, varied = 0, mirrored = 0, judged = 0, patterned = 0, bgOnly = 0;
                double lineSpread = 0, uprightSpread = 0;
                int[] bg = null;   // an effect's own background color (things over it: see the spread check below)
                foreach (ParamSpec ps in fx.Params) if (ps.Key == "bg" && ps.Type == ParamType.Color) bg = a.Params.Color("bg", "#000000");
                for (int f = 0; f <= 300; f++)
                {
                    StepAt(fx, s, f / 30.0, f == 0 ? 0 : 1 / 30.0);
                    StepAt(fx, a, f / 30.0, f == 0 ? 0 : 1 / 30.0);
                    StepAt(fx, b, f / 30.0, f == 0 ? 0 : 1 / 30.0);
                    int spreadNow = Spread(s.Rgb);
                    lineSpread += spreadNow; uprightSpread += Spread(a.Rgb);
                    if (spreadNow >= PatternSpread) patterned++;
                    if (bg != null && AllAt(a.Rgb, bg[0], bg[1], bg[2])) bgOnly++;
                    for (int i = 3; i < s.Rgb.Length; i++) if (s.Rgb[i] != s.Rgb[i % 3]) { lineVaried++; break; }
                    for (int i = 3; i < a.Rgb.Length; i++) if (a.Rgb[i] != a.Rgb[i % 3]) { varied++; break; }
                    // a frame whose LEDs 1 .. 11 are one color says nothing of a mirror and is not judged (the Focus timer's
                    // first LED alone lit, a flash of the whole ring)
                    bool same = true, one = true;
                    for (int k = 2; k <= 11 && one; k++) for (int ch = 0; ch < 3; ch++) if (b.Rgb[k * 3 + ch] != b.Rgb[3 + ch]) one = false;
                    if (one) continue;
                    judged++;
                    for (int k = 1; k <= 5 && same; k++) for (int ch = 0; ch < 3; ch++) if (b.Rgb[k * 3 + ch] != b.Rgb[(12 - k) * 3 + ch]) same = false;
                    if (same) mirrored++;
                }
                if (lineVaried == 0) continue;   // one color at a time on a straight strip as well: its picture on any strip
                checkedCount++;
                if (varied == 0) Fail(fx.Id + " [upright strip]", "every LED shows the same color in every frame of ten seconds: it reads the LEDs' x alone, not their place along the strip");
                // a pattern across the whole straight strip in every frame spreads at least a
                // third as much across the upright one, on average - an effect that reads the LEDs' x and lets a term of their
                // height shade them is nearly one color there, which the check of one color alone let pass (Ocean: 32 levels
                // across the upright strip for 179 across the straight one, Glitch 12 for 55 - the spread of the
                // brightest channel). Things that come and go are left out - not on the straight strip in every frame, or
                // over their background with the upright strip at its background alone in a frame (Lava lamp's blobs,
                // Spotlights): a picture of the plane, of which an upright strip shows what passes its middle column
                if (patterned == 301 && bgOnly == 0)
                {
                    spreadChecked++;
                    if (uprightSpread < lineSpread / 3)
                        Fail(fx.Id + " [upright strip]", "its picture spreads " + (uprightSpread / 301).ToString("0.0", Invariant) + " levels across an upright strip on average, " + (lineSpread / 301).ToString("0.0", Invariant)
                             + " across a straight one (a third of that at least): it reads the LEDs' x, and only a term of their height varies an upright strip");
                }
                if (judged >= 30 && mirrored >= 0.9 * judged)
                {
                    if (MirroredInThePlane.ContainsKey(fx.Id)) mirrorSeen.Add(fx.Id);
                    else Fail(fx.Id + " [ring of 12]", "LED k and LED 12 - k show the same in " + mirrored + " of " + judged + " frames that are not one color: the picture is mirrored on the ring's two halves");
                }
            }
        }
        finally { HoldReadings(true); }   // (the run's hold again: Main holds the readings for the whole run)
        // Eyes in the dark and Candy stripes read the LEDs' places in the plane: an upright strip showed one eye of a
        // pair and the stripes' slant without the stripes, and the checks above let both pass (something moved). Along
        // an upright strip runs the very picture of a straight one
        foreach (string id in new[] { "eyes", "candyStripes" })
        {
            IEffect fx = EffectRegistry.Get(id);
            RenderContext s = Ctx(fx, line), a = Ctx(fx, up);
            int differ = 0;
            for (int f = 0; f <= 300; f++)
            {
                StepAt(fx, s, f / 30.0, f == 0 ? 0 : 1 / 30.0);
                StepAt(fx, a, f / 30.0, f == 0 ? 0 : 1 / 30.0);
                for (int i = 0; i < s.Rgb.Length; i++) if (Math.Abs(s.Rgb[i] - a.Rgb[i]) > 3) { differ++; break; }
            }
            if (differ > 0) Fail(id + " [upright strip]", differ + " of 301 frames are not a straight strip's picture: it reads the LEDs' places in the plane, not along the strip");
        }
        // the list is the truth: each of its effects is there, and mirrored on the ring
        foreach (KeyValuePair<string, string> kv in MirroredInThePlane)
            if (!mirrorSeen.Contains(kv.Key)) Fail(kv.Key, "is on MirroredInThePlane, but its picture on the ring of 12 is not mirrored (or it is no effect of a strip any more): take it off");
        // the check reads the effects: most of a strip's effects show more than one color at once
        if (checkedCount < 60) Fail("placed strips", "only " + checkedCount + " effects showed more than one color on a straight strip: the check no longer reads the strip's effects");
        if (spreadChecked < 20) Fail("placed strips", "only " + spreadChecked + " effects showed a pattern across a straight strip in every frame: the spread check no longer reads the strip's patterns");
        var bar = new RenderContext(); bar.Zone = ReferenceMachine.Bar; bar.Leds = bar.Zone.Leds;
        if (!ReferenceEquals(SceneKit.SceneLeds(bar), bar.Leds)) Fail("placed strips", "the reference bar, along one line across, is laid out anew (SceneKit.SceneLeds must hand back its own LEDs)");
        // a bar of ten LEDs listed from its right end (as it is wired), placed at the heights 0.5
        // and 0.501 (a rounding of a measurement), is along one line across: its own LEDs, their x from left to right - it
        // was laid out along its list, and every effect that draws along it ran from right to left; and a strip of ten that
        // slants down from its right end by two LED gaps, listed from there, is laid out along it from its last LED: its first
        // LED (the right end) at x 1, its last at 0
        {
            var hair = new List<string>(); var slant = new List<string>();
            for (int i = 0; i < 10; i++)
            {
                string x = (9.5 - i).ToString(Invariant);
                hair.Add("{ \"led\": " + (300 + i) + ", \"x\": " + x + ", \"y\": " + (i % 2 == 0 ? "0.5" : "0.501") + " }");
                slant.Add("{ \"led\": " + (400 + i) + ", \"x\": " + x + ", \"y\": " + (0.5 + 2.0 * i / 9).ToString(Invariant) + " }");
            }
            Package lines = Package.FromJson("{ \"id\": \"lines\", \"type\": \"device\", \"name\": \"Lines\", \"version\": \"1.0.0\", \"requires\": { \"driver\": \"simulator\" }, \"zones\": [ "
                + "{ \"id\": \"hair\", \"type\": \"strip\", \"size\": [10, 1], \"leds\": [" + string.Join(", ", hair.ToArray()) + "] }, "
                + "{ \"id\": \"slant\", \"type\": \"strip\", \"size\": [10, 3], \"leds\": [" + string.Join(", ", slant.ToArray()) + "] } ] }", PackageSource.Embedded, "test", null);
            ZoneInfo hairZone = DevicePackages.Zone(lines, "hair", ProgramLimits.Model, out err);
            ZoneInfo slantZone = hairZone != null ? DevicePackages.Zone(lines, "slant", ProgramLimits.Model, out err) : null;
            if (hairZone == null || slantZone == null) Fail("placed strips", "the bar and the slanted strip could not be made: " + err);
            else
            {
                var hc = new RenderContext(); hc.Zone = hairZone; hc.Leds = hairZone.Leds;
                if (!ReferenceEquals(SceneKit.SceneLeds(hc), hairZone.Leds))
                    Fail("placed strips", "a bar placed at the heights 0.5 and 0.501 is laid out along its list (SceneKit.SceneLeds): a hair off one line across is along it, its own LEDs from left to right");
                var sc = new RenderContext(); sc.Zone = slantZone; sc.Leds = slantZone.Leds;
                LedPoint[] slanted = SceneKit.SceneLeds(sc);
                if (Math.Abs(slanted[0].X - 1) > 1e-6 || Math.Abs(slanted[9].X) > 1e-6)
                    Fail("placed strips", "a strip that slants down from its right end, listed from there, runs from x " + slanted[0].X.ToString("0.00", Invariant) + " at its first LED (the right end) to " + slanted[9].X.ToString("0.00", Invariant) + " at its last: not from left to right");
            }
        }
        Console.WriteLine("Placed strips: " + (_fail == before ? "ok" : (_fail - before) + " failed") + " (" + checkedCount + " effects on an upright strip and a ring, "
                          + spreadChecked + " patterns' spread; mirrored in the plane on purpose: " + string.Join(", ", new List<string>(MirroredInThePlane.Keys).ToArray()) + ")");
    }

    /// <summary>The spread of a picture that runs across a whole strip (PlacedStripTests): a channel spans this many levels over its LEDs in every frame.</summary>
    const int PatternSpread = 24;

    /// <summary>How far apart a picture's LEDs lie: the widest span of one channel over them (0 = one color).</summary>
    static int Spread(byte[] rgb)
    {
        int most = 0;
        for (int ch = 0; ch < 3; ch++)
        {
            int lo = 255, hi = 0;
            for (int i = ch; i < rgb.Length; i += 3) { if (rgb[i] < lo) lo = rgb[i]; if (rgb[i] > hi) hi = rgb[i]; }
            if (hi - lo > most) most = hi - lo;
        }
        return most;
    }

    /// <summary>
    /// The effects of a strip that paint a picture of the plane - not a row along the strip - at
    /// the LEDs' places, and whose picture is the same to either side of the zone's middle line across: on a ring of LEDs
    /// LED k and LED 12 - k sit at those mirrored places, so they show the same, as the picture does. Each with why.
    /// </summary>
    static readonly Dictionary<string, string> MirroredInThePlane = new Dictionary<string, string>
    {
        { "chevron", "its arrows point along the zone and spread up and down alike from the middle line" },
        { "kaleidoscope", "a kaleidoscope: its picture is mirrored by design" }
    };

    /// <summary>
    /// The scene effects' canvas has a row per key row of a keyboard, and each LED shows its own key
    /// row's cells: on a keyboard of six rows only 5.45 key units high (a function row 0.45 high, five main rows of 1 - the
    /// package rules let the height and the count of rows differ) the canvas has six rows, and the LEDs of row r show the
    /// canvas's row r. The canvas took the height rounded (five rows), and the function row and the number row showed the
    /// same row of it.
    /// </summary>
    static void CanvasRowTests()
    {
        int before = _fail;
        double[] centres = { 0.225, 0.95, 1.95, 2.95, 3.95, 4.95 };   // the rows' middles, in key units from the top
        var leds = new List<LedPoint>();
        for (int r = 0; r < 6; r++)
            for (int col = 0; col < 17; col++)
            {
                var p = new LedPoint();
                p.Id = r * 17 + col; p.X = (float)((col + 0.5) / 17); p.PY = (float)(centres[r] / 5.45); p.Y = p.PY; p.Row = r;
                leds.Add(p);
            }
        var kb = new ZoneInfo("keyboard", ZoneType.Keyboard, leds.ToArray(), 17, 5.45, 6, null);
        var ctx = new RenderContext(); ctx.Zone = kb; ctx.Leds = kb.Leds; ctx.Rgb = new byte[kb.Leds.Length * 3];
        Canvas c = SceneKit.CanvasFor(ctx, null);
        if (c.H != 6) Fail("canvas rows", "a keyboard of six rows, 5.45 key units high, has a canvas of " + c.H + " rows");
        else
        {
            for (int y = 0; y < c.H; y++) for (int x = 0; x < c.W; x++) c.Set(x, y, new[] { 40 * y + 10, 0, 0 }, 1);
            SceneKit.Present(c, ctx, false);
            for (int i = 0; i < kb.Leds.Length; i++)
                if (ctx.Rgb[i * 3] != 40 * kb.Leds[i].Row + 10) { Fail("canvas rows", "a LED of key row " + kb.Leds[i].Row + " shows the canvas's row " + ((ctx.Rgb[i * 3] - 10) / 40)); break; }
        }
        Console.WriteLine("Canvas rows: " + (_fail == before ? "ok" : (_fail - before) + " failed"));
    }

    /// <summary>
    /// A stored value of a list setting that is not one of its choices - a hand-edited or a damaged
    /// profile's - plays as the setting's default, the choice the panel shows for it (ParamPanel reads it through
    /// EffectParams.Enum): every effect, every list setting set to "45", two seconds on the reference keyboard and bar side
    /// by side with its defaults, the same pictures (the machine's readings and the time held still, as FrameRateTests
    /// holds them). Cell rows parsed its rule as it stood: "45" played rule 45 under a panel that showed "Rule 90".
    /// </summary>
    static void EnumFallbackTests()
    {
        int before = _fail, runs = 0;
        HoldReadings(true);
        try
        {
            foreach (IEffect fx in EffectRegistry.All)
            {
                if (LiveReadings.ContainsKey(fx.Id)) continue;
                foreach (ParamSpec spec in fx.Params)
                {
                    if (spec.Type != ParamType.Enum || spec.Options == null || Array.IndexOf(spec.Options, "45") >= 0) continue;
                    foreach (ZoneInfo z in new[] { ReferenceMachine.Keyboard, ReferenceMachine.Bar })
                    {
                        if (!new List<IEffect>(EffectRegistry.For(z.Type)).Contains(fx)) continue;
                        var odd = new Dictionary<string, object>(); odd[spec.Key] = "45";
                        RenderContext a = Ctx(fx, z), b = Ctx(fx, z, odd);
                        int worst = 0;
                        for (int f = 0; f <= 60; f++)
                        {
                            Step(fx, a, f); Step(fx, b, f);   // side by side: an effect that reads the clock reads the same second
                            worst = Math.Max(worst, FrameDiff(a.Rgb, b.Rgb));
                        }
                        runs++;
                        if (worst > 0) Fail(fx.Id + " [" + z.Id + "]", "\"" + spec.Key + "\" set to \"45\", not one of its choices, plays otherwise than its default \"" + spec.Default + "\" (" + worst + " levels), which the panel shows for it");
                    }
                }
            }
        }
        finally { HoldReadings(true); }   // (the run's hold again: Main holds the readings for the whole run)
        // and the rule of Cell rows is the one played: rule 30 is not rule 90's picture
        var r30 = new Dictionary<string, object>(); r30["rule"] = "30";
        IEffect rows = EffectRegistry.Get("cellRows");
        RenderContext c30 = Ctx(rows, ReferenceMachine.Keyboard, r30), c90 = Ctx(rows, ReferenceMachine.Keyboard);
        int apart = 0;
        for (int f = 0; f <= 60; f++) { Step(rows, c30, f); Step(rows, c90, f); apart = Math.Max(apart, FrameDiff(c30.Rgb, c90.Rgb)); }
        if (apart == 0) Fail("cellRows", "rule 30 plays the same pictures as rule 90: the rule is not read");
        Console.WriteLine("Settings off their list: " + (_fail == before ? "ok" : (_fail - before) + " failed") + " (" + runs + " runs)");
    }

    /// <summary>
    /// Two field effects on a strip and a single light:
    /// - Waving flag's default flag (red, white, red; bands across) shows its red and its white on the reference bar and
    ///   on the logo within 30 s: their LEDs lie at the middle height, and the bands across put them all in the white
    ///   middle band (no red LED frame in 30 s on either);
    /// - Synthwave's pass on the reference logo with the horizon at 0.6 is the ground's 10 / 9 s, as Render puts a single
    ///   light on the ground: its LED's place counted it in the sky (16.7 s), and the frames a pass apart agree.
    /// </summary>
    static void FieldShapeTests()
    {
        int before = _fail;
        IEffect flag = EffectRegistry.Get("flag");
        foreach (ZoneInfo z in new[] { ReferenceMachine.Bar, ReferenceMachine.Logo })
        {
            RenderContext ctx = Ctx(flag, z);
            int red = 0, white = 0;
            for (int f = 0; f <= 900; f++)
            {
                StepAt(flag, ctx, f / 30.0, f == 0 ? 0 : 1 / 30.0);
                for (int i = 0; i < ctx.Rgb.Length; i += 3)
                {
                    int r = ctx.Rgb[i], g = ctx.Rgb[i + 1], b = ctx.Rgb[i + 2];
                    if (r >= 100 && g < 60 && b < 60) red++;
                    else if (Math.Min(r, Math.Min(g, b)) >= 120) white++;
                }
            }
            if (red == 0 || white == 0) Fail("flag [" + z.Id + "]", "the default flag (red, white, red) shows " + red + " red and " + white + " white LED frames in 30 s: its bands are not all seen");
        }
        IEffect synth = EffectRegistry.Get("synthwave");
        var low = new Dictionary<string, object>(); low["horizon"] = 0.6;
        double pass = ((ICycleLength)synth).CycleSeconds(new EffectParams(EffectParams.WithDefaults(low, synth.Params)), ReferenceMachine.Logo);
        if (Math.Abs(pass - 10.0 / 9.0) > 1e-9) Fail("synthwave [logo]", "with the horizon at 0.6 its pass is " + Inv(pass) + " s, not the ground's 10 / 9 s: Render puts a single light on the ground");
        else if (FrameDiff(FrameAt("synthwave", ReferenceMachine.Logo, low, 0.3), FrameAt("synthwave", ReferenceMachine.Logo, low, 0.3 + pass)) > 2)
            Fail("synthwave [logo]", "with the horizon at 0.6 a frame a pass (" + Inv(pass) + " s) later is another");
        Console.WriteLine("Field effects on a strip and a single light: " + (_fail == before ? "ok" : (_fail - before) + " failed"));
    }

    /// <summary>
    /// Muncher's way through the maze on a board of an odd number of rows (8 x 5): the step from
    /// the last cell (the right end of the bottom row) back to the first stands on the last cell - it glided back across
    /// the whole bottom row, right to left, in one step; and on a board of an even number (8 x 6) the step stands where
    /// it always stood (the last cell, at the left, is above the first). PacManEffect.Cell, read through reflection.
    /// And the small matrices: the Clock at 07:35:09 with the seconds on a 16 x 4 matrix shows
    /// each digit right in binary in its column (it lost the bit of 1 there - 06:24:08 - and the ones of the seconds on 8
    /// columns), on an 8 x 5 one too (its digits side by side), and on matrices too small for the binary clock (30 x 1,
    /// 78 x 1, 1 x 12, 2 x 2) it lights a LED at full color (the day's fill: it showed four dim LEDs of the scale, or
    /// nothing); Heart monitor's trace moves on a screen of one or two columns (1 x 12, 2 x 2, 2 x 6: its dark gap took
    /// every column, and it showed the background only). And the binary clock's hours as
    /// Windows writes the time - 15 at 15:42 under a Turkish format, 03 under an American one -, the rows' F3 under both.
    /// </summary>
    static void GameShapeTests()
    {
        int before = _fail;
        ClockEffect.TestNow = new DateTime(2026, 9, 25, 7, 35, 9);
        try
        {
            IEffect clock = EffectRegistry.Get("clock");
            var withSeconds = new Dictionary<string, object>(); withSeconds["seconds"] = true;
            int[] digits = { 0, 7, 3, 5, 0, 9 };
            foreach (int[] wh in new[] { new[] { 16, 4 }, new[] { 8, 5 } })
            {
                ZoneInfo z = GridZone(wh[0], wh[1], 1);
                RenderContext ctx = Ctx(clock, z, withSeconds);
                StepAt(clock, ctx, 0, 0);
                int[] read = BinaryClockDigits(ctx, wh[0], wh[1]);
                for (int d = 0; d < 6; d++)
                    if (read[d] != digits[d]) { Fail("clock [grid " + wh[0] + " x " + wh[1] + "]", "at 07:35:09 the binary digit " + (d + 1) + " of 6 reads " + read[d] + ", not " + digits[d]); break; }
            }
            foreach (int[] wh in new[] { new[] { 30, 1 }, new[] { 78, 1 }, new[] { 1, 12 }, new[] { 2, 2 } })
            {
                RenderContext ctx = Ctx(clock, GridZone(wh[0], wh[1], 1));
                StepAt(clock, ctx, 0, 0);
                int bright = 0;
                for (int i = 0; i < ctx.Rgb.Length; i++) bright = Math.Max(bright, ctx.Rgb[i]);
                if (bright < 100) Fail("clock [grid " + wh[0] + " x " + wh[1] + "]", "at 07:35:09 its brightest LED is at " + bright + ": no time is shown (the day's fill on a matrix too small for the binary clock)");
            }
            // the rows show the minutes' two digits, each in its color - 07:35: F7, 3 and 5; a digit
            // that is both, as at 12:33, changes between the colors with the seconds; and the large digits write the time
            // across a keyboard and a grid, where they fit - on a smaller keyboard the rows stand in
            {
                ZoneInfo kb = ReferenceMachine.Keyboard;
                Func<DateTime, string, string> lit = delegate(DateTime at, string mode)
                {
                    ClockEffect.TestNow = at;
                    var prm = new Dictionary<string, object>(); prm["mode"] = mode; prm["dim"] = 0.0; prm["hourColor"] = "#00ff00"; prm["minuteColor"] = "#ff0000"; prm["onesColor"] = "#0000ff";
                    RenderContext ctx = Ctx(clock, kb, prm);
                    StepAt(clock, ctx, 0, 0);
                    var s = new List<string>();
                    for (int i = 0; i < kb.Leds.Length; i++)
                        if (ctx.Rgb[i * 3] + ctx.Rgb[i * 3 + 1] + ctx.Rgb[i * 3 + 2] > 0) s.Add(kb.Leds[i].Id.ToString("X2") + (ctx.Rgb[i * 3] > 0 ? "r" : ctx.Rgb[i * 3 + 1] > 0 ? "g" : "b"));
                    s.Sort(StringComparer.Ordinal);
                    return string.Join(" ", s.ToArray());
                };
                string seven = lit(new DateTime(2026, 9, 25, 7, 35, 9), "rows"), even = lit(new DateTime(2026, 9, 25, 12, 33, 4), "rows"), odd = lit(new DateTime(2026, 9, 25, 12, 33, 5), "rows"), zero = lit(new DateTime(2026, 9, 25, 13, 5, 0), "rows");
                if (seven != "20r 22b 40g" || even != "20r 45g" || odd != "20b 45g" || zero != "22b 27r 3Ag") Fail("clock [keyboard]", "07:35 lights \"" + seven + "\", 12:33 \"" + even + "\" and \"" + odd + "\", 13:05 \"" + zero + "\": not the hour's F-key and the minutes' two digits in their colors");
                string large = lit(new DateTime(2026, 9, 25, 7, 35, 9, 700), "digits");
                if (large.Split('r').Length < 6 || large.Split('g').Length < 12 || large.Split('b').Length < 6) Fail("clock [keyboard]", "the large digits at 07:35 light \"" + large + "\"");
                // on a grid, read back digit by digit: 07:35, the colon dark in the second half of the second
                ClockEffect.TestNow = new DateTime(2026, 9, 25, 7, 35, 9, 700);
                var big = new Dictionary<string, object>(); big["mode"] = "digits";
                RenderContext g = Ctx(clock, GridZone(19, 7, 1), big);
                StepAt(clock, g, 0, 0);
                var text = new System.Text.StringBuilder();
                foreach (int left in new[] { 1, 5, 11, 15 })
                    for (char ch = '0'; ch <= '9'; ch++)
                    {
                        bool same = true;
                        for (int y = 0; y < 5; y++) for (int x = 0; x < 3; x++) if (Font3x5.Pixel(Font3x5.Glyph(ch), x, y) != (g.Rgb[((y + 1) * 19 + left + x) * 3] + g.Rgb[((y + 1) * 19 + left + x) * 3 + 2] > 0)) same = false;
                        if (same) text.Append(ch);
                    }
                if (text.ToString() != "0735") Fail("clock [grid 19 x 7]", "the large digits read \"" + text + "\", not 0735");
                RenderContext few = Ctx(clock, GridZone(12, 5, 1), big);
                StepAt(clock, few, 0, 0);
                int lights = 0;
                for (int i = 0; i < few.Rgb.Length; i++) if (few.Rgb[i] > 100) lights++;
                if (lights == 0) Fail("clock [grid 12 x 5]", "too narrow for the large digits it shows nothing, not the binary clock");
            }
            // a layer of old keeps its color of the minutes for the first digit
            {
                var old = new Dictionary<string, object>(); old["minuteColor"] = "#00c8ff";
                ((IUpgradesParams)clock).Upgrade(old);
                var now = new Dictionary<string, object>(); now["minuteColor"] = "#00c8ff"; now["onesColor"] = "#123456";
                ((IUpgradesParams)clock).Upgrade(now);
                if ((old["onesColor"] as string) != "#ff2d95" || (string)old["minuteColor"] != "#00c8ff" || (string)now["onesColor"] != "#123456") Fail("clock", "an old layer's second digit is " + (old.ContainsKey("onesColor") ? old["onesColor"] : "without a color"));
            }
            // the binary clock writes the hour as Windows writes the time: at 15:42:09 a Turkish
            // Windows' format ("HH:mm") reads 15, an American one ("h:mm tt") 03 - it read 03 under both, with no AM or PM to
            // tell it from three at night; and the rows on the reference keyboard light F3 under both (they have twelve F-keys)
            CultureInfo windows = System.Threading.Thread.CurrentThread.CurrentCulture;
            try
            {
                ClockEffect.TestNow = new DateTime(2026, 9, 25, 15, 42, 9);
                foreach (string culture in new[] { "tr-TR", "en-US" })
                {
                    System.Threading.Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo(culture);
                    int[] want = culture == "tr-TR" ? new[] { 1, 5, 4, 2, 0, 9 } : new[] { 0, 3, 4, 2, 0, 9 };
                    RenderContext grid = Ctx(clock, GridZone(16, 5, 1), withSeconds);   // a fresh layer: its settings read the format
                    StepAt(clock, grid, 0, 0);
                    int[] read = BinaryClockDigits(grid, 16, 5);
                    for (int d = 0; d < 6; d++)
                        if (read[d] != want[d]) { Fail("clock [grid 16 x 5, " + culture + "]", "at 15:42:09 the binary digit " + (d + 1) + " of 6 reads " + read[d] + ", not " + want[d] + " (" + CultureInfo.CurrentCulture.DateTimeFormat.ShortTimePattern + ")"); break; }
                    ZoneInfo kb = ReferenceMachine.Keyboard;
                    RenderContext rows = Ctx(clock, kb);
                    StepAt(clock, rows, 0, 0);
                    int f3 = kb.Layout.LedIndexFromScan(0x3D, false), f1 = kb.Layout.LedIndexFromScan(0x3B, false);   // F3, and F1 (13:00's)
                    if (f3 < 0 || f1 < 0 || rows.Rgb[f3 * 3] != 255 || rows.Rgb[f3 * 3 + 1] != 160 || rows.Rgb[f1 * 3] == 255)
                        Fail("clock [keyboard, " + culture + "]", "at 15:42 the rows do not light F3 alone in the hour color (F3 " + (f3 < 0 ? "?" : rows.Rgb[f3 * 3] + "," + rows.Rgb[f3 * 3 + 1] + "," + rows.Rgb[f3 * 3 + 2]) + "): the twelve F-keys show 1 to 12");
                }
            }
            finally { System.Threading.Thread.CurrentThread.CurrentCulture = windows; }
        }
        finally { HoldReadings(true); }   // (the Clock effect's held time of day again, not the machine's)
        IEffect ecg = EffectRegistry.Get("ecg");
        foreach (int[] wh in new[] { new[] { 1, 12 }, new[] { 2, 2 }, new[] { 2, 6 } })
        {
            RenderContext ctx = Ctx(ecg, GridZone(wh[0], wh[1], 1));
            int changes = 0; byte[] last = null;
            for (int f = 0; f <= 300; f++)
            {
                StepAt(ecg, ctx, f / 30.0, f == 0 ? 0 : 1 / 30.0);
                if (last != null && FrameDiff(last, ctx.Rgb) > 8) changes++;
                last = (byte[])ctx.Rgb.Clone();
            }
            if (changes == 0) Fail("ecg [grid " + wh[0] + " x " + wh[1] + "]", "its picture does not move in 10 s: the trace is not seen");
        }
        System.Reflection.MethodInfo cell = typeof(PacManEffect).GetMethod("Cell", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        if (cell == null) Fail("pacman", "PacManEffect.Cell is not there: the check no longer finds the muncher's way");
        else
            foreach (int[] wh in new[] { new[] { 8, 5 }, new[] { 8, 6 } })
            {
                int w = wh[0], h = wh[1], last = w * h - 1;
                double wantX = (h - 1) % 2 == 0 ? w - 1 : 0;   // where the last cell is: the bottom row runs back and forth
                for (int q = 0; q < 4; q++)
                {
                    object[] args = { last + q * 0.25, w, h, 0.0, 0.0 };
                    cell.Invoke(null, args);
                    double x = (double)args[3], y = (double)args[4];
                    if (x != wantX || y != h - 1) { Fail("pacman [" + w + " x " + h + "]", "at step " + Inv(last + q * 0.25) + " of the way it is at " + Inv(x) + ", " + Inv(y) + " - the step back to the first cell moves across the board (it stands on the last cell, " + Inv(wantX) + ", " + (h - 1) + ")"); break; }
                }
            }
        Console.WriteLine("Games and the clock on the board shapes: " + (_fail == before ? "ok" : (_fail - before) + " failed"));
    }

    /// <summary>
    /// The six digits the binary clock shows on a grid of cols x rows (GameShapeTests): a column a digit - with gaps between
    /// the hours, the minutes and the seconds where nine columns fit (1-2, 4-5, 7-8), else side by side from the left -, the
    /// bits 3 to 0 down its rows below the scale's row where there are five rows; a bit lit at 128 or more.
    /// </summary>
    static int[] BinaryClockDigits(RenderContext ctx, int cols, int rows)
    {
        ZoneInfo z = ctx.Zone;
        bool gapped = cols >= 9, scale = rows >= 5;
        var digits = new int[6];
        for (int d = 0; d < 6; d++)
        {
            int col = gapped ? d + 1 + d / 2 : d;
            for (int i = 0; i < z.Leds.Length; i++)
            {
                if ((int)Math.Floor(z.Leds[i].X * cols) != col) continue;
                int bit = (scale ? 4 : 3) - z.Leds[i].Row;
                if (bit < 0 || bit > 3) continue;
                if (Math.Max(ctx.Rgb[i * 3], Math.Max(ctx.Rgb[i * 3 + 1], ctx.Rgb[i * 3 + 2])) >= 128) digits[d] |= 1 << bit;
            }
        }
        return digits;
    }

    /// <summary>
    /// Night highway on the reference bar and logo shows both directions within 20 s: white-ish
    /// headlights (every channel 150 or more) and red tail lights (red 100 or more, green and blue under 60). Their LEDs lie
    /// at the middle height, the first lane driving away: 9334 red LED frames and not one white one in 20 s on the bar.
    /// </summary>
    static void HighwayShapeTests()
    {
        int before = _fail;
        IEffect highway = EffectRegistry.Get("highway");
        foreach (ZoneInfo z in new[] { ReferenceMachine.Bar, ReferenceMachine.Logo })
        {
            RenderContext ctx = Ctx(highway, z);
            int white = 0, red = 0;
            for (int f = 0; f <= 600; f++)
            {
                StepAt(highway, ctx, f / 30.0, f == 0 ? 0 : 1 / 30.0);
                for (int i = 0; i < ctx.Rgb.Length; i += 3)
                {
                    int r = ctx.Rgb[i], g = ctx.Rgb[i + 1], b = ctx.Rgb[i + 2];
                    if (Math.Min(r, Math.Min(g, b)) >= 150) white++;
                    else if (r >= 100 && g < 60 && b < 60) red++;
                }
            }
            if (white == 0 || red == 0) Fail("highway [" + z.Id + "]", white + " white and " + red + " red LED frames in 20 s: one direction of the traffic is not seen");
        }
        Console.WriteLine("Night highway on a strip and a single light: " + (_fail == before ? "ok" : (_fail - before) + " failed"));
    }

    /// <summary>
    /// A number setting whose label counts something a second or a minute shows its unit beside the
    /// number: "per second" or "/ second" with "/s", "Hz" or "fps", "per minute" with "bpm" or "/min" - every effect.
    /// Paint splatter's "Blobs per second" and Heart monitor's "Beats per minute" showed a bare number, where Glitch's,
    /// Lightning's and Mosaic's counts showed "/s" and Heartbeat's beats "bpm".
    /// </summary>
    static void RateUnitTests()
    {
        int before = _fail, rates = 0;
        foreach (IEffect fx in EffectRegistry.All)
            foreach (ParamSpec p in fx.Params)
            {
                if (p.Type != ParamType.Number || p.Label == null) continue;
                string label = p.Label.ToLowerInvariant(), unit = p.Unit ?? "";
                bool second = label.Contains("per second") || label.Contains("/ second"), minute = label.Contains("per minute") || label.Contains("/ minute");
                if (!second && !minute) continue;
                rates++;
                if (second && unit != "/s" && unit != "Hz" && unit != "fps") Fail(fx.Id, "\"" + p.Label + "\" shows its number with the unit \"" + unit + "\" (a count a second: /s, Hz or fps)");
                if (minute && unit != "bpm" && unit != "/min") Fail(fx.Id, "\"" + p.Label + "\" shows its number with the unit \"" + unit + "\" (a count a minute: bpm or /min)");
            }
        if (rates < 6) Fail("rate units", "found " + rates + " settings that count a second or a minute: the check no longer finds them");
        Console.WriteLine("Units of the counts a second: " + (_fail == before ? "ok" : (_fail - before) + " failed") + " (" + rates + " settings)");
    }

    /// <summary>
    /// Nothing allocated in the frames at an effect's own events, which FrameRateTests' twelve
    /// seconds without a key pressed do not reach: every effect that takes keys (IInputEffect) on the reference keyboard,
    /// a key pressed every 0.3 s, for twelve seconds after two; Circuit board at its fastest (a new board every 9 s) on the
    /// reference keyboard and bar for twenty seconds after two. Key lightning made a new bolt and its two arrays at every
    /// press (200 bytes), Key drops a new drop at every press and splash (up to 216 bytes), Circuit board a new list of new
    /// arrays at every board (2.3 to 4.6 KB). The garbage collector's background collections off, as FrameRateTests has them.
    /// </summary>
    static void EventAllocationTests()
    {
        int before = _fail;
        System.Runtime.GCLatencyMode latency = System.Runtime.GCSettings.LatencyMode;
        System.Runtime.GCSettings.LatencyMode = System.Runtime.GCLatencyMode.Batch;
        GC.Collect();
        try
        {
            foreach (IEffect fx in EffectRegistry.All)
            {
                if (!(fx is IInputEffect)) continue;
                long bytes = EventBytes(fx, Ctx(fx, ReferenceMachine.Keyboard), 840);
                if (bytes > 0) Fail(fx.Id + " [keyboard]", "allocates " + bytes + " bytes in twelve seconds of key presses, a press every 0.3 s - a new object or array at a press");
            }
            IEffect circuit = EffectRegistry.Get("circuit");
            var fast = new Dictionary<string, object>(); fast["speed"] = 5.0;
            foreach (ZoneInfo z in new[] { ReferenceMachine.Keyboard, ReferenceMachine.Bar })
            {
                long bytes = EventBytes(circuit, Ctx(circuit, z, fast), 1320);
                if (bytes > 0) Fail("circuit [" + z.Id + ", speed 5]", "allocates " + bytes + " bytes in twenty seconds, two new boards - a new array at a board");
            }
        }
        finally { System.Runtime.GCSettings.LatencyMode = latency; }
        Console.WriteLine("Allocations at the effects' events: " + (_fail == before ? "ok" : (_fail - before) + " failed"));
    }

    /// <summary>The bytes an effect allocates in its frames 120 .. end - 1 at 60 a second (two seconds to settle); a key pressed every 0.3 s for one that takes keys.</summary>
    static long EventBytes(IEffect fx, RenderContext ctx, int end)
    {
        long bytes = 0;
        InputFrame input = ctx.Input;
        for (int f = 0; f < end; f++)
        {
            if (input != null)
            {
                input.Count = 0;
                if (f % 18 == 0)
                {
                    int li = (f * 7) % ctx.Leds.Length;
                    input.Led[0] = li; input.Down[0] = true; input.Age[0] = 0; input.X[0] = ctx.Leds[li].X; input.Y[0] = ctx.Leds[li].Y; input.HalfW[0] = 0;
                    input.Count = 1; input.LastPressAge = 0;
                }
                else input.LastPressAge += 1 / 60.0;
            }
            long counted = GC.GetAllocatedBytesForCurrentThread();
            StepAt(fx, ctx, f / 60.0, f == 0 ? 0 : 1 / 60.0);
            if (f >= 120) bytes += GC.GetAllocatedBytesForCurrentThread() - counted;
        }
        return bytes;
    }

    // ------------------------------------------------------------------ letters

    /// <summary>
    /// The letters of the two text effects:
    /// - Font3x5.Normalize gives a letter with a mark its base letter - the Turkish ones (ç ğ ı İ ö ş ü, and â î û, which
    ///   it turned into spaces) and the others (é, ñ) - and the first half of a surrogate pair (an emoji's) a space, without
    ///   throwing;
    /// - Morse code sends a text with Turkish letters as it sends their base letters: it sent them as word gaps ("ÇÖĞÜ" was
    ///   the single dot of an empty tape, "GÜNAYDIN" lost its U).
    /// </summary>
    static void LetterTests()
    {
        int before = _fail;
        string marked = "çÇğĞıİöÖşŞüÜâÂîÎûÛéñ", bases = "CCGGIIOOSSUUAAIIUUEN";
        for (int i = 0; i < marked.Length; i++)
        {
            char got = Font3x5.Normalize(marked[i]);
            if (got != bases[i]) Fail("letters", "Font3x5.Normalize('" + marked[i] + "') is '" + got + "', not '" + bases[i] + "'");
        }
        try { char half = Font3x5.Normalize((char)0xD83D); if (half != ' ') Fail("letters", "the first half of a surrogate pair comes out as '" + half + "', not a space"); }
        catch (Exception ex) { Fail("letters", "Font3x5.Normalize throws on the first half of a surrogate pair: " + ex.GetType().Name); }
        if (Font3x5.Normalize('≠') != ' ') Fail("letters", "\"≠\" comes out as '" + Font3x5.Normalize('≠') + "': only a letter with a mark takes its base character");

        // Morse code: the Turkish letters as their base letters, every quarter of a second for ten seconds on the bar
        foreach (string[] pair in new[] { new[] { "ÇÖĞÜ", "COGU" }, new[] { "GÜNAYDIN", "GUNAYDIN" }, new[] { "İŞ ış", "IS IS" }, new[] { "hâlâ kâr", "HALA KAR" } })
        {
            var turkish = new Dictionary<string, object>(); turkish["text"] = pair[0];
            var plain = new Dictionary<string, object>(); plain["text"] = pair[1];
            for (int k = 0; k <= 40; k++)
                if (FrameDiff(FrameAt("morse", ReferenceMachine.Bar, turkish, k * 0.25), FrameAt("morse", ReferenceMachine.Bar, plain, k * 0.25)) > 0)
                {
                    Fail("morse", "\"" + pair[0] + "\" is not sent as \"" + pair[1] + "\" (another picture at " + Inv(k * 0.25) + " s)");
                    break;
                }
        }

        Console.WriteLine("Letters of the text effects: " + (_fail == before ? "ok" : (_fail - before) + " failed"));
    }

    // ------------------------------------------------------------------ layer times of days

    /// <summary>
    /// The layer times LongTimeTests renders from (seconds): a layer that runs for days without a
    /// change - the loop's clock runs from the app's start - hands its effect such times. 262 144 s (2^18, three days) is
    /// where CellCfg.MeltThrough's walk first stood still (on 262 144.083 s, a twelfth of a second in), then 2^20 and 2^22 s
    /// and 4.3e6 s (50 days).
    /// </summary>
    static readonly double[] LongTimes = { 262144.0, 1048576.0, 4194304.0, 4.3e6 };

    /// <summary>The frames LongTimeTests renders from each time: four seconds at 60 frames a second.</summary>
    const int LongFrames = 240;

    /// <summary>
    /// Every effect offered on a zone of the reference machine renders LongFrames frames at 60
    /// frames a second from each of LongTimes, with its defaults and a fresh state, on a thread of its own that must end
    /// within 10 s and must not throw: from three days of a layer's time on, CellCfg.MeltThrough's walk through its grid of
    /// moments could stand still and turn for good - the render thread hung in Binary counter, Circuit board, Fuse and Pixel
    /// icons and no device got a frame - and no check rendered past a minute of a layer's time. And an effect that changes
    /// in nine of ten of those frames from 600 s, a fresh layer's time, changes in some frame there too (a time cut to a
    /// float, a cast past an int: the picture stands still) - not the effects that may stand still on a single light
    /// (StillOnOneLight: a reading, the time, a picture of the user's). Run last: a hung thread keeps turning until the
    /// self-test ends (.NET aborts none).
    /// </summary>
    static void LongTimeTests()
    {
        int before = _fail, runs = 0;
        foreach (IEffect fx in EffectRegistry.All)
            foreach (string zoneId in ReferenceMachine.Ids)
            {
                ZoneInfo zone = ReferenceMachine.Zone(zoneId, LedsOf(zoneId));
                if (!new List<IEffect>(EffectRegistry.For(zone.Type)).Contains(fx)) continue;
                string tag = fx.Id + " [" + zoneId + "]", error;
                int fresh = ChangingFrames(fx, zone, 600, out error);
                if (error != null) { Fail(tag, "from 600 s: " + error); continue; }
                bool moves = fresh >= 0.9 * (LongFrames - 1) && Array.IndexOf(StillOnOneLight, fx.Id) < 0;
                foreach (double from in LongTimes)
                {
                    runs++;
                    int changing = ChangingFrames(fx, zone, from, out error);
                    if (error != null) { Fail(tag, "from " + Inv(from) + " s: " + error); break; }   // (after a hung thread the later times hang too)
                    if (moves && changing == 0)
                        Fail(tag, "from " + Inv(from) + " s its picture stands still for " + LongFrames + " frames, where from 600 s it changed in " + fresh + " of " + (LongFrames - 1));
                }
            }
        // the four effects that count what they throw - a sparkler 667 sparks a second at the most, 2^31 of them in
        // 37 days: a count that has run over is a negative place in their arrays
        foreach (string id in new[] { "sparkler", "popcorn", "volcano", "spaceBattle" })
        {
            IEffect fx = EffectRegistry.Get(id); RenderContext ctx = Ctx(fx, ReferenceMachine.Keyboard);
            StepAt(fx, ctx, 0, 0);
            System.Reflection.FieldInfo next = ctx.State.Extra.GetType().GetField("Next");
            if (next == null) { Fail(id, "has no count of what it throws (Next) any more: is it still to be tried here?"); continue; }
            next.SetValue(ctx.State.Extra, int.MaxValue);
            try { for (int f = 1; f <= LongFrames * 2; f++) StepAt(fx, ctx, f / 60.0, 1 / 60.0); }
            catch (IndexOutOfRangeException) { Fail(id, "stops when its count of what it throws has run over"); }
            if ((int)next.GetValue(ctx.State.Extra) == int.MaxValue) Fail(id, "threw nothing in eight seconds: its count was not tried");
        }
        Console.WriteLine("Layer times of days: " + (_fail == before ? "ok" : (_fail - before) + " failed") + " (" + runs + " runs of " + LongFrames + " frames from " + LongTimes.Length + " times of days)");
    }

    /// <summary>
    /// How many of LongFrames frames at 60 a second from the layer time `from` (a fresh state, the defaults, no key
    /// pressed) differ from the frame before - rendered on a thread of its own: -1 and an error when it throws, or when it
    /// does not end within 10 s (the thread, a background one, is left to itself then).
    /// </summary>
    static int ChangingFrames(IEffect fx, ZoneInfo zone, double from, out string error)
    {
        int changing = 0;
        string thrown = null;
        var th = new System.Threading.Thread(delegate()
        {
            try
            {
                RenderContext ctx = Ctx(fx, zone);
                byte[] last = new byte[ctx.Rgb.Length];
                for (int f = 0; f < LongFrames; f++)
                {
                    StepAt(fx, ctx, from + f / 60.0, f == 0 ? 0 : 1 / 60.0);
                    if (f > 0 && FrameDiff(ctx.Rgb, last) > 0) changing++;
                    Buffer.BlockCopy(ctx.Rgb, 0, last, 0, last.Length);
                }
            }
            catch (Exception ex) { thrown = ex.GetType().Name + ": " + ex.Message; }
        });
        th.IsBackground = true;
        th.Start();
        if (!th.Join(10000))
        {
            error = "its frames did not end within 10 s: the render thread would hang there";
            return -1;
        }
        error = thrown;
        return thrown != null ? -1 : changing;
    }

    // ------------------------------------------------------------------ findings (effect core, key, in-device and system effects)

    /// <summary>
    /// The classes of faults found in the effect core and parameters, the key effects, the in-device and
    /// system effects and the other software effects, each with a check that fails if it comes back (the codes
    /// in brackets).
    /// </summary>
    static void AuditEffectTests()
    {
        int before = _fail;

        // Equalizer on a strip and on a single light: each LED shows its column's level as brightness - never the peak
        // marker's white over a whole segment, never dark while its column stands above a third of the height
        {
            IEffect eq = EffectRegistry.Get("equalizer");
            foreach (ZoneInfo z in new[] { ReferenceMachine.Bar, ReferenceMachine.Logo })
            {
                RenderContext ctx = Ctx(eq, z);
                int white = 0, dark = 0;
                for (int f = 0; f < 60 * 30; f++)
                {
                    StepAt(eq, ctx, f / 60.0, f == 0 ? 0 : 1 / 60.0);
                    double[] level = ctx.State.A;
                    int cols = level.Length;
                    for (int i = 0; i < z.Leds.Length; i++)
                    {
                        int o = i * 3, col = cols <= 1 ? 0 : (int)(z.Leds[i].X * (cols - 1) + 0.5);
                        if (ctx.Rgb[o] == 255 && ctx.Rgb[o + 1] == 255 && ctx.Rgb[o + 2] == 255) white++;
                        if (f > 0 && level[col] > 0.34 && ctx.Rgb[o] + ctx.Rgb[o + 1] + ctx.Rgb[o + 2] == 0) dark++;
                    }
                }
                if (white > 0 || dark > 0)
                    Fail("equalizer [" + z.Id + "]", "in 30 s " + white + " LED-frames show the peak marker's white and " + dark + " are dark while their column stands above a third: a zone without height shows on and off and the marker over whole segments");
            }
        }

        // Equalizer on a keyboard colors a bar by the height of each of its
        // LEDs on the zone, as Music spectrum does: every bar held at half the height (its peak there too, and no kick due; a
        // frame of no time, which neither moves the bars nor slews the LEDs), each lit LED that is not the peak marker shows
        // the list's color at its own height - green to red here; the colors ran from the bottom of each bar to its own top,
        // so a bar half as high as the zone ran through the whole list
        {
            IEffect eq = EffectRegistry.Get("equalizer");
            ZoneInfo kb = ReferenceMachine.Keyboard;
            var prm = new Dictionary<string, object>(); prm["colors"] = new List<object> { "#00ff00", "#ff0000" }; prm["bg"] = "#000000"; prm["peak"] = "#ffffff";
            RenderContext ctx = Ctx(eq, kb, prm);
            StepAt(eq, ctx, 0, 0);   // the state: per column A = level, B = peak, C = the next kick (EqualizerEffect)
            for (int k = 0; k < ctx.State.A.Length; k++) { ctx.State.A[k] = 0.5; ctx.State.B[k] = 0.5; ctx.State.C[k] = 30; }
            StepAt(eq, ctx, 0, 0);
            int lit = 0, wrong = 0;
            string first = "";
            for (int i = 0; i < kb.Leds.Length; i++)
            {
                int o = i * 3;
                if (ctx.Rgb[o + 2] > 0 || ctx.Rgb[o] + ctx.Rgb[o + 1] == 0) continue;   // the peak marker (white) or the background
                lit++;
                int want = (int)(255 * (1.0 - kb.Leds[i].Y));   // GradientClamped of green to red at the LED's height
                if (Math.Abs(ctx.Rgb[o] - want) > 1 || Math.Abs(ctx.Rgb[o + 1] - (255 - want)) > 1)
                {
                    if (wrong == 0) first = "LED " + i + " at height " + (1.0 - kb.Leds[i].Y).ToString("0.00", Invariant) + ": " + ctx.Rgb[o] + "," + ctx.Rgb[o + 1] + ",0 (want " + want + "," + (255 - want) + ",0)";
                    wrong++;
                }
            }
            if (lit < 10 || wrong > 0)
                Fail("equalizer [keyboard]", wrong + " of " + lit + " lit LEDs, every bar at half the height, do not show the list's color at their own height" + (wrong > 0 ? " - first: " + first : "") + ": a bar is colored by the zone's height, not by its own");
        }

        // the deck of the reference keyboard and its bar (DeckScenes, a keyboard without a layout): every height is held
        // by exactly one key row, as on the keyboard itself (RowTests) - and its row pitch is its widest step between rows
        {
            DeckScenes deck = DeckScenes.For(new[] { ReferenceMachine.Keyboard, ReferenceMachine.Bar });
            if (deck == null) Fail("deck rows", "the reference keyboard and bar make no deck (DeckScenes.For)");
            else
            {
                ZoneInfo dz = deck.Zone;
                int none = 0, several = 0;
                for (int s = 1; s < 2000; s++)
                {
                    double y = s / 2000.0;
                    var rows = new HashSet<int>();
                    foreach (LedPoint p in dz.Leds)
                    {
                        double top, bottom;
                        EffectSupport.RowStretch(dz, p, out top, out bottom);
                        if (y >= top && y < bottom) rows.Add(p.Row);
                    }
                    if (rows.Count == 0) none++;
                    else if (rows.Count > 1) several++;
                }
                if (none > 0 || several > 0)
                    Fail("deck rows", "on the deck of the reference keyboard and bar " + none + " of 1999 heights are held by no key row and " + several + " by more than one (RowStretch took half a key unit there)");
                // the deck's rows: the mean height of each row's LEDs
                var centre = new double[dz.Rows];
                for (int r = 0; r < dz.Rows; r++)
                {
                    double sum = 0; int count = 0;
                    foreach (LedPoint p in dz.Leds) if (p.Row == r) { sum += p.Y; count++; }
                    centre[r] = count > 0 ? sum / count : double.NaN;
                }
                double widest = 0;
                for (int r = 1; r < dz.Rows; r++) if (centre[r] - centre[r - 1] > widest) widest = centre[r] - centre[r - 1];
                if (Math.Abs(EffectSupport.RowPitch(dz) - widest) > 1e-12)
                    Fail("deck rows", "the deck's row pitch is " + EffectSupport.RowPitch(dz).ToString("R", Invariant) + ", its widest step between two rows " + widest.ToString("R", Invariant));
            }
        }

        // Aurora's "Brighter at top" on the deck of the reference keyboard and
        // bar fades the keyboard's rows alone: over 20 s at 30 frames a second with the defaults, the mean of the brightest
        // channel of the bar's LEDs on the deck is within 15 % of the bar's alone, and the keyboard's of the keyboard's alone
        // (the bar's 70 on the deck against 142 alone - the deck's bottom row, faded to 0.49 -, the keyboard's 114
        // against 109)
        {
            DeckScenes deck = DeckScenes.For(new[] { ReferenceMachine.Keyboard, ReferenceMachine.Bar });
            IEffect aurora = EffectRegistry.Get("aurora");
            if (deck == null) Fail("aurora [deck]", "the reference keyboard and bar make no deck (DeckScenes.For)");
            else
            {
                ZoneInfo kbz = ReferenceMachine.Keyboard, barz = ReferenceMachine.Bar;
                RenderContext onDeck = Ctx(aurora, deck.Zone), kbAlone = Ctx(aurora, kbz), barAlone = Ctx(aurora, barz);
                double deckKb = 0, deckBar = 0, kbSum = 0, barSum = 0;
                int keys = kbz.Leds.Length;   // the deck's LEDs: the keyboard's, then the bar's (DeckScenes)
                for (int f = 0; f < 30 * 20; f++)
                {
                    StepAt(aurora, onDeck, f / 30.0, f == 0 ? 0 : 1 / 30.0);
                    StepAt(aurora, kbAlone, f / 30.0, f == 0 ? 0 : 1 / 30.0);
                    StepAt(aurora, barAlone, f / 30.0, f == 0 ? 0 : 1 / 30.0);
                    for (int i = 0; i < onDeck.Rgb.Length; i += 3)
                    {
                        int top = Math.Max(onDeck.Rgb[i], Math.Max(onDeck.Rgb[i + 1], onDeck.Rgb[i + 2]));
                        if (i / 3 < keys) deckKb += top; else deckBar += top;
                    }
                    for (int i = 0; i < kbAlone.Rgb.Length; i += 3) kbSum += Math.Max(kbAlone.Rgb[i], Math.Max(kbAlone.Rgb[i + 1], kbAlone.Rgb[i + 2]));
                    for (int i = 0; i < barAlone.Rgb.Length; i += 3) barSum += Math.Max(barAlone.Rgb[i], Math.Max(barAlone.Rgb[i + 1], barAlone.Rgb[i + 2]));
                }
                double barRatio = barSum > 0 ? deckBar / barSum : 0, kbRatio = kbSum > 0 ? deckKb / kbSum : 0;
                if (barRatio < 0.85 || barRatio > 1.15 || kbRatio < 0.85 || kbRatio > 1.15)
                    Fail("aurora [deck]", "on the deck the bar shows " + barRatio.ToString("0.00", Invariant) + " of its brightness alone and the keyboard " + kbRatio.ToString("0.00", Invariant) + " of its own: \"Brighter at top\" fades the keyboard's rows alone, the bar keeps its brightness");
            }
        }

        // Battery gauge, a fill on the reference keyboard, not charging: a low charge lights its first step in the low
        // color at every step size (1 % at a step of 5 %, 5 % at 10 %, 12 % at 25 % lit nothing), a half step rounds up
        // (25 % at a step of 10 % lights more than 24 %), and a charge Windows does not know shows the background alone
        {
            IEffect bat = EffectRegistry.Get("battery");
            ZoneInfo kb = ReferenceMachine.Keyboard;
            BatteryGaugeEffect.TestCharging = false;
            try
            {
                foreach (int[] cs in new[] { new[] { 5, 1 }, new[] { 5, 2 }, new[] { 10, 1 }, new[] { 10, 5 }, new[] { 25, 1 }, new[] { 25, 12 } })
                {
                    BatteryGaugeEffect.TestPercent = cs[1];
                    var prm = new Dictionary<string, object>(); prm["step"] = (double)cs[0]; prm["display"] = "fill";
                    RenderContext ctx = Ctx(bat, kb, prm);
                    StepAt(bat, ctx, 0, 0);
                    int low = 0;
                    for (int i = 0; i < ctx.Rgb.Length; i += 3) if (ctx.Rgb[i] == 255 && ctx.Rgb[i + 1] == 0 && ctx.Rgb[i + 2] == 0) low++;
                    if (low == 0) Fail("battery [step " + cs[0] + " %, " + cs[1] + " %]", "no LED is lit in the low battery color: the charge rounded down to nothing");
                }
                var lit = new int[2];
                for (int k = 0; k < 2; k++)
                {
                    BatteryGaugeEffect.TestPercent = 24 + k;
                    var prm = new Dictionary<string, object>(); prm["step"] = 10.0; prm["display"] = "fill";
                    RenderContext ctx = Ctx(bat, kb, prm);
                    StepAt(bat, ctx, 0, 0);
                    for (int i = 0; i < ctx.Rgb.Length; i += 3) if (ctx.Rgb[i] + ctx.Rgb[i + 1] + ctx.Rgb[i + 2] > 0) lit[k]++;
                }
                if (lit[1] <= lit[0]) Fail("battery [step 10 %]", "25 % lights " + lit[1] + " LEDs, 24 % " + lit[0] + ": a half step rounds to the even step (25 % shows 20 %, 35 % shows 40 %)");
                BatteryGaugeEffect.TestPercent = -2;
                {
                    var prm = new Dictionary<string, object>(); prm["bg"] = "#102030";
                    RenderContext ctx = Ctx(bat, kb, prm);
                    StepAt(bat, ctx, 0, 0);
                    if (!AllAt(ctx.Rgb, 0x10, 0x20, 0x30)) Fail("battery [no reading]", "a charge Windows does not know does not show the background alone (it showed a full gauge)");
                }
            }
            finally { HoldReadings(true); }   // (the run's battery again, not the machine's)
        }

        // Key glow: one press of the reference keyboard's space bar (a LED-less wide key) lights the keys in its place
        // in one color, and moves "Colors in turn" on by one press - it lit them in three colors and moved it on by seven
        {
            IEffect glow = EffectRegistry.Get("keyGlow");
            ZoneInfo kb = ReferenceMachine.Keyboard;
            foreach (string mode in new[] { "list", "random" })
            {
                var prm = new Dictionary<string, object>(); prm["colorMode"] = mode; prm["colors"] = new List<object> { "#ff0000", "#00ff00", "#0000ff" };
                RenderContext ctx = Ctx(glow, kb, prm);
                InputFrame input = ctx.Input;
                int vSpace = kb.Layout.VirtualKeyFromScan(0x39, false);
                LedPoint sp = kb.Layout.VirtualPoint(vSpace);
                input.Count = 1; input.Led[0] = -1; input.Down[0] = true; input.Age[0] = 0; input.X[0] = sp.X; input.Y[0] = sp.Y;
                input.HalfW[0] = kb.Layout.VirtualHalfWidth(vSpace);
                StepAt(glow, ctx, 0, 0);
                var seen = new HashSet<int>();
                int lit = 0;
                for (int i = 0; i < ctx.Rgb.Length; i += 3)
                {
                    int v = (ctx.Rgb[i] << 16) | (ctx.Rgb[i + 1] << 8) | ctx.Rgb[i + 2];
                    if (v != 0) { seen.Add(v); lit++; }
                }
                if (lit < 2 || seen.Count != 1) Fail("keyGlow [" + mode + "]", "one press of the space bar lights " + lit + " keys in " + seen.Count + " colors (want the keys in its place in one color)");
                if (mode == "list" && ctx.State.Tag != 1) Fail("keyGlow [list]", "one press of the space bar moves \"Colors in turn\" on by " + ctx.State.Tag + " presses (want 1)");
            }
        }

        // Key ripple's "Colors by key position" goes round its list as a loop, as the hue circle of a single color does
        // (the look an earlier change kept): a press at the right edge takes a color near the list's first
        {
            IEffect ripple = EffectRegistry.Get("keyRipple");
            ZoneInfo kb = ReferenceMachine.Keyboard;
            var prm = new Dictionary<string, object>(); prm["colorMode"] = "position"; prm["colors"] = new List<object> { "#00ff00", "#0000ff" };
            int press = -1; double best = 9;
            for (int i = 0; i < kb.Leds.Length; i++) { double d = (1 - kb.Leds[i].X) + Math.Abs(kb.Leds[i].Y - 0.5); if (d < best) { best = d; press = i; } }
            RenderContext ctx = Ctx(ripple, kb, prm);
            ctx.Input.Count = 1; ctx.Input.Led[0] = press; ctx.Input.Down[0] = true; ctx.Input.Age[0] = 0;
            ctx.Input.X[0] = kb.Leds[press].X; ctx.Input.Y[0] = kb.Leds[press].Y; ctx.Input.HalfW[0] = 0;
            StepAt(ripple, ctx, 0, 0);
            int o = press * 3;
            if (!(ctx.Rgb[o + 1] > ctx.Rgb[o + 2]))
                Fail("keyRipple [position]", "a press at the right edge (x " + kb.Leds[press].X.ToString("0.00", Invariant) + ") rings in " + ctx.Rgb[o] + "," + ctx.Rgb[o + 1] + "," + ctx.Rgb[o + 2] + " with the list green, blue: the colors do not run back into the first there");
        }

        // Eyes in the dark and DNA helix over a white background: their light shows - the background gives way
        // under it, as their programs step from the background to their colors (each channel took the higher of the two,
        // and on white not one LED-frame of 20 s showed an eye or a strand)
        foreach (string id in new[] { "eyes", "helix" })
        {
            IEffect fx = EffectRegistry.Get(id);
            var prm = new Dictionary<string, object>(); prm["bg"] = "#ffffff";
            RenderContext ctx = Ctx(fx, ReferenceMachine.Keyboard, prm);
            int shown = 0;
            for (int f = 0; f < 30 * 20; f++)
            {
                StepAt(fx, ctx, f / 30.0, f == 0 ? 0 : 1 / 30.0);
                for (int i = 0; i < ctx.Rgb.Length; i += 3) if (ctx.Rgb[i] != 255 || ctx.Rgb[i + 1] != 255 || ctx.Rgb[i + 2] != 255) shown++;
            }
            if (shown == 0) Fail(id + " [white background]", "in 20 s not one LED-frame shows anything but the background: the light is lost on a light background");
        }

        // Matrix rain's and Meteor shower's heads: white mixed into the color, as their help says and Matrix rain's
        // program makes it - no channel of any LED above color + (255 - color) × white (one meteor over black: none adds
        // to another); 255 × white was added to the color, past the mix
        foreach (object[] cs in new[] { new object[] { "matrixRain", "#00ff46", 0.6 }, new object[] { "meteor", "#8ad0ff", 0.7 } })
        {
            string id = (string)cs[0];
            IEffect fx = EffectRegistry.Get(id);
            int[] col = EffectParams.ParseHex((string)cs[1]);
            double white = (double)cs[2];
            var head = new int[3];
            for (int ch = 0; ch < 3; ch++) head[ch] = (int)(col[ch] + (255 - col[ch]) * white);
            var prm = new Dictionary<string, object>(); prm["colors"] = new List<object> { cs[1] }; prm["headWhite"] = white;
            if (id == "meteor") { prm["bg"] = "#000000"; prm["count"] = 1.0; }
            RenderContext ctx = Ctx(fx, ReferenceMachine.Keyboard, prm);
            var most = new int[3];
            for (int f = 0; f < 30 * 20; f++)
            {
                StepAt(fx, ctx, f / 30.0, f == 0 ? 0 : 1 / 30.0);
                for (int i = 0; i < ctx.Rgb.Length; i++) most[i % 3] = Math.Max(most[i % 3], ctx.Rgb[i]);
            }
            if (most[0] > head[0] + 1 || most[1] > head[1] + 1 || most[2] > head[2] + 1)
                Fail(id + " [head]", "its brightest channels in 20 s are " + most[0] + "," + most[1] + "," + most[2] + ", above the head's mix of white " + head[0] + "," + head[1] + "," + head[2] + ": white is added to the color, not mixed into it");
        }

        // Every effect with a background color of its own lays its light OVER it, as
        // Fireworks does (ColorMath.Light: the background × (1 - cover) + the light): its light shows on a light
        // background and keeps its own color on a colored one. Meteor shower, the key effects, Bouncing ball, Embers and the
        // light effects added it to the background - on white not one meteor showed. Held for every registered effect with
        // a "bg" color, on the reference keyboard, bar and logo: the same 20 s over black and over grey (#404040, 64 a
        // channel), and no LED that the light lights over black (a channel above 8, none above 191, where 64 more does not
        // clip) may show the grey whole under it - its exact sum with the light is the light added to the background. At
        // 10 frames a second: there no effect's slew limit (EffectSupport.SlewLimit, 0.1 s at the most) holds a LED back,
        // whose even steps up from black and from grey look like such a sum (Starlight's and Equalizer's rises at 30).
        {
            const int Grey = 64;
            const double Fps = 10;
            foreach (IEffect fx in EffectRegistry.All)
            {
                bool ownBg = false;
                foreach (ParamSpec s in fx.Params) if (s != null && s.Key == "bg" && s.Type == ParamType.Color) ownBg = true;
                if (!ownBg) continue;
                foreach (ZoneInfo z in new[] { ReferenceMachine.Keyboard, ReferenceMachine.Bar, ReferenceMachine.Logo })
                {
                    RenderContext dark = Ctx(fx, z, With(new Dictionary<string, object>(), "bg", "#000000"));
                    RenderContext grey = Ctx(fx, z, With(new Dictionary<string, object>(), "bg", "#404040"));
                    int lit = 0, added = 0;
                    for (int f = 0; f < Fps * 20; f++)
                    {
                        Step(fx, dark, f, Fps); Step(fx, grey, f, Fps);
                        for (int i = 0; i < dark.Rgb.Length; i += 3)
                        {
                            int most = Math.Max(dark.Rgb[i], Math.Max(dark.Rgb[i + 1], dark.Rgb[i + 2]));
                            if (most <= 8 || most > 255 - Grey) continue;
                            lit++;
                            bool sum = true;
                            for (int ch = 0; ch < 3; ch++) if (Math.Abs(grey.Rgb[i + ch] - (dark.Rgb[i + ch] + Grey)) > 1) sum = false;
                            if (sum) added++;
                        }
                    }
                    if (added > 0)
                        Fail(fx.Id + " [" + z.Id + "]", added + " of the " + lit + " LED-frames its light lights over black show the whole grey background under it: the light is added to the background, not laid over it (ColorMath.Light)");
                }
            }
        }

        // a number given as text is read in the invariant form only: "1,5" - a thousands separator to Convert.ToDouble,
        // a Turkish Windows' 1.5 - is no number (it was 15), in a layer's parameters and in a custom program's steps
        {
            var d = new Dictionary<string, object>(); d["comma"] = "1,5"; d["dot"] = "1.5"; d["nan"] = "NaN"; d["whole"] = 2;
            var p = new EffectParams(d);
            double comma = p.Num("comma", 7), dot = p.Num("dot", 7), nan = p.Num("nan", 7), whole = p.Num("whole", 7);
            if (comma != 7 || dot != 1.5 || nan != 7 || whole != 2)
                Fail("EffectParams.Num", "\"1,5\" " + Inv(comma) + ", \"1.5\" " + Inv(dot) + ", \"NaN\" " + Inv(nan) + ", 2 " + Inv(whole) + " (want 7 - the default -, 1.5, 7 and 2)");
            var step = new Dictionary<string, object>(); step["color"] = "#ff0000"; step["seconds"] = "1,5";
            var other = new Dictionary<string, object>(); other["color"] = "#0000ff"; other["seconds"] = "1.5";
            List<ProgramStep> steps = HwProgramEffect.ParseSteps(new List<object> { step, other });
            if (steps.Count != 2 || steps[0].Duration != EffectSupport.Units(1.0) || steps[1].Duration != EffectSupport.Units(1.5))
                Fail("hwProgram steps", "a step of \"1,5\" seconds lasts " + (steps.Count > 0 ? steps[0].Duration : -1) + " units, one of \"1.5\" " + (steps.Count > 1 ? steps[1].Duration : -1)
                     + " (want the default second, " + EffectSupport.Units(1.0) + ", and " + EffectSupport.Units(1.5) + ")");
        }

        // Frame animation: a frame's duration is a finite number within MinFrameMs..MaxFrameMs - "NaN" stood the
        // animation on its first frame with a pass of NaN, 1e300 ms was taken as it was
        {
            IEffect frames = EffectRegistry.Get("frames");
            var list = new List<object>();
            foreach (object dur in new object[] { "NaN", 1e300, "1,5", -5.0, 250.0 })
            {
                var f = new Dictionary<string, object>(); f["duration"] = dur; f["bg"] = list.Count % 2 == 0 ? "#ff0000" : "#0000ff";
                list.Add(f);
            }
            List<FramesEffect.Frame> parsed = FramesEffect.ParseFrames(list);
            var got = new List<string>();
            foreach (FramesEffect.Frame f in parsed) got.Add(Inv(f.DurationMs));
            string want = Inv(500) + " " + Inv(FramesEffect.MaxFrameMs) + " " + Inv(500) + " " + Inv(FramesEffect.MinFrameMs) + " " + Inv(250);
            if (string.Join(" ", got.ToArray()) != want) Fail("frames", "the durations \"NaN\", 1e300, \"1,5\", -5 and 250 read as " + string.Join(" ", got.ToArray()) + " ms (want " + want + ")");
            var prm = new Dictionary<string, object>(); prm["frames"] = new List<object> { list[0], list[1] };
            double pass = ((ICycleLength)frames).CycleSeconds(new EffectParams(EffectParams.WithDefaults(prm, frames.Params)), ReferenceMachine.Keyboard);
            if (double.IsNaN(pass) || Math.Abs(pass - (500 + FramesEffect.MaxFrameMs) / 1000.0) > 1e-9) Fail("frames", "a pass of a \"NaN\" frame and a 1e300 ms one is " + Inv(pass) + " s");
            RenderContext ctx = Ctx(frames, ReferenceMachine.Logo, prm);
            StepAt(frames, ctx, 0.6, 0.6);   // past the first frame (500 ms): the second one shows
            if (!AllAt(ctx.Rgb, 0, 0, 255)) Fail("frames", "0.6 s into a \"NaN\" frame of 500 ms and a long one, the animation still shows its first frame");
        }

        // a color is six hexadecimal digits with nothing between them: "ff 000", "#12 345" and "ff00 0" are not colors
        // (they were red, 18,3,69 and red), white space around it and the '#' are allowed; a per-LED map's key is hexadecimal
        // digits only ("0x 1a" was LED 0x1a)
        {
            foreach (string bad in new[] { "ff 000", "#12 345", "ff00 0", "#ff00zz", "#ff000" })
                if (EffectParams.ParseHex(bad) != null) Fail("ParseHex", "\"" + bad + "\" is read as a color");
            int[] orange = EffectParams.ParseHex(" #FF8000 "), green = EffectParams.ParseHex("00ff00");
            if (orange == null || orange[0] != 255 || orange[1] != 128 || orange[2] != 0 || green == null || green[0] != 0 || green[1] != 255 || green[2] != 0)
                Fail("ParseHex", "\" #FF8000 \" and \"00ff00\" are not read as 255,128,0 and 0,255,0");
            var map = new Dictionary<string, object>(); map["0x 1a"] = "#ff0000"; map["1b"] = "#00ff00";
            Dictionary<int, int[]> leds = PictureEffect.ParseMap(map, new Dictionary<int, int[]>());
            if (leds.ContainsKey(0x1a) || !leds.ContainsKey(0x1b)) Fail("ParseMap", "the key \"0x 1a\" is " + (leds.ContainsKey(0x1a) ? "read as LED 0x1a" : "left out") + ", \"1b\" " + (leds.ContainsKey(0x1b) ? "read" : "left out"));
        }

        // a stored color list longer than its setting's Max (a hand-edited or imported profile) is read as its
        // first Max colors (EffectParams.WithDefaults) - every effect's stream with 24 colors is the stream with the first
        // Max of them; ten streams (Radial waves, Ripple, Starlight, Aurora, Chevron ...) used all 24. The machine's
        // readings held still, as in FrameRateTests; the live readings without a hook left out (LiveReadings).
        {
            var all24 = new List<object>(ManyColors);
            int compared = 0;
            // (the battery not charging, as these checks have always had it: its charging light would run alike in the two
            // pictures they compare, a and b, stepped at the same times)
            HoldReadings(false);
            try
            {
                foreach (IEffect fx in EffectRegistry.All)
                {
                    if (LiveReadings.ContainsKey(fx.Id)) continue;
                    ZoneInfo z = null;
                    foreach (ZoneInfo cand in new[] { ReferenceMachine.Keyboard, ReferenceMachine.Bar, ReferenceMachine.Logo })
                        if (z == null && Capabilities.Fits(fx, cand, AllCaps)) z = cand;
                    if (z == null) continue;
                    foreach (ParamSpec s in fx.Params)
                    {
                        if (s.Type != ParamType.ColorList) continue;
                        int most = (int)s.Max;
                        var first = all24.GetRange(0, most);
                        Dictionary<string, object> read = EffectParams.WithDefaults(With(new Dictionary<string, object>(), s.Key, all24), fx.Params);
                        var readList = read[s.Key] as System.Collections.ICollection;
                        if (readList == null || readList.Count != most) Fail(fx.Id, "WithDefaults keeps " + (readList == null ? "?" : readList.Count.ToString()) + " of 24 colors of \"" + s.Key + "\" (its Max is " + most + ")");
                        RenderContext a = Ctx(fx, z, With(new Dictionary<string, object>(), s.Key, all24)), b = Ctx(fx, z, With(new Dictionary<string, object>(), s.Key, first));
                        int worst = 0;
                        for (int f = 0; f < 60; f++)
                        {
                            Step(fx, a, f); Step(fx, b, f);
                            for (int i = 0; i < a.Rgb.Length; i++) worst = Math.Max(worst, Math.Abs(a.Rgb[i] - b.Rgb[i]));
                        }
                        compared++;
                        if (worst > 0) Fail(fx.Id + " [" + z.Id + "]", "with 24 colors in \"" + s.Key + "\" it plays other pictures than with the first " + most + " (" + worst + " levels): its stream reads past the list's Max");
                    }
                }
            }
            finally { HoldReadings(true); }   // (the run's hold again: Main holds the readings for the whole run)
            if (compared < 40) Fail("color lists", "only " + compared + " color lists compared: the check no longer finds them");
        }

        // Lightning's program strikes once in 1 / rate, the stream's mean time between strikes - or at the device's
        // floor where a strike and its fade need longer (it added a whole 1 / rate of calm sky after them)
        foreach (double rate in new[] { 0.5, 1.4, 4.0 })
        {
            DeviceProgram prog = Program("lightning", ReferenceMachine.Bar, "rate", rate);
            double want = Math.Max(1.0 / rate, MinLoop(prog));
            if (Math.Abs(prog.PeriodSeconds - want) > DeviceProgram.TickSeconds + 1e-9)
                Fail("lightning [rate " + Inv(rate) + "]", "the device strikes every " + prog.PeriodSeconds.ToString("0.00", Invariant) + " s, the stream every " + (1.0 / rate).ToString("0.00", Invariant) + " s on average (the device's floor " + MinLoop(prog).ToString("0.00", Invariant) + " s)");
        }

        // no effect's comment takes 20 frames a second for the slowest rate there is: the settings go down to
        // AppSettings.FpsMin (Lightning's, Neon sign's and TV glow's said "the slowest frame rate, 20")
        {
            var slowest = new System.Text.RegularExpressions.Regex(@"slowest frame rate,?\s+20", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
            foreach (KeyValuePair<string, string> src in Facts().Sources)
                foreach (System.Text.RegularExpressions.Match m in slowest.Matches(src.Value))
                    Fail("frame rate words", src.Key + " says \"" + m.Value + "\": the slowest frame rate is AppSettings.FpsMin (" + AppSettings.FpsMin + ")");
            int fpsMin = AppSettings.FpsMin;   // (a local: a test of the constant itself is unreachable code to the compiler, CS0162)
            if (fpsMin != 10) Fail("frame rate words", "AppSettings.FpsMin is " + fpsMin + ": the comments (Lightning, Neon sign, TV glow, Thunderstorm, Fireworks) speak of 10 frames a second as the slowest - read them again");
        }

        // Lightning's afterglow is a flicker over the whole sky while a bolt fades - and the help says so: once a bolt
        // is over the sky is its background again (the help said the flicker was left in the sky after a bolt)
        {
            IEffect fx = EffectRegistry.Get("lightning");
            var prm = new Dictionary<string, object>(); prm["afterglow"] = 1.0; prm["rate"] = 0.5; prm["bg"] = "#05060f";
            RenderContext ctx = Ctx(fx, ReferenceMachine.Bar, prm);
            int after = 0, during = 0;
            for (int f = 0; f < 60 * 20; f++)
            {
                double t = f / 60.0;
                StepAt(fx, ctx, t, f == 0 ? 0 : 1 / 60.0);
                bool over = ctx.State.A[0] <= t;   // A[0] = when the bolt ends (LightningEffect)
                if (over && !AllAt(ctx.Rgb, 5, 6, 15)) after++;
                if (!over) during++;
            }
            if (after > 0 || during == 0) Fail("lightning [afterglow]", after + " frames after a bolt show more than the sky (" + during + " frames of bolts in 20 s)");
            Says("lightning", SpecOf(fx, "afterglow").Description, "while a bolt fades");
        }

        // a bolt fades from the frame it strikes on: the frame after a strike is dimmer than the
        // strike's (its longest flash time, 60 frames a second, no afterglow) - and the flash time's help says it is the time
        // a bolt takes to fade out (it said a bolt "stays before it fades out")
        {
            IEffect fx = EffectRegistry.Get("lightning");
            var prm = new Dictionary<string, object>(); prm["afterglow"] = 0.0; prm["flash"] = SpecOf(fx, "flash").Max; prm["bg"] = "#000000";
            RenderContext ctx = Ctx(fx, ReferenceMachine.Bar, prm);
            int strikes = 0, held = 0, struck = -1;
            double boltEnd = double.NaN;
            for (int f = 0; f < 60 * 20; f++)
            {
                StepAt(fx, ctx, f / 60.0, f == 0 ? 0 : 1 / 60.0);
                int top = 0;
                for (int i = 0; i < ctx.Rgb.Length; i++) top = Math.Max(top, ctx.Rgb[i]);
                if (ctx.State.A[0] != boltEnd) { boltEnd = ctx.State.A[0]; if (f > 0) { strikes++; struck = top; } continue; }   // A[0] = when the bolt ends: a new one struck
                if (struck >= 0) { if (top >= struck) held++; struck = -1; }
            }
            if (strikes < 5 || held > 0) Fail("lightning [flash]", held + " of " + strikes + " bolts in 20 s are as bright on the frame after their strike as on it: a bolt should fade from its strike on");
            Says("lightning", SpecOf(fx, "flash").Description, "How long a bolt takes to fade out.");
        }

        // Mosaic: every change goes to another color - with two colors, half of the changes went to the color the LED
        // had (State: A = the color it changes from, B = to, C = the cross-fade, below 1 while it changes)
        {
            IEffect fx = EffectRegistry.Get("mosaic");
            var prm = new Dictionary<string, object>(); prm["colors"] = new List<object> { "#ff0000", "#0000ff" }; prm["changes"] = 10.0;
            RenderContext ctx = Ctx(fx, ReferenceMachine.Keyboard, prm);
            int changing = 0, same = 0;
            for (int f = 0; f < 30 * 30; f++)
            {
                StepAt(fx, ctx, f / 30.0, f == 0 ? 0 : 1 / 30.0);
                EffectState st = ctx.State;
                for (int i = 0; i < st.C.Length; i++)
                    if (st.C[i] < 1) { changing++; if (st.A[i] == st.B[i]) same++; }
            }
            if (changing == 0 || same > 0) Fail("mosaic [two colors]", same + " of " + changing + " LED-frames of a change go to the color the LED had");
        }

        // Sweep with Bounce where the LEDs all sit at one place along its axis - the logo, the bar swept top to bottom:
        // the band passes them and they flash and go dark again (it stood on them at full strength for good)
        foreach (object[] cs in new[] { new object[] { ReferenceMachine.Logo, "left-right" }, new object[] { ReferenceMachine.Bar, "top-bottom" } })
        {
            ZoneInfo z = (ZoneInfo)cs[0];
            IEffect fx = EffectRegistry.Get("sweep");
            var prm = new Dictionary<string, object>(); prm["bounce"] = true; prm["direction"] = cs[1];
            RenderContext ctx = Ctx(fx, z, prm);
            int lo = 255, hi = 0;
            for (int f = 0; f < 30 * 10; f++)
            {
                StepAt(fx, ctx, f / 30.0, f == 0 ? 0 : 1 / 30.0);
                int top = Math.Max(ctx.Rgb[0], Math.Max(ctx.Rgb[1], ctx.Rgb[2]));
                lo = Math.Min(lo, top); hi = Math.Max(hi, top);
            }
            if (hi - lo < 128) Fail("sweep [" + z.Id + "] bounce " + cs[1], "its first LED's brightest channel stays between " + lo + " and " + hi + " for 10 s: the band does not pass it");
        }

        // Reactive typing: a press under way keeps the color it was pressed in through an edit of the press color
        // (IKeepsStateOnEdit) - it switched to the new color half-way through its fade
        {
            IEffect fx = EffectRegistry.Get("hwReactive");
            ZoneInfo kb = ReferenceMachine.Keyboard;
            var prm = new Dictionary<string, object>(); prm["pressColor"] = "#ffffff"; prm["durationMs"] = 1000.0;
            RenderContext ctx = Ctx(fx, kb, prm);
            const int key = 10;
            ctx.Input.Count = 1; ctx.Input.Led[0] = key; ctx.Input.Down[0] = true; ctx.Input.Age[0] = 0;
            ctx.Input.X[0] = kb.Leds[key].X; ctx.Input.Y[0] = kb.Leds[key].Y; ctx.Input.HalfW[0] = 0;
            StepAt(fx, ctx, 0.05, 0.05);
            ctx.Input.Count = 0;
            StepAt(fx, ctx, 0.2, 0.15);
            // the compositor's edit of a layer that keeps its state: new parameters, ParamsVersion up, the same state
            var edited = new Dictionary<string, object>(prm); edited["pressColor"] = "#ff0000";
            ctx.Params = new EffectParams(EffectParams.WithDefaults(edited, fx.Params));
            ctx.State.ParamsVersion++;
            StepAt(fx, ctx, 0.35, 0.15);
            int o = key * 3;
            if (ctx.Rgb[o] == 0 || ctx.Rgb[o + 1] != ctx.Rgb[o] || ctx.Rgb[o + 2] != ctx.Rgb[o])
                Fail("hwReactive [edit]", "a key pressed in white and fading shows " + ctx.Rgb[o] + "," + ctx.Rgb[o + 1] + "," + ctx.Rgb[o + 2] + " after the press color became red (want a fading white)");
        }

        // Custom program: a slow fade ends on its color (a 30 s fade from black to white ended at 188, one of 82 s and
        // more never left black) over the loop's own length; a fade faster than the device moves stays as written (one tick
        // from black to white moves 127 levels), and so do fades a few levels short (the default program)
        {
            ZoneInfo bar = ReferenceMachine.Bar;
            var px = new byte[3];
            foreach (double secs in new[] { 30.0, 120.0, 600.0 })
            {
                var steps = new List<object> { HwProgramEffect.Step("#000000", 1.0), HwProgramEffect.Step("#ffffff", secs) };
                DeviceProgram prog = Program("hwProgram", bar, "steps", steps);
                prog.Evaluate(prog.PeriodSeconds - 1e-6, 0, px, 0);
                if (px[0] < 254 || px[1] < 254 || px[2] < 254)
                    Fail("hwProgram [" + Inv(secs) + " s to white]", "the fade ends at " + px[0] + "," + px[1] + "," + px[2] + " (want white)");
                double loop = (EffectSupport.Units(1.0) + EffectSupport.Units(secs)) * DeviceProgram.UnitSeconds;
                if (Math.Abs(prog.PeriodSeconds - loop) > 1e-9 || prog.Steps.Count > DeviceProgram.MaxSteps)
                    Fail("hwProgram [" + Inv(secs) + " s to white]", "the loop is " + Inv(prog.PeriodSeconds) + " s in " + prog.Steps.Count + " steps (want " + Inv(loop) + " s, at most " + DeviceProgram.MaxSteps + " steps)");
            }
            {
                var steps = new List<object> { HwProgramEffect.Step("#000000", 1.0), HwProgramEffect.Step("#ffffff", DeviceProgram.TickSeconds) };
                DeviceProgram prog = Program("hwProgram", bar, "steps", steps);
                // what the one tick moves, from where the black step ends to the loop's end: the
                // black step does not end on 0 - the loop starts where it ends (the seam), and its whole change a tick of
                // -21 from 128 or 129 leaves a level or two -, so the white step ended at 129, which a check of the end
                // alone (127 ± 1) took for a re-timed step
                var seam = new byte[3];
                prog.Evaluate(prog.StepUnits(0) * DeviceProgram.UnitSeconds - 1e-6, 0, seam, 0);
                prog.Evaluate(prog.PeriodSeconds - 1e-6, 0, px, 0);
                if (prog.CompiledSteps != 2 || prog.StepUnits(1) != DeviceProgram.TickUnits || Math.Abs(px[0] - seam[0] - DeviceProgram.MaxTickChange) > 1)
                    Fail("hwProgram [a tick to white]", "a step of one tick from black to white is " + prog.StepUnits(prog.CompiledSteps - 1) / DeviceProgram.TickUnits + " tick(s) of " + prog.CompiledSteps + " steps and moves " + seam[0] + " -> " + px[0] + " (the steps as written: one tick of two, " + DeviceProgram.MaxTickChange + " levels)");
            }
            // the default steps' fades end 3 of 255 short of their colors: written as they are, four steps (as ReachRule's list)
            DeviceProgram standard = Program("hwProgram", bar, null, 0);
            if (standard.Steps.Count != HwProgramEffect.DefaultSteps().Count) Fail("hwProgram [defaults]", "the default program is written in " + standard.Steps.Count + " steps, not its " + HwProgramEffect.DefaultSteps().Count + " as they are");
        }

        // Comet's program takes the tail for what Render makes of it, the glow's time constant - and its comment says so
        // (it said "seconds the trail stays visible", where the stream's trail stays about four of them)
        foreach (KeyValuePair<string, string> src in Facts().Sources)
            if (src.Key == "CometEffect.cs" && src.Value.IndexOf("seconds the trail stays visible", StringComparison.Ordinal) >= 0)
                Fail("comet", "CometEffect.cs calls the tail's time constant \"seconds the trail stays visible\"");
        // ... and the device's tail follows the stream's, Glow × e^(-s / tau) s seconds after
        // the head: on the reference bar the LED is down to the glow's 1/e one time constant (tau) after the head's peak, to
        // 1/e² two after it and at the background four after it - each within half a tick and a hair (the program counts
        // whole ticks) -, as far as the crossing has room for them; where it ends first (a long Tail length) the trail ends
        // at the stream's level as the next head comes. The loop is the crossing, and every step lasts a tick at the least.
        // Its three tail steps took one time constant between them: at the defaults it was at the background 0.64 s after
        // the head, where the stream's trail lasts 1.62 s (and at speed 5 the device's floor of six steps made the loop 0.96
        // s for a crossing of 0.4).
        {
            IEffect comet = EffectRegistry.Get("comet");
            ZoneInfo bar = ReferenceMachine.Bar;
            double halfTick = DeviceProgram.TickSeconds / 2 + 0.01;
            foreach (double[] cs in new[] { new[] { 1.0, 0.45, 0.65 }, new[] { 0.5, 0.3, 0.8 }, new[] { 0.4, 0.2, 0.65 }, new[] { 1.0, 2.0, 0.65 }, new[] { 5.0, 0.45, 0.65 } })
            {
                double speed = cs[0], tailLength = cs[1], glow = cs[2];
                var prm = new Dictionary<string, object>(); prm["speed"] = speed; prm["tail"] = tailLength; prm["glow"] = glow;
                var p = new EffectParams(EffectParams.WithDefaults(prm, comet.Params));
                DeviceProgram prog = ((IHardwareApproximation)comet).Approximate(p, bar.Leds, bar, ProgramLimits.Model);
                prog.FitTo(ProgramLimits.Model); prog.Compile();
                string tag = "comet [speed " + Inv(speed) + ", tail " + Inv(tailLength) + ", glow " + Inv(glow) + "]";
                for (int s = 0; s < prog.CompiledSteps; s++)
                    if (prog.StepUnits(s) < DeviceProgram.TickUnits) Fail(tag, "step " + s + " lasts " + prog.StepUnits(s) + " units, less than a tick");
                double pass = 2.0 / speed, tau = tailLength * 0.45 * pass, crossing = EffectSupport.Units(pass) * DeviceProgram.UnitSeconds;
                if (Math.Abs(prog.PeriodSeconds - crossing) > 1e-9) Fail(tag, "the loop is " + Inv(prog.PeriodSeconds) + " s for a crossing of " + Inv(crossing) + " s");
                // the comet's #00c8ff over black: its blue channel, 255 at the full color, is the level; the head's step ends on
                // the color (its peak), and the trail lasts from there to the end of the loop, where the next head begins
                double peak = prog.StepUnits(0) * DeviceProgram.UnitSeconds, trail = prog.PeriodSeconds - peak;
                var px = new byte[3];
                double[] marks = { tau, 2 * tau, 4 * tau };
                double[] levels = { glow / Math.E, glow / (Math.E * Math.E), 0 };
                for (int m = 0; m < marks.Length; m++)
                {
                    if (marks[m] > trail - halfTick) continue;   // beyond the crossing: its end is held below
                    double reached = double.NaN;
                    for (double s = 0; s <= trail; s += 0.005)
                    {
                        prog.Evaluate(peak + s, 0, px, 0);
                        if (px[2] <= Math.Round(levels[m] * 255) + 1) { reached = s; break; }
                    }
                    if (double.IsNaN(reached) || Math.Abs(reached - marks[m]) > halfTick)
                        Fail(tag, "the device's tail is down to " + Inv(Math.Round(levels[m] * 100)) + " % " + (double.IsNaN(reached) ? "never" : Inv(Math.Round(reached, 3)) + " s") + " after the head, the stream's " + Inv(Math.Round(marks[m], 3)) + " s");
                }
                if (4 * tau > trail - halfTick && trail > 2 * DeviceProgram.TickSeconds)
                {
                    // within the device's whole changes a tick: a fade misses its color by up to half a level a tick (a fade
                    // of ten ticks from 166 to 61 changes by 11 a tick and ends at 56)
                    double stream = glow * Math.Exp(-trail / tau), slack = 2 + 0.5 * trail / DeviceProgram.TickSeconds;
                    if (stream < 0.012) stream = 0;
                    prog.Evaluate(prog.PeriodSeconds - 1e-6, 0, px, 0);
                    if (Math.Abs(px[2] - stream * 255) > slack)
                        Fail(tag, "the device's tail ends at " + px[2] + " of 255 as the next head comes, the stream's at " + Inv(Math.Round(stream * 255)));
                }
            }
        }

        // Fan speed asks the stack for the full frame rate only while its layer shows the turning pattern: in a gauge's
        // display it asks for a gauge's 20 (MaxFps was 60 for every layer of it)
        foreach (string display in new[] { "spin", "fill", "color" })
        {
            var d = new DeviceDesign(); d.Mode = RenderMode.Software;
            var fan = new Layer(); fan.EffectId = "fanSpeed"; fan.Params["display"] = display; d.Layers.Add(fan);
            var comp = new Compositor(ReferenceMachine.Keyboard.WithLeds(ReferenceMachine.Keyboard.CopyLeds()), EffectRegistry.Get);
            comp.SetDesign(d);
            comp.Render(0); comp.Render(0.05);
            double hint = comp.MaxFpsHint, want = display == "spin" ? AppSettings.FpsMax : 20;
            if (hint != want) Fail("fanSpeed [" + display + "]", "the stack asks for " + Inv(hint) + " frames a second (want " + Inv(want) + ")");
        }

        // IBurstAnimation is a layer's own frame rate, used by animated effects too (Key indicators, the level meter,
        // Fan speed): the compositor's comments called every such layer static
        {
            int animated = 0;
            foreach (IEffect fx in EffectRegistry.All) if (fx is IBurstAnimation && (fx.Caps & EffectCaps.Static) == 0) animated++;
            string comp = System.IO.File.ReadAllText(System.IO.Path.Combine(Facts().Root, @"src\Engine\Render\Compositor.cs"), System.Text.Encoding.UTF8);
            if (animated > 0 && (comp.IndexOf("static layer's burst", StringComparison.Ordinal) >= 0 || comp.IndexOf("A static layer of the stack moves", StringComparison.Ordinal) >= 0))
                Fail("burst words", animated + " animated effects ask for frames of their own (IBurstAnimation), and Compositor.cs still calls such a layer static");
        }

        // the indicator effect's name is as wide as what it shows - the sound's and the microphone's mute, the touchpad,
        // the Fn lock and the performance mode as well as the lock keys (it was "Lock key indicators")
        {
            IEffect ind = EffectRegistry.Get("lockKeys");
            if (ind == null || ind.Name.IndexOf("lock", StringComparison.OrdinalIgnoreCase) >= 0)
                Fail("lockKeys", "its name is \"" + (ind == null ? "?" : ind.Name) + "\": it names the lock keys alone");
        }

        // Car welcome's Segments help says what 1 and 2 do (Render builds up in that many chunks from 1 on; it named 3
        // and up only) - and 1 does draw other pictures than smooth
        {
            IEffect fx = EffectRegistry.Get("carWelcome");
            Says("carWelcome", SpecOf(fx, "segments").Description, "1 or more = in that many chunks");
            RenderContext smooth = Ctx(fx, ReferenceMachine.Bar, With(new Dictionary<string, object>(), "segments", 0.0));
            RenderContext one = Ctx(fx, ReferenceMachine.Bar, With(new Dictionary<string, object>(), "segments", 1.0));
            int worst = 0;
            for (int f = 0; f < 30 * 12; f++)
            {
                Step(fx, smooth, f); Step(fx, one, f);
                for (int i = 0; i < one.Rgb.Length; i++) worst = Math.Max(worst, Math.Abs(one.Rgb[i] - smooth.Rgb[i]));
            }
            if (worst == 0) Fail("carWelcome [segments 1]", "one segment draws the very pictures of a smooth build-up: the setting does nothing");
        }

        // Cascade's colors go by run, not by row - and its help says so: with red and blue on the reference keyboard no
        // frame shows a red row beside a blue one, and both runs come (the help said the rows took the colors in turn)
        {
            IEffect fx = EffectRegistry.Get("cascade");
            Says("cascade", SpecOf(fx, "colors").Description, "Each run of the front takes the next color");
            RenderContext ctx = Ctx(fx, ReferenceMachine.Keyboard, With(new Dictionary<string, object>(), "colors", new List<object> { "#ff0000", "#0000ff" }));
            int mixed = 0; bool red = false, blue = false;
            for (int f = 0; f < 30 * 10; f++)
            {
                Step(fx, ctx, f);
                bool r = false, b = false;
                for (int i = 0; i < ctx.Rgb.Length; i += 3) { if (ctx.Rgb[i] > 40) r = true; if (ctx.Rgb[i + 2] > 40) b = true; }
                if (r && b) mixed++;
                red |= r; blue |= b;
            }
            if (mixed > 0 || !red || !blue) Fail("cascade [two colors]", mixed + " frames in 10 s show both colors at once (" + (red ? "" : "no red ") + (blue ? "" : "no blue ") + "run)");
        }

        // EffectCaps.Hardware means what its comment says: the device plays the effect by itself - every effect with
        // the flag is an in-device program (IHardwareEffect) or a key reaction (IReactiveEffect)
        foreach (IEffect fx in EffectRegistry.All)
            if ((fx.Caps & EffectCaps.Hardware) != 0 && !(fx is IHardwareEffect) && !(fx is IReactiveEffect))
                Fail(fx.Id, "has EffectCaps.Hardware but is neither an in-device program (IHardwareEffect) nor a key reaction (IReactiveEffect)");

        // Snake's comment says what its walk does: a cell claimed twice shows the segment nearest the head (it said "keeps
        // the brighter value", which the walk from the tail does not do)
        foreach (KeyValuePair<string, string> src in Facts().Sources)
            if (src.Key == "SnakeEffect.cs" && src.Value.IndexOf("keeps the brighter value", StringComparison.Ordinal) >= 0)
                Fail("snake", "SnakeEffect.cs says a cell claimed twice keeps the brighter value: the segment nearest the head wins");

        // Snake's head rises from its body's light where it comes onto its own body: with its
        // defaults, over a minute at 60 frames a second, no channel of a LED of the reference keyboard, bar or logo moves by
        // more than 120 levels from one frame to the next. The head rose from nothing there, so the cell went dark at the
        // step's start - counted: 22 such drops on the keyboard and 142 on the bar, each with the head stepping onto
        // its own body (on the bar at every step of a turn back over it), and on the logo, a board of two cells, a saw-tooth
        // three times a second
        {
            IEffect snake = EffectRegistry.Get("snake");
            foreach (ZoneInfo z in new[] { ReferenceMachine.Keyboard, ReferenceMachine.Bar, ReferenceMachine.Logo })
            {
                RenderContext ctx = Ctx(snake, z);
                var prev = new byte[ctx.Rgb.Length];
                int jumps = 0, worst = 0;
                for (int f = 0; f <= 60 * 60; f++)
                {
                    StepAt(snake, ctx, f / 60.0, f == 0 ? 0 : 1 / 60.0);
                    if (f > 0) for (int i = 0; i < ctx.Rgb.Length; i++) { int d = Math.Abs(ctx.Rgb[i] - prev[i]); if (d > 120) jumps++; if (d > worst) worst = d; }
                    Array.Copy(ctx.Rgb, prev, prev.Length);
                }
                if (jumps > 0) Fail("snake [" + z.Id + "]", jumps + " channels of a LED move by more than 120 levels from one frame to the next in a minute (the most " + worst + "): the head starts from nothing where it comes onto its own body");
            }
        }

        // A layer's summary reads its parameters with their defaults, as the effect does (a Scrolling text layer without
        // its "text" showed empty quotes), and is one text with its values (no "+ \" (\" +" beside a name)
        {
            var text = new Layer(); text.EffectId = "textScroll";
            var stat = new Layer(); stat.EffectId = "static";
            var gone = new Layer(); gone.EffectId = "noSuchEffect";
            string sText = EffectRegistry.Summarize(text), sStat = EffectRegistry.Summarize(stat), sGone = EffectRegistry.Summarize(gone);
            string wantText = EffectRegistry.Get("textScroll").Name + " \"" + (string)SpecOf(EffectRegistry.Get("textScroll"), "text").Default + "\"";
            string wantStat = EffectRegistry.Get("static").Name + " " + (string)SpecOf(EffectRegistry.Get("static"), "color").Default;
            if (EffectRegistry.NameTranslator == null && (sText != wantText || sStat != wantStat || sGone != "Unknown effect (noSuchEffect)"))
                Fail("summaries", "\"" + sText + "\", \"" + sStat + "\", \"" + sGone + "\" (want \"" + wantText + "\", \"" + wantStat + "\", \"Unknown effect (noSuchEffect)\")");
            string reg = System.IO.File.ReadAllText(System.IO.Path.Combine(Facts().Root, @"src\Engine\Effects\EffectRegistry.cs"), System.Text.Encoding.UTF8);
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(reg, "\\+\\s*\" [(“]\""))
                Fail("summaries", "EffectRegistry.cs joins a text to a value by hand: " + m.Value);
        }

        Console.WriteLine("Effect findings, the second part: " + (_fail == before ? "ok" : (_fail - before) + " failed"));
    }

    static void Fail(string tag, string message)
    {
        _fail++;
        Console.WriteLine("FAIL  " + tag + "  ->  " + message);
    }

    /// <summary>
    /// A number of a check's text as every Windows writes it (the invariant culture): joined to a text
    /// as it is, a double took the system's culture - "0,5" on a Turkish Windows (the loop self-test's CultureTextTests
    /// reads this self-test's IL for one that is not).
    /// </summary>
    static string Inv(double v) { return v.ToString(CultureInfo.InvariantCulture); }

    /// <summary>
    /// The invariant culture, for a number written with a format of its own: eleven checks each kept
    /// a local "inv" for it - and two more, PlacedStripTests' and AuditEffectTests', which
    /// came the same day and were left out.
    /// </summary>
    static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
}
