<p align="center">
  <img src="../../assets/banner.svg" width="100%" alt="RGB Manager for MSI Laptops">
</p>

<p align="center">
    <a href="https://github.com/huseyinymk/rgb-manager-for-msi-laptops/releases/latest"><img alt="Latest release" src="https://img.shields.io/github/v/release/huseyinymk/rgb-manager-for-msi-laptops?style=for-the-badge&logo=github&label=release&color=1a1a2e&labelColor=0d0d0d"></a>
    <a href="https://github.com/huseyinymk/rgb-manager-for-msi-laptops/releases/latest"><img alt="Windows and Linux" src="https://img.shields.io/badge/Windows%20%C2%B7%20Linux-1a1a2e?style=for-the-badge&labelColor=0d0d0d"></a>
    <a href="../../LICENSE"><img alt="License GPL-3.0" src="https://img.shields.io/badge/license-GPL--3.0-1a1a2e?style=for-the-badge&labelColor=0d0d0d"></a>
</p>

<p align="center">โปรแกรมจัดการแสงไฟที่สร้างมาเพื่อแล็ปท็อป MSI โดยเฉพาะ ด้วยแสงไฟแบบหลายเลเยอร์ เอฟเฟกต์ 180+ แบบ ทริกเกอร์ที่กำหนดเอง และฟีเจอร์อื่นอีกหลายสิบอย่าง คุณควบคุมไฟของแล็ปท็อปได้ตามใจชอบ</p>

<p align="center"><b>🌐 ภาษา 🌐</b></p>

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
  <b>ไทย</b> ·
  <a href="README.ur.md">اردو</a> ·
  <a href="README.vi.md">Tiếng&nbsp;Việt</a> ·
  <a href="README.zh-CN.md">简体中文</a> ·
  <a href="README.zh-TW.md">繁體中文</a>
</p>

<p align="center"><b>▶️ วิดีโอ (คลิกเพื่อเล่น) ▶️</b></p>

<p align="center">
    <a href="https://youtu.be/rcNl4HEWB9w"><img src="../../assets/videos/introduction.th.webp" width="49%" alt="RGB Manager for MSI Laptops – แนะนำแอป"></a>
    <a href="https://youtu.be/zhLmu03dypY"><img src="../../assets/videos/setup.th.webp" width="49%" alt="RGB Manager for MSI Laptops – วิธีติดตั้ง"></a>
</p>

---

## วิธีใช้งาน

ใช้ได้ทั้งบน Windows และ Linux ทั้งแบบหน้าต่างและจากเทอร์มินัล

### 1. ติดตั้ง

