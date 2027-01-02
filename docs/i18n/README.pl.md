<p align="center">
  <img src="../../assets/banner.svg" width="100%" alt="RGB Manager for MSI Laptops">
</p>

<p align="center">
    <a href="https://github.com/huseyinymk/rgb-manager-for-msi-laptops/releases/latest"><img alt="Latest release" src="https://img.shields.io/github/v/release/huseyinymk/rgb-manager-for-msi-laptops?style=for-the-badge&logo=github&label=release&color=1a1a2e&labelColor=0d0d0d"></a>
    <a href="https://github.com/huseyinymk/rgb-manager-for-msi-laptops/releases/latest"><img alt="Windows and Linux" src="https://img.shields.io/badge/Windows%20%C2%B7%20Linux-1a1a2e?style=for-the-badge&labelColor=0d0d0d"></a>
    <a href="../../LICENSE"><img alt="License GPL-3.0" src="https://img.shields.io/badge/license-GPL--3.0-1a1a2e?style=for-the-badge&labelColor=0d0d0d"></a>
</p>

<p align="center">Program do zarządzania podświetleniem stworzony dla laptopów MSI. Dzięki podświetleniu warstwowemu,
180+ efektom, własnym wyzwalaczom i dziesiątkom innych funkcji sterujesz podświetleniem swojego laptopa dokładnie tak,
jak chcesz.</p>

<p align="center"><b>🌐 Języki 🌐</b></p>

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
  <b>Polski</b> ·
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

<p align="center"><b>▶️ Filmy (Kliknij, aby odtworzyć) ▶️</b></p>

<p align="center">
    <a href="https://youtu.be/rcNl4HEWB9w"><img src="../../assets/videos/introduction.pl.webp" width="49%" alt="RGB Manager for MSI Laptops – Prezentacja"></a>
    <a href="https://youtu.be/zhLmu03dypY"><img src="../../assets/videos/setup.pl.webp" width="49%" alt="RGB Manager for MSI Laptops – Instalacja"></a>
</p>

---

## Jak używać

Działa w systemach Windows i Linux, w oknie albo z terminala.

### 1. Zainstaluj

**Windows:** Pobierz `rgb-manager-for-msi-laptops_windows.exe` ze strony
[Releases](https://github.com/huseyinymk/rgb-manager-for-msi-laptops/releases/latest) i uruchom go. Jeśli Windows
pokaże ostrzeżenie, kliknij **Więcej informacji**, a potem **Uruchom mimo to**: aplikacja nie jest jeszcze podpisana.

**Linux:** Pobierz plik dla swojej dystrybucji ze strony
[Releases](https://github.com/huseyinymk/rgb-manager-for-msi-laptops/releases/latest), otwórz terminal w tym folderze
i wpisz jego polecenie:

```bash
# Debian, Ubuntu, Linux Mint
sudo apt install ./rgb-manager-for-msi-laptops_debian_amd64.deb

# Arch, CachyOS, EndeavourOS
sudo pacman -U rgb-manager-for-msi-laptops_arch_x86_64.pkg.tar.gz

# Fedora, Bazzite and others
tar xf rgb-manager-for-msi-laptops_linux_x64.tar.gz && ./rgb-manager-for-msi-laptops/install.sh
```

Po zakończeniu konfiguracji twoje urządzenia świetlne są na stronie głównej.

### 2. Zaprojektuj podświetlenie

- **Po lewej:** Dodawaj warstwy i zarządzaj nimi.
- **Pośrodku:** Ustaw kolory, szybkość i pozostałe ustawienia efektu.
- **Po prawej:** Skonfiguruj swoje urządzenie.
- **Na dole:** Twoja klawiatura na żywo. Zaznacz myszą klawisze lub strefy i nadaj efekt tylko im.

### 3. Dopasuj do siebie

- Stwórz własną animację, klatka po klatce.
- Zamień obraz lub GIF w efekt.
- Skopiuj projekt z jednego urządzenia na drugie.
- Dodaj wyzwalacze: światła zmieniają się same, gdy bateria jest słaba, uruchamia się gra albo zostaje podłączona
  ładowarka.
- Utwórz kilka profili i przełączaj się między nimi skrótem klawiszowym.

### Z terminala

`rmfml` = `rgb-manager-for-msi-laptops`

```text
rmfml keyboard effect fire
rmfml keyboard add starlight keys=wasd
rmfml brightness 40
```

[Wszystkie polecenia](../../docs/guides/commands.md)

---

## Obsługiwane laptopy

Sprawdź swojego laptopa na [liście obsługiwanych kontrolerów](../../docs/guides/controllers.md). Jeśli czegoś brakuje
albo coś się nie zgadza, [zgłoś to tutaj](https://github.com/huseyinymk/rgb-manager-for-msi-laptops/issues/new/choose).

## Współtworzenie

Aby dodać laptopa, napisać sterownik, poprawić tłumaczenie albo samodzielnie zbudować aplikację, zajrzyj do
[przewodników](../../docs/guides/README.md).

## Licencja

Copyright (C) 2026, 2027 Hüseyin Yamakoğlu · [huseyin@yamakoglu.com](mailto:huseyin@yamakoglu.com)

Wolne oprogramowanie na licencji [GPL-3.0-only](../../LICENSE), bez żadnej gwarancji. Licencje bibliotek:
[THIRD-PARTY-NOTICES.md](../../THIRD-PARTY-NOTICES.md)

## Informacje prawne

### 1. Brak powiązań

To niezależny projekt. Nie został stworzony, zatwierdzony ani wsparty przez MSI, SteelSeries ani GitHub. Nazwy i logo
należą do ich właścicieli. [Znaki towarowe](../../TRADEMARKS.md)

### 2. Brak plików producentów

To repozytorium i jego wydania nie zawierają kodu, programów ani oprogramowania układowego MSI lub SteelSeries.
Emblemat smoka, który aplikacja pokazuje dla światła na pokrywie, należy do MSI i nie jest objęty licencją.

### 3. Twój sprzęt

Aplikacja zmienia tylko światła laptopa. Nie zmienia BIOS-u, wentylatorów, baterii ani oprogramowania układowego
kontrolerów.

### 4. Twoja odpowiedzialność

Korzystasz z aplikacji na własne ryzyko. Niektóre efekty szybko migają i mogą wywołać napady u osób z padaczką
światłoczułą. [Zastrzeżenia](../../DISCLAIMER.md)

### 5. Prywatność

Szczegółowe informacje znajdziesz w pliku [privacy.md](../../docs/guides/privacy.md).
