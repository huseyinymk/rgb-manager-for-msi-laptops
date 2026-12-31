# The lights from a terminal

Everything the app's window does to the lights, `rmfml` does from a terminal, a script, a shortcut or a Stream Deck -
on Windows and on Linux alike. It is short for `rgb-manager-for-msi-laptops`: either name is the same command.

The install brings the command: on Windows the installer puts its folder on your account's PATH (a terminal opened
after the install has it), on Linux the package puts it into `/usr/bin`. On Linux the window is `rmfml --window`,
which the desktop's menu entry starts; on Windows it is the app's own shortcut.

There is one pattern: **what, then what to do with it, then `setting=value`.**

```text
rmfml keyboard effect comet speed=2 color=red
      what     do     name  settings
```

Three things hold for every command:

- **A name alone shows and changes nothing:** `rmfml keyboard`, `rmfml profiles`, `rmfml settings`.
- **What is typed wrong changes nothing** and is answered with what would do ("Did you mean ...?").
- **The change is saved at once** into the profile in use, as the window's Save does. `rmfml <zone> undo` takes
  back the last change of a zone.

`rmfml help` lists everything; this page shows the everyday ones.

## The first steps

```text
rmfml setup
```

The setup of the window, as questions: which keyboard this is, what is printed on its keys, whether the bar and the logo
are yours, and whether every light does what it should. Where the app cannot light the laptop yet it shows a report of
it, and the address on GitHub where you can ask for support with it. Everything it asks can be changed later with it.

A light is missing? `rmfml report laptop` shows that report at any time, and `rmfml report laptop save
report.json` keeps it as a file. The app sends it nowhere.

## Everyday use

```text
rmfml                        how the lights are now
rmfml off                    ... on, toggle
rmfml brightness 40          ... +10, -10, or "screen": as bright as the screen
rmfml profile "My lights"    ... next, prev
```

## A zone

A zone is called by its name - `rmfml zones` lists the ones here - or `all`.

```text
rmfml keyboard                          its layers, numbered from the top
rmfml keyboard color "#ff8000"          one color; names do too: red, orange, sky ...
rmfml keyboard effect fire              an effect instead of the layers it has
rmfml keyboard add starlight keys=wasd  one more layer on top, on these keys alone
rmfml keyboard set 2 speed=3            change layer 2
rmfml keyboard remove 2                 ... hide 2, show 2, move 2 up, duplicate 2
rmfml keyboard copy bar                 its layers on the bar too, as far as the bar can show them
rmfml keyboard paint esc=red f1-f4=blue rest=black
rmfml bar mode hardware                 the device plays it by itself
rmfml logo brightness 40                ... main, screen
```

`rmfml effects` lists the effects, `rmfml effects comet` the settings of one with what they take. Where an
effect takes several colors, the name of a theme does as well: `colors=ocean`. `rmfml themes` lists them, `themes
save "Evening" red,orange,#400080` keeps one of your own. While the app runs, a zone before the name shows the settings
the effect has there: `rmfml effects keyboard lockKeys`.

Beside an effect's own settings every layer takes `keys=` (a group such as `wasd`, `arrows`, `numpad`; a key by its
legend, `esc`; a range of them, `f1-f4`; more with commas), `opacity=50`, `blend=add`, `enter=fade:0.5` and
`exit=wipe:1:left`.

## When something happens

```text
rmfml keyboard when batteryBelow=20 and onBattery effect breathing color=red
rmfml all when plugged effect comet color=green for=once
```

`rmfml conditions` lists what a trigger can wait for. `for=` says how long its layer plays: `while` (as long as the
conditions hold), `once`, `3x` or `10s`.

## By itself

```text
rmfml rules add game.exe "My lights"
rmfml schedule add 22:00 brightness 20 days=weekdays
rmfml schedule add 7:30 on
```

## The app

```text
rmfml settings               all of them; "settings fps 30" changes one
rmfml start                  the app in the background
rmfml run                    the app in this terminal, without a window (a service does this)
rmfml restart
rmfml stop
rmfml log 100                what it wrote down
rmfml links                  where the pages of the project are now
rmfml backup lights.zip      profiles, animations and settings in one file
rmfml restore lights.zip     ... and back: what is there now is kept in a file beside the data folder
```

`rmfml settings autostart on` starts the app by itself. On a Linux without a desktop that is a service of systemd
(`systemctl --user status rgb-manager-for-msi-laptops`), which runs from the computer's start on, before anybody logs
in. Your account has to be in the group `plugdev` for it, as the first account of a Debian or an Ubuntu is. Elsewhere,
and for a keyboard with a light of one color: `sudo usermod -aG plugdev $USER`, then log in again.

What only the window can do is what is drawn or clicked on a picture: frame animations, a picture on the keys, the LED
mapping tool and the tools for developers.

A command that needs the app starts it when it does not run.

## In a script

The exit code is 0 when it is done, 1 when it could not be done, 2 when the command was not understood. Into a file or a
pipe the answer is plain text without colors, and so it is everywhere with `NO_COLOR=1`. Numbers are written with a dot
in every language, and the names of commands, effects and settings are the same in every language - the window's names
in your language do as well.

## Trying it without lights

With `RMFML_PRETEND=reference` in the environment every command goes to a made-up laptop: no light is touched, and
the app that runs is not asked. Start that laptop in one terminal with `rmfml run` and give it commands in another.

Other laptops: `keyboard-only`, `none` (nothing the app could light), `unknown` (a controller it does not know),
`partly-known` (one it knows and one it does not) and `driver:` with a driver's id. `+silent` behind a name makes a
laptop whose controllers do not answer. `rmfml setup` begins there as on a new laptop.
