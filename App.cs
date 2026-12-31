// Desktop card: next prayer and countdown; click to see the whole day.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace MawaqitWidget
{
    static class Program
    {
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

        [STAThread]
        static void Main()
        {
            bool first;
            using (new Mutex(true, "MawaqitWidget.SingleInstance", out first))
            {
                if (!first)
                {
                    MessageBox.Show("The app is already running (see its icon near the clock).\nالتطبيق يعمل بالفعل.", "Salat Widget");
                    return;
                }
                try { SetProcessDPIAware(); } catch { }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new Widget());
            }
        }
    }

    static class L
    {
        public static bool En;
        public static string T(string ar, string en) { return En ? en : ar; }
        public static string Prayer(string name)
        {
            if (En) return name;
            return new[] { "الفجر", "الظهر", "العصر", "المغرب", "العشاء" }[Array.IndexOf(Mosque.Names, name)];
        }
    }

    static class Fonts
    {
        static readonly PrivateFontCollection Collection = new PrivateFontCollection();

        static Fonts()
        {
            try
            {
                var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MawaqitWidget");
                Directory.CreateDirectory(folder);
                foreach (var name in new[] { "NotoKufiArabic-Regular.ttf", "NotoKufiArabic-Bold.ttf" })
                {
                    var path = Path.Combine(folder, name);
                    if (!File.Exists(path))
                        using (var s = typeof(Fonts).Assembly.GetManifestResourceStream(name))
                        using (var f = File.Create(path)) s.CopyTo(f);
                    Collection.AddFontFile(path);
                }
            }
            catch { } // Segoe UI is used instead
        }

        public static Font Arabic(float px, bool bold)
        {
            var style = bold ? FontStyle.Bold : FontStyle.Regular;
            if (Collection.Families.Length == 0) return new Font("Segoe UI", px, style, GraphicsUnit.Pixel);
            return new Font(Collection.Families[0], px, style, GraphicsUnit.Pixel);
        }

        // Noto Kufi for Arabic, Segoe UI for English.
        public static Font Ui(float px, bool bold)
        {
            if (L.En) return new Font("Segoe UI", px, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
            return Arabic(px, bold);
        }

        public static Font Digits(float px)
        {
            return new Font("Arial", px, FontStyle.Bold, GraphicsUnit.Pixel);
        }
    }

    // All drawing is done in 96-dpi units; the caller applies the screen scale.
    static class Card
    {
        public const int Width = 340, CompactHeight = 176, FullHeight = 500;

        static readonly Color Back = Color.FromArgb(36, 7, 47);
        static readonly Color Accent = Color.FromArgb(62, 3, 115);
        static readonly Color Soft = Color.FromArgb(190, 170, 215);
        static readonly string[] Days = { "الأحد", "الاثنين", "الثلاثاء", "الأربعاء", "الخميس", "الجمعة", "السبت" };
        static readonly string[] Months = { "جانفي", "فيفري", "مارس", "أفريل", "ماي", "جوان", "جويلية", "أوت", "سبتمبر", "أكتوبر", "نوفمبر", "ديسمبر" };
        static readonly string[] HijriMonths = { "محرم", "صفر", "ربيع الأول", "ربيع الآخر", "جمادى الأولى", "جمادى الآخرة", "رجب", "شعبان", "رمضان", "شوال", "ذو القعدة", "ذو الحجة" };
        static readonly string[] HijriEn = { "Muharram", "Safar", "Rabi al-Awwal", "Rabi al-Thani", "Jumada al-Ula", "Jumada al-Akhira", "Rajab", "Shaban", "Ramadan", "Shawwal", "Dhu al-Qadah", "Dhu al-Hijjah" };

        public static bool IqamaCountdown; // optional setting

        // What the countdown is aimed at: the coming iqama, or else the next prayer.
        static bool Target(Mosque mosque, DateTime now, out Prayer prayer, out DateTime at)
        {
            if (IqamaCountdown)
            {
                prayer = mosque.AwaitingIqama(now, out at);
                if (prayer != null) return true;
            }
            prayer = mosque.Next(now);
            at = prayer == null ? DateTime.MinValue : prayer.At;
            return false;
        }

        static string Remaining(DateTime at, DateTime now)
        {
            var left = TimeSpan.FromSeconds(Math.Ceiling((at - now).TotalSeconds));
            return string.Format("{0:00}:{1:00}:{2:00}", (int)left.TotalHours, left.Minutes, left.Seconds);
        }

        public static string Hijri(DateTime date, int adjustment)
        {
            var cal = new UmAlQuraCalendar();
            var d = date.AddDays(adjustment);
            return cal.GetDayOfMonth(d) + " " + (L.En ? HijriEn : HijriMonths)[cal.GetMonth(d) - 1] + " " + cal.GetYear(d);
        }

        public static void Draw(Graphics g, Mosque mosque, DateTime now, string status, int height)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.Clear(Back);
            if (mosque == null)
            {
                Text(g, L.T("مواقيت الصلاة", "Prayer times"), Fonts.Ui(20, true), Color.White, 0, 40, Width, 40, !L.En);
                Text(g, status, Fonts.Ui(13, false), Soft, 10, 90, Width - 20, 70, !L.En);
                return;
            }

            Text(g, mosque.Name, Fonts.Ui(17, true), Color.White, 36, 8, Width - 72, 34, true);

            var next = mosque.Next(now);
            using (var b = new SolidBrush(Accent)) Round(g, b, 20, 48, Width - 40, 116, 14);
            Prayer aim;
            DateTime at;
            bool iqama = Target(mosque, now, out aim, out at);
            if (aim != null)
            {
                var title = iqama ? (L.En ? aim.Name + " iqama in" : "إقامة " + L.Prayer(aim.Name) + " بعد")
                                  : (L.En ? aim.Name + " in" : L.Prayer(aim.Name) + " بعد");
                Text(g, title, Fonts.Ui(14, false), Soft, 20, 52, Width - 40, 28, !L.En);
                Text(g, Remaining(at, now), Fonts.Digits(40), Color.White, 20, 80, Width - 40, 48, false);
                Text(g, iqama ? at.ToString("HH:mm") : Clock(aim), Fonts.Digits(19), Soft, 20, 132, Width - 40, 24, false);
            }
            else Text(g, status, Fonts.Ui(13, false), Color.White, 30, 70, Width - 60, 76, !L.En);
            if (height <= CompactHeight) return;

            var day = mosque.GetDay(now);
            var date = L.En ? now.ToString("d MMMM yyyy", CultureInfo.InvariantCulture) : now.Day + " " + Months[now.Month - 1] + " " + now.Year;
            var weekday = L.En ? now.DayOfWeek + ", " : Days[(int)now.DayOfWeek] + " ";
            Text(g, weekday + Hijri(now, mosque.HijriAdjustment), Fonts.Ui(12, false), Color.White, 0, 170, Width, 24, !L.En);
            Text(g, date, Fonts.Ui(12, false), Soft, 0, 192, Width, 24, !L.En);
            if (day == null)
            {
                Text(g, L.T("لا توجد أوقات لهذا اليوم", "No times for today"), Fonts.Ui(14, false), Color.White, 0, 260, Width, 40, !L.En);
                return;
            }

            int y = 222;
            for (int i = 0; i < 5; i++, y += 40)
            {
                var p = day.Prayers[i];
                if (next != null && p.At == next.At)
                    using (var b = new SolidBrush(Accent)) g.FillRectangle(b, 0, y, Width, 40);
                // Name on the reading side, adhan in the middle, iqama delay opposite.
                Text(g, L.Prayer(p.Name), Fonts.Ui(16, false), Color.White, L.En ? 10 : 230, y, 100, 40, !L.En);
                Text(g, p.At.ToString("HH:mm"), Fonts.Digits(22), Color.White, 100, y, 140, 40, false);
                Text(g, Delay(p), Fonts.Digits(12), Soft, L.En ? 262 : 8, y, 70, 40, false);
            }
            int jx = L.En ? 10 : 180, sx = L.En ? 180 : 10;
            Text(g, L.T("الجمعة", "Jumua"), Fonts.Ui(13, false), Color.White, jx, 426, 150, 28, !L.En);
            Text(g, mosque.Jumua.Length > 0 ? mosque.Jumua : "-", Fonts.Digits(mosque.Jumua.Length > 5 ? 14 : 22), Color.White, jx, 456, 150, 30, false);
            Text(g, L.T("الشروق", "Shuruq"), Fonts.Ui(13, false), Color.White, sx, 426, 150, 28, !L.En);
            Text(g, day.Shuruq ?? "-", Fonts.Digits(22), Color.White, sx, 456, 150, 30, false);
        }

        static string Clock(Prayer p) { return (p.Approximate ? "≈ " : "") + p.At.ToString("HH:mm"); }

        public static void DrawStrip(Graphics g, Mosque mosque, DateTime now, float width, float height)
        {
            Prayer next = null;
            DateTime at = now;
            bool iqama = mosque != null && Target(mosque, now, out next, out at);
            int h = (int)height, w = (int)width;
            if (next == null) { Text(g, L.T("مواقيت الصلاة", "Prayer times"), Fonts.Ui(12, true), Color.White, 0, 0, w, h, !L.En); return; }
            var label = iqama ? L.T("الإقامة", "Iqama") : L.Prayer(next.Name);
            Text(g, label, Fonts.Ui(12, true), Color.White, L.En ? 2 : w - 74, 0, 72, h, !L.En);
            Text(g, iqama ? at.ToString("HH:mm") : Clock(next), Fonts.Digits(13), Soft, L.En ? 74 : w - 136, 0, 62, h, false);
            Text(g, Remaining(at, now), Fonts.Digits(18), Color.White, L.En ? w - 104 : 4, 0, 100, h, false);
        }

        static string Delay(Prayer p)
        {
            TimeSpan t;
            if (!Mosque.TryTime(p.Iqama, out t)) return "";
            var minutes = (int)(t - p.At.TimeOfDay).TotalMinutes;
            if (minutes < 0) minutes += 1440;
            return "+" + minutes;
        }

        static void Text(Graphics g, string text, Font font, Color color, int x, int y, int w, int h, bool rightToLeft)
        {
            using (font)
            using (var brush = new SolidBrush(color))
            using (var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter })
            {
                if (rightToLeft) format.FormatFlags |= StringFormatFlags.DirectionRightToLeft;
                g.DrawString(text, font, brush, new RectangleF(x, y, w, h), format);
            }
        }

        static void Round(Graphics g, Brush brush, int x, int y, int w, int h, int r)
        {
            using (var path = new GraphicsPath())
            {
                int d = r * 2;
                path.AddArc(x, y, d, d, 180, 90);
                path.AddArc(x + w - d, y, d, d, 270, 90);
                path.AddArc(x + w - d, y + h - d, d, d, 0, 90);
                path.AddArc(x, y + h - d, d, d, 90, 90);
                path.CloseFigure();
                g.FillPath(brush, path);
            }
        }
    }

}
