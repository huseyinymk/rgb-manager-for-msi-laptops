#!/usr/bin/env python3
# RGB Manager for MSI Laptops - lighting controllers made up on a virtual USB port, and what the installed Linux app does with them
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

# As root, on a Linux with the app's package and the kernel's module vhci_hcd (a virtual machine, or WSL):  python3 tools/linux-usb-try.py
# About three minutes; or some of its parts:  python3 tools/linux-usb-try.py found lit named file keys session window
# Each controller is a USB device to the kernel: its files in /sys, its two interfaces and its rights are the real ones. No laptop is needed:
# what the firmware says of the machine (/sys/class/dmi) is made up too, for this program and what it starts alone.
# It works as an account of its own, "rgbusb". Where several Linux systems share one kernel (WSL), only one may run meanwhile.
import json, os, socket, struct, subprocess, sys, threading, time

PORTS = "/sys/devices/platform/vhci_hcd.0/"
KEYS = bytes.fromhex("05010906A101050719E029E71500250175019508810295017508810195057501050819012905910295017503910195067508150025650507190029658100C0")
failed = 0


def ok(good, what):
    global failed
    failed += not good
    print(("ok    " if good else "FAIL  ") + what, flush=True)


def vendor(output, feature, report):
    """A maker's own collection with one output and one feature report of these lengths, the id byte counted; report: their id, 0 for none."""
    head = bytes.fromhex("06C0FF0901A101150026FF007508") + (bytes([0x85, report]) if report else b"")
    return head + bytes([0x09, 0xF0, 0x95, 64, 0x81, 2, 0x09, 0xF1, 0x95, output - 1, 0x91, 2, 0x09, 0xF2, 0x96]) + struct.pack("<H", feature - 1) + bytes([0xB1, 2, 0xC0])


class Controller:
    """A USB device of two HID interfaces on a port of vhci_hcd: 0 takes the light reports, 1 is a plain keyboard. got: (interface, 2 for an output and 3 for a feature report, its id, the bytes) of every report sent to it."""

    def __init__(self, vid, pid, output, feature, report):
        self.descriptors, self.got, self.waiting = [vendor(output, feature, report), KEYS], [], {}   # waiting: what the kernel asked an interface for, and has no answer yet
        body = b"".join(bytes([9, 4, n, 0, 1, 3, 0, 0, 0]) + struct.pack("<BBHBBBH", 9, 0x21, 0x111, 0, 1, 0x22, len(d)) + struct.pack("<BBBBHB", 7, 5, 0x81 + n, 3, 64, 1)
                        for n, d in enumerate(self.descriptors))
        self.config = struct.pack("<BBHBBBBB", 9, 2, 9 + len(body), 2, 1, 0, 0x80, 50) + body
        self.device = struct.pack("<BBHBBBBHHHBBBB", 18, 1, 0x200, 0, 0, 0, 64, vid, pid, 0x0123, 0, 0, 0, 1)
        self.mine, kernels = socket.socketpair(socket.AF_UNIX, socket.SOCK_STREAM)
        with open(PORTS + "status") as f:
            self.port = next(int(p[1]) for p in map(str.split, f) if p[0] == "hs" and p[2] == "004")   # 004: nothing plugged in
        threading.Thread(target=self.serve, daemon=True).start()
        with open(PORTS + "attach", "w") as f:
            f.write("%d %d %d 2" % (self.port, kernels.fileno(), 0x10001))   # 2: full speed
        kernels.close()

    def unplug(self):
        with open(PORTS + "detach", "w") as f:
            f.write(str(self.port))

    def take(self, n):
        b = b""
        while len(b) < n:
            c = self.mine.recv(n - len(b))
            if not c:
                raise EOFError
            b += c
        return b

    def serve(self):
        try:
            while True:
                h = self.take(48)
                command, seq, _, into, endpoint = struct.unpack(">5I", h[:20])
                if command == 2:   # a request is taken back
                    other = struct.unpack(">I", h[20:24])[0]
                    self.mine.sendall(struct.pack(">5Ii24x", 4, seq, 0, 0, 0, -104 if self.waiting.pop(other, None) is not None else 0))
                    continue
                length = struct.unpack(">i", h[24:28])[0]
                data = self.take(length) if not into else b""
                if endpoint:   # it waits for a key: tell
                    self.waiting[seq] = endpoint
                    continue
                a = self.answer(h[40:48], data)
                said = a if into and a else b""
                self.mine.sendall(struct.pack(">5I5i8x", 3, seq, 0, 0, 0, -32 if a is None else 0, len(said) if into else length, 0, 0, 0) + said)
        except (EOFError, OSError):
            pass

    def tell(self, report, interface=0):
        """An input report of an interface, to who listens."""
        seq = next((n for n, endpoint in self.waiting.items() if endpoint == interface + 1), None)
        if seq is None:
            return False
        del self.waiting[seq]
        self.mine.sendall(struct.pack(">5I5i8x", 3, seq, 0, 0, 0, 0, len(report), 0, 0, 0) + report)
        return True

    def answer(self, setup, data):
        kind, request, value, index, length = struct.unpack("<BBHHH", setup)
        if kind == 0x80 and request == 6:
            return {1: self.device[:length], 2: self.config[:length]}.get(value >> 8)
        if kind == 0x81 and request == 6 and value >> 8 == 0x22:
            return self.descriptors[index][:length]
        if kind == 0x21 and request == 9:
            self.got.append((index, value >> 8, value & 255, data))
        return None if kind == 0x80 and request != 0 else bytes(length if kind & 0x80 else 0)


