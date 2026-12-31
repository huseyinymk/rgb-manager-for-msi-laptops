# Signal drivers

A **signal** is one reading of the machine under a name - the processor's temperature, a fan's speed, the Fn lock, the
battery. Effects (a temperature gauge) and trigger conditions ("while the processor is at or above 80 °C") read signals
by name and never know where a reading comes from. A **signal driver** is the code that gives readings. The app has one
built in for what the system knows (the battery, the sound, the load, the lock keys… - on Windows and on Linux), and two
packages read MSI's embedded controller: `msi-ec` on Windows, with the help of [EC maps](ec-maps.md), and `msi-ec-linux`
on Linux, from the files of the msi-ec kernel driver. Another source - another maker's sensors, a monitoring tool, a USB
sensor - is a signal driver of its own.

The common readings have **standard names** (section 1). What your source has beside them - a sensor, a switch or a mode
nobody thought of - is a [reading of your own](#readings-of-your-own): your package says what it is, and the app's
conditions, gauge and keys offer it. The engine is not changed for it.

Is the laptop an MSI one, and the reading in its embedded controller? Then you need no driver at all: an
[EC map](ec-maps.md) is data, made inside the app, and it can bring readings of its own too.

As in [Light drivers](light-drivers.md), MUST / MUST NOT / SHOULD are rules, the rest explains them.

Contents: [1. The standard names](#1-the-standard-names) ·
[2. The folder and the package](#2-the-folder-and-the-package) ·
[3. The code, member by member](#3-the-code-member-by-member) · [4. Threads](#4-threads) ·
[5. Build and test](#5-build-and-test) · [6. The rules](#6-the-rules)

---

## 1. The standard names

A driver gives readings under these names (`SignalNames`, `src/Engine/Signals/Signals.cs`), in these units:

| Name | Unit | Given today by |
|---|---|---|
| `cpuTemp`, `gpuTemp` | °C of the processor / the graphics chip | `msi-ec`, `msi-ec-linux` |
| `cpuFan`, `gpuFan` | % of full speed (a laptop with one fan: `cpuFan`) | `msi-ec`, `msi-ec-linux` |
| `coolerBoost` | 1 = the fan boost is on (the fans at full speed; MSI calls it Cooler Boost), 0 = off | `msi-ec`, `msi-ec-linux` |
| `fnLock` | 1 = on, 0 = off | `msi-ec` |
| `scenario` | the performance mode: the index of its value among the values your package declares (`"values"`, section 2) | `msi-ec` (MSI Center's `extreme`, `balanced`, `silent`, `superBattery`), `msi-ec-linux` (the kernel driver's `eco`, `comfort`, `sport`, `turbo`) |
| `cpuLoad`, `memoryLoad`, `gpuLoad`, `diskActivity` | % | the system |
| `networkDown`, `networkUp` | bytes a second | the system |
| `battery` | % | the system |
| `charging`, `onAc`, `mute`, `micMute`, `capsLock`, `numLock`, `scrollLock`, `micInUse`, `cameraInUse`, `dgpuActive` | 1 / 0 | the system |
| `touchpadOff` | 1 / 0 | Windows (a Linux desktop keeps the touchpad's switch in a place of its own) |
| `volume`, `screenBrightness` | % | the system |

A new driver gives any of these, and readings of its own beside them (section 2). Use the standard name where one fits:
the effects and the conditions made for it (**CPU temperature at or above**, the **Temperature** effect) then work with
your driver too, and a profile made on another laptop works on yours.

The meanings are the standard's; how your source behaves is yours to say, in your package's `description`: MSI's
embedded controller, for one, reads the graphics chip's temperature as 0 while the chip is switched off.

When two drivers give one signal, they are asked in order - the system first, then the signal drivers by their ids - and
the first that has a reading answers. A driver that has none (not on this machine, not read yet) lets the next answer.
The pages offer a signal when one of the drivers that give it can read it here, dim it when one needs administrator
rights, and hide it only when none can: a driver that says `Unavailable` on a machine without its source hides nothing
another driver offers.

## 2. The folder and the package

```text
packages/
  your-sensors/                 the driver package (its id)
    package.json                "type": "signalDriver"
    driver/
      YourSensors.cs            ISignalDriver
```

Start from the [template signal driver](template-signal-driver): copy it to `packages/<your-id>/`, rename its
namespace (`RgbManagerForMsiLaptops.Packages.<YourDriver>`), its class and its id, name the signals your source gives
and write `ReadNow`. As it is, the template reads nothing. Every build compiles it against the engine (without putting
it into the exe), so it always matches the engine you copy it into. (`tools\new-driver.ps1` does the copying and the
renaming: [the guides' index](README.md#a-driver-of-your-own-in-one-command).) The build compiles every
`packages/*/driver/**/*.cs` into the exe; the engine finds your class by reflection - there is no list to add it to.

```json
{
  "id": "your-sensors",
  "type": "signalDriver",
  "name": "Vendor XY sensors",
  "version": "1.0.0",
  "author": "your-name",
  "license": "GPL-3.0-only",
  "description": "What it reads."
}
```

The fields are the ones every package has (`id`, `type`, `name`, `names`, `version`, `author`, `license`,
`description`), and the ones below. Your `version` stands for your code too: a change to the driver - its
`package.json` or its code in `driver\` - comes with a new version (`build\check.ps1 -All` refuses a package whose
content changed under the version it had; `build\check.ps1 -RecordPackageVersions` records the new one). The fields of
a signal driver's own:

| Field | Required | Meaning |
|---|---|---|
| `requires` | no | `{ "library": "…", "minVersion": "1.0.0" }` when your code shares a library package. |
| `otherSoftware` | no | Process names of other programs that use the same source, without ".exe"; the app names the ones running in its log and diagnostics, as other software reading the same sources. They change nothing else: they drive no lighting controller, so the app's start-up animation does not wait for them (a light driver's list makes it wait for a program that started less than 90 s ago). |
| `readings` | no | The readings your source has beside the standard signals: [below](#readings-of-your-own). |
| `values` | for an enumerated standard signal | The values of your enumerated signals, in the order of your readings: a reading is the index of its value. The standard has one enumerated signal, the performance mode (`scenario`); the package rules refuse `values` for any other name - its readings are numbers or 1 / 0, and a mode of your own has its values in `readings`. |
| `reasons` | no | The translations of the reasons your `Access` gives (section 3): each English sentence, word for word as your code gives it, and its translations by language code. |

The pages show your `Access` reason in the user's language only where your package translates it - the app's
language pack keeps no sentence a driver brings, so a driver added later brings its translations with it. Keep each
reason in a constant whose name ends in `Reason` (`msi-ec`'s `AdminReason`), and give the same sentence as the key:

```json
"reasons": {
  "Reading the embedded controller needs administrator rights: Windows opens MSI's channel to the controller to administrators only.": { "tr": "Gömülü denetleyiciyi okumak yönetici hakları gerektirir: Windows, MSI'ın denetleyiciye giden kanalını yalnızca yöneticilere açar." }
}
```

A sentence your package does not translate comes from the app's language pack if it has it (see
[Contributing](contributing.md#texts-and-the-language-packs)), else it is shown in English. `tools\loop-selftest.ps1`
holds that every built-in driver's `…Reason` constant has its Turkish here.

A driver that reads data packages of its own (as `msi-ec` reads the EC maps) finds them in the package store its
constructor gets: data packages name it in `"requires": { "driver": "your-sensors" }`.

### Values of a standard mode

An enumerated signal - a performance mode - has values that only your source knows. Declare them in `package.json`;
the trigger condition **Performance mode is** offers them, the **Key indicators** effect gives each one a
color on the keyboard's performance-mode key (a keyboard package's `"fn": "performanceMode"`), and the pages show
their names in the user's language:

```json
"values": {
  "scenario": [
    { "id": "quiet", "name": "Quiet", "names": { "tr": "Sessiz" }, "color": "#1e5aff" },
    { "id": "boost", "name": "Boost", "names": { "tr": "Güç" }, "aliases": ["Turbo"], "color": "#ff1e1e" }
  ]
}
```

| Field | Meaning |
|---|---|
| `id` | What your readings mean and what saved trigger conditions keep: a small letter, then letters and digits. MUST NOT change once your package has shipped - a profile that says `"quiet"` means it for good. |
| `name`, `names` | The name people see, in English, and its translations by language code. |
| `aliases` | Other names people use for it: the EC dump tool reads a dump named so as this value. |
| `color` | `#rrggbb`: the color that stands for the value where a key shows it - the **Key indicators** effect's performance-mode key starts with it, and the user can pick another. Without it the key shows white. |

The app reads them from your package: your code only gives the value at index *i* as the reading *i*. (Code that needs
them, to find a value's index by its id, reads them with
`SignalValue.FromPackage(store.Find(PackageId), "scenario")`.) An EC map's `values` name these ids.

### Readings of your own

A reading no standard name is for has an id of its own. Declare it in `package.json`, name the id in your `Signals`, and
give its readings like any other's - that is all:

```json
"readings": {
  "vrmTemp": { "kind": "number", "name": "Voltage regulator temperature", "names": { "tr": "Gerilim düzenleyici sıcaklığı" }, "unit": "°C", "min": 30, "max": 110 },
  "usbPower": { "kind": "yesNo", "name": "USB power sharing" },
  "gpuMode": {
    "kind": "choice", "name": "Graphics mode",
    "values": [ { "id": "hybrid", "name": "Hybrid" }, { "id": "discrete", "name": "Discrete", "color": "#ff1e1e" } ]
  }
}
```

| `kind` | Your reading is | The app offers |
|---|---|---|
| `number` | the number, in your `unit` | The conditions **… at or above** and **… at or below**; the **Laptop reading** effect (a gauge, a bar or a brightness of it, between `min` and `max` unless the user sets other ends). |
| `yesNo` | 1 = on, 0 = off | The conditions **… on** and **… off**; a keyboard package may name the id as a key's `indicator` or `fn` ([Device packages](device-packages.md)), and the **Key indicators** effect then lights that key. |
| `choice` | the index of its value in `values` | The condition **… is**, with the values; a key's `fn` as above, in the value's color. |

| Field | Required | Meaning |
|---|---|---|
| the id | yes | A small letter, then letters and digits (at most 40), and not a standard name. MUST NOT change once your package has shipped: saved profiles keep it. |
| `kind` | yes | `number`, `yesNo` or `choice`. |
| `name`, `names` | `name` | What people read, in English, as a sentence starts ("Voltage regulator temperature"), and its translations by language code. The app puts its own words around it ("Voltage regulator temperature at or above 90 °C"), in the user's language. |
| `min`, `max` | a number | The lowest and the highest value it has in use: the ends of its gauge and of a condition's mark. A reading outside them is shown as the end. |
| `unit` | no | A number's unit, at most 12 characters (`°C`, `rpm`, `W`). |
| `step` | no | What a condition's mark moves by: 1, or 0.1 where the range is less than 10. |
| `margin` | no | How far past its mark a reading comes back before a condition lets go, so that the lighting does not flicker around the mark: a 25th of the range (at most half the way from the mark to the end of the range). |
| `values` | a choice | Its values, 1 to 32, in the order of your readings - the fields are the ones of the table above. |

Two packages may declare one id: it is then one reading with two sources, and the package rules want the same `kind` and
`unit` in both - so a driver for another laptop can give the `vrmTemp` an EC map already has. A name in your `Signals`
that is neither standard nor declared is said in the app's log at the start, and nothing shows it.

A profile that uses a reading of your own opens on every copy of the app. Where your package is not there, its condition
does not hold, the trigger editor still shows it (under its id) so that it can be taken out, and nothing of it is lost
when the profile is saved.

## 3. The code, member by member

The class MUST have a public constructor that takes the `PackageStore`, or one without parameters. The app makes the
driver once, at its start; the constructor MUST return at once and MUST NOT throw - start slow work on a thread of
your own.

| Member | What the app expects |
|---|---|
| `Id` | The `"id"` of your `package.json`. A driver whose id has no `signalDriver` package is left out. Declare the id as `public const string PackageId` too (the template does): the app reads it before it makes your driver, and does not make it at all where the package is missing. |
| `Disclosure` | What the driver does to the machine beyond reading: `WritesEc`, `ChangesSystemSettings`, or `None`. Shown to the user, never blocked. |
| `Signals` | The names your source can give on some machine: standard ones, and the ids of your package's `readings`. The app asks you for these, and only these. |
| `Access(out reason)` | `Available`; `NeedsAdmin` (the pages dim what needs the signal and offer to restart the app as administrator); `Unavailable` (the pages hide it). The reason is one English sentence, and it is the only explanation the user gets: a click on a dimmed effect option, trigger condition or the EC dump tool's **Read now** shows it, in the user's language where your package translates it (`"reasons"`, section 2 - the app's language pack keeps no sentence of a driver). Say what cannot be read and why - `msi-ec`: "Reading the embedded controller needs administrator rights: Windows opens MSI's channel to the controller to administrators only." Effects and conditions never add a sentence of their own about your source. Say `NeedsAdmin` once a look was refused for the rights, not before: at the first `Access`, start the look and wait for it a short while (`msi-ec` waits 250 ms at most in all - a page is built once, with the answer it gets then, so a look answered later dims nothing until the page is built again); while there is no answer, say `Available` with `Probe` null ("could not look yet"). `Unavailable` only when your source has none of its signals here. |
| `Probe()` | The signals *this* machine has, as far as you know - cheap, no reading here: `new SignalInfo(name, verified, null)`. (The last one names the ids of an enumerated signal's values where no package declares them.) `verified`: the reading was checked on a machine of this kind (Settings › Developers › Hardware information names one that was not under "not verified:"); a reading is in the unit of its name (section 1), or of your package's `readings`, so there is no unit to give. `null` = you could not look yet (the pages offer the signals; the first reading tells). A signal missing from the list is hidden. The app keeps the answer for two seconds. Check early whether your source is there at all (a quick look on your thread after the start) and answer `null` until you know: the template offers its signals on every machine until one is read. |
| `TryGet(signal, out value)` | The last reading, **at once**: the render thread asks every frame. false = none. Asking is wanting: keep a signal sampled while it is asked for; one nobody asked for in about five seconds need not be read any more. |
| `SignalEvent` | Raise it (any thread) with a signal's name when a reading changed at once and must be seen now - the Fn lock toggled. The app then evaluates the triggers that read it and renders at once. Most readings need none: they follow within your sampling interval. The template's are such readings: it raises nothing and declares the event with empty `add { }` / `remove { }`; a driver of a switch declares it as a field and raises it (below). |
| `Diagnostics()` | A line for Settings › Developers › Hardware information ("Reading sources") and **Copy diagnostics**. |

The template's `TryGet` and `Probe`:

<!-- from: template-signal-driver/driver/TemplateSignalDriver.cs -->
```csharp
public bool TryGet(string signal, out double value)
{
    Want(signal);
    lock (_lock) return _last.TryGetValue(signal, out value);
}
```

<!-- from: template-signal-driver/driver/TemplateSignalDriver.cs -->
```csharp
public SignalInfo[] Probe()
{
    lock (_lock)
    {
        var list = new List<SignalInfo>();
        foreach (string s in Provided)
            if (!_tried.Contains(s) || _found.Contains(s)) list.Add(new SignalInfo(s, false, null));
        return list.ToArray();
    }
}
```

A switch the user flips is told at once: `msi-ec` reads the Fn lock's byte, and when the reading is new or differs
from the last one, it raises `SignalEvent` with the signal's name - outside its lock, with the handler's exceptions
kept to itself:

<!-- from: ../../packages/msi-ec/driver/MsiEcDriver.cs -->
```csharp
bool had = v.TryGetValue(SignalNames.FnLock, out before) && !double.IsNaN(before);
SetValue(SignalNames.FnLock, ok ? reading : double.NaN);
if (ok && (!had || before != reading))
{
    Action<string> h = SignalEvent;
    if (h != null) { try { h(SignalNames.FnLock); } catch { } }
}
```

Optional interfaces:

- `IDisposable` - the app's exit: let go of what you hold (a thread, a WMI watcher).
- `IDriverOptions` - `SetOptions(options)`: the options the settings keep for your driver (`settings.json` ›
  `"DriverOptions"` › your id), handed over once, right after the driver is made and before its first reading (an
  empty dictionary when there are none). Values someone puts there by hand; the app never writes them for you.
- `IStartNotes` - `StartNotes`: short English lines for the app's log once you are made and have your options (a data
  package you could not read, an option you did not take). Empty when all is well.
- `ISignalValues` - `ValuesOf(signal)`: the values of an enumerated signal, when they are not simply the ones your
  package declares (`msi-ec`: its signals' values come from the EC maps too). Known without looking at the machine - the
  trigger editor offers them, and shows a saved condition's value, also while `Probe` is `null` and without the rights
  to read. `null` for any other signal: the app then takes the package's. The template has none, and most drivers need
  none.
- `IReadableMemory` - a source whose readings live in a small memory read byte by byte (the EC's 256 bytes): the EC
  dump tool (Settings › Developers) then works with your driver too. READ ONLY by contract.
- `IFirmwareFamily` - `FirmwareFamily(firmware)`: the firmware family your memory's firmware string names (the part
  the machines with the same memory layout share: an EC map's `"firmware"`), `""` when you cannot tell. The EC dump
  tool fills it in for a new map; without it the user types it.

## 4. Threads

| Member | Called from | Rule |
|---|---|---|
| `TryGet` | the render thread, every frame; the pages | MUST NOT block and MUST NOT read the hardware: hand out the last reading. |
| `Probe`, `Access` | the pages (UI thread) | Cheap: what you know, no reading on this thread. The one exception is the first `Access`, which may start your look on a thread of your own and wait for it a short while (section 3: `msi-ec` waits 250 ms at most in all); every later call answers at once. |
| the constructor | the app's start | Returns at once. |
| everything else | any thread | Members MUST NOT throw; the app guards every call anyway. |

Read on a thread of your own (the template's `Sample`), at the pace the reading needs: a temperature once a second is
plenty; a switch the user flips is better told at once with `SignalEvent`.

## 5. Build and test

```bat
powershell -ExecutionPolicy Bypass -File build\build.ps1
powershell -ExecutionPolicy Bypass -File build\check.ps1 -All
```

Then a development run (`build\build.ps1 -Run`, or `bin\rgb-manager-for-msi-laptops_windows.exe --dev`; exit the
installed copy first), with Settings › General › **Developer mode** on (it shows the Developers tab):

1. **Settings › Developers › Hardware information**, "Reading sources": your `Diagnostics()` line.
2. A trigger condition that uses your signal ("while the processor is at or above …") or a gauge effect shows the
   reading live. A reading of your own is at the end of the trigger editor's list, under the name you gave it, and a
   number in the **Laptop reading** effect of the System group.
3. Change the thing you read (load the processor, flip the switch) and watch the reading follow.

The screenshot run (`--ui-shots`) makes the signal drivers as a normal start does when it pictures the reference
machine (no `--ui-machine`): yours runs there too, so it MUST only read. On a named machine only the signal drivers
`--ui-machine driver:<id>,<id>` names are made - `bin\rgb-manager-for-msi-laptops_windows.exe --ui-shots C:\temp\shots
--ui-machine driver:your-sensors` - and the log (`%TEMP%\rgb-manager-for-msi-laptops-ui-shots-data\log.txt`) has their
`Diagnostics()` in its line `UI shots: reading sources - …`. On a machine without your source it must say so there,
not fail.

## 6. The rules

**The app's rules - every signal driver MUST keep them:**

- `TryGet` never blocks; members never throw.
- Never write to the machine to find something out: read, change one thing on the laptop (a key, a mode in the vendor's
  program), then read again.
- What the driver does to the machine beyond reading is declared in `Disclosure`. Nothing is blocked; the user sees it.
- A reading is in the unit of its name (section 1), one of your own in the unit you declared; a yes / no signal is 1
  or 0.
- `Signals` and `Probe` are honest: a signal the machine does not have is not offered.
- Drivers live only in the exe, as reviewed source code.

**Our drivers' choices - advice, not rules:** the built-in drivers only read (`msi-ec`: MSI's `Get_Data` / `Get_EC`,
never `Set_*`), and they do not change Windows' power, display or sleep behavior. Another driver may write, and says
so in its `Disclosure`.
