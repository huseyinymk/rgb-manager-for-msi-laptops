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
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// Where this copy came from, and how a newer version reaches it. A copy of the Microsoft Store is
    /// updated by the Store; a build by Settings' "Update to X" (Installer.AvailableUpdateVersion, the folder it was installed
    /// from). A download, winget's copy and the Linux package look for a newer release on GitHub, or where the developer's site says it is now (Link) - at most once a day, while
    /// "Check for updates automatically" is on (the setup's switch: on unless it was switched off there or in Settings) - and tell
    /// what it changed (UpdateDialog). A downloaded copy is then updated by one press: the app downloads nothing before it. The
    /// others are the package manager's: they say what to type.
    /// </summary>
    public static class Updates
    {
        public enum From { Build, Download, Winget, Store, Deb, Pacman, Archive, Loose }

        /// <summary>The repository the versions are published in, under the developer's GitHub account (Installer.DeveloperUrl). Its name is settled when the app is first published.</summary>
        const string Repository = Installer.DeveloperAccount + "/" + Installer.FileName;
        /// <summary>Where the source code of every version is.</summary>
        public const string SourcePage = "https://github.com/" + Repository;
        public static string ReleasesPage { get { return SourcePage + "/releases"; } }
        /// <summary>
        /// The Linux files of a release (build/linux makes them, .github/workflows/build.yml gives the exe its own such name). They
        /// say the system and not the version: the address and the command of each stay the same.
        /// </summary>
        public const string DebFile = Installer.FileName + "_debian_amd64.deb", ArchFile = Installer.FileName + "_arch_x86_64.pkg.tar.gz", ArchiveFile = Installer.FileName + "_linux_x64.tar.gz";
        /// <summary>The Windows file of a release: the one the app downloads and installs over itself.</summary>
        public const string WindowsFile = Installer.FileName + "_windows.exe";
        /// <summary>The releases, the newest hundred: each version's changes are in its own.</summary>
        public const string ReleasesApi = "https://api.github.com/repos/" + Repository + "/releases?per_page=100";

        const int HoursBetween = 24;   // a look at most once a day
        static Timer _timer;
        static int _looking;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetCurrentPackageFullName(ref int length, char[] name);

        /// <summary>Where this copy came from.</summary>
        public static From Origin
        {
            get
            {
                if (!OperatingSystem.IsWindows()) return LinuxOrigin(AppContext.BaseDirectory, System.IO.Directory.Exists("/usr/share/licenses/" + Installer.FileName));
                try { int n = 0; if (GetCurrentPackageFullName(ref n, null) != 15700) return From.Store; }   // APPMODEL_ERROR_NO_PACKAGE: no package of the Store's
                catch (EntryPointNotFoundException) { }
                if (!Installer.RunningInstalled) return NotInstalled(RgbAppContext.ExePath);
                switch (Installer.InstalledFrom)
                {
                    case Installer.FromWinget: return From.Winget;
                    case Installer.FromBuild: return From.Build;
                    default: return From.Download;
                }
            }
        }

        /// <summary>On Linux the app's folder says it: a package's, the one install.sh makes in the user's own, or any other. licenses: the folder is there that Arch's package has and Debian's has not (build/linux).</summary>
        static From LinuxOrigin(string folder, bool licenses)
        {
            if (folder.StartsWith("/usr/lib/", StringComparison.Ordinal)) return licenses ? From.Pacman : From.Deb;
            return folder.EndsWith("/.local/lib/" + Installer.FileName + "/", StringComparison.Ordinal) ? From.Archive : NotInstalled(folder);
        }

        /// <summary>A copy that runs where it is: a build of the source code, or a downloaded file nobody installed yet.</summary>
        static From NotInstalled(string exe) { return Installer.IsBuild(exe) ? From.Build : From.Loose; }

        /// <summary>The running copy is an installed one: on Windows the one in the recorded folder, on Linux one in a folder that a package or install.sh makes.</summary>
        public static bool Installed { get { return OperatingSystem.IsWindows() ? Installer.RunningInstalled : Looks(Origin); } }

        /// <summary>Whether this copy looks for new versions on GitHub: the Store and a build have their own ways, and what is not installed has nothing to update.</summary>
        public static bool Looks(From origin) { return origin != From.Store && origin != From.Build && origin != From.Loose; }

        /// <summary>Where it came from, in a sentence.</summary>
        public static string OriginText(From origin)
        {
            switch (origin)
            {
                case From.Store: return L.T("Installed from the Microsoft Store.");
                case From.Winget: return L.T("Installed with winget.");
                case From.Deb: case From.Pacman: return L.T("Installed with the Linux package.");
                case From.Download: case From.Archive: return L.T("Installed from a downloaded file.");
                case From.Loose: return L.T("Not installed yet.");
                default: return L.T("A build of the source code.");
            }
        }

        /// <summary>How a newer version reaches it, in a sentence.</summary>
        public static string HowText(From origin)
        {
            switch (origin)
            {
                case From.Store: return L.T("The Microsoft Store keeps it up to date.");
                case From.Winget: case From.Download: return L.F("To update it, type: {0}", Command(origin));
                case From.Deb: return NewFile(".deb", origin);
                case From.Pacman: return NewFile(".pkg.tar.gz", origin);
                case From.Archive: return NewFile(".tar.gz", origin);
                case From.Loose: return L.T("Open the download page") + ": " + Link.Releases.Lasting;
                default: return L.T("Settings › About offers \"Update to\" a newer build of the folder it was installed from.");
            }
        }

        static string NewFile(string ending, From origin) { return L.F("A newer version is a new {0} file from the download page, installed over this one: {1}", ending, Command(origin)); }

        /// <summary>What is typed in a terminal for a newer version; null: nothing (the Store's, a build).</summary>
        public static string Command(From origin)
        {
            switch (origin)
            {
                case From.Download: return Installer.ShortName + " update install";
                case From.Winget: return "winget upgrade --name \"" + Installer.AppName + "\"";
                case From.Deb: return "sudo apt install ./" + DebFile;
                case From.Pacman: return "sudo pacman -U " + ArchFile;
                case From.Archive: return "tar xf " + ArchiveFile + " && ./" + Installer.FileName + "/install.sh";
                default: return null;
            }
        }

        /// <summary>A version published: its page, what changed (Markdown, Readable shows it), and its Windows file with the size and the SHA-256 it must have. File null: none the app would install.</summary>
        public sealed class Release
        {
            public string Version, Page, Notes = "", File, Sha256;
            public long Size;
        }

        /// <summary>The app downloads this release and installs it over itself: a copy that was downloaded, and a file it can be sure of.</summary>
        public static bool Installs(Release r, From origin) { return origin == From.Download && r.File != null; }

        /// <summary>
        /// The newest version published, asked of GitHub now (address: Link.NewVersions) - not on the interface's thread: it waits for the network. null with
        /// the reason when there is none or no answer. The question carries the app's name and version, which GitHub asks every
        /// caller for, and nothing of the user's.
        /// </summary>
        public static Release Latest(string address, out string why) { bool answered; return Latest(address, out why, out answered); }

        static HttpClient Client()
        {
            var http = new HttpClient(new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All }) { Timeout = TimeSpan.FromSeconds(15) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd(Installer.FileName + "/" + Installer.Version);
            return http;
        }

        /// <summary>answered: GitHub said which version is the newest, or that there is none yet.</summary>
        static Release Latest(string address, out string why, out bool answered)
        {
            why = null; answered = false;
            try
            {
                using (HttpClient http = Client())
                {
                    http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
                    using (HttpResponseMessage r = http.GetAsync(address).GetAwaiter().GetResult())
                    {
                        if (r.StatusCode == HttpStatusCode.NotFound) { answered = true; why = L.T("No version has been published yet."); return null; }
                        if (!r.IsSuccessStatusCode) { why = L.F("GitHub answered {0}.", (int)r.StatusCode); return null; }
                        List<Release> all = Parse(r.Content.ReadAsStringAsync().GetAwaiter().GetResult(), PagesOf(address));
                        if (all == null) { why = L.T("GitHub's answer names no version."); return null; }
                        answered = true;
                        if (all.Count == 0) why = L.T("No version has been published yet.");
                        return Newest(all, Installer.Version);
                    }
                }
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is System.Threading.Tasks.TaskCanceledException || ex is InvalidOperationException || ex is IOException || ex is InvalidDataException)   // (the last: a damaged compressed answer)
            {
                why = L.T("GitHub could not be reached.");
                return null;
            }
        }

        /// <summary>
        /// GitHub's list of releases, the newest version first; null when the answer is none. Left out: a draft, a trial version
        /// (a "prerelease") and a tag that is no version. A page is one of pages (PagesOf), else the download page: a page
        /// elsewhere in the answer is never what the app opens. So is the file, and it counts only with the size and the SHA-256
        /// that GitHub gives for it.
        /// </summary>
        static List<Release> Parse(string json, string pages)
        {
            var list = SafeParse(json) as IList<object>;
            if (list == null) return null;
            var all = new List<Release>();
            foreach (object one in list)
            {
                var o = one as Dictionary<string, object>;
                Version v;
                if (o == null || Is(o, "draft") || Is(o, "prerelease")
                    || !System.Version.TryParse((PackageJson.GetString(o, "tag_name") ?? "").Trim().TrimStart('v', 'V'), out v)) continue;
                string page = PackageJson.GetString(o, "html_url");
                var r = new Release { Version = new Version(v.Major, v.Minor, Math.Max(0, v.Build)).ToString(3), Page = IsIn(pages, page) ? page : ReleasesPage, Notes = PackageJson.GetString(o, "body") ?? "" };
                foreach (object file in PackageJson.GetArray(o, "assets") ?? new List<object>())
                {
                    var f = file as Dictionary<string, object>;
                    if (f == null || PackageJson.GetString(f, "name") != WindowsFile) continue;
                    string address = PackageJson.GetString(f, "browser_download_url"), digest = PackageJson.GetString(f, "digest") ?? "";
                    double size;
                    if (!IsIn(pages, address) || !Digest.IsMatch(digest) || !f.ContainsKey("size") || !PackageJson.TryNumber(f["size"], out size) || size < 1) continue;
                    r.File = address; r.Sha256 = digest.Substring(7); r.Size = (long)size;
                }
                all.Add(r);
            }
            all.Sort((x, y) => new Version(y.Version).CompareTo(new Version(x.Version)));
            return all;
        }

        static bool Is(Dictionary<string, object> o, string what) { object v; return o.TryGetValue(what, out v) && true.Equals(v); }
        static readonly Regex Digest = new Regex("^sha256:[0-9a-fA-F]{64}$", RegexOptions.CultureInvariant);
        static bool IsIn(string pages, string address) { return address != null && address.StartsWith(pages, StringComparison.OrdinalIgnoreCase); }

        static readonly Regex Api = new Regex("^https://api\\.github\\.com/repos/([^/]+/[^/]+/releases)", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

        /// <summary>What the pages and files of the versions asked for at address begin with: GitHub answers at another host than it shows them at; another place has them where it answers.</summary>
        public static string PagesOf(string address)
        {
            Match m = Api.Match(address);
            return m.Success ? "https://github.com/" + m.Groups[1].Value + "/" : new Uri(address).GetLeftPart(UriPartial.Authority) + "/";
        }

        /// <summary>The newest of them, with what changed in every version since the running one, each under its number; null: none.</summary>
        static Release Newest(List<Release> all, string running)
        {
            if (all.Count == 0) return null;
            var notes = new StringBuilder();
            foreach (Release r in all) if (Installer.NewerVersion(running, r.Version) != null) notes.Append("## ").Append(r.Version).Append("\n").Append(r.Notes).Append("\n");
            Release n = all[0];
            return new Release { Version = n.Version, Page = n.Page, Notes = notes.ToString(), File = n.File, Sha256 = n.Sha256, Size = n.Size };
        }

        static readonly Regex Head = new Regex(@"^#{1,6}\s+(.*)$", RegexOptions.CultureInvariant), Reference = new Regex(@"^\[[^\]]*\]:\s", RegexOptions.CultureInvariant),
            Point = new Regex(@"^(\s*)[-*+]\s+(.*)$", RegexOptions.CultureInvariant), Number = new Regex(@"^\d+[.)]\s", RegexOptions.CultureInvariant),
            Linked = new Regex(@"!?\[([^\]]*)\]\((?:[^()]|\([^()]*\))*\)", RegexOptions.CultureInvariant), Strong = new Regex(@"\*\*(.+?)\*\*", RegexOptions.CultureInvariant);

        /// <summary>
        /// A release's text without Markdown's marks: a paragraph's and a point's lines put together (the box wraps them), a link by
        /// its words. The heads go into heads too, for whoever shows them stronger.
        /// </summary>
        public static string Readable(string notes, ICollection<string> heads)
        {
            var all = new StringBuilder();
            bool goesOn = false, gap = false, head = false;   // the text before goes on with this line; an empty line came; the text before is a head
            foreach (string line in notes.Replace("\r", "").Split('\n'))
            {
                if (line.Trim().Length == 0) { goesOn = false; gap = !head; continue; }
                if (Reference.IsMatch(line)) continue;
                Match h = Head.Match(line), p = Point.Match(line);
                string s = h.Success ? h.Groups[1].Value : p.Success ? new string(' ', p.Groups[1].Length * 2) + "•  " + p.Groups[2].Value : line.Trim();
                s = Strong.Replace(Linked.Replace(s, "$1"), "$1").Replace("`", "");
                bool begins = h.Success || p.Success || Number.IsMatch(s);
                if (all.Length > 0) all.Append(goesOn && !begins ? " " : gap || h.Success && !head ? "\n\n" : "\n");
                all.Append(s);
                if (h.Success) heads.Add(s);
                head = h.Success; goesOn = !head; gap = false;
            }
            return all.ToString();
        }

        /// <summary>
        /// Where a download lies until it has installed itself: a folder of its own. The app with administrator rights starts the
        /// file with them, so it lies beside the installed exe then, where nobody without those rights can put a library next to it.
        /// </summary>
        public static string DownloadFolder { get { return Installer.IsElevated ? Path.Combine(Installer.InstallDir, Installer.UpdateFolder) : Path.Combine(Path.GetTempPath(), Installer.FileName + "-" + Installer.UpdateFolder); } }

        const int Patience = 30000;   // ms without a byte: the network is gone

        /// <summary>
        /// Downloads a release's file (percent: how far it is, 0 to 100) and compares it with the size and the SHA-256 GitHub gives.
        /// It comes back open: until it is let go of, nobody can write to it or put another in its place, and it can be started.
        /// null, and nothing left in the folder, with the reason - none when it was stopped. Waits for the network: not on the interface's thread.
        /// </summary>
        public static FileStream Download(Release r, string folder, Action<int> percent, CancellationToken stop, out string why)
        {
            why = null;
            FileStream file = null;
            bool good = false;
            try
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);   // what an earlier one left - or anybody put there
                Directory.CreateDirectory(folder);
                string path = Path.Combine(folder, WindowsFile);
                using (HttpClient http = Client())
                using (var quiet = CancellationTokenSource.CreateLinkedTokenSource(stop))
                using (HttpResponseMessage answer = http.GetAsync(r.File, HttpCompletionOption.ResponseHeadersRead, quiet.Token).GetAwaiter().GetResult())
                {
                    if (!answer.IsSuccessStatusCode) { why = L.F("GitHub answered {0}.", (int)answer.StatusCode); return null; }
                    using (Stream from = answer.Content.ReadAsStream(quiet.Token))
                    using (var to = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        var part = new byte[81920];
                        long got = 0;
                        for (int told = -1; got <= r.Size; )
                        {
                            quiet.CancelAfter(Patience);
                            int n = from.ReadAsync(part, 0, part.Length, quiet.Token).GetAwaiter().GetResult();
                            if (n == 0) break;
                            to.Write(part, 0, n);
                            got += n;
                            int now = (int)Math.Min(100, got * 100 / r.Size);
                            if (now != told) percent(told = now);
                        }
                    }
                }
                file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                good = file.Length == r.Size && Convert.ToHexString(SHA256.HashData(file)).Equals(r.Sha256, StringComparison.OrdinalIgnoreCase);
                if (good) return file;
                why = L.T("The downloaded file is not the one that was published. Nothing was installed.");
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is HttpIOException || ex is OperationCanceledException || ex is InvalidDataException) { why = L.T("GitHub could not be reached."); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { why = L.Why(ex); }
            finally
            {
                if (!good) { if (file != null) file.Dispose(); Forget(folder); }
                if (stop.IsCancellationRequested) why = null;
            }
            return null;
        }

        /// <summary>Deletes the folder of a download; one still in use stays until the next time.</summary>
        static void Forget(string folder)
        {
            try { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
        }

        static object SafeParse(string json) { try { return Json.DeserializeObject(json); } catch (Exception) { return null; } }

        /// <summary>The newer version the last look found, until the app ends (interface's thread); null = none found.</summary>
        public static Release Found;

        /// <summary>The new address for this question that the server named last and the user has not answered about yet (interface's thread; Link keeps it); null = none.</summary>
        public static string Moved;

        /// <summary>The release when it is newer than this copy, else null.</summary>
        public static Release IfNewer(Release r) { return r != null && Installer.NewerVersion(Installer.Version, r.Version) != null ? r : null; }

        /// <summary>
        /// Looks once a day while the app runs (a few minutes after its start, then every six hours whether a day has passed), where
        /// this copy looks at all and the setting is on; a newer version goes to found on the interface's thread, and moved is called
        /// there when the developer's server named a new address to ask (Moved), which the user must confirm first. The file that
        /// installed this version is deleted then: at the start it may still be running. (Only where the app downloads one: on
        /// Linux its service may run as root, and must delete nothing by name in a folder everybody writes to.)
        /// </summary>
        public static void Start(RgbAppContext app, Action moved, Action<Release> found)
        {
            if (_timer != null || UiTest.Enabled || DevRun.Enabled || !Looks(Origin)) return;
            _timer = new Timer(delegate { if (Origin == From.Download) Forget(DownloadFolder); LookNow(app, moved, found); }, null, TimeSpan.FromMinutes(3), TimeSpan.FromHours(6));
        }

        /// <summary>The day's look once more, now: the address to ask was confirmed a moment ago (interface's thread).</summary>
        public static void LookAgain(RgbAppContext app)
        {
            app.Settings.UpdateLookedAt = 0;
            if (_timer != null) _timer.Change(TimeSpan.Zero, TimeSpan.FromHours(6));
        }

        static void LookNow(RgbAppContext app, Action movedTo, Action<Release> found)
        {
            if (!app.Settings.LookForUpdates || Interlocked.Exchange(ref _looking, 1) == 1) return;
            try
            {
                long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                long since = now - app.Settings.UpdateLookedAt;
                // a newer version told of before this start: its page and its changes are known to nobody now, so they are asked for once more
                bool forgotten = Found == null && Installer.NewerVersion(Installer.Version, app.Settings.UpdateTold) != null;
                if (!forgotten && since >= 0 && since < HoursBetween * 3600L) return;   // a look noted ahead of now - the clock was set back since - is none: no other came until then
                string why; bool answered;
                string before = Link.NewVersions.Known(app.Settings), moved, at = Link.NewVersions.Find(app.Settings, out moved);
                app.OnUi(delegate
                {
                    Link.NewVersions.Note(app, before, at, moved);
                    if (Moved == app.Settings.LinkRefused) Moved = null;   // asked about once; "Check for updates" asks again
                    if (Moved == null) return;
                    app.Store.Log("New versions: the server names another address: " + Moved);
                    movedTo();
                });
                Release r = IfNewer(Latest(at, out why, out answered));
                if (!answered) return;   // no network yet, GitHub busy: the timer's next look asks again, not the next day's
                app.OnUi(delegate
                {
                    app.Settings.UpdateLookedAt = now;
                    app.Store.SaveSettings();
                    if (r != null) { Found = r; app.Store.Log("New versions: " + r.Version + " is out"); found(r); }
                });
            }
            finally { Interlocked.Exchange(ref _looking, 0); }
        }
    }
}
