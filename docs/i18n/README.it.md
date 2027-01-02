<p align="center">
  <img src="../../assets/banner.svg" width="100%" alt="RGB Manager for MSI Laptops">
</p>

<p align="center">
    <a href="https://github.com/huseyinymk/rgb-manager-for-msi-laptops/releases/latest"><img alt="Latest release" src="https://img.shields.io/github/v/release/huseyinymk/rgb-manager-for-msi-laptops?style=for-the-badge&logo=github&label=release&color=1a1a2e&labelColor=0d0d0d"></a>
    <a href="https://github.com/huseyinymk/rgb-manager-for-msi-laptops/releases/latest"><img alt="Windows and Linux" src="https://img.shields.io/badge/Windows%20%C2%B7%20Linux-1a1a2e?style=for-the-badge&labelColor=0d0d0d"></a>
    <a href="../../LICENSE"><img alt="License GPL-3.0" src="https://img.shields.io/badge/license-GPL--3.0-1a1a2e?style=for-the-badge&labelColor=0d0d0d"></a>
</p>

<p align="center">Un gestore dell'illuminazione fatto per i portatili MSI. Con l'illuminazione a livelli, 180+
effetti, attivatori personalizzati e decine di altre funzioni, controlli le luci del tuo portatile proprio come vuoi
tu.</p>

<p align="center"><b>🌐 Lingue 🌐</b></p>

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
  <b>Italiano</b> ·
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

<p align="center"><b>▶️ Video (Clicca per riprodurre) ▶️</b></p>

<p align="center">
    <a href="https://youtu.be/rcNl4HEWB9w"><img src="../../assets/videos/introduction.it.webp" width="49%" alt="RGB Manager for MSI Laptops – Presentazione"></a>
    <a href="https://youtu.be/zhLmu03dypY"><img src="../../assets/videos/setup.it.webp" width="49%" alt="RGB Manager for MSI Laptops – Installazione"></a>
</p>

---

## Come si usa

Usalo su Windows o su Linux, con la sua finestra o da un terminale.

### 1. Installa

**Windows:** Scarica `rgb-manager-for-msi-laptops_windows.exe` da
[Releases](https://github.com/huseyinymk/rgb-manager-for-msi-laptops/releases/latest) e avvialo. Se Windows mostra un
avviso, fai clic su **Ulteriori informazioni** e poi su **Esegui comunque**: l'app non è ancora firmata.

**Linux:** Scarica il file per la tua distribuzione da
[Releases](https://github.com/huseyinymk/rgb-manager-for-msi-laptops/releases/latest), apri un terminale in quella
cartella e scrivi il suo comando:

```bash
# Debian, Ubuntu, Linux Mint
sudo apt install ./rgb-manager-for-msi-laptops_debian_amd64.deb

# Arch, CachyOS, EndeavourOS
sudo pacman -U rgb-manager-for-msi-laptops_arch_x86_64.pkg.tar.gz

# Fedora, Bazzite and others
tar xf rgb-manager-for-msi-laptops_linux_x64.tar.gz && ./rgb-manager-for-msi-laptops/install.sh
```

Al termine della configurazione, i tuoi dispositivi di illuminazione sono nella pagina iniziale.

### 2. Progetta la tua illuminazione

- **A sinistra:** Aggiungi livelli e gestiscili.
- **Al centro:** Imposta i colori, la velocità e le altre impostazioni dell'effetto.
- **A destra:** Configura il tuo dispositivo.
- **In basso:** La tua tastiera, dal vivo. Seleziona tasti o zone con il mouse e assegna un effetto solo a loro.

### 3. Rendilo tuo

- Crea la tua animazione, fotogramma per fotogramma.
- Trasforma un'immagine o una GIF in un effetto.
- Copia il design di un dispositivo su un altro.
- Aggiungi attivatori: le luci cambiano da sole quando la batteria è scarica, si apre un gioco o si collega il
  caricatore.
- Crea più profili e passa dall'uno all'altro con una scorciatoia da tastiera.

### Da un terminale

`rmfml` = `rgb-manager-for-msi-laptops`

```text
rmfml keyboard effect fire
rmfml keyboard add starlight keys=wasd
rmfml brightness 40
```

[Tutti i comandi](../../docs/guides/commands.md)

---

## Portatili supportati

Per il tuo portatile, consulta [l'elenco dei controller supportati](../../docs/guides/controllers.md). Se manca
qualcosa o c'è un errore, [segnalalo qui](https://github.com/huseyinymk/rgb-manager-for-msi-laptops/issues/new/choose).

## Contribuisci

Per aggiungere un portatile, scrivere un driver, migliorare una traduzione o compilare l'app da te, consulta
[le guide](../../docs/guides/README.md).

## Licenza

Copyright (C) 2026, 2027 Hüseyin Yamakoğlu · [huseyin@yamakoglu.com](mailto:huseyin@yamakoglu.com)

Software libero con licenza [GPL-3.0-only](../../LICENSE), senza alcuna garanzia. Licenze delle librerie:
[THIRD-PARTY-NOTICES.md](../../THIRD-PARTY-NOTICES.md)

## Note legali

### 1. Nessuna affiliazione

Questo è un progetto indipendente. Non è realizzato, approvato o supportato da MSI, SteelSeries o GitHub. I nomi e i
loghi appartengono ai rispettivi proprietari. [Marchi](../../TRADEMARKS.md)

### 2. Nessun file dei produttori

Questo repository e le sue versioni non contengono codice, programmi o firmware di MSI o SteelSeries. L'emblema del
drago che l'app mostra per la luce sul coperchio appartiene a MSI e non è coperto dalla licenza.

### 3. Il tuo hardware

L'app cambia solo le luci del tuo portatile. Non modifica il BIOS, le ventole, la batteria o il firmware dei
controller.

### 4. La tua responsabilità

Usi l'app a tuo rischio. Alcuni effetti lampeggiano rapidamente e possono provocare crisi in persone con epilessia
fotosensibile. [Esclusione di responsabilità](../../DISCLAIMER.md)

### 5. Privacy

Per informazioni dettagliate, consulta [privacy.md](../../docs/guides/privacy.md).
