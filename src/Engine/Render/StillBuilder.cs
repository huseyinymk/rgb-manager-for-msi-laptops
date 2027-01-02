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
    /// Turns a compositor's layer stack into the still picture of its zone (StillZone; docs/guides/light-drivers.md, section 6):
    /// for every LED the topmost layer that shows (Compositor.ActiveLayers) covering it decides - an exact hardware
    /// effect (or, with allowApprox, a software effect's in-device approximation) makes it a program LED, a reactive
    /// effect a reactive key, anything else leaves the static color of EvaluateStatic. Brightness and color correction
    /// are applied to every color, each rounded down as the frames have them (ChannelGain). The generic half of what
    /// HardwareCompiler.CompileDevice did once: the program slots, the table layout and the memory of a controller
    /// are the driver's business (a driver gives the programs slots in the order they are listed here, as long as it has
    /// room).
    /// A layer's opacity counts: a program plays at the layer's opacity over black - what the frames
    /// show of it over nothing -, and a reactive key's press color is its still color plus the press's step from the rest
    /// color at that opacity - the mix with what lies under it, exact while that stands still. The mixes the memory cannot
    /// hold make Compositor.IsExactHardware false, so Auto streams them; Hardware mode plays this form of them, and the
    /// compositor's HardwareSimulation shows it. (Until then the opacity was looked at only to leave out a layer of 0, and
    /// a half-opaque Breathing over red played at full with no red.) Only the programs a LED plays are listed, and
    /// an effect that throws here is reported through the compositor (Compositor.NoteError).
    /// Call it on the thread that owns the compositor - the render thread for the loop's own, any thread for a compositor
    /// of its own (RenderLoop.SetLeaveBehind), Stop's once the render thread has ended (LeaveDevices) - it takes the
    /// compositor's lock, and the compositor keeps the still picture it makes (EvaluateStatic) and an error it meets. Not
    /// allocation-free - call only when a design, a brightness or a mode changed.
    /// </summary>
    public static class StillBuilder
    {
        /// <summary>The still picture of a zone that the device plays by itself. gain: the part of the color correction its controller leaves to do here (RenderLoop.GainHere); dimmer has the whole of it.</summary>
        public static StillZone Build(Compositor c, Dimmer dimmer, ChannelGain gain, bool allowApprox)
        {
            if (c == null) throw new ArgumentNullException("c");
            LedPoint[] leds = c.Leds;
            int n = leds.Length;
            var z = new StillZone();
            z.Zone = c.Zone;
            z.Leds = new StillLed[n];

            // the stack's colors at T = 0, before the brightness: the static colors, and what a key reaction's press is
            // worked out over
            var stat = new byte[n * 3];
            c.EvaluateStatic(stat);
            // brightness, then color correction, as the frames have them (Dimmer, ChannelGain.Scale:
            // Math.Round here, twice, put a color one step apart from the same color streamed)
            var qc = new[] { gain.QOf(0), gain.QOf(1), gain.QOf(2) };

            var programs = new List<DeviceProgram>();   // compiled, in stack order; the ones no LED plays are left out below
            var program = new int[n];          // index into programs per LED, -1 = none
            var reactive = new bool[n];
            var press = new byte[n * 3];       // a reactive key's press color, before the brightness
            var reactMs = new int[n];
            for (int i = 0; i < n; i++) program[i] = -1;
            ProgramLimits limits = EffectSupport.LimitsOf(c.Zone);

            // only the layers that render: enabled, their triggers active, not buried under an opaque cover
            IList<Layer> layers = c.ActiveLayers;
            for (int li = 0; li < layers.Count; li++)
            {
                Layer layer = layers[li];
                if (layer == null) continue;
                // the opacity the frames draw it with: one they leave out (0) owns nothing here either
                int q = c.OpacityQOf(layer);
                if (q <= 0) continue;
                IEffect fx = c.EffectOf(layer);
                if (fx == null) continue;   // unresolved layers were skipped by the compositor as well
                var prm = new EffectParams(EffectParams.WithDefaults(layer.Params, fx.Params));
                // a layer that is not part of the still picture (a volume meter that shows only while the volume is
                // turned) owns nothing here: what the device plays under it keeps playing
                var selfShowing = fx as ISelfShowing;
                if (selfShowing != null)
                {
                    bool there = true;
                    try { there = selfShowing.ShowsWhenStill(prm); } catch { }
                    if (!there) continue;
                }

                int[] mask = c.MaskIndicesOf(layer);
                int pi = -1;
                bool isStatic = (fx.Caps & EffectCaps.Static) != 0;
                IHardwareEffect hw = fx as IHardwareEffect;
                IHardwareApproximation ap = fx as IHardwareApproximation;
                IReactiveEffect re = fx as IReactiveEffect;
                bool exact = hw != null && (fx.Caps & EffectCaps.Hardware) != 0;
                byte[] layerPress = null; int layerPressMs = 0;   // the press color of every LED, before the brightness
                if (re != null)
                {
                    try
                    {
                        layerPress = new byte[n * 3];
                        var perKey = re as IReactivePerKey;
                        if (perKey != null) perKey.ReactiveColors(prm, leds, layerPress);
                        else
                        {
                            int[] rc = re.ReactiveColor(prm);
                            for (int i = 0; i < n; i++) { layerPress[i * 3] = EffectSupport.ClampByte(rc[0]); layerPress[i * 3 + 1] = EffectSupport.ClampByte(rc[1]); layerPress[i * 3 + 2] = EffectSupport.ClampByte(rc[2]); }
                        }
                        // the press over what lies under the key, as the frames mix it: the still color - the rest
                        // color mixed in at the layer's opacity (or added) - plus the press's step from the rest color at that
                        // opacity. A key reaction at full opacity over nothing it adds to gets its press color as it is
                        byte[] rest = OwnStill(c, fx, prm, mask);
                        for (int i = 0; i < layerPress.Length; i++)
                        {
                            int v = stat[i] + (((layerPress[i] - rest[i]) * q) >> 8);
                            layerPress[i] = (byte)(v < 0 ? 0 : (v > 255 ? 255 : v));
                        }
                        layerPressMs = limits.ClampReactiveMs(re.ReactiveMs(prm));   // within the device's key-reaction range
                    }
                    catch (Exception ex)
                    {
                        // the keys keep their still colors: said, not swallowed
                        c.NoteError(fx.Id + " key reaction: " + ex.Message);
                        layerPress = null;
                    }
                }
                else if (!isStatic && (exact || (allowApprox && ap != null)))
                {
                    try
                    {
                        DeviceProgram prog = exact ? hw.Compile(prm, leds, c.Zone, limits) : ap.Approximate(prm, leds, c.Zone, limits);
                        if (prog != null)
                        {
                            prog.FitTo(limits);   // what the device can hold (its steps, its wave): the previews fit it the same way
                            ScaleProgram(prog, q, dimmer, qc);
                            prog.Compile();
                            programs.Add(prog);
                            pi = programs.Count - 1;
                        }
                    }
                    catch (Exception ex)
                    {
                        // treated as static (its Render output is already part of the static colors).
                        // Said: the device shows the layer's first picture in place of its animation, and that was nowhere
                        c.NoteError(fx.Id + (exact ? " program: " : " approximation: ") + ex.Message);
                        pi = -1;
                    }
                }

                // a layer covering a LED owns it (topmost wins: later layers overwrite)
                bool isReactive = layerPress != null;
                if (mask == null) { for (int i = 0; i < n; i++) Own(i, pi, isReactive, layerPress, layerPressMs, program, reactive, press, reactMs); }
                else { for (int m = 0; m < mask.Length; m++) Own(mask[m], pi, isReactive, layerPress, layerPressMs, program, reactive, press, reactMs); }
            }

            // only the programs a LED plays, in their order: a layer whose every LED a layer above it
            // took (a half-opaque color over it, a cover over its keys) made one all the same - and a driver gives the listed
            // programs its slots in their order (light-drivers.md, section 6): an unused one took a slot a played one could
            // need, and was written into the device for nothing
            var used = new bool[programs.Count];
            for (int i = 0; i < n; i++) if (program[i] >= 0) used[program[i]] = true;
            var listed = new int[programs.Count];
            for (int p = 0; p < programs.Count; p++)
            {
                listed[p] = used[p] ? z.Programs.Count : -1;
                if (used[p]) z.Programs.Add(programs[p]);
            }

            for (int i = 0; i < n; i++)
            {
                StillLed s;
                int o = i * 3;
                s.R = stat[o]; s.G = stat[o + 1]; s.B = stat[o + 2];
                Out(ref s.R, ref s.G, ref s.B, dimmer, qc);
                s.PR = press[o]; s.PG = press[o + 1]; s.PB = press[o + 2];
                Out(ref s.PR, ref s.PG, ref s.PB, dimmer, qc);
                s.PressMs = reactMs[i];
                s.Program = program[i] >= 0 ? listed[program[i]] : -1;
                s.Kind = reactive[i] ? StillKind.Reactive : (s.Program >= 0 ? StillKind.Program : StillKind.Static);
                z.Leds[i] = s;
            }
            return z;
        }

        /// <summary>The still picture of a zone that is streamed or off: every LED static black, no programs.</summary>
        public static StillZone Dark(ZoneInfo zone)
        {
            var z = new StillZone();
            z.Zone = zone;
            z.Leds = new StillLed[zone != null ? zone.Leds.Length : 0];
            return z;
        }

        static void Own(int i, int pi, bool isReactive, byte[] layerPress, int layerPressMs, int[] program, bool[] reactive, byte[] press, int[] reactMs)
        {
            program[i] = pi;
            reactive[i] = isReactive;
            if (isReactive)
            {
                press[i * 3] = layerPress[i * 3]; press[i * 3 + 1] = layerPress[i * 3 + 1]; press[i * 3 + 2] = layerPress[i * 3 + 2];
                reactMs[i] = layerPressMs;
            }
        }

        /// <summary>
        /// A layer's own picture at T = 0 - a key reaction's rest colors -, rendered on a context of its
        /// own: no key input, a fresh state (the compositor's state of the layer is left as it is).
        /// </summary>
        static byte[] OwnStill(Compositor c, IEffect fx, EffectParams prm, int[] mask)
        {
            var ctx = new RenderContext();
            ctx.Leds = c.Leds; ctx.Rgb = new byte[c.Leds.Length * 3]; ctx.Zone = c.Zone;
            ctx.State = new EffectState(); ctx.Params = prm; ctx.Mask = mask;   // T and Dt 0: the still evaluation
            fx.Render(ctx);
            return ctx.Rgb;
        }

        /// <summary>
        /// A program's colors at the layer's opacity over black (qo), the brightness and the color correction
        /// (qc, per channel, in 256ths) - one after the other, as the frames apply them.
        /// </summary>
        static void ScaleProgram(DeviceProgram p, int qo, Dimmer dimmer, int[] qc)
        {
            byte r = ChannelGain.Scale(p.StartR, qo), g = ChannelGain.Scale(p.StartG, qo), b = ChannelGain.Scale(p.StartB, qo);
            Out(ref r, ref g, ref b, dimmer, qc);
            p.StartR = r; p.StartG = g; p.StartB = b;
            if (p.Steps != null)
                foreach (ProgramStep s in p.Steps)
                {
                    r = ChannelGain.Scale(s.R, qo); g = ChannelGain.Scale(s.G, qo); b = ChannelGain.Scale(s.B, qo);
                    Out(ref r, ref g, ref b, dimmer, qc);
                    s.R = r; s.G = g; s.B = b;
                }
            p.Invalidate();
        }

        /// <summary>A color at the brightness, then through the color correction (qc): the stream's two steps (RenderLoop.AppendZone).</summary>
        static void Out(ref byte r, ref byte g, ref byte b, Dimmer dimmer, int[] qc)
        {
            dimmer.Apply(ref r, ref g, ref b);
            r = ChannelGain.Scale(r, qc[0]); g = ChannelGain.Scale(g, qc[1]); b = ChannelGain.Scale(b, qc[2]);
        }
    }
}
