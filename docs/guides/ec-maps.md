# EC maps

MSI laptops keep the processor's temperature, the fans' speeds, the fan boost (MSI calls it Cooler Boost), the
performance mode (MSI Center's scenario) and the Fn lock in their **embedded controller** (EC) - 256 bytes of memory
the app can read through MSI's own WMI channel. The app turns these readings into effects (the **Temperature** and
**Fan speed** effects of the System group) and trigger conditions ("**Fan boost on**").

Where each reading lives depends on the EC's **firmware family**, not on the keyboard: a byte that is the CPU
temperature on one family can mean something else on another. An **EC map** says, for one family, which byte is which
reading. It is data only - a `package.json` - and it is only ever *read*: the app's EC driver (`msi-ec`) never writes
to the EC. You make it inside the app, with the EC dump tool; no programming is needed.

Words used below:

- **Firmware** - the program inside the EC. Its version is a text such as `1A2BIMS1.101`; the EC dump tool shows it
  at the top of its left column. The **firmware family** is the part before the version number (`1A2BIMS`): every
  laptop whose firmware starts with it keeps its readings in the same bytes. Where the family ends is the maker's
  way of writing the text: the memory's driver reads it (`msi-ec` knows MSI's), and the tool fills in its answer -
  a suggestion, which you check before you keep it (a driver that cannot tell fills in nothing).
- **Dump** - one reading of the whole memory: every byte, under the name of the laptop's state at that moment
  ("Fan boost off").
- **Hexadecimal** - the tool shows bytes and addresses in base 16: `0x` and the digits 0-9 and A-F. `3A` is 58, `64` is
  100, `0x98` is the byte number 152. Windows' Calculator converts them (its Programmer mode).

