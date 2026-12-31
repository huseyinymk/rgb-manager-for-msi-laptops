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
using System.Collections.Generic;
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.Packages.SteelSeries
{
    /// <summary>The two SteelSeries controllers of the hub. The ALC drives both the bar and the logo.</summary>
    public enum PhysicalDevice { Klc = 0, Alc = 1 }

    /// <summary>
    /// One 12-byte entry of a 0x0E table packet:
    /// [base R,G,B] [reactive R,G,B] [reactive duration, 2 bytes LE ms] [effect/program id] [mode] [0x00] [key code].
    /// </summary>
    public struct ColorRecord
    {
        public byte Index;      // keyboard: HID usage code; ALC: 0 = logo, 1..52 = bar
        public byte R, G, B;    // base color (static / idle)
        public byte RR, RG, RB; // reactive color (mode 8): the key switches to it when pressed
        public ushort ReactMs;  // reactive duration in ms (100..1000)
        public byte Slot;       // hardware program slot (Mode == 0) or 0
        public byte Mode;       // 1 = static color, 0 = driven by program Slot, 8 = reactive

        public static ColorRecord Static(byte index, byte r, byte g, byte b)
        {
            ColorRecord c; c.Index = index; c.R = r; c.G = g; c.B = b; c.RR = 0; c.RG = 0; c.RB = 0; c.ReactMs = 0; c.Slot = 0; c.Mode = SsProtocol.RecordModeStatic; return c;
        }

        public static ColorRecord Program(byte index, byte slot)
        {
            ColorRecord c; c.Index = index; c.R = 0; c.G = 0; c.B = 0; c.RR = 0; c.RG = 0; c.RB = 0; c.ReactMs = 0; c.Slot = slot; c.Mode = SsProtocol.RecordModeProgram; return c;
        }

        /// <summary>Reactive key (mode 8): idle color r,g,b; on a press the key switches to rr,rg,rb for reactMs milliseconds.</summary>
        public static ColorRecord Reactive(byte index, byte r, byte g, byte b, byte rr, byte rg, byte rb, int reactMs)
        {
            if (reactMs < 0) reactMs = 0; if (reactMs > 0xFFFF) reactMs = 0xFFFF;
            ColorRecord c; c.Index = index; c.R = r; c.G = g; c.B = b; c.RR = rr; c.RG = rg; c.RB = rb; c.ReactMs = (ushort)reactMs; c.Slot = 0; c.Mode = SsProtocol.RecordModeReactive; return c;
        }

        public bool SameAs(ColorRecord o)
        {
            return Index == o.Index && R == o.R && G == o.G && B == o.B && RR == o.RR && RG == o.RG && RB == o.RB && ReactMs == o.ReactMs && Slot == o.Slot && Mode == o.Mode;
        }
    }

    /// <summary>
    /// Every packet the SteelSeries KLC (keyboard) / ALC (bar + logo) controllers understand.
    /// The report sizes are the same on both controllers (FeatureLength / OutputLength below). How they behave, where the code
    /// below does not show it (only written here):
    ///  - byte 3 of a 0x0C frame is the number of records the firmware applies. On the ALC count 1 lights the logo
    ///    alone, each further count one more bar LED, a count above its lights nothing. On the KLC 0x01 lights only the Win
    ///    key, 0x00 nothing; it takes 1 to 110 and reads that many records. The frames carry 102 (FrameRecordsKeyboard), as they always did, and
    ///    the records sent where a keyboard has more: before, they said 102 for every keyboard, and the 103rd LED of
    ///    keyboard-generic stayed dark in a stream (the reference keyboard has 98);
    ///  - a frame is volatile - the Fn+brightness key redraws the stored table and wipes it, so an unchanged frame is
    ///    sent again every few seconds;
    ///  - a 0x0E record of mode 2 darkens its LED (never used); nothing a 0x0E packet writes shows before the 09 commit;
    ///  - the 09 commit writes the controller's flash (never per frame: a static design is written once, after it
    ///    settled) and survives a reboot and the Fn+brightness key;
    ///  - the Fn+brightness key's five hardware levels are the controllers' own brightness, under the colors the app sends.
    ///    "0C 00 LL" (output report) sets the brightness (Brightness; both controllers went to full with FF, from a lower
    ///    level and from off), and "FD 00 01" makes the keyboard controller tell the keys held, at every change, as an
    ///    input report (TellKeys, IsKeyMap, LightKeysHeld) - there Fn with F8 is the code 6C, told at each press. No command reads the
    ///    level: "86" answers zeros at every level;
    ///  - the brightness and the color scale are parts of the profile in the keyboard controller's
    ///    flash: a 09 commit keeps both as they are, a level changed with the key is kept when the key is let go, and
    ///    "0C", "51", "09" and "0D" show the table anew - a frame that stood is gone (SteelSeriesHub.ShowFrameAgain);
    ///  - both controllers multiply every color by a scale of their own, one factor a channel, set with the output
    ///    report "51 00 R G B" (ColorScale), FF FF FF the brightest. Without it a red of 255 is about half as bright on the
    ///    GE68's keyboard as the red the firmware shows on the Fn keys. Nothing reads the scale back. The hub sends it at every
    ///    connect and re-apply;
    ///  - an OUTPUT report with the command 0x0C is the controller's own brightness, 0..255 (Brightness), and a commit keeps
    ///    it in the flash: a scan that ended on 0x01 left the reference machine's bar dark through a power drain and a BIOS
    ///    reset, and the same command with 0x66 (40 %) brought it back (tools/alc-recovery). At 0D a bar is dark, a keyboard
    ///    is not (LeastBarBrightness).
    /// </summary>
    public static class SsProtocol
    {
        public const int FeatureLength = 525;   // report id + 524 payload bytes
        public const int OutputLength = 65;     // report id + 64 payload bytes
        public const int InputLength = 65;      // the keyboard controller's, told after TellKeys: report id + a map of the keys held + zeros (IsKeyMap)
        const int KeyMapLength = 32;            // a bit for each key code

        /// <summary>
        /// The keyboard controller's product ids: 1122 (the reference machine's) and 113A - the GE76 Raider,
        /// the Raider GE68HX 13V and laptops other makers sell on MSI's chassis - and 1167 (KeyboardWithBar). They take the same
        /// commands: 0E tables, 0B programs, the 09 commit and the 0C frame.
        /// </summary>
        static readonly int[] Klcs = { 0x1122, 0x113A, KeyboardWithBar };

        /// <summary>
        /// The controller that is the keyboard's, the light bar's and the lid logo's in one, the Raider 16 Max HX's: its bar and
        /// logo are LEDs of the keyboard like any key, with the codes 8C, the logo, and 8D to 91, the bar's five lights from left
        /// to right. The table is four packets of keys and one of these six, and one frame has all of them. A bar's table is not
        /// for it: the numbers 0 to 54 are keys on this controller.
        /// </summary>
        public const int KeyboardWithBar = 0x1167;
        const byte FirstBarCode = 0x8C, LastBarCode = 0x91;

        public static bool IsKlc(int pid) { return Array.IndexOf(Klcs, pid) >= 0; }

        /// <summary>Its interfaces' paths (HidDevice's alternatives); a laptop has one of them.</summary>
        public static readonly string KeyboardMatch = Paths(Klcs);
        /// <summary>
        /// The bar controllers the hub drives, by product id, with their lights - the indexes of a frame and of the
        /// table. They are one family with one set of commands, the reference machine's: one table, the same programs, commit, scale
        /// and brightness. docs/guides/controllers.md has the laptops. On 1151, 114B and 114D index 0 is the lid's logo, the bar the
        /// rest. The counts are exact: a frame with more records than the controller has lights lights nothing.
        /// </summary>
        static readonly int[,] Alcs =
        {
            { 0x1151, 53 }, { 0x114B, 53 }, { 0x114D, 55 }, { 0x1153, 55 }, { 0x1159, 55 }, { 0x115D, 55 }, { 0x1157, 1 }, { 0x1132, 35 }, { 0x1138, 35 }, { 0x1144, 35 }, { 0x113C, 35 },
            { 0x1134, 30 }, { 0x1139, 30 }, { 0x113E, 30 }, { 0x1145, 30 }, { 0x1146, 29 }, { 0x114F, 29 }, { 0x1130, 26 }, { 0x1124, 24 },
            { 0x1161, 4 }, { 0x115B, 6 }, { 0x1169, 6 }, { 0x115F, 4 }, { 0x1163, 3 }, { 0x1165, 1 }
        };

        /// <summary>The lights of the bar controller with this product id, 0 for none of them.</summary>
        public static int AlcLights(int pid)
        {
            for (int i = 0; i < Alcs.GetLength(0); i++) if (Alcs[i, 0] == pid) return Alcs[i, 1];
            return 0;
        }

        /// <summary>Their interfaces' paths (HidDevice's alternatives); a laptop has one of them.</summary>
        public static readonly string AlcMatch = Paths(AlcIds());

        static int[] AlcIds()
        {
            var ids = new int[Alcs.GetLength(0)];
            for (int i = 0; i < ids.Length; i++) ids[i] = Alcs[i, 0];
            return ids;
        }

        static string Paths(int[] pids)
        {
            return string.Join("|", Array.ConvertAll(pids, pid => "vid_1038&pid_" + pid.ToString("x4", System.Globalization.CultureInfo.InvariantCulture) + "&mi_00"));
        }

        // ---- 0x0C volatile frame ----
        public const byte CmdFrame = 0x0C;
        const byte FrameRecordsKeyboard = 102;   // byte 3 of a keyboard frame: the records the controller reads, the empty ones among them
        public const int MaxFrameRecords = 110;       // the most it takes there: the LEDs its program has room for
        const int MaxFrameSlots = 130;                // the records a frame has room for
        public const byte EmptySlotId = 0xFF;

        // ---- 0x0E table records ----
        public const byte CmdRecords = 0x0E;
        const int MaxRecordsPerPacket = 42;      // (524-4)/12 = 43 would fit
        public const byte RecordModeStatic = 1;
        public const byte RecordModeProgram = 0;
        // mode 8: a key press switches the key to the record's reactive color for its ReactMs - the record carries
        // both colors and the time itself, no program runs
        public const byte RecordModeReactive = 8;
        public const int InterPacketDelayMs = 20;       // >= 14 ms or the next packet is dropped
        public const int CommitDelayMs = 25;            // from the last packet to the commit: without a pause a GE76's bar sometimes ignores the update

        // ---- output report commands ----
        public const byte CmdCommit = 0x09;             // write table + programs to memory and render (~180 ms busy)
        public const byte CmdSave = 0x0D;               // "0D 00 02" - shows the table without keeping it; not required before 09
        public const byte CmdColorScale = 0x51;         // "51 00 R G B": the controller's factor for each channel, 255 = 1 (the notes above)
        const byte CmdTellKeys = 0xFD;                  // "FD 00 01" / "FD 00 00": the keyboard controller tells the keys held, or no longer (the notes above)
        public const int MinColorScale = 64;            // a quarter, the lowest color gain of the app too: a scale never makes a channel dark
        public const int CommitBusyMs = 250;            // do not talk to the device for this long after 09

        // ---- 0x0B hardware effect program ----
        public const byte CmdProgram = 0x0B;
        // a packet's most transitions and its tick of 16 duration units are the engine's program model
        // (DeviceProgram.MaxSteps, TickUnits), used by those names
        /// <summary>
        /// Program slots a controller holds: 18, which it numbers 0 to 17. Tried on the reference machine's keyboard
        /// and bar: 17 and 0 blink as 1 to 16 do, 18 stays dark; and the programs of the GE66's and GE76's controllers take a
        /// slot up to 17. Before, the app kept to 16, the ones counted first. Here they are numbered 1 to 18, 0 being
        /// "no slot": the eighteenth is the controller's 0 (OnTheWire). An animated layer past them shows its static color.
        /// </summary>
        public const int MaxProgramSlots = 18;

        static byte OnTheWire(byte slot) { return slot == MaxProgramSlots ? (byte)0 : slot; }

        /// <summary>
        /// Where the keyboard controllers take the keys to lie, in places of which a letter key is 175 wide: the tables
        /// in their programs (2.37 of the GE66, 2.39 of the GE76) have the first column at 377, the number row at 342 and a numpad's
        /// 7, 8 and 9 at 3075, 3250 and 3425. The reference machine showed the same: of a picture that changes its color
        /// at 1672 and 2984, J was the home row's first key behind the one and the whole numpad behind the other.
        /// </summary>
        public static readonly WaveRuler KeyPlaces = WaveRuler.Keys(290, 80, 175, new WaveRuler.Pad(0x5F, 3075, 0x61, 3425));

        /// <summary>
        /// Where a bar controller takes its lights to lie: in one row, 40 places from one to the next - in the GE76's
        /// program, and on the reference machine, where the user moved the edge of a color with the arrow keys: the bar's
        /// middle is at 1060, its 26.5th light. The GE66's 35 lights are 35 apart in its program; of the others nobody has
        /// looked. The keyboard's places were used for the bars too: a center in a bar's middle lay past its end, and the wave
        /// ran one way instead of two.
        /// </summary>
        public static WaveRuler RowPlaces(int lights) { return WaveRuler.Row(lights == 35 ? 35 : 40); }

        // ---- the bar controllers' indexes ----
        public const int AlcReferenceLights = 53;   // the reference machine's: 0 = the logo, 1..52 = the bar
        const int AlcFirstPacketRecords = 30;       // 53 records go as 30 + 23; 35 go in one packet

        /// <summary>The four fixed packets of a keyboard's table, one a region (42 / 36 / 24 / 11 ids).</summary>
        static readonly byte[][] KeyboardRegions = BuildKeyboardRegions();

        static byte[][] BuildKeyboardRegions()
        {
            var r1 = new List<byte>(); Range(r1, 0x04, 0x27); Range(r1, 0x3A, 0x3F);
            var r2 = new List<byte>(); Range(r2, 0x40, 0x63);
            var r3 = new List<byte>(); Range(r3, 0x29, 0x30); Range(r3, 0x33, 0x39); r3.Add(0x66); Range(r3, 0xE0, 0xE6); r3.Add(0xF0);
            var r4 = new List<byte>(); r4.Add(0x28); r4.Add(0x31); r4.Add(0x32); r4.Add(0x64); Range(r4, 0x87, 0x8B); r4.Add(0x90); r4.Add(0x91);
            return new byte[][] { r1.ToArray(), r2.ToArray(), r3.ToArray(), r4.ToArray() };
        }

        static void Range(List<byte> l, int from, int to) { for (int i = from; i <= to; i++) l.Add((byte)i); }

        public static byte[] Flatten(IEnumerable<byte[]> regions)
        {
            var l = new List<byte>();
            foreach (byte[] r in regions) l.AddRange(r);
            return l.ToArray();
        }

        // ------------------------------------------------------------------ 0x0C

        /// <summary>Allocates an empty 0x0C keyboard frame (all slots 0xFF).</summary>
        public static byte[] NewFrameBuffer()
        {
            var buf = new byte[FeatureLength];
            buf[1] = CmdFrame;
            buf[3] = FrameRecordsKeyboard;
            for (int i = 0; i < MaxFrameSlots; i++) buf[5 + i * 4] = EmptySlotId;
            return buf;
        }

        /// <summary>
        /// Fills an existing frame buffer in place (no allocation on the render path).
        /// ids must be unique — the firmware keeps the FIRST record of a duplicated id.
        /// rgb is a flat array (r,g,b per id). count &lt;= MaxFrameRecords: the rest is left out.
        /// </summary>
        public static void FillFrame(byte[] buf, byte[] ids, byte[] rgb, int count)
        {
            if (buf == null || buf.Length != FeatureLength) throw new ArgumentException("frame buffer must be 525 bytes");
            int n = Math.Min(count, MaxFrameRecords);
            buf[0] = 0; buf[1] = CmdFrame; buf[2] = 0; buf[3] = (byte)Math.Max(n, FrameRecordsKeyboard); buf[4] = 0;
            if (n < 0) n = 0;   // a negative count emptied "slot -1": byte 1, the command byte
            for (int i = 0; i < n; i++)
            {
                int o = 5 + i * 4;
                buf[o] = ids[i];
                buf[o + 1] = rgb[i * 3];
                buf[o + 2] = rgb[i * 3 + 1];
                buf[o + 3] = rgb[i * 3 + 2];
            }
            for (int i = n; i < MaxFrameSlots; i++) buf[5 + i * 4] = EmptySlotId;
        }

        /// <summary>The most records a bar controller's frame has, the largest one's (the reference machine's rejects a count above its 53: a device sends at most its own).</summary>
        const int AlcFrameMaxRecords = 55;

        /// <summary>
        /// Fills a 0x0C frame for the bar controller (the ALC) in place: byte 3 is the record COUNT, records are
        /// (index, R, G, B) with index 0 = logo and 1..52 = bar, in the same numbering as the 0x0E table. Every
        /// record lights its own LED, the frame is volatile (a 09 commit re-renders the
        /// table and wipes it), 30 frames per second are fine, a count above 53 lights nothing. ids / rgb: count entries.
        /// </summary>
        public static void FillAlcFrame(byte[] buf, byte[] ids, byte[] rgb, int count)
        {
            if (buf == null || buf.Length != FeatureLength) throw new ArgumentException("frame buffer must be 525 bytes");
            if (count > AlcFrameMaxRecords) count = AlcFrameMaxRecords;
            if (count < 0) count = 0;
            buf[0] = 0; buf[1] = CmdFrame; buf[2] = 0; buf[3] = (byte)count; buf[4] = 0;
            for (int i = 0; i < count; i++)
            {
                int o = 5 + i * 4;
                buf[o] = ids[i]; buf[o + 1] = rgb[i * 3]; buf[o + 2] = rgb[i * 3 + 1]; buf[o + 3] = rgb[i * 3 + 2];
            }
            for (int i = 5 + count * 4; i < FeatureLength; i++) buf[i] = 0;
        }

        // ------------------------------------------------------------------ 0x0E

        /// <summary>Builds one 0x0E packet from records[start .. start+count).</summary>
        static byte[] BuildRecordPacket(IList<ColorRecord> records, int start, int count)
        {
            if (count < 1 || count > MaxRecordsPerPacket) throw new ArgumentOutOfRangeException("count", "1..42 records per packet");
            var buf = new byte[FeatureLength];
            buf[1] = CmdRecords;
            buf[3] = (byte)count;
            for (int i = 0; i < count; i++)
            {
                ColorRecord r = records[start + i];
                int o = 5 + i * 12;
                buf[o] = r.R; buf[o + 1] = r.G; buf[o + 2] = r.B;
                buf[o + 3] = r.RR; buf[o + 4] = r.RG; buf[o + 5] = r.RB;
                buf[o + 6] = (byte)(r.ReactMs & 0xFF); buf[o + 7] = (byte)(r.ReactMs >> 8);
                buf[o + 8] = OnTheWire(r.Slot); buf[o + 9] = r.Mode; buf[o + 10] = 0; buf[o + 11] = r.Index;
            }
            return buf;
        }

        /// <summary>Splits an arbitrary record list into packets of at most chunk records.</summary>
        static List<byte[]> BuildRecordPackets(IList<ColorRecord> records, int chunk)
        {
            var list = new List<byte[]>();
            if (chunk < 1 || chunk > MaxRecordsPerPacket) chunk = MaxRecordsPerPacket;
            for (int start = 0; start < records.Count; start += chunk)
                list.Add(BuildRecordPacket(records, start, Math.Min(chunk, records.Count - start)));
            return list;
        }

        /// <summary>
        /// The LED ids a keyboard's table is written with, packet by packet: the four fixed regions, and one packet
        /// more for the lights no region has - the bar and the logo of the one controller that has them beside the keys (withBar:
        /// always its six, so that they go dark with the keys), and any other id the keyboard's package names
        /// (the GT77's Cherry logo, E8). lights: the LED ids to have a record; an id of a region needs none.
        /// </summary>
        public static List<byte[]> KeyboardTable(bool withBar, IEnumerable<int> lights)
        {
            var packets = new List<byte[]>();
            var has = new HashSet<int>();
            foreach (byte[] region in KeyboardRegions)
            {
                byte[] ids = withBar ? Array.FindAll(region, id => id < FirstBarCode || id > LastBarCode) : region;
                packets.Add(ids);
                foreach (byte id in ids) has.Add(id);
            }
            var more = new List<byte>();
            if (withBar) for (int id = FirstBarCode; id <= LastBarCode; id++) { more.Add((byte)id); has.Add(id); }
            foreach (int id in lights) if (id >= 0 && id <= 0xFF && more.Count < MaxRecordsPerPacket && has.Add(id)) more.Add((byte)id);
            if (more.Count > 0) packets.Add(more.ToArray());
            return packets;
        }

        /// <summary>Builds the keyboard's table packets from their ids (KeyboardTable). recordFor must return a record for every id (one that is no physical key can simply be static black).</summary>
        public static List<byte[]> BuildKeyboardTable(Func<byte, ColorRecord> recordFor, IList<byte[]> table)
        {
            var list = new List<byte[]>();
            foreach (byte[] ids in table)
            {
                var recs = new List<ColorRecord>(ids.Length);
                foreach (byte id in ids)
                {
                    ColorRecord r = recordFor(id);
                    r.Index = id;
                    recs.Add(r);
                }
                list.Add(BuildRecordPacket(recs, 0, recs.Count));
            }
            return list;
        }

        /// <summary>A bar controller's table packets from the records of all its lights: in one packet where they fit, else 30 and the rest.</summary>
        public static List<byte[]> BuildAlcTable(IList<ColorRecord> records)
        {
            return BuildRecordPackets(records, records.Count <= MaxRecordsPerPacket ? MaxRecordsPerPacket : AlcFirstPacketRecords);
        }

        // ------------------------------------------------------------------ output reports

        static byte[] BuildOutput(params byte[] payload)
        {
            var buf = new byte[OutputLength];
            for (int i = 0; i < payload.Length && i < OutputLength - 1; i++) buf[1 + i] = payload[i];
            return buf;
        }

        public static byte[] Commit() { return BuildOutput(CmdCommit); }
        public static byte[] Save() { return BuildOutput(CmdSave, 0x00, 0x02); }

        /// <summary>
        /// A controller's own brightness, 0 (dark) to 255, over everything it shows: the light key changes it
        /// (SteelSeriesHub.TakeLightKey), and some bars stay dark without it (AlcDriver). Nothing reads it back.
        /// </summary>
        public static byte[] Brightness(int level) { return BuildOutput(CmdFrame, 0x00, (byte)Math.Max(0, Math.Min(255, level))); }

        /// <summary>The keyboard controller is to tell the keys held, by an input report at every change, or to stop it. Until a power-off; by itself it tells none.</summary>
        public static byte[] TellKeys(bool on) { return BuildOutput(CmdTellKeys, 0x00, (byte)(on ? 1 : 0)); }

        /// <summary>The keyboard controller's codes of the light keys, one after another: a bit of LightKeysHeld each, 0 = this one.</summary>
        const int FirstLightKey = 0x68;
        /// <summary>What each asks for. 6C is the reference machine's Fn with F8, tried there; the others by the controller's program alone.</summary>
        public static readonly LightKeyPress[] LightKeys = { LightKeyPress.Darker, LightKeyPress.Brighter, LightKeyPress.Off, LightKeyPress.On, LightKeyPress.Next };

        static readonly int[] LightSteps = { 255, 191, 128, 64, 0 };   // 100, 75, 50, 25 and 0%

        /// <summary>
        /// The brightness (Brightness) both controllers go to by themselves at a press of the light key: the next step below
        /// the one they have - seen on it, from 57% to 50% and from 23% to 0 -, from dark the highest. -1: not known.
        /// </summary>
        public static int AfterLightKey(LightKeyPress press, int brightness)
        {
            if (press == LightKeyPress.Off) return 0;
            if (press != LightKeyPress.Next) return -1;
            foreach (int step in LightSteps) if (step < brightness) return step;
            return LightSteps[0];
        }

        const int FnKey = 0xF0;

        /// <summary>
        /// An input report of the keyboard controller is a map of the keys held, and nothing else. Not every one is: the
        /// controller's program puts the map into the very memory it takes the app's reports into, and sends it from there
        /// (the GE76's, 8005E28), so a report of the app that arrives in that moment stands where the map was. On the GE68 5 of
        /// about 135 reports were such ones while the user typed over a rainbow - behind the map, where a whole one has zeros,
        /// were the LED ids of the app's own frame -, and a color of one at the light key's place dimmed the lights with nobody at
        /// the key. The codes 01 to 03 are no keys; every report the app sends has one of them, or something behind the map.
        /// </summary>
        public static bool IsKeyMap(byte[] input)
        {
            if (input == null || input.Length != InputLength || input[0] != 0 || (input[1] & 0x0E) != 0) return false;
            for (int i = 1 + KeyMapLength; i < input.Length; i++) if (input[i] != 0) return false;
            return true;
        }

        /// <summary>Fn is held, by a report that is a key map (IsKeyMap).</summary>
        public static bool FnHeld(byte[] map) { return (map[1 + FnKey / 8] & (1 << FnKey % 8)) != 0; }

        /// <summary>
        /// The light keys held, by a report that is a key map (IsKeyMap): a bit for each of LightKeys. With Fn or without:
        /// under Fn Lock F8 alone is the light key, and the controller tells its code without Fn's. Once Fn had to be held,
        /// against reports that are no map; IsKeyMap refuses those. The map has every key of the keyboard, the typing keys too: Fn
        /// and this one byte of it are all the app looks at, and nothing keeps the rest.
        /// </summary>
        public static int LightKeysHeld(byte[] map) { return map[1 + FirstLightKey / 8] & ((1 << LightKeys.Length) - 1); }

        /// <summary>
        /// The least brightness of its own (Brightness) that lights a controller's LEDs, tried on the reference machine: the
        /// keyboard goes down to 5; the bar was dark at 43 (17%) under any color, and at 64 it lights a color of 195 and none of 130. The
        /// laptop's own key has nothing between 64 and 0 either. A bar's colors go lower (its package's "dimmest"), its brightness does not.
        /// </summary>
        public const int LeastKeyboardBrightness = 5, LeastBarBrightness = 64;

        /// <summary>A controller's color scale, each channel MinColorScale..255 (a lower one is raised).</summary>
        public static byte[] ColorScale(int r, int g, int b)
        {
            Func<int, byte> part = v => (byte)Math.Max(MinColorScale, Math.Min(255, v));
            return BuildOutput(CmdColorScale, 0x00, part(r), part(g), part(b));
        }

        // the byte comparison that stood here (SameBytes) is RgbManagerForMsiLaptops.Core.Bytes.Same: the render loop
        // and the checks had copies of it too, and the checks borrowed this one as if it were the engine's

        // ------------------------------------------------------------------ 0x0B

        /// <summary>
        /// Builds the 525-byte 0x0B feature report of a program (the program is compiled first; throws for an invalid
        /// one - a packet with no transition in it takes the backlight down until the controller is written again).
        /// Layout: per step [id (the slot for step 0, else the step's index), 0, dR, dG, dB, 0, units LE16] from payload
        /// byte 0x02; the start color at 0x84..0x89 (low nibble << 4, high nibble); 0xFF at 0x8A; the wave block at
        /// 0x8C..0x9A; the step count at 0x96 and the total units at 0x98.
        /// </summary>
        public static byte[] BuildProgramPacket(DeviceProgram prog)
        {
            if (prog == null) throw new ArgumentNullException("prog");
            int n = prog.CompiledSteps;   // compiles
            var buf = new byte[FeatureLength];
            int p = 1; // payload base
            buf[p + 0x00] = CmdProgram;
            buf[p + 0x01] = 0x00;
            for (int i = 0; i < n; i++)
            {
                int o = p + 0x02 + i * 8;
                int units = prog.StepUnits(i);
                buf[o] = i == 0 ? OnTheWire(prog.Slot) : (byte)i;
                buf[o + 1] = 0;
                buf[o + 2] = (byte)(prog.DeltaR(i) & 0xFF);
                buf[o + 3] = (byte)(prog.DeltaG(i) & 0xFF);
                buf[o + 4] = (byte)(prog.DeltaB(i) & 0xFF);
                buf[o + 5] = 0;
                buf[o + 6] = (byte)(units & 0xFF);
                buf[o + 7] = (byte)((units >> 8) & 0xFF);
            }
            buf[p + 0x84] = (byte)((prog.StartR & 0x0F) << 4); buf[p + 0x85] = (byte)(prog.StartR >> 4);
            buf[p + 0x86] = (byte)((prog.StartG & 0x0F) << 4); buf[p + 0x87] = (byte)(prog.StartG >> 4);
            buf[p + 0x88] = (byte)((prog.StartB & 0x0F) << 4); buf[p + 0x89] = (byte)(prog.StartB >> 4);
            buf[p + 0x8A] = 0xFF;
            WaveSettings wave = prog.Wave;
            WaveRuler ruler = prog.Ruler;
            if (wave != null && wave.Enabled && ruler != null)   // (the engine fits every program to its zone's limits, which have one)
            {
                int ox = ruler.CenterX(wave), oy = ruler.CenterY(wave);
                buf[p + 0x8C] = (byte)(ox & 0xFF); buf[p + 0x8D] = (byte)(ox >> 8);
                buf[p + 0x8E] = (byte)(oy & 0xFF); buf[p + 0x8F] = (byte)(oy >> 8);
                buf[p + 0x90] = (byte)(wave.AxisX ? 1 : 0);
                buf[p + 0x92] = (byte)(wave.AxisY ? 1 : 0);
                int length = ruler.Length(wave, prog.TotalUnits);
                buf[p + 0x94] = (byte)(length & 0xFF); buf[p + 0x95] = (byte)(length >> 8);
                buf[p + 0x9A] = (byte)(wave.Outward ? 1 : 0);
            }
            int total = prog.TotalUnits;
            buf[p + 0x96] = (byte)n;
            buf[p + 0x98] = (byte)(total & 0xFF);
            buf[p + 0x99] = (byte)((total >> 8) & 0xFF);
            return buf;
        }

    }
}