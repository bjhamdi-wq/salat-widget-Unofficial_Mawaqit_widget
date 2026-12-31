// Countdown strip that sits over the taskbar.
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace MawaqitWidget
{
    class TaskbarStrip : Form
    {
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")] static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int max);

        public int Position = -1;          // left edge in screen pixels
        public Action Clicked, Moved;
        readonly float scale;
        Mosque mosque;
        bool dragging, moved;
        int grabX, startX;

        public TaskbarStrip(float scale)
        {
            this.scale = scale;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            DoubleBuffered = true;
            Cursor = Cursors.Hand;
            BackColor = Color.FromArgb(62, 3, 115);
        }

        // Tool window that never takes the keyboard focus.
        protected override CreateParams CreateParams
        {
            get { var p = base.CreateParams; p.ExStyle |= 0x80 | 0x08000000; return p; }
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        // Called several times a second while the strip is switched on.
        public void Update_(Mosque m)
        {
            mosque = m;
            var screen = Screen.PrimaryScreen.Bounds;
            var work = Screen.PrimaryScreen.WorkingArea;
            int width = (int)(245 * scale), height = (int)(40 * scale), y = work.Bottom - height;
            RECT bar;
            var taskbar = FindWindow("Shell_TrayWnd", null);
            if (taskbar != IntPtr.Zero && GetWindowRect(taskbar, out bar) && bar.Right - bar.Left > bar.Bottom - bar.Top)
            {
                height = bar.Bottom - bar.Top - 4;
                y = bar.Top + 2; // also follows an auto-hiding taskbar
            }
            if (Position < 0) Position = (int)(screen.Width * 0.6);
            Position = Math.Max(screen.Left, Math.Min(Position, screen.Right - width));
            if (FullScreenApp(screen)) { if (Visible) Hide(); return; }
            if (!Visible) Show();
            // Re-assert "topmost": clicking the taskbar would otherwise cover the strip.
            SetWindowPos(Handle, new IntPtr(-1), Position, y, width, height, 0x10);
            Invalidate();
        }

        bool FullScreenApp(Rectangle screen)
        {
            var h = GetForegroundWindow();
            if (h == IntPtr.Zero || h == Handle) return false;
            var name = new StringBuilder(64);
            GetClassName(h, name, 64);
            var c = name.ToString();
            if (c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd") return false;
            RECT r;
            return GetWindowRect(h, out r) && r.Left <= screen.Left && r.Top <= screen.Top && r.Right >= screen.Right && r.Bottom >= screen.Bottom;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            e.Graphics.ScaleTransform(scale, scale);
            Card.DrawStrip(e.Graphics, mosque, DateTime.Now, 245, Height / scale);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            dragging = true;
            moved = false;
            grabX = Cursor.Position.X;
            startX = Left;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (!dragging) return;
            int dx = Cursor.Position.X - grabX;
            if (Math.Abs(dx) > 4) moved = true;
            if (moved) { Position = startX + dx; Update_(mosque); }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || !dragging) return;
            dragging = false;
            if (moved) { if (Moved != null) Moved(); }
            else if (Clicked != null) Clicked();
        }
    }
}