Contents: [1. Find the bytes with the EC dump tool](#1-find-the-bytes-with-the-ec-dump-tool) ·
[2. The format](#2-the-format) · [3. Test and share](#3-test-and-share) ·
[4. When something goes wrong](#4-when-something-goes-wrong) · [5. Signal drivers](#5-signal-drivers)

---

## 1. Find the bytes with the EC dump tool

Settings › Developers (shown once Settings › General › **Developer mode** is on) ›
**EC dump and compare** › **Open the EC tool**. Reading the EC needs administrator rights
(Windows gives MSI's channel to administrators only). Without them the tool offers to switch
**Run with administrator rights** on: Windows asks for permission once, the app restarts (the tool closes - open it
again), and from then on every start runs with these rights without asking. To go back, switch it off: Settings ›
General.

The idea: read the whole memory, change **one** thing on the laptop, read it again - the byte that followed the change
is the one you look for. Reading each state **twice** tells which bytes change by themselves (temperatures, counters).

1. The left column shows the EC's firmware (`1A2BIMS1.101`) and the EC maps that fit it already.
2. Click in the box **The laptop's state now** and type the state yourself: `Fan boost off` (the gray text there is
   only an example). Press **Read now** (a read can take a few seconds: the EC answers byte by byte). Leave the name as
   it is and press **Read now** again: two reads with one name are one state read twice. Each read appears
   under **Dumps** with its name.
3. Switch the fan boost on (Cooler Boost in MSI Center, or the laptop's own Cooler Boost key). Type `Fan boost on`,
   **Read now** twice.
4. **Before the change** / **After the change** choose the two dumps compared (the tool picks the newest pair of two
   different states). The table shows the dump after the change:
   - **red**: changed between the two dumps - full red when both states were read twice and the byte held in each
     ("steady"), paler when it was seen once;
   - **amber**: changes by itself (it differed between two dumps of one state) - noise for a switch, but exactly
     where the temperatures and fans are;
   - `--`: could not be read.
5. The list beside the table has the changed bytes, steady ones first: `0x98   02 → 82 · bit 7 · steady` - only bit 7
   changed: what a yes / no signal looks like.
6. Click the byte, choose the **Signal** it is (**Fan boost (coolerBoost)**), and the entry appears as the map will
   write it: `"coolerBoost": { "address": "0x98", "bit": 7, "on": 1, "verified": true }`. **Add to the map**.
7. Repeat for the other readings. Under **The map**, the **Firmware** box holds the family the map fits - the tool
   fills it from the firmware (`1A2BIMS` for `1A2BIMS1.101`). At the bottom, **Map id** and **Name** are suggested
   from it too (`ecmap-1a2bims`). Press **Check**, then **Install on this laptop** or **Save as file**.

How each kind of reading is found:

| Signal | Kind | How |
|---|---|---|
| `coolerBoost`, `fnLock` | one bit (yes / no) | Read the state without it and with it; the byte where exactly one bit changed. "on" is that bit's value in the dump *after* the change (a bit that goes 1 → 0 is "on at 0"). |
| `cpuTemp`, `gpuTemp` | a number (°C) | These bytes change by themselves: they are **amber**, listed after the steady ones. Read while the laptop idles, then under load (a benchmark): the byte that rose with the load and whose value is a plausible temperature (`1E` → `50` is 30 → 80 °C). |
| `cpuFan`, `gpuFan` | a number (%) | Like the temperatures: the byte that rises with the load, in per cent of full speed. The fan boost need not show there - on the reference machine the fans' bytes are their curve's step, which the boost leaves as it is while it runs the fans at full speed; the `msi-ec` driver reads a fan at 100% while `coolerBoost` is on. |
| `scenario` | values | Name the dumps after the performance modes the `msi-ec` driver declares - `Extreme Performance`, `Balanced`, `Silent`, `Super Battery` (their ids, or their names in your language as its package gives them) - one dump per mode, switched in MSI Center (its scenarios). Choose the byte that changed and **Performance mode (scenario)**: each named dump gives its value. |

**Something that is not in the list** - a third fan, a battery charge limit, a USB power switch: choose **A reading of
its own**, the last line of the **Signal** list. Give it an English name and say what it is - a number with its unit
and its range, a switch, or one of several values - and it is in the list from then on, like the others: choose its
byte and add it. The map brings it along. Wherever the map is installed the trigger conditions offer it under the name
you gave ("Voltage regulator temperature at or above…"), and a number is in the **Laptop reading** effect as well. For
one of several values, name one dump after each value.

**Copy** / **Save** under the dumps give every dump as a hex table with the changes - paste it into an issue when a
reading is not clear. **Remove** forgets the dump selected in the list; the bin button beside **The map** removes the
selected entry of the map.

## 2. The format

```json
{
  "id": "ecmap-1a2bims",
  "type": "ecMap",
  "name": "MSI EC 1A2BIMS (Prima 16)",
  "version": "1.0.0",
  "requires": { "driver": "msi-ec", "minVersion": "1.2.0" },
  "firmware": ["1A2BIMS"],
  "description": "Which laptops it is for.",
  "readings": {
    "vrmTemp": { "kind": "number", "name": "Voltage regulator temperature", "names": { "tr": "Gerilim düzenleyici sıcaklığı" }, "unit": "°C", "min": 30, "max": 110 },
    "pumpSpeed": { "kind": "number", "name": "Pump speed", "unit": "rpm", "min": 0, "max": 6000, "step": 50 }
  },
  "signals": {
    "vrmTemp": { "address": "0x4A", "valid": [1, 120], "verified": true },
    "pumpSpeed": { "address": "0x41", "high": "0x40", "factor": 10, "verified": false },
    "cpuTemp": { "address": "0x68", "unit": "°C", "valid": [1, 120], "verified": true },
    "cpuFan": { "address": "0x71", "unit": "%", "max": 100, "verified": true },
    "coolerBoost": { "address": "0x98", "bit": 7, "valid": [0, 254], "verified": true },
    "fnLock": { "address": "0xD9", "bit": 1, "on": 1, "valid": [0, 254], "event": "0x22005C", "verified": true },
    "scenario": {
      "address": "0xD2", "with": "0xD4", "verified": false,
      "values": [
        { "value": "0xC4", "name": "extreme" },
        { "value": "0xC1", "with": "0x1D", "name": "silent" },
        { "value": "0xC1", "name": "balanced" }
      ]
    }
  }
}
```

| Field | Meaning |
|---|---|
| `firmware` | The texts the EC firmware version starts with on the laptops the map fits (`"1A2BIMS"` fits `1A2BIMS1.101`), without spaces around them. The map is used only there. A shorter text fits more firmware (`"1A2B"`): use it only when you know they all keep the readings in the same bytes, and say why in the `description` (the built-in `ecmap-15m1` does). |
| `signals` | One entry per reading, under its standard name - `cpuTemp`, `gpuTemp`, `cpuFan`, `gpuFan`, `coolerBoost`, `scenario`, `fnLock` - or under the id of one of the map's own `readings`. |
| `readings` | What the map brings beside the standard signals: what each one is - a number, a switch or a choice -, its name, and a number's unit and range or a choice's values. The fields are the ones of [a signal driver's](signal-drivers.md#readings-of-your-own). Each needs its entry in `signals`. A map with readings needs `msi-ec` 1.2.0 (`minVersion`). |
| `address` | The byte, `0x00`..`0xFF`. |
| `bit`, `on` | A yes / no signal (`coolerBoost`, `fnLock`): that bit, `0`..`7`, and its value when the signal is on, `0` or `1` (default 1; only with `bit`). A yes / no signal must have `bit`; a number (the temperatures, the fans) and the performance mode have none - a bit of them would read 0 or 1. The package rules refuse both mistakes, so a misspelled `bit` does not read the whole byte as the Fn lock. A yes / no signal whose byte is never 0xFF in your dumps takes `"valid": [0, 254]` (with `"on": 0`, whose byte is never 0x00 there: `[1, 255]`): the answer of a sleeping controller is then no reading instead of "on", as in the built-in maps. |
| `unit` | A text: `°C`, `%`. A reading of the map's own has its unit in `readings`. |
| `valid` | `[min, max]`, two whole numbers 0..255, the first not above the second: a byte outside is "no reading" (a sleeping controller answers 0 or 0xFF). With `high` the two are 0..65535 - the number of two bytes. It looks at what the memory holds, before `factor` and `offset`. |
| `max` | The reading is capped there (a fan in per cent): a whole number 0..255, or any number where `high`, `factor` or `offset` makes the reading another one than the byte. |
| `high` | A number of two bytes: the address of its upper one. The number is that byte × 256 + the one at `address`. |
| `factor`, `offset`, `inverse` | What the number is in the reading's unit: times `factor`, plus `offset` (a byte that holds tenths of a volt: `"factor": 0.1`; one that counts from 40 °C: `"offset": 40`). With `"inverse": true` the reading is `factor` *divided by* the number - a fan whose bytes hold the time one turn takes -, and the number 0 is no reading. A number's only. |
| `values`, `with` | An enumerated signal - the performance mode, `scenario`, or one of the map's `readings` that is a `choice`; they must have them, no other signal may: the first entry whose `value` - and, where it has one, whose `with` value compared with the byte at the signal's `with` address - matches gives the value (a value's `with` needs the signal's). Its `name` is the id of a value the driver declares (the `"values"` of `packages/msi-ec/package.json`: `extreme`, `balanced`, `silent`, `superBattery`), or that the reading's own `values` have; the package rules refuse another. When the byte at `with` cannot be read, an entry that needs it gives no value - the reading is missing, never another mode. Every `with` is an address `0x00`..`0xFF`. |
| `event` | The Fn lock only (the package rules refuse it on another signal: the `msi-ec` driver acts on no other signal's event): the MSI_Event code that says it changed, `0x` and up to 8 hexadecimal digits (32 bits); it is read again 150 ms later (`0x22005C`, sent after Fn+Esc on the reference machine). Without it the Fn lock follows within 30 s. |
| `verified` | `true` or `false`: `true` when the value was checked on a machine of this firmware. The tool's entry is when its byte changed between the two dumps compared, `false` when you chose a byte that did not change. Settings › Developers › Hardware information names a reading from an entry that is not verified under "not verified:", and the tool's list of the map marks it "(not verified)". |

**Two maps for one firmware.** A reading comes from the map whose `firmware` names the laptop's firmware most closely -
the longest text it starts with (`"1A2BIMS"` before `"1A2B"`) - and, of two that name it as closely, from the map
installed on this laptop (imported, or written by the EC dump tool) before one built into the app. So a map of your own
for your family corrects an address of a built-in map: give it the family's own text, as the tool suggests. A signal one
map leaves out is read from the next map that has it.

The EC dump tool writes `readings`, `address`, `bit`, `on`, `unit`, `values` and `verified`; add `valid` (a yes / no
signal's too: see `bit`, `on` above), `max`, `high`, `factor`, `offset`, `inverse`, `with` and `event` by hand where you
know them (Settings › Developers › **Open packages folder** has the installed map). The package rules refuse a field of
a signal they do not know (a misspelled `bitt`) and a field in another form than the table's.

## 3. Test and share

- After installing the map and restarting - with administrator rights, or there is nothing to read: Settings ›
  Developers › **Hardware information**, under "Reading sources", shows the readings (`EC sensors (1A2BIMS1.101 (flag
  0x01), map ecmap-1a2bims): cpuTemp 58 °C, …`) and the raw bytes behind them. Without the rights the line says "EC
  sensors: unavailable - MSI_ACPI: Access denied (administrator rights needed)": that is the rights, not your map.
- The trigger condition **Fan boost on**, or the **Temperature** / **Fan speed** effect on a zone's page, shows the
  reading live; a reading of the map's own is at the end of the trigger conditions, and a number in the **Laptop
  reading** effect.
- Share the `.rgbpkg` (**Add from a file** on another laptop of the same family), or send it in: an issue with the file
  attached ([Contributing](contributing.md)).

## 4. When something goes wrong

| You see | What it means | What to do |
|---|---|---|
| "Nothing changed between the two dumps." | The switch did not change a byte this family keeps - or the two dumps are of one state. | Check the names under Dumps: the two states need two different names. Switch the thing again and read again. |
| "Choose two different dumps." | Before and After are the same dump. | Choose two dumps of different states. |
| "More than one bit of 0x98 changed (02 → 83): a yes / no signal is one bit." | The byte holds more than this switch. | Look further down the list for a byte where one bit changed; or read both states twice more - a restless bit shows as amber. |
| A performance mode gives no value | The dumps are not named after the modes. | Name each dump exactly as the tool's hint lists the modes, one dump per mode. |
| "Read in … s. … bytes could not be read." | The EC did not answer some bytes (it sleeps, or the rights went). | Read again; the table marks those bytes `--`. |

## 5. Signal drivers

The EC maps are data for one signal driver, `msi-ec`: the code that reads MSI's embedded controller. Another source of
readings - another maker's sensors, a tool's shared memory - is a signal driver of its own: see
[Signal drivers](signal-drivers.md). A signal driver that reads a memory byte by byte (`IReadableMemory`) gets the EC
dump tool for free.

Our `msi-ec` driver only reads (MSI's `Get_Data` / `Get_EC`); another driver may do otherwise and says so in its
`Disclosure`, as the light driver `msi-keyboard-light` does. Both use the library package `msi-acpi`.
