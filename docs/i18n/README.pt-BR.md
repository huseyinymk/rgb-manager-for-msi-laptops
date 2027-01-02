<p align="center">
  <img src="../../assets/banner.svg" width="100%" alt="RGB Manager for MSI Laptops">
</p>

<p align="center">
    <a href="https://github.com/huseyinymk/rgb-manager-for-msi-laptops/releases/latest"><img alt="Latest release" src="https://img.shields.io/github/v/release/huseyinymk/rgb-manager-for-msi-laptops?style=for-the-badge&logo=github&label=release&color=1a1a2e&labelColor=0d0d0d"></a>
    <a href="https://github.com/huseyinymk/rgb-manager-for-msi-laptops/releases/latest"><img alt="Windows and Linux" src="https://img.shields.io/badge/Windows%20%C2%B7%20Linux-1a1a2e?style=for-the-badge&labelColor=0d0d0d"></a>
    <a href="../../LICENSE"><img alt="License GPL-3.0" src="https://img.shields.io/badge/license-GPL--3.0-1a1a2e?style=for-the-badge&labelColor=0d0d0d"></a>
</p>

<p align="center">Um gerenciador de iluminação feito para notebooks MSI. Com iluminação em camadas, 180+ efeitos,
gatilhos personalizados e dezenas de outros recursos, você controla as luzes do seu notebook do jeito que quiser.</p>

<p align="center"><b>🌐 Idiomas 🌐</b></p>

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
  <b>Português&nbsp;(Brasil)</b>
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

<p align="center"><b>▶️ Vídeos (Clique para reproduzir) ▶️</b></p>

<p align="center">
    <a href="https://youtu.be/rcNl4HEWB9w"><img src="../../assets/videos/introduction.pt-BR.webp" width="49%" alt="RGB Manager for MSI Laptops – Apresentação"></a>
    <a href="https://youtu.be/zhLmu03dypY"><img src="../../assets/videos/setup.pt-BR.webp" width="49%" alt="RGB Manager for MSI Laptops – Instalação"></a>
</p>

---

## Como usar

Use no Windows ou no Linux, com a janela ou pelo terminal.

### 1. Instale

**Windows:** Baixe o `rgb-manager-for-msi-laptops_windows.exe` em
[Releases](https://github.com/huseyinymk/rgb-manager-for-msi-laptops/releases/latest) e execute-o. Se o Windows
mostrar um aviso, clique em **Mais informações** e depois em **Executar assim mesmo**: o aplicativo ainda não é
assinado.

**Linux:** Baixe o arquivo da sua distribuição em
[Releases](https://github.com/huseyinymk/rgb-manager-for-msi-laptops/releases/latest), abra um terminal nessa pasta e
digite o comando dele:

```bash
# Debian, Ubuntu, Linux Mint
sudo apt install ./rgb-manager-for-msi-laptops_debian_amd64.deb

# Arch, CachyOS, EndeavourOS
sudo pacman -U rgb-manager-for-msi-laptops_arch_x86_64.pkg.tar.gz

# Fedora, Bazzite and others
tar xf rgb-manager-for-msi-laptops_linux_x64.tar.gz && ./rgb-manager-for-msi-laptops/install.sh
```

Quando a preparação terminar, seus dispositivos de iluminação estarão na página inicial.

### 2. Crie sua iluminação

- **À esquerda:** Adicione camadas e gerencie-as.
- **No meio:** Defina as cores, a velocidade e as outras configurações do efeito.
- **À direita:** Configure seu dispositivo.
- **Embaixo:** Seu teclado, ao vivo. Selecione teclas ou zonas com o mouse e aplique um efeito só a elas.

### 3. Deixe do seu jeito

- Crie sua própria animação, quadro a quadro.
- Transforme uma imagem ou um GIF em efeito.
- Copie o design de um dispositivo para outro.
- Adicione gatilhos: as luzes mudam sozinhas quando a bateria está fraca, um jogo é aberto ou o carregador é
  conectado.
- Crie vários perfis e alterne entre eles com uma tecla de atalho.

### Pelo terminal

`rmfml` = `rgb-manager-for-msi-laptops`

```text
rmfml keyboard effect fire
rmfml keyboard add starlight keys=wasd
rmfml brightness 40
```

[Todos os comandos](../../docs/guides/commands.md)

---

## Notebooks compatíveis

Consulte [a lista de controladores compatíveis](../../docs/guides/controllers.md) para o seu notebook. Se algo estiver
faltando ou errado, [avise aqui](https://github.com/huseyinymk/rgb-manager-for-msi-laptops/issues/new/choose).

## Contribua

Para adicionar um notebook, escrever um driver, melhorar uma tradução ou compilar o aplicativo você mesmo, veja
[os guias](../../docs/guides/README.md).

## Licença

Copyright (C) 2026, 2027 Hüseyin Yamakoğlu · [huseyin@yamakoglu.com](mailto:huseyin@yamakoglu.com)

Software livre sob a licença [GPL-3.0-only](../../LICENSE), sem nenhuma garantia. Licenças das bibliotecas:
[THIRD-PARTY-NOTICES.md](../../THIRD-PARTY-NOTICES.md)

## Avisos legais

### 1. Sem afiliação

Este é um projeto independente. Não é feito, endossado nem apoiado pela MSI, pela SteelSeries ou pelo GitHub. Os nomes
e os logotipos pertencem aos seus donos. [Marcas registradas](../../TRADEMARKS.md)

### 2. Sem arquivos dos fabricantes

Este repositório e suas versões não contêm código, programas nem firmware da MSI ou da SteelSeries. O emblema do
dragão que o aplicativo mostra para a luz da tampa pertence à MSI e não é coberto pela licença.

### 3. Seu hardware

O aplicativo muda apenas as luzes do seu notebook. Ele não altera o BIOS, os ventiladores, a bateria nem o firmware
dos controladores.

### 4. Sua responsabilidade

Você usa o aplicativo por sua conta e risco. Alguns efeitos piscam rápido e podem provocar crises em pessoas com
epilepsia fotossensível. [Isenção de responsabilidade](../../DISCLAIMER.md)

### 5. Privacidade

Para informações detalhadas, consulte [privacy.md](../../docs/guides/privacy.md).
