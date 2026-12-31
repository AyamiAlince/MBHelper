using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading;
using System.Windows.Forms;

namespace MBHelper
{
    /// <summary>
    /// Small always-on-top borderless speed widget ("↓ 1.2 MB/s  ↑ 0.3 MB/s").
    /// Lives on its own STA thread with a private message loop, so it works no matter which
    /// thread calls ShowWidget(). Drag with the left mouse button; right-click for 锁定位置 / 关闭.
    /// </summary>
    public sealed class FloatWindow : Form
    {
        static readonly object sync = new object();
        static FloatWindow instance;
        static Thread uiThread;

        readonly Label label = new Label();
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        readonly ToolStripMenuItem lockItem;
        bool locked;
        bool dragging;
        Point dragStart;
        Point winStart;

        FloatWindow()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            Size = new Size(196, 36);
            BackColor = Color.FromArgb(28, 28, 30);
            Opacity = 0.86;
            Text = "MBHelper 网速";
            try
            {
                Font = new Font("Segoe UI", 9.5f, FontStyle.Regular);
            }
            catch { }

            label.AutoSize = false;
            label.Dock = DockStyle.Fill;
            label.TextAlign = ContentAlignment.MiddleCenter;
            label.BackColor = Color.Transparent;
            label.ForeColor = Color.FromArgb(240, 240, 245);
            label.Text = "↓ 0 B/s  ↑ 0 B/s";

            var menu = new ContextMenuStrip();
            lockItem = new ToolStripMenuItem("锁定位置", null, delegate { SetLocked(!locked); });
            menu.Items.Add(lockItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("关闭", null, delegate { CloseWidget(); });
            ContextMenuStrip = menu;
            label.ContextMenuStrip = menu;

            label.MouseDown += OnDragDown;
            label.MouseMove += OnDragMove;
            label.MouseUp += OnDragUp;
            label.DoubleClick += delegate { SetLocked(!locked); };

            MouseDown += OnDragDown;
            MouseMove += OnDragMove;
            MouseUp += OnDragUp;

            timer.Interval = 1000;
            timer.Tick += delegate { RefreshSample(); };
            UpdateRegion();
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE;
                return cp;
            }
        }

        // ------------------------------------------------------------------ static API

        /// <summary>Lazily creates the widget on its own STA thread and returns the singleton.</summary>
        public static FloatWindow Instance
        {
            get
            {
                lock (sync)
                {
                    if (instance != null && !instance.IsDisposed) return instance;
                    ManualResetEvent ready = new ManualResetEvent(false);
                    uiThread = new Thread(delegate ()
                    {
                        try
                        {
                            FloatWindow f = new FloatWindow();
                            IntPtr handle = f.Handle;   // force handle creation on this STA thread
                            instance = f;
                            ready.Set();
                            Application.Run();
                        }
                        catch (Exception ex)
                        {
                            Log.Write("floatwindow: thread failed: " + ex.Message);
                            ready.Set();
                        }
                    });
                    uiThread.IsBackground = true;
                    uiThread.Name = "MBHelper.FloatWindow";
                    uiThread.SetApartmentState(ApartmentState.STA);
                    uiThread.Start();
                    try { ready.WaitOne(3000); } catch { }
                    ready.Close();
                    return instance;
                }
            }
        }

        /// <summary>The existing widget, or null when it has never been created. Does not start the STA thread.</summary>
        public static FloatWindow Current
        {
            get { lock (sync) { return instance != null && !instance.IsDisposed ? instance : null; } }
        }

        // ------------------------------------------------------------------ public API

        /// <summary>Shows the widget (creating it if needed) and starts the 1 s sampler.</summary>
        public void ShowWidget()
        {
            try
            {
                if (IsDisposed) return;
                if (InvokeRequired) { BeginInvoke(new Action(ShowWidget)); return; }
                if (!Visible)
                {
                    PlaceInitial();
                    Show();
                }
                RefreshSample();
                timer.Start();
            }
            catch (Exception ex)
            {
                Log.Write("floatwindow: show failed: " + ex.Message);
            }
        }

