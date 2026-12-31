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
    /// <summary>
    /// The complete desired persistent state of one SteelSeries controller: the full color table plus the programs
    /// it references. Written as: programs (0x0B) → record packets (0x0E, 20 ms apart) → 09.
    /// </summary>
    public class HardwareState
    {
        public List<ColorRecord> Records = new List<ColorRecord>();   // keyboard: every id of its table; a bar controller: its lights (AlcLights)
        public List<DeviceProgram> Programs = new List<DeviceProgram>();
        /// <summary>A bar controller's state: its lights, each of which has a record in the table it is written as.</summary>
        public int AlcLights = SsProtocol.AlcReferenceLights;
        /// <summary>A keyboard's state: the LED ids of its table's packets (SsProtocol.KeyboardTable); null = the four fixed regions.</summary>
        public IList<byte[]> Table;
        /// <summary>
        /// The render loop's hand-over count (DeviceState.Version, copied in by SteelSeriesDevice.ForHub): it only goes into the hub's log ("committed 4 packets"). The writer keeps the
        /// newest state by replacing the pending one, not by this number, and StateEquals ignores it.
        /// </summary>
        public long Version;
        /// <summary>The color scale this state is shown with, r g b: sent between its packets and its commit. null = the controller's as it is. For the hand-over alone: Clone and StateEquals leave it out.</summary>
        public int[] ColorScale;

        public HardwareState Clone()
        {
            var s = new HardwareState();
            s.Records.AddRange(Records);
            foreach (DeviceProgram p in Programs) s.Programs.Add(p.Clone());
            s.Version = Version;
            s.AlcLights = AlcLights;
            s.Table = Table;
            return s;
        }
    }

    /// <summary>
    /// Owns the two SteelSeries HID links (KLC and ALC). Fast synchronous path for frames (render thread) and a
    /// serial writer thread for the persistent state (record tables, programs, commit). Implemented by
    /// SteelSeriesHub; the golden-trace harness and the loop's self-test have fakes of their own (and the loop self-test
    /// runs the real one over recording links too).
    /// </summary>
    public interface ISteelSeriesHub : IDisposable
    {
        DeviceStatus GetStatus(PhysicalDevice device);
        /// <summary>true once the controller's interface has been seen in this session. The bar + logo controller is optional: while it is not present the app behaves as if this laptop had no bar and no logo.</summary>
        bool IsPresent(PhysicalDevice device);
        string GetPath(PhysicalDevice device);

        /// <summary>
        /// Sends a 0x0C frame to the keyboard. Synchronous (~1.6 ms). Returns false when the device is unavailable -
        /// or busy: a frame never waits for a table write in progress (see IsWriting), it is left out.
        /// </summary>
        bool SendFrame(byte[] frame525);

        /// <summary>Sends a 0x0C frame to the bar controller (index 0 = logo, 1..52 = bar, byte 3 = record count; SsProtocol.FillAlcFrame). Volatile. Synchronous.</summary>
        bool SendAlcFrame(byte[] frame525);

        /// <summary>
        /// Queues the desired persistent state. Coalesced: if several states are queued before the writer
        /// gets to them only the newest is written. Identical states (same packet bytes as the last write)
        /// are skipped to avoid needless flash writes - unless force = true, which writes the state even when it
        /// equals the last image (a commit re-renders the table and wipes the volatile 0x0C frame).
        /// </summary>
        void SetHardwareState(PhysicalDevice device, HardwareState state, bool force);

        /// <summary>
        /// Queues the states of both controllers under one lock so the writer sends them as a pair: every packet of
        /// both first, then the two commits back to back (a situation switch reaches the keyboard and the bar within
        /// ~20 ms of each other). Either state may be null.
        /// </summary>
        void SetHardwareStates(HardwareState klc, HardwareState alc, bool forceKlc, bool forceAlc);

        /// <summary>Blocks until the writer queue is empty or the timeout elapses.</summary>
        bool Flush(int timeoutMs);

        /// <summary>
        /// Re-enumerates HID devices and reconnects (SteelSeriesDevice.Rescan): called after the device changes Windows
        /// reports, 2 s after a resume (with "Re-apply lighting after sleep" on), every 2 s in the first minute after the
        /// start while a controller the app expects is not connected (AppContext.WatchArrivals), on Retry / Rescan devices /
        /// Re-check (AppContext.RescanDevices) and by the driver test bench. The first minute's look
        /// was missing from this list.
        /// </summary>
        void Rescan();

        /// <summary>
        /// Re-sends the last hardware state of both devices, ignoring the dedup image: the write group's re-apply
        /// (SteelSeriesGroup.ReapplyAll, called by the render loop's ReapplyAll once when the lighting is to be sent
        /// again - after a resume with "Re-apply lighting after sleep" on, a rescan the user asked for, and
        /// each run of MSI's LEDKeeper the app follows - and both controllers are to get it; one alone
        /// goes through Reapply). A controller that (re)connects is not re-applied through here: the hub re-queues it
        /// itself (EnsureConnected).
        /// </summary>
        void ReapplyAll();

        /// <summary>
        /// A controller's color scale, r, g and b 64..255 (SsProtocol.ColorScale): sent now and
        /// whenever the controller connects or is re-applied - another program, a resume or a power-off may have set another.
        /// Until it is called the controller keeps the one it has. Coalesced: of scales set in a row (a slider being dragged)
        /// the newest goes out, four a second at the most.
        /// </summary>
        void SetColorScale(PhysicalDevice device, int r, int g, int b);

        /// <summary>The controller's global brightness at its highest, sent now and at every connect and re-apply: for the bars that stay dark without it.</summary>
        void SetFullBrightness(PhysicalDevice device);

        /// <summary>
        /// The keyboard's light key - Fn with F8 on the reference machine - is the caller's: pressed is told each
        /// press (a thread of Windows' pool), and the brightness of both controllers, which the key changes, is the
        /// caller's to set (DimsItself, SetBrightness). null: both are the controllers' again, at their highest.
        /// </summary>
        void TakeLightKey(Action<LightKeyPress> pressed);

        /// <summary>The controller's own brightness is set here now: the light key is taken, and the controller has not been given up as one that takes none.</summary>
        bool DimsItself(PhysicalDevice device);

        /// <summary>
        /// The controller's own brightness, 0..255 (SsProtocol.Brightness), while DimsItself: sent when it is another one
        /// than before, after a press that changed it in the controller, and at every connect and re-apply. Any thread, returns at once.
        /// </summary>
        void SetBrightness(PhysicalDevice device, int level);

        /// <summary>The level the controller stays at (0..255) while the one it was set to has not reached it, and is sent again after a while; -1 = it has it, or gets it now.</summary>
        int StaysAt(PhysicalDevice device);

        /// <summary>The controller took no color scale in this session, and is not sent another: it keeps its own.</summary>
        bool ColorScaleRefused(PhysicalDevice device);

        /// <summary>
        /// The Developers tab's raw console (through SteelSeriesDevice.SendRaw): a raw feature (525 B) or output (65 B)
        /// report, synchronous, serialised with the writer. error: why it failed (null when it went out).
        /// </summary>
        bool SendRaw(PhysicalDevice device, byte[] report, out string error);

        int PendingJobs { get; }
        string LastError { get; }
        long WritesCompleted { get; }
        DateTime LastCommitTime(PhysicalDevice device);

        /// <summary>
        /// The highest program slot written to the controller in this session - by a memory write
        /// that went through, or by a program packet of the raw console -, 0 for none. The exit state gives every slot up to
        /// it that it does not use a black hold program (SteelSeriesDevice.CompileLeave): a controller plays the programs it
        /// holds at power-on, before its table settles, so a slot an earlier design of the session filled showed that old
        /// animation for a moment - the exit state darkened only the slots of the last state written.
        /// </summary>
        int HighestSlotWritten(PhysicalDevice device);

        /// <summary>
        /// true while the writer holds the controller for a table sequence: the packets (20 ms apart), the commit and
        /// the 250 ms the controller must be left alone after it. A frame sent now would not go out; the render
        /// loop holds its frames back for that long instead of waiting (and keeps the other controller's stream going).
        /// </summary>
        bool IsWriting(PhysicalDevice device);

        /// <summary>Diagnostics: Windows power state "D0 / D0 / D0" (HID node / USB function / USB device) of the connected controller. Read-only.</summary>
        string PowerStates(PhysicalDevice device);

        /// <summary>Re-sends the last hardware state of one device ignoring the dedup image (SteelSeriesDevice.Reapply).</summary>
        void Reapply(PhysicalDevice device);
    }
}
