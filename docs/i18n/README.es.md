<p align="center">
  <img src="../../assets/banner.svg" width="100%" alt="RGB Manager for MSI Laptops">
</p>

<p align="center">
    <a href="https://github.com/huseyinymk/rgb-manager-for-msi-laptops/releases/latest"><img alt="Latest release" src="https://img.shields.io/github/v/release/huseyinymk/rgb-manager-for-msi-laptops?style=for-the-badge&logo=github&label=release&color=1a1a2e&labelColor=0d0d0d"></a>
    <a href="https://github.com/huseyinymk/rgb-manager-for-msi-laptops/releases/latest"><img alt="Windows and Linux" src="https://img.shields.io/badge/Windows%20%C2%B7%20Linux-1a1a2e?style=for-the-badge&labelColor=0d0d0d"></a>
    <a href="../../LICENSE"><img alt="License GPL-3.0" src="https://img.shields.io/badge/license-GPL--3.0-1a1a2e?style=for-the-badge&labelColor=0d0d0d"></a>
</p>

<p align="center">Un gestor de iluminación hecho para portátiles MSI. Con iluminación por capas, 180+ efectos,
disparadores personalizados y decenas de funciones más, controlas las luces de tu portátil como tú quieras.</p>

<p align="center"><b>🌐 Idiomas 🌐</b></p>

<p align="center">
  <a href="../../README.md">English</a> ·
  <a href="README.tr.md">Türkçe</a> ·
  <a href="README.ar.md">العربية</a> ·
  <a href="README.az.md">Azərbaycanca</a> ·
  <a href="README.bn.md">বাংলা</a> ·
  <a href="README.de.md">Deutsch</a> ·
  <a href="README.el.md">Ελληνικά</a> ·
  <b>Español</b> ·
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

<p align="center"><b>▶️ Vídeos (Haz clic para reproducir) ▶️</b></p>

<p align="center">
    <a href="https://youtu.be/rcNl4HEWB9w"><img src="../../assets/videos/introduction.es.webp" width="49%" alt="RGB Manager for MSI Laptops – Presentación"></a>
    <a href="https://youtu.be/zhLmu03dypY"><img src="../../assets/videos/setup.es.webp" width="49%" alt="RGB Manager for MSI Laptops – Instalación"></a>
</p>

---

## Cómo se usa

Úsalo en Windows o en Linux, con su ventana o desde un terminal.

### 1. Instala

**Windows:** Descarga `rgb-manager-for-msi-laptops_windows.exe` desde
[Releases](https://github.com/huseyinymk/rgb-manager-for-msi-laptops/releases/latest) y ejecútalo. Si Windows muestra
una advertencia, haz clic en **Más información** y luego en **Ejecutar de todas formas**: la aplicación aún no está
firmada.

**Linux:** Descarga el archivo para tu distribución desde
[Releases](https://github.com/huseyinymk/rgb-manager-for-msi-laptops/releases/latest), abre un terminal en esa carpeta
y escribe su comando:

```bash
# Debian, Ubuntu, Linux Mint
sudo apt install ./rgb-manager-for-msi-laptops_debian_amd64.deb

# Arch, CachyOS, EndeavourOS
sudo pacman -U rgb-manager-for-msi-laptops_arch_x86_64.pkg.tar.gz

# Fedora, Bazzite and others
tar xf rgb-manager-for-msi-laptops_linux_x64.tar.gz && ./rgb-manager-for-msi-laptops/install.sh
```

Al terminar la configuración, tus dispositivos de iluminación están en la página de inicio.

### 2. Diseña tu iluminación

- **Izquierda:** Añade capas y gestiónalas.
- **Centro:** Ajusta los colores, la velocidad y las demás opciones del efecto.
- **Derecha:** Configura tu dispositivo.
- **Abajo:** Tu teclado, en directo. Selecciona teclas o zonas con el ratón y aplica un efecto solo a ellas.

### 3. Hazlo tuyo

- Crea tu propia animación, fotograma a fotograma.
- Convierte una imagen o un GIF en un efecto.
- Copia el diseño de un dispositivo a otro.
- Añade disparadores: las luces cambian solas cuando queda poca batería, se abre un juego o se enchufa el cargador.
- Crea varios perfiles y cambia de uno a otro con una tecla rápida.

### Desde un terminal

`rmfml` = `rgb-manager-for-msi-laptops`

```text
rmfml keyboard effect fire
rmfml keyboard add starlight keys=wasd
rmfml brightness 40
```

[Todos los comandos](../../docs/guides/commands.md)

---

## Portátiles compatibles

Consulta [la lista de controladores compatibles](../../docs/guides/controllers.md) para tu portátil. Si falta algo o
hay algún error, [avisa aquí](https://github.com/huseyinymk/rgb-manager-for-msi-laptops/issues/new/choose).

## Colabora

Para añadir un portátil, escribir un driver, mejorar una traducción o compilar tú mismo la aplicación, consulta
[las guías](../../docs/guides/README.md).

## Licencia

Copyright (C) 2026, 2027 Hüseyin Yamakoğlu · [huseyin@yamakoglu.com](mailto:huseyin@yamakoglu.com)

Software libre con licencia [GPL-3.0-only](../../LICENSE), sin ninguna garantía. Licencias de las bibliotecas:
[THIRD-PARTY-NOTICES.md](../../THIRD-PARTY-NOTICES.md)

## Avisos legales

### 1. Sin afiliación

Este es un proyecto independiente. No está hecho, avalado ni respaldado por MSI, SteelSeries o GitHub. Los nombres y
los logotipos pertenecen a sus propietarios. [Marcas registradas](../../TRADEMARKS.md)

### 2. Sin archivos de los fabricantes

Este repositorio y sus versiones no contienen código, programas ni firmware de MSI o SteelSeries. El emblema del
dragón que la aplicación muestra para la luz de la tapa pertenece a MSI y no está cubierto por la licencia.

### 3. Tu hardware

La aplicación solo cambia las luces de tu portátil. No modifica la BIOS, los ventiladores, la batería ni el firmware
de los controladores.

### 4. Tu responsabilidad

Usas la aplicación bajo tu propio riesgo. Algunos efectos parpadean rápido y pueden provocar crisis en personas con
epilepsia fotosensible. [Descargo de responsabilidad](../../DISCLAIMER.md)

### 5. Privacidad

Para información detallada, consulta [privacy.md](../../docs/guides/privacy.md).
