<p align="center">
  <img src="../../assets/banner.svg" width="100%" alt="RGB Manager for MSI Laptops">
</p>

<p align="center">
    <a href="https://github.com/huseyinymk/rgb-manager-for-msi-laptops/releases/latest"><img alt="Latest release" src="https://img.shields.io/github/v/release/huseyinymk/rgb-manager-for-msi-laptops?style=for-the-badge&logo=github&label=release&color=1a1a2e&labelColor=0d0d0d"></a>
    <a href="https://github.com/huseyinymk/rgb-manager-for-msi-laptops/releases/latest"><img alt="Windows and Linux" src="https://img.shields.io/badge/Windows%20%C2%B7%20Linux-1a1a2e?style=for-the-badge&labelColor=0d0d0d"></a>
    <a href="../../LICENSE"><img alt="License GPL-3.0" src="https://img.shields.io/badge/license-GPL--3.0-1a1a2e?style=for-the-badge&labelColor=0d0d0d"></a>
</p>

<p align="center">MSI ノートパソコン専用のライト管理アプリです。レイヤーを重ねたライティング、180 種類以上のエフェクト、自由に作れるトリガーなど、数多くの機能でノートパソコンのライトを思いどおりに操作できます。</p>

<p align="center"><b>🌐 言語 🌐</b></p>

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
  <b>日本語</b> ·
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

<p align="center"><b>▶️ 動画（クリックで再生） ▶️</b></p>

<p align="center">
    <a href="https://youtu.be/rcNl4HEWB9w"><img src="../../assets/videos/introduction.ja.webp" width="49%" alt="RGB Manager for MSI Laptops – 紹介"></a>
    <a href="https://youtu.be/zhLmu03dypY"><img src="../../assets/videos/setup.ja.webp" width="49%" alt="RGB Manager for MSI Laptops – セットアップ"></a>
</p>

---

## 使い方

Windows と Linux で、ウィンドウからもターミナルからも使えます。

### 1. インストールする

**Windows:** [Releases](https://github.com/huseyinymk/rgb-manager-for-msi-laptops/releases/latest) から `rgb-manager-for-msi-laptops_windows.exe` をダウンロードして実行します。Windows の警告が表示されたら、**詳細情報**をクリックし、続けて**実行**をクリックしてください。アプリにはまだデジタル署名がありません。

**Linux:** [Releases](https://github.com/huseyinymk/rgb-manager-for-msi-laptops/releases/latest) からお使いのディストリビューション用のファイルをダウンロードし、そのフォルダーでターミナルを開いて対応するコマンドを入力します。

```bash
# Debian, Ubuntu, Linux Mint
sudo apt install ./rgb-manager-for-msi-laptops_debian_amd64.deb

# Arch, CachyOS, EndeavourOS
sudo pacman -U rgb-manager-for-msi-laptops_arch_x86_64.pkg.tar.gz

# Fedora, Bazzite and others
tar xf rgb-manager-for-msi-laptops_linux_x64.tar.gz && ./rgb-manager-for-msi-laptops/install.sh
```

セットアップが終わると、ライトデバイスがホーム画面に表示されます。

### 2. ライティングをデザインする

- **左：** レイヤーを追加して管理します。
- **中央：** エフェクトの色、速度、そのほかの設定を決めます。
- **右：** デバイスを設定します。
- **下：** キーボードのライブ表示です。マウスでキーやゾーンを選ぶと、そこだけにエフェクトを付けられます。

### 3. 自分好みに仕上げる

- 1 フレームずつ、自分だけのアニメーションを作れます。
- 画像や GIF をエフェクトに変えられます。
- デバイスのデザインを別のデバイスにコピーできます。
- トリガーを追加すると、バッテリーが少なくなったとき、ゲームを起動したとき、充電器をつないだときに、ライトが自動で変わります。
- 複数のプロファイルを作り、ショートカットキーで切り替えられます。

### ターミナルから使う

`rmfml` = `rgb-manager-for-msi-laptops`

```text
rmfml keyboard effect fire
rmfml keyboard add starlight keys=wasd
rmfml brightness 40
```

[すべてのコマンド](../../docs/guides/commands.md)

---

## 対応ノートパソコン

お使いのノートパソコンについては、[対応コントローラーの一覧](../../docs/guides/controllers.md)をご覧ください。足りないものや間違いがあれば、[こちらからお知らせください](https://github.com/huseyinymk/rgb-manager-for-msi-laptops/issues/new/choose)。

## 開発に参加する

ノートパソコンの追加、ドライバーの作成、翻訳の改善、アプリのビルドについては、[ガイド](../../docs/guides/README.md)をご覧ください。

## ライセンス

Copyright (C) 2026, 2027 Hüseyin Yamakoğlu · [huseyin@yamakoglu.com](mailto:huseyin@yamakoglu.com)

[GPL-3.0-only](../../LICENSE) ライセンスの自由ソフトウェアです。いかなる保証もありません。ライブラリのライセンス：[THIRD-PARTY-NOTICES.md](../../THIRD-PARTY-NOTICES.md)

## 法的事項

### 1. 各社とは無関係です

これは独立したプロジェクトです。MSI、SteelSeries、GitHub が制作、推奨、サポートするものではありません。名称とロゴは、それぞれの所有者に帰属します。[商標](../../TRADEMARKS.md)

### 2. メーカーのファイルは含まれません

このリポジトリとそのリリースには、MSI や SteelSeries のコード、プログラム、ファームウェアは含まれていません。天板のライトを示すためにアプリが表示するドラゴンのエンブレムは MSI のもので、ライセンスの対象外です。

### 3. ハードウェアについて

アプリが変更するのはノートパソコンのライトだけです。BIOS、ファン、バッテリー、コントローラーのファームウェアは変更しません。

### 4. 利用者の責任

アプリはご自身の責任でご利用ください。一部のエフェクトは速く点滅し、光過敏性てんかんのある方の発作を引き起こすおそれがあります。[免責事項](../../DISCLAIMER.md)

### 5. プライバシー

詳しくは [privacy.md](../../docs/guides/privacy.md) をご覧ください。
