// Day window (with its X button) and the help window.
using System;
using System.Drawing;
using System.Windows.Forms;

namespace MawaqitWidget
{
    class DayWindow : Form
    {
        readonly Widget app;
        readonly float scale;
        public const int FullHeight = Card.FullHeight + 48; // card plus the settings button

        public DayWindow(Widget app, float scale)
        {
            this.app = app;
            this.scale = scale;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            DoubleBuffered = true;
            ClientSize = new Size(S(Card.Width), S(FullHeight));

            var settings = new Button
            {
                Text = L.T("الإعدادات", "Settings"), Left = S(20), Top = S(Card.FullHeight), Width = S(Card.Width - 40), Height = S(36),
                FlatStyle = FlatStyle.Flat, ForeColor = Color.White, BackColor = Color.FromArgb(62, 3, 115), Cursor = Cursors.Hand,
                TabStop = false, Font = Fonts.Ui(S(13), false), UseCompatibleTextRendering = true
            };
            settings.FlatAppearance.BorderSize = 0;
            settings.Click += delegate { Close(); app.OpenSettings(); }; // close first: this window stays on top
            Controls.Add(settings);

            Corner("✕", L.En ? Card.Width - 34 : 6, 8, delegate { Close(); });
            if (app.Favorites.Count > 1)
            {
                Corner("‹", 8, 176, delegate { app.Cycle(-1); });
                Corner("›", Card.Width - 36, 176, delegate { app.Cycle(1); });
            }
        }

        int S(float v) { return (int)Math.Round(v * scale); }

        void Corner(string text, int x, int y, Action click)
        {
            var b = new Button
            {
                Text = text, Left = S(x), Top = S(y), Width = S(28), Height = S(28), FlatStyle = FlatStyle.Flat,
                ForeColor = Color.White, BackColor = Color.FromArgb(62, 3, 115), Cursor = Cursors.Hand, TabStop = false,
                Font = new Font("Segoe UI", S(14), GraphicsUnit.Pixel), Padding = new Padding(0)
            };
            b.FlatAppearance.BorderSize = 0;
            b.Click += delegate { click(); };
            Controls.Add(b);
        }

        // Escape also closes it.
        protected override bool ProcessCmdKey(ref Message msg, Keys key)
        {
            if (key == Keys.Escape) { Close(); return true; }
            return base.ProcessCmdKey(ref msg, key);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.ScaleTransform(scale, scale);
            app.DrawCard(e.Graphics, Card.FullHeight);
        }
    }

    class HelpForm : Form
    {
        readonly float scale;
        readonly Panel page = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        int y = 12;

        int S(int v) { return (int)Math.Round(v * scale); }

        public HelpForm(float scale)
        {
            this.scale = scale;
            Text = L.T("شرح الاستعمال", "Tutorial");
            BackColor = Color.FromArgb(36, 7, 47);
            ForeColor = Color.White;
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(S(760), Math.Min(S(680), Screen.PrimaryScreen.WorkingArea.Height - S(60)));
            Controls.Add(page);
            var lang = L.En ? "en" : "ar";

            Title(L.T("١. اختيار المسجد", "1. Choose your mosque"));
            Body(L.T("انقر على أيقونة التطبيق بجانب الساعة ثم اضغط زر «الإعدادات» أسفل النافذة. اكتب اسم المسجد والمدينة ثم اضغط «ابحث في غوغل».",
                     "Click the app icon near the clock, then press Settings at the bottom of the window. Type the mosque name and city, then press Search Google."));
            Body(L.T("في نتائج البحث افتح صفحة مسجدك، وانسخ رابطها من شريط العنوان. مثال:",
                     "In the results open your mosque's page and copy its address. Example:"));
            Body("https://mawaqit.net/ar/m/jamii-lrihab-aryana-2083-tunisia");
            Body(L.T("ارجع إلى الإعدادات: يظهر الرابط المنسوخ في الخانة تلقائيا. اضغط «حفظ الرابط» وانتظر قليلا.",
                     "Return to Settings: the copied link fills the box by itself. Press Save link and wait a moment."));
            Picture("settings-" + lang);
            Title(L.T("٢. المساجد المفضلة", "2. Favorite mosques"));
            Body(L.T("اضغط «أضف إلى المفضلة» لحفظ المسجد الحالي. بدّل بين المساجد من القائمة، أو من قائمة الأيقونة، أو بالسهمين في نافذة المواقيت.",
                     "Press Add favorite to keep the current mosque. Switch from the list, from the tray menu, or with the arrows in the times window."));
            Title(L.T("٣. مواقيت اليوم", "3. Today's times"));
            Body(L.T("انقر على أيقونة التطبيق أو على العداد في شريط المهام. أغلق النافذة بزر ✕.",
                     "Click the app icon or the taskbar countdown. Close the window with its ✕ button."));
            Picture("day-" + lang);
            Title(L.T("٤. الودجت والعداد", "4. Widget and countdown"));
            Body(L.T("فعّل ودجت سطح المكتب أو عداد شريط المهام أو كليهما. اسحب أيا منهما إلى المكان المناسب. النقر على الودجت يفتح ويطوي مواقيت اليوم.",
                     "Turn on the desktop widget, the taskbar countdown, or both. Drag either where you like. Clicking the widget opens and folds the day's times."));
            Picture("strip-" + lang);
            Title(L.T("٥. التنبيهات والمواقيت", "5. Alerts and times"));
            Body(L.T("يمكن تفعيل إشعار أو صوت عند دخول الوقت، واختيار ملف أذان بصيغة WAV. تُحدّث المواقيت مرة في اليوم، ويمكن كتابتها يدويا عند انقطاع الإنترنت.",
                     "You can turn on a notification or a sound at prayer time and pick your own WAV adhan. Times refresh once a day; you can also type them when offline."));
            Body(L.T("خيارات إضافية: تذكير قبل الصلاة، وتذكير بالجمعة، وعد تنازلي للإقامة، وكتم الصوت أثناء ملء الشاشة. ومن قائمة الأيقونة يمكن كتم الصوت لمدة ساعة.",
                     "Extra options: a reminder before each prayer, a Friday reminder, an iqama countdown, and no sound in full screen. The tray menu can also mute sounds for an hour."));
        }

        void Title(string text) { Add(text, 15, true, Color.FromArgb(190, 170, 215)); }
        void Body(string text) { Add(text, 11, false, Color.White); }

        void Add(string text, int size, bool bold, Color color)
        {
            var label = new Label
            {
                Left = S(16), Top = S(y), Width = S(708), Text = text, ForeColor = color, UseCompatibleTextRendering = true,
                Font = Fonts.Ui(S(size + 1), bold), TextAlign = L.En ? ContentAlignment.TopLeft : ContentAlignment.TopRight
            };
            using (var g = CreateGraphics())
                label.Height = (int)Math.Ceiling(g.MeasureString(text, label.Font, label.Width).Height * 1.15) + S(4);
            page.Controls.Add(label);
            y += (int)(label.Height / scale) + 6;
        }

        void Picture(string name)
        {
            using (var s = typeof(HelpForm).Assembly.GetManifestResourceStream("help-" + name + ".png"))
            {
                if (s == null) return;
                var image = new Bitmap(Image.FromStream(s));
                int width = Math.Min(image.Width, 708), h = image.Height * width / image.Width;
                page.Controls.Add(new PictureBox { Image = image, SizeMode = PictureBoxSizeMode.Zoom, Left = S(16 + (708 - width) / 2), Top = S(y), Width = S(width), Height = S(h) });
                y += h + 14;
            }
        }
    }
}
