<p align="center">
  <img src="../../assets/banner.svg" width="100%" alt="RGB Manager for MSI Laptops">
</p>

<p align="center">
    <a href="https://github.com/huseyinymk/rgb-manager-for-msi-laptops/releases/latest"><img alt="Latest release" src="https://img.shields.io/github/v/release/huseyinymk/rgb-manager-for-msi-laptops?style=for-the-badge&logo=github&label=release&color=1a1a2e&labelColor=0d0d0d"></a>
    <a href="https://github.com/huseyinymk/rgb-manager-for-msi-laptops/releases/latest"><img alt="Windows and Linux" src="https://img.shields.io/badge/Windows%20%C2%B7%20Linux-1a1a2e?style=for-the-badge&labelColor=0d0d0d"></a>
    <a href="../../LICENSE"><img alt="License GPL-3.0" src="https://img.shields.io/badge/license-GPL--3.0-1a1a2e?style=for-the-badge&labelColor=0d0d0d"></a>
</p>

<p align="center">MSI 노트북 전용 조명 관리 프로그램입니다. 레이어 조명, 180가지 이상의 효과, 사용자 지정 트리거와 수십 가지 기능으로 노트북의 조명을 원하는 대로 제어할 수
있습니다.</p>

<p align="center"><b>🌐 언어 🌐</b></p>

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
  <b>한국어</b> ·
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

<p align="center"><b>▶️ 동영상 (클릭하여 재생) ▶️</b></p>

<p align="center">
    <a href="https://youtu.be/rcNl4HEWB9w"><img src="../../assets/videos/introduction.ko.webp" width="49%" alt="RGB Manager for MSI Laptops – 소개"></a>
    <a href="https://youtu.be/zhLmu03dypY"><img src="../../assets/videos/setup.ko.webp" width="49%" alt="RGB Manager for MSI Laptops – 설치"></a>
</p>

---

## 사용 방법

Windows와 Linux에서 창으로도, 터미널로도 사용할 수 있습니다.

### 1. 설치하기

**Windows:** [Releases](https://github.com/huseyinymk/rgb-manager-for-msi-laptops/releases/latest)에서
`rgb-manager-for-msi-laptops_windows.exe`를 내려받아 실행하세요. Windows 경고가 나타나면 **추가 정보**를 누른 다음 **실행**을 누르세요. 앱에 아직 디지털 서명이
없습니다.

**Linux:** [Releases](https://github.com/huseyinymk/rgb-manager-for-msi-laptops/releases/latest)에서 사용 중인 배포판용 파일을
내려받고, 그 폴더에서 터미널을 열어 해당 명령을 입력하세요.

```bash
# Debian, Ubuntu, Linux Mint
sudo apt install ./rgb-manager-for-msi-laptops_debian_amd64.deb

# Arch, CachyOS, EndeavourOS
sudo pacman -U rgb-manager-for-msi-laptops_arch_x86_64.pkg.tar.gz

# Fedora, Bazzite and others
tar xf rgb-manager-for-msi-laptops_linux_x64.tar.gz && ./rgb-manager-for-msi-laptops/install.sh
```

초기 설정이 끝나면 홈 화면에 조명 장치가 나타납니다.

### 2. 조명 디자인하기

- **왼쪽:** 레이어를 추가하고 관리합니다.
- **가운데:** 효과의 색, 속도와 그 밖의 설정을 정합니다.
- **오른쪽:** 장치를 설정합니다.
- **아래:** 키보드의 실시간 모습입니다. 마우스로 키나 영역을 선택해 그 부분에만 효과를 줄 수 있습니다.

### 3. 나만의 조명 만들기

- 한 프레임씩 나만의 애니메이션을 만드세요.
- 그림이나 GIF를 효과로 바꾸세요.
- 한 장치의 디자인을 다른 장치로 복사하세요.
- 트리거를 추가하세요. 배터리가 부족하거나, 게임이 열리거나, 충전기를 꽂으면 조명이 저절로 바뀝니다.
- 프로필을 여러 개 만들고 단축키로 전환하세요.

### 터미널에서 사용하기

`rmfml` = `rgb-manager-for-msi-laptops`

```text
rmfml keyboard effect fire
rmfml keyboard add starlight keys=wasd
rmfml brightness 40
```

[모든 명령](../../docs/guides/commands.md)

---

## 지원하는 노트북

사용 중인 노트북은 [지원하는 컨트롤러 목록](../../docs/guides/controllers.md)에서 확인하세요. 빠졌거나 잘못된 것이 있으면
[여기에 알려 주세요](https://github.com/huseyinymk/rgb-manager-for-msi-laptops/issues/new/choose).

## 기여하기

노트북 추가, 드라이버 작성, 번역 개선, 앱 직접 빌드에 대해서는 [가이드](../../docs/guides/README.md)를 참고하세요.

## 라이선스

Copyright (C) 2026, 2027 Hüseyin Yamakoğlu · [huseyin@yamakoglu.com](mailto:huseyin@yamakoglu.com)

[GPL-3.0-only](../../LICENSE) 라이선스를 따르는 자유 소프트웨어이며, 어떤 보증도 없습니다. 라이브러리 라이선스:
[THIRD-PARTY-NOTICES.md](../../THIRD-PARTY-NOTICES.md)

## 법적 고지

### 1. 관련 없음

이 프로젝트는 독립 프로젝트입니다. MSI, SteelSeries, GitHub가 만들거나 보증하거나 지원하는 프로그램이 아닙니다. 이름과 로고는 각 소유자의 것입니다.
[상표](../../TRADEMARKS.md)

### 2. 제조사 파일 미포함

이 저장소와 릴리스에는 MSI나 SteelSeries의 코드, 프로그램, 펌웨어가 포함되어 있지 않습니다. 앱이 덮개의 조명을 나타내는 데 쓰는 용 엠블럼은 MSI의 것이며 라이선스가 적용되지 않습니다.

### 3. 하드웨어

앱은 노트북의 조명만 바꿉니다. BIOS, 팬, 배터리, 컨트롤러의 펌웨어는 바꾸지 않습니다.

### 4. 사용자의 책임

앱 사용에 따른 책임은 사용자에게 있습니다. 일부 효과는 빠르게 깜박여 광과민성 뇌전증이 있는 사람에게 발작을 일으킬 수 있습니다. [면책 조항](../../DISCLAIMER.md)

### 5. 개인정보 보호

자세한 내용은 [privacy.md](../../docs/guides/privacy.md)를 참고하세요.
