#!/bin/sh
# RGB Manager for MSI Laptops - puts the app into the user's own folder, on a Linux there is no package for
# Copyright (C) 2026, 2027 Hüseyin Yamakoğlu <huseyin@yamakoglu.com>
#
# This file is part of RGB Manager for MSI Laptops.
#
# RGB Manager for MSI Laptops is free software: you can redistribute it and/or modify
# it under the terms of the GNU General Public License as published by
# the Free Software Foundation, version 3.
#
# RGB Manager for MSI Laptops is distributed in the hope that it will be useful,
# but WITHOUT ANY WARRANTY; without even the implied warranty of
# MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
# GNU General Public License for more details.
#
# You should have received a copy of the GNU General Public License
# along with RGB Manager for MSI Laptops.  If not, see <https://www.gnu.org/licenses/>.
#
# SPDX-License-Identifier: GPL-3.0-only

# ./install.sh            installs it, or a newer version over it
# ./install.sh --remove   takes it away; the profiles and the settings stay
# Everything goes into ~/.local, which a system with a read-only /usr (Bazzite) lets you write to and keeps at its updates. The
# administrator is asked for one thing: the rule that gives the lights to whoever sits at the computer.
set -eu
PATH="$PATH:/usr/sbin:/sbin"
app="$HOME/.local/lib/rgb-manager-for-msi-laptops"
command="$HOME/.local/bin/rgb-manager-for-msi-laptops"
short="$HOME/.local/bin/rmfml"
data="${XDG_DATA_HOME:-$HOME/.local/share}"
menu="$data/applications/rgb-manager-for-msi-laptops.desktop"
icon="$data/icons/hicolor/256x256/apps/rgb-manager-for-msi-laptops.png"
service="$data/systemd/user/rgb-manager-for-msi-laptops.service"
rule=/etc/udev/rules.d/60-rgb-manager-for-msi-laptops.rules
here=$(cd "$(dirname "$0")" && pwd)

case "$*" in ""|--remove) ;; *) echo "$0 [--remove]"; exit 2 ;; esac
if [ "$(id -u)" = 0 ]; then echo "Run it without sudo, as the user of the app: it goes into your own folder."; exit 1; fi
if [ -e /usr/lib/rgb-manager-for-msi-laptops ]; then echo "A package of the app is installed already. Remove it first, or update it instead."; exit 1; fi

if [ "${1:-}" = --remove ]; then
    if [ -x "$command" ]; then "$command" settings autostart off >/dev/null || true; "$command" stop >/dev/null || true; fi
    rm -rf "$app"
    rm -f "$command" "$short" "$menu" "$icon" "$service" "${XDG_CONFIG_HOME:-$HOME/.config}/autostart/rgb-manager-for-msi-laptops.desktop"
    if [ -e "$rule" ]; then sudo rm "$rule"; fi
    echo "Removed. Your profiles and settings are still here: $data/RGB Manager for MSI Laptops"
    exit 0
fi

if [ ! -d "$here/app" ]; then echo "This one only takes the app away (--remove). To install, run the one in the folder you downloaded."; exit 1; fi
missing=
for library in libstdc++.so.6 libssl.so libicuuc.so libfontconfig.so.1 libX11.so.6 libICE.so.6 libSM.so.6; do
    ldconfig -p | grep -qF "$library" || missing="$missing $library"
done
if [ -n "$missing" ]; then echo "Your system does not have:$missing"; echo "Install what they are in with your package manager, then run this again."; exit 1; fi

if [ -x "$command" ]; then "$command" stop >/dev/null || true; fi
rm -rf "$app"
mkdir -p "$app" "$(dirname "$command")" "$(dirname "$menu")" "$(dirname "$icon")" "$(dirname "$service")"
cp "$here"/app/* "$here/install.sh" "$here/LICENSE" "$here/THIRD-PARTY-NOTICES.md" "$app/"
ln -sf "$app/rgb-manager-for-msi-laptops" "$command"
ln -sf "$app/rgb-manager-for-msi-laptops" "$short"
sed "s|^Exec=rgb-manager-for-msi-laptops|Exec=\"$command\"|" "$here/rgb-manager-for-msi-laptops.desktop" > "$menu"
cp "$here/rgb-manager-for-msi-laptops.png" "$icon"
sed "s|/usr/bin/rgb-manager-for-msi-laptops|%h/.local/bin/rgb-manager-for-msi-laptops|" "$here/rgb-manager-for-msi-laptops.service" > "$service"

if [ "$("$command" udev)" != "$(cat "$rule" 2>/dev/null)" ]; then
    echo "The lights are the administrator's until a rule gives them to you. sudo may ask for your password."
    if (getent group plugdev >/dev/null || sudo groupadd --system plugdev) && "$command" udev | sudo tee "$rule" >/dev/null; then
        sudo udevadm control --reload-rules
        sudo udevadm trigger --subsystem-match=hidraw --action=change
        sudo udevadm trigger --subsystem-match=leds --sysname-match='*kbd_backlight' --action=change
    else echo "The rule was not written: the app finds no lights before it is. Run this again to write it."; fi
fi

echo "Installed. RGB Manager is in your menu of applications; in a terminal it is: rmfml, or rgb-manager-for-msi-laptops"
case ":$PATH:" in *":$HOME/.local/bin:"*) ;; *) echo "(Your terminal does not look into ~/.local/bin yet. Until it does: ~/.local/bin/rmfml)" ;; esac
echo "To take it away again: ~/.local/lib/rgb-manager-for-msi-laptops/install.sh --remove"
