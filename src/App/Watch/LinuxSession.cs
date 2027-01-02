// RGB Manager for MSI Laptops - lighting for the keyboards, light bars and lid logos of MSI laptops
// Copyright (C) 2026, 2027 Hüseyin Yamakoğlu <huseyin@yamakoglu.com>
//
// This file is part of RGB Manager for MSI Laptops.
//
// RGB Manager for MSI Laptops is free software: you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation, version 3.
//
// RGB Manager for MSI Laptops is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
// GNU General Public License for more details.
//
// You should have received a copy of the GNU General Public License
// along with RGB Manager for MSI Laptops.  If not, see <https://www.gnu.org/licenses/>.
//
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;
using RgbManagerForMsiLaptops.Core;
using Tmds.DBus.Protocol;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// What logind, systemd's keeper of the sessions, tells over the system's D-Bus: the screen of this account is locked or
    /// open again (the desktop tells logind), and the computer shuts down or restarts. A shutdown waits for a program that
    /// has asked for it, five seconds as logind is set by itself, and goes on once this is disposed of.
    /// </summary>
    [SupportedOSPlatform("linux")]
    sealed class LinuxSession : IDisposable
    {
        const string Login = "org.freedesktop.login1", Root = "/org/freedesktop/login1", Manager = Login + ".Manager", Session = Login + ".Session", Properties = "org.freedesktop.DBus.Properties";

        readonly DBusConnection _bus;
        SafeFileHandle _wait;   // open: a shutdown waits for it

        LinuxSession() { _bus = new DBusConnection(DBusAddress.System); }

        /// <summary>Both are called on a thread of the bus. Fails where there is no logind.</summary>
        public static async Task<LinuxSession> Listen(Action<bool> locked, Action ending)
        {
            var s = new LinuxSession();
            try
            {
                await s._bus.ConnectAsync();
                await s._bus.AddMatchAsync(new MatchRule { Type = MessageType.Signal, Sender = Login, Path = Root, Interface = Manager, Member = "PrepareForShutdown" },
                    (Message m, object _) => m.GetBodyReader().ReadBool(),
                    n => { if (n.HasValue && n.Value) ending(); }, false);
                await s._bus.AddMatchAsync(new MatchRule { Type = MessageType.Signal, Sender = Login, Interface = Properties, Member = "PropertiesChanged", Arg0 = Session }, LockOf,
                    n => { if (n.HasValue && n.Value.Locked != null) _ = s.Tell(locked, n.Value.Session, n.Value.Locked.Value); }, false);
                s._wait = await s._bus.CallMethodAsync(s.Call(Root, Manager, "Inhibit", "ssss", "shutdown", Installer.AppName, "The lights get what they show until the app runs again", "delay"),
                    (Message m, object _) => m.GetBodyReader().ReadHandle<SafeFileHandle>());
                return s;
            }
            catch (Exception) { s.Dispose(); throw; }
        }

        /// <summary>The session a change of properties is about, and whether its screen is locked now; null = something else of it has changed.</summary>
        static (string Session, bool? Locked) LockOf(Message m, object _)
        {
            Reader r = m.GetBodyReader();
            r.ReadString();
            VariantValue v;
            return (m.PathAsString, r.ReadDictionaryOfStringToVariantValue().TryGetValue("LockedHint", out v) ? v.GetBool() : null);
        }

        /// <summary>Every account's sessions are heard: another one's lock is not ours.</summary>
        async Task Tell(Action<bool> locked, string session, bool on)
        {
            try
            {
                uint user = await _bus.CallMethodAsync(Call(session, Properties, "Get", "ss", Session, "User"), (Message m, object _) => m.GetBodyReader().ReadVariantValue().GetItem(0).GetUInt32());
                if (user == Libc.getuid()) locked(on);
            }
            catch (DBusErrorReplyException) { }   // (a session that has ended meanwhile)
        }

        MessageBuffer Call(string path, string of, string member, string signature, params string[] words)
        {
            using MessageWriter w = _bus.GetMessageWriter();
            w.WriteMethodCallHeader(destination: Login, path: path, @interface: of, signature: signature, member: member);
            foreach (string s in words) w.WriteString(s);
            return w.CreateMessage();
        }

        public void Dispose()
        {
            if (_wait != null) _wait.Dispose();
            _bus.Dispose();
        }
    }
}
