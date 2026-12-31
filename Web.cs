// Opens the mosque page in headless Edge/Chrome and reads the visible times.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace MawaqitWidget
{
    public class PageTimes
    {
        public string Name, Shuruq, Jumua;
        public string[] Times = new string[5];
        public string[] Iqama = new string[5]; // minutes after the adhan, or ""
    }

    public static class MawaqitSite
    {
        public static string SlugFrom(string input)
        {
            var s = (input ?? "").Trim().Split(new[] { '?', '#' })[0].TrimEnd(new[] { '/' });
            s = s.Substring(s.LastIndexOf('/') + 1);
            return Regex.IsMatch(s, @"^[a-zA-Z0-9_-]{1,200}$") ? s : null;
        }

        static List<string> FindBrowsers()
        {
            var roots = new[] {
                Environment.GetEnvironmentVariable("ProgramFiles(x86)"),
                Environment.GetEnvironmentVariable("ProgramFiles"),
                Environment.GetEnvironmentVariable("ProgramW6432"),
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) };
            var found = new List<string>();
            foreach (var exe in new[] { @"Microsoft\Edge\Application\msedge.exe", @"Google\Chrome\Application\chrome.exe" })
                foreach (var root in roots)
                {
                    if (string.IsNullOrEmpty(root)) continue;
                    var path = Path.Combine(root, exe);
                    if (File.Exists(path)) { found.Add(path); break; }
                }
            if (found.Count == 0) throw new Exception("Microsoft Edge or Google Chrome was not found.");
            return found;
        }

        // Tries each installed browser until one returns a page. What happened goes into "log".
        public static string Render(string slug, string workFolder, int budget, StringBuilder log)
        {
            foreach (var browser in FindBrowsers())
            {
                // A new profile every time, so a browser left over from an earlier attempt cannot interfere.
                var profile = Path.Combine(Path.GetTempPath(), "mawaqit-" + Guid.NewGuid().ToString("N"));
                try
                {
                    var html = Run(browser, profile, "https://mawaqit.net/ar/m/" + slug, budget, log);
                    if (html.Trim().Length > 0) return html;
                }
                catch (Exception ex) { log.AppendLine("  " + ex.Message); }
                finally
                {
                    try { Directory.Delete(profile, true); } catch { } // may still be in use
                }
            }
            throw new Exception("The browser returned an empty page.");
        }

        static string Run(string browser, string profile, string url, int budget, StringBuilder log)
        {
            var start = new ProcessStartInfo(browser,
                "--headless --disable-gpu --no-first-run --no-default-browser-check --disable-extensions" +
                " --user-data-dir=\"" + profile + "\" --virtual-time-budget=" + budget + " --dump-dom \"" + url + "\"")
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8 };
            using (var p = Process.Start(start))
            {
                var output = new StringBuilder();
                var errors = new StringBuilder();
                p.OutputDataReceived += delegate(object o, DataReceivedEventArgs e) { if (e.Data != null) lock (output) output.AppendLine(e.Data); };
                p.ErrorDataReceived += delegate(object o, DataReceivedEventArgs e) { if (e.Data != null) lock (errors) errors.AppendLine(e.Data); };
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();
                if (!p.WaitForExit(60000))
                {
                    try { p.Kill(); } catch { }
                    throw new Exception(Path.GetFileName(browser) + " took too long.");
                }
                p.WaitForExit();
                log.AppendLine(browser + " : exit code " + p.ExitCode + ", " + output.Length + " characters");
                lock (errors)
                    if (output.Length < 100) log.AppendLine(errors.ToString(0, Math.Min(2000, errors.Length)));
                lock (output) return output.ToString();
            }
        }

        // Each piece of visible text, in page order.
        static List<string> Texts(string html)
        {
            html = Regex.Replace(html, @"<(script|style)\b.*?</\1\s*>|<!--.*?-->", " ", RegexOptions.Singleline | RegexOptions.IgnoreCase);
            var list = new List<string>();
            foreach (var part in Regex.Split(html, "<[^>]*>"))
            {
                var t = WebUtility.HtmlDecode(part);
                t = Regex.Replace(t, "[\u064B-\u0652\u200E\u200F]", ""); // vowel marks, direction marks
                t = Regex.Replace(t, @"\s+", " ").Trim();
                if (t.Length > 0) list.Add(t);
            }
            return To24Hour(list);
        }

        // Some mosques show "2:57" followed by "P" "M" (or "PM"): turn that into "14:57".
        static List<string> To24Hour(List<string> t)
        {
            var result = new List<string>();
            for (int i = 0; i < t.Count; i++)
            {
                var m = Regex.Match(t[i], @"^(1[0-2]|0?[1-9]):([0-5]\d)\s*([AaPp]\.?[Mm]\.?)?$");
                if (!m.Success) { result.Add(t[i]); continue; }
                var half = m.Groups[3].Value;
                int used = 0;
                if (half.Length == 0 && i + 1 < t.Count)
                {
                    if (Regex.IsMatch(t[i + 1], @"^[AaPp]\.?[Mm]\.?$")) { half = t[i + 1]; used = 1; }
                    else if (i + 2 < t.Count && Regex.IsMatch(t[i + 1], @"^[AaPp]$") && Regex.IsMatch(t[i + 2], @"^[Mm]$")) { half = t[i + 1]; used = 2; }
                }
                if (half.Length == 0) { result.Add(t[i]); continue; } // already 24-hour
                int hour = int.Parse(m.Groups[1].Value) % 12;
                if (char.ToUpperInvariant(half[0]) == 'P') hour += 12;
                result.Add(hour.ToString("00") + ":" + m.Groups[2].Value);
                i += used;
            }
            return result;
        }

        static readonly string[][] Labels = {
            new[] { "الفجر", "Fajr", "الصباح", "الصبح", "Sabah", "Sobh", "Subh" }, new[] { "الظهر", "Dhuhr", "Dhohr" }, new[] { "العصر", "Asr" },
            new[] { "المغرب", "Maghrib" }, new[] { "العشاء", "Isha" },
            new[] { "الشروق", "Shuruq", "Shurûq", "Sunrise" }, new[] { "الجمعة", "Jumua", "Jumu'a" } };

        static bool IsTime(string s) { return Regex.IsMatch(s, @"^([01]?\d|2[0-3]):[0-5]\d$"); }

        static bool IsLabel(string text, int which)
        {
            foreach (var l in Labels[which])
                if (string.Equals(text, l, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        static bool AnyLabel(string text)
        {
            for (int i = 0; i < Labels.Length; i++)
                if (IsLabel(text, i)) return true;
            return false;
        }

        // The first time shown right after a label, and the "+N" that follows it.
        static string After(List<string> t, int which, out string delay)
        {
            delay = "";
            for (int i = 0; i < t.Count; i++)
            {
                if (!IsLabel(t[i], which)) continue;
                for (int j = i + 1; j < t.Count && j <= i + 3 && !AnyLabel(t[j]); j++)
                {
                    if (!IsTime(t[j])) continue;
                    for (int k = j + 1; k < t.Count && k <= j + 2 && !AnyLabel(t[k]); k++)
                    {
                        var m = Regex.Match(t[k], @"^\+\s?(\d{1,3})$|^(\d{1,3})\+$");
                        if (m.Success) { delay = m.Groups[1].Value + m.Groups[2].Value; break; }
                        if (IsTime(t[k]))
                        {
                            var minutes = (TimeSpan.Parse(t[k]) - TimeSpan.Parse(t[j])).TotalMinutes;
                            if (minutes >= 0 && minutes <= 180) delay = ((int)minutes).ToString(CultureInfo.InvariantCulture);
                            break;
                        }
                    }
                    return t[j].PadLeft(5, '0');
                }
            }
            return null;
        }

        public static PageTimes Read(string html)
        {
            // Read only the prayer list: the countdown above it also shows a prayer name and a time.
            var list = Regex.Match(html, @"<div[^>]*class=""prayers""");
            if (!list.Success) throw new Exception("The prayer list was not found on the page.");
            var texts = Texts(html.Substring(list.Index));
            var r = new PageTimes();
            string unused;
            for (int i = 0; i < 5; i++)
            {
                r.Times[i] = After(texts, i, out r.Iqama[i]);
                if (r.Times[i] == null) throw new Exception("Could not read the prayer times on the page.");
                // Guard against reading the wrong numbers: the day's prayers must be in order.
                if (i > 0 && i < 4 && string.CompareOrdinal(r.Times[i], r.Times[i - 1]) <= 0)
                    throw new Exception("The times read from the page look wrong.");
            }
            r.Shuruq = After(texts, 5, out unused);
            if (r.Shuruq == null || string.CompareOrdinal(r.Shuruq, r.Times[0]) <= 0 || string.CompareOrdinal(r.Shuruq, r.Times[1]) >= 0)
                throw new Exception("Could not read Shuruq on the page.");
            r.Jumua = After(texts, 6, out unused) ?? "";
            var h1 = Regex.Match(html, @"<h1\b[^>]*>(.*?)</h1>", RegexOptions.Singleline);
            r.Name = h1.Success ? Regex.Replace(WebUtility.HtmlDecode(Regex.Replace(h1.Groups[1].Value, "<[^>]*>", " ")), @"\s+", " ").Trim() : "";
            return r;
        }

        // Puts one day into the timetable, keeping the rows for other days.
        public static string[] Merge(string[] lines, PageTimes p, DateTime date)
        {
            var key = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var result = new List<string>();
            var oldName = "";
            foreach (var line in lines)
            {
                var first = line.Split(new[] { ',', ';' })[0].Trim().ToLowerInvariant();
                if (first == "name") oldName = line.Substring(line.IndexOfAny(new[] { ',', ';' }) + 1).Trim();
                if (first == "name" || first == "jumua" || first == "iqama" || first == "date" || first == key || first == date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)) continue;
                if (first.Length > 0) result.Add(line);
            }
            result.Add(key + "," + p.Times[0] + "," + p.Shuruq + "," + p.Times[1] + "," + p.Times[2] + "," + p.Times[3] + "," + p.Times[4]);
            result.Sort(StringComparer.Ordinal);
            result.InsertRange(0, new[] {
                "name," + (p.Name.Length > 0 ? p.Name.Replace(",", " ") : oldName), "jumua," + p.Jumua,
                "iqama," + string.Join(",", p.Iqama), "date,fajr,shuruq,dhuhr,asr,maghrib,isha" });
            return result.ToArray();
        }
    }
}
