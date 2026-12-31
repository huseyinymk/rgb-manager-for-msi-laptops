# Guides

**Not a programmer?** You need two guides, and both are done inside the app: [Device packages](device-packages.md)
(teach the app the lights of your keyboard, light bar or logo) and [EC maps](ec-maps.md) (the temperatures, fans and
switches of your laptop). Send the file the app makes as an issue ([Contributing](contributing.md)). The rest of this
page is for programmers.

RGB Manager for MSI Laptops is an **engine** and **packages**. The engine draws the effects, runs the layers and
triggers, keeps the profiles and decides when a controller is written; the packages tell it which hardware there is
and how to talk to it. Nothing in the engine knows a particular controller or laptop - the build refuses a driver's
namespace or a laptop model in `src/` (its MODULAR check). Adding a laptop, or a device unlike any the app knows, is
adding packages.

One laptop is the **reference machine** (a Raider GE68 HX, board MS-15M1): its keyboard, its light bar and logo and its
embedded controller are the ones the self-tests stand for. The other built-in packages are the drivers and lights of
MSI's other controllers ([the list of controllers](controllers.md)), two designs ([Device packages, section
7](device-packages.md#7-designs-and-zone-keyboards)), another EC family's map (`ecmap-15m2`), and the generic keyboards
and the simulator's matrix, which belong to no laptop. Only the reference machine's packages and the test tools
(`tools/reference-machine.cs`) know it.

| You want to… | Read | Code? |
|---|---|---|
| See whether the app has a driver for your laptop's controller, and which package | [The list of controllers](controllers.md) | No |
| Make the app know the lights of your keyboard, light bar or logo (the app finds the controller already) | [Device packages](device-packages.md) | No - the LED mapping tool writes the package |
| Tell the app where your laptop's embedded controller keeps a reading (temperature, fan, fan boost, Fn lock - or a sensor, switch or mode only your laptop has) | [EC maps](ec-maps.md) | No - the EC dump tool finds the bytes |
| Support a lighting controller the app does not find at all - a USB (HID) device, or one the embedded controller, a serial port or the network drives | [Light drivers](light-drivers.md) | Yes, C# |
| Add a source of readings (another maker's sensors, a monitoring tool), with readings the app has no name for if need be | [Signal drivers](signal-drivers.md) | Yes, C# |
| Use the lights from a terminal, a script or a shortcut | [The lights from a terminal](commands.md) | No |
| Send your work in | [Contributing](contributing.md) | - |

The package format is described by a JSON Schema: [`docs/schemas/package.schema.json`](../schemas/package.schema.json).
A light driver starts from the [template driver](template-driver), a signal driver from the
[template signal driver](template-signal-driver) - their code is compiled with every build, so it always matches the
engine.

## The kinds of packages

```text
packages/
  steelseries-klc/                                a light driver: code (driver/*.cs) + package.json
  steelseries-per-key-rgb-keyboard-1st-version/   a device package: the keyboard's keys and LEDs (data only)
  msi-ec/                                         a signal driver: reads MSI's embedded controller (code)
  ecmap-15m1/                                     an EC map: where one EC firmware family keeps its readings (data only)
  steelseries-common/                             a library: code two drivers share
```

- **Light driver** (`lightDriver`, code): finds a controller - by its USB ids, or by looking itself - and talks its
  protocol.
- **Device package** (`device`, data): one controller's lights - zones, LED ids, places, the drawing of a keyboard or
  a lid logo, the laptops.
- **Signal driver** (`signalDriver`, code): reads the machine (the MSI embedded controller; your sensors). Settings ›
  Developers lists them as "Reading drivers".
- **EC map** (`ecMap`, data): where an EC firmware family keeps each reading ("Embedded controller maps").
- **Library** (`library`, code): code two drivers share (`steelseries-common`; "Shared driver code").

Code comes **only with the app** (reviewed, built into the exe); data packages can also be imported by the user
(Settings › Hardware › **Add from a file**) and work without a new release.

**What needs no change of the engine:** a laptop, a keyboard, a light bar, a logo, a controller with a protocol of its
own, an embedded controller's layout, a source of readings, and a reading, switch or mode the app never heard of - it
comes with its package, and the trigger conditions, the gauge and the keys offer it
([Readings of your own](signal-drivers.md#readings-of-your-own)). **What does:** a new effect, a new shape of zone
beside keyboard, strip, matrix and point, and a trigger that is not a reading of the machine. Say in an issue what you
need it for.

## A driver of your own in one command

```bat
rem a source of readings: packages\acme-sensors, made from the template signal driver
powershell -ExecutionPolicy Bypass -File tools\new-driver.ps1 -Kind signal -Id acme-sensors -Name "Acme sensors" -Author you

rem a lighting controller: packages\acme-keyboard, made from the template driver
powershell -ExecutionPolicy Bypass -File tools\new-driver.ps1 -Kind light -Id acme-keyboard -Name "Acme keyboard controller"
```

It copies the template, gives it your id, names and namespace, and lists the lines to fill in. The new driver builds and
runs at once, reading or driving nothing until you have written your part. From there:

1. Fill in the `TODO` lines, with the guide beside you ([Signal drivers](signal-drivers.md), [Light
   drivers](light-drivers.md)).
2. `build\build.ps1 -Run` builds the app with your driver in it and starts it as a development run (exit the installed
   copy first). Settings › Developers (shown once Settings › General › **Developer mode** is on) › **Hardware
   information** says what the app found.
3. A light driver: Settings › Developers › **LED mapping tool** writes the device package of your keyboard or light bar,
   and the **driver test bench** checks what the driver says of itself.
4. `build\check.ps1 -All`. Once the package's content is settled, `build\check.ps1 -RecordPackageVersions` records it.
5. [Contributing](contributing.md): what to send, and what to say of your laptop.

## Build, run, test

Everything runs from a command prompt in the repository's folder. Nothing needs to be installed but the .NET 11 SDK
(https://dotnet.microsoft.com/download/dotnet/11.0).

```bat
rem build: checks every package, runs every check and self-test below (some minutes; -NoTests goes without them, and one
rem that fails stops the build), makes bin\rgb-manager-for-msi-laptops_windows.exe - the one file of the app -, checks the guides' snippets
powershell -ExecutionPolicy Bypass -File build\build.ps1

rem build without the tests and start it as a development run (its own data folder; the installed copy is not touched)
powershell -ExecutionPolicy Bypass -File build\build.ps1 -Run

rem every check of the repository - the package versions, the packages and their JSON schema, the guides' examples, the
rem Markdown lines, the dead-code scan, the language pack, the rules of the scripts and the sources - then the app, the
rem spine alone (the engine and the drivers built without the app) and every tool
powershell -ExecutionPolicy Bypass -File build\check.ps1 -All

rem the app and the spine and nothing else, while you work on a driver or the engine
powershell -ExecutionPolicy Bypass -File build\check.ps1

rem the self-tests (no hardware needed: they send nothing to a controller and write only into %TEMP% - what they build
rem from the sources goes into a folder of their run there -, and run beside the installed copy)
powershell -ExecutionPolicy Bypass -File tools\loop-selftest.ps1
powershell -ExecutionPolicy Bypass -File tools\effect-selftest.ps1

rem after a change of the engine: the reference machine still gets byte for byte what it got (the golden traces)
powershell -ExecutionPolicy Bypass -File tools\golden-trace.ps1 compare

rem after a change of a text the app shows: every text has its pair in every language pack, and every key of a pack is
rem a text of the code, once (Windows PowerShell 5.1 only - see Contributing, "Texts and the language packs")
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools\lang-check.ps1

rem screenshots of every page, without hardware and beside the installed copy: the pages of a driver's
rem controller (its first device package), its LED mapping tool and its test bench, as PNG files and a log
bin\rgb-manager-for-msi-laptops_windows.exe --ui-shots C:\temp\shots --ui-machine driver:your-driver-id
```

- **`--dev`** runs a build beside the installed copy's data: no installer window, the data folder
  `%LOCALAPPDATA%\RGB Manager for MSI Laptops (dev)`. It drives the real hardware, so it does not start while the
  installed copy runs - exit that one first (tray icon › Exit). It says so in a window (with `--quiet`: on the console)
  and ends with exit code 3. Without any lighting hardware, the simulator can be its controller ([Light drivers,
  section 7](light-drivers.md#7-build-and-run)).
- **`--ui-shots <folder>`** walks the pages off-screen, saves a PNG of each and a log
  (`%TEMP%\rgb-manager-for-msi-laptops-ui-shots-data\log.txt`), and exits. It touches no hardware, so it runs beside
  the installed copy. `--ui-machine driver:<id>[,<id>…]` pictures a machine with a controller of each named light
  driver; `--ui-lang tr` the Turkish pages. Each run starts its data folder afresh: copy the log to keep it. Runs with
  one `%TEMP%` folder go one at a time - a second one ends at once with exit code 4; runs with different `TEMP`
  folders (set `TEMP` and `TMP` for the run) may run side by side. A run stopped by an error ends with exit code 5 and
  a line `UI shots: STOPPED BY …` in its log. `--ui-scale <factor>` (0.5 to 5) draws the pages at another scale than
  the screen's, and `--ui-size <width>x<height>` sets the window's client area in the pixels of that scale; it is held
  to the smallest client area the app allows, 1100 x 700 at that scale (the window's frame comes on top of it, at the
  screen's own scale): ask for 1100x700 to see the smallest window. The log's first `UI shots: window` line says the
  size the run had, and whether `--ui-size` was held to the smallest one.

## The rules in one page

**Every package and driver (the engine's rules):**

1. A driver talks only to the controllers it matched by their hardware ids - or, for a driver that finds its own, the
   ones it found; it sends nothing while matching or looking.
2. A driver declares its capabilities honestly; the driver test bench measures them.
3. What a driver does to the machine (writing the device's memory or the EC, changing system settings) is declared and
   shown to the user - not forbidden.
4. Drivers are code in the exe only; data packages are checked before they are used and can do no harm.
5. With `DriverHost.NoHardware` (screenshots, tests) a light driver opens nothing.
6. A signal driver hands out its last reading at once; it never blocks the render thread.

**Our own drivers' choices (advice, not rules for yours):** only documented commands, never a swept command byte;
of the embedded controller one byte is written, the level of a one-color keyboard's light; no race with MSI's
software and no change to Windows' power, display or sleep behavior. [Light drivers](light-drivers.md) explains why.

## Trademarks

MSI's name and dragon emblem, SteelSeries, GitHub, and the laptop and product names the packages list belong to their
owners: the project uses the names only to say what a package fits, and GitHub's name and mark on the links to its
pages. The drawing of MSI's emblem, `logo.json` in the packages with a lid logo, and GitHub's mark in
`assets/github-icon.png` (the file as GitHub gives it out; the link buttons on Settings › About) are not covered by
the project's license. See [TRADEMARKS.md](../../TRADEMARKS.md).
