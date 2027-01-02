<p align="center">
  <img src="../../assets/banner.svg" width="100%" alt="RGB Manager for MSI Laptops">
</p>

<p align="center">
    <a href="https://github.com/huseyinymk/rgb-manager-for-msi-laptops/releases/latest"><img alt="Latest release" src="https://img.shields.io/github/v/release/huseyinymk/rgb-manager-for-msi-laptops?style=for-the-badge&logo=github&label=release&color=1a1a2e&labelColor=0d0d0d"></a>
    <a href="https://github.com/huseyinymk/rgb-manager-for-msi-laptops/releases/latest"><img alt="Windows and Linux" src="https://img.shields.io/badge/Windows%20%C2%B7%20Linux-1a1a2e?style=for-the-badge&labelColor=0d0d0d"></a>
    <a href="../../LICENSE"><img alt="License GPL-3.0" src="https://img.shields.io/badge/license-GPL--3.0-1a1a2e?style=for-the-badge&labelColor=0d0d0d"></a>
</p>

<p align="center">專為 MSI 筆記型電腦打造的燈光管理工具。憑藉分層燈光、180+ 種效果、自訂觸發器和數十項其他功能，您可以隨心所欲地控制筆記型電腦的燈光。</p>

<p align="center"><b>🌐 語言 🌐</b></p>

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
  <a href="README.sv.md">Svenska</a> ·
  <a href="README.ta.md">தமிழ்</a> ·
  <a href="README.te.md">తెలుగు</a> ·
  <a href="README.th.md">ไทย</a> ·
  <a href="README.ur.md">اردو</a> ·
  <a href="README.vi.md">Tiếng&nbsp;Việt</a> ·
  <a href="README.zh-CN.md">简体中文</a> ·
  <b>繁體中文</b>
</p>

<p align="center"><b>▶️ 影片（點擊播放） ▶️</b></p>

<p align="center">
    <a href="https://youtu.be/rcNl4HEWB9w"><img src="../../assets/videos/introduction.zh-TW.webp" width="49%" alt="RGB Manager for MSI Laptops – 介紹"></a>
    <a href="https://youtu.be/zhLmu03dypY"><img src="../../assets/videos/setup.zh-TW.webp" width="49%" alt="RGB Manager for MSI Laptops – 安裝"></a>
</p>

---

## 使用方式

可在 Windows 或 Linux 上使用，既有視窗介面，也可在終端機中操作。

### 1. 安裝

**Windows:** 從 [Releases](https://github.com/huseyinymk/rgb-manager-for-msi-laptops/releases/latest) 下載 `rgb-manager-for-msi-laptops_windows.exe` 並執行。如果 Windows 顯示警告，請按一下**其他資訊**，再按一下**仍要執行**：本應用程式尚未進行數位簽章。

**Linux:** 從 [Releases](https://github.com/huseyinymk/rgb-manager-for-msi-laptops/releases/latest) 下載適合您的發行版的檔案，在該資料夾中開啟終端機並輸入對應的指令：

```bash
# Debian, Ubuntu, Linux Mint
sudo apt install ./rgb-manager-for-msi-laptops_debian_amd64.deb

# Arch, CachyOS, EndeavourOS
sudo pacman -U rgb-manager-for-msi-laptops_arch_x86_64.pkg.tar.gz

# Fedora, Bazzite and others
tar xf rgb-manager-for-msi-laptops_linux_x64.tar.gz && ./rgb-manager-for-msi-laptops/install.sh
```

初始設定完成後，您的燈光裝置會顯示在首頁上。

### 2. 設計您的燈光

- **左側：** 新增並管理圖層。
- **中間：** 設定效果的色彩、速度和其他選項。
- **右側：** 設定您的裝置。
- **底部：** 鍵盤的即時畫面。用滑鼠選取按鍵或區域，即可只對它們套用效果。

### 3. 打造您的專屬風格

- 逐格製作您自己的動畫。
- 把圖片或 GIF 變成效果。
- 將一個裝置的設計複製到另一個裝置。
- 新增觸發器：電池電量低、遊戲啟動或接上充電器時，燈光會自動變化。
- 建立多個設定檔，並用快速鍵切換。

### 在終端機中使用

`rmfml` = `rgb-manager-for-msi-laptops`

```text
rmfml keyboard effect fire
rmfml keyboard add starlight keys=wasd
rmfml brightness 40
```

[所有命令](../../docs/guides/commands.md)

---

## 支援的筆記型電腦

請在[支援的控制器清單](../../docs/guides/controllers.md)中查看您的筆記型電腦。如有遺漏或錯誤，請[在此回報](https://github.com/huseyinymk/rgb-manager-for-msi-laptops/issues/new/choose)。

## 參與貢獻

如需新增筆記型電腦、撰寫驅動程式、改進翻譯或自行建置本應用程式，請參閱[指南](../../docs/guides/README.md)。

## 授權

Copyright (C) 2026, 2027 Hüseyin Yamakoğlu · [huseyin@yamakoglu.com](mailto:huseyin@yamakoglu.com)

採用 [GPL-3.0-only](../../LICENSE) 授權的自由軟體，不提供任何擔保。所用程式庫的授權：[THIRD-PARTY-NOTICES.md](../../THIRD-PARTY-NOTICES.md)

## 法律聲明

### 1. 無關聯

這是一個獨立專案，並非由 MSI、SteelSeries 或 GitHub 製作、認可或提供支援。名稱和標誌歸各自的擁有者所有。[商標](../../TRADEMARKS.md)

### 2. 不含原廠的檔案

本儲存庫及其發行版本不包含 MSI 或 SteelSeries 的程式碼、程式或韌體。應用程式為上蓋燈光顯示的龍形標誌歸 MSI 所有，不在授權的範圍之內。

### 3. 您的硬體

本應用程式只改變筆記型電腦的燈光，不會變更 BIOS、風扇、電池或控制器的韌體。

### 4. 您的責任

使用本應用程式的風險由您自行承擔。部分效果會快速閃爍，可能誘發光敏性癲癇患者發作。[免責聲明](../../DISCLAIMER.md)

### 5. 隱私權

詳細資訊請參閱 [privacy.md](../../docs/guides/privacy.md)。
