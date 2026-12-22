using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace QuickZone
{
    /// <summary>
    /// The see-through picture of the zones on one monitor. It is drawn in advance and kept hidden,
    /// so it can appear the moment a drag starts. Clicks and drags go straight through it.
    /// </summary>
    internal sealed class Overlay : NativeWindow, IDisposable
    {
        private const string Hint = "Drop in a zone to snap     Shift: don't snap     Ctrl: cover several zones     E: edit zones";

        public readonly MonitorArea Monitor;
        private readonly List<Rectangle> cells = new List<Rectangle>();
        private readonly int gap;
        private readonly bool showHint;

        private IntPtr memoryDc;
        private IntPtr section;
        private IntPtr previousBitmap;
        private readonly Bitmap surface;
        private Rectangle highlight;
        private bool visible;

        public Overlay(MonitorArea monitor, ZoneNode layout, int gap, bool showHint)
        {
            Monitor = monitor;
            this.gap = gap;
            this.showHint = showHint;
            foreach (var cell in layout.Cells(monitor.WorkArea)) cells.Add(cell.Bounds);

            var area = monitor.WorkArea;
            CreateHandle(new CreateParams
            {
                Caption = "QuickZone zones",
                X = area.X,
                Y = area.Y,
                Width = area.Width,
                Height = area.Height,
                Style = Native.WS_POPUP,
                ExStyle = Native.WS_EX_LAYERED | Native.WS_EX_TRANSPARENT | Native.WS_EX_TOPMOST | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE
            });

            var header = new Native.BITMAPINFOHEADER
            {
                Size = Marshal.SizeOf(typeof(Native.BITMAPINFOHEADER)),
                Width = area.Width,
                Height = -area.Height,
                Planes = 1,
                BitCount = 32
            };
            IntPtr bits;
            memoryDc = Native.CreateCompatibleDC(IntPtr.Zero);
            section = Native.CreateDIBSection(memoryDc, ref header, 0, out bits, IntPtr.Zero, 0);
            if (section == IntPtr.Zero) throw new InvalidOperationException("Windows could not create the zone picture for a " + area.Width + " x " + area.Height + " monitor.");
            previousBitmap = Native.SelectObject(memoryDc, section);
            surface = new Bitmap(area.Width, area.Height, area.Width * 4, PixelFormat.Format32bppPArgb, bits);
            Paint(new Rectangle(Point.Empty, area.Size));
        }

        public bool Visible
        {
            get { return visible; }
            set
            {
                if (value == visible) return;
                visible = value;
                if (value)
                    Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
                else
                    Native.ShowWindow(Handle, Native.SW_HIDE);
            }
        }

        /// <summary>The full cell under a point, or an empty rectangle. The gaps belong to the nearest zone.</summary>
        public Rectangle CellAt(Point point)
        {
            return cells.Find(c => c.Contains(point));
        }

        /// <summary>The rectangle a window gets when it is dropped on these cells.</summary>
        public Rectangle WindowAreaFor(Rectangle cell)
        {
            return ZoneGeometry.WithGap(cell, Monitor.WorkArea, gap);
        }

        /// <summary>Lights up a part of the monitor. Pass an empty rectangle for nothing.</summary>
        public void Highlight(Rectangle cell)
        {
            if (cell == highlight) return;
            var before = highlight;
            highlight = cell;
            if (before.IntersectsWith(cell))
            {
                PaintCell(Rectangle.Union(before, cell));
            }
            else
            {
                PaintCell(before);
                PaintCell(cell);
            }
        }

        public void Dispose()
        {
            DestroyHandle();
            surface.Dispose();
            Native.SelectObject(memoryDc, previousBitmap);
            Native.DeleteObject(section);
            Native.DeleteDC(memoryDc);
        }

        private void PaintCell(Rectangle cell)
        {
            if (cell.IsEmpty) return;
            cell.Offset(-Monitor.WorkArea.X, -Monitor.WorkArea.Y);
            Paint(cell);
        }

        private void Paint(Rectangle dirty)
        {
            var scale = Monitor.Scale;
            using (var g = Graphics.FromImage(surface))
            {
                g.SetClip(dirty);
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.TextRenderingHint = TextRenderingHint.AntiAlias;

                foreach (var cell in cells)
                {
                    if (highlight.Contains(cell)) continue;
                    PaintZone(g, cell, Color.FromArgb(105, 16, 20, 25), Color.FromArgb(190, 255, 255, 255), 2 * scale);
                }
                if (!highlight.IsEmpty) PaintZone(g, highlight, Color.FromArgb(110, Theme.Accent), Theme.Accent, 4 * scale);
                if (showHint) PaintHint(g);
            }
            Push(dirty);
        }

        private void PaintZone(Graphics g, Rectangle cell, Color fill, Color edge, float width)
        {
            var r = WindowAreaFor(cell);
            r.Offset(-Monitor.WorkArea.X, -Monitor.WorkArea.Y);
            var radius = (int)(8 * Monitor.Scale);
            if (r.Width < radius * 2 || r.Height < radius * 2) return;
            Fill(g, r, radius, fill);
            using (var path = Theme.Rounded(RectangleF.Inflate(r, -width / 2, -width / 2), radius))
            using (var pen = new Pen(edge, width)) g.DrawPath(pen, path);
        }

        /// <summary>
        /// Fills a rounded rectangle from plain rectangles and four corners. A zone can be millions of pixels,
        /// and this is several times faster than filling the smooth outline in one go.
        /// </summary>
        private static void Fill(Graphics g, Rectangle r, int radius, Color color)
        {
            var d = radius * 2;
            using (var brush = new SolidBrush(color))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.FillPie(brush, r.Left, r.Top, d, d, 180, 90);
                g.FillPie(brush, r.Right - d, r.Top, d, d, 270, 90);
                g.FillPie(brush, r.Right - d, r.Bottom - d, d, d, 0, 90);
                g.FillPie(brush, r.Left, r.Bottom - d, d, d, 90, 90);
                g.SmoothingMode = SmoothingMode.None;
                g.FillRectangle(brush, r.Left + radius, r.Top, r.Width - d, radius);
                g.FillRectangle(brush, r.Left, r.Top + radius, r.Width, r.Height - d);
                g.FillRectangle(brush, r.Left + radius, r.Bottom - radius, r.Width - d, radius);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.CompositingMode = CompositingMode.SourceOver;
            }
        }

        private void PaintHint(Graphics g)
        {
            var scale = Monitor.Scale;
            using (var font = Theme.Regular(15 * scale))
            using (var brush = new SolidBrush(Theme.Text))
            using (var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                var size = g.MeasureString(Hint, font);
                var width = (int)(size.Width + 36 * scale);
                var height = (int)(size.Height + 18 * scale);
                var box = new Rectangle((surface.Width - width) / 2, surface.Height - height - (int)(28 * scale), width, height);
                Theme.Box(g, box, height / 2f, Color.FromArgb(235, Theme.Background), Color.FromArgb(235, Theme.PanelEdge), scale);
                g.DrawString(Hint, font, brush, box, format);
            }
        }

        /// <summary>Sends only the changed part to the screen, which keeps it quick on very wide monitors.</summary>
        private void Push(Rectangle dirty)
        {
            var size = new Native.SIZE { Width = surface.Width, Height = surface.Height };
            var source = new Native.POINT(0, 0);
            var blend = new Native.BLENDFUNCTION { SourceConstantAlpha = 255, AlphaFormat = 1 };
            var changed = Native.RECT.From(dirty);

            var sizePin = GCHandle.Alloc(size, GCHandleType.Pinned);
            var sourcePin = GCHandle.Alloc(source, GCHandleType.Pinned);
            var blendPin = GCHandle.Alloc(blend, GCHandleType.Pinned);
            var changedPin = GCHandle.Alloc(changed, GCHandleType.Pinned);
            try
            {
                var info = new Native.UPDATELAYEREDWINDOWINFO
                {
                    Size = Marshal.SizeOf(typeof(Native.UPDATELAYEREDWINDOWINFO)),
                    WindowSize = sizePin.AddrOfPinnedObject(),
                    SourceDc = memoryDc,
                    SourcePoint = sourcePin.AddrOfPinnedObject(),
                    Blend = blendPin.AddrOfPinnedObject(),
                    Flags = 2,
                    DirtyRect = changedPin.AddrOfPinnedObject()
                };
                Native.UpdateLayeredWindowIndirect(Handle, ref info);
            }
            finally
            {
                sizePin.Free();
                sourcePin.Free();
                blendPin.Free();
                changedPin.Free();
            }
        }
    }
}
