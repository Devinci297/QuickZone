using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace QuickZone
{
    internal static class Theme
    {
        public static readonly Color Accent = Color.FromArgb(255, 176, 32);
        public static readonly Color OnAccent = Color.FromArgb(26, 18, 0);
        public static readonly Color Background = Color.FromArgb(16, 20, 25);
        public static readonly Color Panel = Color.FromArgb(37, 45, 54);
        public static readonly Color PanelEdge = Color.FromArgb(72, 86, 101);
        public static readonly Color Zone = Color.FromArgb(27, 33, 40);
        public static readonly Color ZoneEdge = Color.FromArgb(66, 79, 93);
        public static readonly Color Control = Color.FromArgb(52, 63, 75);
        public static readonly Color ControlHover = Color.FromArgb(74, 89, 105);
        public static readonly Color Text = Color.FromArgb(240, 244, 248);
        public static readonly Color Muted = Color.FromArgb(168, 181, 194);
        public static readonly Color Disabled = Color.FromArgb(98, 111, 124);

        public static Font Regular(float pixels)
        {
            return new Font("Segoe UI", pixels, FontStyle.Regular, GraphicsUnit.Pixel);
        }

        public static Font Strong(float pixels)
        {
            return new Font("Segoe UI Semibold", pixels, FontStyle.Regular, GraphicsUnit.Pixel);
        }

        public static GraphicsPath Rounded(RectangleF r, float radius)
        {
            var d = Math.Max(1, Math.Min(radius * 2, Math.Min(r.Width, r.Height)));
            var path = new GraphicsPath();
            path.AddArc(r.Left, r.Top, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Top, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        /// <summary>A rounded box whose border lies completely inside the rectangle.</summary>
        public static void Box(Graphics g, Rectangle r, float radius, Color fill, Color edge, float edgeWidth)
        {
            if (r.Width <= 0 || r.Height <= 0) return;
            var inner = RectangleF.Inflate(r, -edgeWidth / 2, -edgeWidth / 2);
            using (var path = Rounded(inner, radius))
            using (var brush = new SolidBrush(fill))
            {
                g.FillPath(brush, path);
                if (edgeWidth <= 0) return;
                using (var pen = new Pen(edge, edgeWidth)) g.DrawPath(pen, path);
            }
        }
    }
}