def run(command, before="unset DISPLAY WAYLAND_DISPLAY"):
    return subprocess.run(["su", "-", "rgbusb", "-c", "export NO_COLOR=1; " + before + "; " + command], capture_output=True, text=True, timeout=60).stdout


class Logins:
    """logind, systemd's keeper of the sessions, made up on a bus of its own (needs Python's dbus and gi): held has a pipe's end for everyone who wants a shutdown to wait for it."""
    NAME, PATH, BUS = "org.freedesktop.login1", "/org/freedesktop/login1", "unix:path=/tmp/rgbusb-bus"

    def __init__(self):
        import dbus, dbus.service, dbus.mainloop.glib
        from gi.repository import GLib
        with open("/tmp/rgbusb-bus.conf", "w") as f:
            f.write('<busconfig><type>system</type><listen>%s</listen><auth>EXTERNAL</auth><policy context="default"><allow user="*"/><allow own="*"/>'
                    '<allow send_destination="*"/><allow receive_sender="*"/></policy></busconfig>' % self.BUS)
        self.daemon = subprocess.Popen(["dbus-daemon", "--nofork", "--config-file=/tmp/rgbusb-bus.conf"])
        until = time.time() + 5
        while time.time() < until and not os.path.exists("/tmp/rgbusb-bus"):
            time.sleep(0.05)
        dbus.mainloop.glib.threads_init()
        bus = dbus.bus.BusConnection(self.BUS, mainloop=dbus.mainloop.glib.DBusGMainLoop())
        self.name, self.held = dbus.service.BusName(self.NAME, bus), []
        held = self.held

        class Manager(dbus.service.Object):
            @dbus.service.method(self.NAME + ".Manager", in_signature="ssss", out_signature="h")
            def Inhibit(self, what, who, why, mode):
                mine, theirs = os.pipe()
                held.append((mine, str(what), str(who), str(why), str(mode)))
                given = dbus.types.UnixFd(theirs)
                os.close(theirs)
                return given

            @dbus.service.signal(self.NAME + ".Manager", signature="b")
            def PrepareForShutdown(self, start):
                pass

        class Session(dbus.service.Object):
            def __init__(self, path, user):
                super().__init__(bus, path)
                self.user = user

            @dbus.service.method("org.freedesktop.DBus.Properties", in_signature="ss", out_signature="v")
            def Get(self, interface, name):
                return dbus.Struct((dbus.UInt32(self.user), dbus.ObjectPath(Logins.PATH + "/user/_" + str(self.user))), signature="uo", variant_level=1)

            @dbus.service.signal("org.freedesktop.DBus.Properties", signature="sa{sv}as")
            def PropertiesChanged(self, interface, changed, gone):
                pass

        self.manager = Manager(bus, self.PATH)
        user = int(subprocess.run(["id", "-u", "rgbusb"], capture_output=True, text=True).stdout)
        self.mine, self.others = Session(self.PATH + "/session/_32", user), Session(self.PATH + "/session/_33", 0)
        self.loop = GLib.MainLoop()
        threading.Thread(target=self.loop.run, daemon=True).start()

    def lock(self, session, on):
        import dbus
        session.PropertiesChanged(self.NAME + ".Session", {"LockedHint": dbus.Boolean(on)}, [])

    def waits(self, seconds):
        """Somebody still holds the shutdown up after that time; the seconds it took them to let go."""
        import select
        begun = time.time()
        for h in self.held:
            if not select.select([h[0]], [], [], max(0, begun + seconds - time.time()))[0]:
                return None
        return time.time() - begun

    def end(self):
        self.name = None   # (it gives the name back, while there is a bus)
        self.loop.quit()
        self.daemon.terminate()
        self.daemon.wait()
        for f in ("/tmp/rgbusb-bus", "/tmp/rgbusb-bus.conf"):
            if os.path.exists(f):
                os.unlink(f)


