using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace MBHelper
{
    /// <summary>
    /// Windows 11 Fluent renderer for WinForms ContextMenuStrip.
    /// Automatically switches between Light and Dark palettes based on AppsUseLightTheme
    /// and applies native rounded corners via DwmSetWindowAttribute.
    /// </summary>
    static class Win11Menu
    {
        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        const int DWMWA_USE_IMMUTABLE_DARK_MODE = 20;
        const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        const int DWMWCP_ROUND = 2;

        static bool IsDark()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    if (key == null) return false;
                    object v = key.GetValue("AppsUseLightTheme");
                    return v is int && (int)v == 0;
                }
            }
            catch { return false; }
        }

        public static void Attach(ContextMenuStrip menu)
        {
            ApplyTheme(menu);
            menu.Opening += delegate { ApplyTheme(menu); };
            menu.Opened += delegate { StyleWindow(menu); };
            menu.Renderer = new FluentRenderer();
            menu.ShowImageMargin = true;
            menu.Padding = new Padding(4, 5, 4, 5);
        }

        static void ApplyTheme(ToolStripDropDown drop)
        {
            bool dark = IsDark();
            Color bg = dark ? Color.FromArgb(44, 44, 44) : Color.FromArgb(249, 249, 249);
            Color fg = dark ? Color.FromArgb(243, 243, 243) : Color.FromArgb(26, 26, 26);
            Color muted = dark ? Color.FromArgb(166, 166, 166) : Color.FromArgb(96, 96, 96);

            drop.BackColor = bg;
            drop.ForeColor = fg;
            drop.Renderer = new FluentRenderer();
            drop.Padding = new Padding(4, 5, 4, 5);

            foreach (ToolStripItem item in drop.Items)
            {
                if (item is ToolStripMenuItem)
                {
                    var mi = (ToolStripMenuItem)item;
                    if (mi.Enabled)
                    {
                        mi.ForeColor = (mi.Font != null && !mi.Font.Bold && item.Tag as string == "muted") ? muted : fg;
                    }
                    else
                    {
                        mi.ForeColor = muted;
                    }
                    if (mi.HasDropDownItems && mi.DropDown != null)
                    {
                        mi.DropDown.Opened -= SubDropOpened;
                        mi.DropDown.Opened += SubDropOpened;
                        ApplyTheme(mi.DropDown);
                    }
                }
            }
            StyleWindow(drop);
        }

        static void SubDropOpened(object sender, EventArgs e)
        {
            var d = sender as ToolStripDropDown;
            if (d != null) StyleWindow(d);
        }

        static void StyleWindow(ToolStripDropDown drop)
        {
            if (drop == null || !drop.IsHandleCreated) return;
            try
            {
                int round = DWMWCP_ROUND;
                DwmSetWindowAttribute(drop.Handle, DWMWA_WINDOW_CORNER_PREFERENCE, ref round, 4);
                int dark = IsDark() ? 1 : 0;
                DwmSetWindowAttribute(drop.Handle, DWMWA_USE_IMMUTABLE_DARK_MODE, ref dark, 4);
            }
            catch { }
        }

        static GraphicsPath RoundRect(RectangleF r, float rad)
        {
            var p = new GraphicsPath();
            float d = Math.Max(0.5f, Math.Min(rad * 2f, Math.Min(r.Width, r.Height)));
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        sealed class FluentRenderer : ToolStripProfessionalRenderer
        {
            bool dark;

            public FluentRenderer() : base(new EmptyColorTable())
            {
                dark = IsDark();
                RoundedEdges = true;
            }

            Color Bg { get { return dark ? Color.FromArgb(44, 44, 44) : Color.FromArgb(249, 249, 249); } }
            Color Border { get { return dark ? Color.FromArgb(68, 68, 68) : Color.FromArgb(222, 222, 222); } }
            Color Hover { get { return dark ? Color.FromArgb(58, 58, 58) : Color.FromArgb(236, 236, 236); } }
            Color Sep { get { return dark ? Color.FromArgb(64, 64, 64) : Color.FromArgb(226, 226, 226); } }
            Color Check { get { return dark ? Color.FromArgb(96, 205, 255) : Color.FromArgb(0, 103, 192); } }
            Color Fg { get { return dark ? Color.FromArgb(243, 243, 243) : Color.FromArgb(26, 26, 26); } }
            Color Muted { get { return dark ? Color.FromArgb(156, 156, 156) : Color.FromArgb(110, 110, 110); } }

            protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
            {
                using (var b = new SolidBrush(Bg)) e.Graphics.FillRectangle(b, e.AffectedBounds);
            }

            protected override void OnRenderImageMargin(ToolStripRenderEventArgs e)
            {
                using (var b = new SolidBrush(Bg)) e.Graphics.FillRectangle(b, e.AffectedBounds);
            }

            protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
            {
                var r = new Rectangle(0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
                using (var pen = new Pen(Border, 1f)) e.Graphics.DrawRectangle(pen, r);
            }

            protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
            {
                if (!e.Item.Selected || !e.Item.Enabled) return;
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                var rect = new RectangleF(4, 1, e.Item.Width - 8, e.Item.Height - 2);
                using (var p = RoundRect(rect, 5f))
                using (var b = new SolidBrush(Hover))
                    g.FillPath(b, p);
            }

            protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
            {
                int y = e.Item.Height / 2;
                using (var pen = new Pen(Sep, 1f))
                    e.Graphics.DrawLine(pen, 12, y, e.Item.Width - 12, y);
            }

            protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                var r = e.ImageRectangle;
                float cx = r.Left + r.Width / 2f;
                float cy = r.Top + r.Height / 2f;
                using (var pen = new Pen(Check, 1.9f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                {
                    g.DrawLines(pen, new[] {
                        new PointF(cx - 5f, cy),
                        new PointF(cx - 1.5f, cy + 3.5f),
                        new PointF(cx + 5f, cy - 3.5f)
                    });
                }
            }

            protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float cx = e.ArrowRectangle.Left + e.ArrowRectangle.Width / 2f;
                float cy = e.ArrowRectangle.Top + e.ArrowRectangle.Height / 2f;
                using (var pen = new Pen(e.Item.Enabled ? Muted : Border, 1.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                {
                    g.DrawLines(pen, new[] {
                        new PointF(cx - 2.2f, cy - 4f),
                        new PointF(cx + 2.2f, cy),
                        new PointF(cx - 2.2f, cy + 4f)
                    });
                }
            }

            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
            {
                e.TextColor = !e.Item.Enabled ? Muted : Fg;
                base.OnRenderItemText(e);
            }
        }

        sealed class EmptyColorTable : ProfessionalColorTable
        {
            public override Color MenuBorder { get { return Color.Transparent; } }
            public override Color MenuItemBorder { get { return Color.Transparent; } }
            public override Color MenuStripGradientBegin { get { return Color.Transparent; } }
            public override Color MenuStripGradientEnd { get { return Color.Transparent; } }
            public override Color ImageMarginGradientBegin { get { return Color.Transparent; } }
            public override Color ImageMarginGradientMiddle { get { return Color.Transparent; } }
            public override Color ImageMarginGradientEnd { get { return Color.Transparent; } }
        }
    }
}
