<p align="center">
  <img src="../../assets/banner.svg" width="100%" alt="RGB Manager for MSI Laptops">
</p>

<p align="center">
    <a href="https://github.com/huseyinymk/rgb-manager-for-msi-laptops/releases/latest"><img alt="Latest release" src="https://img.shields.io/github/v/release/huseyinymk/rgb-manager-for-msi-laptops?style=for-the-badge&logo=github&label=release&color=1a1a2e&labelColor=0d0d0d"></a>
    <a href="https://github.com/huseyinymk/rgb-manager-for-msi-laptops/releases/latest"><img alt="Windows and Linux" src="https://img.shields.io/badge/Windows%20%C2%B7%20Linux-1a1a2e?style=for-the-badge&labelColor=0d0d0d"></a>
    <a href="../../LICENSE"><img alt="License GPL-3.0" src="https://img.shields.io/badge/license-GPL--3.0-1a1a2e?style=for-the-badge&labelColor=0d0d0d"></a>
</p>

<p align="center">Ett belysningsprogram gjort för bärbara MSI-datorer. Med belysning i flera lager, 180+ effekter,
egna utlösare och dussintals andra funktioner styr du belysningen på din dator precis som du vill.</p>

<p align="center"><b>🌐 Språk 🌐</b></p>

<p align="center">
  <a href="../../README.md">English</a> ·
  <a href="README.tr.md">Türkçe</a> ·
  <a href="README.ar.md">العربية</a> ·
  <a href="README.az.md">Azərbaycanca</a> ·
  <a href="README.bn.md">বাংলা</a> ·
  <a href="README.de.md">Deutsch</a> ·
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
  <b>Svenska</b> ·
  <a href="README.ta.md">தமிழ்</a> ·
  <a href="README.te.md">తెలుగు</a> ·
  <a href="README.th.md">ไทย</a> ·
  <a href="README.ur.md">اردو</a> ·
  <a href="README.vi.md">Tiếng&nbsp;Việt</a> ·
  <a href="README.zh-CN.md">简体中文</a> ·
  <a href="README.zh-TW.md">繁體中文</a>
</p>

<p align="center"><b>▶️ Videor (Klicka för att spela upp) ▶️</b></p>

<p align="center">
    <a href="https://youtu.be/rcNl4HEWB9w"><img src="../../assets/videos/introduction.sv.webp" width="49%" alt="RGB Manager for MSI Laptops – Introduktion"></a>
    <a href="https://youtu.be/zhLmu03dypY"><img src="../../assets/videos/setup.sv.webp" width="49%" alt="RGB Manager for MSI Laptops – Installation"></a>
</p>

---

## Så använder du det

Använd det i Windows eller i Linux, med fönster eller från en terminal.

### 1. Installera

**Windows:** Ladda ner `rgb-manager-for-msi-laptops_windows.exe` från
[Releases](https://github.com/huseyinymk/rgb-manager-for-msi-laptops/releases/latest) och kör filen. Om Windows visar
en varning klickar du på **Mer information** (More info) och sedan på **Kör ändå** (Run anyway): appen är inte
signerad ännu.

**Linux:** Ladda ner filen för din distribution från
[Releases](https://github.com/huseyinymk/rgb-manager-for-msi-laptops/releases/latest), öppna en terminal i den mappen
och skriv dess kommando:

```bash
# Debian, Ubuntu, Linux Mint
sudo apt install ./rgb-manager-for-msi-laptops_debian_amd64.deb

# Arch, CachyOS, EndeavourOS
sudo pacman -U rgb-manager-for-msi-laptops_arch_x86_64.pkg.tar.gz

# Fedora, Bazzite and others
tar xf rgb-manager-for-msi-laptops_linux_x64.tar.gz && ./rgb-manager-for-msi-laptops/install.sh
```

När konfigurationen är klar finns dina ljusenheter på startsidan.

### 2. Designa din belysning

- **Till vänster:** Lägg till lager och hantera dem.
- **I mitten:** Ställ in effektens färger, hastighet och övriga inställningar.
- **Till höger:** Ställ in din enhet.
- **Längst ner:** Ditt tangentbord, live. Markera tangenter eller zoner med musen och ge bara dem en effekt.

### 3. Gör det till ditt eget

- Skapa en egen animation, bildruta för bildruta.
- Gör om en bild eller GIF till en effekt.
- Kopiera designen från en enhet till en annan.
- Lägg till utlösare: ljusen ändras av sig själva när batteriet är lågt, ett spel öppnas eller laddaren ansluts.
- Skapa flera profiler och växla mellan dem med ett kortkommando.

### Från en terminal

`rmfml` = `rgb-manager-for-msi-laptops`

```text
rmfml keyboard effect fire
rmfml keyboard add starlight keys=wasd
rmfml brightness 40
```

[Alla kommandon](../../docs/guides/commands.md)

---

## Datorer som stöds

Se [listan över styrenheter som stöds](../../docs/guides/controllers.md) för din dator. Om något saknas eller är fel
kan du [rapportera det här](https://github.com/huseyinymk/rgb-manager-for-msi-laptops/issues/new/choose).

## Bidra

Vill du lägga till en dator, skriva en drivrutin, förbättra en översättning eller bygga appen själv? Läs
[guiderna](../../docs/guides/README.md).

## Licens

Copyright (C) 2026, 2027 Hüseyin Yamakoğlu · [huseyin@yamakoglu.com](mailto:huseyin@yamakoglu.com)

Fri programvara under licensen [GPL-3.0-only](../../LICENSE), helt utan garanti. Bibliotekens licenser:
[THIRD-PARTY-NOTICES.md](../../THIRD-PARTY-NOTICES.md)

## Juridisk information

### 1. Ingen koppling

Det här är ett oberoende projekt. Det är inte skapat, godkänt eller stött av MSI, SteelSeries eller GitHub. Namnen och
logotyperna tillhör sina ägare. [Varumärken](../../TRADEMARKS.md)

### 2. Inga filer från tillverkarna

Det här repositoryt och dess utgåvor innehåller ingen kod, inga program och ingen fast programvara från MSI eller
SteelSeries. Drakemblemet som appen visar för ljuset på locket tillhör MSI och omfattas inte av licensen.

### 3. Din hårdvara

Appen ändrar bara ljusen på din dator. Den ändrar inte BIOS, fläktarna, batteriet eller styrenheternas fasta
programvara.

### 4. Ditt ansvar

Du använder appen på egen risk. Vissa effekter blinkar snabbt och kan utlösa anfall hos personer med fotosensitiv
epilepsi. [Ansvarsfriskrivning](../../DISCLAIMER.md)

### 5. Integritet

Utförlig information finns i [privacy.md](../../docs/guides/privacy.md).
