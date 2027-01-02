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
using System.Globalization;
using System.Threading;
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// Runs the timed actions of Settings > Profiles & Schedule (its Schedule card). No polling: after every change
    /// (and every firing, resume or start) the next due entry is computed and one threading timer is armed for exactly
    /// that moment (capped at 12 hours, then re-checked). Entries fire on the UI thread through RgbAppContext.OnUi.
    /// Days: bit 0 = Monday … bit 6 = Sunday. Entries that share a minute all fire at that minute. When ScheduleCatchUp
    /// is on, a missed entry is applied too: at start-up the most recent one of the day that the schedule has not run yet
    /// - by this copy or the one before it: AppSettings.ScheduleLastRun - (CatchUp), after a wake from sleep the most
    /// recent one that fell due while the laptop was asleep, up to a week back (OnResume), and after Windows says its time
    /// changed the most recent one of the day the change went past (OnClockChanged).
    ///
    /// Every moment is a UTC moment - the due times (DueUtc), the timer's moment, the
    /// last moment run (_ranUntil) - and only the days and the hours of the entries are the wall clock's. The searches
    /// compared wall-clock times: on the night the clocks fall back, a moment of the hour that comes twice was armed at
    /// its second pass, and a re-arm during the first pass took the entry for past - it did not run that day. The
    /// start's catch-up ran the day's latest entry although the copy before had run it (a restart for a language, an
    /// update, the rights): a brightness the user had changed since went back. A timer that fired as the laptop woke and
    /// the wake's catch-up could each run the same entry.
    ///
    /// A change of the schedule counts everything due up to it as seen (MarkSeen): the
    /// start's catch-up ran an entry added later in the day with a time already past. The timer's thread works on a copy of
    /// the list the UI thread takes (Take): it went through the settings' own list, which the Settings page changes.
    /// </summary>
    sealed class Scheduler : IDisposable
    {
        readonly RgbAppContext _app;
        readonly object _lock = new object();
        readonly Timer _timer;
        readonly List<ScheduleEntry> _due = new List<ScheduleEntry>();  // every entry due at _nextAt
        List<ScheduleEntry> _entries = new List<ScheduleEntry>();       // the schedule as the UI thread last handed it (Take); swapped whole, under _lock
        DateTime _nextAt;                                               // (UTC) the moment the timer is armed for
        DateTime _ranUntil;                                             // (UTC) the due moment of the last entries the schedule ran - fired or caught up - or the moment it was changed (MarkSeen), MinValue = none
        DateTime _suspendedAt = DateTime.MinValue;                      // (UTC) when the laptop went to standby (OnSuspend), until the resume
        // the clock as the schedule last looked at it (Seen, at every Rearm): its UTC moment, a
        // monotonic clock's reading at that moment and the local zone then - what the clock would show now had nobody
        // changed it, and so where a change of Windows' time started from (ClockBefore)
        DateTime _seenUtc;
        long _seenTicks;
        TimeZoneInfo _seenZone;
        bool _disposed;

        public Scheduler(RgbAppContext app)
        {
            _app = app;
            _ranUntil = ReadStamp(app.Settings.ScheduleLastRun);   // what the copy before ran (the start's catch-up must not run it again)
            Seen(DateTime.UtcNow);
            _timer = new Timer(OnTimer, null, Timeout.Infinite, Timeout.Infinite);
        }

        /// <summary>Notes the clock as the schedule looks at it now (nowUtc: DateTime.UtcNow just read). Under _lock, or before the scheduler is shared.</summary>
        void Seen(DateTime nowUtc)
        {
            _seenUtc = nowUtc;
            _seenTicks = System.Diagnostics.Stopwatch.GetTimestamp();
            _seenZone = TimeZoneInfo.Local;
        }

        /// <summary>
        /// The local wall-clock time the clock would show now had Windows' time not been changed: the moment
        /// last seen (Seen) and the time passed since by a monotonic clock, in the zone of then. Under _lock.
        /// </summary>
        DateTime ClockBefore()
        {
            double seconds = (System.Diagnostics.Stopwatch.GetTimestamp() - _seenTicks) / (double)System.Diagnostics.Stopwatch.Frequency;
            return TimeZoneInfo.ConvertTimeFromUtc(_seenUtc.AddSeconds(Math.Max(0, seconds)), _seenZone);
        }

        /// <summary>
        /// The last moment run as the searches may use it: _ranUntil, unless it lies ahead of now by more than the timer's
        /// early wake (the clock was set back): then none. Under _lock.
        /// </summary>
        DateTime RanUntil(DateTime nowUtc) { return _ranUntil <= nowUtc.AddSeconds(2) ? _ranUntil : DateTime.MinValue; }

        /// <summary>
        /// Re-computes the next due entries and arms the timer, on a fresh copy of the settings' schedule (Take). startup =
        /// true also applies a missed entry (catch-up). UI thread - the timer's own re-arm is Arm's, on the copy.
        /// </summary>
        public void Rearm(bool startup)
        {
            Take();
            if (Arm() && startup && _app.Settings.ScheduleCatchUp) CatchUp("Schedule catch-up: ");
        }

        /// <summary>
        /// Takes a copy of the settings' schedule for the scheduler (_entries) - on the UI thread,
        /// where the Settings page adds, removes and replaces its entries: the timer's thread went through that very list
        /// without a lock (Rearm from OnTimer), and a change at that moment threw "Collection was modified" there. The
        /// entries themselves are shared: a changed one is replaced, not written field by field (SettingsPage.EditSchedule),
        /// and a profile's rename sets the entry's Value in one write (RgbAppContext.RenameProfile).
        /// </summary>
        void Take()
        {
            var copy = new List<ScheduleEntry>(_app.Settings.Schedule);
            lock (_lock) _entries = copy;
        }

        /// <summary>The copy of the schedule the scheduler works on (Take): a list nobody changes once it is handed over. Any thread.</summary>
        List<ScheduleEntry> Entries() { lock (_lock) return _entries; }

        /// <summary>
        /// Re-computes the next due entries of the copy (Take) and arms the timer; false when nothing is armed (the scheduler
        /// disposed, the schedule off or empty, no entry due), and then no catch-up runs either. Any thread.
        /// </summary>
        bool Arm()
        {
            AppSettings s = _app.Settings;
            lock (_lock)
            {
                if (_disposed) return false;
                DateTime nowUtc = DateTime.UtcNow;
                Seen(nowUtc);   // the clock as it is now: a change of Windows' time is measured from here
                _due.Clear();
                if (!s.ScheduleEnabled || _entries.Count == 0) { _timer.Change(Timeout.Infinite, Timeout.Infinite); return false; }
                // The timer may wake a hair before the due moment (its delay is whole milliseconds and it runs on a different
                // clock than DateTime.UtcNow); OnTimer fires the entries anyway, with a 1 s tolerance. The search for the next
                // ones must then start AFTER the moment that just fired, or the same entries would be armed again and fired a
                // second time half a second later.
                DateTime ran = RanUntil(nowUtc);
                DateTime from = ran > nowUtc ? ran : nowUtc;
                DateTime best = DateTime.MaxValue;
                foreach (ScheduleEntry e in _entries)
                {
                    DateTime due;
                    if (!NextDue(e, from, TimeZoneInfo.Local, out due)) continue;
                    if (due < best) { best = due; _due.Clear(); }
                    if (due == best) _due.Add(e);
                }
                if (_due.Count == 0) { _timer.Change(Timeout.Infinite, Timeout.Infinite); return false; }
                _nextAt = best;
                // the wait in real time: wall-clock minus wall-clock is an hour off across a daylight
                // saving change, and a timer an hour LATE (spring forward) was past OnTimer's 90 s window - the entry never ran
                double ms = (best - nowUtc).TotalMilliseconds;
                if (ms < 500) ms = 500;
                if (ms > 12 * 3600 * 1000.0) ms = 12 * 3600 * 1000.0;   // re-check twice a day (clock / DST changes)
                _timer.Change((long)ms, Timeout.Infinite);
            }
            return true;
        }

        /// <summary>
        /// The schedule was changed - an entry added, changed or removed, the switch
        /// (RgbAppContext.ScheduleChanged, UI thread, before it saves the settings): everything due up to now counts as seen,
        /// in memory (_ranUntil) and in the settings for the next start (AppSettings.ScheduleLastRun; never moved back), so
        /// the start's catch-up applies only what falls due after the change. An entry of 09:00 added at 14:00 was taken at
        /// the next start of the day (a restart for a language, an update, the rights) for one the app had missed, and its
        /// profile switched out of the blue - an earlier version had held the clock change's catch-up to the same rule.
        /// </summary>
        public void MarkSeen()
        {
            DateTime nowUtc = DateTime.UtcNow;
            lock (_lock) { if (nowUtc > _ranUntil) _ranUntil = nowUtc; }
            AppSettings s = _app.Settings;
            string stamp = WriteStamp(nowUtc);
            if (string.CompareOrdinal(stamp, s.ScheduleLastRun ?? "") > 0) s.ScheduleLastRun = stamp;
        }

        /// <summary>
        /// Applies the entries of the most recent moment that was due earlier today and has not been run (start-up catch-up,
        /// and a change of the clock - there also after the time the clock showed before it: OnClockChanged): after the
        /// last moment of yesterday, and after the last moment the schedule ran -
        /// by the copy before too (AppSettings.ScheduleLastRun): a restart of the app's own (a language,
        /// an update, the rights, a restore) ran the day's latest entry again, over what the user had set since.
        /// And after the last change of the schedule (MarkSeen): an entry whose time had passed when it was
        /// added is no missed one.
        /// </summary>
        void CatchUp(string why) { CatchUp(why, DateTime.MinValue); }

        /// <summary>CatchUp, after a moment of its own as well (afterUtc; MinValue: none) - a change of the clock's: where it started (OnClockChanged). On the copy of the schedule (Take).</summary>
        void CatchUp(string why, DateTime afterUtc)
        {
            DateTime nowUtc = DateTime.UtcNow, at;
            TimeZoneInfo zone = TimeZoneInfo.Local;
            DateTime after = DueUtc(TimeZoneInfo.ConvertTimeFromUtc(nowUtc, zone).Date, 0, 0, zone).AddTicks(-1);   // the last moment of yesterday
            if (afterUtc > after) after = afterUtc;
            lock (_lock) { DateTime ran = RanUntil(nowUtc); if (ran > after) after = ran; }
            Run(LatestDue(Entries(), after, nowUtc, zone, out at), at, why);
        }

        /// <summary>
        /// Runs the entries due at one moment (dueUtc) on the UI thread, and keeps that moment as run: in memory at once
        /// (_ranUntil: the timer and a wake's catch-up do not run it again, whichever comes second),
        /// and in the settings for the next start's catch-up (AppSettings.ScheduleLastRun; never moved back). why: the log
        /// line's start, null for none (a firing on time: RunScheduleEntry logs it).
        /// </summary>
        void Run(List<ScheduleEntry> entries, DateTime dueUtc, string why)
        {
            if (entries.Count == 0) return;
            lock (_lock) { if (dueUtc > _ranUntil) _ranUntil = dueUtc; }
            string stamp = WriteStamp(dueUtc);
            _app.OnUi(delegate
            {
                foreach (ScheduleEntry e in entries)
                {
                    if (why != null) _app.Store.Log(why + e.Time + " " + e.Action + " " + e.Value);
                    _app.RunScheduleEntry(e);
                }
                AppSettings s = _app.Settings;
                if (string.CompareOrdinal(stamp, s.ScheduleLastRun ?? "") > 0) { s.ScheduleLastRun = stamp; _app.Store.SaveSettings(); }
            });
        }

        /// <summary>The format of AppSettings.ScheduleLastRun: a UTC moment to the second, "2026-10-02T21:00:00Z" (it sorts as it counts).</summary>
        const string StampFormat = "yyyy-MM-dd'T'HH:mm:ss'Z'";

        static string WriteStamp(DateTime utc) { return utc.ToString(StampFormat, CultureInfo.InvariantCulture); }

        /// <summary>A stamp (WriteStamp) as its UTC moment; MinValue for none or one that does not read.</summary>
        static DateTime ReadStamp(string stamp)
        {
            DateTime t;
            if (string.IsNullOrEmpty(stamp) || !DateTime.TryParseExact(stamp, StampFormat, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out t)) return DateTime.MinValue;
            return DateTime.SpecifyKind(t, DateTimeKind.Utc);
        }

        /// <summary>
        /// The entries of the most recent moment later than after and not later than now (both UTC) at which any of them was
        /// due (LastDue), in a time zone (the app: the local one); at: that moment. What a catch-up applies - the start's
        /// (after = the last moment of yesterday, or the last moment run) and the wake's (after = the moment the laptop went
        /// to sleep). Empty when none was due in between.
        /// </summary>
        static List<ScheduleEntry> LatestDue(IEnumerable<ScheduleEntry> schedule, DateTime afterUtc, DateTime nowUtc, TimeZoneInfo zone, out DateTime atUtc)
        {
            var latest = new List<ScheduleEntry>(); atUtc = DateTime.MinValue;
            foreach (ScheduleEntry e in schedule)
            {
                DateTime at;
                if (!LastDue(e, nowUtc, zone, out at) || at <= afterUtc || at < atUtc) continue;
                if (at > atUtc) { atUtc = at; latest.Clear(); }
                latest.Add(e);
            }
            return latest;
        }

        static bool DayMatches(ScheduleEntry e, DayOfWeek day)
        {
            int bit = day == DayOfWeek.Sunday ? 6 : (int)day - 1;   // Monday = 0
            return (e.Days & (1 << bit)) != 0;
        }

        /// <summary>
        /// The wall-clock time an entry of hour:minute is due on a day, in a time zone (the app: the local one).
        /// A time the zone skips - 02:30 on the night the clocks spring forward - is due at the end of the gap (03:00): as
        /// a wall-clock time it does not exist, the timer (armed by its UTC moment, taken at the standard offset) woke an
        /// hour past it, OnTimer's 90 s window refused it, and the entry did not run that day.
        /// </summary>
        static DateTime DueAt(DateTime day, int hour, int minute, TimeZoneInfo zone)
        {
            DateTime at = new DateTime(day.Year, day.Month, day.Day, hour, minute, 0);
            for (int i = 0; i < 24 * 60 && zone.IsInvalidTime(at); i++) at = at.AddMinutes(1);
            return at;
        }

        /// <summary>
        /// The UTC moment an entry of hour:minute is due on a day (DueAt's wall-clock time, in a time zone).
        /// A time the zone passes twice - 01:30 on the night the clocks fall back - is due once, at its first pass
        /// (the larger of its two offsets): it was taken at its second pass (ToUniversalTime takes the standard offset), and
        /// the searches compared wall-clock times, so a re-arm during the first pass took it for past and moved it a day on.
        /// </summary>
        static DateTime DueUtc(DateTime day, int hour, int minute, TimeZoneInfo zone)
        {
            DateTime at = DueAt(day, hour, minute, zone);
            if (zone.IsAmbiguousTime(at))
            {
                TimeSpan most = TimeSpan.MinValue;
                foreach (TimeSpan offset in zone.GetAmbiguousTimeOffsets(at)) if (offset > most) most = offset;
                return DateTime.SpecifyKind(at - most, DateTimeKind.Utc);
            }
            return TimeZoneInfo.ConvertTimeToUtc(at, zone);
        }

        /// <summary>The next moment (UTC) after fromUtc at which the entry is due (up to a week ahead), in a time zone (the app: the local one).</summary>
        static bool NextDue(ScheduleEntry e, DateTime fromUtc, TimeZoneInfo zone, out DateTime due)
        {
            due = DateTime.MaxValue;
            int h, m;
            if (!ScheduleEntry.TryParseTime(e.Time, out h, out m)) return false;
            DateTime today = TimeZoneInfo.ConvertTimeFromUtc(fromUtc, zone).Date;
            for (int d = 0; d < 8; d++)
            {
                DateTime day = today.AddDays(d);
                if (!DayMatches(e, day.DayOfWeek)) continue;
                DateTime at = DueUtc(day, h, m, zone);
                if (at <= fromUtc) continue;
                due = at;
                return true;
            }
            return false;
        }

        /// <summary>
        /// Standby. The timer's delay runs on through standby, so a timer armed for 22:00 fired the moment
        /// the laptop woke at 08:00 - and ran the 22:00 action ("lights off") in the morning, while the 07:00 action
        /// ("lights on") that had also passed was skipped, because the search for the next entry starts at "now".
        /// Which of the two happened depended on whether the stale timer or the resume notification came first.
        /// Now: a timer that wakes more than 90 s late runs nothing (OnTimer), and the resume applies - when "After a
        /// start or a wake from sleep, apply the last action that was missed" is on (ScheduleCatchUp) - the LATEST entry
        /// that became due while the laptop was away and has not run, once (a timer that woke within its window ran it:
        /// _ranUntil).
        /// </summary>
        public void OnSuspend(DateTime at) { lock (_lock) _suspendedAt = at; }

        /// <summary>The resume (RgbAppContext.OnResumed, UI thread): the catch-up of what fell due while the laptop slept, on a fresh copy of the schedule (Take), and the timer armed again.</summary>
        public void OnResume()
        {
            Take();
            DateTime from, nowUtc = DateTime.UtcNow;
            lock (_lock)
            {
                from = _suspendedAt; _suspendedAt = DateTime.MinValue;
                // after what ran already: the timer that woke within its window ran its entry, and the
                // catch-up ran it a second time when the resume came after it
                DateTime ran = RanUntil(nowUtc);
                if (from != DateTime.MinValue && ran > from) from = ran;
            }
            AppSettings s = _app.Settings;
            if (from != DateTime.MinValue && s.ScheduleEnabled && s.ScheduleCatchUp)
            {
                DateTime at;
                Run(LatestDue(Entries(), from, nowUtc, TimeZoneInfo.Local, out at), at, "Schedule after standby: ");
            }
            Arm();
        }

        /// <summary>
        /// Windows says its time was changed (RgbAppContext.OnClockChanged, on WM_TIMECHANGE, which has
        /// the local zone read again first): the timer is armed by the new clock - it ran on a span measured before, and the
        /// entries a clock set forward went past were skipped by OnTimer's window -, a moment run that the new clock has not
        /// reached yet (the clock was set back) runs again when it comes, and with the catch-up on the latest entry of the
        /// day that the change went past runs now.
        /// Only an entry the change went past: due after the time the clock showed before the
        /// change (ClockBefore - the moment last seen and the time passed since by a monotonic clock, in the zone of then)
        /// and not after the time it shows now. The start's rule ran instead - the latest entry of the day not run yet,
        /// whenever it was due: an entry of 09:00 added at 14:00 (no catch-up then) ran at 16:00, when a time sync or a
        /// time zone that changed by itself said the time had changed, and the profile switched out of the blue. A clock set
        /// back went past nothing.
        /// </summary>
        public void OnClockChanged()
        {
            Take();   // UI thread: the copy the catch-up and the timer work on
            DateTime nowUtc = DateTime.UtcNow, before;
            lock (_lock)
            {
                if (_ranUntil > nowUtc) _ranUntil = nowUtc;
                // the time the clock showed before the change, as a moment of the clock now (in the zone now): minutes, as
                // the entries are - an entry of the very minute the clock showed was due before the change
                DateTime wall = ClockBefore();
                before = DueUtc(wall.Date, wall.Hour, wall.Minute, TimeZoneInfo.Local);
            }
            AppSettings s = _app.Settings;
            if (s.ScheduleEnabled && s.ScheduleCatchUp) CatchUp("Schedule after a clock change: ", before);
            Arm();
        }

        /// <summary>The most recent moment (UTC) at or before now at which the entry was due (up to a week back), in a time zone.</summary>
        static bool LastDue(ScheduleEntry e, DateTime nowUtc, TimeZoneInfo zone, out DateTime due)
        {
            due = DateTime.MinValue;
            int h, m;
            if (!ScheduleEntry.TryParseTime(e.Time, out h, out m)) return false;
            DateTime today = TimeZoneInfo.ConvertTimeFromUtc(nowUtc, zone).Date;
            for (int d = 0; d < 8; d++)
            {
                DateTime day = today.AddDays(-d);
                if (!DayMatches(e, day.DayOfWeek)) continue;
                DateTime at = DueUtc(day, h, m, zone);
                if (at > nowUtc) continue;
                due = at;
                return true;
            }
            return false;
        }

        // thread-pool thread
        void OnTimer(object state)
        {
            ScheduleEntry[] due; DateTime at; bool run;
            DateTime nowUtc = DateTime.UtcNow;
            lock (_lock)
            {
                if (_disposed) return;
                due = _due.ToArray(); at = _nextAt;
                // not a timer that slept through its time (see OnSuspend), and not a moment run already (a wake's catch-up
                // that came first)
                run = due.Length > 0 && nowUtc >= at.AddSeconds(-1) && nowUtc <= at.AddSeconds(90) && at > RanUntil(nowUtc);
            }
            if (run) Run(new List<ScheduleEntry>(due), at, null);
            // the entries that just fired lie behind the floor now: the next minute gets armed - on the copy
            // the UI thread took (Arm): this thread does not read the settings' list
            try { Arm(); } catch (Exception ex) { _app.Store.Log("Schedule: " + ex.Message); }
        }

        public void Dispose()
        {
            lock (_lock)
            {
                if (_disposed) return;
                _disposed = true;
                try { _timer.Dispose(); } catch { }
            }
        }
    }
}
