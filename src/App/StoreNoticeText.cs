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

using System.IO;
using System.Text;
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// The words of the store's notices (AppStore.Notice: a file of the data folder that could not
    /// be saved, or not be read in full) - the window's warning strip says the short sentence, its Details button the long
    /// text - and of a profile that could not be saved under a new name. The engine speaks no language. Until this day such
    /// a failure was written to the log alone: a read-only settings.json lost every change of the session, a profile read
    /// in part was replaced by another, an export or a save under a new name "worked", and nothing on the screen said so.
    /// </summary>
    static class StoreNoticeText
    {
        /// <summary>The most characters of the system's message or of the list of what was left out the details show (the log has them all).</summary>
        const int DetailChars = 400;

        /// <summary>A profile that could not be saved, with the system's message when there is one.</summary>
        public static string ProfileNotSaved(string profile, string error)
        {
            return !string.IsNullOrEmpty(error) ? L.F("The profile \"{0}\" could not be saved: {1}", profile, error) : L.F("The profile \"{0}\" could not be saved.", profile);
        }

        /// <summary>The strip's sentence: what happened and what it means now, in one line.</summary>
        public static string Short(StoreNotice n)
        {
            switch (n.Kind)
            {
                case StoreNoticeKind.SaveFailed:
                    return n.Subject == AppStore.SettingsFileName
                        ? L.T("The settings could not be saved - your changes hold until the app closes.")
                        : L.F("The profile \"{0}\" could not be saved - your changes hold until the app closes.", n.Subject);
                case StoreNoticeKind.SettingsHeld:
                    return L.T("The settings file could not be used - no setting is saved until the app starts again.");
                case StoreNoticeKind.SettingsSetAside:
                    return n.Partial ? L.T("Some settings could not be read - their defaults are used.") : L.T("The settings file could not be read - the default settings are used.");
                case StoreNoticeKind.ProfileSetAside:
                default:
                    return n.Partial ? L.F("Some values of the profile \"{0}\" could not be read - their defaults are used.", n.Subject)
                                     : L.F("The profile file \"{0}\" could not be read - it is not listed.", n.Subject);
            }
        }

        /// <summary>The details the strip's button shows: the strip's sentence, why (or what was left out), and where the file as it was is kept.</summary>
        public static string Long(StoreNotice n, string dataDir)
        {
            var sb = new StringBuilder(Short(n));
            string detail = n.Detail.Length > DetailChars ? n.Detail.Substring(0, DetailChars) + "…" : n.Detail;
            if (detail.Length > 0) sb.Append("\r\n\r\n").Append(n.Partial ? L.F("Left out: {0}", detail) : L.F("Why: {0}", detail));
            if (n.Copy != null) sb.Append("\r\n\r\n").Append(L.F("The file as it was is kept as:\r\n{0}", Path.Combine(dataDir ?? "", n.Copy)));
            return sb.ToString();
        }
    }
}
