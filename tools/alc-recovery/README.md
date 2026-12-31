# ALC (bar + lid logo) recovery tools

**What happened.** A deep scan of the bar, during the development, sent the 0x0C command as a 65-byte OUTPUT report
with the mode byte swept 0x66 → 0x00 → 0x01 and ended on 0x01. On the ALC (VID 1038 PID 1151, "MSI Matrix", fw 2.42)
the output-channel 0x0C is a persistent MODE command: mode 0x01 switches the controller into a state that drives no
LED at all, and the setting lives in its flash — it survived a full power drain (30 s power button) and a BIOS reset.
Every lighting write (tables, programs, volatile frames, SteelSeries GG's own writes) was accepted and ignored. The
keyboard controller was never affected.

**What it was.** Not a mode: `0C 00 LL` is the controller's own brightness, 0 to 255, and the commit after it keeps it
in the flash. 0x01 is as good as dark, 0x66 is 40%. BF, 80, 40, 1A, 0D, 00 and FF were tried on both controllers and
the lights followed; the app sets the main brightness this way, where the light key is its own. A dark bar comes back
with `00 0C 00 FF` too, or with the laptop's light key. The rest of this page is as it was written then.

**What fixed it.** The same command on the same channel with the NORMAL mode byte **0x66** and valid records:

    output report (65 B): 00 0C 00 66 00 | 15 × (index, R, G, B) — ids 0-14, 15-29, 30-44, 45-52 in four reports
    then 00 09 (commit)
    then a volatile frame: feature report (525 B): 00 0C 00 35 00 | 53 × (index, FF, FF, FF)

After that the bar and the logo lit (dim: the Fn brightness key had to be pressed a few times — a known quirk,
the bar sits two steps below the keyboard).

**Tools (compile with csc, run with the HID path of the ALC interface `mi_00`):**

    csc /out:alcrecover.exe alcrecover.cs
    alcrecover.exe "\\?\hid#vid_1038&pid_1151&mi_00#...#{4d1e55b2-f16f-11cf-88cb-001111000030}" out 66
    csc /out:alcframe.exe alcframe.cs
    alcframe.exe "<same path>" 53 FF FF FF

The path is the interface's: Device Manager › Human Interface Devices, the device whose Details › **Device instance
path** starts with `HID\VID_1038&PID_1151&MI_00` - e.g. `HID\VID_1038&PID_1151&MI_00\7&1234ABCD&0&0000`, the last part
is another one on every laptop - written with `\\?\` in front, every `\` as `#` and the HID class `#{4d1e55b2-...}` at
the end: `\\?\hid#vid_1038&pid_1151&mi_00#7&1234abcd&0&0000#{4d1e55b2-f16f-11cf-88cb-001111000030}` (the app's own
enumeration gives the path in exactly this form).

`alcrecover` sends the four output reports and the commit (the first two lines above); `alcframe` sends the volatile
frame (the third) and nothing else - at first it sent a commit after the frame, which writes the flash and
redraws the stored table over the frame it had just sent (the driver's notes, `SsProtocol`).

`hidq.cs` is the generic probe (caps / one output report / one feature report).

**Rules:** the app never sends an output report other than 09 (commit), 0D 00 02 (save), 51 00 R G B (the color scale,
no channel below 0x40; tried on this controller) and 0C 00 LL (the brightness). Its raw console takes the first three
alone (`SteelSeriesHub.SendRaw`'s safety net in `packages/steelseries-common`): a level sent by hand stays in the
flash at the next commit. These tools are NOT part of the app on purpose.

**The tools keep the rules too:** `alcrecover out` sends the mode 0x66 only and refuses any
other before it opens the device; `hidq` sends an output report only when it is the commit or the save byte for
byte, and a feature report only with the command 0E, 0B or 0C. `alcrecover` and `alcframe` open only a
path of the bar + logo controller's interface (`vid_1038&pid_1151&mi_00`), `hidq` sends its reports only to that one
or the keyboard controller's (`vid_1038&pid_1122&mi_00`; `caps` reads any device), and an argument that is no hex
byte is refused with the usage line before anything is opened.
