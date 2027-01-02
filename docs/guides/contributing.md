# Contributing

Thank you for helping more laptops light up.

The project takes **issues, not pull requests**: all of its code has one owner, who can decide about it alone. What
helps most is what only you can know - what your laptop has, which light a command lit, what went wrong. Nothing needs
to be built for that.

| You send | With the form | It reaches users |
|---|---|---|
| A package you made in the app (a keyboard, a light bar, a logo, an EC map): the `.rgbpkg` file | **My laptop** | with the next release; before that anyone can import the file |
| That a controller of the [list](controllers.md) works on your laptop, or does not | **My laptop** | in the driver or the package, if something is wrong |
| What a controller the app does not know understands: its USB ids, which command lights which light, a capture | **My laptop** | as a driver, written here from those facts |
| What went wrong | **Something is wrong** | with a release |
| What the app should do | **An idea** | with a release, if it is taken up |
| A text that is missing, wrong or cut off in your language | **A translation** | with a release |

The forms are in the project's repository on GitHub (the button with the app's name on Settings › About opens it).
Each has a box to tick: that what you send, your later comments included, may be used, changed and published in every
version of the app, free of charge and under any license. Send only what you found out or made yourself - not another
program's files, code or pictures.

With a package or a report about a laptop (Settings › Developers needs Settings › General › **Developer mode**):

- paste Settings › Developers › **Hardware information** in (its **Copy** button; where the app finds no controller,
  the **Device details** of its setup page list the same devices);
- say how you checked it (Settings › Hardware › Check, an effect that moved the right way, the reading in Hardware
  information), and what you could not check;
- a capture of what the laptop's own lighting program sends: note what you changed in the program at each moment, one
  change at a time;
- a `.rgbpkg` file is a zip: GitHub takes it once it is renamed to `.zip` (**Save as file** in the LED mapping tool or
  the EC dump tool writes it);
- a driver you wrote for yourself: attach the report of the **driver test bench** (Settings › Developers › Driver test
  bench › **Open the test bench**, **Run all**, then **Save report**), and say what each command does. The driver of
  the app is written from what you say, not from your code.

## A version of your own

