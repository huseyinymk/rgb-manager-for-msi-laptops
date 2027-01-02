<p align="center">
  <img src="../../assets/banner.svg" width="100%" alt="RGB Manager for MSI Laptops">
</p>

<p align="center">
    <a href="https://github.com/huseyinymk/rgb-manager-for-msi-laptops/releases/latest"><img alt="Latest release" src="https://img.shields.io/github/v/release/huseyinymk/rgb-manager-for-msi-laptops?style=for-the-badge&logo=github&label=release&color=1a1a2e&labelColor=0d0d0d"></a>
    <a href="https://github.com/huseyinymk/rgb-manager-for-msi-laptops/releases/latest"><img alt="Windows and Linux" src="https://img.shields.io/badge/Windows%20%C2%B7%20Linux-1a1a2e?style=for-the-badge&labelColor=0d0d0d"></a>
    <a href="../../LICENSE"><img alt="License GPL-3.0" src="https://img.shields.io/badge/license-GPL--3.0-1a1a2e?style=for-the-badge&labelColor=0d0d0d"></a>
</p>

<p align="center">Eine Lichtsteuerung speziell für MSI-Laptops. Mit Beleuchtung in Ebenen, 180+ Effekten, eigenen
Auslösern und Dutzenden weiteren Funktionen steuern Sie die Lichter Ihres Laptops ganz nach Ihren Wünschen.</p>

<p align="center"><b>🌐 Sprachen 🌐</b></p>

<p align="center">
  <a href="../../README.md">English</a> ·
  <a href="README.tr.md">Türkçe</a> ·
  <a href="README.ar.md">العربية</a> ·
  <a href="README.az.md">Azərbaycanca</a> ·
  <a href="README.bn.md">বাংলা</a> ·
  <b>Deutsch</b> ·
  <a href="README.el.md">Ελληνικά</a> ·
  <a href="README.es.md">Español</a> ·
  <a href="README.fa.md">فارسی</a>
</p>

<p align="center">
  <a href="README.fr.md">Français</a> ·
  <a href="README.he.md">עברית</a> ·
  <a href="README.hi.md">हिन्दी</a> ·
  <a href="README.id.md">Bahasa&nbsp;Indonesia</a> ·
  <a href="README.it.md">Italiano</a> ·
  <a href="README.ja.md">日本語</a> ·
  <a href="README.ko.md">한국어</a> ·
  <a href="README.mr.md">मराठी</a> ·
  <a href="README.nl.md">Nederlands</a> ·
  <a href="README.pl.md">Polski</a> ·
  <a href="README.pt-BR.md">Português&nbsp;(Brasil)</a>
</p>

<p align="center">
  <a href="README.ru.md">Русский</a> ·
  <a href="README.sv.md">Svenska</a> ·
  <a href="README.ta.md">தமிழ்</a> ·
  <a href="README.te.md">తెలుగు</a> ·
  <a href="README.th.md">ไทย</a> ·
  <a href="README.ur.md">اردو</a> ·
  <a href="README.vi.md">Tiếng&nbsp;Việt</a> ·
  <a href="README.zh-CN.md">简体中文</a> ·
  <a href="README.zh-TW.md">繁體中文</a>
</p>

<p align="center"><b>▶️ Videos (Zum Abspielen klicken) ▶️</b></p>

<p align="center">
    <a href="https://youtu.be/rcNl4HEWB9w"><img src="../../assets/videos/introduction.de.webp" width="49%" alt="RGB Manager for MSI Laptops – Vorstellung"></a>
    <a href="https://youtu.be/zhLmu03dypY"><img src="../../assets/videos/setup.de.webp" width="49%" alt="RGB Manager for MSI Laptops – Einrichtung"></a>
</p>

---

## So funktioniert es

Für Windows und für Linux, wahlweise mit Fenster oder im Terminal.

### 1. Installieren

