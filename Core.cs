// Reads the timetable file and works out the next prayer.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace MawaqitWidget
{
    public class Prayer
    {
        public string Name;
        public DateTime At;
        public string Iqama; // "HH:mm" or null
        public bool Approximate; // tomorrow's Fajr not known yet
    }

    public class Day
    {
        public DateTime Date;
        public List<Prayer> Prayers = new List<Prayer>();
        public string Shuruq;
    }

    public class Mosque
    {
        public string Name = "", Jumua = "";
        public int HijriAdjustment = 0;
        public List<int> BadLines = new List<int>();
        readonly Dictionary<DateTime, TimeSpan[]> days = new Dictionary<DateTime, TimeSpan[]>();
        readonly int[] iqama = { -1, -1, -1, -1, -1 };

        public static readonly string[] Names = { "Fajr", "Dhuhr", "Asr", "Maghrib", "Isha" };

        public static bool TryTime(string s, out TimeSpan t)
        {
            t = TimeSpan.Zero;
            var x = Regex.Match(s ?? "", @"^\s*([01]?\d|2[0-3])[:h]([0-5]\d)(:\d\d)?\s*$");
            if (!x.Success) return false;
            t = new TimeSpan(int.Parse(x.Groups[1].Value), int.Parse(x.Groups[2].Value), 0);
            return true;
        }

        // Lines: name,... | jumua,... | iqama,m,m,m,m,m | date,fajr,shuruq,dhuhr,asr,maghrib,isha
        public static Mosque FromCsv(string[] lines)
        {
            var m = new Mosque();
            var formats = new[] { "yyyy-MM-dd", "d/M/yyyy" };
            for (int i = 0; i < lines.Length; i++)
            {
                var c = lines[i].Split(lines[i].Contains(";") ? ';' : ',');
                var key = c[0].Trim().ToLowerInvariant();
                if (key == "" || key == "date") continue;
                if (key == "name" && c.Length > 1) { m.Name = c[1].Trim(); continue; }
                if (key == "jumua" && c.Length > 1) { m.Jumua = c[1].Trim(); continue; }
                if (key == "iqama")
                {
                    for (int p = 0; p < 5 && p + 1 < c.Length; p++)
                    {
                        int v;
                        if (int.TryParse(c[p + 1].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out v)) m.iqama[p] = v;
                    }
                    continue;
                }
                DateTime date;
                if (!DateTime.TryParseExact(key, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out date)) { m.BadLines.Add(i + 1); continue; }
                var times = new TimeSpan[6];
                int filled = 0, good = 0;
                for (int p = 0; p < 6; p++)
                {
                    var text = p + 1 < c.Length ? c[p + 1].Trim() : "";
                    if (text.Length > 0) filled++;
                    if (TryTime(text, out times[p])) good++;
                }
                if (good == 6) m.days[date] = times;
                else if (filled > 0) m.BadLines.Add(i + 1); // an empty row is just not filled in yet
            }
            return m;
        }

        public Day GetDay(DateTime date)
        {
            TimeSpan[] t;
            if (!days.TryGetValue(date.Date, out t)) return null;
            var day = new Day { Date = date.Date, Shuruq = t[1].ToString(@"hh\:mm") };
            var column = new[] { 0, 2, 3, 4, 5 };
            for (int i = 0; i < 5; i++)
            {
                var p = new Prayer { Name = Names[i], At = date.Date + t[column[i]] };
                if (i == 4 && p.At.Hour < 12) p.At = p.At.AddDays(1);
                if (iqama[i] >= 0) p.Iqama = p.At.AddMinutes(iqama[i]).ToString("HH:mm", CultureInfo.InvariantCulture);
                day.Prayers.Add(p);
            }
            return day;
        }

        // The prayer whose adhan has passed and whose iqama has not, with the iqama time.
        public Prayer AwaitingIqama(DateTime now, out DateTime iqamaAt)
        {
            for (int offset = -1; offset <= 0; offset++)
            {
                var day = GetDay(now.Date.AddDays(offset));
                if (day == null) continue;
                foreach (var p in day.Prayers)
                {
                    TimeSpan t;
                    if (!TryTime(p.Iqama, out t)) continue;
                    var minutes = (t - p.At.TimeOfDay).TotalMinutes;
                    if (minutes < 0) minutes += 1440;
                    iqamaAt = p.At.AddMinutes(minutes);
                    if (now >= p.At && now < iqamaAt) return p;
                }
            }
            iqamaAt = DateTime.MinValue;
            return null;
        }

        public Prayer Next(DateTime now)
        {
            for (int offset = -1; offset <= 1; offset++)
            {
                var day = GetDay(now.Date.AddDays(offset));
                if (day == null) continue;
                foreach (var p in day.Prayers)
                    if (p.At > now) return p;
            }
            // After Isha, before tomorrow has been fetched: today's Fajr is within about a minute.
            var today = GetDay(now.Date);
            if (today == null || GetDay(now.Date.AddDays(1)) != null) return null;
            var fajr = today.Prayers[0];
            return new Prayer { Name = fajr.Name, At = fajr.At.AddDays(1), Approximate = true };
        }
    }
}
