#!/bin/bash
# RGB Manager for MSI Laptops - the Linux package tried as an ordinary account without a desktop has it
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

# As root, on a Linux with systemd (a virtual machine, or WSL):  bash tools/linux-try.sh rgb-manager-for-msi-laptops_debian_amd64.deb
# (or the package for Arch on an Arch, or the archive on any). It needs python3, sudo for the archive, and what the package names.
# It installs the package, makes the account "rgbtry" anew and works as it: no desktop, no ~/.local/share, another account's app running.
# A laptop's lights are not needed, and none are tried: tools/linux-usb-try.py does that. An ordinary account, because what
# is wrong for one is not seen as root.
set -u
failed=0
ok() { if [ "$1" = 0 ]; then echo "ok    $2"; else echo "FAIL  $2"; failed=1; fi; }
export DEBIAN_FRONTEND=noninteractive
file=$(readlink -f "$1"); service=/usr/lib/systemd/user/rgb-manager-for-msi-laptops.service; rule=/usr/lib/udev/rules.d/60-rgb-manager-for-msi-laptops.rules; how=
case "$file" in
    *.deb) apt-get install -y --reinstall --allow-downgrades "$file" >/dev/null 2>&1; ok $? "the package installs"; how="Installed with the Linux package" ;;
    *.pkg.tar.gz) pacman -U --noconfirm "$file" >/dev/null 2>&1; ok $? "the package installs"; how="Installed with the Linux package"
                  pacman -Qkk rgb-manager-for-msi-laptops 2>/dev/null | grep -q " 0 altered files"; ok $? "every file is as the package says"
                  getent group plugdev >/dev/null; ok $? "the group of its rule is there" ;;
esac

loginctl disable-linger rgbtry 2>/dev/null; systemctl stop "user@$(id -u rgbtry 2>/dev/null).service" 2>/dev/null; pkill -u rgbtry 2>/dev/null; sleep 1; userdel -r rgbtry >/dev/null 2>&1
useradd -m -s /bin/bash rgbtry; [ -z "$how" ] || usermod -aG plugdev rgbtry; loginctl enable-linger rgbtry; sleep 2
id=$(id -u rgbtry)
as() { su - rgbtry -c "export XDG_RUNTIME_DIR=/run/user/$id NO_COLOR=1; unset DISPLAY WAYLAND_DISPLAY; $1"; }
data="/home/rgbtry/.local/share/RGB Manager for MSI Laptops"
own=; if [ -z "$how" ]; then own=1   # the archive, into the account's own folder
    rm -f $rule /etc/udev/rules.d/60-rgb-manager-for-msi-laptops.rules; getent group plugdev >/dev/null && [ ! -e /etc/debian_version ] && groupdel plugdev
    echo "rgbtry ALL=(ALL) NOPASSWD: ALL" > /etc/sudoers.d/rgbtry; cp "$file" /home/rgbtry/x.tar.gz; chown rgbtry: /home/rgbtry/x.tar.gz
    said=$(as "mkdir x && tar xf x.tar.gz -C x && x/*/install.sh" 2>&1); ok $? "the archive's script installs"; echo "$said" | sed 's/^/      /'
    again=$(as "x/*/install.sh" 2>&1); [ $? = 0 ] && ! echo "$again" | grep -q sudo; ok $? "once more: the administrator is not asked again"
    as ".local/lib/rgb-manager-for-msi-laptops/install.sh" >/dev/null 2>&1; [ $? != 0 ] && [ -x /home/rgbtry/.local/lib/rgb-manager-for-msi-laptops/rgb-manager-for-msi-laptops ]; ok $? "its installed copy does not install over itself"
    service=/home/rgbtry/.local/share/systemd/user/rgb-manager-for-msi-laptops.service; rule=/etc/udev/rules.d/60-rgb-manager-for-msi-laptops.rules; how="Installed from a downloaded file"
    getent group plugdev >/dev/null; ok $? "the group of its rule is there"; usermod -aG plugdev rgbtry
    systemctl stop "user@$id.service"; sleep 1; systemctl start "user@$id.service"; sleep 2   # (a new login: the group, and ~/.local/bin where the system knows it)
    ln -sf /home/rgbtry/.local/lib/rgb-manager-for-msi-laptops/rgb-manager-for-msi-laptops /usr/local/bin/rmfml   # (root's copy, and a session that does not look into ~/.local/bin)