**Windows:** Laden Sie `rgb-manager-for-msi-laptops_windows.exe` von
[Releases](https://github.com/huseyinymk/rgb-manager-for-msi-laptops/releases/latest) herunter und starten Sie die
Datei. Wenn Windows eine Warnung zeigt, klicken Sie auf **Weitere Informationen** und dann auf **Trotzdem ausführen**:
Die App ist noch nicht signiert.

**Linux:** Laden Sie die Datei für Ihre Distribution von
[Releases](https://github.com/huseyinymk/rgb-manager-for-msi-laptops/releases/latest) herunter, öffnen Sie in diesem
Ordner ein Terminal und geben Sie den passenden Befehl ein:

```bash
# Debian, Ubuntu, Linux Mint
sudo apt install ./rgb-manager-for-msi-laptops_debian_amd64.deb

# Arch, CachyOS, EndeavourOS
sudo pacman -U rgb-manager-for-msi-laptops_arch_x86_64.pkg.tar.gz

# Fedora, Bazzite and others
tar xf rgb-manager-for-msi-laptops_linux_x64.tar.gz && ./rgb-manager-for-msi-laptops/install.sh
```

Nach der Einrichtung finden Sie Ihre Beleuchtungsgeräte auf der Startseite.

### 2. Beleuchtung gestalten

- **Links:** Ebenen hinzufügen und verwalten.
- **Mitte:** Farben, Tempo und die übrigen Einstellungen des Effekts festlegen.
- **Rechts:** Ihr Gerät einrichten.
- **Unten:** Ihre Tastatur, live. Wählen Sie mit der Maus Tasten oder Zonen aus und geben Sie nur diesen einen Effekt.

### 3. Machen Sie es zu Ihrem

- Erstellen Sie eine eigene Animation, Bild für Bild.
- Verwandeln Sie ein Bild oder GIF in einen Effekt.
- Kopieren Sie das Design eines Geräts auf ein anderes.
- Fügen Sie Auslöser hinzu: Die Lichter ändern sich von selbst, wenn der Akku fast leer ist, ein Spiel startet oder
  das Netzteil angeschlossen wird.
- Legen Sie mehrere Profile an und wechseln Sie per Tastenkürzel zwischen ihnen.

### Im Terminal

`rmfml` = `rgb-manager-for-msi-laptops`

```text
rmfml keyboard effect fire
rmfml keyboard add starlight keys=wasd
rmfml brightness 40
```

[Alle Befehle](../../docs/guides/commands.md)

---

## Unterstützte Laptops

Ob Ihr Laptop dabei ist, zeigt [die Liste der unterstützten Controller](../../docs/guides/controllers.md). Fehlt etwas
oder ist etwas falsch, [melden Sie es
hier](https://github.com/huseyinymk/rgb-manager-for-msi-laptops/issues/new/choose).

## Mitmachen

Wenn Sie einen Laptop hinzufügen, einen Treiber schreiben, eine Übersetzung verbessern oder die App selbst bauen
möchten, lesen Sie [die Anleitungen](../../docs/guides/README.md).

## Lizenz

Copyright (C) 2026, 2027 Hüseyin Yamakoğlu · [huseyin@yamakoglu.com](mailto:huseyin@yamakoglu.com)

Freie Software unter der Lizenz [GPL-3.0-only](../../LICENSE), ohne jede Gewährleistung. Lizenzen der Bibliotheken:
[THIRD-PARTY-NOTICES.md](../../THIRD-PARTY-NOTICES.md)

## Rechtliche Hinweise

### 1. Keine Verbindung

Dies ist ein unabhängiges Projekt. Es wurde weder von MSI, SteelSeries oder GitHub entwickelt noch wird es von ihnen
empfohlen oder unterstützt. Die Namen und Logos gehören ihren Inhabern. [Marken](../../TRADEMARKS.md)

### 2. Keine Dateien der Hersteller

Dieses Repository und seine Releases enthalten keinen Code, keine Programme und keine Firmware von MSI oder
SteelSeries. Das Drachenemblem, das die App für das Licht auf dem Deckel zeigt, gehört MSI und fällt nicht unter die
Lizenz.

### 3. Ihre Hardware

Die App ändert an Ihrem Laptop nur die Lichter. Das BIOS, die Lüfter, den Akku und die Firmware der Controller ändert
sie nicht.

### 4. Ihre Verantwortung

Sie nutzen die App auf eigene Gefahr. Einige Effekte blinken schnell und können bei Menschen mit fotosensibler
Epilepsie Anfälle auslösen. [Haftungsausschluss](../../DISCLAIMER.md)

### 5. Datenschutz

Ausführliche Informationen finden Sie in [privacy.md](../../docs/guides/privacy.md).
