using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace QuickZone.Tests
{
    internal static class Program
    {
        private static readonly Rectangle Wide = new Rectangle(0, 0, 5120, 1392);
        private static int failures;

        private static int Main()
        {
            Run("Every ready-made layout fills odd-sized monitors exactly", () =>
            {
                foreach (var preset in Layouts.Presets)
                    foreach (var area in new[] { Wide, new Rectangle(-1921, 37, 3439, 1399), new Rectangle(0, 0, 1080, 1877) })
                        FillsExactly(preset.Layout, area);
            });

            Run("Random editing never leaves holes, overlaps or an invalid tree", () =>
            {
                var random = new Random(7);
                for (var round = 0; round < 300; round++)
                {
                    var layout = ZoneNode.Zone();
                    for (var step = 0; step < 40; step++)
                    {
                        var cells = layout.Cells(Wide);
                        var cell = cells[random.Next(cells.Count)];
                        var kind = random.Next(2) == 0 ? SplitKind.Columns : SplitKind.Rows;
                        var length = kind == SplitKind.Columns ? cell.Bounds.Width : cell.Bounds.Height;
                        var dividers = layout.Dividers(Wide);
                        var action = random.Next(5);
                        if (action < 2 && length >= 320) layout.SplitZone(cell.Node, kind);
                        else if (action == 2) layout.RemoveZone(cell.Node);
                        else if (dividers.Count > 0) ZoneNode.MoveDivider(dividers[random.Next(dividers.Count)], random.Next(Wide.Width), 160);

                        Check(layout.IsValid(), "tree is invalid");
                        FillsExactly(layout, Wide);
                        Check(layout.Cells(Wide).All(c => c.Bounds.Width >= 158 && c.Bounds.Height >= 158), "a zone is below the minimum size");
                    }
                }
            });

            Run("Splitting a column again keeps the columns in one list", () =>
            {
                var layout = ZoneNode.Columns(1, 1);
                layout.SplitZone(layout.Children[0], SplitKind.Columns);
                Equal(3, layout.Children.Count);
                Equal("1280,1280,2560", string.Join(",", layout.Cells(Wide).Select(c => c.Bounds.Width)));
            });

            Run("Removing a zone gives its space to its neighbour", () =>
            {
                var layout = ZoneNode.Columns(1, 2, 1);
                layout.RemoveZone(layout.Children[2]);
                Equal("1280,3840", string.Join(",", layout.Cells(Wide).Select(c => c.Bounds.Width)));
            });

            Run("The last zone cannot be removed", () =>
            {
                var layout = ZoneNode.Zone();
                layout.RemoveZone(layout);
                Equal(1, layout.Cells(Wide).Count);
            });

            Run("The gap is the same between windows and at the edges", () =>
            {
                foreach (var gap in new[] { 0, 1, 7, 8, 40 })
                {
                    var spots = ZoneNode.Columns(1, 2, 1).Cells(Wide).Select(c => ZoneGeometry.WithGap(c.Bounds, Wide, gap)).ToList();
                    Equal(gap, spots[0].Left);
                    Equal(gap, spots[0].Top);
                    Equal(gap, spots[1].Left - spots[0].Right);
                    Equal(gap, spots[2].Left - spots[1].Right);
                    Equal(gap, Wide.Right - spots[2].Right);
                    Equal(gap, Wide.Bottom - spots[2].Bottom);
                }
            });

            Run("The invisible borders of Windows 11 windows are taken into account", () =>
            {
                var visible = new Rectangle(107, 100, 800, 593);
                var outer = new Rectangle(100, 100, 814, 600);
                Equal(new Rectangle(1, 8, 1282, 1431), ZoneGeometry.OuterFor(new Rectangle(8, 8, 1268, 1424), outer, visible));
            });

            Run("A new wide monitor starts with a wide center zone", () =>
            {
                Equal(3, Layouts.DefaultFor(Wide).Children.Count);
                Equal(2, Layouts.DefaultFor(new Rectangle(0, 0, 1920, 1032)).Children.Count);
                Equal(SplitKind.Rows, Layouts.DefaultFor(new Rectangle(0, 0, 1080, 1872)).Split);
            });

            Run("Damaged layouts are refused", () =>
            {
                Check(!new ZoneNode { Split = SplitKind.Columns }.IsValid(), "split without children");
                Check(!new ZoneNode { Split = SplitKind.Columns, Sizes = new List<double> { 0.5, 0.9 }, Children = { ZoneNode.Zone(), ZoneNode.Zone() } }.IsValid(), "sizes above 100%");
                Check(!new ZoneNode { Sizes = null }.IsValid(), "no sizes");
            });

            Console.WriteLine(failures == 0 ? "All passed." : failures + " failed.");
            return failures == 0 ? 0 : 1;
        }

        private static void FillsExactly(ZoneNode layout, Rectangle area)
        {
            var cells = layout.Cells(area).Select(c => c.Bounds).ToList();
            Equal((long)area.Width * area.Height, cells.Sum(c => (long)c.Width * c.Height));
            Check(cells.All(c => area.Contains(c)), "a zone is outside the monitor");
            for (var i = 0; i < cells.Count; i++)
                for (var j = i + 1; j < cells.Count; j++)
                    Check(!cells[i].IntersectsWith(cells[j]), "zones overlap");
        }

        private static void Run(string name, Action test)
        {
            try
            {
                test();
                Console.WriteLine("PASS  " + name);
            }
            catch (Exception e)
            {
                failures++;
                Console.WriteLine("FAIL  " + name + ": " + e.Message);
            }
        }

        private static void Equal(object expected, object actual)
        {
            Check(Equals(expected, actual), "expected " + expected + ", got " + actual);
        }

        private static void Check(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }
    }
}
