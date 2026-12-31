# Device packages

A **device package** tells the app which lights a lighting controller has: its zones (a keyboard, a light bar, a
logo…), the LED id of every light, where each light sits, and which laptops have it. It is **data only** - a
`package.json` and, if you like, the drawing of a keyboard or a lid logo. No code, nothing to compile,
nothing that can harm the laptop: a wrong package only puts a light in the wrong place on the screen. You make it
inside the app, with the LED mapping tool; no programming is needed.

Words used below:

- **LED id** - the number the controller knows one light by (`0x29`, in hexadecimal: `0x` and digits 0-9 and A-F).
- **Board code** - your laptop's mainboard model, such as `MS-1A2B`. Settings › Developers › **Hardware information**
  shows it on its first lines ("board MS-…"). MSI puts the same keyboard into several laptops; the board code tells
  them apart.
- **Zone** - one part the controller lights: a keyboard, a strip (a light bar), a matrix (a grid of lights), a point
  (one light, a logo).

**Settings › Developers** stands in the settings once Settings › General › **Developer mode** is on.

Contents: [Which case are you in?](#which-case-are-you-in) ·
[1. Packages are named after the part](#1-packages-are-named-after-the-part) ·
[2. Make one with the LED mapping tool](#2-make-one-with-the-led-mapping-tool) ·
[3. The format, field by field](#3-the-format-field-by-field) · [4. The rules](#4-the-rules) ·
[5. Test it](#5-test-it) · [6. Share it](#6-share-it) · [7. Designs and zone keyboards](#7-designs-and-zone-keyboards) ·
[8. When something goes wrong](#8-when-something-goes-wrong)

---

## Which case are you in?

Open **Settings › Hardware**. Each lighting controller the app found has a card.

| The card says | What it means | What to do |
|---|---|---|
| a package's name | Your laptop is known. | Nothing - or **Check** that the right keys light (section 5). |
| a package's name and "general layout" | The app found your controller and shows a standard keyboard for it. Effects work, but keys may sit in the wrong place. | Make a package for your laptop (section 2), starting from that layout. |
| "Choose the one that is yours." | Several packages fit the controller; none names your laptop. | **Choose another** and try them; if none fits, make one (section 2). |
| "Not recognized" and "Its lights are not known yet." | The app found the controller and has a driver for it, but knows none of its lights, so it does not light it yet. | Make one (section 2), starting from *Nothing*. |
| "Its driver could not open it" | A package was chosen, but the controller's driver refused it, failed while opening it, or has no code in this copy of the app. The start's `Recognition:` line in the log (Settings › Developers › Diagnostics › **View log**) says which. | Changing the package does not help: the package is not the problem. Report it with that log line ([Contributing](contributing.md)). |
| "It has no lighting zone" | The driver opened the controller, but not one zone could be made of the chosen package. The `Recognition:` line says why. | **Choose another**, or fix the package (section 2) - here the package is the problem. |
| "No lighting controller was found on this laptop." (no card at all), and the app starts on its **Setup** page | No driver of the app takes your controller. | Look in the [list of controllers](controllers.md) whether it is there. A **driver** is missing, and that needs code: [Light drivers](light-drivers.md). Not a programmer? Say so in an issue ([Contributing](contributing.md)) with the setup page's **Device details** pasted in (**Copy**). The settings open meanwhile: the [EC map](ec-maps.md) of the laptop needs no light. |

The **?** button at the top of the window turns on the explain mode: then a click on any button or field tells what it
does. Use it in the tools below whenever a control is not clear - and on a controller's name, for its package's version,
why that one was chosen, its zones and its USB ids.

## 1. Packages are named after the part

A package describes one **part** - one controller's lights - not a laptop. The per-key keyboard of the laptop the
built-in drivers were made on (the *reference machine*) is `steelseries-per-key-rgb-keyboard-1st-version`; its light
bar and lid logo (one controller drives both) are `matrix-bar-logo-1st-version`. A laptop is simply the parts that are
found on it. When MSI puts the same keyboard into another laptop, the package does not change: the new laptop's board
code is added to its `boards` list.

- One package per controller. A controller that drives two things (the SteelSeries ALC: the bar and the logo) has one
  package with two zones.
- The id says what the part is: `<kind>-<generation>`, small letters, digits and dashes, at most 60 characters
  (`steelseries-per-key-rgb-keyboard-2nd-version`, `24-zone-rgb-keyboard-1st-version`). The kind is MSI's own name for
  the keyboard or bar (the laptop's specifications list it); the generation tells apart two parts of that name that are
  built differently. It is not the package's version number (`1.0.0`, which counts your edits). Not sure which it is?
  Say so when you send the package.

## 2. Make one with the LED mapping tool

The tool makes the package for you by lighting the controller's LEDs one at a time and asking which one lit. It sends
**volatile frames only**: the tool's pictures are never written into the controller's memory (a zone that plays from
that memory gets a dark lighting written there for the time, and its own lighting back), and the lights come back as
they were when you close the tool. (Settings › Developers also has a **Raw command console**: a package does not need
it - leave it alone.)

1. Open **Settings › Developers**. In the **LED mapping tool** card, choose the controller and press **Open the
   mapping tool**. (If the card says "No lighting controller was found on this laptop.", see
   [Which case are you in?](#which-case-are-you-in).)
2. The tool opens with the controller's own package when it has one; the lines at the top of the left column say what
   it started from ("Started from …"). To start from something else, scroll to the **bottom of the left column**:
   **Start from** lists this controller's package, the designs (keyboards without LED ids, section 7) and **Nothing -
   add the zones yourself**. Choose one and press **Start**. The names in that box are cut short: after Start, the line
   "Started from …" gives the full name. Start forgets what you mapped so far; it asks first.
3. Map each zone (below). What you map stays until the app closes, even if you close the tool - but not longer: save
   it (step 5) before you restart the app or switch **Run with administrator rights** on.
4. At the bottom of the tool, fill in **Package id** and **Name**. Started from a package or a design, the id is that
   package's own: what you map is its next version, and once installed it takes the built-in package's place on this
   laptop (keep the id to improve the package; give another one for a package of your own). Started from *Nothing*,
   the tool suggests an id made from the zones and your laptop's board code (`keyboard-ms-1a2b`): fine for your own
   laptop. To share the package, name the part instead (section 1). The package also names your laptop's board and
   product by itself, so that the app chooses it on laptops like yours - a generic package saved by the tool becomes a
   package for this laptop (to keep one generic, edit its `package.json` by hand).
5. Press **Check** (the tool's Check: it applies the rules of section 4 and says what is still missing; the Hardware
   page has another **Check**, which lights keys). Then **Install on this laptop** (the app uses the package from the
   next start and offers to restart) or **Save as file** (one `.rgbpkg` file, to keep or to share).

### A keyboard

**Started from a package or a design?** Your keyboard is already in the **Zones** list: click it. **Started from
Nothing?** In the box beside **Add zone** choose *Keyboard*, then press **Add zone** (that box only picks the kind of a
new zone). A new keyboard is the standard layout of the controller's driver - every key with its legend, key code and
row, but no LED id.

**Does one LED color many keys?** Then say in **Light zones** (under the zone's name) how many zones the keyboard
lights in: 3, 4, 24… - or 1 when the whole keyboard has one color. The finder then asks for every key of a zone
([section 7](#7-designs-and-zone-keyboards)). A package or a design of such a keyboard, and the general layout of its
driver, has the number already. 0 = every key has a LED of its own.

Make the keyboard on the screen look like yours:

- **Delete key** (or Del) removes a key yours does not have. **Add key** adds one it lacks (a Copilot key).
- Drag a key to move it; the handle at the bottom right corner of the selected key resizes it. The arrow keys move the
  selected key by 1/20 of a key; Shift + arrows resize it.
- Keys may touch but not cover each other. Keys that do are marked in orange and named under the keyboard; you can
  still drag a key across another one, but **Check** and saving refuse the package until they are apart (the rule in
  [4. The rules](#4-the-rules)).
- A package with a `drawing` of its own (section 3; the reference machine's keyboard has one) keeps it, and its keys
  follow yours when the package is saved: a key you add, and a key whose code you correct or that you move or resize,
  gets a plain cap in the drawing's style at its place - its label in the drawing's lettering (where the lettering has
  its letters), and the dot of a key with an indicator light - instead of its drawn one; a key you delete leaves the
  drawing. A drawn cap that goes takes the `marks` on it along; a drawn key the zone never had stays. To give such a
  key its own look again, edit `drawing.json` by hand.
  To map a keyboard whose keys differ, start from a design or from *Nothing* (a new keyboard zone is the driver's
  standard layout, drawn from its keys).

Then give every key its LED:

1. The range of ids to try is at the top right, in the two boxes beside **Ids**: the first and the last id. The driver
   gives the usual range, e.g. `0x00` and `0xFF`. Press **Start finding**.
2. One LED lights on the laptop. **With the mouse, click the same key on the screen.** Do not press the
   lit key on the keyboard: while the finder runs, Enter, Space and Backspace are the tool's own answers.
3. A **blue frame** marks the key the package already gives this id. If that is the key that lit, press **The marked
   one** (Enter). If another key lit, click that one: the id moves there.
4. If nothing lit, press **Not seen** (Space). A key that had this id loses it.
5. The finder goes on to the next id. The arrow button beside the answers (Undo; Ctrl+Z, while finding also
   Backspace) takes a step back. **Pause** stops the finder, **Go on** continues. It ends with "Every id from 0x00 to
   0xFF was tried."

**Key code** is the physical key, its USB code (`0x04` = A, `0x29` = Esc): a pressed key finds its light through it.
Keys of the standard layout have theirs already; only keys you added, or whose code is empty, need one - Check names
them. **Press the key** reads it from the keyboard. Fn and the keys Windows keeps to itself never reach the app: type
their code in. Fn has no USB code; the built-in keyboard uses `0xF0` for it (a code no other key has), and `0x66` for
the power key. The Copilot key types Win + Shift + F23: its code is F23's, `0x72`. The designs give these three keys
these codes. When the driver says its LED ids *are* the key codes (as the built-in SteelSeries keyboard controller
does), the tool fills the key code from the LED it found.

**Legend** is only for keys that type no character (Esc, F1, Shift): a key that types one shows the character of the
layout set in Settings › General › **Key legends** - by default the keyboard's own print when its package names one
(`print`, section 3), otherwise the Windows keyboard layout; or a layout the user picks there -, so one package fits
TR, US and DE keyboards alike. **Row** is the key's row for effects that
go row by row (0 = the top row).

### A strip (a light bar)

Add a *Strip* zone (the box beside **Add zone** › Strip › **Add zone**). Keep the **Zone id** the tool gives the
laptop's light bar: `bar`. The strip starts **empty** - you do not need to know how many LEDs it has:

1. **Start finding.** Each time a LED lights **on the strip**, press **Add to the strip** (Enter): the id goes to the
   strip's right end. A LED elsewhere (the logo, a key): **Not seen** (Space).
2. When every id was tried, the strip has as many lights as it has LEDs.
3. **Run along** lights them one after another: the light must run from the left end to the right end. If it runs
   the other way, press **Reverse order**; a single light out of place is dragged to where it belongs; one added by
   mistake goes with **Remove light**.

**Light the first**, **Light the last** and **Light all** show the ends and the whole strip. **Lights**, **Ids from**,
**+1** / **-1** and **Fill** are a shortcut for a strip whose ids simply count up (or down) from one end: Fill gives
the lights `Ids from`, then one more (or one less) each. It overwrites the ids the finder found - use it only when you
know the ids count so. **LED id** shows, and lets you type, the id of the selected light.

### A matrix, a point

A *Matrix* is a grid (**Columns**, **Rows**): click the cell that lit. A light bar made of a grid of lights is a
matrix too: set its **Zone id** to `bar`, so that profiles find it. A *Point* is one LED (a logo): press **Give it to
the point** (Enter) when it lights.

## 3. The format, field by field

A package is a folder with a `package.json` (and its picture or drawing file). The mapping tool writes it for you;
you need this section to fix something by hand, to review a package - or to write one by hand, for a controller you
cannot map on the hardware (a simulated one, `packages/simulator-matrix`) or a generic layout. The JSON Schema is
[`docs/schemas/package.schema.json`](../schemas/package.schema.json) - an editor that knows JSON Schema (VS Code does)
checks the file as you type when it starts with `"$schema": "../../docs/schemas/package.schema.json",` right after the
opening brace. The app ignores that line; it works in a package of every type (a driver's too).

The packages you installed are in the app's packages folder: Settings › Developers › **Open packages folder**.

```json
{
  "id": "rgb-light-bar-logo-1st-version",
  "type": "device",
  "name": "RGB Light Bar + Lid Logo (1st version)",
  "names": { "tr": "RGB Işık Çubuğu + Kapak Logosu (1. sürüm)" },
  "version": "1.0.0",
  "author": "your-name",
  "license": "GPL-3.0-only",
  "requires": { "driver": "your-controller", "minVersion": "1.0.0" },
  "boards": ["MS-1A2B"],
  "products": ["Prima 16*"],
  "description": "What it is, and which laptops have it.",
  "zones": [
    { "id": "bar", "type": "strip", "name": "RGB Light Bar", "names": { "tr": "RGB Işık Çubuğu" },
      "words": { "label": "Light bar", "inSentence": "light bar",
                 "tr": { "label": "Işık çubuğu", "inSentence": "ışık çubuğu" } },
      "size": [10, 1], "segments": 3, "leds": [1, 2, 3, 4, 5, 6, 7, 8, 9, 10] },
    { "id": "logo", "type": "point", "name": "Lid Logo", "names": { "tr": "Kapak Logosu" },
      "size": [1, 1], "leds": [0], "drawing": "logo.json" }
  ],
  "check": ["bar:1", "logo:0"]
}
```

Complete packages to read beside this one: `packages/matrix-bar-logo-1st-version` (a strip of 52 LEDs and a point
with a lid logo), `packages/steelseries-per-key-rgb-keyboard-1st-version` (a keyboard with a drawing of its own,
`drawing.json`), `packages/keyboard-generic` (the standard keyboard layout of the SteelSeries keyboard controller,
for a laptop no package names) and `packages/simulator-matrix` (a matrix).

### The package

| Field | Required | Meaning |
|---|---|---|
| `id` | yes | Small letters, digits and dashes; named after the part (section 1). |
| `type` | yes | `"device"`. |
| `name` | yes | The name the app shows, in English. |
| `names` | no | Translations of the name: `{ "tr": "…" }`. |
| `version` | yes | `1.0.0`. A newer version replaces an older one with the same id. |
| `author`, `license`, `description` | no | Who made it; the license it is passed on under, by its SPDX name (a package made from one of the app's keeps the app's, `"GPL-3.0-only"`); what it is and which laptops have it. |
| `requires` | yes | `{ "driver": "<light driver id>", "minVersion": "1.0.0" }` - the driver whose controller this is. |
| `boards` | no | Board codes of the laptops that have this part (`"MS-1A2B"`; Settings › Developers › Hardware information shows yours). The strongest hint for recognition. |
| `products` | no | Product names; a trailing `*` matches the rest (`"Prima 16*"`). |
| `families` | no | Product families (`"PR"`): the weakest hint. |
| `controllers` | no | Which of its driver's controllers the package is for, by their USB ids (`["1038:114B", "1038:114D"]`): it is offered on these alone. For a driver of several controllers that have other numbers of lights, where the laptop's name does not tell them apart - the board code `MS-15M1` is a laptop with a bar of 52 lights and one with 54. Without it the package is for every controller its driver drives. The LED mapping tool adds the controller a map was made on. |
| `generic` | no | `true` for a package offered when no package names the machine (then no boards, products or families): a standard keyboard layout ("a general layout … some places are approximate"), or a part that is not tied to one laptop model ("a general layout"). Recognition takes it only when it is the driver's one general package; with two, the user picks. The LED mapping tool starts a new keyboard zone from the driver's generic keyboard. |
| `formerly` | no | The ids the package had before it was renamed; settings and imports follow the new id. |
| `status` | no | `"design"`: a design only - the part's layout, not mapped yet (section 7). |
| `driverOptions` | no | Values for the controller's driver that are this part's own (`{ "colorScale": [255, 255, 255] }`): names of letters and digits, each a number, `true` / `false`, a short text or a list of numbers. Which ones there are is the driver's: `steelseries-klc` and `steelseries-alc` know `colorScale`, how much of red, green and blue the controller lets through (64..255). Without it the controller keeps its own scale, and that can be a dim one ([the list of controllers](controllers.md)). `steelseries-klc` knows `lightKey` too (`true`): the keyboard tells its light key, and the key steps the app's main brightness. |
| `check` | no | LEDs the Hardware page's **Check** lights to ask "is this your part?": `"zone:led"` (`"keyboard:0x29"`). Without it, each zone's two ends. |
| `zones` | yes | The zones, below. |

A package that names other controllers than the laptop's (`controllers`) is left out. When several packages fit,
recognition gives each the score of its best hint - a board code 3, a product 2, a family 1 (not a sum) - and takes
the best. Two packages with the same best score leave the choice to the user: the controller gets no package until
they pick one (Settings › Hardware › **Choose another**). Nothing names the laptop: the driver's generic package,
when it has exactly one; otherwise - two general packages (a user's beside a built-in one), or none beside packages
made for other laptops - the user picks there too. Packages made for other laptops are still listed there, marked
"made for another laptop". The user's own choice always wins, and the choice is remembered.

A variant of a part the machine cannot tell apart - a keyboard whose cable is the other way round on some units -
is a second package for the same laptops with a lower score (only `families`, say): the app chooses the usual one, and
the user picks the other with **Choose another**. The Hardware page's **Check** names a strip's end LEDs by where they
are ("the LED at the left end"), which shows the wrong one at once.

### A zone

| Field | Required | Meaning |
|---|---|---|
| `id` | yes | `keyboard`, `bar` and `logo` are the standard ids: a profile made on another laptop finds its designs by them. Each has its shape: `keyboard` is a keyboard, `bar` a strip (or a matrix), `logo` a point - a zone of another shape takes another id. Any other id: small letters, digits, dashes, at most 40 characters. A zone of another id shows the design of the standard zone of its shape until the user gives it its own (a strip the bar's, a point the logo's) - so a part that is not a laptop's light bar (a fan's ring, a case strip) can keep an id of its own and still light up with any profile. |
| `type` | yes | `keyboard`, `strip`, `matrix` or `point`. |
| `name` | no | The zone's name (English): the start page's card, and every place a word below is missing. |
| `names` | no | Translations of the zone's name: `{ "tr": "…" }`. |
| `words` | no | The words the pages use for the zone, in English, and translated under a language code: `label` (a row, a menu entry: "Light bar"), `inSentence` (inside a sentence: "light bar" - a translation that starts a sentence with it gets a capital). Each 1 to 80 characters; any may be left out. Without words a keyboard is "Keyboard" and any other zone is called by its name. |
| `size` | yes | `[width, height]` in the zone's own units: keys for a keyboard (a letter key is 1 wide, and the same unit down as across, so the keyboard keeps its proportions: a half-height function row is about 0.6 high), cells for a matrix, and for a strip of plain ids `[number of LEDs, 1]` (a strip or matrix of placed LEDs: whatever units you place them in). Every light's center must be inside. |
| `image`, `imageSize` | no | A PNG next to `package.json` (at most 4 MB) and its size in whole pixels `[w, h]`. A keyboard needs none: the app draws it - from its package's `drawing` (below), else from its keys' places and legends. A keyboard picture (a photo or a render, every key with its `photo` rectangle in it) is still shown where a package has one and no drawing, but no package of the app has one: a picture is sharp at one size only and keeps the letters photographed on it, where a drawing is sharp at every size and prints the layout the user picks. A point is drawn as a laptop lid with its logo, from its package's `drawing` (below: a lid logo's) - or, without one, with the picture as its emblem, lit where `lights` says. A point with neither is drawn as a round lamp in the LED's color - and so is a point whose picture cannot be read, or of which the `lights` rule leaves nothing once the outside is taken away (a white logo on a transparent background without `"lights": "light"`: all of it is the outside). While the app runs with administrator rights it decodes the picture of a package you added (imported, made with the LED mapping tool or copied into the packages folder) only when its file is a sound PNG - every chunk whole with its right CRC, a header of at most 16384 pixels a side and 64 million in all, nothing after its end -; another one is shown as no picture, and the log says why. |
| `lights` | no | A point with a picture: which of the picture's pixels light up in the LED's color. `"colorful"` (the default) - the saturated pixels: a colored emblem on a gray rim with a black inside. Near-white and transparent pixels reached from the picture's edge are the outside (enclosed ones are the unlit inside); gray that touches the outside is the rim, gray enclosed by it lights with the emblem; dark pixels are the unlit inside. So a white logo never lights this way, nor a plain gray one on a transparent background (all of it is rim). `"light"` - the bright pixels: a white or light logo; transparent pixels are outside, dark ones the unlit inside. Give the logo a transparent background. |
| `lid` | no | A point with a drawing or a picture: where the logo's center sits on the lid, seen from behind, and how high it is, as shares of the lid: `{ "x": 0.827, "y": 0.428, "height": 0.178 }`. Without it the logo is in the middle, a little above the center. |
| `edge` | no | A strip that runs along an edge of the laptop: `front` - the front edge, below the keyboard as the laptop is seen from above. An animated effect the keyboard and the strip both play with the same settings is one picture across them, the strip a key row below the keyboard (see the strips below). |
| `colorCorrection` | no | `{ "r": 1, "g": 1, "b": 0.5 }` (each 0..1): the default correction for these LEDs, applied when the zone is first seen (the user's value wins after that). Where the controller has a color scale of its own (`driverOptions`, `colorScale`), the correction is set there. |
| `colorCorrectionOn` | no | The correction on some of the package's laptops, where their maker's values differ: `[{ "products": ["Prima 18*"], "r": 0.5, "g": 1, "b": 0.7 }]`. `products` are product names as the package's own, `controllers` USB ids (`"1234:56AB"`); an entry with both needs both. The first entry that names the laptop is taken in the place of `colorCorrection`. |
| `products` | no | A light only some of the package's laptops have: `["Prima 18*"]`. On the others the zone is left out. |
| `fixedColor` | no | The one color the lights have by themselves (`"#ff0000"`, not black), where only their brightness can be set. The app shows the zone in it whatever a profile says, and offers its switch and its brightness alone: no layers, no color correction. |
| `dimmest` | no | The lowest level of a color, of 255, that lights these LEDs at all (1..64): many controllers drop the darkest levels, so the lights went out before the brightness was at 0% (the reference machine's keyboard: 5, its bar: 22). With it one percent is the faintest these LEDs can do. To find it: a static red layer in **Software** mode, the main brightness turned down until the lights go out, and one percent back up - that percent of 255, rounded down. |

**Keyboard** zones have `keys`:

| Field | Required | Meaning |
|---|---|---|
| `led` | yes | The controller's id of the key's LED, `"0x29"` or `41`. Unique in the whole package. Within the driver's `candidateLeds` range. |
| `key` | yes | The physical key: its USB HID usage code, `0x01..0xFF`. How a pressed key finds its LED (reactive effects, key conditions). |
| `x`, `y`, `w`, `h` | yes | The key's place, in the zone's units: its cell - the cap and half the gap to each cap next to it, so neighboring keys touch (where the keyboard has empty space, as around arrow keys set apart, and on its outer edge, half an ordinary gap). Its center is the LED's place. Keys may touch, never cover each other. |
| `label` | no | The legend of a key that types no character, in English (`"Esc"`, `"F1"`). |
| `row` | no | The logical row (0 = top) for effects that go row by row: 0 .. the zone's `rows` - 1. |
| `group` | no | `main`, `fkeys`, `arrows`, `numpad`, `nav`…: the selection presets. |
| `indicator` | no | The key's own LED shows a state: `fnLock`, `mute`, `micMute`, `capsLock`, `numLock`, `scrollLock`, `touchpadOff`, `power`, any other yes / no signal of [the standard](signal-drivers.md#1-the-standard-names) (`coolerBoost`, `cameraInUse`…), or a yes / no [reading another package brings](signal-drivers.md#readings-of-your-own). The keyboard's view draws the LED as a small dot - at the top right corner of the cap, or where the key's `dot` in the package's drawing puts it - and lights it while the state is on (`power`: whenever the laptop runs); the **Key indicators** effect lights the key itself. |
| `indicatorColor` | no | With `indicator`: the LED's colors - `{ "color": "#f4f4f4", "signal": "dgpuActive", "signalColor": "#ff9a1e" }`. `color` while the state is on (default white); `signalColor` instead while the yes / no signal `signal` - a standard one or a package's - is on (both or neither). The example is a power LED that turns amber while the discrete GPU is on. |
| `fn` | no | What the key switches together with Fn, where the **Key indicators** effect shows it on the key: `touchpad` (lit while the touchpad is off) or `performanceMode` (the color of the performance mode the laptop is in); a yes / no signal of the standard or of a package (`coolerBoost`: lit while the fans run at full speed); or a package's `choice` (the color of the value it has). At most one key of a zone per function. Without it the effect offers no such option on the keyboard (for the touchpad: unless a key has the `indicator` `touchpadOff` - the effect then lights that key). |
| `photo` | with `image` | `[x, y, width, height]` of the key cap in the picture's pixels. With a picture, every key needs one. |

- `virtualKeys`: keys without a LED that still have a place - `{ "key": "0x2C", "x": 2.9, "y": 5, "w": 6.2, "h": 1 }`
  (a space bar whose light is not its own: a press there still starts a ripple across its width). Each may have a
  `label`, `row` and `photo` as a key does (`"label": "≣"` for the menu key); its `key` is no other key's of the zone.
- `lightZones`: a keyboard that lights its keys in zones - one LED colors every key of its zone (MSI's 3-, 4-, 24- and
  26-zone keyboards; 1 when the whole keyboard has one color) - says how many (`"lightZones": 24`, 1 to 4096; the
  LED mapping tool takes up to 128). Every key of a zone has the zone's LED id (`"led": 3` on each), and the keyboard
  has at most that many ids. The app shows each key in its zone's color, and a key press
  lights the pressed key's zone (section 7).
- `snapRows: true`: effects place each LED at its row's center - the height where most of the row's keys sit (the
  median of their centers) - so a numpad with shorter rows than the main block's stays in step with the main rows.
- `rows`: the keyboard's key rows, 1..16 (a laptop keyboard: usually 6); without it, as many as its keys use.
- `print`: the layout the keys are printed in - `en-US`, `en-GB`, `tr-Q`, `tr-F`, `de-DE` or `fr-FR`. The keyboard's
  views can then show the keyboard's own print where Windows types another layout (a US-printed laptop with Turkish
  Q set in Windows); the user chooses in Settings › General › Key legends. Without it the views show what the
  Windows layout types (or the layout the user picked).
- `drawing`: the keyboard's look, drawn by the app - see "A keyboard's drawing" below. It comes before a picture.
  Without either, the app draws the keyboard from its keys: dark caps at their places, each with its legend in the
  chosen print (or the key's `label`) and the dots of the `indicator` keys.

**A keyboard's drawing.** A keyboard can look exactly like the real one - its caps, its own lettering, its icons,
the indicator dots - without a picture: `"drawing": "drawing.json"` names a JSON file next to `package.json` (at most
4 MB) with the look as vectors, which the app draws at the size it shows the keyboard (sharp at every size) and lights
key by key in the LEDs' colors. Every built-in keyboard has one; the reference keyboard's
(`steelseries-per-key-rgb-keyboard-1st-version/drawing.json`) is the example, and a new keyboard starts best as a copy
of the one it resembles most. **Draw the keyboard, do not ship a picture of it:** a drawing holds shapes - where the
caps are, the outline of what is printed on each, which sides light -, never a maker's render or photo. Every laptop
has its own print and its own caps, so take them from that very keyboard; a drawing put together from another one's
letters is seen at once by whoever sits in front of it. The format in short:

```text
"size": [w, h]                        the drawing's extent, in its own units (the built-in ones: 100 to a key)
"plate": { centre, edge, glow, radius }   the deck behind the caps: a soft glow
"cap": { rim, rimRadius, faceRadius, rimColor, bevel, bevelAt, bevelWidth, top, bottom, glow, glowAt, glowSize,
         virtualShade,                 how a cap is drawn (below)
         "edge": { width, gap, unlit, light }, "sides": { widths, colors } }   sides that light, slopes (optional)
"ink": "#000000"                      the legends on the unlit keyboard
"spacing": 0.25                       the gap between the letters of a word, in legend heights
"counterLight": "#rrggbb"             the light inside letters' counters on the unlit keyboard (optional)
"marks": [ { "l": [x1, y1, x2, y2], "w": 1, "c": "#rrggbb" } ]   lines over the caps, under the legends (optional)
"glyphs": { "A": { "w": 1.125, "s": [strokes], "f": [fills], "cap": [top, height], "hl": [counters] }, ... }
"icons":  { "mute": { "w": ..., "s": [...], "f": [...] }, ... }                               the icons
"keys": [ { "key": "0x04", "cap": [x, y, w, h], "rim": [l, t, r, b], "dot": [x, y, r],
            "bevel": [at, "#rrggbb"] or false, "shineTop": [at, "#rrggbb"], "glow": { "at": [x, y], "size": [w, h] },
            "clear": [share, "#rrggbb"], "edge": false,
            "legends": [ { "t": "A", "x": 25, "y": 28, "h": 18.75, "wt": 2.94, "slot": "main", "p": "M25,46.75L..." },
                         { "i": "homebar", ... } ] } ]
```

- The cap style: a rim `rim` wide around the face (one width, or `[left, top, right, bottom]`; its outer corners
  `rimRadius`, in `rimColor`), a light line `bevelWidth` wide `bevelAt` right of the face in `bevel`'s color (the
  cap's side), the face (corners `faceRadius`) from `top` down to `bottom` (without `bottom` the face is flat in
  `top`) with a soft `glow` at `glowAt` fading over `glowSize` (shares of the face). A key without a LED - one of the
  zone's `virtualKeys`, or a drawn key the zone does not have - is drawn toned down to the share `virtualShade`: the
  package says which keys have a LED, the drawing does not.
- Every key of the zone is in `keys`, by its `key` (the physical key); `cap` is the key's face (inside its rim). A
  key's `rim`, `bevel` (the light line in the right rim), `shineTop` (a light line in the top rim) and `glow` (the
  face's highlight) replace the cap style's for that key where the keyboard differs from key to key; give the cap
  style the look most keys share - each of its values the one the most keys use - and a key only what differs.
- `clear` makes a key a clear cap (the 24-zone keyboard's W, A, S, D and power key): its LED lights the whole face,
  not only the legends - the face at `share` of the light (above 0, at most 1), the legends fully - and the face is
  flat in the color given while the key is dark.
- `edge` in the cap style is for caps whose sides light: a line `width` wide around the face in the LED's color at the
  share `light`, in `unlit` while it is dark, with `gap` of the rim's color between the two. A key with `"edge": false`
  has none (a clear cap, a power key that does not light). `sides` are the slopes of a tall cap seen from above: how
  wide the left, top, right and bottom one is around the face, and the color of each.
- `marks` are lines drawn over the caps: the bumps of F and J, a seam between two keys, any detail of the keyboard no
  key has. A mark that changes nothing is left out.
- A glyph or icon lives in a box of height 1 and width `w`; its paths use `M x,y`, `L x,y`, `H x`, `V y`,
  `C x1,y1 x2,y2 x,y`, `Z`, `E cx,cy rx,ry` (an ellipse) and `A cx,cy rx,ry start,sweep` (an arc, degrees), their
  numbers separated by a comma or a space (`L1,-2` - not SVG's `L1-2`). Strokes (`s`) give the center of a line and
  touch the box's edge with their outer side whatever the weight; fills (`f`) map to the box. A letter with a mark
  (Ğ, Ç, É) says with `cap` which part of its box a capital takes. The ink may leave the box where the letter does:
  brackets and parentheses reach above and below it, a descender (`,` `;` `µ`) below, a wide `€` past its side.
- A legend's `x` / `y` is the top left of its glyph's box relative to the face (the ink of a bracket or a descender
  reaches out of it), `h` its height, `wt` its stroke weight, `spacing` the gap between its letters where a word is
  set wider or closer than the drawing's `spacing` ("F1" beside "F2");
  `slot` (`main`, `shift`, `altgr`, `fn`, `label`) tells what it is on the key: with another print chosen, the app
  puts that layout's characters into the `main` / `shift` / `altgr` places and keeps the rest.
- `p` is a legend's own outline: one path in the drawing's units, measured from the face's top left and filled (a part
  inside a part is a hole), with the commands `M`, `L`, `C` and `Z`. It is what is drawn while the key shows the
  character it is printed with, so the print can be exactly that keyboard's; the legend's `t` or `i` and its places
  still say what it is and where another layout's character goes. `light` (0 to 1) is the share of the key's light it
  shows, for what is seen through a clear cap (`"slot": "seen"`), `white` (0 to 1) how far its light is white rather
  than the key's color, as a print in a clear cap is.
- The checker reads the drawing with the app's own reader, so a drawing it takes is one the app can draw. It refuses,
  naming the key, the glyph or the icon: a field in the wrong form (a `cap` of text, a color that is not
  `#rrggbb` - six hexadecimal digits, no space -, a light line's distance written as text), a path it cannot read,
  and a number out of bounds - the `size` 0 .. 100000 on each side; every place (a cap, a mark's ends, a legend's top
  left, a dot's center) inside the `size`; a length (a rim, a radius, a legend's `h` and `wt`, a mark's `w`) 0 .. the
  larger side of the `size`; the glows' places and sizes as shares of the face or the drawing (-10 .. 10, sizes
  0 .. 10); a glyph's paths within one box of its box on every side. The smallest detail is a thousandth of the
  larger side of the `size`: a cap's face and a legend's `h` are at least that, `rimRadius` and `faceRadius` are 0 or
  at least that, and an arc's or an ellipse's radius in a glyph is 0 or at least 0.01 of its box. A key is drawn once
  (two caps with one `key` are refused). It also refuses a drawing that misses a key of the zone, or whose legends use
  a character or an icon it has no glyph for - a small letter whose capital has one too, since it would be drawn as the
  capital (the characters of another layout the user picks may fall back to the app's font: they are not the drawing's).

**A lid logo's drawing.** `"drawing": "logo.json"` on a point zone names a JSON file next to `package.json` (at most
4 MB) with the logo as shapes. The app draws them on a laptop lid and lights them in the LED's color, sharp at every
size:

```text
"size": [w, h]                            the drawing's extent, in its own units
"shapes": [ { "p": "M...", "c": "#rrggbb" }, ... ]   what is seen without light, from the back to the front (optional)
"light": [ "M...", ... ]                  the parts the LED lights, over them (a part inside a part is a hole)
```

A path has the commands `M`, `L`, `C` and `Z`, as a keyboard legend's own outline, and stays inside the `size`. The
checker refuses a file the app could not draw, with the shape and the reason.

**Strip** zones have `leds`: plain ids from the left end - spread evenly from one end to the other, whatever the
`size` - or objects `{ "led": 1, "x": 0.5, "y": 0.5 }` placed at `x` / `y` in the `size`'s units (a ring of LEDs:
place them on a circle, in the order they run). How the effects use the places: an effect that draws along a line -
Marquee chase, Color wipe, Scanner, Comet, Equalizer, Music spectrum, a gauge's fill, the scene effects (Fountain,
Waterfall) - runs along the strip, and that is its left to right: on a strip along one line across - its LEDs at one
height, or within a tenth of the gap between two of them of it (a place measured by hand a hair off the line) - from
left to right by the LEDs' `x` places, whatever end they are listed from; on any other strip from its first LED to its
last by how far along the strip each one lies (around a ring), but on one that leads across from right to left (its
last LED to the left of its first, further across than up or down, and at least half the strip's length away from it)
from its last LED to its first, so that it too runs from left to right. Its up and down is across the strip, where
every LED stands alike (a choice of "Vertical" shows one color, as on a straight strip). An effect that paints a
picture of the plane - Plasma, Aurora, Ripple, Chevron, Tunnel, Kaleidoscope - shows the picture at each LED's place,
so a picture that is the same to either side of its middle line is the same on a ring's two halves. An in-device
program - Wave, Custom program, Disco, and the in-device versions Hardware mode plays - runs on the places as the
device plays it; the wave of those three runs along a strip, a lying one or an upright one. The
zone's view draws a strip as a row of columns, one per LED, left to right in the order the effects run along it - a
strip along one line across by the LEDs' `x` places (equal places keep the list's order), one placed otherwise
(upright, a ring) in the order its LEDs run -, each of `segments` squares: `segments` (1..8, default 1) is how many
squares the view stacks in the column of each LED (the reference machine's bar: 3), and `squareSize` is the side of
such a square as a share of the step from one square to the next (0.3..0.95, default 0.78; the reference machine's
bar: 0.625, smaller squares with wider gaps, as its glass looks). The view shows the LEDs, not the glass in front of
them: the reference bar's 52 LEDs shine through 78 columns of glass, and its view has 52 columns of 3 squares. The LED
mapping tool keeps placed lights with their places and order while the strip keeps its number of lights (with a light
added or removed it saves a straight strip, and says so), and it keeps `segments` and `squareSize` as they are.
Where nobody sees a single LED, `look` says so: `smooth` is a bar that shines as one unbroken strip, the colors of its
LEDs running into each other, and `slats` are the heights (0..1, from the left) of the thin lit lines that stand above
such a strip on the deck (the Raider 16 Max's) - a bar is drawn as it is seen from where one sits, so the lines are low,
and they lean to the left; `touchPad` is a lit touch pad, its lights one below the other where the
zone is higher than it is wide - a point without a logo can be one too. A
strip that runs along the laptop's front edge - below the keyboard, as the laptop is seen from above - says `edge`:
`front`: an animated effect that the keyboard and the strip both play with the same settings is then one picture
across them, the strip a key row below the keyboard's last one (a drop of Matrix rain leaves the keyboard's bottom row
into the strip's LEDs under it). The picture goes on while either of them keeps the layer: the one that shows
something else for a while - a trigger over it, another design - comes back into it in step, and the other is not
disturbed.

**Matrix** zones have `rows`, `columns` and `leds`: plain ids row by row (`null` = a cell without a LED), or objects
with `x` and `y` - not both. An object may name its grid `row` (0 .. `rows` - 1); by default it is the row its `y`
falls in.

**Point** zones have exactly one LED: `"leds": [0]`. With a logo - a `drawing`, or a picture (`image`, and `lights` for
which of its pixels light) - the view is a laptop lid with that emblem; without one - or with a picture its `lights`
rule leaves nothing of - a round lamp: a power button's light, a mouse's LED.

## 4. The rules

The same rules are checked by the build (before anything is compiled), by the app when it loads a package, and by
**Check** in the mapping tool. Each broken rule is one plain sentence that names the package and what to change:

```text
matrix-bar-logo-1st-version: LED id 0x01 is used by the 'bar' zone and by the 'logo' zone.
steelseries-per-key-rgb-keyboard-1st-version: key 2 of the 'keyboard' zone (LED 0x3A) needs "key": the key's HID usage code, 0x01..0xFF.
```

- The id, type, name and version are there and well formed (an id is never a name Windows keeps for a device: `con`,
  `nul`, `com1`…); the driver named in `requires` is in the app, new enough, and of the package's kind - a light driver
  for a device package, a signal driver for an EC map; `minVersion` looks like `1.0.0`.
- Every field is one the format knows (a misspelled field is refused, naming the fields that object may have), and has
  its form: a text, a number (a JSON number, not `"5"`), true or false, a list or an object as section 3 gives it; a LED
  id or a key code is a number or `"0x"` with hexadecimal digits. A field of one package type (`match`, `zones`,
  `signals`…) is not on another, nor a field of one zone shape (`keys`, `snapRows`, `leds`, `columns`…) on another.
- The package's files lie next to `package.json`, and each is one `package.json` names (a zone's `image` or `drawing`):
  the build's checker refuses a folder inside it (the app would never read a file there) and a file nothing names (it
  would only travel along).
- Zone ids are unique; zone types are known; every zone has a size the effects can draw: a keyboard 1..64 × 1..16
  key units, any zone at most 4096 × 4096, a matrix at most 256 × 256 cells and 4096 in all, a zone at most 4096
  LEDs or keys.
- LED ids are unique across the whole package, and within what the driver can address - but the keys of a keyboard
  with `lightZones` share their zone's id, and such a keyboard has at most `lightZones` ids.
- Keys have a LED id and a key code (a design may leave them out), a cap at least 0.05 key units across and down whose
  center is inside the zone; a key code belongs to one key of a zone (keys and virtual keys); a keyboard has 1..16 key
  rows, and a key's `row` is one of them.
- A key's `indicator` and `fn` are known names - the table's, or a reading an installed package brings -, and one key of
  a zone has a given `fn`; `indicatorColor` goes with an `indicator`, its colors are `#rrggbb`, its `signal` a yes / no
  signal with its `signalColor`. (Is the package that brings the reading removed later, the keyboard stays in use: that
  key's light stays off, and Settings › Developers says under "Left out:" which name is missing.)
- The keys of a keyboard zone - with a LED, without one, virtual - may touch but not cover each other: two keys that
  run into each other by more than 0.01 key units both across and down are refused, in a sentence that names both
  (0.01 lets places rounded to hundredths or thousandths meet; a real covering is more).
- A picture is a PNG next to `package.json` (a `.png` file name), at most 4 MB, and `imageSize` is its real size in
  whole pixels (never without the picture); with a picture every key has its `photo` rectangle, in whole pixels inside
  the picture (a virtual key may have one).
- A strip, a matrix and a point have LEDs (a design's may have none yet - everything else of the zone is checked as
  any zone's); a point exactly one; a matrix's plain list fits its grid.
- `lights` is `colorful` or `light`, on a point that has a picture; a logo's `lid` keeps it on the lid. `edge` is
  `front`, on a strip.
- `fixedColor` is `#rrggbb`, not `#000000`.
- `dimmest` is a whole number, 1..64. `segments` (a strip's) is 1..8, `squareSize` (a strip's) 0.3..0.95.
- `look` is `smooth` on a strip, or `touchPad` on a strip or a point without a logo. `slats` is 1..400 heights, each
  0..1, on a strip whose `look` is `smooth`.
- `print` (a keyboard's) is one of `en-US`, `en-GB`, `tr-Q`, `tr-F`, `de-DE`, `fr-FR`. `drawing` (a
  keyboard's or a point's) is a `.json` file next to `package.json`, at most 4 MB, in the format of section 3 (its paths
  readable, its numbers within the bounds); a keyboard's has every key of the zone (by its `key`) and a glyph or an icon
  for everything its legends use.
- `check` names LEDs of the package; `boards`, `products`, `families` are lists of texts (a product pattern names a
  product: `*` alone fits every laptop); a generic package names none.

## 5. Test it

- **Settings › Hardware**, your controller's card › **Check**: the `check` LEDs light green and the rest of the
  controller goes dark (as pictures; a zone that plays from the controller's memory gets a dark lighting written there
  for the check, and its own lighting back). **Yes, they are** remembers the package for this laptop; **No** offers
  another package to choose (or says there is none yet).
- **Choose another** shows every package made for the controller, with pictures of its zones; the app uses the one
  you choose after a restart.
- Look at the zone's page: pick **Sweep** or **Rainbow wave** and watch that the light moves across the keys the way
  it moves on the screen. (Not **Wave** where it carries the H mark: the controller then plays it from its own memory,
  with its own idea of where the keys are, so it does not show whether your package is right.)
- Without the laptop at hand (developers): `bin\rgb-manager-for-msi-laptops_windows.exe --ui-shots <folder>
  --ui-machine driver:<driver id>` saves a picture of every page as it would look with a controller of that driver and
  its first device package (see [the guides' index](README.md#build-run-test)).

## 6. Share it

- **A file:** *Save as file* in the mapping tool, or Settings › Developers › **Export a package** › **Export**,
  writes a `.rgbpkg` file (a zip). On another laptop: Settings › Hardware › **Add from a file**; it works after a
  restart - no new release needed. On a laptop of the same model the app chooses it by itself; on another model (the
  package names only the laptop it was made on), choose it with **Choose another** after the restart. An import
  takes `package.json` and the files it names (its zones' picture or drawing) from beside it - nothing else, no
  folders -, at most 32 MB in all; it refuses a package with code, one that breaks a rule of section 4, one the app has
  built in as new or newer (whatever copy of it you use now), and one whose id the app has built in as another type of
  package (an EC map under a driver's id) - each with the reason.
- **For everyone:** send it in: open an issue and attach the `.rgbpkg` file ([Contributing](contributing.md)); the next
  release carries it. In the repository a package is the folder `packages/<id>/` (its `package.json`, picture or
  drawing), which the build checks. A change to a package the app has - a word, a key, its drawing - comes with a new
  `version`: `build\check.ps1 -All` refuses a package whose content changed under the version it had
  (`tests\package-versions.txt` keeps each version's content; `build\check.ps1 -RecordPackageVersions` records the new
  one), since a copy of the old content under the same number would stand beside the new one.

## 7. Designs and zone keyboards

A **design** (`"status": "design"`) is a keyboard nobody has mapped yet: its keys and their places, no LED ids, often no
key codes, no driver. The app ships designs for the keyboards it does not know yet (the per-key 2nd and 14th
versions - two in all). Recognition never chooses a design: until somebody maps one, its laptops get the **general
layout** of their controller (a package with `"generic": true`), whose keys are the standard ones. Write a design's
`description` in this order: first what stays true of the keyboard (its layout, the laptops, its indicator LEDs), then a
sentence that begins with `Design only:` and says what is missing. The mapping tool keeps the description up to
`Design only:` for the package it saves and drops the rest.

**A per-key keyboard** (one LED under every key): if you own such a laptop, open the mapping tool, **Start from** the
design, find the LEDs, check it, and save it. The package keeps the design's id and name and gets the next version (a
design `1.0.0` becomes `1.1.0`); send it in, and the design becomes a package everyone can use.

**A zone keyboard** (3, 4, 24 or 26 zones - or one color for all of it) lights several keys with one LED; its package or
design says so with `lightZones` (the number of zones; **Light zones** in the mapping tool), and the tool marks it in
**Start from** ("design, 24 light zones"). Map it zone by zone:
**Start finding** lights one zone after another; click **every** key that lit (a second click takes a key back), then
press **Next zone** (Enter); when nothing lit, **Not seen** (Space). Every key you clicked gets the zone's LED id, and
the zone list counts the zones found ("5 of 24 light zones"). A key no zone lit is saved as a key without a light (its
place still counts for key presses). Then check and save it as any package. The app shows every key in its zone's
color; an effect colors a zone from one point, the middle of its keys, so a narrow moving band (Welcome sweep) can pass
between two zones and leave both dark for a moment, while wide effects (Rainbow wave, Breathing, Color cycle) look
right. A key press lights the pressed key's zone, and a ripple starts at the key itself.

Whether the "H" (hardware) effects show on a zone is not the package's to say: it is its **driver's** - the device
declares what it can (`DevicePrograms`, `PersistentTable`, `Reactive`, see
[Light drivers](light-drivers.md#4-the-code-member-by-member)). A package made for a controller that only takes frames
gets every effect, all of them played by the app.

## 8. When something goes wrong

| You see | What it means | What to do |
|---|---|---|
| "the controller is not answering" (in the finder's line) | The tool's frames do not reach the controller. | Close the tool, restart the app and try again. If it stays so, open an issue with Hardware information. |
| "Every id from 0x00 to 0xFF was tried." and lights are missing | Some LEDs have ids outside the range, or you pressed Not seen too early. | Set the two boxes beside **Ids** (the first and the last id) to the ids you missed (or wider - the driver's range is the widest that makes sense) and run the finder again: it asks about every id of the range, and a light that has its id already is marked (blue frame). |
| Check lists problems | A rule of section 4 is not kept. | Each line names the key or zone and what to change. "The drawing … has no key 0x…": a key of the zone is not in the package's `drawing.json` - a package made or edited by hand (the tool adds the keys you add to the drawing itself): add the key there, or start from a design or *Nothing* (section 2, [A keyboard](#a-keyboard)). |
| The wrong package after Install | You want the one from before. | Settings › Hardware › **Choose another** and choose it. |

- **Undo** (the arrow button, Ctrl+Z) takes back the last change in the tool: an id given, a key moved, a zone added.
- **A package you installed and do not want any more:** Settings › Developers › **Open packages folder**, delete
  the package's folder, restart the app. (The list there has your packages as "added by you".) When you install a
  new copy of your own package, the old copy is kept in the `.replaced` folder of the packages folder.
- **A built-in package you mapped anew:** your copy is a newer version, so the app uses it instead of the built-in one
  - until you delete its folder. Should a later app refuse your copy (it breaks a rule of section 4), the app uses the
  built-in package again and says why under "Left out" on Settings › Developers.
