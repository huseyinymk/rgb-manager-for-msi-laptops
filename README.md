<p align="center">
  <img src="assets/banner.svg" width="100%" alt="RGB Manager for MSI Laptops">
</p>

<p align="center">
    <a href="https://github.com/huseyinymk/rgb-manager-for-msi-laptops/releases/latest"><img alt="Latest release" src="https://img.shields.io/github/v/release/huseyinymk/rgb-manager-for-msi-laptops?style=for-the-badge&logo=github&label=release&color=1a1a2e&labelColor=0d0d0d"></a>
    <a href="https://github.com/huseyinymk/rgb-manager-for-msi-laptops/releases/latest"><img alt="Windows and Linux" src="https://img.shields.io/badge/Windows%20%C2%B7%20Linux-1a1a2e?style=for-the-badge&labelColor=0d0d0d"></a>
    <a href="LICENSE"><img alt="License GPL-3.0" src="https://img.shields.io/badge/license-GPL--3.0-1a1a2e?style=for-the-badge&labelColor=0d0d0d"></a>
</p>

<p align="center">A lighting manager made for MSI laptops. With layered lighting, 180+ effects, custom triggers and
dozens of other features, it lets you control the lights of your laptop just the way you like.</p>

<p align="center"><b>🌐 Languages 🌐</b></p>

<p align="center">
  <b>English</b> ·
  <a href="docs/i18n/README.tr.md">Türkçe</a> ·
  <a href="docs/i18n/README.ar.md">العربية</a> ·
  <a href="docs/i18n/README.az.md">Azərbaycanca</a> ·
  <a href="docs/i18n/README.bn.md">বাংলা</a> ·
  <a href="docs/i18n/README.de.md">Deutsch</a> ·
  <a href="docs/i18n/README.el.md">Ελληνικά</a> ·
  <a href="docs/i18n/README.es.md">Español</a> ·
  <a href="docs/i18n/README.fa.md">فارسی</a>
</p>

<p align="center">
  <a href="docs/i18n/README.fr.md">Français</a> ·
  <a href="docs/i18n/README.he.md">עברית</a> ·
  <a href="docs/i18n/README.hi.md">हिन्दी</a> ·
  <a href="docs/i18n/README.id.md">Bahasa&nbsp;Indonesia</a> ·
  <a href="docs/i18n/README.it.md">Italiano</a> ·
  <a href="docs/i18n/README.ja.md">日本語</a> ·
  <a href="docs/i18n/README.ko.md">한국어</a> ·
  <a href="docs/i18n/README.mr.md">मराठी</a> ·
  <a href="docs/i18n/README.nl.md">Nederlands</a> ·
  <a href="docs/i18n/README.pl.md">Polski</a> ·
  <a href="docs/i18n/README.pt-BR.md">Português&nbsp;(Brasil)</a>
</p>

<p align="center">
  <a href="docs/i18n/README.ru.md">Русский</a> ·
  <a href="docs/i18n/README.sv.md">Svenska</a> ·
  <a href="docs/i18n/README.ta.md">தமிழ்</a> ·
  <a href="docs/i18n/README.te.md">తెలుగు</a> ·
  <a href="docs/i18n/README.th.md">ไทย</a> ·
  <a href="docs/i18n/README.ur.md">اردو</a> ·
  <a href="docs/i18n/README.vi.md">Tiếng&nbsp;Việt</a> ·
  <a href="docs/i18n/README.zh-CN.md">简体中文</a> ·
  <a href="docs/i18n/README.zh-TW.md">繁體中文</a>
</p>

<p align="center"><b>▶️ Videos (Click to Play) ▶️</b></p>

<p align="center">
    <a href="https://youtu.be/rcNl4HEWB9w"><img src="assets/videos/introduction.en.webp" width="49%" alt="RGB Manager for MSI Laptops – Introduction"></a>
    <a href="https://youtu.be/zhLmu03dypY"><img src="assets/videos/setup.en.webp" width="49%" alt="RGB Manager for MSI Laptops – Setup"></a>
</p>

---

## How to use it

Use it on Windows or on Linux, with its window or from a terminal.

### 1. Install

**Windows:** Download `rgb-manager-for-msi-laptops_windows.exe` from
[Releases](https://github.com/huseyinymk/rgb-manager-for-msi-laptops/releases/latest) and run it. If Windows shows a
warning, click **More info**, then **Run anyway**: the app is not signed yet.

**Linux:** Download the file for your distribution from
[Releases](https://github.com/huseyinymk/rgb-manager-for-msi-laptops/releases/latest), open a terminal in that folder
and type its command:

```bash
# Debian, Ubuntu, Linux Mint
sudo apt install ./rgb-manager-for-msi-laptops_debian_amd64.deb

# Arch, CachyOS, EndeavourOS
sudo pacman -U rgb-manager-for-msi-laptops_arch_x86_64.pkg.tar.gz

# Fedora, Bazzite and others
tar xf rgb-manager-for-msi-laptops_linux_x64.tar.gz && ./rgb-manager-for-msi-laptops/install.sh
```

When the setup is done, your lighting devices are on the home page.

### 2. Design your lighting

- **Left:** Add layers and manage them.
- **Middle:** Set the colors, the speed and the other settings of the effect.
- **Right:** Set up your device.
- **Bottom:** Your keyboard, live. Select keys or zones with the mouse and give an effect to them alone.

### 3. Make it your own

- Create your own animation, frame by frame.
- Turn a picture or a GIF into an effect.
- Copy the design of one device to another.
- Add triggers: the lights change by themselves when the battery is low, a game opens or the charger is plugged in.
- Make several profiles and switch between them with a hotkey.

### From a terminal

`rmfml` = `rgb-manager-for-msi-laptops`

```text
rmfml keyboard effect fire
rmfml keyboard add starlight keys=wasd
rmfml brightness 40
```

[All commands](docs/guides/commands.md)

---

## Supported laptops

See [the list of supported controllers](docs/guides/controllers.md) for your laptop. If something is missing or wrong,
[report it here](https://github.com/huseyinymk/rgb-manager-for-msi-laptops/issues/new/choose).

## Contribute

To add a laptop, write a driver, improve a translation or build the app yourself, see
[the guides](docs/guides/README.md).

## License

Copyright (C) 2026, 2027 Hüseyin Yamakoğlu · [huseyin@yamakoglu.com](mailto:huseyin@yamakoglu.com)

Free software under the [GPL-3.0-only](LICENSE) license, without any warranty. Licenses of the libraries:
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)

## Legal notices

### 1. No affiliation

This is an independent project. It is not made, endorsed or supported by MSI, SteelSeries or GitHub. The names and
logos belong to their owners. [Trademarks](TRADEMARKS.md)

### 2. No files from the makers

This repository and its releases contain no code, programs or firmware of MSI or SteelSeries. The dragon emblem that
the app shows for the light on the lid belongs to MSI and is not covered by the license.

### 3. Your hardware

The app changes only the lights of your laptop. It does not change the BIOS, the fans, the battery or the firmware of
a controller.

### 4. Your responsibility

You use the app at your own risk. Some effects flash quickly and can trigger seizures in people with photosensitive
epilepsy. [Disclaimer](DISCLAIMER.md)

### 5. Privacy

For detailed information, see [privacy.md](docs/guides/privacy.md).