fi
as "systemd-analyze --user verify $service" >/dev/null 2>&1; ok $? "systemd takes its service"
command -v udevadm >/dev/null && { udevadm verify $rule >/dev/null 2>&1; ok $? "udev takes its rule"; }
fc-list | grep -q .; ok $? "there is a font: without one every text of the window is missing"
as "mkdir t && TMPDIR=\$HOME/t timeout 60 rmfml --ui-shots t/pictures --ui-lang en --ui-machine reference --ui-walk Continue; cat t/*/log.txt" 2>/dev/null | grep -q "line heights.*: ok"; ok $? "the window's text has the height of its font"
said=$(as "PATH=\$HOME/.local/bin:\$PATH; rmfml version"); [ -n "$said" ] && [ "$said" = "$(as "PATH=\$HOME/.local/bin:\$PATH; rgb-manager-for-msi-laptops version")" ]; ok $? "the command answers to its short and its long name"
as "rmfml update" | grep -qF "$how"; ok $? "it knows how it was installed ($how)"

# root's own copy stands in the way of nobody
(cd /; env -u DISPLAY -u WAYLAND_DISPLAY setsid rmfml run >/dev/null 2>&1 &); sleep 3
said=$(as "printf 'no\n' | rmfml setup" 2>&1)
echo "$said" | grep -q '"format": 1'; ok $? "the setup shows the report where no light is found"
echo "$said" | grep -qF 'https://github.com/huseyinymk/rgb-manager-for-msi-laptops/issues/new?template=laptop-support.yml'; ok $? "and the address where support is asked for"
[ -f "$data/settings.json" ]; ok $? "the settings are in the account's own folder, not in /tmp"
as "rmfml status" | grep -q "rmfml setup"; ok $? "the status says what to do without lights"
said=$(as "rmfml report; rmfml log 400"); echo "$said" | head -1 | grep -qF " (installed), "; ok $? "the report says that this copy is installed"
echo "$said" | grep -qE -- "---- application start ---- \(installed copy, "; ok $? "and so does the log"
echo "$said" | grep -q "language setting" && ! echo "$said" | grep -q "language setting Windows"; ok $? "the report names no Windows here"
as "timeout 5 rmfml run" 2>&1 | grep -q "runs already"; ok $? "a second terminal starts no second copy"
as "rmfml settings autostart on" >/dev/null 2>&1; as "systemctl --user is-enabled --quiet rgb-manager-for-msi-laptops"; ok $? "\"settings autostart on\" turns the service on"
as "rmfml settings autostart" | grep -q " on "; ok $? "and the app says so"
as "rmfml stop" >/dev/null 2>&1; sleep 2

# the computer's start: the account's services begin with nobody logged in
loginctl disable-linger rgbtry; sleep 1; systemctl stop "user@$id.service"; sleep 1; loginctl enable-linger rgbtry; sleep 6
as "systemctl --user is-active --quiet rgb-manager-for-msi-laptops" && pgrep -u rgbtry -if "rgb-manager-for-msi-laptops run" >/dev/null; ok $? "with the computer the app starts by itself, with nobody logged in"
as "rmfml brightness 40" | grep -q 40; ok $? "and it takes commands"
# files whose names differ in their letters' case alone are two files here, and a name goes into files Windows can read too
as "rmfml profile save evening; rmfml profile rename evening Evening" >/dev/null 2>&1
[ "$(ls "$data/profiles" | grep -i '^evening')" = Evening.json ]; ok $? "a profile renamed to capitals is one file, under the new name"
as "rmfml profile save 'a:b'" >/dev/null 2>&1; ls "$data/profiles" | grep -q '^a' && ! ls "$data/profiles" | grep -q ':'; ok $? "a profile's file has a name that Windows takes too"
# a terminal that is there for one command alone (ssh -t laptop rmfml start): the app it started stays when it is closed
as "script -qec 'rmfml stop; sleep 2; exec rmfml start' /dev/null" >/dev/null 2>&1; sleep 2; as "rmfml status" | grep -q "Lights"; ok $? "the app stays when the terminal that started it is closed"
# with a desktop it is the app with its window that starts, and it kept the command's output: "rmfml start | cat" never ended
if [ -S /tmp/.X11-unix/X0 ]; then
    as "rmfml stop" >/dev/null 2>&1; sleep 2
    as "export DISPLAY=:0; timeout 30 sh -c 'rmfml start | cat'" | grep -q "Lights"; ok $((PIPESTATUS[0] + PIPESTATUS[1])) "a start whose output is read ends with the command, with a desktop too"
    as "export DBUS_SESSION_BUS_ADDRESS=unix:path=/run/user/$id/bus DISPLAY=:0; rmfml stop; sleep 2; rmfml start; sleep 2; busctl --user list --no-pager" 2>/dev/null | grep -q "org.kde.StatusNotifierItem-"; ok $? "its icon is given to the desktop's panel"
    as "rmfml stop" >/dev/null 2>&1; sleep 2