        /// <summary>Hides the widget and stops sampling; ShowWidget() brings it back.</summary>
        public void CloseWidget()
        {
            try
            {
                if (IsDisposed) return;
                if (InvokeRequired) { BeginInvoke(new Action(CloseWidget)); return; }
                timer.Stop();
                Hide();
            }
            catch (Exception ex)
            {
                Log.Write("floatwindow: close failed: " + ex.Message);
            }
        }

        /// <summary>Sets the widget text from any thread.</summary>
        public void UpdateText(string s)
        {
            try
            {
                if (IsDisposed) return;
                if (InvokeRequired) { BeginInvoke(new Action<string>(UpdateText), new object[] { s }); return; }
                label.Text = s ?? "";
            }
            catch (Exception ex)
            {
                Log.Write("floatwindow: UpdateText failed: " + ex.Message);
            }
        }

        // ------------------------------------------------------------------ internals

        void RefreshSample()
        {
            try
            {
                long rx, tx;
                if (!NetMonitor.Sample(out rx, out tx)) { rx = 0; tx = 0; }
                UpdateText("↓ " + NetMonitor.Format(rx) + "  ↑ " + NetMonitor.Format(tx));
            }
            catch (Exception ex)
            {
                Log.Write("floatwindow: sample failed: " + ex.Message);
            }
        }

        void SetLocked(bool value)
        {
            try
            {
                locked = value;
                if (lockItem != null) lockItem.Checked = locked;
                if (locked) dragging = false;
            }
            catch { }
        }

        void OnDragDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || locked) return;
            dragging = true;
            dragStart = Cursor.Position;
            winStart = Location;
        }

        void OnDragMove(object sender, MouseEventArgs e)
        {
            if (!dragging || locked) return;
            Point p = Cursor.Position;
            Location = new Point(winStart.X + p.X - dragStart.X, winStart.Y + p.Y - dragStart.Y);
        }

        void OnDragUp(object sender, MouseEventArgs e)
        {
            if (!dragging) return;
            dragging = false;
            SavePosition();
        }

        void PlaceInitial()
        {
            try
            {
                int x = -1, y = -1;
                if (Config.FilePath != null)
                {
                    Config cfg = Config.Load();
                    x = (int)cfg.Num("FloatNetX", -1);
                    y = (int)cfg.Num("FloatNetY", -1);
                }
                if (x >= 0 && y >= 0 && OnScreen(x, y)) { Location = new Point(x, y); return; }
                Rectangle wa = Screen.PrimaryScreen.WorkingArea;
                Location = new Point(wa.Right - Width - 16, wa.Top + 16);
            }
            catch
            {
                try
                {
                    Rectangle wa = Screen.PrimaryScreen.WorkingArea;
                    Location = new Point(wa.Right - Width - 16, wa.Top + 16);
                }
                catch { }
            }
        }

        bool OnScreen(int x, int y)
        {
            try
            {
                Rectangle vs = SystemInformation.VirtualScreen;
                return x + Width > vs.Left && x < vs.Right && y + Height > vs.Top && y < vs.Bottom;
            }
            catch { return false; }
        }

        void SavePosition()
        {
            try
            {
                if (Config.FilePath == null) return;
                Config cfg = Config.Load();
                cfg.Set("FloatNetX", Left.ToString());
                cfg.Set("FloatNetY", Top.ToString());
            }
            catch (Exception ex)
            {
                Log.Write("floatwindow: save position failed: " + ex.Message);
            }
        }

        void UpdateRegion()
        {
            try
            {
                using (GraphicsPath path = RoundRect(new Rectangle(0, 0, Width, Height), 8f))
                {
                    Region old = Region;
                    Region = new Region(path);
                    if (old != null && old != Region) { /* replaced */ }
                }
            }
            catch { }
        }

        static GraphicsPath RoundRect(Rectangle r, float rad)
        {
            var p = new GraphicsPath();
            float d = Math.Max(1f, rad * 2f);
            if (r.Width <= 0 || r.Height <= 0) return p;
            p.AddArc(r.Left, r.Top, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // Closing the form itself just hides it; the dedicated thread stays alive for reuse.
            if (e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                CloseWidget();
                return;
            }
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            base.OnFormClosed(e);
            if (ReferenceEquals(instance, this)) instance = null;
        }
    }
}
