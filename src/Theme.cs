using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace NetInfo
{
    /// <summary>统一配色、字体与 DPI 缩放</summary>
    internal static class Theme
    {
        public static readonly Color Bg = Color.FromArgb(244, 246, 249);
        public static readonly Color Card = Color.White;
        public static readonly Color Border = Color.FromArgb(228, 231, 236);
        public static readonly Color Line = Color.FromArgb(240, 242, 245);
        public static readonly Color Text = Color.FromArgb(24, 31, 41);
        public static readonly Color Sub = Color.FromArgb(104, 113, 128);
        public static readonly Color Muted = Color.FromArgb(152, 160, 172);
        public static readonly Color Accent = Color.FromArgb(37, 99, 235);
        public static readonly Color AccentDark = Color.FromArgb(29, 78, 216);
        public static readonly Color AccentSoft = Color.FromArgb(237, 243, 255);
        public static readonly Color Green = Color.FromArgb(22, 163, 74);
        public static readonly Color GreenSoft = Color.FromArgb(232, 247, 237);
        public static readonly Color Red = Color.FromArgb(215, 38, 38);
        public static readonly Color RedSoft = Color.FromArgb(253, 235, 235);
        public static readonly Color Hover = Color.FromArgb(248, 250, 252);
        public static readonly Color Chip = Color.FromArgb(237, 241, 246);
        public static readonly Color BtnLine = Color.FromArgb(214, 220, 228);

        public static float Scale = 1f;
        public static string Family = "Segoe UI";

        public static void Init()
        {
            try
            {
                using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
                {
                    Scale = g.DpiX / 96f;
                }
            }
            catch { Scale = 1f; }
            if (Scale < 1f) Scale = 1f;
            if (Scale > 3f) Scale = 3f;

            string[] candidates = new string[] { "Microsoft YaHei UI", "Microsoft YaHei", "Segoe UI", "Tahoma" };
            foreach (string name in candidates)
            {
                try
                {
                    using (FontFamily ff = new FontFamily(name))
                    {
                        Family = name;
                        break;
                    }
                }
                catch { }
            }
        }

        public static int S(int v)
        {
            return (int)Math.Round(v * Scale);
        }

        public static Font F(float pt)
        {
            return new Font(Family, pt, FontStyle.Regular, GraphicsUnit.Point);
        }

        public static Font FB(float pt)
        {
            return new Font(Family, pt, FontStyle.Bold, GraphicsUnit.Point);
        }

        public static GraphicsPath Round(Rectangle r, int radius)
        {
            GraphicsPath p = new GraphicsPath();
            int d = radius * 2;
            if (d <= 1 || r.Width <= d || r.Height <= d)
            {
                p.AddRectangle(r);
                return p;
            }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void Draw(Graphics g, string text, Font font, Rectangle bounds, Color color, TextFormatFlags flags)
        {
            TextRenderer.DrawText(g, text, font, bounds, color,
                flags | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }

        public static TextFormatFlags Left = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
        public static TextFormatFlags Right = TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
        public static TextFormatFlags Center = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
    }
}