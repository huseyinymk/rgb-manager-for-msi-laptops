# The supported lighting controllers

Every controller the app has a driver for, the laptops that have it, and the package that knows its lights.

Your laptop's controller is in **Settings › Developers › Hardware information** (shown once Settings › General ›
**Developer mode** is on) - or, where the app finds none, on the setup page under **Device details** - as
`vendor id:product id` (`1462:1601`). The app chooses the packages by itself; **Settings › Hardware › Choose another**
changes one.

Is something wrong or missing for your laptop? **Settings › Hardware › Setup again** checks its lights with you, and
**Open GitHub** at its end opens a form for what you saw ([Contributing](contributing.md)).

## Keyboards

| USB id | Keyboard and laptops | Driver | Package |
|---|---|---|---|
| `1038:1122` | SteelSeries KLC, a light under every key: the per-key laptops from the GE63 to the Raider 18 | `steelseries-klc` | [the next table](#the-steelseries-per-key-keyboards) |
| `1038:113A` | The same: GE76 Raider, Raider GE68HX 13V, Raider GE78HX 13V, laptops other brands sell on MSI's chassis | `steelseries-klc` | the next table |
| `1038:1167` | The keyboard, the light bar (5 lights) and the lid's logo on one controller: Raider 16 Max HX | `steelseries-klc` | `steelseries-per-key-rgb-keyboard-15th-version` |
| `1462:1565` | MSI's own controller for a light under every key: Creator A16 AI+ | `msi-per-key-keyboard` | `msi-per-key-rgb-keyboard-1st-version` |
| `1462:1603` | 24 zones: Crosshair 16 HX, 18 HX and A18 HX, Vector 16, 17, A16 and A17 HX | `msi-zone-keyboard` | `24-zone-rgb-keyboard-1st-version` |
| `1462:1603`, `0DB0:1607` | 24 zones: Raider 16 HX, Raider A16 HX | `msi-zone-keyboard` | `24-zone-rgb-keyboard-2nd-version` |
| `0DB0:1801`, `0DB0:2654`, `0DB0:2655` | 24 zones and the lid's logo as the 25th: Crosshair 16 Max HX | `msi-zone-keyboard` | `25-zone-rgb-keyboard-lid-logo` |
| `0DB0:1605` | 26 zones: Raider 18 HX A2W, Vector A18 HX | `msi-zone-keyboard` | `26-zone-rgb-keyboard-1st-version` |
| `1462:1601`, `0DB0:1602`, `0DB0:2411` | 4 zones: Katana 15 and 17 HX, Crosshair 16 HX and A16 HX, Cyborg 15 A13 | `msi-4-zone-keyboard` | `4-zone-rgb-keyboard-1st-version` |
| `0DB0:1606` | 4 zones: Cyborg 15, 17, A15 AI and A17 AI | `msi-4-zone-keyboard` | `4-zone-rgb-keyboard-cyborg-version` |
| `0DB0:1604`, `0DB0:1608`, `0DB0:2633` | 4 zones: Stealth 16 AI+ | `msi-4-zone-keyboard` | `4-zone-rgb-keyboard-stealth-version` |
| `1770:FF00` | 3 regions, the older laptops with SteelSeries lighting: GE60, GE62VR and other GE and GT laptops | `msi-3-region-keyboard` | `3-region-rgb-keyboard-generic`; GE60 2PE: `3-region-rgb-keyboard-eight-colors` |
| `1770:FF00` | 3 regions, the touch pad and the front's two strips: GT72, GT73 | `msi-3-region-keyboard` | `3-region-rgb-keyboard-touch-pad` |
| `1462:1562`, `1462:1563`, `1462:1564` | One color for the whole keyboard: GL66, Delta 15, laptops other brands sell on MSI's chassis | `msi-one-color-keyboard` | `one-color-rgb-keyboard-generic` |
| None: the embedded controller | A light of one color of its own, in three steps of brightness: Cyborg 15, Thin 15, GF63 Thin | `msi-keyboard-light` | `white-`, `red-` and `blue-light-keyboard-generic` |

A laptop no package names gets the general layout of its controller (`keyboard-generic`, `4-zone-rgb-keyboard-generic`
and so on): a standard full-size keyboard. All its keys light, but not all in the right place on the screen; choose the
package that looks like your keyboard, or map it ([Device packages](device-packages.md)).

### The SteelSeries per-key keyboards

| Package (`steelseries-per-key-rgb-keyboard-…`) | Laptops |
|---|---|
| `1st-version` | Raider GE68 and GE78, Vector GP68 and GP78, Titan GT77 HX, Stealth 16 and 17 Studio |
| `2nd-version` | Stealth A16 AI+ (a design: its keys have no LED ids yet) |
| `3rd-version` | Raider 18 and A18, Stealth 18 and A18, Titan 18 (the Dragon Editions too), Vector 18 HX, with the Copilot key |
| `4th-version` | GE63, GE73, GE75, GS63, GS73, GS75, GX63, GL63, GT62, GT63, GT76, P75 Creator |
| `5th-version` | GE76, GP76, GS76, Raider GE76 and GE77, Vector GP76 and GP77, Stealth GS76 |
| `6th-version` | GT75 |
| `7th-version` | GS65, P65 Creator |
| `8th-version` | GE66, GS66, GP66 |
| `9th-version` | Raider GE66 and GE67, Stealth GS66, Vector GP66, Creator Z16 A11U and A12U |
| `10th-version` | Stealth 14 Studio |
| `11th-version` | Titan GT77 12U, Stealth GS77, Creator Z16 HX and Z17 |
| `12th-version` | GT83 |
| `13th-version` | Titan 18, Raider 18 and A18, Stealth 18 Studio and Mercedes-AMG, Vector 18 HX, with a right Ctrl key |
| `14th-version` | Stealth A16 AI+ Mercedes-AMG (a design: its keys have no LED ids yet) |
| `15th-version` | Raider 16 Max HX: the keyboard, the light bar and the lid's logo |

Some 18-inch laptops are named by the 3rd and the 13th version: choose the one whose print your keyboard has.

## Light bars, logos and touch pads

| USB id | Lights and laptops | Driver | Package |
|---|---|---|---|
| `1038:1151`, `1038:114B` | 52 lights along the front and the lid's logo: Raider GE68 HX | `steelseries-alc` | `matrix-bar-logo-1st-version` |
| `1038:114D`, `1038:1153`, `1038:1159`, `1038:115D` | 54 lights along the front and the lid's logo: Raider GE78 HX | `steelseries-alc` | `54-light-bar-lid-logo` |
| `1038:1132`, `1038:1138`, `1038:1144`, `1038:113C` | 35 lights along the front: GE66 Raider and its special editions | `steelseries-alc` | `35-light-bar` |
| `1038:1134`, `1038:1139`, `1038:113E`, `1038:1145` | 30 lights along the front: GE76 Raider and its special editions | `steelseries-alc` | `30-light-bar` |
| `1038:1130` | 24 lights along the front, one at the side, one for both rear corners: GT76 | `steelseries-alc` | `26-light-bar` |
| `1038:1124` | 24 lights on the back of the lid, two lines like wings: GE63 and GE73 Raider | `steelseries-alc` | `24-light-bar` |
| `1038:1146`, `1038:114F` | 27 lights along the rear edge, one in the middle of the vent above it, the lid's logo: Titan GT77 | `steelseries-alc` | `27-light-rear-bar-lid-logo` |
| `1038:1161`, `1038:115F` | 3 lights and the lid's logo: Raider 18 HX, Raider A18 HX, Stealth 18 | `steelseries-alc` | `3-light-bar-lid-logo` |
| `1038:1163` | 3 lights: Stealth 18 Mercedes-AMG | `steelseries-alc` | `3-light-bar` |
| `1038:115B`, `1038:1169` | 5 lights at the touch pad and the lid's logo: Titan 18 HX and its Dragon Edition | `steelseries-alc` | `5-light-touch-pad-lid-logo` |
| `1038:1165`, `1038:1157` | The lid's logo alone: Stealth 18 HX AI, Raider GE78 HX with the smart touch pad | `steelseries-alc` | `lid-logo` |
| `1770:FF00` | The touch pad's two lights: GT75 | `msi-3-region-keyboard` | `2-light-touch-pad` |

## What each controller can do

| Driver | Animations from the app | Effects it plays by itself (the "H" effects) | Keeps a lighting in its memory |
|---|---|---|---|
| `steelseries-klc` | Yes | Yes, waves and the key reaction too | Yes |
| `steelseries-alc` | Yes | Yes, waves too | Yes |
| `msi-per-key-keyboard` | In few shades: it takes one color after another | Yes, waves too | Yes |
| `msi-zone-keyboard`, `msi-4-zone-keyboard` | Yes | Yes, each zone its own loop | Yes |
| `msi-3-region-keyboard` | Yes | No | No |
| `msi-one-color-keyboard` | No: a lighting that stands still | The nearest of its own: breathing, flashing, double flashing, two color cycles, a rainbow | Yes |
| `msi-keyboard-light` | No: the brightness, in three steps | No | - |

**An older 3-region keyboard that stays as it is?** Some of them take a free color and do nothing with it. They know
eight colors of their own: choose the package "3-region keyboard of eight colors" for it (**Settings › Hardware ›
Choose another**).

**A dim SteelSeries keyboard?** The controller multiplies every color by a scale of its own, and it can be a dim one.
The keyboard's package sets the scale: `"driverOptions": { "colorScale": [255, 255, 255] }` is all of it
([Device packages, section 3](device-packages.md#3-the-format-field-by-field)).

**The key that dims the lights** - Fn with F8 - changes the brightness of the SteelSeries controllers themselves, under
the colors the app sends. With `"driverOptions": { "lightKey": true }` in the keyboard's package (the 1st version has
it) the two are one: the app's main brightness is the controllers' own, and it follows the key (**Settings › General**,
"The keyboard's light key changes the main brightness"). At a press the controllers go to the next step below by
themselves, 75, 50, 25, 0 or 100%, and the app only shows it: it sends nothing (`AfterLightKey` in `SsProtocol.cs`).
The driver knows five codes of such a key (`LightKeys`). The level itself can only be set, not read.

The commands for the brightness (`0C 00`) and the color scale (`51 00`) have the keyboard's controller set up every
light anew, and it stands still for that: the row of keys that is lit at that moment flashes, brighter than it ever is.
The driver shows the keys black for 25 ms before either (`SetUpAnew` in `SteelSeriesHub.cs`), and sends four
brightnesses a second at the most.

## Not supported

| What | Why |
|---|---|
| `1038:1126`, `1038:1128`, `1038:1136`, `1038:1140`, `1038:1142` | Lights of MSI's monitors: the app is for what is built into the laptop |
| MSI's USB keyboards for desktops (Vigor) | The same |
| `1462:1605`, `1462:1570`, `1462:1572` | How many lights they have is not known |
| The zone keyboards' own brightness step, 0 to 4 | The app makes the colors themselves darker and leaves the step alone; a keyboard whose step is 0 stays dark |
| On Windows: keyboards of one fixed color on laptops with the light's level at the embedded controller's address `0xF3` | The driver writes the level at `0xD3` alone. On Linux they work where the kernel shows the light |
