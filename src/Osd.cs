using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace MBHelper
{
    /// <summary>Glyph code points shared by "Segoe Fluent Icons" (Win 11) and "Segoe MDL2 Assets" (Win 10).</summary>
    static class Glyph
    {
        public const string Volume0 = "", Volume1 = "", Volume2 = "", Volume3 = "", Mute = "";
        public const string Mic = "", Camera = "", Wifi = "", Airplane = "";
        public const string Keyboard = "", Touchpad = "", Windows = "";
        public const string Lightning = "", Leaf = "", Gauge = "", Rocket = "";
        public const string Battery = "", Charging = "", Warning = "", Monitor = "";
        public const string Lock = "", Unlock = "", Brightness = "", Info = "", Screenshot = "";

        static string family;

        public static string Family
        {
            get
            {
                if (family != null) return family;
                family = "Segoe MDL2 Assets";
                using (var fonts = new InstalledFontCollection())
                    foreach (var f in fonts.Families)
                        if (f.Name == "Segoe Fluent Icons") { family = f.Name; break; }
                return family;
            }
        }
    }

    sealed class OsdItem
    {
        public string Icon;
        public bool Crossed;      // draw a slash over the icon ("off" state)
        public string Text;
        public int Level = -1;    // 0..100 shows a slider, -1 hides it
        public Color Accent = Color.Empty;
    }

    /// <summary>
    /// Windows 11 style flyout: acrylic (blurred + tinted copy of what is behind it), soft shadow,
    /// 8 px corners, WinUI slider, system accent palette, slide-and-fade animation.
    /// Click-through, non-activating, per-pixel alpha (UpdateLayeredWindow).
    /// </summary>
    sealed class OsdWindow : Form
    {
        readonly Timer hideTimer = new Timer();
        readonly Timer animTimer = new Timer { Interval = 15 };
        Bitmap frame;              // card + shadow margin, ARGB
        Bitmap backdrop;           // screen strip captured while the OSD was hidden
        Rectangle backdropRect;
        Point target;              // final top-left of the frame on screen
        bool shown;
        int animFrame;
        bool closing;
        double seconds = 1.6;
        string position = "bottom";

        const int EnterFrames = 9, ExitFrames = 11;

        public OsdWindow()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            hideTimer.Tick += delegate { hideTimer.Stop(); closing = true; animFrame = 0; animTimer.Start(); };
            animTimer.Tick += delegate { Animate(); };
            CreateHandle();
        }

        public void Configure(double secs, string pos)
        {
            seconds = Math.Max(0.5, Math.Min(10, secs));
            position = (pos ?? "bottom").ToLowerInvariant();
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOPMOST | Native.WS_EX_TRANSPARENT;
                return cp;
            }
        }

        // ------------------------------------------------------------------ theme

        static bool LightTheme()
        {
            try
            {
                object v = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme", 0);
                return v is int && (int)v == 1;
            }
            catch { return false; }
        }

        /// <summary>WinUI AccentFillColorDefault: palette Light2 in dark theme, Dark1 in light theme.</summary>
        static Color AccentColor(bool light)
        {
            try
            {
                var pal = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\Accent", "AccentPalette", null) as byte[];
                if (pal != null && pal.Length >= 32)
                {
                    int i = (light ? 4 : 1) * 4;
                    return Color.FromArgb(255, pal[i], pal[i + 1], pal[i + 2]);
                }
                object v = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\DWM", "AccentColor", null);
                if (v is int)
                {
                    int abgr = (int)v;
                    return Color.FromArgb(255, abgr & 0xFF, (abgr >> 8) & 0xFF, (abgr >> 16) & 0xFF);
                }
            }
            catch { }
            return light ? Color.FromArgb(0, 95, 184) : Color.FromArgb(96, 205, 255);
        }

        // ------------------------------------------------------------------ show / animate

        public void ShowItem(OsdItem item)
        {
            if (InvokeRequired) { BeginInvoke(new Action<OsdItem>(ShowItem), item); return; }
            try
            {
                bool wasShown = shown && !closing;
                var screen = Screen.FromPoint(Cursor.Position);
                float s = Scale();
                Size size = Measure(item, s);
                int margin = ShadowMargin(s);
                var wa = screen.WorkingArea;
                int cardX = wa.Left + (wa.Width - size.Width) / 2;
                int cardY = position == "top" ? wa.Top + (int)(40 * s)
                          : position == "center" ? wa.Top + (wa.Height - size.Height) / 2
                          : wa.Bottom - size.Height - (int)(48 * s);
                target = new Point(cardX - margin, cardY - margin);

                // what is behind the card: captured only while the OSD is hidden, so it never contains itself
                var need = new Rectangle(cardX, cardY, size.Width, size.Height);
                if (!shown || backdrop == null || !backdropRect.Contains(need))
                    CaptureBackdrop(new Rectangle(wa.Left, cardY - margin, wa.Width, size.Height + 2 * margin));

                Render(item, s, size, need);

                hideTimer.Stop();
                closing = false;
                if (wasShown)
                {
                    animTimer.Stop();
                    Push(255, 0);
                }
                else
                {
                    shown = true;
                    animFrame = 0;
                    Push(0, (int)(10 * s));
                    Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
                    animTimer.Start();
                }
                hideTimer.Interval = (int)(seconds * 1000);
                hideTimer.Start();
            }
            catch (Exception ex) { Log.Write("OSD error: " + ex); }
        }

        void Animate()
        {
            float s = Scale();
            animFrame++;
            if (!closing)
            {
                double t = Math.Min(1.0, animFrame / (double)EnterFrames);
                double e = 1 - Math.Pow(1 - t, 3); // ease-out cubic
                Push((byte)(255 * e), (int)Math.Round(10 * s * (1 - e)));
                if (t >= 1) animTimer.Stop();
            }
            else
            {
                double t = Math.Min(1.0, animFrame / (double)ExitFrames);
                double e = t * t;
                Push((byte)(255 * (1 - e)), (int)Math.Round(6 * s * e));
                if (t >= 1)
                {
                    animTimer.Stop();
                    closing = false;
                    shown = false;
                    Native.ShowWindow(Handle, Native.SW_HIDE);
                }
            }
        }

        float Scale()
        {
            using (var g = CreateGraphics()) return g.DpiX / 96f;
        }

        static int ShadowMargin(float s) { return (int)(20 * s); }

        void CaptureBackdrop(Rectangle r)
        {
            try
            {
                var bmp = new Bitmap(r.Width, r.Height, PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen(r.Location, Point.Empty, r.Size);
                SetBackdrop(bmp, r);
            }
            catch (Exception ex) { Log.Write("OSD backdrop capture failed: " + ex.Message); SetBackdrop(null, Rectangle.Empty); }
        }

        void SetBackdrop(Bitmap bmp, Rectangle r)
        {
            if (backdrop != null) backdrop.Dispose();
            backdrop = bmp;
            backdropRect = r;
        }

        // ------------------------------------------------------------------ drawing

        static Font TextFont(float px, FontStyle style)
        {
            var f = new Font("Segoe UI Variable Text", px, style, GraphicsUnit.Pixel);
            if (f.Name == "Segoe UI Variable Text") return f;
            f.Dispose();
            return new Font("Segoe UI", px, style, GraphicsUnit.Pixel);
        }

        static string Label(OsdItem item) { return item.Text ?? (item.Level >= 0 ? item.Level.ToString() : ""); }

        static int SliderWidth(OsdItem item, float s) { return item.Level < 0 ? 0 : (int)((item.Text == null ? 200 : 120) * s); }

        Size Measure(OsdItem item, float s)
        {
            using (var f = TextFont(14 * s, FontStyle.Regular))
            using (var probe = new Bitmap(1, 1))
            using (var g = Graphics.FromImage(probe))
            {
                string text = Label(item);
                // reserve room for "100" so the card does not jump while the number changes
                float tw = Math.Max(g.MeasureString(text, f, 2000, StringFormat.GenericTypographic).Width,
                                    item.Level >= 0 && item.Text == null ? g.MeasureString("100", f, 2000, StringFormat.GenericTypographic).Width : 0);
                int w = (int)(18 * s) + (int)(20 * s) + (int)(16 * s);
                if (item.Level >= 0) w += SliderWidth(item, s) + (int)(16 * s);
                w += (int)Math.Ceiling(tw) + (int)(20 * s);
                return new Size(Math.Max(w, (int)(140 * s)), (int)(52 * s));
            }
        }

        void Render(OsdItem item, float s, Size size, Rectangle cardScreen)
        {
            bool light = LightTheme();
            Color accent = item.Accent.IsEmpty ? AccentColor(light) : item.Accent;
            Color fg = light ? Color.FromArgb(228, 0, 0, 0) : Color.FromArgb(255, 255, 255, 255);
            Color tint = light ? Color.FromArgb(196, 243, 243, 243) : Color.FromArgb(186, 34, 34, 36);
            Color outer = light ? Color.FromArgb(38, 0, 0, 0) : Color.FromArgb(110, 0, 0, 0);
            Color inner = light ? Color.FromArgb(150, 255, 255, 255) : Color.FromArgb(22, 255, 255, 255);
            Color track = light ? Color.FromArgb(114, 0, 0, 0) : Color.FromArgb(139, 255, 255, 255);
            Color thumb = light ? Color.White : Color.FromArgb(255, 69, 69, 69);
            Color thumbBorder = light ? Color.FromArgb(41, 0, 0, 0) : Color.FromArgb(24, 255, 255, 255);

            int m = ShadowMargin(s);
            float radius = 8 * s;
            var card = new RectangleF(m, m, size.Width, size.Height);

            if (frame != null) frame.Dispose();
            frame = new Bitmap(size.Width + 2 * m, size.Height + 2 * m, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(frame))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Color.Transparent);

                // soft shadow: rounded rect blurred by down/up-scaling, shifted down a little
                using (var sh = SoftShadow(frame.Width, frame.Height, card, radius, light ? 70 : 140, s))
                    g.DrawImage(sh, 0, (int)(3 * s));

                using (var path = RoundRect(card, radius))
                {
                    // acrylic: blurred backdrop + tint
                    g.SetClip(path);
                    using (var blur = BlurredBackdrop(cardScreen))
                        if (blur != null) g.DrawImage(blur, card);
                    using (var b = new SolidBrush(tint)) g.FillPath(b, path);
                    g.ResetClip();
                    using (var p = new Pen(outer, 1f)) g.DrawPath(p, path);
                }
                using (var path = RoundRect(RectangleF.Inflate(card, -1, -1), radius - 1))
                using (var p = new Pen(inner, 1f)) g.DrawPath(p, path);

                // icon
                float x = card.Left + 18 * s;
                float cy = card.Top + card.Height / 2f;
                float icon = 20 * s;
                DrawIcon(g, item.Icon ?? Glyph.Info, new RectangleF(x, cy - icon / 2, icon, icon), item.Accent.IsEmpty ? fg : accent, item.Crossed, s);
                x += icon + 16 * s;

                // slider
                if (item.Level >= 0)
                {
                    float w = SliderWidth(item, s);
                    float th = 4 * s;
                    FillRound(g, track, new RectangleF(x, cy - th / 2, w, th), th / 2);
                    float fill = w * Math.Max(0, Math.Min(100, item.Level)) / 100f;
                    if (fill > 0) FillRound(g, accent, new RectangleF(x, cy - th / 2, fill, th), th / 2);
                    float r1 = 10 * s, r2 = 6 * s;
                    float tx = x + fill;
                    using (var b = new SolidBrush(thumb)) g.FillEllipse(b, tx - r1, cy - r1, 2 * r1, 2 * r1);
                    using (var p = new Pen(thumbBorder, 1f)) g.DrawEllipse(p, tx - r1, cy - r1, 2 * r1, 2 * r1);
                    using (var b = new SolidBrush(accent)) g.FillEllipse(b, tx - r2, cy - r2, 2 * r2, 2 * r2);
                    x += w + 16 * s;
                }

                // text
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                using (var f = TextFont(14 * s, FontStyle.Regular))
                using (var b = new SolidBrush(fg))
                {
                    string text = Label(item);
                    SizeF ts = g.MeasureString(text, f, 2000, StringFormat.GenericTypographic);
                    g.DrawString(text, f, b, x, cy - ts.Height / 2f, StringFormat.GenericTypographic);
                }
            }
        }

        Bitmap BlurredBackdrop(Rectangle cardScreen)
        {
            if (backdrop == null) return null;
            var src = new Rectangle(cardScreen.X - backdropRect.X, cardScreen.Y - backdropRect.Y, cardScreen.Width, cardScreen.Height);
            src.Intersect(new Rectangle(0, 0, backdrop.Width, backdrop.Height));
            if (src.Width <= 0 || src.Height <= 0) return null;
            return Blur(backdrop, src, 14);
        }

        /// <summary>Cheap gaussian-like blur: two down-scale passes and a bicubic up-scale.</summary>
        static Bitmap Blur(Bitmap source, Rectangle src, int factor)
        {
            int w1 = Math.Max(2, src.Width / (factor / 2)), h1 = Math.Max(2, src.Height / (factor / 2));
            int w2 = Math.Max(2, src.Width / factor), h2 = Math.Max(2, src.Height / factor);
            using (var a = new Bitmap(w1, h1))
            using (var b = new Bitmap(w2, h2))
            {
                using (var g = Graphics.FromImage(a))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    g.DrawImage(source, new Rectangle(0, 0, w1, h1), src, GraphicsUnit.Pixel);
                }
                using (var g = Graphics.FromImage(b))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    g.DrawImage(a, new Rectangle(0, 0, w2, h2));
                }
                var result = new Bitmap(src.Width, src.Height);
                using (var g = Graphics.FromImage(result))
                using (var ia = new ImageAttributes())
                {
                    ia.SetWrapMode(WrapMode.TileFlipXY); // no dark fringe at the edges
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(b, new Rectangle(0, 0, src.Width, src.Height), 0, 0, w2, h2, GraphicsUnit.Pixel, ia);
                }
                return result;
            }
        }

        static Bitmap SoftShadow(int w, int h, RectangleF card, float radius, int alpha, float s)
        {
            using (var hard = new Bitmap(w, h, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(hard))
                using (var path = RoundRect(card, radius))
                using (var b = new SolidBrush(Color.FromArgb(alpha, 0, 0, 0)))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.FillPath(b, path);
                }
                int f = Math.Max(4, (int)(8 * s));
                var small = new Bitmap(Math.Max(2, w / f), Math.Max(2, h / f), PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(small))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    g.DrawImage(hard, new Rectangle(0, 0, small.Width, small.Height));
                }
                var result = new Bitmap(w, h, PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(result))
                using (var ia = new ImageAttributes())
                {
                    ia.SetWrapMode(WrapMode.TileFlipXY);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(small, new Rectangle(0, 0, w, h), 0, 0, small.Width, small.Height, GraphicsUnit.Pixel, ia);
                }
                small.Dispose();
                return result;
            }
        }

        static void DrawIcon(Graphics target, string glyph, RectangleF r, Color color, bool crossed, float s)
        {
            int size = (int)Math.Ceiling(Math.Max(r.Width, r.Height)) + 4;
            using (var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(bmp))
                using (var f = new Font(Glyph.Family, r.Height * 0.8f, GraphicsUnit.Pixel))
                using (var b = new SolidBrush(color))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    g.Clear(Color.Transparent);
                    var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                    g.DrawString(glyph, f, b, new RectangleF(0, 0, size, size), sf);
                    if (crossed)
                    {
                        // cut a transparent gap under the slash so it reads like Fluent "off" icons
                        float a = 3 * s, z = size - 3 * s;
                        g.CompositingMode = CompositingMode.SourceCopy;
                        using (var cut = new Pen(Color.Transparent, 4.5f * s)) g.DrawLine(cut, a, a, z, z);
                        g.CompositingMode = CompositingMode.SourceOver;
                        using (var line = new Pen(color, 1.6f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawLine(line, a, a, z, z);
                    }
                }
                target.DrawImage(bmp, r.Left - 2, r.Top - 2, size, size);
            }
        }

        static GraphicsPath RoundRect(RectangleF r, float rad)
        {
            var p = new GraphicsPath();
            float d = Math.Max(1, rad * 2);
            p.AddArc(r.Left, r.Top, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        static void FillRound(Graphics g, Color c, RectangleF r, float rad)
        {
            using (var b = new SolidBrush(c))
            using (var p = RoundRect(r, Math.Max(0.5f, Math.Min(rad, r.Height / 2)))) g.FillPath(b, p);
        }

        void Push(byte alpha, int yOffset)
        {
            if (frame == null) return;
            IntPtr screenDc = Native.GetDC(IntPtr.Zero);
            IntPtr memDc = Native.CreateCompatibleDC(screenDc);
            IntPtr hBmp = frame.GetHbitmap(Color.FromArgb(0));
            IntPtr old = Native.SelectObject(memDc, hBmp);
            try
            {
                var size = new Native.SIZE(frame.Width, frame.Height);
                var src = new Native.POINT(0, 0);
                var dst = new Native.POINT(target.X, target.Y + yOffset);
                var blend = new Native.BLENDFUNCTION { BlendOp = Native.AC_SRC_OVER, BlendFlags = 0, SourceConstantAlpha = alpha, AlphaFormat = Native.AC_SRC_ALPHA };
                Native.UpdateLayeredWindow(Handle, screenDc, ref dst, ref size, memDc, ref src, 0, ref blend, Native.ULW_ALPHA);
            }
            finally
            {
                Native.SelectObject(memDc, old);
                Native.DeleteObject(hBmp);
                Native.DeleteDC(memDc);
                Native.ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        /// <summary>Renders an item over a given background picture to a PNG (--osd-preview; nothing is shown or captured).</summary>
        public void SavePreview(OsdItem item, string path, Bitmap background)
        {
            float s = Scale();
            Size size = Measure(item, s);
            int m = ShadowMargin(s);
            var card = new Rectangle(m, m, size.Width, size.Height);
            SetBackdrop((Bitmap)background.Clone(), new Rectangle(0, 0, background.Width, background.Height));
            Render(item, s, size, card);
            using (var outBmp = new Bitmap(frame.Width, frame.Height))
            using (var g = Graphics.FromImage(outBmp))
            {
                g.DrawImage(background, new Rectangle(0, 0, frame.Width, frame.Height), new Rectangle(0, 0, frame.Width, frame.Height), GraphicsUnit.Pixel);
                g.DrawImage(frame, 0, 0);
                outBmp.Save(path, ImageFormat.Png);
            }
        }
    }
}
