# Light drivers

A **light driver** is the code that talks to one kind of lighting controller: it finds the controller among the
laptop's HID interfaces (or, for one that is not HID, wherever it lives), turns the app's pictures into the
controller's reports, and - if the controller has a memory - writes what it should keep while the app is not
running. Everything else (effects, layers, triggers, profiles, the pages, timing, brightness, color correction) is the
engine's; the driver never needs to know about it.

Every rule is written as MUST / MUST NOT / SHOULD, and every step comes with its command.

Contents: [1. What you need](#1-what-you-need) · [2. The folder](#2-the-folder) ·
[3. The driver package](#3-the-driver-package-packagejson) ·
[4. The code, member by member](#4-the-code-member-by-member) · [5. Threads and timing](#5-threads-and-timing) ·
[6. The controller's memory (optional)](#6-the-controllers-memory-optional) · [7. Build and run](#7-build-and-run) ·
[8. The driver test bench](#8-the-driver-test-bench) ·
[9. The rules](#9-the-rules) · [10. Lessons from our drivers](#10-lessons-from-our-drivers)

---

## 1. What you need

- The .NET 11 SDK (https://dotnet.microsoft.com/download/dotnet/11.0), on Windows - or on Linux, for a laptop that
  runs it. No Visual Studio: the build calls `dotnet`.
- The repository. A driver may use what .NET 11 has and the engine's public classes: `HidDevice` / `HidInfo` (HID
  interfaces), `Ticks` (tick-count arithmetic that survives the wrap), `FramePacer` (a precise wait for a thread of
  your own - a plain 1 ms wait can take 15.6 ms), `DeviceProgram` (the in-device programs, section 6), `PackageJson` /
  `PackageStore` (to read data packages made for your driver). Nothing else: no NuGet package, no native library of
  your own.
- The controller's protocol: which reports it takes and what they mean. **This is the hard part**, and no guide can do
  it for you. Never guess (section 9).

## 2. The folder

A driver is a package whose folder has a `driver\` subfolder:

```text
packages/
  your-controller/            the driver package (its id)
    package.json
    driver/
      YourDriver.cs           ILightingDriver
      YourDevice.cs           ILightingDevice
  your-keyboard-1st-version/  a device package for it (data only - see device-packages.md)
    package.json
```

That is all. The build compiles every `packages/*/driver/**/*.cs` into the exe and embeds every package's data; the
engine finds the drivers by reflection. **No other file changes** - there is no list to add a driver to.

A good start: copy [`docs/guides/template-driver`](template-driver) to `packages/<your-id>/` and follow its TODO
comments; rename its classes and its namespace (`RgbManagerForMsiLaptops.Packages.<YourDriver>`, as the drivers in the
app are named - two drivers must not share a class name in one namespace). Every build compiles the template against
the engine (without putting it into the exe), so it always matches the engine you copy it into. As it is, the template
matches no device (vendor id `FFFF`) and sends nothing. `tools\new-driver.ps1` does the copying and the renaming: [the
guides' index](README.md#a-driver-of-your-own-in-one-command).

**A controller that exists only in memory** (a simulated device, to try the engine or a device package without
hardware) starts from [`packages/simulator`](../../packages/simulator) instead: no `match` list, no HID code, a device
that is present and connected from the start and takes frames only. The template's presence rule (a controller is
present when recognition found its interface) would keep such a device dark (section 4, `IsPresent`).

**A controller that is not a HID interface** - a keyboard backlight the embedded controller drives, a device on a
serial port or on the network - has no USB interface a `match` list could name. Its driver finds it itself: the driver
class also implements `IControllerFinder` (section 4), and its package has no `match` list. Everything after that is
the same as for a HID controller: a device package is chosen for it, your `Open` gets it, the settings remember it.
`packages/simulator` is the smallest example (it finds its one controller when its option asks for it).

## 3. The driver package (`package.json`)

```json
{
  "id": "your-controller",
  "type": "lightDriver",
  "name": "Vendor XY (per-key keyboard controller)",
  "version": "1.0.0",
  "author": "your-name",
  "license": "GPL-3.0-only",
  "match": [ { "vid": "1234", "pid": "5678", "interface": 0, "featureReport": 65, "outputReport": 65 } ],
  "candidateLeds": "0x00-0x7F",
  "description": "What it drives."
}
```

| Field | Required | Meaning |
|---|---|---|
| `id` | yes | Small letters, digits and dashes. The same string your driver's `Id` returns. |
| `type` | yes | `"lightDriver"`. |
| `version` | yes | `"1.0.0"`, raised with every change to the driver - its `package.json` or its code in `driver\` (`build\check.ps1 -All` refuses a package whose content changed under the version it had; `-RecordPackageVersions` records the new one). A device package's `minVersion` asks for it. |
| `name` | yes | Shown in lists and drop-downs; the drop-downs of the developer tools add the controller's zones after it ("Vendor XY (per-key keyboard controller) (Keyboard)"): keep it short; the details go into `description`. |
| `match` | for a HID controller | The HID interfaces that are yours: `vid` and `pid` as four hex digits; `interface` (the `mi_NN` of the interface's path - a device with a single interface has none there and is interface 0; omit = any); `featureReport` / `outputReport` = the report lengths **including the report id byte**, as Windows reports them. When you name a length, an interface whose lengths Windows did not report is not matched. `"tested": true` says that somebody lit this controller with the app on a laptop and it was right: the app's first steps ask for no report of one that works then. Leave it out until that happened. A driver that finds its own controllers (`IControllerFinder`) or a simulated one has no list. |
| `candidateLeds` | no | The LED ids a device package may use and the mapping tool tries: `"0x00-0xFF"`, within `0x0000`..`0xFFFF`. Without it a package may use `0..0xFFFF`, and the mapping tool tries `0x00-0xFF` - as it does for a range of more than 4096 ids, the most its finder tries in one range; any other range it tries as it is, one that ends at `0xFFFF` too. |
| `ledIds` | no | `"usage"` when the controller's LED id of a key is the key's HID usage code (the built-in SteelSeries keyboard controller's is): the LED mapping tool then fills a new key's **Key code** from its LED. Leave it out otherwise. |
| `notBeside` | no | The type of a zone (`"keyboard"`): the driver's controllers are left out on a laptop where another controller has a zone of that type. For a driver that knows its light only by the laptop's board, which is sold with an RGB keyboard too. |
| `kernelLights` | no | Lights of the Linux kernel the driver sets, by their names in `/sys/class/leds` (`["vendor::kbd_backlight"]`): the app's udev rule lets the group `plugdev` set their brightness. |
| `reasons` | no | Translations of the reason your device gives when it needs administrator rights (`INeedsRights`): `{ "The English sentence.": { "tr": "…" } }`. |
| `otherSoftware` | no | Process names of other programs that drive the same controllers, without ".exe" (`"SteelSeriesGG"`). The app names the ones running in its log and diagnostics - it never stops them or races their writes -, and lets their own start-up pass: while one of them started less than 90 s ago, the app's start-up animation waits for 1.5 s of calm streams instead of 0.15 s (after a sign-in in the last three minutes the app waits so anyway, whatever runs - your list does not make that wait). A library package may list them for the drivers that share it. |
| `requires` | no | `{ "library": "…", "minVersion": "1.0.0" }` when your code shares a library package (the SteelSeries drivers share `steelseries-common`). |
| `simulated` | no | `true` for a device that exists only in memory (`packages/simulator`): the explain mode says so on the Hardware tab instead of its USB ids. Such a driver has no `match` list (its `Matches` returns false); its controller is there on a screenshot machine (`--ui-machine driver:<id>`) and in tests - and, when the driver also finds its own controllers, wherever it finds one (the simulator: when its option asks for it). Wherever its controller is there, its device MUST be present and connected from the start. |
| `names`, `author`, `license`, `description` | no | As in every package: translated names (`{ "tr": "…" }`), who wrote it, its license (a driver is built into the app: `"GPL-3.0-only"`), what it drives. |

Recognition reads the laptop's HID interfaces **without opening them for writing** (identity and report sizes only),
compares them with every driver's `match` list, and then calls your `Matches` for a closer look. The controllers found
are listed in Settings › Developers › Hardware information, with the driver that takes each (Settings › General ›
**Developer mode** shows that tab).

## 4. The code, member by member

The contract lives in `src/Engine/Devices/Lighting.cs`. A driver has two classes; the code below is quoted from the
[template driver](template-driver) (the build checks that it still is).

### `ILightingDriver`

<!-- from: template-driver/driver/TemplateDriver.cs -->
```csharp
public sealed class TemplateDriver : ILightingDriver
{
    // TODO: your driver's id - the same string as "id" in package.json
    public string Id { get { return "template-driver"; } }

    public bool Matches(HidInfo hid)
    {
        return hid != null && hid.OutputLength == TemplateDevice.OutputLength;
    }

    public ILightingDevice Open(FoundController controller, DriverHost host)
    {
        return new TemplateDevice(controller, host);
    }
}
```

- `Id` MUST be the `"id"` of the driver's `package.json`.
- `Matches` is a closer look at an interface the match list accepted. It is read only: it MUST NOT send anything.
  Return false to leave an interface that has your ids but is another device.
- The class MUST have a public constructor without parameters (the engine creates it by reflection).
- `Open` SHOULD NOT block: open the HID handle lazily, on the first frame or on a writer thread. It returns `null` for a
  controller it cannot drive: the SteelSeries drivers drive the one controller of their key (`…@1038:1122:0`) and refuse
  any other - a second key the settings hold (written by hand) would otherwise drive the same controller twice, each
  zone writing over the other.
- `FoundController` is what recognition found: `Driver` (your package), `Hid` (the interface: `Path`, `Vid`, `Pid`,
  `Interface`, `UsagePage`, the report lengths `OutputLength` and `FeatureLength`, and `CapsKnown` - whether Windows
  gave the usage page and the lengths; these are what a driver reads, in `Matches` too) and `Key`
  (`your-controller@1234:5678:0`, what the settings remember it by). A
  controller that is only *expected* - seen on this machine before, not there at this start - comes with the ids and
  **no path** (see `IsPresent` below). Two controllers with the same ids and interface - two identical USB devices -
  have one key: the app does not tell them apart yet, so only the first is driven. The second is not dropped silently:
  the start's `Recognition:` line in the log and Settings › Developers › **Hardware information** (a `note:` under the
  HID interfaces) say "a second controller with the same ids … only the first is driven".

`DriverHost` is what the app gives every device it opens:

| Member | What it is |
|---|---|
| `NoHardware` | **true in the UI shots and the tests: your device MUST NOT open any HID interface then** - report `Missing` and drop the frames. |
| `Log` | A line for the app's log (`Device: …`). May be null in the tools: check it. |
| `Shared(name, make)` | One object shared by your drivers - a writer thread for two controllers of one family -, made by whichever opens first. When it is `IDisposable`, the app disposes it at its exit (after the last frame and the last memory write), the newest first. |
| `HidPaths` | The HID interface paths the start enumerated (null in the shots and the tools). A driver that keeps its controllers' presence itself learns from it which are there before the first frame. Read only. |
| `OptionsOf(id)` | (`controller.Option(host, "name")` reads one option of both kinds: the settings' first, then the one the controller's device package gives its driver, `"driverOptions"`.) The options the settings keep for your driver: `settings.json` › `"DriverOptions"` › your driver's id - values someone puts there by hand (an address that differs on one laptop, a switch for a test). A copy; empty when there are none. The app never writes them for you, and no page shows them: a variant the user must choose (a keyboard whose cable is the other way round) is better a second device package, which the user picks with **Choose another**. |

### `ILightingDevice`

| Member | What the engine expects |
|---|---|
| `Key` | `controller.Key` - what the settings remember the controller by (`your-controller@1234:5678:0`; a simulated controller on a screenshot machine: `your-controller@0000:0000:0`). |
| `Name` | A short English name for logs ("XY keyboard"). |
| `Caps` | What the device can do (below). **Honest**: the bench measures it. |
| `Disclosure` | What the driver does to the machine beyond lighting: `WritesDeviceMemory` (the controller's own memory), `WritesEc` (the embedded controller - also when the lights' colors live there), `ChangesSystemSettings`. Told by the explain mode on the Hardware tab, never blocked. |
| `Timing` | A `DeviceTiming` (below). |
| `Limits` | `ProgramLimits` when the device plays programs, else `null`. |
| `WriteGroup` | `null`, unless several of your devices must write their memories together (`IWriteGroup`). |
| `IsPresent` | The controller has been seen in this session (sticky). A controller recognition found (its `Hid.Path` is set) is present from the start: the engine renders, streams and writes nothing for a device that is not, so a device that waited for its first frame to become present would never get one. A controller that is only expected (no path: it may enumerate seconds after a boot) is not present until you find it - in `Rescan` (`IRescannable`, below), which the app calls after every device change; the template does exactly that. A simulated device has nothing to find: it is present from the start. *Check it:* the screenshot run's log names the zones a device package gives whatever the device says. Its frames reach only a simulated device there (the card lit, "Connected"); a real driver's frames fail by design (`NoHardware`: "Not found") - on the hardware, a development run's start page and the bench's Frame rate line (section 8) show them. |
| `IsConnected`, `Status` | Its connection now: `Connected`, `Missing`, `Error` (a write failed and is being tried again). |
| `IsBusy` | A memory write is running: frames would not get through. The engine holds them back. Cheap: no I/O, no waiting for it (section 5). A frame can still come just as a write starts (the engine asked a moment before): if your writer can keep it for after the write, accept it - a refused frame counts as failed on the bench. |
| `LastCommit` | When the memory was last written (UTC; `DateTime.MinValue` before the first). |
| `SendFrame(frame)` | A volatile picture: `frame.LedIds[i]` has the color `frame.Rgb[i*3 .. i*3+2]` - every LED of every zone of the device, brightness and color correction applied. Return `false` when the device is missing or busy. The engine reuses one `DeviceFrame` per device: a driver MUST NOT change it (its fields are read-only, and its arrays are the engine's), and a driver that hands the frame to a thread of its own MUST copy the colors (and ids) first. The engine sends at most `MaxFps` frames a second. A picture of the developer tools (the LED mapping tool, the bench, the Hardware page's Check) may name fewer LEDs, or ids no zone has: set the LEDs it names and leave the others as they are - the tools darken what they need. |
| `Compile(still)`, `CompileLeave(still, previous)`, `Queue(state, force)`, `Flush(ms)`, `Reapply()` | The memory (section 6). `Reapply()` writes the last state again, whatever your own "unchanged" check says. The engine asks for it once when the lighting is to be sent again - 2 s after a resume with "Re-apply lighting after sleep" on, after the rescan of Settings' "Rescan devices" and the device strip's "Retry", and, with nobody asking, after each run of MSI's LEDKeeper while the app follows it ("Follow the LEDKeeper app", off by default; section 10: at a sign-in, after an unlock) -, the devices of a write group through one `IWriteGroup.ReapplyAll` when all of them get it. It leaves out a device no zone configures, one whose memory was written after the wake-up, the ask or the end of LEDKeeper's run (your `LastCommit`, or a state the engine handed you since: one write is enough), and one that streams over a memory without programs while `TableWriteInterruptsStream` is true (its memory is written once when the stream ends - or at once, under the stream, after the rescan the user asks for and after a run of LEDKeeper that came with a sign-in or an unlock). The bench's busy test calls it too (and then wants to see `IsBusy`). After a reconnect, writing the memory again is yours (the SteelSeries hub re-queues its last state): the engine does not know the controller lost anything. A device without a memory returns a trivial state and ignores the rest. |
| `Diagnostics()` | A line or two for Settings › Developers › Diagnostics (the device report, and **Copy diagnostics**) and the setup page's details. Parts separated by `"; "` go on lines of their own. |

The template's frame path - one lock, the interface opened on the first frame, the reports your protocol makes:

<!-- from: template-driver/driver/TemplateDevice.cs -->
```csharp
public bool SendFrame(DeviceFrame frame)
{
    if (frame == null) return false;
    lock (_lock)
    {
        if (!EnsureOpen()) return false;
        bool ok = true;
        foreach (byte[] report in BuildReports(frame))
            if (!_hid.SetOutputReport(report)) { ok = false; break; }
        if (ok) _frames++; else _failed++;
        _failing = !ok;
        _connected = _hid.Connected;
        return ok;
    }
}
```

and the first thing it checks before it opens anything:

<!-- from: template-driver/driver/TemplateDevice.cs -->
```csharp
bool EnsureOpen()
{
    if (_host != null && _host.NoHardware) return false;
    // ...
}
```

`LightCaps`:

| Flag | Meaning | If you declare it |
|---|---|---|
| `Stream` | Takes volatile frames. | Every software effect works. This is the one most drivers need. Without it the zones play only what the device holds or plays by itself (a static color with `PersistentTable`, the "H" effects with `DevicePrograms`, key reactions with `Reactive`), in every mode as in Hardware mode: a sequence stands on its first step, an "every…" or "key held down" trigger does not fire and no entrance or exit plays, because every such change would be a write to the device's memory - and the tools that light LEDs with frames (the LED mapping tool, the Hardware page's Check, Color correction's test color, the bench's frame tests) can do nothing - the app leaves such a device's zones as they are rather than write their patterns into its memory: such a device's package is written by hand. |
| `PersistentTable` | Static colors stay in the device's memory, also while the app is not running. | Implement `Compile` / `Queue`. |
| `DevicePrograms` | The device animates by itself (the "H" effects), within `Limits`. | Implement programs in `Compile`. |
| `Reactive` | The device lights a pressed key by itself. | Handle `StillKind.Reactive`. |
| `StandbyPrograms` | With the display off, only a running program keeps a LED lit (the SteelSeries controllers). | Handle `still.Standby`. |
| `RawReports` | Takes raw reports from the Developers tab's console. | Implement `IRawReports`; you decide what goes through. |

`DeviceTiming`:

| Field | Default | Meaning |
|---|---|---|
| `MaxFps` | 60 | The most frames a second the device takes: the engine sends no more (a later tick sends the newest picture), and the bench's frame test paces at it. On a slow shared link (the embedded controller: a few ms per write) count what one full frame costs. |
| `FrameKeepAliveSeconds` | 2 | An unchanged frame is sent again after this long (0 = never). With `FramesTimeOut`: shorter than the controller's timeout. |
| `MaxFrameLeds` | 0 | The most LEDs one frame can carry (0 = no limit known; a simulated device may name its LED count). The mapping tool and the bench build frames of their own: the tool lights a LED and darkens its neighbors, as many as a frame carries (64 when you name none); the bench cuts its pictures to it. |
| `SettleSeconds` | 0.4 | A change of what the memory should hold must rest this long before it is written (flash wears). A main brightness someone set - the light key, the sun, a slider let go - does not wait. |
| `FrameStaysUntilCommit` | true | A frame stays on the LEDs until something replaces it - a write of the memory, or, on a controller without one, the next frame: when a stream ends (the lights go off, a zone goes back to the memory), the engine sends one last frame (black, or the picture the memory starts with). **Leave it true** - also when the frames time out (next row). false only for a controller whose LEDs go dark by themselves when frames stop: then no last frame is needed; with false on any other, the last picture would stay lit after the lights went off. |
| `FramesTimeOut` | false | The controller drops a frame that is not sent again within a few seconds and then shows something of its own (many USB lighting controllers go back to their built-in effect). With true the engine keeps sending while the app runs - black frames for the zones that are off ("lights off" stays dark) - and sends every frame again after `FrameKeepAliveSeconds`: set that below the controller's timeout. A zone that plays from the controller's memory is left to it. |
| `TableWriteInterruptsStream` | true | Writing the memory disturbs a stream: a memory without programs is not rewritten while the device streams. |
| `BlankedWithDisplay` | false | The platform switches the LEDs off shortly after the display goes off; the engine re-sends when it comes back. |
| `BlankedHoldSeconds` | 1.5 | With `BlankedWithDisplay`: how long after the display goes off the engine holds the memory writes, so that they come after the platform's cut (a write then lights the LEDs again). The time the platform takes plus a margin; the app waits for the longest of its devices', and not at all when none is blanked. At most 10 s (the app caps a longer time); 0 or less = no hold for this device. |

Optional interfaces:

- `IRawReports` - `FeatureReportLength`, `OutputReportLength`, `SendRaw(feature, report, out error)`: the console.
  Refuse what you do not document, and say why.
- `IDisposable` (on the **device**) - the app's exit: after the last frame and the flush of the memory, every device
  that is `IDisposable` is disposed, once, before the objects your drivers share (`DriverHost.Shared`). A device your
  `Open` gave and its device package gave no zone is disposed at once (recognition keeps nothing of it). Stop a writer
  thread or close a port there; the template's device closes the HID handle it opened, and opens none after it.
- `IColorScaled` - `SetColorScale(r, g, b)`, `ScalesColors`, `TakesColorScale(r, g, b)`: the controller multiplies
  every color by a factor for each channel, set once. The color correction of its zones (Settings › Advanced) goes
  there instead of into every color the engine sends: with several zones the largest factor of each channel, and the
  engine does the rest for the zones that have less. While `ScalesColors` is false - this controller has no scale, or
  refused it - the engine corrects the colors itself. While the device plays from its memory, a brightness that
  changes for all its zones alike goes there too, if `TakesColorScale` says the controller can take it: it shows at
  once and nothing is written. Every state the engine hands over then carries the scale it is to be shown with
  (`DeviceState.ColorScale`): send it with the commit, not before it - the old picture would be seen at the new scale
  -, and also when the state itself need not be written. Both SteelSeries controllers have one (`SteelSeriesDevice`).
- `IDimsItself` - `DimsItself`, `LeastBrightness`, `SetBrightness(b)`, `StaysAt`: the controller has a brightness of
  its own, over everything it shows. While `DimsItself` is true the main brightness is that one: the engine sets it
  (0 = dark) and leaves the colors of the frames and of the memory whole, so a new brightness shows at once and
  nothing is written. With several zones the controller gets the brightest one's, and the engine puts the rest into
  the colors of the darker ones. While a zone is lit it is never set below `LeastBrightness`, the least that lights
  the LEDs at all. While `DimsItself` is false the engine dims the colors itself. A brightness that did not reach
  the controller: say in `StaysAt` which one it still has, and send it again after a while - the engine makes up for
  the difference in the colors until `StaysAt` is below 0 again (what it is if you leave it out). A commit that
  keeps the controller's brightness too has to go out when only the brightness is another one than at the last
  commit: the engine hands the state over once more as the app ends. Both SteelSeries controllers have one
  (`SteelSeriesDevice`), used where the light key is the app's.
- `ILightKey` - `HasLightKey`, `TakeLightKey(pressed)`: the keyboard has a key for its lights that its controller
  answers by itself, and your driver can tell the app. Taken (`pressed` is not null), call `pressed` with what each
  press asked for: the app steps its main brightness (**Settings › General**, "The keyboard's light key changes the
  main brightness", which only shows where a device has such a key) and sets the controllers to it (`IDimsItself`).
  A level the controllers have gone to by themselves needs no report. When the app sets nothing after a press, send
  the level it set last again: the controllers have moved.
  `TakeLightKey(null)` gives the key back; do that too when the app ends (`Dispose`). A controller that tells the key
  in a report with every other key in it: look at the light key alone, and keep and log nothing of the rest. The
  SteelSeries keyboard's driver has it (`KlcDevice`, `SteelSeriesHub.TakeLightKey`), through `HidDevice.Listen`.
- `ILightLevel` - `TellLevel(changed)`: the laptop's own light key sets the light itself, in levels of its own, and the
  driver only sees the new one: call `changed` with it, 0 to 1, from any thread (null: nobody listens). The app makes it
  the main brightness. Tell only what the key did, not what the app set or what a sleep left behind.
- `INeedsRights` - `RightsReason`: why the device does not answer without administrator rights, one English sentence
  (the package's `reasons` translate it), "" while that is not why. The app then offers to start again with them.
- `IRescannable` - `Rescan()`: look for the controller again (enumerate, reconnect). The app calls it on a pool
  thread when the user asks for a rescan ("Rescan devices", "Retry", the setup page's "Check again"), half a second
  after Windows reports a device change (any device plugged in or out: a rescan that finds the controller as it was
  must change nothing) and 2 s after a resume (with "Re-apply lighting after sleep" on); the bench checks that a
  stream goes on through it. The template's `Rescan` looks for its interface by the controller's ids, read only,
  while it is not connected - that is how an expected controller becomes present, and how one that came back under
  another path is opened again.
- `IControllerFinder` (on the **driver** class) - `FindControllers(host)`: the controllers of a driver whose
  controllers are not HID interfaces. Recognition asks it beside the match lists: at the start, after every device
  change (on the UI thread - it MUST be quick: keep what is slow to learn) and for the hardware information. It MUST
  only read (a WMI query, a registry value, the list of serial ports - no command), and it is never asked with
  `NoHardware`. Slow to learn (a WMI connection takes a second)? Answer from what you know, start a look on a thread of
  your own, and let `Rescan` or the next call report what it found. A controller that can appear without a device
  change Windows reports (a WMI provider that starts late) is not looked for again by the app: look again yourself for a
  while after the start. Each controller is a `HidInfo` you fill: `Path` = your own locator (`"COM3"`, `"wmi:…"`),
  `Vid` / `Pid` = its USB ids when it has them (else 0), `Interface` = its number among your controllers, the same from
  start to start (the settings remember it as `your-driver@vid:pid:number`). In the screenshot run (`--ui-machine
  driver:<id>`) such a driver is not asked: the made-up machine has its controller number 0 as found, with the
  made-up locator `"made-up:<id>"` (as a HID driver gets a made-up interface) - your device opens nothing there
  (`NoHardware`). The simulator's finder, whole:

<!-- from: ../../packages/simulator/driver/SimulatorDriver.cs -->
```csharp
public IList<HidInfo> FindControllers(DriverHost host)
{
    var list = new List<HidInfo>();
    if (host == null || host.NoHardware) return list;
    object present;
    if (!host.OptionsOf(Id).TryGetValue(PresentOption, out present) || !(present is bool) || !(bool)present) return list;
    var h = new HidInfo();
    h.Path = "simulated";          // the driver's own locator: nothing to open
    h.Vid = 0; h.Pid = 0;          // no USB ids
    h.Interface = 0;               // its one controller: number 0 (the device key simulator@0000:0000:0)
    list.Add(h);
    return list;
}
```

## 5. Threads and timing

| Member | Called from | Rule |
|---|---|---|
| `Matches` | the scan | Read only; under 50 ms. |
| `FindControllers` (`IControllerFinder`) | the start; after every device change (UI thread); the hardware information | Read only; a few milliseconds. |
| `Open` | the scan; the LED mapping tool (UI thread), for a controller no device package drives yet | Returns at once; connects later. The tool opens such a controller once and keeps its device until the app closes. |
| `SendFrame` | the render thread only - for a device the LED mapping tool opened itself, one thread of the tool's (the render thread never has that device) | At most `MaxFps` times a second. MUST return within a few milliseconds (the stream watch calls 40 ms "slow"). If the device is busy with a memory write, return `false` - never wait for the write. A wait of a few milliseconds for a lock that only another frame or a single report holds is fine (the SteelSeries hub waits 4 ms at most, then gives up). A slow link (a serial port, the network) hands the frame to a thread of your own and returns; that thread sends the newest frame and drops the older ones. |
| `Compile`, `CompileLeave`, `Queue` | the render thread; at the app's exit, the thread that ends the app (the UI thread: `Compile` at a tray **Exit**, `CompileLeave` at a shutdown or, on Windows, a sign-out) | `Queue` returns at once: the write happens on your own writer thread. |
| `IsBusy`, `IsConnected`, `IsPresent`, `LastCommit` | the render thread, every frame | Cheap: no I/O and no waiting for it. Volatile fields (the template) or a short lock that is never held during I/O (the SteelSeries hub's) are both fine. |
| `IsPresent`, `Status` | the device watch, four times a second (a pool thread), and the pages (UI thread) | Cheap, as above. The app learns every change from it (the start page's cards, the status strip): you raise no event. |
| `Rescan` (`IRescannable`) | a pool thread (the test bench's too, while its stream runs) | May take the time a scan takes. It runs while frames are sent: guard what it shares with `SendFrame` (the template: its lock). |
| `SetColorScale`, `ScalesColors`, `TakesColorScale` (`IColorScaled`) | the settings page (UI thread), the start and the render thread, `ScalesColors` every frame | All return at once: keep the factors and let your writer send them - a slider being dragged sets many in a row. |
| `DimsItself`, `LeastBrightness`, `SetBrightness`, `StaysAt` (`IDimsItself`) | the render thread, every frame; at the app's exit, the thread that ends the app | All return at once. The level is mostly the one you have: send it when it is another one. |
| `TakeLightKey`, `HasLightKey` (`ILightKey`) | the start and the settings page (UI thread) | Both return at once. You call `pressed` on any thread, never with a lock held that a call of the app may want. |
| `TellLevel` (`ILightLevel`) | the start and the settings page (UI thread) | Returns at once. You call `changed` on any thread, never with a lock held. |
| `RightsReason` (`INeedsRights`) | the device watch, four times a second, and the pages (UI thread) | Cheap, as `Status`. |
| `Flush` | the app's exit | With its timeout; never hangs the app. |
| everything else | any thread | Members MUST NOT throw. The engine guards every call anyway (below). |

**When a member throws** the engine goes on with a fallback, and one device's fault costs only that device: the
others keep their frames, their memory writes and their exit states, and the render thread keeps running.

| Member | The engine takes |
|---|---|
| `Matches` | The interface is left; the start's `Recognition:` line in the log says why. |
| `FindControllers` | No controller of the driver; the `Recognition:` line says why. |
| `Open` (throws, or gives `null`) | The controller is not driven. The `Recognition:` line says why ("could not open it: …" / "cannot drive it"), and its card on the Hardware tab says "Its driver could not open it". |
| `Limits` | No programs for its zones; the `Recognition:` line says why. |
| `Key` | The key recognition gave the controller (what the settings remember it by). |
| `Name` | "?" on the pages. |
| `Caps` | `Stream` only: its zones are streamed, nothing goes into its memory. |
| `Disclosure` | Not known: the explain mode says "Its driver does not say what it does to the machine." - never that it does nothing. |
| `Timing` (or `null`) | The defaults of `DeviceTiming`. |
| `WriteGroup` | None: the device's memory is written alone. |
| `IsPresent` | `true`: the device is driven, its status says what is wrong. |
| `IsConnected` / `Status` | `true` (the transitions do not wait for it) / `Error`. |
| `IsBusy` | `false`: its frames are not held back. |
| `LastCommit` | Never written. |
| `SendFrame` | The frame counts as failed; the next one goes out as usual. |
| `Compile` | Nothing is handed over for that change. |
| `SameAs` / `HasPrograms` | "Not the same" (the state is handed over) / "runs programs". |
| `Queue` | The state does not count as written: the engine hands it over again, at the next frame it may write. |
| `Compile` (a tray **Exit**) / `CompileLeave` (a shutdown, or a sign-out on Windows), `Queue` at the exit | That device keeps what it had; the others get their exit states. |
| `Diagnostics()` | "diagnostics failed: …" in its place in the report. |
| `Rescan`, `Flush`, `Dispose` | A line in the log; the other devices go on. |

Where you see it: the first failure of each member of each device is a line in the app's log - `Render loop:
keyboard: SendFrame: …` where the engine asked it (the device named by the zones it drives), `Devices:
your-controller@1234:5678:0: Status: …` where the app asked it (its pages, the start-up wait, the screen-off hold, the
driver test bench and the LED mapping tool read `Name`, `Caps`, `Status`, `IsPresent`, `Disclosure`, `Timing`,
`LastCommit` and `IsBusy` through the app's guards) -, and the engine's last error is **Render error** in Settings ›
Developers › Diagnostics (and in **Copy diagnostics**). A member that throws at every frame writes one line, not sixty
a second. A `SendFrame` that takes long is no error, but it holds every device's frames back as long: the stream watch
writes `Slow frames: …` with the device of the slowest one.

`HidDevice` (`src/Core/Hid/HidDevice.cs`) opens an interface by a substring of its path (`"vid_1234&pid_5678&mi_00"`)
and by its report lengths - a path whose feature or output report length Windows gives as another than the ones the
`HidDevice` was made for is passed over, as another collection of the device (a length of 0 is not checked) -, with
shared read/write access, and sends feature and output reports of fixed lengths; a failed send closes, reconnects once
and retries once. One controller sold under several product ids: give the substrings with `|` between them.
`GetFeature` reads a feature report back, for a protocol that answers its commands; `Listen` tells the input reports
the controller sends by itself, through a handle of its own, so that your writes do not wait for them. Its `Find`
gives the path it would open among a list (read only, for a driver that keeps its controllers' presence). The
reconnect looks for the interface among all of the machine's HID interfaces - a SetupDi enumeration on the thread
that sends (the template's frames: the render thread; on the reference machine, 29 interfaces: 4 ms the first time,
under 1 ms after) - at every write that fails on an open interface; the template opens a closed one again at most
every two seconds, by its known path alone. Its members are thread-safe; hold your own lock around a sequence of
reports that must stay together.

## 6. The controller's memory (optional)

Skip this section if your controller only takes frames: declare `Stream` only, return a trivial `DeviceState` from
`Compile` / `CompileLeave`, and leave `Queue` empty (`packages/simulator` does exactly that).

If the controller keeps colors or programs, the engine tells you **what** it should hold and **when** - you decide
**how**:

1. `Compile(StillDescription still)` turns the description into your own `DeviceState` subclass - the bytes you would
   write. `still.Zones[i].Leds[j]` is the device's j-th LED of zone i: `Kind` = `Static` (a color), `Program` (an
   index into `Zones[i].Programs`) or `Reactive` (a resting color, a pressed color and how long). `still.Standby` =
   the display is off. Every program is already fitted to your `Limits`: at most `MaxSteps` steps, no wave when
   `Wave` is false. More programs than your controller holds at once can come: give slots in the listed order while
   you have room, and show a LED whose program got none in its static color (`R`, `G`, `B`). A program's `Slot` is
   yours for that number (the engine never reads it; the SteelSeries driver writes it into the program's packet). A key
   reaction's time is already within your `ReactiveMinMs`..`ReactiveMaxMs`.
2. The engine compares states with your `SameAs` and hands the new one to `Queue(state, force)` after the settle time.
   `Queue` returns at once; your writer thread writes the newest state and drops older ones not written yet.
3. `IsBusy` is true while the writer writes; `LastCommit` changes when the memory was written (a frame on the LEDs is
   gone then - the engine sends it again).
4. `CompileLeave` is what the device keeps after the app exits at a shutdown, or at a sign-out on Windows (a tray
   **Exit** hands it `Compile`'s state - below): like `Compile`, and program slots the previous state used beyond the
   new one get a harmless program, so the firmware has no old animation left. Better still, every slot your writer
   filled in the session: the SteelSeries driver darkens each slot up to the highest it wrote, so a design of ten
   programs followed by one of two leaves no old program in slots 3 to 10.

**The programs are the engine's model** (`DeviceProgram`, `src/Engine/Model/DeviceProgram.cs`): up to 16 color steps,
each a fade to a color over a duration in 10 ms units, the color changing on a 160 ms tick, and an optional wave: the
program's phase grows with the distance from a center, `Repeats` says how often the loop fits across the zone,
`Outward` which way it runs. It is the model the built-in SteelSeries controllers play. `Limits` - `new
ProgramLimits(maxSteps, wave)`, or `new ProgramLimits(maxSteps, wave, reactiveMinMs, reactiveMaxMs, ruler)` for a
firmware whose key reaction or waves differ from the model's (100..1000 ms) - says how much of it your firmware takes;
the engine fits every program to it, and the "H" effects appear only on a device that declares `DevicePrograms`. The
`ruler` (`WaveRuler`, `src/Engine/Model/WaveRuler.cs`) says where your controller takes its lights to lie: a fitted
program carries it (`DeviceProgram.Ruler`), so your writer asks it for the center and the length in the controller's
numbers, and the preview shows the wave as the controller plays it. Its sum is the SteelSeries controllers'; leave it
out (null) where you do not know yours - the wave is then shown as it was asked for. A firmware of another kind
translates what it can: `DeviceProgram.Evaluate(seconds, phaseSeconds, rgb, offset)` gives the color a program shows
at any moment, to sample into your firmware's own keyframes. A firmware with fixed modes only (rainbow, breathing)
that cannot play a given program leaves `DevicePrograms` out: the same effects then run in software, streamed, and the
pages show no "H". Declare `PersistentTable` alone if it keeps static colors.

**What the controller keeps after the app.** At a tray **Exit** a device with a streamed zone gets `Compile` of its
design - the streamed zones approximated by programs where the device plays them -, every other device the state still
pending, if any, and the engine waits for `Flush`. It is `Compile` there, not `CompileLeave`: the engine hands no
previous state and asks for no old program slot to be darkened at that exit. At a shutdown, and on Windows at a sign-out
too, the setting **Lights before the app runs** (Settings › General) chooses what the memory holds, each through
`CompileLeave`: **Dark** (the default), **Start-up animation (in-device version)** or **Normal lighting (in-device
version)**. Once the profile's shutdown triggers have played, the engine hands every device with a memory its dark
state at once - `CompileLeave` with a dark still, from the render thread, while the app still runs - and with **Dark**
the exit has nothing more to write. At every exit the devices of a write group get their exit states together
(`IWriteGroup.Queue`). A device without a memory gets nothing at the exit: its last frame stays until the device drops
it or loses power. A memory lost at power-off (RAM, not flash) still counts as `PersistentTable` when it keeps the
colors while the laptop is on - "before the app runs" then holds only until the power goes: say so in the package's
`description`.

`packages/steelseries-common` is a complete example: a writer thread (`SteelSeriesHub`), the compiler from still
descriptions to packets (`SteelSeriesCompiler`), a write group for two controllers (`SteelSeriesGroup`).

**A keyboard that takes a color for a group of lights** ("these zones, this color") needs none of that written again:
the library `packages/msi-keyboard-common` has the writer thread, the groups, the keep-alive, the memory and the
reconnect (`MsiKeyboardDevice`). Your driver package asks for it (`"requires": { "library": "msi-keyboard-common" }`)
and brings one class, a `MsiKeyboardProtocol` that builds the reports, and a driver of three lines.
`packages/msi-4-zone-keyboard` is one that streams and saves, `packages/msi-3-region-keyboard` one without a memory,
`packages/msi-one-color-keyboard` one whose controller keeps every color and so gets no stream,
`packages/msi-per-key-keyboard` one that answers every command.

**Which bytes may go out.** Send only commands whose meaning you know. Never try commands out to see what they do - some
of them write the controller's memory. Say in the protocol's summary what each command does, and give the controller its
line in the [list of controllers](controllers.md).

## 7. Build and run

```bat
powershell -ExecutionPolicy Bypass -File build\build.ps1
```

The build checks every package first; a broken rule stops it with a plain sentence. Then run your build **beside the
installed copy's data** - a development run (`--dev`) has its own data folder and touches nothing of the installed
copy:

```bat
powershell -ExecutionPolicy Bypass -File build\build.ps1 -Run
```

or `bin\rgb-manager-for-msi-laptops_windows.exe --dev`. Exit the installed copy first (tray icon › Exit): two copies
would both drive the lights, so a development run does not start while it runs.

Then, in the development run (Settings › General › **Developer mode** on: it shows the Developers tab):

1. **Settings › Developers › Hardware information**: your controller, the driver that took it, its report sizes.
2. **Settings › Developers › LED mapping tool**: make the device package (see [Device packages](device-packages.md)).
   It lights the LEDs through your `SendFrame`.
3. Restart; the zones appear on the start page. **Settings › Developers › Driver test bench**: section 8.

**Without the hardware** (or beside the installed copy, which a development run cannot share the controller with):
the screenshot run pictures a machine that has a controller of your driver and its first device package - every page,
the Hardware tab, the LED mapping tool and the test bench's automatic tests - and touches no hardware
(`DriverHost.NoHardware`, so a real driver's frames fail there; a simulated one's go through):

```bat
bin\rgb-manager-for-msi-laptops_windows.exe --ui-shots C:\temp\shots --ui-machine driver:your-controller
```

The PNG files land in the folder; the log (`%TEMP%\rgb-manager-for-msi-laptops-ui-shots-data\log.txt`) says which
zones were built (`UI shots: machine driver:… - zones: …`) and what the bench measured (`UI shots: the driver test
bench - …`). Every screenshot run starts that data folder afresh - the log of the run before is gone: copy the log
when you want to keep it. Runs with one `%TEMP%` folder go one at a time (a second one ends at once with exit code 4).
A run stopped by an error ends with exit code 5 and a line `UI shots: STOPPED BY …` in the log - search the log for
it, and for `FAILED`, `WRONG` and `Exception`. The screenshot run keeps a lock and a data folder of its own, so it can
run while the installed copy does. `--ui-machine driver:<id>,<id>` may name signal drivers too (see [Signal
drivers](signal-drivers.md)): they are the only ones made there, and the log's `UI shots: reading sources - …` line
shows what they say. The run uses the first device package of each named driver as if the user had chosen it: what
recognition itself would choose shows in a development run's Hardware information.

**Testing your code without the hardware.** Keep the protocol pure - the template's `BuildReports` makes the reports
of a frame and touches nothing - and test it with a small console program built with the app, the way
`tools\loop-selftest.csproj` builds the guides' templates into its test (a project of your own with `<ProjectReference
Include="..\rgb-manager-for-msi-laptops.csproj" />`, your test and your driver's files): hand it frames, compare the
bytes with your protocol's documentation. A writer thread can take its transport as an `IHidLink`
(`src/Core/Hid/IHidLink.cs`; `HidDevice` is the real one), so that the test gives it a recorder instead of the device
and checks what it sends and the pace it keeps (the bench measures only how quickly `SendFrame` returns - with a
thread of your own that is always quick): the loop self-test runs the SteelSeries hub so (`HubWriterTests`, its
`RecordingLink`). A driver that finds its own controllers: call `FindControllers` with a `new DriverHost()` in such a
test - on a machine without your device it must find nothing, quickly, and never throw. The template's own tests in
`tools\loop-selftest.cs` (search for `TemplateDevice`) show the pattern.

**A development run without any lighting hardware** can have the simulator as its controller: in the development
run's settings (`%LOCALAPPDATA%\RGB Manager for MSI Laptops (dev)\settings.json`, while the app is closed) add

```json
"DriverOptions": { "simulator": { "present": true } }
```

beside the other settings and start it again: a simulated 20 × 6 matrix is there, with its pages, the Hardware tab,
the LED mapping tool and the test bench. Take the line out, and after a session of a minute the app forgets it.

The checks of the repository. They send nothing to any controller, write only
into `%TEMP%` - what the self-tests build goes into a folder of their run there -, and can run beside the installed
copy:

```bat
powershell -ExecutionPolicy Bypass -File build\check.ps1 -All
powershell -ExecutionPolicy Bypass -File tools\loop-selftest.ps1
powershell -ExecutionPolicy Bypass -File tools\effect-selftest.ps1
```

The first ends with the spine alone: the engine and the drivers built without the app (`src/App`, `src/Ui`,
`src/Cli`), which a driver never uses - it may use the core and the engine only. `build\check.ps1` without `-All`
builds the app and the spine and nothing else while you work on your driver.

## 8. The driver test bench

Settings › Developers › **Driver test bench** tests a controller the app drives, against what its driver declares.
**Save report** writes its report as JSON and text.

| Test | Passes when |
|---|---|
| Zones red, green, blue | You see every LED of every zone in each color. |
| LED order | The light runs through each zone in its order (a keyboard row by row from its top left, a strip from its left end). |
| Frame rate | 600 pictures at the device's `MaxFps` (at most 60 a second): none fails, the hand-over median is below 5 ms and 95% are below 16 ms. It measures how quickly `SendFrame` returns - a writer thread of your own must keep its pace by itself (section 7). |
| Busy while the memory is written | (`PersistentTable` / `DevicePrograms`) The device says it is busy while its memory is written, and no picture fails. |
| Color table in the memory | (`PersistentTable`) A green table written into the memory shows green. |
| Program in the device | (`DevicePrograms`) A color cycle plays from the memory. |
| Key reaction | (`Reactive`) Keys light when pressed. |
| Rescan | (`IRescannable`) The stream goes on after the driver looks for its controller again. |
| Sleep and wake | (optional, by hand) The lights come back after the laptop wakes. |
| Capability honesty | Every capability declared passed at least one test (the ones the bench cannot measure are named). |

The tests that write the controller's memory ask first, and write the lighting from before back afterwards.

**In the screenshot run** (section 7) the bench runs what needs no eyes - the frame rate with 60 pictures instead of
600, the rescan, the capability honesty - and leaves the questions unanswered ("Incomplete"). A real driver's frames
fail there by design (no hardware): Frame rate, Rescan and Capability honesty say "Failed", and that is expected -
the run shows that the driver loads, opens its device and says what it can; the report that counts comes
from a development run with the hardware. **A simulated controller** cannot be looked at, and the bench's pictures go
to the device alone (the zone's own view goes dark meanwhile): leave its questions not run - its `Diagnostics()` may
say what it was sent last.

## 9. The rules

**The engine's rules - every driver MUST keep them** (so that drivers do not step on each other, and the app tells the
truth):

- A driver MUST talk only to the controllers it matched. It MUST NOT send anything while matching - or, for a driver
  that finds its own controllers, while it looks for them -, and never to another driver's device.
- A driver is never chosen by hand: it is matched by the hardware's identity.
- `Caps` MUST be honest. Declare only what the device does; the bench measures it.
- What affects the machine (writing the device's memory, the EC, system settings) MUST be declared in `Disclosure`.
  The user sees it; nothing is blocked.
- With `DriverHost.NoHardware`, a driver MUST NOT open any HID interface.
- Members MUST NOT throw and MUST NOT block the render thread (section 5 says what the engine does when one does).
- A driver MUST NOT change the `DeviceFrame` it is given.
- Drivers live only in the exe, as reviewed source code. The app never loads a driver from anywhere else.

**Our drivers' rules - a choice, not a requirement for yours.** The SteelSeries KLC and ALC drivers and the MSI EC
driver keep stricter rules of their own; they are explained here as advice, with the reason:

- Only documented commands; the command byte is never swept; no command that switches a persistent mode. *Why:* an
  undocumented output report silenced the ALC, and the state it set lived in the controller's own memory: it survived
  a full power drain and a BIOS reset, and only the recovery command brought the lights back (section 10).
- The EC is only read (MSI's `Get_*` WMI calls), but for one byte: the level of a keyboard light that nothing else can
  set (`msi-keyboard-light`), written only on laptops known to have it there. *Why:* a wrong EC write can harm the
  machine.
- No race with the vendor's software (MSI Center, Mystic Light); no change to Windows' power, display or sleep
  behavior. *Why:* the app should sit beside them, not fight them.

Another driver may write the EC, send its own commands or write the device's memory - its author decides, and
`Disclosure` tells the user.

## 10. Lessons from our drivers

Advice, not rules - what the SteelSeries drivers learned on the reference machine (the laptop the built-in drivers
were made on):

- **An unknown report can silence a controller - for good.** A scan sent the ALC an output report nobody here knew
  (`0C 00 LL`) and ended on `LL` = 01: the bar and the logo went dark. It was the controller's own brightness, 0 to 255,
  and the commit after it had kept it in the flash: the bar stayed dark through a full power drain (30 s on the power
  button) and a BIOS reset, accepted every write and lit nothing, until the same command with a higher level brought it
  back ([`tools/alc-recovery`](../../tools/alc-recovery/README.md) has the bytes). A power cycle is no way back.
  Name the report lengths in `match`, and send only what you know.
- **A controller can dim the colors by itself.** For months the GE68's red was about half as bright as the red its
  firmware shows on the Fn keys, and the note here said that no command reaches it. The controller scales every color,
  and the one report that sets the scale (`51 00 R G B`) was missing. Look at what a controller needs when it
  STARTS, not only when a color changes - and write "not found", not "not possible".
- **Busy after a commit.** The controllers need about 250 ms after writing their memory before a frame gets through;
  `IsBusy` tells the engine to hold frames back instead of losing them.
- **Keep-alive.** The engine sends an unchanged frame again every `FrameKeepAliveSeconds` (2 s), so a frame lost on
  the way, or wiped by something else that wrote the controller, comes back within that time.
- **Modern Standby.** The platform switches the keyboard off about a second after the display goes off; a memory write
  lights it again. `BlankedWithDisplay` lets the engine handle it, `BlankedHoldSeconds` says when the cut is over.
- **Some controllers come late.** The light bar's controller enumerates seconds after a boot: a driver whose device
  waited for recognition's path alone kept it dark for the whole session. Find an expected controller in `Rescan`: the
  app asks for it when Windows reports a device change, and every 2 s in the first minute while one is missing.
- **The first seconds after logon are restless.** On the reference machine the first frames after a boot did not
  always show - the app's start-up animation now waits until the stream runs calmly. And the lights the app had
  written went dark about 20 s after a sign-in: MSI Center's LEDKeeper (the Mystic Light module) writes the keyboard
  controller at every sign-in, after an unlock and after some device changes, and its runs end with a reset that left
  both controllers dark; with Mystic Light removed they stayed lit. The app can follow LEDKeeper and write the lighting
  again once after each of its runs (Settings › General; off by default: on the reference machine its newer
  version sends the controllers nothing) - a driver needs nothing for it but its `Reapply()`, which
  the engine calls then too (section 4). A streamed controller's memory is written under its stream only after the
  runs of a sign-in or an unlock: the runs that USB device changes start left a stream as it was, and a write under
  the stream blinks it. A rewrite at a fixed time after a connect does not know when such a program runs. Do
  not rely on the first second.
- **Programs live in the device, frames do not.** In-device animations go on after the app exits and through sleep;
  a stream ends with the app.