def account(there, groups="plugdev"):
    subprocess.run("pkill -u rgbusb; for i in 1 2 3 4 5 6 7 8 9; do pgrep -u rgbusb || break; sleep 0.3; done; pkill -9 -u rgbusb; sleep 0.2; userdel -r rgbusb", shell=True, stderr=subprocess.DEVNULL, stdout=subprocess.DEVNULL)
    if there:
        subprocess.run(["useradd", "-m", "-s", "/bin/bash", "-G", groups, "rgbusb"], check=True)


def plugged(list_):
    """These controllers on the virtual ports, and the kernel done with them."""
    there = [Controller(*c) for c in list_]
    until = time.time() + 10
    while time.time() < until and len(os.listdir("/sys/class/hidraw")) < before + 2 * len(there):
        time.sleep(0.1)
    subprocess.run(["udevadm", "settle", "-t", "10"])
    return there


def unplug(list_):
    for c in list_:
        c.unplug()
    until = time.time() + 5
    while time.time() < until and len(os.listdir("/sys/class/hidraw")) > before:
        time.sleep(0.1)
    list_.clear()


def machine(product, board):
    for file, text in (("sys_vendor", "Micro-Star International Co., Ltd."), ("product_name", product), ("board_name", board), ("product_family", ""), ("product_sku", "")):
        with open("/sys/class/dmi/id/" + file, "w") as f:
            f.write(text + "\n")


def colors(data):
    """The colors a light report sets, each once: where they stand in the commands of each controller (docs/guides/controllers.md)."""
    if data[0] == 0x0C:
        return {data[4 + 4 * i + 1:4 + 4 * i + 4] for i in range(data[2])}
    if data[:2] == b"\x01\x02":
        return {data[4:7]}
    if data[:4] == b"\x02\x00\x01\x00":
        return {data[6:9]}
    if data[:2] == b"\x02\x02":
        return {data[11:14], data[15:18]}
    return set()


def shown(c):
    """The colors of the last report that had some."""
    return next((found for found in (colors(d) for _, kind, _, d in reversed(c.got) if kind == 3) if found), set())


def becomes(c, right, seconds=12):
    """Its lights get a color that is right, and no other (black apart: a light without a place in the keyboard), within that time: the start's own effect ends first."""
    until = time.time() + seconds
    while time.time() < until:
        lit = shown(c) - {bytes(3)}
        if lit and all(right(*x) for x in lit):
            return True
        time.sleep(0.1)
    return False


def dark(c, seconds=5):
    """Its last report is black, or the one-color keyboard's own command for it."""
    until = time.time() + seconds
    while time.time() < until:
        if c.got and (shown(c) == {bytes(3)} or c.got[-1][3] == b"\x02" + bytes(63)):
            return True
        time.sleep(0.1)
    return False


