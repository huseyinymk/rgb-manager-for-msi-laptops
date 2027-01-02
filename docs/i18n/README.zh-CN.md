<p align="center">
  <img src="../../assets/banner.svg" width="100%" alt="RGB Manager for MSI Laptops">
</p>

<p align="center">
    <a href="https://github.com/huseyinymk/rgb-manager-for-msi-laptops/releases/latest"><img alt="Latest release" src="https://img.shields.io/github/v/release/huseyinymk/rgb-manager-for-msi-laptops?style=for-the-badge&logo=github&label=release&color=1a1a2e&labelColor=0d0d0d"></a>
    <a href="https://github.com/huseyinymk/rgb-manager-for-msi-laptops/releases/latest"><img alt="Windows and Linux" src="https://img.shields.io/badge/Windows%20%C2%B7%20Linux-1a1a2e?style=for-the-badge&labelColor=0d0d0d"></a>
    <a href="../../LICENSE"><img alt="License GPL-3.0" src="https://img.shields.io/badge/license-GPL--3.0-1a1a2e?style=for-the-badge&labelColor=0d0d0d"></a>
</p>

<p align="center">专为 MSI 笔记本电脑打造的灯光管理工具。凭借分层灯光、180+ 种效果、自定义触发器和数十项其他功能，您可以随心所欲地控制笔记本电脑的灯光。</p>

<p align="center"><b>🌐 语言 🌐</b></p>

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
  <b>简体中文</b> ·
  <a href="README.zh-TW.md">繁體中文</a>
</p>

<p align="center"><b>▶️ 视频（点击播放） ▶️</b></p>

<p align="center">
    <a href="https://youtu.be/rcNl4HEWB9w"><img src="../../assets/videos/introduction.zh-CN.webp" width="49%" alt="RGB Manager for MSI Laptops – 介绍"></a>
    <a href="https://youtu.be/zhLmu03dypY"><img src="../../assets/videos/setup.zh-CN.webp" width="49%" alt="RGB Manager for MSI Laptops – 安装"></a>
</p>

---

## 使用方法

可在 Windows 或 Linux 上使用，既有窗口界面，也可在终端中操作。

### 1. 安装

**Windows:** 从 [Releases](https://github.com/huseyinymk/rgb-manager-for-msi-laptops/releases/latest) 下载 `rgb-manager-for-msi-laptops_windows.exe` 并运行。如果 Windows 显示警告，请点击**更多信息**，然后点击**仍要运行**：本应用尚未进行数字签名。

**Linux:** 从 [Releases](https://github.com/huseyinymk/rgb-manager-for-msi-laptops/releases/latest) 下载适合您的发行版的文件，在该文件夹中打开终端并输入对应的命令：

```bash
# Debian, Ubuntu, Linux Mint
sudo apt install ./rgb-manager-for-msi-laptops_debian_amd64.deb

# Arch, CachyOS, EndeavourOS
sudo pacman -U rgb-manager-for-msi-laptops_arch_x86_64.pkg.tar.gz

# Fedora, Bazzite and others
tar xf rgb-manager-for-msi-laptops_linux_x64.tar.gz && ./rgb-manager-for-msi-laptops/install.sh
```

初始设置完成后，您的灯光设备会显示在主页上。

### 2. 设计您的灯光

- **左侧：** 添加并管理图层。
- **中间：** 设置效果的颜色、速度和其他选项。
- **右侧：** 设置您的设备。
- **底部：** 键盘的实时画面。用鼠标选择按键或区域，即可只对它们应用效果。

### 3. 打造您的专属风格

- 逐帧制作您自己的动画。
- 把图片或 GIF 变成效果。
- 将一个设备的设计复制到另一个设备。
- 添加触发器：电池电量低、游戏启动或插入充电器时，灯光会自动变化。
- 创建多个配置文件，并用快捷键切换。

### 在终端中使用

`rmfml` = `rgb-manager-for-msi-laptops`

```text
rmfml keyboard effect fire
rmfml keyboard add starlight keys=wasd
rmfml brightness 40
```

[所有命令](../../docs/guides/commands.md)

---

## 支持的笔记本电脑

请在[支持的控制器列表](../../docs/guides/controllers.md)中查看您的笔记本电脑。如有遗漏或错误，请[在此反馈](https://github.com/huseyinymk/rgb-manager-for-msi-laptops/issues/new/choose)。

## 参与贡献

如需添加笔记本电脑、编写驱动程序、改进翻译或自行构建本应用，请参阅[指南](../../docs/guides/README.md)。

## 许可证

Copyright (C) 2026, 2027 Hüseyin Yamakoğlu · [huseyin@yamakoglu.com](mailto:huseyin@yamakoglu.com)

基于 [GPL-3.0-only](../../LICENSE) 许可证的自由软件，不提供任何担保。所用库的许可证：[THIRD-PARTY-NOTICES.md](../../THIRD-PARTY-NOTICES.md)

## 法律声明

### 1. 无关联

这是一个独立项目，并非由 MSI、SteelSeries 或 GitHub 制作、认可或提供支持。名称和徽标归各自的所有者所有。[商标](../../TRADEMARKS.md)

### 2. 不含厂商的文件

本仓库及其发布版本不包含 MSI 或 SteelSeries 的代码、程序或固件。应用为顶盖灯光显示的龙形徽标归 MSI 所有，不在许可证的范围之内。

### 3. 您的硬件

本应用只改变笔记本电脑的灯光，不会改动 BIOS、风扇、电池或控制器的固件。

### 4. 您的责任

使用本应用的风险由您自行承担。部分效果会快速闪烁，可能诱发光敏性癫痫患者发作。[免责声明](../../DISCLAIMER.md)

### 5. 隐私

详细信息请参阅 [privacy.md](../../docs/guides/privacy.md)。
