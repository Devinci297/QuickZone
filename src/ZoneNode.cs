using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace QuickZone
{
    public enum SplitKind
    {
        None,
        Columns,
        Rows
    }

    /// <summary>
    /// A monitor layout. A node is either one zone (no children) or a row/column of child nodes.
    /// Because every split divides its parent completely, zones can never overlap or leave holes.
    /// </summary>
    public sealed class ZoneNode
    {
        public SplitKind Split { get; set; }

        /// <summary>Share of the parent each child takes. Same length as Children, sums to 1.</summary>
        public List<double> Sizes { get; set; }

        public List<ZoneNode> Children { get; set; }

        public ZoneNode()
        {
            Sizes = new List<double>();
            Children = new List<ZoneNode>();
        }

        internal bool IsZone
        {
            get { return Split == SplitKind.None; }
        }

        public static ZoneNode Zone()
        {
            return new ZoneNode();
        }

        public static ZoneNode Columns(params double[] weights)
        {
            return Of(SplitKind.Columns, weights, weights.Select(w => Zone()).ToArray());
        }

        public static ZoneNode Rows(params double[] weights)
        {
            return Of(SplitKind.Rows, weights, weights.Select(w => Zone()).ToArray());
        }

        public static ZoneNode Of(SplitKind split, double[] weights, params ZoneNode[] children)
        {
            var total = weights.Sum();
            return new ZoneNode
            {
                Split = split,
                Sizes = weights.Select(w => w / total).ToList(),
                Children = children.ToList()
            };
        }

        public ZoneNode Clone()
        {
            return new ZoneNode
            {
                Split = Split,
                Sizes = new List<double>(Sizes),
                Children = Children.Select(c => c.Clone()).ToList()
            };
        }

        /// <summary>True when the tree can be used. Settings files can be edited by hand, so check them.</summary>
        public bool IsValid()
        {
            if (Sizes == null || Children == null) return false;
            if (IsZone) return Children.Count == 0;
            return Children.Count >= 2
                && Sizes.Count == Children.Count
                && Sizes.All(s => s > 0 && s <= 1)
                && Math.Abs(Sizes.Sum() - 1) < 0.001
                && Children.All(c => c != null && c.IsValid());
        }

        /// <summary>Every zone with its rectangle inside <paramref name="area"/>, in reading order.</summary>
        public List<ZoneCell> Cells(Rectangle area)
        {
            var cells = new List<ZoneCell>();
            Walk(area, (node, rect) => { if (node.IsZone) cells.Add(new ZoneCell(node, rect)); });
            return cells;
        }

        /// <summary>Every line between two neighbours that can be dragged.</summary>
        public List<Divider> Dividers(Rectangle area)
        {
            var dividers = new List<Divider>();
            Walk(area, (node, rect) =>
            {
                if (node.IsZone) return;
                var parts = node.ChildRects(rect);
                for (var i = 0; i < parts.Length - 1; i++)
                    dividers.Add(new Divider(node, i, Rectangle.Union(parts[i], parts[i + 1]), node.Split == SplitKind.Columns ? parts[i].Right : parts[i].Bottom));
            });
            return dividers;
        }

        /// <summary>Splits <paramref name="zone"/> into two equal halves and returns the first half.</summary>
        public ZoneNode SplitZone(ZoneNode zone, SplitKind kind)
        {
            var parent = ParentOf(zone);
            if (parent != null && parent.Split == kind)
            {
                // Same direction as the parent: add a sibling, so all the columns stay side by side in one list.
                var at = parent.Children.IndexOf(zone);
                var half = parent.Sizes[at] / 2;
                parent.Sizes[at] = half;
                parent.Sizes.Insert(at + 1, half);
                parent.Children.Insert(at + 1, Zone());
                return zone;
            }

            zone.Split = kind;
            zone.Sizes = new List<double> { 0.5, 0.5 };
            zone.Children = new List<ZoneNode> { Zone(), Zone() };
            return zone.Children[0];
        }

        /// <summary>Removes a zone and gives its space to the zone before it (or after it, for the first one).</summary>
        public void RemoveZone(ZoneNode zone)
        {
            var parent = ParentOf(zone);
            if (parent == null) return;

            var at = parent.Children.IndexOf(zone);
            var heir = at > 0 ? at - 1 : 1;
            parent.Sizes[heir] += parent.Sizes[at];
            parent.Children.RemoveAt(at);
            parent.Sizes.RemoveAt(at);
            if (parent.Children.Count > 1) return;

            // One child left: the split has no purpose any more, so the child takes its place.
            var only = parent.Children[0];
            parent.Split = only.Split;
            parent.Sizes = only.Sizes;
            parent.Children = only.Children;
            MergeIntoGrandparent(parent);
        }

        /// <summary>
        /// Moves a divider to <paramref name="position"/> (screen pixels), or as close as the minimum zone size allows.
        /// </summary>
        public static void MoveDivider(Divider divider, int position, int minimum)
        {
            var node = divider.Node;
            var span = divider.Span;
            var columns = node.Split == SplitKind.Columns;
            var start = columns ? span.Left : span.Top;
            var length = columns ? span.Width : span.Height;
            var before = (int)Math.Ceiling(node.Children[divider.Index].MinimumLength(node.Split, minimum));
            var after = (int)Math.Ceiling(node.Children[divider.Index + 1].MinimumLength(node.Split, minimum));
            if (length < before + after) return;

            var offset = Math.Max(before, Math.Min(length - after, position - start));
            var both = node.Sizes[divider.Index] + node.Sizes[divider.Index + 1];
            node.Sizes[divider.Index] = both * offset / length;
            node.Sizes[divider.Index + 1] = both - node.Sizes[divider.Index];
        }

        /// <summary>The shortest this node can get before one of the zones in it is below the minimum.</summary>
        private double MinimumLength(SplitKind along, int minimum)
        {
            if (IsZone) return minimum;
            return Children.Select((c, i) => c.MinimumLength(along, minimum) / (Split == along ? Sizes[i] : 1)).Max();
        }

        private void MergeIntoGrandparent(ZoneNode node)
        {
            var parent = ParentOf(node);
            if (parent == null || node.IsZone || parent.Split != node.Split) return;

            var at = parent.Children.IndexOf(node);
            var share = parent.Sizes[at];
            parent.Children.RemoveAt(at);
            parent.Sizes.RemoveAt(at);
            parent.Children.InsertRange(at, node.Children);
            parent.Sizes.InsertRange(at, node.Sizes.Select(s => s * share));
        }

        private ZoneNode ParentOf(ZoneNode target)
        {
            if (Children.Contains(target)) return this;
            return Children.Select(c => c.ParentOf(target)).FirstOrDefault(p => p != null);
        }

        private void Walk(Rectangle area, Action<ZoneNode, Rectangle> visit)
        {
            visit(this, area);
            if (IsZone) return;
            var parts = ChildRects(area);
            for (var i = 0; i < parts.Length; i++) Children[i].Walk(parts[i], visit);
        }

        /// <summary>Rounds the running total, not each size, so the parts always add up to the parent exactly.</summary>
        private Rectangle[] ChildRects(Rectangle area)
        {
            var rects = new Rectangle[Children.Count];
            var length = Split == SplitKind.Columns ? area.Width : area.Height;
            var sum = 0.0;
            var from = 0;
            for (var i = 0; i < rects.Length; i++)
            {
                sum += Sizes[i];
                var to = i == rects.Length - 1 ? length : (int)Math.Round(sum * length);
                rects[i] = Split == SplitKind.Columns
                    ? new Rectangle(area.Left + from, area.Top, to - from, area.Height)
                    : new Rectangle(area.Left, area.Top + from, area.Width, to - from);
                from = to;
            }
            return rects;
        }
    }

    public struct ZoneCell
    {
        public readonly ZoneNode Node;
        public readonly Rectangle Bounds;

        public ZoneCell(ZoneNode node, Rectangle bounds)
        {
            Node = node;
            Bounds = bounds;
        }
    }

    public sealed class Divider
    {
        public readonly ZoneNode Node;

        /// <summary>The divider sits between child Index and child Index + 1.</summary>
        public readonly int Index;

        /// <summary>The two neighbours together: the space the divider can move in.</summary>
        public readonly Rectangle Span;

        public readonly int Position;

        public Divider(ZoneNode node, int index, Rectangle span, int position)
        {
            Node = node;
            Index = index;
            Span = span;
            Position = position;
        }

        public bool Vertical
        {
            get { return Node.Split == SplitKind.Columns; }
        }
    }
}