if "--inside" not in sys.argv:   # once more, with a /sys/class of its own
    for module in ("vhci-hcd", "usbhid", "hid-generic", "evdev"):
        subprocess.run(["modprobe", module], check=True)
    sys.exit(subprocess.run(["unshare", "-m", sys.executable, os.path.abspath(__file__), "--inside"] + sys.argv[1:]).returncode)
subprocess.run("""set -e; mount -t tmpfs none /mnt; cd /sys/class
for d in *; do [ $d = dmi ] || { mkdir /mnt/$d; mount --rbind $d /mnt/$d; }; done
mkdir -p /mnt/dmi/id; mount --move /mnt /sys/class""", shell=True, check=True)
before = len(os.listdir("/sys/class/hidraw"))

# what the drivers ask for: their packages' "match" lists; where one names no report length, the one its commands have
LENGTH = {"msi-3-region-keyboard": 8}
NUMBER = {"msi-3-region-keyboard": 1, "steelseries-klc": 0, "steelseries-alc": 0}
packages = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "packages")
known = []
for folder in sorted(os.listdir(packages)):
    file = os.path.join(packages, folder, "package.json")
    if os.path.exists(file):
        with open(file, encoding="utf-8-sig") as f:
            manifest = json.load(f)
        for m in manifest.get("match", []):
            length = LENGTH.get(manifest["id"], 64)
            known.append((manifest["id"], (int(m["vid"], 16), int(m["pid"], 16), m.get("outputReport", length), m.get("featureReport", length), NUMBER.get(manifest["id"], 2))))

there = []


def found(there):
    """Every controller the drivers name."""
    drivers, second = {}, 0
    for at in range(0, len(known), 8):   # eight ports
        there += plugged([c for _, c in known[at:at + 8]])
        said = run("rmfml report laptop; rmfml stop > /dev/null")
        for c in json.JSONDecoder().raw_decode(said[said.index("{"):])[0]["controllers"]:
            if c["interface"] == 1 and c["driver"] is None:
                second += 1
            elif c["driver"]:
                drivers[c["vid"] + ":" + c["pid"]] = (c["driver"], c["interface"], c["usagePage"], c["outputReport"], c["featureReport"], c["release"])
        unplug(there)
    wrong = []
    for driver, (vid, pid, output, feature, _) in known:
        name = "%04X:%04X" % (vid, pid)
        if drivers.get(name) != (driver, 0, "FFC0", output, feature, "0123"):
            wrong.append(name + " " + str(drivers.get(name)))
    ok(known and not wrong, "%d of %d controllers are found with their driver, interface and reports; not: %s" % (len(known) - len(wrong), len(known), "; ".join(wrong) or "none"))
    ok(second == len(known), "the second interface of each is told apart and is no light: %d of %d" % (second, len(known)))


def lit(there):
    """One of each driver, lit: the color has to come out of the cable's other end."""
    first = {}
    for driver, c in known:
        first.setdefault(driver, c)
    there += plugged(first.values())
    # (more than one keyboard has the controller of 24 zones, and nothing names this one: it is picked)
    run("rmfml start; rmfml devices use $(rmfml devices | grep '@%04x:%04x:' | cut -d' ' -f1) 24-zone-rgb-keyboard-1st-version; rmfml stop; rmfml start" % first["msi-zone-keyboard"][:2])
    for name, command, right in (("red", "all color '#ff0000'", lambda r, g, b: r > 0 and g == b == 0), ("blue", "all color '#0000ff'", lambda r, g, b: b > 0 and r == g == 0), ("dark", "off", None)):
        for c in there:
            c.got.clear()
        run("rmfml " + command)
        for driver, c in zip(first, there):
            good = becomes(c, right) if right else dark(c)
            where = {(i, n, len(d)) for i, kind, n, d in c.got if kind == 3}
            ok(good and where == {(0, first[driver][4], first[driver][3] - (first[driver][4] == 0))}, "%s gets %s: %s, reports %s" % (driver, name, " ".join(sorted(x.hex() for x in shown(c))[:4]), sorted(where)))
    run("rmfml stop")
    unplug(there)


