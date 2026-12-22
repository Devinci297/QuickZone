using System.Collections.Generic;
using System.Drawing;

namespace QuickZone
{
    public sealed class Preset
    {
        public readonly string Name;
        public readonly ZoneNode Layout;

        public Preset(string name, ZoneNode layout)
        {
            Name = name;
            Layout = layout;
        }
    }

    public static class Layouts
    {
        public static readonly IList<Preset> Presets = new[]
        {
            new Preset("Halves", ZoneNode.Columns(1, 1)),
            new Preset("Thirds", ZoneNode.Columns(1, 1, 1)),
            new Preset("Wide center", ZoneNode.Columns(1, 2, 1)),
            new Preset("Quarters", ZoneNode.Columns(1, 1, 1, 1)),
            new Preset("Main and stack", ZoneNode.Of(SplitKind.Columns, new double[] { 2, 1 }, ZoneNode.Zone(), ZoneNode.Rows(1, 1))),
            new Preset("Center and stacks", ZoneNode.Of(SplitKind.Columns, new double[] { 1, 2, 1 }, ZoneNode.Rows(1, 1), ZoneNode.Zone(), ZoneNode.Rows(1, 1)))
        };

        /// <summary>What a monitor gets before anyone has edited it.</summary>
        public static ZoneNode DefaultFor(Rectangle area)
        {
            if (area.Height > area.Width) return ZoneNode.Rows(1, 1);
            var ultrawide = area.Width >= area.Height * 2;
            return ultrawide ? ZoneNode.Columns(1, 2, 1) : ZoneNode.Columns(1, 1);
        }
    }

    public static class ZoneGeometry
    {
        /// <summary>
        /// Shrinks a cell so that the space between two windows, and between a window and the screen edge, is the gap.
        /// </summary>
        public static Rectangle WithGap(Rectangle cell, Rectangle area, int gap)
        {
            var before = gap / 2;
            var after = gap - before;
            var left = cell.Left + (cell.Left == area.Left ? gap : after);
            var top = cell.Top + (cell.Top == area.Top ? gap : after);
            var right = cell.Right - (cell.Right == area.Right ? gap : before);
            var bottom = cell.Bottom - (cell.Bottom == area.Bottom ? gap : before);
            return Rectangle.FromLTRB(left, top, right, bottom);
        }

        /// <summary>
        /// Where the window's outer rectangle must go so that its visible frame fills <paramref name="target"/>.
        /// Windows 10 and 11 windows have invisible resize borders outside the frame you can see.
        /// </summary>
        public static Rectangle OuterFor(Rectangle target, Rectangle outer, Rectangle visible)
        {
            return Rectangle.FromLTRB(
                target.Left - (visible.Left - outer.Left),
                target.Top - (visible.Top - outer.Top),
                target.Right + (outer.Right - visible.Right),
                target.Bottom + (outer.Bottom - visible.Bottom));
        }

        /// <summary>Moves a rectangle, without resizing it, so that as much as possible is inside the area.</summary>
        public static Rectangle KeepInside(Rectangle rect, Rectangle area)
        {
            var x = rect.Width >= area.Width ? area.Left : System.Math.Max(area.Left, System.Math.Min(rect.Left, area.Right - rect.Width));
            var y = rect.Height >= area.Height ? area.Top : System.Math.Max(area.Top, System.Math.Min(rect.Top, area.Bottom - rect.Height));
            return new Rectangle(x, y, rect.Width, rect.Height);
        }

        public static Rectangle CenterIn(Size size, Rectangle target)
        {
            return new Rectangle(target.Left + (target.Width - size.Width) / 2, target.Top + (target.Height - size.Height) / 2, size.Width, size.Height);
        }
    }
}
