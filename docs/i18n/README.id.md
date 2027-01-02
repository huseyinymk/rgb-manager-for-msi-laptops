<p align="center">
  <img src="../../assets/banner.svg" width="100%" alt="RGB Manager for MSI Laptops">
</p>

<p align="center">
    <a href="https://github.com/huseyinymk/rgb-manager-for-msi-laptops/releases/latest"><img alt="Latest release" src="https://img.shields.io/github/v/release/huseyinymk/rgb-manager-for-msi-laptops?style=for-the-badge&logo=github&label=release&color=1a1a2e&labelColor=0d0d0d"></a>
    <a href="https://github.com/huseyinymk/rgb-manager-for-msi-laptops/releases/latest"><img alt="Windows and Linux" src="https://img.shields.io/badge/Windows%20%C2%B7%20Linux-1a1a2e?style=for-the-badge&labelColor=0d0d0d"></a>
    <a href="../../LICENSE"><img alt="License GPL-3.0" src="https://img.shields.io/badge/license-GPL--3.0-1a1a2e?style=for-the-badge&labelColor=0d0d0d"></a>
</p>

<p align="center">Pengelola pencahayaan khusus untuk laptop MSI. Dengan pencahayaan berlapis, 180+ efek, pemicu buatan
sendiri, dan puluhan fitur lainnya, Anda dapat mengatur lampu laptop sesuka hati.</p>

<p align="center"><b>🌐 Bahasa 🌐</b></p>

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
  <b>Bahasa&nbsp;Indonesia</b> ·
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

<p align="center"><b>▶️ Video (Klik untuk memutar) ▶️</b></p>

<p align="center">
    <a href="https://youtu.be/rcNl4HEWB9w"><img src="../../assets/videos/introduction.id.webp" width="49%" alt="RGB Manager for MSI Laptops – Pengenalan"></a>
    <a href="https://youtu.be/zhLmu03dypY"><img src="../../assets/videos/setup.id.webp" width="49%" alt="RGB Manager for MSI Laptops – Penyiapan"></a>
</p>

---

## Cara menggunakan

Gunakan di Windows atau di Linux, lewat jendelanya atau dari terminal.

### 1. Pasang

**Windows:** Unduh `rgb-manager-for-msi-laptops_windows.exe` dari
[Releases](https://github.com/huseyinymk/rgb-manager-for-msi-laptops/releases/latest), lalu jalankan. Jika Windows
menampilkan peringatan, klik **Info selengkapnya** (More info), lalu **Tetap jalankan** (Run anyway): aplikasi ini
belum ditandatangani.

**Linux:** Unduh berkas untuk distribusi Anda dari
[Releases](https://github.com/huseyinymk/rgb-manager-for-msi-laptops/releases/latest), buka terminal di folder itu,
lalu ketik perintahnya:

```bash
# Debian, Ubuntu, Linux Mint
sudo apt install ./rgb-manager-for-msi-laptops_debian_amd64.deb

# Arch, CachyOS, EndeavourOS
sudo pacman -U rgb-manager-for-msi-laptops_arch_x86_64.pkg.tar.gz

# Fedora, Bazzite and others
tar xf rgb-manager-for-msi-laptops_linux_x64.tar.gz && ./rgb-manager-for-msi-laptops/install.sh
```

Setelah penyiapan selesai, perangkat pencahayaan Anda ada di halaman beranda.

### 2. Rancang pencahayaan Anda

- **Kiri:** Tambahkan lapisan dan kelola.
- **Tengah:** Atur warna, kecepatan, dan pengaturan lain dari efek.
- **Kanan:** Atur perangkat Anda.
- **Bawah:** Papan ketik Anda secara langsung. Pilih tombol atau zona dengan mouse, lalu beri efek hanya pada bagian
  itu.

### 3. Sesuaikan dengan selera Anda

- Buat animasi Anda sendiri, bingkai demi bingkai.
- Ubah gambar atau GIF menjadi efek.
- Salin desain satu perangkat ke perangkat lain.
- Tambahkan pemicu: lampu berubah sendiri saat baterai lemah, game dibuka, atau pengisi daya dipasang.
- Buat beberapa profil dan beralih di antaranya dengan tombol pintas.

### Dari terminal

`rmfml` = `rgb-manager-for-msi-laptops`

```text
rmfml keyboard effect fire
rmfml keyboard add starlight keys=wasd
rmfml brightness 40
```

[Semua perintah](../../docs/guides/commands.md)

---

## Laptop yang didukung

Lihat [daftar pengontrol yang didukung](../../docs/guides/controllers.md) untuk laptop Anda. Jika ada yang kurang atau
salah, [laporkan di sini](https://github.com/huseyinymk/rgb-manager-for-msi-laptops/issues/new/choose).

## Berkontribusi

Untuk menambahkan laptop, menulis driver, memperbaiki terjemahan, atau membangun aplikasi ini sendiri, lihat
[panduan](../../docs/guides/README.md).

## Lisensi

Copyright (C) 2026, 2027 Hüseyin Yamakoğlu · [huseyin@yamakoglu.com](mailto:huseyin@yamakoglu.com)

Perangkat lunak bebas dengan lisensi [GPL-3.0-only](../../LICENSE), tanpa jaminan apa pun. Lisensi pustaka yang
dipakai: [THIRD-PARTY-NOTICES.md](../../THIRD-PARTY-NOTICES.md)

## Pemberitahuan hukum

### 1. Tidak ada afiliasi

Ini adalah proyek independen. Proyek ini tidak dibuat, disetujui, atau didukung oleh MSI, SteelSeries, atau GitHub.
Nama dan logo adalah milik pemiliknya masing-masing. [Merek dagang](../../TRADEMARKS.md)

### 2. Tidak ada file dari produsen

Repositori ini dan rilisnya tidak berisi kode, program, atau firmware milik MSI atau SteelSeries. Lambang naga yang
ditampilkan aplikasi untuk lampu di penutup laptop adalah milik MSI dan tidak tercakup oleh lisensi.

### 3. Perangkat keras Anda

Aplikasi hanya mengubah lampu laptop Anda. Aplikasi tidak mengubah BIOS, kipas, baterai, atau firmware pengontrol.

### 4. Tanggung jawab Anda

Anda menggunakan aplikasi ini dengan risiko sendiri. Beberapa efek berkedip cepat dan dapat memicu kejang pada
penderita epilepsi fotosensitif. [Penafian](../../DISCLAIMER.md)

### 5. Privasi

Untuk informasi terperinci, lihat [privacy.md](../../docs/guides/privacy.md).
