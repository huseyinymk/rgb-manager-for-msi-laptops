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
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using RgbManagerForMsiLaptops.Engine;
using RgbManagerForMsiLaptops.Ui;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// An address the app opens or asks. The app knows it, but asks the developer's own server first where it is now, which
    /// answers with a redirect: a copy that is installed finds an address that moved without a new version. No answer, or
    /// the one it knows: that one is used. Another one is used only once the user confirmed it (LinkDialog, "rmfml links confirm"),
    /// and is the known one from then on. Any thread, unless said otherwise.
    /// </summary>
    public sealed class Link
    {
        /// <summary>The names are the server's: /r/ and the name.</summary>
        public static readonly Link Developer = new Link("github", Installer.DeveloperUrl), Source = new Link("rmfml-source-code", Updates.SourcePage),
            Releases = new Link("rmfml-releases", Updates.ReleasesPage), Report = new Link("rmfml-report", DeviceReport.Form), NewVersions = new Link("rmfml-updates", Updates.ReleasesApi);
        public static readonly Link[] All = { Developer, Source, Releases, Report, NewVersions };
        const string Server = Installer.Site + "r/";

        public readonly string Name;
        readonly string _own;
        volatile bool _asking;

        Link(string name, string own) { Name = name; _own = own; }

        /// <summary>The address that needs no question: the app's own, or the one the user confirmed since. s null: no settings are there yet.</summary>
        public string Known(AppSettings s)
        {
            string confirmed;
            return s != null && s.MovedLinks.TryGetValue(Name, out confirmed) ? confirmed : _own;
        }

        /// <summary>Asks the server, a few seconds at most, and gives the address to use; moved: the one the server names instead, which the user must confirm first (null: none).</summary>
        public string Find(AppSettings s, out string moved)
        {
            string said = Ask(), known = Known(s);
            moved = null;
            if (said == null || Same(said, known)) return known;
            if (Same(said, _own)) return _own;   // back where it was
            if (Followed(s, said)) return said;
            moved = said;
            return known;
        }

        /// <summary>An address in the repository that the user confirmed for another link of the same one: that question is asked once.</summary>
        bool Followed(AppSettings s, string said)
        {
            string own = Repository(_own), to = Repository(said), confirmed;
            if (s == null || own == null || to == null) return false;
            foreach (Link l in All)
                if (Same(Repository(l._own) ?? "", own) && s.MovedLinks.TryGetValue(l.Name, out confirmed) && Same(Repository(confirmed) ?? "", to)) return true;
            return false;
        }

        /// <summary>"user/repository" of a page on GitHub or of what programs ask there; null: the address is of no repository, or has an encoded character, behind which a way out of it could be.</summary>
        static string Repository(string address)
        {
            Match m = InRepository.Match(address);
            return m.Success ? m.Groups[1].Value : null;
        }

        /// <summary>The address on the developer's own server, which leads to wherever this one is.</summary>
        public string Lasting { get { return Server + Name; } }

        /// <summary>The address the server names; null: it did not answer, or named none that Address takes.</summary>
        string Ask()
        {
            string server = UiTest.Enabled ? UiTest.LinkServer : Server;
            if (server == null) return null;
            try
            {
                using (var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(3) })
                {
                    http.DefaultRequestHeaders.UserAgent.ParseAdd(Installer.FileName + "/" + Installer.Version);
                    using (HttpResponseMessage r = http.GetAsync(server + Name, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult())
                        return (int)r.StatusCode / 100 == 3 && r.Headers.Location != null ? Address(r.Headers.Location.OriginalString) : null;
                }
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is TaskCanceledException || ex is InvalidOperationException || ex is IOException) { return null; }
        }

        static readonly Regex InRepository = new Regex("^https://(?:github[.]com|api[.]github[.]com/repos)/([A-Za-z0-9-]+/[A-Za-z0-9._-]+)(?:[/?#][^%]*)?$", RegexOptions.CultureInvariant);
        static readonly Regex Plain = new Regex("^https://[A-Za-z0-9.-]+(:[0-9]+)?([/?#]|$)", RegexOptions.CultureInvariant), Quiet = new Regex("^[A-Za-z0-9._~:/?#&=%+,@-]+$", RegexOptions.CultureInvariant);

        /// <summary>An address the app would go to: encrypted, and one that reads as what it is - no name before the host, no letters of another script that look like ours -, short enough to be shown whole, and with nothing in it that a terminal would run ("rmfml links" shows it in a command). null: it is none.</summary>
        public static string Address(string text)
        {
            Uri u;
            // the host is looked at in the text: Uri.IdnHost throws for some that TryCreate takes
            return Plain.IsMatch(text) && Uri.TryCreate(text, UriKind.Absolute, out u) && u.AbsoluteUri.Length <= 300 && Quiet.IsMatch(u.AbsoluteUri) ? u.AbsoluteUri : null;
        }

        /// <summary>The user confirmed this address (the interface's thread; the caller saves the settings).</summary>
        public void Confirm(AppSettings s, string address)
        {
            // a new dictionary: another thread may be reading the one there is
            var all = new Dictionary<string, string>(s.MovedLinks, StringComparer.Ordinal);
            if (Same(address, _own)) all.Remove(Name); else all[Name] = address;
            s.MovedLinks = all;
            if (this == NewVersions) Updates.Moved = null;
        }

        static bool Same(string a, string b) { return string.Equals(a.TrimEnd('/'), b.TrimEnd('/'), StringComparison.OrdinalIgnoreCase); }

        /// <summary>The address as the user is shown it: what is asked for new versions is no page, so the page of the versions stands for it.</summary>
        public string Shown(string address) { return this == NewVersions ? Updates.PagesOf(address).TrimEnd('/') : address; }

        /// <summary>
        /// What the server said (Find), kept: a confirmed address is dropped once the server names the app's own again - else it came
        /// back whenever the server does not answer -, and Updates.Moved follows. before: the known address at the question; one the
        /// user confirmed since stays. The interface's thread.
        /// </summary>
        public void Note(RgbAppContext app, string before, string at, string moved)
        {
            if (moved == null && at != before && Known(app.Settings) == before) { Confirm(app.Settings, at); app.Store.SaveSettings(); }
            if (this == NewVersions) Updates.Moved = moved == Known(app.Settings) ? null : moved;
        }

        /// <summary>
        /// Finds the address without holding up the interface, then goes on with it on the interface's thread: the known one, the new one
        /// when the user confirms it, null when they do not. A second press meanwhile does nothing. window: a dialog in it may be
        /// closed before the server answers, and the page still opens.
        /// </summary>
        public void With(Form window, RgbAppContext app, Action<string> go)
        {
            if (_asking) return;
            _asking = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                string before = Known(app.Settings), moved, at = Find(app.Settings, out moved);
                _asking = false;
                UiUtil.Invoke(window, delegate
                {
                    Note(app, before, at, moved);
                    go(moved == null ? at : Agreed(window, app, moved) ? moved : null);
                });
            });
        }

        /// <summary>Asks the user about an address that moved, and keeps the answer (the interface's thread).</summary>
        public bool Agreed(Form window, RgbAppContext app, string moved)
        {
            bool yes;
            using (var d = new LinkDialog(Shown(Known(app.Settings)), Shown(moved))) yes = ModalHost.Run(window, d) == DialogResult.OK;
            if (yes) Confirm(app.Settings, moved);
            else if (this == NewVersions) { app.Settings.LinkRefused = moved; Updates.Moved = null; }
            app.Store.SaveSettings();
            return yes;
        }

        /// <summary>Opens the page in the user's browser; title: of the message when it cannot be opened.</summary>
        public void Open(Control owner, RgbAppContext app, string title)
        {
            Form window = owner.FindForm();
            With(window, app, delegate(string at) { if (at != null && !UiUtil.OpenUrl(at)) Dialogs.Message(window, title, L.T("The page could not be opened:") + " " + at); });
        }
    }
}