def named(there):
    """Laptops whose name says which keyboard they have."""
    machine("Stealth 16Studio A13VG", "MS-15F2")
    there += plugged([(0x1038, 0x113A, 65, 525, 0)])
    said = run("rmfml start > /dev/null; rmfml devices; rmfml keyboard color '#00ff00'")
    ok("steelseries-per-key-rgb-keyboard-1st-version" in said and becomes(there[0], lambda r, g, b: g > 0 and r == b == 0), "a laptop that is named gets its own keyboard, and it is lit: " + " ".join(said.split())[:160])
    run("rmfml stop")
    unplug(there)

    # the brightness of the controllers' own, and the light key they tell of (output reports, and a report that is read)
    account(True)
    machine("Raider GE68HX 14VIG", "MS-15M1")
    there += plugged([(0x1038, 0x1122, 65, 525, 0), (0x1038, 0x1151, 65, 525, 0)])
    run("rmfml start; sleep 4; rmfml brightness 40; sleep 1")
    levels = [[d[:3].hex() for _, kind, _, d in c.got if kind == 2] for c in there]
    ok("fd0001" in levels[0] and levels[0][-1:] == levels[1][-1:] == ["0c0066"], "the controllers dim their lights themselves: " + str(levels))
    run("rmfml brightness 100; sleep 1")
    fn, f8 = bytearray(64), bytearray(64)
    fn[30] = f8[30] = 1
    f8[13] = 0x10
    heard = [there[0].tell(bytes(x)) or time.sleep(0.1) for x in (fn, f8, fn, bytes(64)) if time.sleep(0.2) is None]
    said = run("sleep 1; rmfml brightness")
    ok(all(heard) and "75" in said, "the keyboard's light key is heard: %s %s" % (heard, said.strip()))
    run("rmfml stop")


def file(there):
    """Linux gives the file of a controller that went to the next device that comes: that one is not sent the lights."""
    there += plugged([(0x1462, 0x1601, 64, 64, 2)])
    run("rmfml start; sleep 3; rmfml all effect rainbow; sleep 1")
    files = sorted(os.listdir("/sys/class/hidraw"))
    count = len(there[0].got)
    unplug(there)
    time.sleep(2)
    there += plugged([(0x1462, 0x1562, 64, 64, 2)])   # (one the rule of udev lets the app open)
    same = sorted(os.listdir("/sys/class/hidraw")) == files
    time.sleep(4)
    ok(count and same and not there[0].got, "another device under the same file gets none of its reports: %d before, %d to the other (the same file: %s)" % (count, len(there[0].got), same))
    there += plugged([(0x1462, 0x1601, 64, 64, 2)])
    time.sleep(4)
    ok(len(there[1].got) > 10 and not there[0].got, "and the controller is found again under its new file: %d reports" % len(there[1].got))
    run("rmfml stop")


def keys(there):
    """The keyboard of the second interface, typed on: an effect that answers to keys lights them, for an account that may read keyboards and for no other."""
    for groups, may in (("plugdev,input", True), ("plugdev", False)):
        account(True, groups)
        machine("Raider GE68HX 14VIG", "MS-15M1")
        there += plugged([(0x1038, 0x1122, 65, 525, 0)])
        run("rmfml start; rmfml keyboard effect keyGlow color='#00ff00'; sleep 3")
        still, pressed = shown(there[0]) - {bytes(3)}, bytes([0, 0, 4, 0, 0, 0, 0, 0])   # (A)
        typed = there[0].tell(pressed, 1)
        lit_ = becomes(there[0], lambda r, g, b: g > 0 and r == b == 0, 2)
        there[0].tell(bytes(8), 1)
        said = run("rmfml log 200 | grep -o 'Key input.*'; rmfml stop > /dev/null")
        ok(typed and not still and lit_ == may, "a pressed key %s the lights (before: %s; lit: %s; %s)" % ("reaches" if may else "of an account without the right does not reach", sorted(still), lit_, said.strip()))
        unplug(there)