**Windows:** ดาวน์โหลด `rgb-manager-for-msi-laptops_windows.exe` จาก [Releases](https://github.com/huseyinymk/rgb-manager-for-msi-laptops/releases/latest) แล้วเปิดไฟล์ หาก Windows แสดงคำเตือน ให้คลิก **ข้อมูลเพิ่มเติม** (More info) แล้วคลิก **เรียกใช้ต่อไป** (Run anyway) เพราะแอปยังไม่มีลายเซ็นดิจิทัล

**Linux:** ดาวน์โหลดไฟล์สำหรับดิสทริบิวชันของคุณจาก [Releases](https://github.com/huseyinymk/rgb-manager-for-msi-laptops/releases/latest) เปิดเทอร์มินัลในโฟลเดอร์นั้น แล้วพิมพ์คำสั่งของไฟล์นั้น:

```bash
# Debian, Ubuntu, Linux Mint
sudo apt install ./rgb-manager-for-msi-laptops_debian_amd64.deb

# Arch, CachyOS, EndeavourOS
sudo pacman -U rgb-manager-for-msi-laptops_arch_x86_64.pkg.tar.gz

# Fedora, Bazzite and others
tar xf rgb-manager-for-msi-laptops_linux_x64.tar.gz && ./rgb-manager-for-msi-laptops/install.sh
```

เมื่อตั้งค่าครั้งแรกเสร็จ อุปกรณ์แสงไฟของคุณจะอยู่ในหน้าแรก

### 2. ออกแบบแสงไฟของคุณ

- **ซ้าย:** เพิ่มเลเยอร์และจัดการเลเยอร์
- **กลาง:** ตั้งค่าสี ความเร็ว และการตั้งค่าอื่นของเอฟเฟกต์
- **ขวา:** ตั้งค่าอุปกรณ์ของคุณ
- **ล่าง:** คีย์บอร์ดของคุณแบบสด เลือกปุ่มหรือโซนด้วยเมาส์ แล้วใส่เอฟเฟกต์ให้เฉพาะส่วนนั้นได้

### 3. ปรับแต่งให้เป็นของคุณ

- สร้างแอนิเมชันของคุณเองทีละเฟรม
- เปลี่ยนรูปภาพหรือ GIF ให้เป็นเอฟเฟกต์
- คัดลอกดีไซน์จากอุปกรณ์หนึ่งไปยังอีกอุปกรณ์หนึ่ง
- เพิ่มทริกเกอร์: ไฟจะเปลี่ยนเองเมื่อแบตเตอรี่เหลือน้อย เมื่อเปิดเกม หรือเมื่อเสียบที่ชาร์จ
- สร้างหลายโปรไฟล์แล้วสลับไปมาด้วยปุ่มลัด

### ใช้งานจากเทอร์มินัล

`rmfml` = `rgb-manager-for-msi-laptops`

```text
rmfml keyboard effect fire
rmfml keyboard add starlight keys=wasd
rmfml brightness 40
```

[คำสั่งทั้งหมด](../../docs/guides/commands.md)

---

## แล็ปท็อปที่รองรับ

ดู[รายการตัวควบคุมที่รองรับ](../../docs/guides/controllers.md)สำหรับแล็ปท็อปของคุณ หากมีสิ่งใดขาดหายหรือไม่ถูกต้อง [แจ้งได้ที่นี่](https://github.com/huseyinymk/rgb-manager-for-msi-laptops/issues/new/choose)

## มีส่วนร่วม

หากต้องการเพิ่มแล็ปท็อป เขียนไดรเวอร์ ปรับปรุงคำแปล หรือสร้างแอปจากซอร์สด้วยตัวเอง ดู[คู่มือ](../../docs/guides/README.md)

## สัญญาอนุญาต

Copyright (C) 2026, 2027 Hüseyin Yamakoğlu · [huseyin@yamakoglu.com](mailto:huseyin@yamakoglu.com)

ซอฟต์แวร์เสรีภายใต้สัญญาอนุญาต [GPL-3.0-only](../../LICENSE) โดยไม่มีการรับประกันใด ๆ สัญญาอนุญาตของไลบรารี: [THIRD-PARTY-NOTICES.md](../../THIRD-PARTY-NOTICES.md)

## ประกาศทางกฎหมาย

### 1. ไม่มีส่วนเกี่ยวข้อง

นี่เป็นโปรเจกต์อิสระ ไม่ได้จัดทำ รับรอง หรือสนับสนุนโดย MSI, SteelSeries หรือ GitHub ชื่อและโลโก้เป็นของเจ้าของแต่ละราย [เครื่องหมายการค้า](../../TRADEMARKS.md)

### 2. ไม่มีไฟล์ของผู้ผลิต

ที่เก็บนี้และรุ่นที่เผยแพร่ไม่มีโค้ด โปรแกรม หรือเฟิร์มแวร์ของ MSI หรือ SteelSeries ตรามังกรที่แอปแสดงแทนไฟบนฝาเครื่องเป็นของ MSI และไม่อยู่ภายใต้สัญญาอนุญาตนี้

### 3. ฮาร์ดแวร์ของคุณ

แอปเปลี่ยนเฉพาะไฟของแล็ปท็อปเท่านั้น ไม่เปลี่ยน BIOS พัดลม แบตเตอรี่ หรือเฟิร์มแวร์ของตัวควบคุม

### 4. ความรับผิดชอบของคุณ

คุณใช้แอปโดยรับความเสี่ยงเอง เอฟเฟกต์บางแบบกะพริบเร็วและอาจกระตุ้นให้ผู้ที่เป็นโรคลมชักชนิดไวต่อแสงเกิดอาการชักได้
[ข้อสงวนสิทธิ์](../../DISCLAIMER.md)

### 5. ความเป็นส่วนตัว

ดูข้อมูลโดยละเอียดได้ที่ [privacy.md](../../docs/guides/privacy.md)
