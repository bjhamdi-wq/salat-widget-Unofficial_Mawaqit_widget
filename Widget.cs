// The application: desktop widget, tray icon, favorites and daily refresh.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace MawaqitWidget
{
    class Widget : Form
    {
        [DllImport("user32.dll")] static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] static extern IntPtr SetWindowLong64(IntPtr h, int index, IntPtr value);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongW")] static extern int SetWindowLong32(IntPtr h, int index, int value);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attribute, ref int value, int size);

        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MawaqitWidget");

        readonly System.Windows.Forms.Timer clock = new System.Windows.Forms.Timer { Interval = 250 };
        readonly System.Windows.Forms.Timer slide = new System.Windows.Forms.Timer { Interval = 15 };
        readonly NotifyIcon tray = new NotifyIcon();
        readonly ContextMenuStrip menu = new ContextMenuStrip();
        readonly System.Media.SoundPlayer player = new System.Media.SoundPlayer();
        readonly Dictionary<string, DateTime> lastSuccess = new Dictionary<string, DateTime>();
        readonly Dictionary<string, DateTime> lastTry = new Dictionary<string, DateTime>();
        public readonly List<string> Favorites = new List<string>();

        bool onTop, showCard = true, showStrip, notify, sound, started, busy, failed, expanded, dragging, moved;
        SettingsForm settings;
        HelpForm help;
        DayWindow dayWindow;
        TaskbarStrip strip;
        bool remind, friday, quietFullScreen;
        int remindMinutes = 10, fridayMinutes = 30;
        DateTime remindedFor, fridayDone, mutedUntil;
        int stripLeft = -1;
        Prayer pending;
        Mosque mosque;
        string slug = "";
        DateTime loaded;
        float scale = 1, height = Card.CompactHeight;
        Point grab, origin, home = new Point(int.MinValue, 0);

        public Widget()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            DoubleBuffered = true;
            Cursor = Cursors.Hand;
            using (var g = CreateGraphics()) scale = g.DpiX / 96f;
            LoadSettings();
            LoadExtras();

            var work = Screen.PrimaryScreen.WorkingArea;
            if (home.X == int.MinValue || !work.Contains(home.X + 20, home.Y + 20))
                home = new Point(work.Right - S(Card.Width) - S(24), work.Top + S(24));
            Resize_();

            using (var stream = typeof(Widget).Assembly.GetManifestResourceStream("app.ico"))
                Icon = new Icon(stream, SystemInformation.SmallIconSize);
            ContextMenuStrip = menu;
            tray.Icon = Icon;
            tray.Text = "Salat Widget";
            tray.ContextMenuStrip = menu;
            tray.Visible = true;
            tray.MouseClick += delegate(object o, MouseEventArgs e) { if (e.Button == MouseButtons.Left) OpenDay(); };
            BuildMenu();

            clock.Tick += delegate
            {
                LoadTimetable();
                Refresh_(false);
                Announce();
                UpdateStrip();
                var next = mosque == null ? null : mosque.Next(DateTime.Now);
                var tip = next == null ? "Salat Widget" : L.Prayer(next.Name) + " " + next.At.ToString("HH:mm");
                if (tray.Text != tip) tray.Text = tip;
                if (Visible) Invalidate();
                if (dayWindow != null && !dayWindow.IsDisposed) dayWindow.Invalidate();
            };
            slide.Tick += delegate
            {
                float target = expanded ? Card.FullHeight : Card.CompactHeight;
                height += (target - height) * 0.28f;
                if (Math.Abs(target - height) < 1) { height = target; slide.Stop(); }
                Resize_();
            };
        }

        void BuildMenu()
        {
            menu.Items.Clear();
            menu.RightToLeft = L.En ? RightToLeft.No : RightToLeft.Yes;
            menu.Items.Add(L.T("مواقيت اليوم", "Today's times"), null, delegate { OpenDay(); });
            if (Favorites.Count > 0)
            {
                var list = new ToolStripMenuItem(L.T("المساجد المفضلة", "Favorite mosques"));
                foreach (var favorite in Favorites)
                {
                    var wanted = favorite;
                    var item = new ToolStripMenuItem(NameOf(wanted)) { Checked = wanted == slug };
                    item.Click += delegate { Select_(wanted); };
                    list.DropDownItems.Add(item);
                }
                menu.Items.Add(list);
                menu.Items.Add(L.T("المسجد التالي", "Next favorite"), null, delegate { Cycle(1); });
            }
            menu.Items.Add(L.T("الإعدادات", "Settings"), null, delegate { OpenSettings(); });
            menu.Items.Add(L.T("شرح الاستعمال", "Tutorial"), null, delegate { OpenHelp(); });
            menu.Items.Add(L.T("إيقاف الصوت", "Stop sound"), null, delegate { player.Stop(); });
            var mute = new ToolStripMenuItem(L.T("كتم الصوت لمدة ساعة", "Mute sounds for 1 hour"));
            mute.Click += delegate
            {
                mutedUntil = DateTime.Now < mutedUntil ? DateTime.MinValue : DateTime.Now.AddHours(1);
                if (Quiet()) player.Stop();
            };
            menu.Opening += delegate { mute.Checked = DateTime.Now < mutedUntil; };
            menu.Items.Add(mute);
            menu.Items.Add(L.T("خروج", "Exit"), null, delegate { tray.Visible = false; Application.Exit(); });
        }

        protected override CreateParams CreateParams
        {
            get { var p = base.CreateParams; p.ExStyle |= 0x80; return p; } // hidden from Alt+Tab
        }

        int S(float v) { return (int)Math.Round(v * scale); }

        // Grows downwards, but moves up when there is no room below.
        void Resize_()
        {
            var size = new Size(S(Card.Width), S(height));
            var work = Screen.FromPoint(home).WorkingArea;
            Bounds = new Rectangle(home.X, Math.Max(work.Top, Math.Min(home.Y, work.Bottom - size.Height)), size.Width, size.Height);
            Invalidate();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try { int round = 2; DwmSetWindowAttribute(Handle, 33, ref round, 4); } catch { } // Windows 11 corners
        }

        // Runs once at startup, also when the desktop widget is switched off.
        protected override void SetVisibleCore(bool value)
        {
            if (!started)
            {
                started = true;
                if (!IsHandleCreated) CreateHandle();
                value = showCard;
                clock.Start();
                BeginInvoke((Action)delegate
                {
                    if (showCard) ApplyLayer();
                    if (slug.Length == 0) OpenSettings(); // first start: nothing is chosen for the user
                });
            }
            base.SetVisibleCore(value);
        }

        void ShowCard()
        {
            slide.Stop();
            expanded = false;
            height = Card.CompactHeight;
            if (!showCard) { Hide(); return; }
            Resize_();
            Show();
            ApplyLayer();
        }

        // "On the desktop": owned by the desktop window and kept behind other apps.
        void ApplyLayer()
        {
            var owner = onTop ? IntPtr.Zero : FindWindow("Progman", null);
            if (IntPtr.Size == 8) SetWindowLong64(Handle, -8, owner);
            else SetWindowLong32(Handle, -8, owner.ToInt32());
            SetWindowPos(Handle, new IntPtr(onTop ? -1 : -2), 0, 0, 0, 0, 0x13);
            if (!onTop) SendToDesktop();
        }

        void SendToDesktop() { SetWindowPos(Handle, new IntPtr(1), 0, 0, 0, 0, 0x13); }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            if (!onTop && !menu.Visible) SendToDesktop();
        }

        public string Status
        {
            get
            {
                if (slug.Length == 0) return L.T("اختر مسجدك من الإعدادات", "Choose your mosque in Settings");
                if (failed) return L.T("تعذر تحميل المواقيت", "Could not load the times");
                return L.T("جار التحميل...", "Loading...");
            }
        }

        public Mosque Mosque { get { return mosque; } }

        public void DrawCard(Graphics g, int h) { Card.Draw(g, mosque, DateTime.Now, Status, h); }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.ScaleTransform(scale, scale);
            DrawCard(e.Graphics, (int)Math.Ceiling(height));
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            dragging = true;
            moved = false;
            grab = Cursor.Position;
            origin = Location;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (!dragging) return;
            int dx = Cursor.Position.X - grab.X, dy = Cursor.Position.Y - grab.Y;
            if (Math.Abs(dx) + Math.Abs(dy) > 5) moved = true;
            if (moved) { home = new Point(origin.X + dx, origin.Y + dy); Location = home; }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || !dragging) return;
            dragging = false;
            if (moved) { home = Location; Save(); }
            else if (mosque != null) { expanded = !expanded; slide.Start(); }
            else OpenSettings();
        }

        // The full day, just above the taskbar countdown. Closed only with its X.
        public void OpenDay()
        {
            if (dayWindow == null || dayWindow.IsDisposed)
            {
                var work = Screen.PrimaryScreen.WorkingArea;
                float s = Math.Min(scale, (work.Height - 12f) / DayWindow.FullHeight);
                dayWindow = new DayWindow(this, s) { Icon = Icon };
                int x = work.Right - dayWindow.Width - S(12), y = work.Bottom - dayWindow.Height - S(6);
                if (showStrip && strip != null && strip.Visible)
                {
                    x = strip.Left + strip.Width / 2 - dayWindow.Width / 2;
                    y = Math.Min(y, strip.Top - dayWindow.Height - S(6));
                }
                dayWindow.Location = new Point(Math.Max(work.Left, Math.Min(x, work.Right - dayWindow.Width)), Math.Max(work.Top, y));
            }
            dayWindow.Show();
            dayWindow.Activate();
        }

        void UpdateStrip()
        {
            if (!showStrip) { if (strip != null) strip.Hide(); return; }
            if (strip == null)
            {
                strip = new TaskbarStrip(scale) { Position = stripLeft, ContextMenuStrip = menu };
                strip.Clicked = delegate { OpenDay(); };
                strip.Moved = delegate { stripLeft = strip.Position; Save(); };
            }
            if (!menu.Visible) strip.Update_(mosque);
        }

        // Fires once when the awaited prayer time arrives.
        void Announce()
        {
            var now = DateTime.Now;
            if (pending != null && now >= pending.At && now - pending.At < TimeSpan.FromMinutes(1) && !pending.Approximate)
            {
                if (notify)
                    tray.ShowBalloonTip(10000, "Salat Widget", L.Prayer(pending.Name) + "  " + pending.At.ToString("HH:mm"), ToolTipIcon.Info);
                if (sound && !Quiet())
                {
                    try
                    {
                        var file = Path.Combine(Folder, "adhan.wav");
                        if (File.Exists(file)) { player.SoundLocation = file; player.Play(); }
                        else System.Media.SystemSounds.Exclamation.Play();
                    }
                    catch { }
                }
            }
            pending = mosque == null ? null : mosque.Next(now);
            if (Quiet()) player.Stop();

            // Optional early reminder.
            if (remind && pending != null && !pending.Approximate && remindedFor != pending.At && now >= pending.At.AddMinutes(-remindMinutes))
            {
                remindedFor = pending.At;
                var left = (int)Math.Ceiling((pending.At - now).TotalMinutes);
                Remind(L.En ? pending.Name + " in " + left + " min" : L.Prayer(pending.Name) + " بعد " + left + " دقيقة");
            }

            // Optional Friday reminder, counted from the first Jumua time.
            TimeSpan t;
            if (friday && mosque != null && now.DayOfWeek == DayOfWeek.Friday && fridayDone != now.Date &&
                Mosque.TryTime(mosque.Jumua.Split('/')[0], out t))
            {
                var jumua = now.Date + t;
                if (now >= jumua.AddMinutes(-fridayMinutes) && now < jumua)
                {
                    fridayDone = now.Date;
                    Remind(L.T("صلاة الجمعة الساعة ", "Jumua prayer at ") + jumua.ToString("HH:mm"));
                }
            }
        }

        void Remind(string text)
        {
            tray.ShowBalloonTip(10000, "Salat Widget", text, ToolTipIcon.Info);
            if (sound && !Quiet()) System.Media.SystemSounds.Asterisk.Play();
        }

        // Muted by hand, or a full-screen app or presentation is running.
        bool Quiet()
        {
            if (DateTime.Now < mutedUntil) return true;
            if (!quietFullScreen) return false;
            try
            {
                int state;
                return SHQueryUserNotificationState(out state) == 0 && state >= 2 && state <= 4;
            }
            catch { return false; }
        }

        public bool Remind_ { get { return remind; } set { remind = value; remindedFor = DateTime.MinValue; SaveExtras(); } }
        public int RemindMinutes { get { return remindMinutes; } set { remindMinutes = value; SaveExtras(); } }
        public bool Friday { get { return friday; } set { friday = value; SaveExtras(); } }
        public int FridayMinutes { get { return fridayMinutes; } set { fridayMinutes = value; SaveExtras(); } }
        public bool QuietFullScreen { get { return quietFullScreen; } set { quietFullScreen = value; SaveExtras(); } }
        public bool IqamaCountdown { get { return Card.IqamaCountdown; } set { Card.IqamaCountdown = value; SaveExtras(); Invalidate(); } }

        void SaveExtras()
        {
            try
            {
                Directory.CreateDirectory(Folder);
                File.WriteAllLines(Path.Combine(Folder, "extras.txt"), new[] { remind ? "1" : "0", remindMinutes.ToString(), friday ? "1" : "0",
                    fridayMinutes.ToString(), quietFullScreen ? "1" : "0", Card.IqamaCountdown ? "1" : "0" });
            }
            catch { }
        }

        void LoadExtras()
        {
            try
            {
                var s = File.ReadAllLines(Path.Combine(Folder, "extras.txt"));
                remind = s[0] == "1";
                remindMinutes = int.Parse(s[1]);
                friday = s[2] == "1";
                fridayMinutes = int.Parse(s[3]);
                quietFullScreen = s[4] == "1";
                Card.IqamaCountdown = s[5] == "1";
            }
            catch { }
        }

        // ---------- mosques ----------

        static string TimetableOf(string mosqueSlug) { return Path.Combine(Folder, "timetable-" + mosqueSlug + ".csv"); }

        public string NameOf(string mosqueSlug)
        {
            try
            {
                foreach (var line in File.ReadAllLines(TimetableOf(mosqueSlug)))
                    if (line.StartsWith("name,") && line.Length > 5) return line.Substring(5);
            }
            catch { }
            return mosqueSlug;
        }

        public string Slug { get { return slug; } }
        public string Link { get { return slug.Length == 0 ? "" : "https://mawaqit.net/ar/m/" + slug; } }

        void Select_(string wanted)
        {
            slug = wanted;
            mosque = null;
            pending = null;
            failed = false;
            loaded = DateTime.MinValue;
            LoadTimetable();
            Save();
            BuildMenu();
            Refresh_(false);
            Invalidate();
        }

        public bool SetMosque(string input)
        {
            var s = input != null && input.Contains("mawaqit.net/") ? MawaqitSite.SlugFrom(input) : null;
            if (s == null)
            {
                MessageBox.Show(L.T("الرابط غير صحيح", "That is not a mawaqit.net mosque link."), "Salat Widget");
                return false;
            }
            Select_(s);
            Refresh_(true);
            return true;
        }

        public void AddFavorite()
        {
            if (slug.Length == 0 || Favorites.Contains(slug)) return;
            Favorites.Add(slug);
            SaveFavorites();
        }

        public void RemoveFavorite(string mosqueSlug)
        {
            Favorites.Remove(mosqueSlug);
            SaveFavorites();
        }

        public void UseFavorite(string mosqueSlug) { if (mosqueSlug != slug) Select_(mosqueSlug); }

        public void Cycle(int step)
        {
            if (Favorites.Count == 0) return;
            int i = Favorites.IndexOf(slug);
            i = i < 0 ? 0 : (i + step + Favorites.Count) % Favorites.Count;
            Select_(Favorites[i]);
        }

        void SaveFavorites()
        {
            try { Directory.CreateDirectory(Folder); File.WriteAllLines(Path.Combine(Folder, "favorites.txt"), Favorites.ToArray()); }
            catch { }
            BuildMenu();
        }

        // ---------- settings ----------

        public bool ShowDesktop { get { return showCard; } set { showCard = value; ShowCard(); Save(); } }
        public bool ShowTaskbar { get { return showStrip; } set { showStrip = value; UpdateStrip(); Save(); } }
        public bool OnTop { get { return onTop; } set { onTop = value; if (showCard) ApplyLayer(); Save(); } }
        public bool Startup { get { return StartsWithWindows(); } set { SetStartup(value); } }
        public bool Notify { get { return notify; } set { notify = value; Save(); } }
        public bool Sound { get { return sound; } set { sound = value; if (!value) player.Stop(); Save(); } }
        public void StopSound() { player.Stop(); }
        public void RefreshNow() { if (slug.Length > 0) Refresh_(true); }

        public void SetLanguage(bool english)
        {
            if (L.En == english) return;
            L.En = english;
            Save();
            BuildMenu();
            Invalidate();
            if (dayWindow != null) dayWindow.Close();
            if (help != null) help.Close();
            // Rebuild the settings window in the new language.
            BeginInvoke((Action)delegate { if (settings != null) settings.Close(); settings = null; OpenSettings(); });
        }

        public void ChooseSound()
        {
            using (var d = new OpenFileDialog { Filter = "WAV|*.wav" })
            {
                if (d.ShowDialog() != DialogResult.OK) return;
                try
                {
                    player.Stop();
                    Directory.CreateDirectory(Folder);
                    File.Copy(d.FileName, Path.Combine(Folder, "adhan.wav"), true);
                }
                catch (Exception ex) { MessageBox.Show(ex.Message, "Salat Widget"); }
            }
        }

        public static void Open(string url)
        {
            try { System.Diagnostics.Process.Start(url); }
            catch { MessageBox.Show(url, "Salat Widget"); }
        }

        public void OpenSettings()
        {
            if (settings == null || settings.IsDisposed) settings = new SettingsForm(this, scale) { Icon = Icon };
            settings.Show();
            settings.WindowState = FormWindowState.Normal;
            settings.Activate();
        }

        public void OpenHelp()
        {
            if (help == null || help.IsDisposed) help = new HelpForm(scale) { Icon = Icon };
            help.Show();
            help.Activate();
        }

        void LoadSettings()
        {
            try
            {
                var s = File.ReadAllLines(Path.Combine(Folder, "desktop.txt"));
                slug = MawaqitSite.SlugFrom(s[0]) ?? "";
                home = new Point(int.Parse(s[1]), int.Parse(s[2]));
                onTop = s[3] == "1";
                showCard = s.Length < 5 || s[4] == "1";
                if (s.Length >= 9)
                {
                    showStrip = s[5] == "1";
                    int.TryParse(s[6], out stripLeft);
                    notify = s[7] == "1";
                    sound = s[8] == "1";
                }
                L.En = s.Length > 9 && s[9] == "en";
            }
            catch { }
            try
            {
                foreach (var line in File.ReadAllLines(Path.Combine(Folder, "favorites.txt")))
                    if (MawaqitSite.SlugFrom(line) == line && !Favorites.Contains(line)) Favorites.Add(line);
            }
            catch { }
            // Earlier versions kept one "timetable.csv": give it the mosque's name.
            try
            {
                var old = Path.Combine(Folder, "timetable.csv");
                if (slug.Length > 0 && File.Exists(old) && !File.Exists(TimetableOf(slug))) File.Move(old, TimetableOf(slug));
            }
            catch { }
            LoadTimetable();
        }

        void Save()
        {
            try
            {
                Directory.CreateDirectory(Folder);
                File.WriteAllLines(Path.Combine(Folder, "desktop.txt"), new[] { slug, home.X.ToString(), home.Y.ToString(), onTop ? "1" : "0", showCard ? "1" : "0",
                    showStrip ? "1" : "0", stripLeft.ToString(), notify ? "1" : "0", sound ? "1" : "0", L.En ? "en" : "ar" });
            }
            catch { }
        }

        // Once a day per mosque; after a failure, again in an hour.
        void Refresh_(bool asked)
        {
            if (busy || slug.Length == 0) return;
            DateTime done, tried;
            if (!asked && ((lastSuccess.TryGetValue(slug, out done) && done == DateTime.Today) ||
                           (lastTry.TryGetValue(slug, out tried) && DateTime.Now < tried.AddHours(1)))) return;
            busy = true;
            failed = false;
            lastTry[slug] = DateTime.Now;
            var wanted = slug;
            var date = DateTime.Today;
            ThreadPool.QueueUserWorkItem(delegate
            {
                string html = "";
                PageTimes page = null;
                var log = new StringBuilder(DateTime.Now + " " + wanted + "\r\n");
                foreach (var budget in new[] { 8000, 20000 })
                {
                    try { html = MawaqitSite.Render(wanted, Folder, budget, log); page = MawaqitSite.Read(html); break; }
                    catch (Exception ex) { log.AppendLine(ex.Message); }
                }
                try { Directory.CreateDirectory(Folder); File.WriteAllText(Path.Combine(Folder, "log.txt"), log.ToString()); }
                catch { }
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        busy = false;
                        try
                        {
                            if (page == null) throw new Exception("page");
                            var file = TimetableOf(wanted);
                            var lines = File.Exists(file) ? File.ReadAllLines(file) : new string[0];
                            File.WriteAllLines(file, MawaqitSite.Merge(lines, page, date), new UTF8Encoding(true));
                            lastSuccess[wanted] = date;
                            if (wanted == slug) { loaded = DateTime.MinValue; LoadTimetable(); }
                            BuildMenu();
                        }
                        catch
                        {
                            if (wanted == slug) failed = true;
                            try { File.WriteAllText(Path.Combine(Folder, "page.html"), html); } catch { }
                            if (asked)
                                MessageBox.Show(L.T("تعذر تحميل المواقيت. التفاصيل في المجلد:", "Could not load the times. Details are in:") + "\n" + Folder, "Salat Widget");
                        }
                        Invalidate();
                    });
                }
                catch (InvalidOperationException) { }
            });
        }

        // Reloads whenever the current mosque's file is saved.
        void LoadTimetable()
        {
            if (slug.Length == 0) return;
            try
            {
                var file = TimetableOf(slug);
                if (!File.Exists(file)) return;
                var stamp = File.GetLastWriteTime(file);
                if (stamp == loaded) return;
                mosque = Mosque.FromCsv(File.ReadAllLines(file));
                loaded = stamp;
                if (mosque.BadLines.Count > 0)
                    tray.ShowBalloonTip(8000, "Salat Widget", L.T("راجع السطر: ", "Please check line: ") + string.Join(", ", mosque.BadLines.ConvertAll(n => n.ToString()).ToArray()), ToolTipIcon.Warning);
            }
            catch { } // file still open in another program: retried shortly
        }

        public void EditTimetable()
        {
            if (slug.Length == 0) { MessageBox.Show(Status, "Salat Widget"); return; }
            try
            {
                var file = TimetableOf(slug);
                Directory.CreateDirectory(Folder);
                var lines = File.Exists(file) ? new List<string>(File.ReadAllLines(file))
                    : new List<string> { "name,", "jumua,", "iqama,,,,,", "date,fajr,shuruq,dhuhr,asr,maghrib,isha" };
                var today = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                if (!lines.Exists(x => x.StartsWith(today))) lines.Add(today + ",,,,,,");
                File.WriteAllLines(file, lines.ToArray(), new UTF8Encoding(true));
                System.Diagnostics.Process.Start("notepad.exe", "\"" + file + "\"");
            }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Salat Widget"); }
        }

        static bool StartsWithWindows()
        {
            using (var k = Registry.CurrentUser.OpenSubKey(RunKey))
                return k != null && k.GetValue("MawaqitWidget") != null;
        }

        static void SetStartup(bool on)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (on) k.SetValue("MawaqitWidget", "\"" + Application.ExecutablePath + "\"");
                else k.DeleteValue("MawaqitWidget", false);
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            tray.Visible = false;
            base.OnFormClosed(e);
        }
    }
}