def session(there, how="without a window", desktop="unset DISPLAY WAYLAND_DISPLAY"):
    """The screen is locked, and the computer shuts down: the triggers play, and the shutdown waits until the lights have what they show from then on."""
    red, green, blue = (lambda r, g, b: r > 0 and g == b == 0), (lambda r, g, b: g > 0 and r == b == 0), (lambda r, g, b: b > 0 and r == g == 0)
    machine("Raider GE68HX 14VIG", "MS-15M1")
    there += plugged([(0x1038, 0x1122, 65, 525, 0), (0x1038, 0x1151, 65, 525, 0)])
    logins = Logins()
    try:
        desktop += "; export DBUS_SYSTEM_BUS_ADDRESS=" + logins.BUS
        run("rmfml start; rmfml all color '#0000ff'; rmfml all when locked effect static color='#ff0000'; rmfml all when shutdown effect static color='#00ff00'", desktop)
        ok(all([becomes(c, blue) for c in there]), how + ": the lights are at work")
        logins.lock(logins.others, True)
        time.sleep(1.5)
        other = all(becomes(c, blue, 0.2) for c in there)
        logins.lock(logins.mine, True)
        locked = all([becomes(c, red, 4) for c in there])
        logins.lock(logins.mine, False)
        ok(other and locked and all([becomes(c, blue, 4) for c in there]), how + ": a locked screen plays its trigger until it is open again (another account's: %s; this one's: %s)" % ("nothing" if other else "PLAYS IT", locked))
        ok([(h[1], h[2], h[4]) for h in logins.held] == [("shutdown", "RGB Manager for MSI Laptops", "delay")], how + ": a shutdown waits for the lights: " + str([h[1:] for h in logins.held]))
        for c in there:
            c.got.clear()
        logins.manager.PrepareForShutdown(True)
        last = all([becomes(c, green, 2.5) for c in there])
        took = logins.waits(5)
        ok(last and took is not None and bool(logins.held), how + ": a shutdown plays its trigger and goes on after it (%s; %s s)" % (last, took and round(took, 1)))
        # what each keeps from now on: a table of its memory, twelve bytes a light with its colors in the first nine, and the order to keep it
        for c in there:
            last = max([i for i, (_, kind, _, d) in enumerate(c.got) if kind == 3 and d[0] == 0x0C], default=-1)
            kept, orders = [d for _, kind, _, d in c.got[last + 1:] if kind == 3], [d[0] for _, kind, _, d in c.got[last + 1:] if kind == 2]
            ok(kept and 9 in orders and all(d[0] == 0x0E and not any(any(d[4 + 12 * i:13 + 12 * i]) for i in range(d[2])) for d in kept),
               how + ": by then the memory of its controller is dark, %d lights" % sum(d[2] for d in kept))
        until = time.time() + 5
        while time.time() < until and subprocess.run(["pgrep", "-u", "rgbusb", "-f", "rgb-manager-for-msi-laptops"], capture_output=True).stdout:
            time.sleep(0.1)
        ok(time.time() < until, how + ": and the app has ended by itself")
    finally:
        run("rmfml stop", desktop)
        logins.end()
        unplug(there)


def window(there):
    """The same with the app's window, where there is a desktop."""
    if os.path.exists("/tmp/.X11-unix/X0"):
        session(there, "with a window", "export DISPLAY=:0")
    else:
        print("      not met here: no desktop, the app with its window is not tried")


try:
    for part in [a for a in sys.argv[1:] if a != "--inside"] or ["found", "lit", "named", "file", "keys", "session", "window"]:
        machine("", "")
        account(True)
        {"found": found, "lit": lit, "named": named, "file": file, "keys": keys, "session": session, "window": window}[part](there)
        unplug(there)
finally:
    unplug(there)
    account(False)
print("USB OK" if not failed else "USB FAILED")
sys.exit(failed > 0)
