<p align="center">
  <img src="../../assets/banner.svg" width="100%" alt="RGB Manager for MSI Laptops">
</p>

<p align="center">
    <a href="https://github.com/huseyinymk/rgb-manager-for-msi-laptops/releases/latest"><img alt="Latest release" src="https://img.shields.io/github/v/release/huseyinymk/rgb-manager-for-msi-laptops?style=for-the-badge&logo=github&label=release&color=1a1a2e&labelColor=0d0d0d"></a>
    <a href="https://github.com/huseyinymk/rgb-manager-for-msi-laptops/releases/latest"><img alt="Windows and Linux" src="https://img.shields.io/badge/Windows%20%C2%B7%20Linux-1a1a2e?style=for-the-badge&labelColor=0d0d0d"></a>
    <a href="../../LICENSE"><img alt="License GPL-3.0" src="https://img.shields.io/badge/license-GPL--3.0-1a1a2e?style=for-the-badge&labelColor=0d0d0d"></a>
</p>

<p align="center">Un gestionnaire d'éclairage conçu pour les ordinateurs portables MSI. Avec un éclairage par calques,
180+ effets, des déclencheurs personnalisés et des dizaines d'autres fonctions, vous contrôlez les lumières de votre
ordinateur exactement comme vous le voulez.</p>

<p align="center"><b>🌐 Langues 🌐</b></p>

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
  <b>Français</b> ·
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

<p align="center"><b>▶️ Vidéos (Cliquez pour lire) ▶️</b></p>

<p align="center">
    <a href="https://youtu.be/rcNl4HEWB9w"><img src="../../assets/videos/introduction.fr.webp" width="49%" alt="RGB Manager for MSI Laptops – Présentation"></a>
    <a href="https://youtu.be/zhLmu03dypY"><img src="../../assets/videos/setup.fr.webp" width="49%" alt="RGB Manager for MSI Laptops – Installation"></a>
</p>

---

## Comment l'utiliser

Utilisez-le sous Windows ou sous Linux, avec sa fenêtre ou depuis un terminal.

### 1. Installez

**Windows:** Téléchargez `rgb-manager-for-msi-laptops_windows.exe` depuis
[Releases](https://github.com/huseyinymk/rgb-manager-for-msi-laptops/releases/latest) et lancez-le. Si Windows affiche
un avertissement, cliquez sur **Informations complémentaires**, puis sur **Exécuter quand même**&nbsp;: l'application
n'est pas encore signée.

**Linux:** Téléchargez le fichier de votre distribution depuis
[Releases](https://github.com/huseyinymk/rgb-manager-for-msi-laptops/releases/latest), ouvrez un terminal dans ce
dossier et tapez sa commande&nbsp;:

```bash
# Debian, Ubuntu, Linux Mint
sudo apt install ./rgb-manager-for-msi-laptops_debian_amd64.deb

# Arch, CachyOS, EndeavourOS
sudo pacman -U rgb-manager-for-msi-laptops_arch_x86_64.pkg.tar.gz

# Fedora, Bazzite and others
tar xf rgb-manager-for-msi-laptops_linux_x64.tar.gz && ./rgb-manager-for-msi-laptops/install.sh
```

Une fois la configuration terminée, vos appareils d'éclairage sont sur la page d'accueil.

### 2. Créez votre éclairage

- **À gauche&nbsp;:** Ajoutez des calques et gérez-les.
- **Au centre&nbsp;:** Réglez les couleurs, la vitesse et les autres paramètres de l'effet.
- **À droite&nbsp;:** Configurez votre appareil.
- **En bas&nbsp;:** Votre clavier, en direct. Sélectionnez des touches ou des zones à la souris et donnez un effet à
  elles seules.

### 3. Personnalisez-le

- Créez votre propre animation, image par image.
- Transformez une image ou un GIF en effet.
- Copiez le design d'un appareil sur un autre.
- Ajoutez des déclencheurs&nbsp;: les lumières changent d'elles-mêmes quand la batterie est faible, qu'un jeu s'ouvre
  ou que le chargeur est branché.
- Créez plusieurs profils et passez de l'un à l'autre avec un raccourci clavier.

### Depuis un terminal

`rmfml` = `rgb-manager-for-msi-laptops`

```text
rmfml keyboard effect fire
rmfml keyboard add starlight keys=wasd
rmfml brightness 40
```

[Toutes les commandes](../../docs/guides/commands.md)

---

## Ordinateurs portables pris en charge

Pour votre ordinateur, consultez [la liste des contrôleurs pris en charge](../../docs/guides/controllers.md). S'il
manque quelque chose ou s'il y a une erreur,
[signalez-le ici](https://github.com/huseyinymk/rgb-manager-for-msi-laptops/issues/new/choose).

## Contribuer

Pour ajouter un ordinateur, écrire un pilote, améliorer une traduction ou compiler l'application vous-même, consultez
[les guides](../../docs/guides/README.md).

## Licence

Copyright (C) 2026, 2027 Hüseyin Yamakoğlu · [huseyin@yamakoglu.com](mailto:huseyin@yamakoglu.com)

Logiciel libre sous licence [GPL-3.0-only](../../LICENSE), sans aucune garantie. Licences des bibliothèques&nbsp;:
[THIRD-PARTY-NOTICES.md](../../THIRD-PARTY-NOTICES.md)

## Mentions légales

### 1. Aucune affiliation

Ce projet est indépendant. Il n'est ni créé, ni approuvé, ni soutenu par MSI, SteelSeries ou GitHub. Les noms et les
logos appartiennent à leurs propriétaires. [Marques](../../TRADEMARKS.md)

### 2. Aucun fichier des fabricants

Ce dépôt et ses versions ne contiennent ni code, ni programme, ni micrologiciel de MSI ou de SteelSeries. L'emblème du
dragon que l'application affiche pour la lumière du capot appartient à MSI et n'est pas couvert par la licence.

### 3. Votre matériel

L'application ne change que les lumières de votre ordinateur. Elle ne modifie ni le BIOS, ni les ventilateurs, ni la
batterie, ni le micrologiciel des contrôleurs.

### 4. Votre responsabilité

Vous utilisez l'application à vos propres risques. Certains effets clignotent rapidement et peuvent déclencher des
crises chez les personnes atteintes d'épilepsie photosensible. [Avis de non-responsabilité](../../DISCLAIMER.md)

### 5. Confidentialité

Pour des informations détaillées, consultez [privacy.md](../../docs/guides/privacy.md).