The license lets you change the app and publish what you made, as long as you publish its whole source code under the
same license ([License](#license)). The rest of this page is for you: how the code is written and checked.

1. Build after a change (see [the guides' index](README.md#build-run-test)):

   ```bat
   powershell -ExecutionPolicy Bypass -File build\build.ps1
   ```

   It runs every check and self-test first and makes no exe while one fails. A fault you find gets a test that fails
   with it, before it is fixed: the next build then knows it too. While you work, run the one you need by itself
   (`build\check.ps1 -All`, `tools\loop-selftest.ps1 <a section>`, `tools\effect-selftest.ps1`,
   `tools\golden-trace.ps1 compare`), or build with `-NoTests`. A change of the Linux side: `build\build.ps1 -Linux`
   makes the three packages beside the exe (on Linux: `dotnet run --project build/linux`), and `bash
   tools/linux-try.sh <the package>` as root in a virtual machine or WSL tries one as a new account without a desktop:
   the `.deb` on a Debian, `.pkg.tar.gz` on an Arch, `_linux_x64.tar.gz` on any. With the package installed, `python3
   tools/linux-usb-try.py` plugs made-up controllers into the kernel (it needs the module `vhci_hcd`) and looks
   whether the app finds them, lights them and hears their keys.

   The build checks every package with the app's own rules and stops with a plain sentence when one is broken. It
   also refuses a driver's namespace or a laptop model in `src/` (MODULAR): the engine and the app know no particular
   device - what a device needs lives in its packages. `check.ps1 -All` ends with the spine alone: the engine and the
   drivers built without the app (`src/App`, `src/Ui`, `src/Cli`), which no driver and no file of the engine may use.
   `build\check.ps1` without `-All` builds the app and the spine and nothing else, while you work on a driver or the
   engine.
2. **A driver:** give its controllers a line in the [list of controllers](controllers.md) - the USB ids, the laptops,
   the package. The protocol's summary says what each command does. Run the test bench on the laptop; a test you did not
   run stays "not run" - never mark it passed by hand. A signal driver has no bench: look at its "Reading sources" line
   (Hardware information) and how the reading follows a change. Code the bench cannot reach - a protocol's bytes, a
   writer's pace, a driver that finds its own controllers - gets a small test of its own ([Light drivers, section
   7](light-drivers.md#7-build-and-run)).
3. **A change of the engine or the app:** run `tools\golden-trace.ps1 compare` too. It replays fixed scenarios on the
   reference machine and compares every packet with the recorded ones: a difference is a change of what that laptop
   gets - it is right and the traces are recorded anew, or it is a mistake.
4. **A text the app shows, new or changed:** its pair in every file of `languages`, and `tools\lang-check.ps1` says
   `LANG OK` - `MISSING`, `EXTRA` and `DUPS` all 0 ([Texts and the language packs](#texts-and-the-language-packs)).
   A language you do not speak: say so when you send it in, its pairs are added then.
5. Keep to the style of the code around yours: English comments that say *why*, no new dependencies
   ([The code](#the-code)).

The self-tests and the golden traces build what they test from the sources themselves. GitHub builds every push and runs
`build\check.ps1 -All` and the golden traces on it (`.github/workflows/build.yml`); the exe and the Linux packages it
made can be downloaded from the run's page, and a version's tag puts them into the draft of a release. It does not run
the self-tests: they measure times, which its shared computers do not keep. Whether .NET, the libraries and the
actions are the newest ones, `tools\check-versions.ps1` tells.

## The code

- **C# of .NET 11.** The .NET 11 SDK builds the app and every tool from their projects
  (`rgb-manager-for-msi-laptops.csproj`, `tools\*.csproj`); keep to the style of the code around yours.
  `build\check.ps1 -All` builds every project and tells.
- **Nothing to install but the SDK.** No NuGet package beyond the app's own (Avalonia and SkiaSharp, which draw the
  windows), no library of your own: the app is one exe, and a driver uses .NET and the engine ([Light drivers, section
  1](light-drivers.md#1-what-you-need)).
- **English** names, comments and texts in the code. A comment says *why*, by its technical reason alone.
- **Every source file begins with the notice of the license** - the copyright line, GPL version 3 only, no warranty -
  as the files around it do; `build\check.ps1 -All` refuses one without it. In a version of your own the line of the
  one who wrote the file stays, and yours comes under it.
- **The effects' settings are parameters.** What someone may want to set in an animation (a speed, a color, a size)
  is a `ParamSpec` of the effect, not a number in its code: the settings panel is made from the parameters. A setting
  that does nothing is not shown: `.When("display", "fill")` ties it to another one's values, `.OnRow()` and `.OnArea()`
  to zones with more than one light or with rows. The effect self-test plays every setting and fails on one that is
  shown and changes nothing, or hidden and changes something.
- **Nothing unused.** `build\check.ps1 -All` fails on a private or internal member nothing uses, on a field that is only
  ever assigned, on a member that is not private but used only inside its own type (make it private), on a file of
  `tools\`, `docs\` or `build\` nothing names (`tools\dead-code.cs`; its header says what it cannot see) and on a key
  of the Turkish pack no text is; every compile stops on the compiler's own warnings for unused code (an unused
  variable or field, code that never runs), and nothing may silence them. Remove what your change leaves unused -
  nothing is kept "for later".
- **Never block the UI thread** on hardware or a slow read; what waits runs on a thread of its own.
- **Time stamps come from `Ticks.Now`.** It is the 64-bit `Environment.TickCount64` and never wraps; the 32-bit
  `Environment.TickCount` wraps every 49.7 days, and a tray app on a laptop that sleeps lives that long - a stamp
  of it reads "a moment ago" when it is weeks old. Keep stamps in a `long` and ask `Ticks.Since(stamp)`
  (`src/Core/Ticks.cs`) for their age instead of subtracting yourself.
- **Culture.** Numbers, ids and files are read and written with the invariant culture and ids compared ordinally: on a
  Turkish Windows "i" is upper-cased to "İ" and "2,5" is a number. A text shown in capitals goes through `L.Upper`
  (the rules of the language shown); a number a page shows through `L.Num` ([Texts](#texts-and-the-language-packs)). A
  pattern that sets case aside (`RegexOptions.IgnoreCase`, `(?i)`) takes `RegexOptions.CultureInvariant` too - in the
  Turkish culture "I" is not the capital of "i" -, and a number that is no text of a page (a log line, a report, a
  tool's output) is formatted with `CultureInfo.InvariantCulture`. `build\check.ps1 -All` refuses such a pattern without
  it in all the code and the scripts, and a number format without it in all the C# - the app's, the drivers', the
  tools' and the guides' code - and in the scripts; the loop self-test reads the IL of the self-tests, the golden
  traces, the package checker and the guides' templates for a number joined to a text without one (`"x = " + d`).

## Texts and the language packs

Every text the app shows is written in English in the code, and a language pack gives it in the user's language. The
app ships one file for each language it speaks, `languages/<code>.json` (`de.json`, `pt-br.json`: the code in lower
case); its `_name` is the language's own name, which the list in Settings shows.

- **In the code:** a text of the app goes through `L.T("…")`, or `L.F("… {0} …", args)` when it carries values
  (`src/App/Lang.cs`). The names, descriptions and parameter texts of the effects, the trigger conditions and the
  entrance and exit animations are plain English literals in the engine, translated where the pages show them.
- **A package's texts** - the names of a device, its zones and its readings, the words for a zone, a driver's reason for
  a dimmed reading - come from the package itself where it gives the language (`"names"`, `"words"`, `"reasons"`), and
  from the language pack where it does not: there the key is `[package]` before the English, as `"[package] Silent"`.
  The built-in packages carry their Turkish, the packs carry the other languages.
- **Its pair:** every such text has an entry in every `languages/*.json` - the key the English text exactly as the code
  writes it (a changed word or full stop is a new key), the value its translation, with the key's `{0}` placeholders
  and `\r\n` breaks. A text without a pair shows in English. Remove the pair of a text that is gone. A translation
  follows Windows' own words in that language and speaks to the reader politely; the Turkish is "tıklayın", "seçin",
  "dizüstü", "dokunmatik yüzey".
- **A new language** is a new file with every key of the others. The effects need names that differ from each other
  (`tools\loop-selftest.ps1 NameClashTests`), and the pages have to be looked at (below).
- **One word, two meanings:** a text that must not share its pair with the same English word elsewhere goes through
  `L.In(context, "…")`: its key is the context in square brackets before the text, as `"[color] orange"`. English shows
  the text alone.
  A script without spaces between its words (Thai) needs `_words` too: the words of its texts, a space between them; a
  line ends between two of them. Every text has to be made of these words, and the list holds no others (`WORD LIST` of
  `tools\lang-check.ps1`); a pair of letters that is no word of its own cuts the words beside it in two.
- **A language from right to left** (Arabic, Hebrew, Persian, Urdu) turns the whole window around where it is drawn
  (`Control.Mirrored`): a page is laid out from left to right as ever and knows nothing of it. Texts and pictures come
  out right by themselves; a control that draws something with a left and a right of its own - a keyboard, a table of
  bytes - says `Straight = true`, and a mark painted on a page goes between `g.Straight(...)` and `g.Restore(...)`.
- **Numbers and units** are written by the language shown, never by hand:
  - A value shown with its unit - a slider, a list row, a card - is `L.Num(value, format, unit)`: `L.Num(0.16, "0.##",
    "s")` is "0.16 s" in English and "0,16 sn" in Turkish, `L.Num(20, "0", "%")` "20%" and "%20". The unit is an id of
    `src/Engine/Effects/ValueUnits.cs` (an effect's `ParamSpec.Unit`, a slider's `Unit`, a trigger condition's),
    whose English pattern ("{0} s", "{0}%") the pack translates: the language places the unit and spells it. A new
    unit gets its line there and its pattern's pair in the pack.
  - A number inside a sentence: the sentence's pattern holds the unit ("One pass takes {0} s here" - Turkish "{0} sn
    sürer"), the number is `L.Num(value, format)` - or the number itself: `L.F` writes a number argument by the
    language too (12.5 is "12,5" in Turkish, whatever the Windows region).
  - A phrase with a number in it is one text with a placeholder, never words put together around the number: a trigger
    condition's summary is a phrase of its own ("Battery at or below {0}" - Turkish "Pil en çok {0}"), a sequence
    step's length "{0} each" ("adım başına {0}"), a name and its number "Frame {0} ({1})", "Brightness {0}", a version
    "Update to {0}" ("{0} sürümüne güncelle").
  - A count and its word is `L.Count(n, "1 layer", "{0} layers")`: each form one text of the pack ("3 katman"),
    never the number beside a word chosen by `n == 1 ? "layer" : "layers"`.
  - No text stands beside a value by hand - a word, a sentence or a name joined to a number, an id or another sentence
    with `+ " " +`: the phrase is one text with `{0}` (`L.F("LED {0}", id)`, `L.F("The program did not play. Zones:
    {0}.", zones)`). Only a label that ends with a colon may stand before its value, as a text of its own:
    `L.T("Version:") + " " + version`, and a list's "and" between its items.
  - English writes a percentage without a space ("20%", "95% of them"); a factor glued to its number ("2×").
  - The log, the diagnostics report and the files stay English with the invariant culture (see Culture above).
  - `tools\lang-check.ps1` holds the code to it: a unit without its pattern in `ValueUnits.cs` is `MISSING`; a spaced
    percent in an English text (the strings of the app's, the engine's, the drivers' and the guides' code, the texts of
    the JSON files of `packages` and `docs`, and the Markdown files), a number of a text written with a fixed dot or
    glued to a unit by hand, a count's word chosen by hand and a text put beside any value by hand are broken number
    rules (`NUMBERS`). A statement that writes the log or a report line is left out, and so are
    the files that show no text of the app (the list `$englishOnly` in the script). The loop self-test checks every
    unit, every effect's slider, the trigger summaries, the layer rows, the home card and the counts in English and
    Turkish.
- **The check** - under Windows PowerShell 5.1:

  ```bat
  powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools\lang-check.ps1
  ```

  It lists, for each pack (`-Pack <file>` reads one alone), the texts of the code and of the packages that have no pair
  (`MISSING` - a text chosen by a `?:` inside `L.T`, `L.F` or `L.Count` counts too), the keys no text of the code is
  any more (`EXTRA` - a pair left behind by a reworded or removed text),
  the duplicate keys (`DUPS` - the reader keeps the last one, so a duplicate hides a translation), the broken number
  rules (`NUMBERS`), the texts that say "legacy" or "scene" (`WORDS` - nothing a reader
  knows; a text says what its number is, what it shows), the lines of the pack that are not one `"key": "value"` pair
  (`LAYOUT`), a choice named in a text otherwise than its own pair names it (`LABELS`), and a translation without its
  key's placeholders, line breaks, file names or switches (`VALUES`): each must be none, exit code 1 otherwise;
  `build\check.ps1 -All` runs it too. A text that reaches `L.T` through a value - an array of labels, a constant -
  counts where the same file declares it; one that goes through another class is in the check's own table
  (`$throughValues`). It reads the pack with .NET Framework's JSON reader, which PowerShell 7 (`pwsh`) cannot run:
  there it stops at once, says so and ends with exit code 2 - as it does for a pack it cannot read.
- **The files of `languages` have CRLF line ends** - the only ones that have them; the sources have LF, and
  `.gitattributes` keeps every file byte for byte. They are UTF-8 without a byte order mark. Edit them with an editor
  that keeps both; a tool that rewrites line ends does not (Git Bash's `sed -i` turned a whole pack into LF once).
  Afterwards a file has as many CR as LF bytes; `build\check.ps1 -All` checks it (`LINE ENDS OK`), and that no other
  text file has a CR.
- **Wrapped text** is drawn with `UiUtil.DrawText` (with `TextFormatFlags.WordBreak`) and measured with
  `UiUtil.MeasureWrap`: they wrap at spaces, and in Chinese and Japanese between the letters
  (`src/Core/LineBreaks.cs`), the same way on Windows and Linux, and never inside a word.
- **Does it fit?** A translation is often longer than the English text. The screenshot run measures every text drawn
  through `UiUtil.DrawText` against its box and logs the ones that do not fit (`CUT OFF:`), and the controls that
  overlap or stick out of their parent (`OVERLAP:`, `STICKS OUT:`): run `bin\rgb-manager-for-msi-laptops_windows.exe
  --ui-shots <folder> --ui-lang tr`, and again with the smallest window (`--ui-scale 1 --ui-size 1100x700`: the
  smallest client area the app allows), search `%TEMP%\rgb-manager-for-msi-laptops-ui-shots-data\log.txt` for them -
  and look at the pictures of the pages you changed. The log's first `UI shots: window` line says the size the run
  had, and whether `--ui-size` was held to the smallest window.

## What is looked at

- **Data packages** are checked automatically (the build, the package rules); a wrong one can only put a light in the
  wrong place or show a wrong reading.
- **Driver code** is read for: anything that is not the driver's business (files, network, processes, other devices);
  honest capabilities and disclosure; talking only to the controllers it matched or found; the bench report - yours
  and other owners' reports are the evidence for a laptop that is not here.
- **Our drivers' own choices are not rules for yours** (see [Light drivers](light-drivers.md#9-the-rules)): a driver
  may write its device's memory or the EC, if it says so in its `Disclosure`.

## Names

- Packages are named after the **part**, not the laptop: `24-zone-rgb-keyboard-1st-version`, not the name of a laptop
  that has it. The laptops are listed inside (`boards`, `products`).
- Ids: small letters, digits and dashes, at most 60 characters. A renamed package lists its old id in `formerly`.
- A package's `version` goes up with every change; a data package can require a minimum driver version.

## License

Copyright (C) 2026, 2027 Hüseyin Yamakoğlu. The project is open source under the GNU General Public License, version 3
only (`GPL-3.0-only`, [LICENSE](../../LICENSE)): you may use, change and pass on the app; whoever passes on a changed
version gives its whole source code with it, under the same license. The libraries in the app keep their own licenses
([THIRD-PARTY-NOTICES.md](../../THIRD-PARTY-NOTICES.md)).

The license does not cover other makers' trademarks: MSI's dragon emblem in
`logo.json` of the packages with a lid logo is MSI's, kept only to show the laptop's own lid logo, and GitHub's
mark in `assets/github-icon.png` is GitHub's, the file kept unchanged and shown only on the link buttons of Settings ›
About ([TRADEMARKS.md](../../TRADEMARKS.md)). Do not add another maker's logo or artwork to a package, and name laptops
and products only to say what a package fits (`products`, `description`); effects get names of their own, not
another maker's trademark (a game's or a product's name).
