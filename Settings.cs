// Settings window.
using System;
using System.Drawing;
using System.Windows.Forms;

namespace MawaqitWidget
{
    class SettingsForm : Form
    {
        static readonly Color Back = Color.FromArgb(36, 7, 47);
        static readonly Color Accent = Color.FromArgb(62, 3, 115);
        static readonly Color Soft = Color.FromArgb(190, 170, 215);
        readonly float scale;
        readonly Widget app;
        readonly Panel page = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 500 };
        readonly Label mosqueName;
        readonly TextBox link, words;
        readonly ComboBox favorites;
        string shown = "", listed = "";
        bool filling;
        int y = 8, col;

        int S(int v) { return (int)Math.Round(v * scale); }

        public SettingsForm(Widget app, float scale)
        {
            this.app = app;
            this.scale = scale;
            Text = L.T("الإعدادات", "Settings");
            BackColor = Back;
            ForeColor = Color.White;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.CenterScreen;
            var work = Screen.PrimaryScreen.WorkingArea;
            int width = S(820), wanted = S(520), room = work.Height - S(50);
            if (wanted > room) width += SystemInformation.VerticalScrollBarWidth;
            ClientSize = new Size(Math.Min(width, work.Width - S(20)), Math.Min(wanted, room));
            Controls.Add(page);

            Button("English", 20, 90, delegate { app.SetLanguage(true); });
            Button("العربية", 116, 90, delegate { app.SetLanguage(false); });
            Button(L.T("شرح الاستعمال", "Tutorial"), 640, 160, delegate { app.OpenHelp(); });
            y += 40;
            // Arabic reads right to left, so its first column is on the right.
            int first = L.En ? 0 : 400, second = L.En ? 400 : 0, top = y;
            col = first;

            Heading(L.T("المسجد", "Mosque"));
            mosqueName = Caption("", 14, true, Color.White, 30);
            Caption(L.T("اكتب اسم المسجد والمدينة", "Mosque name and city"), 10, false, Soft, 22);
            words = Box("");
            y += 30;
            Button(L.T("ابحث في غوغل", "Search Google"), 20, 380, delegate
            {
                var q = ("site:mawaqit.net " + words.Text).Trim();
                Widget.Open("https://www.google.com/search?q=" + Uri.EscapeDataString(q));
            });
            y += 38;
            Caption(L.T("ثم الصق رابط صفحة المسجد هنا", "Then paste the mosque's page link here"), 10, false, Soft, 22);
            link = Box(app.Link);
            y += 30;
            Button(L.T("حفظ الرابط", "Save link"), 20, 380, delegate { if (app.SetMosque(link.Text)) link.Text = app.Link; });
            y += 40;

            Caption(L.T("المفضلة", "Favorites"), 10, false, Soft, 22);
            favorites = new ComboBox
            {
                Left = S(col + 20), Top = S(y), Width = S(380), DropDownStyle = ComboBoxStyle.DropDownList,
                Font = new Font("Segoe UI", S(13), GraphicsUnit.Pixel)
            };
            favorites.SelectedIndexChanged += delegate
            {
                if (!filling && favorites.SelectedIndex >= 0) app.UseFavorite(app.Favorites[favorites.SelectedIndex]);
            };
            page.Controls.Add(favorites);
            y += 32;
            Button(L.T("أضف إلى المفضلة", "Add favorite"), 214, 186, delegate { app.AddFavorite(); });
            Button(L.T("حذف من المفضلة", "Remove favorite"), 20, 186, delegate { app.RemoveFavorite(app.Slug); });
            y += 42;

            Heading(L.T("المواقيت", "Times"));
            Button(L.T("تحديث الآن", "Refresh now"), 214, 186, delegate { app.RefreshNow(); });
            Button(L.T("تعديل الجدول يدويا", "Edit timetable"), 20, 186, delegate { app.EditTimetable(); });
            col = second;
            y = top;

            Heading(L.T("العرض", "Display"));
            Check(L.T("ودجت سطح المكتب", "Desktop widget"), app.ShowDesktop, v => app.ShowDesktop = v);
            Check(L.T("العد التنازلي على شريط المهام", "Countdown on the taskbar"), app.ShowTaskbar, v => app.ShowTaskbar = v);
            Check(L.T("إبقاء الودجت فوق النوافذ", "Keep widget above windows"), app.OnTop, v => app.OnTop = v);
            Check(L.T("التشغيل مع بدء ويندوز", "Start with Windows"), app.Startup, v => app.Startup = v);
            y += 4;

            Heading(L.T("التنبيهات", "Alerts"));
            Check(L.T("إشعار عند دخول وقت الصلاة", "Notification at prayer time"), app.Notify, v => app.Notify = v);
            Check(L.T("تشغيل صوت عند دخول وقت الصلاة", "Sound at prayer time"), app.Sound, v => app.Sound = v);
            Button(L.T("اختيار ملف الأذان", "Choose adhan file"), 214, 186, delegate { app.ChooseSound(); });
            Button(L.T("إيقاف الصوت", "Stop sound"), 20, 186, delegate { app.StopSound(); });
            y += 40;
            Check(L.T("تذكير قبل وقت الصلاة", "Reminder before each prayer"), app.Remind_, v => app.Remind_ = v);
            Minutes(L.T("كم دقيقة قبل الصلاة", "Minutes before prayer"), new[] { 5, 10, 15, 20, 30 }, app.RemindMinutes, v => app.RemindMinutes = v);
            Check(L.T("تذكير بصلاة الجمعة", "Friday (Jumua) reminder"), app.Friday, v => app.Friday = v);
            Minutes(L.T("كم دقيقة قبل الجمعة", "Minutes before Jumua"), new[] { 15, 30, 45, 60, 90 }, app.FridayMinutes, v => app.FridayMinutes = v);
            Check(L.T("العد التنازلي للإقامة بعد الأذان", "Iqama countdown after the adhan"), app.IqamaCountdown, v => app.IqamaCountdown = v);
            Check(L.T("لا صوت أثناء ملء الشاشة أو العرض", "No sound in full screen or presentations"), app.QuietFullScreen, v => app.QuietFullScreen = v);
            y += 4;

            timer.Tick += delegate { Sync(); };
            timer.Start();
            Sync();
        }

