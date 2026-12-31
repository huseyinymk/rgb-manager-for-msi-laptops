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

using System.Collections.Generic;
using RgbManagerForMsiLaptops.Core;
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.Packages.SteelSeries
{
    /// <summary>
    /// Turns a still description (what the engine wants a controller to play by itself) into the state a
    /// SteelSeries controller's memory holds: a color table and the 0x0B programs it refers to (the SteelSeries
    /// half of what HardwareCompiler did once; the engine's half is StillBuilder).
    ///
    /// Program slots: the programs of the description get slots 1..18 in the order they are listed - zone after
    /// zone, in each zone the order of its layers. The ALC lists the bar before the logo, so the bar's programs
    /// come first and the logo's continue. A program that finds no free slot is not
    /// written: its LEDs show their static color instead (SsProtocol.MaxProgramSlots).
    ///
    /// Pure functions. The programs of the description are used as they are (their slot is set here), so a still
    /// description is compiled once - the engine builds a new one for every compile.
    /// </summary>
    public static class SteelSeriesCompiler
    {
        /// <summary>
        /// The keyboard controller's table: a record for every id of its packets - the 113 ids of the four regions, and the
        /// lights no region has (SsProtocol.KeyboardTable; withBar: its light bar's and lid logo's) -, in their order. A LED of
        /// the description gives its id's record - static color, program slot or key reaction (mode 8) -, every other id is
        /// static black.
        /// </summary>
        public static HardwareState CompileKeyboard(StillDescription still, bool withBar)
        {
            var state = new HardwareState();
            if (still == null) still = new StillDescription();
            int[][] slots = AssignSlots(still, state);

            // LED id -> (zone, LED index); a later LED with the same id wins, like the compositor's own index
            var zoneOf = new Dictionary<int, int>();
            var ledOf = new Dictionary<int, int>();
            for (int z = 0; z < still.Zones.Count; z++)
            {
                StillZone sz = still.Zones[z];
                if (sz == null || sz.Zone == null || sz.Leds == null) continue;
                LedPoint[] leds = sz.Zone.Leds;
                for (int i = 0; i < leds.Length && i < sz.Leds.Length; i++) { zoneOf[leds[i].Id] = z; ledOf[leds[i].Id] = i; }
            }

            state.Table = SsProtocol.KeyboardTable(withBar, ledOf.Keys);
            byte[] ids = SsProtocol.Flatten(state.Table);
            for (int k = 0; k < ids.Length; k++)
            {
                byte id = ids[k];
                int z, i;
                if (!zoneOf.TryGetValue(id, out z)) { state.Records.Add(ColorRecord.Static(id, 0, 0, 0)); continue; }
                i = ledOf[id];
                StillLed s = still.Zones[z].Leds[i];
                if (s.Kind == StillKind.Reactive)
                    state.Records.Add(ColorRecord.Reactive(id, s.R, s.G, s.B, s.PR, s.PG, s.PB, s.PressMs));
                else
                {
                    int slot = SlotOf(slots, z, s);
                    state.Records.Add(slot > 0 ? ColorRecord.Program(id, (byte)slot) : ColorRecord.Static(id, s.R, s.G, s.B));
                }
            }
            if (still.Standby) KeepAliveInStandby(state);
            return state;
        }

        /// <summary>
        /// A bar controller's table: a record for each of its lights (the reference machine's: 53, index 0 = logo, 1..52 = bar),
        /// static black where no LED of the description lands. The ALC has no key reaction: a reactive LED keeps its resting color.
        /// </summary>
        public static HardwareState CompileAlc(StillDescription still, int total)
        {
            var state = new HardwareState();
            state.AlcLights = total;
            var recs = new ColorRecord[total];
            for (int i = 0; i < total; i++) recs[i] = ColorRecord.Static((byte)i, 0, 0, 0);
            if (still != null)
            {
                int[][] slots = AssignSlots(still, state);
                for (int z = 0; z < still.Zones.Count; z++)
                {
                    StillZone sz = still.Zones[z];
                    if (sz == null || sz.Zone == null || sz.Leds == null) continue;
                    LedPoint[] leds = sz.Zone.Leds;
                    for (int li = 0; li < leds.Length && li < sz.Leds.Length; li++)
                    {
                        int index = leds[li].Id;
                        if (index < 0 || index >= total) continue;
                        StillLed s = sz.Leds[li];
                        int slot = s.Kind == StillKind.Program ? SlotOf(slots, z, s) : 0;
                        recs[index] = slot > 0 ? ColorRecord.Program((byte)index, (byte)slot) : ColorRecord.Static((byte)index, s.R, s.G, s.B);
                    }
                }
            }
            state.Records.AddRange(recs);
            if (still != null && still.Standby) KeepAliveInStandby(state);
            return state;
        }

        /// <summary>
        /// Gives the programs of the description their slots (1.. in order, up to the 18 a controller holds) and adds
        /// them to the state; returns, per zone, the slot of each of its programs (0 = it found no free slot).
        /// </summary>
        static int[][] AssignSlots(StillDescription still, HardwareState state)
        {
            var slots = new int[still.Zones.Count][];
            int next = 1;
            for (int z = 0; z < still.Zones.Count; z++)
            {
                StillZone sz = still.Zones[z];
                int n = sz != null && sz.Programs != null ? sz.Programs.Count : 0;
                slots[z] = new int[n];
                for (int p = 0; p < n; p++)
                {
                    DeviceProgram prog = sz.Programs[p];
                    if (prog == null || next > SsProtocol.MaxProgramSlots) continue;
                    prog.Slot = (byte)next;
                    state.Programs.Add(prog);
                    slots[z][p] = next++;
                }
            }
            return slots;
        }

        static int SlotOf(int[][] slots, int zone, StillLed s)
        {
            if (s.Kind != StillKind.Program) return 0;
            int[] zs = slots[zone];
            return s.Program >= 0 && s.Program < zs.Length ? zs[s.Program] : 0;
        }

        /// <summary>
        /// The display is off (Modern Standby on the GE68): the controllers show a program's start color and let a
        /// static color table go dark, so static colors become hold programs and every loop ends on its brightest step.
        /// </summary>
        static void KeepAliveInStandby(HardwareState state)
        {
            KeepStaticAlive(state);
            EndOnBrightest(state);
        }

        /// <summary>
        /// Gives the slots above the state's highest program, up to usedBefore (the slot count of the previous state),
        /// a black hold program. A dark table alone leaves the previously stored programs in the controller's memory;
        /// at power-on the firmware runs its programs before the table settles, and the old animation showed for
        /// a moment. Black programs in the slots the last design used make that moment dark as well.
        /// </summary>
        public static void FillUnusedSlots(HardwareState state, int usedBefore)
        {
            if (state == null) return;
            if (usedBefore > SsProtocol.MaxProgramSlots) usedBefore = SsProtocol.MaxProgramSlots;
            int highest = 0;
            foreach (DeviceProgram p in state.Programs) if (p != null && p.Slot > highest) highest = p.Slot;
            for (int s = highest + 1; s <= usedBefore; s++) state.Programs.Add(HoldProgram((byte)s, 0, 0, 0));
        }

        /// <summary>
        /// Rotates every looping program of the state so that its brightest step comes last - which, after the
        /// program's seam fix, makes that color its START color. On the GE68 a display-off is a Modern Standby entry
        /// (Kernel-Power event 506), and in standby the ALC shows each program's start color instead of running it:
        /// hold programs and bright color cycles stayed lit, a breathing program showed its 6 % floor
        /// - "lit for an instant, then dark". Rotating the loop only shifts its phase while the device is
        /// awake. (A key reaction is no program: a mode 8 record carries its press color and time itself, slot 0.)
        /// </summary>
        static void EndOnBrightest(HardwareState state)
        {
            if (state == null || state.Programs == null) return;
            foreach (DeviceProgram p in state.Programs)
            {
                if (p == null || p.Steps == null || p.Steps.Count < 2) continue;
                int best = 0, bestLum = -1;
                for (int i = 0; i < p.Steps.Count; i++)
                {
                    ProgramStep s = p.Steps[i];
                    int lum = 2 * s.R + 3 * s.G + s.B;
                    if (lum > bestLum) { bestLum = lum; best = i; }
                }
                if (best == p.Steps.Count - 1) continue;
                var rotated = new List<ProgramStep>(p.Steps.Count);
                for (int i = 1; i <= p.Steps.Count; i++) rotated.Add(p.Steps[(best + i) % p.Steps.Count]);
                p.Steps = rotated;
                ProgramStep last = rotated[rotated.Count - 1];
                p.StartR = last.R; p.StartG = last.G; p.StartB = last.B;
                p.Invalidate();
            }
        }

        /// <summary>
        /// Rewrites every static, non-black record as a reference to a constant-color hold PROGRAM (one shared program
        /// per distinct color). In Modern Standby the controller shows a program's start color while a static color
        /// table goes dark (through a screen-off an animated bar stays lit and a static bar goes
        /// dark; hold programs keep the bar and the logo lit). Colors beyond the 18 program slots stay
        /// static (they simply go dark in standby); black stays static (nothing to keep lit).
        /// </summary>
        static void KeepStaticAlive(HardwareState state)
        {
            if (state == null || state.Records == null) return;
            var used = new bool[SsProtocol.MaxProgramSlots + 1];
            foreach (DeviceProgram p in state.Programs) if (p != null && p.Slot >= 1 && p.Slot <= SsProtocol.MaxProgramSlots) used[p.Slot] = true;
            var slotOfColor = new Dictionary<int, int>();
            for (int i = 0; i < state.Records.Count; i++)
            {
                ColorRecord r = state.Records[i];
                if (r.Mode != SsProtocol.RecordModeStatic) continue;
                if (r.R == 0 && r.G == 0 && r.B == 0) continue;
                int key = (r.R << 16) | (r.G << 8) | r.B;
                int slot;
                if (!slotOfColor.TryGetValue(key, out slot))
                {
                    slot = 0;
                    for (int s = 1; s <= SsProtocol.MaxProgramSlots; s++) if (!used[s]) { slot = s; break; }
                    if (slot == 0) continue;   // no free program slot: this color stays static
                    used[slot] = true;
                    slotOfColor[key] = slot;
                    state.Programs.Add(HoldProgram((byte)slot, r.R, r.G, r.B));
                }
                state.Records[i] = ColorRecord.Program(r.Index, (byte)slot);
            }
        }

        /// <summary>
        /// A 0x0B program that holds one color: a single zero-delta step, so the LED shows a constant color but the
        /// controller's program engine keeps running (and, unlike a static table, keeps the LED lit in standby).
        /// </summary>
        static DeviceProgram HoldProgram(byte slot, byte r, byte g, byte b)
        {
            var p = new DeviceProgram();
            p.Slot = slot;
            p.StartR = r; p.StartG = g; p.StartB = b;
            p.Steps.Add(new ProgramStep(r, g, b, 13 * DeviceProgram.TickUnits));   // 2 s (13 ticks), no color change; one step keeps the packet non-empty (the engine's name, not SsProtocol's alias)
            p.Wave = new WaveSettings();                                                // wave off
            return p;
        }

        /// <summary>Structural comparison of two states: the same records (order and content) and the same program packets. Version is ignored.</summary>
        public static bool StateEquals(HardwareState a, HardwareState b)
        {
            if (ReferenceEquals(a, b)) return true;
            if (a == null || b == null) return false;
            List<ColorRecord> ra = a.Records, rb = b.Records;
            int na = ra == null ? 0 : ra.Count, nb = rb == null ? 0 : rb.Count;
            if (na != nb) return false;
            for (int i = 0; i < na; i++) if (!ra[i].SameAs(rb[i])) return false;
            List<DeviceProgram> pa = a.Programs, pb = b.Programs;
            int ma = pa == null ? 0 : pa.Count, mb = pb == null ? 0 : pb.Count;
            if (ma != mb) return false;
            for (int i = 0; i < ma; i++)
            {
                DeviceProgram x = pa[i], y = pb[i];
                if (ReferenceEquals(x, y)) continue;
                if (x == null || y == null) return false;
                byte[] px, py;
                try { px = SsProtocol.BuildProgramPacket(x); py = SsProtocol.BuildProgramPacket(y); }
                catch { return false; }
                if (!Bytes.Same(px, py)) return false;   // the one byte comparison (it was SsProtocol.SameBytes)
            }
            return true;
        }
    }
}