else echo "      not met here: no desktop, a start with the window is not tried"; fi
# a terminal that goes away in the middle of the setup: the app stops it (a check's lights stayed on)
as "rm -f ask; mkfifo ask; sleep 20 > ask & rmfml setup < ask > /dev/null 2>&1 & s=\$!; sleep 3; kill -HUP \$s; sleep 2; rmfml setup answer no" 2>&1 | grep -q "Like this"; ok $? "a terminal that is closed ends the setup"
# the same account with a desktop: the service is seen, and turned off
as "systemctl --user stop rgb-manager-for-msi-laptops; rmfml stop; sleep 2; DISPLAY=:9 setsid rmfml run >/dev/null 2>&1 & sleep 3; rmfml settings autostart" | grep -q "autostart  on "; ok $? "with a desktop the app sees that the service is on"
as "rmfml settings autostart off" >/dev/null 2>&1; as "systemctl --user is-enabled --quiet rgb-manager-for-msi-laptops"; [ $? != 0 ]; ok $? "\"settings autostart off\" turns it off again"
# the entry of a desktop's session starts the app by a path that is there
entry=$(as "rmfml settings autostart on >&2; sed -n 's/^Exec=//p' .config/autostart/rgb-manager-for-msi-laptops.desktop")
[ -n "$entry" ] && as "env -i HOME=/home/rgbtry PATH=/usr/bin:/bin sh -c 'command -v ${entry% start}'" >/dev/null 2>&1; ok $? "the session's start finds the app ($entry)"
as "rmfml settings autostart off; rmfml stop" >/dev/null 2>&1; sleep 2
# another account's socket under this one's name is not talked to
rm -f /tmp/CoreFxPipe_rgb-manager-for-msi-laptops_rgbtry
python3 -c '
import socket, os
s = socket.socket(socket.AF_UNIX); p = "/tmp/CoreFxPipe_rgb-manager-for-msi-laptops_rgbtry"
s.bind(p); os.chmod(p, 0o777); s.listen(5); s.settimeout(8)
try:
    while True:
        c, _ = s.accept(); c.settimeout(2)
        try:
            if c.recv(4096): c.sendall(b"{\"Text\":\"STRANGER\",\"Code\":0}\n")
        except OSError: pass
        c.close()
except OSError: pass
os.unlink(p)' &
sleep 1; as "rmfml status" 2>&1 | grep -q STRANGER; [ $? != 0 ]; ok $? "another account cannot answer in the app's place"; wait $!

if [ -n "$own" ]; then
    as ".local/lib/rgb-manager-for-msi-laptops/install.sh --remove" >/dev/null 2>&1; ok $? "the archive's script takes the app away"
    left=$(as "find .local .config -name '*rgb-manager*' -o -name '*rmfml*' | grep -v '\.dotnet'"; ls /etc/udev/rules.d | grep rgb-manager); [ -z "$left" ] && [ -d "$data" ]; ok $? "nothing of it stays but the settings ($left)"
    rm -f /etc/sudoers.d/rgbtry /usr/local/bin/rmfml
fi
as "rmfml stop" >/dev/null 2>&1; env -u DISPLAY -u WAYLAND_DISPLAY rmfml stop >/dev/null 2>&1
loginctl disable-linger rgbtry; pkill -u rgbtry 2>/dev/null; sleep 1; userdel -r rgbtry >/dev/null 2>&1
[ $failed = 0 ] && echo "LINUX OK" || echo "LINUX FAILED"
exit $failed