        // Keeps the name and favorites current.
        void Sync()
        {
            var name = app.Mosque != null && app.Mosque.Name.Length > 0 ? app.Mosque.Name : app.Status;
            if (mosqueName.Text != name) mosqueName.Text = name;
            if (shown != app.Slug) { shown = app.Slug; link.Text = app.Link; }
            var names = app.Favorites.ConvertAll(s => app.NameOf(s));
            var key = string.Join("|", names.ToArray()) + "|" + app.Slug;
            if (key == listed || favorites.DroppedDown) return;
            listed = key;
            filling = true;
            favorites.Items.Clear();
            favorites.Items.AddRange(names.ToArray());
            favorites.SelectedIndex = app.Favorites.IndexOf(app.Slug);
            filling = false;
        }

        // Coming back from the browser: use a copied mosque link.
        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            try
            {
                var text = Clipboard.ContainsText() ? Clipboard.GetText().Trim() : "";
                if (text.StartsWith("https://mawaqit.net/") && text != app.Link && MawaqitSite.SlugFrom(text) != null) link.Text = text;
            }
            catch { }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            timer.Dispose();
            base.OnFormClosed(e);
        }

        TextBox Box(string text)
        {
            var box = new TextBox
            {
                Left = S(col + 20), Top = S(y), Width = S(380), Text = text, BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Segoe UI", S(13), GraphicsUnit.Pixel)
            };
            page.Controls.Add(box);
            return box;
        }

        void Heading(string text)
        {
            Caption(text, 13, true, Soft, 26);
            page.Controls.Add(new Panel { Left = S(col + 20), Top = S(y), Width = S(380), Height = 1, BackColor = Accent });
            y += 6;
        }

        Label Caption(string text, int size, bool bold, Color color, int height)
        {
            var label = new Label
            {
                Left = S(col + 20), Top = S(y), Width = S(380), Height = S(height), Text = text, ForeColor = color,
                Font = Fonts.Ui(S(size + (L.En ? 2 : 0)), bold), UseCompatibleTextRendering = true,
                TextAlign = L.En ? ContentAlignment.MiddleLeft : ContentAlignment.MiddleRight
            };
            page.Controls.Add(label);
            y += height;
            return label;
        }

        void Minutes(string text, int[] choices, int value, Action<int> changed)
        {
            var box = new ComboBox
            {
                Left = S(col + (L.En ? 300 : 20)), Top = S(y), Width = S(100), DropDownStyle = ComboBoxStyle.DropDownList,
                Font = new Font("Segoe UI", S(12), GraphicsUnit.Pixel)
            };
            foreach (var c in choices) box.Items.Add(c);
            box.SelectedIndex = Math.Max(0, Array.IndexOf(choices, value));
            box.SelectedIndexChanged += delegate { changed(choices[box.SelectedIndex]); };
            page.Controls.Add(box);
            page.Controls.Add(new Label
            {
                Left = S(col + (L.En ? 20 : 130)), Top = S(y), Width = S(270), Height = S(26), Text = text, ForeColor = Soft,
                Font = Fonts.Ui(S(L.En ? 12 : 10), false), UseCompatibleTextRendering = true,
                TextAlign = L.En ? ContentAlignment.MiddleLeft : ContentAlignment.MiddleRight
            });
            y += 28;
        }

        void Check(string text, bool value, Action<bool> changed)
        {
            var align = L.En ? ContentAlignment.MiddleLeft : ContentAlignment.MiddleRight;
            var box = new CheckBox
            {
                Left = S(col + 20), Top = S(y), Width = S(380), Height = S(26), Text = text, Checked = value,
                Font = Fonts.Ui(S(L.En ? 13 : 11), false), UseCompatibleTextRendering = true, CheckAlign = align, TextAlign = align
            };
            box.CheckedChanged += delegate { changed(box.Checked); };
            page.Controls.Add(box);
            y += 26;
        }

        void Button(string text, int left, int width, Action click)
        {
            var button = new Button
            {
                Left = S(col + left), Top = S(y), Width = S(width), Height = S(32), Text = text, BackColor = Accent, ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat, Font = Fonts.Ui(S(L.En ? 12 : 11), false), UseCompatibleTextRendering = true
            };
            button.FlatAppearance.BorderSize = 0;
            button.Click += delegate { click(); };
            page.Controls.Add(button);
        }
    }
}
