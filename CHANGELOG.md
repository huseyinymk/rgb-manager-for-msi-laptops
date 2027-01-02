# Changelog

What changed in each release, the newest first.

## [1.0.1] - 2027-01-02

### Added

- **Lock screen and shutdown on Linux:** The lock screen and shutdown triggers now work on Linux.

### Fixed

- **Lights on Linux:** Fixed an issue that prevented the app from finding the light controllers on Linux.
- **Controller check on Linux:** Light commands are no longer sent to a different device that takes the place of a light
  controller.
- **Tray icon on Linux:** Fixed an issue that prevented the tray icon from appearing on Linux.
- **Start with the desktop on Linux:** Switched off in the app, the start stays in the desktop's own list of startup
  apps, and can be switched on again there.
- **Second window:** Fixed an issue that could open a second, frozen window when you double-clicked the tray icon.
- **Home page:** On a laptop with four lights, the light bar's picture can be read in the smallest window too.
- **Hotkeys in the terminal:** The terminal tells you when another program already uses the hotkey you set.
- **Update command:** A copy that is not installed yet says so, and no longer calls itself a build of the source code.

### Changed

- **Moved links:** If the repository moves to a new address, you confirm it once instead of for every link.

## [1.0.0] - 2027-01-01

RGB Manager for MSI Laptops was developed in private for months. With this release it becomes open source, and its
development goes on in the open.

Only the main features are listed here; the full list would be much longer.

### Added

- **Modular design:** The engine does not depend on the hardware. What a device is, how it looks, where its data is read
  and how it is given commands is kept in packages.
- **Hardware:** The lights of the keyboards, light bars, touch pads and lid logos of MSI laptops
  ([the list of supported controllers](docs/guides/controllers.md)).
- **180+ effects:** Added in layers, for the whole device or for the keys and zones you select.
- **Live playback at up to 60 FPS:** As fast as the hardware allows.
- **Triggers and profiles:** The lights change by themselves when the battery is low, a game opens, the charger is
  plugged in, or one of the dozens of other triggers you set goes off.
- **Animation editor:** Animations made frame by frame, and effects made from a picture or a GIF.
- **Brightness:** Separate for each device, or one main brightness for all. The main brightness can follow the
  brightness of the screen.
- **Color correction:** The colors of each zone can be adjusted. Keyboards with a SteelSeries controller show colors at
  full brightness.
- **Windows and Linux:** The same foundation on both, from a window or from a terminal.
- **Updates from inside the app.**
- **29 languages.**
- **Developers page:** Tools for adding new hardware.

[1.0.1]: https://github.com/huseyinymk/rgb-manager-for-msi-laptops/releases/tag/v1.0.1
[1.0.0]: https://github.com/huseyinymk/rgb-manager-for-msi-laptops/releases/tag/v1.0.0
