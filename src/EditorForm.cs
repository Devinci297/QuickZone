using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace QuickZone
{
    /// <summary>
    /// The zone editor. It covers the monitor, so every zone is shown at the size and place it will really have.
    /// </summary>
    internal sealed class EditorForm : Form
    {
        private const int MinimumZone = 160;
        private const int GapStep = 2;

        private const TextFormatFlags Centered = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;

        private enum Glyph
        {
            None,
            SplitColumns,
            SplitRows,
            Remove
        }

        private sealed class Button
        {
            public Rectangle Bounds;
            public string Text;
            public Glyph Glyph;
            public Preset Preset;
            public string Caption;
            public Rectangle CaptionBounds;
            public bool Enabled = true;
            public bool Main;
            public Action Click;
        }

        private sealed class Snapshot
        {
            public ZoneNode Layout;
            public int Gap;
        }

        private readonly MonitorArea monitor;
        private readonly Rectangle canvas;
        private readonly Stack<Snapshot> undo = new Stack<Snapshot>();
        private readonly List<Button> buttons = new List<Button>();
        private readonly Font sizeFont;
        private readonly Font textFont;
        private readonly Font smallFont;

        private Rectangle toolbar;
        private Rectangle gapLabel;
        private Rectangle helpLine;
        private Size toolbarOffset;

        private Button hoveredButton;
        private Button pressedButton;
        private Divider hoveredDivider;
        private Divider draggedDivider;
        private bool dividerMoved;
        private Point? toolbarGrip;
        private int selected = -1;

        public ZoneNode Zones { get; private set; }
        public int Gap { get; private set; }

        public EditorForm(MonitorArea monitor, ZoneNode layout, int gap)
        {
            this.monitor = monitor;
            Zones = layout.Clone();
            Gap = gap;
            canvas = new Rectangle(Point.Empty, monitor.WorkArea.Size);

            sizeFont = Theme.Strong(S(24));
            textFont = Theme.Strong(S(14));
            smallFont = Theme.Regular(S(13));

            Text = "QuickZone: edit zones";
            Icon = AppIcon.Load(SystemInformation.IconSize);
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Bounds = FormBounds();
            BackColor = Theme.Background;
            Opacity = 0.93;
            KeyPreview = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            Arrange();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                sizeFont.Dispose();
                textFont.Dispose();
                smallFont.Dispose();
            }
            base.Dispose(disposing);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            // Windows can rescale a form while it moves to a monitor with another scale. The editor must match the monitor.
            Bounds = FormBounds();
            Activate();
        }

        /// <summary>
        /// With a taskbar that hides itself, the work area is the whole screen. Windows takes a window of exactly
        /// that size for a full-screen game and keeps the taskbar away, so leave one line free.
        /// </summary>
        private Rectangle FormBounds()
        {
            var bounds = monitor.WorkArea;
            if (bounds == Screen.FromRectangle(bounds).Bounds) bounds.Height--;
            return bounds;
        }

        /// <summary>Scales a length that is written for a 100% display.</summary>
        private int S(float length)
        {
            return (int)Math.Round(length * monitor.Scale);
        }

        private Rectangle WindowAreaFor(Rectangle cell)
        {
            return ZoneGeometry.WithGap(cell, canvas, Gap);
        }

        // Layout of the controls

        private void Arrange()
        {
            buttons.Clear();
            ArrangeToolbar();
            var cells = Zones.Cells(canvas);
            if (selected >= cells.Count) selected = -1;
            foreach (var cell in cells) ArrangeZone(cell);
            UpdateHover(PointToClient(Cursor.Position));
            Invalidate();
        }

        private void ArrangeToolbar()
        {
            var presets = Layouts.Presets;
            var pad = S(16);
            var space = S(10);
            var presetSize = new Size(S(120), S(82));
            var controlHeight = S(40);
            var presetsWidth = presets.Count * presetSize.Width + (presets.Count - 1) * space;
            var controlWidths = new[] { S(40), S(100), S(40), S(24), S(84), S(84), S(84) };
            var controlsWidth = controlWidths.Sum() + space * 2;
            var oneRow = presetsWidth + S(32) + controlsWidth + pad * 2 <= canvas.Width - S(24);
            var helpHeight = S(30);

            var width = (oneRow ? presetsWidth + S(32) + controlsWidth : Math.Max(presetsWidth, controlsWidth)) + pad * 2;
            var height = pad * 2 + presetSize.Height + (oneRow ? 0 : controlHeight + space) + helpHeight;
            var home = new Rectangle((canvas.Width - width) / 2, canvas.Bottom - height - S(32), width, height);
            home.Offset(toolbarOffset.Width, toolbarOffset.Height);
            toolbar = ZoneGeometry.KeepInside(home, canvas);

            var x = toolbar.Left + pad;
            var y = toolbar.Top + pad;
            foreach (var preset in presets)
            {
                var chosen = preset;
                buttons.Add(new Button { Bounds = new Rectangle(new Point(x, y), presetSize), Text = preset.Name, Preset = preset, Click = () => Change(() => Zones = chosen.Layout.Clone()) });
                x += presetSize.Width + space;
            }

            x = oneRow ? x - space + S(32) : toolbar.Left + (toolbar.Width - controlsWidth) / 2;
            y = oneRow ? toolbar.Top + pad + (presetSize.Height - controlHeight) / 2 : y + presetSize.Height + space;
            Func<int, Rectangle> next = index =>
            {
                var bounds = new Rectangle(x, y, controlWidths[index], controlHeight);
                x = bounds.Right + (index >= 4 ? space : 0);
                return bounds;
            };
            buttons.Add(new Button { Bounds = next(0), Text = "\u2212", Enabled = Gap > 0, Click = () => Change(() => Gap = Math.Max(0, Gap - GapStep)) });
            gapLabel = next(1);
            buttons.Add(new Button { Bounds = next(2), Text = "+", Enabled = Gap < Settings.MaxGap, Click = () => Change(() => Gap = Math.Min(Settings.MaxGap, Gap + GapStep)) });
            next(3);
            buttons.Add(new Button { Bounds = next(4), Text = "Undo", Enabled = undo.Count > 0, Click = Undo });
            buttons.Add(new Button { Bounds = next(5), Text = "Cancel", Click = () => CloseWith(DialogResult.Cancel) });
            buttons.Add(new Button { Bounds = next(6), Text = "Save", Main = true, Click = () => CloseWith(DialogResult.OK) });

            helpLine = new Rectangle(toolbar.Left + pad, toolbar.Bottom - pad - helpHeight + S(10), toolbar.Width - pad * 2, helpHeight);
        }

        private void ArrangeZone(ZoneCell cell)
        {
            var button = S(44);
            var space = S(8);
            var room = LargestFreePart(WindowAreaFor(cell.Bounds));
            var width = button * 3 + space * 2;
            var top = room.Top + room.Height / 2 - button / 2;
            var left = room.Left + (room.Width - width) / 2;
            var caption = new Rectangle(room.Left, top + button + S(4), room.Width, S(24));
            var node = cell.Node;

            AddZoneButton(new Rectangle(left, top, button, button), Glyph.SplitColumns, "Split side by side (C)", caption, CanSplit(cell, SplitKind.Columns), () => SplitZone(node, SplitKind.Columns));
            AddZoneButton(new Rectangle(left + button + space, top, button, button), Glyph.SplitRows, "Split top and bottom (R)", caption, CanSplit(cell, SplitKind.Rows), () => SplitZone(node, SplitKind.Rows));
            AddZoneButton(new Rectangle(left + (button + space) * 2, top, button, button), Glyph.Remove, "Remove zone (Delete)", caption, !Zones.IsZone, () => RemoveZone(node));
        }

        private void AddZoneButton(Rectangle bounds, Glyph glyph, string caption, Rectangle captionBounds, bool enabled, Action click)
        {
            buttons.Add(new Button { Bounds = bounds, Glyph = glyph, Caption = caption, CaptionBounds = captionBounds, Enabled = enabled, Click = click });
        }

        /// <summary>The part of a zone the toolbar does not cover, so that its buttons stay reachable.</summary>
        private Rectangle LargestFreePart(Rectangle zone)
        {
            var blocked = Rectangle.Inflate(toolbar, S(8), S(8));
            if (!zone.IntersectsWith(blocked)) return zone;
            var parts = new[]
            {
                Rectangle.FromLTRB(zone.Left, zone.Top, zone.Right, Math.Max(zone.Top, blocked.Top)),
                Rectangle.FromLTRB(zone.Left, Math.Min(zone.Bottom, blocked.Bottom), zone.Right, zone.Bottom),
                Rectangle.FromLTRB(zone.Left, zone.Top, Math.Max(zone.Left, blocked.Left), zone.Bottom),
                Rectangle.FromLTRB(Math.Min(zone.Right, blocked.Right), zone.Top, zone.Right, zone.Bottom)
            };
            var needed = new Size(S(148), S(44));
            var fitting = parts.Where(p => p.Width >= needed.Width && p.Height >= needed.Height).OrderByDescending(p => (long)p.Width * p.Height).ToList();
            return fitting.Count > 0 ? fitting[0] : zone;
        }

        // Changes

        private bool CanSplit(ZoneCell cell, SplitKind kind)
        {
            return (kind == SplitKind.Columns ? cell.Bounds.Width : cell.Bounds.Height) >= S(MinimumZone) * 2;
        }

        private void SplitZone(ZoneNode zone, SplitKind kind)
        {
            Change(() => Zones.SplitZone(zone, kind));
        }

        private void RemoveZone(ZoneNode zone)
        {
            Change(() => Zones.RemoveZone(zone));
        }

        private void Change(Action action)
        {
            Remember();
            action();
            Arrange();
        }

        private void Remember()
        {
            undo.Push(new Snapshot { Layout = Zones.Clone(), Gap = Gap });
        }

        private void Undo()
        {
            if (undo.Count == 0) return;
            var last = undo.Pop();
            Zones = last.Layout;
            Gap = last.Gap;
            Arrange();
        }

        private void CloseWith(DialogResult result)
        {
            DialogResult = result;
            Close();
        }

        // Mouse and keyboard

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (draggedDivider != null)
            {
                DragDividerTo(draggedDivider.Vertical ? e.X : e.Y);
            }
            else if (toolbarGrip.HasValue)
            {
                toolbarOffset += new Size(e.X - toolbarGrip.Value.X, e.Y - toolbarGrip.Value.Y);
                toolbarGrip = e.Location;
                Arrange();
            }
            else
            {
                UpdateHover(e.Location);
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            selected = -1;
            UpdateHover(e.Location);
            pressedButton = hoveredButton;
            if (pressedButton != null) return;

            if (toolbar.Contains(e.Location))
            {
                toolbarGrip = e.Location;
            }
            else if (hoveredDivider != null)
            {
                draggedDivider = hoveredDivider;
                dividerMoved = false;
            }
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            var pressed = pressedButton;
            pressedButton = null;
            toolbarGrip = null;
            draggedDivider = null;

            if (pressed != null && pressed.Enabled && pressed.Bounds.Contains(e.Location)) pressed.Click();
            else Arrange();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            UpdateHover(new Point(-1, -1));
        }

        protected override bool ProcessCmdKey(ref Message message, Keys key)
        {
            var cells = Zones.Cells(canvas);
            var zone = selected >= 0 ? cells[selected] : (ZoneCell?)null;
            switch (key)
            {
                case Keys.Escape:
                    CloseWith(DialogResult.Cancel);
                    return true;
                case Keys.Enter:
                    CloseWith(DialogResult.OK);
                    return true;
                case Keys.Control | Keys.Z:
                    Undo();
                    return true;
                case Keys.Tab:
                    SelectZone((selected + 1) % cells.Count);
                    return true;
                case Keys.Shift | Keys.Tab:
                    SelectZone(selected <= 0 ? cells.Count - 1 : selected - 1);
                    return true;
                case Keys.C:
                    if (zone.HasValue && CanSplit(zone.Value, SplitKind.Columns)) SplitZone(zone.Value.Node, SplitKind.Columns);
                    return true;
                case Keys.R:
                    if (zone.HasValue && CanSplit(zone.Value, SplitKind.Rows)) SplitZone(zone.Value.Node, SplitKind.Rows);
                    return true;
                case Keys.Delete:
                    if (zone.HasValue && cells.Count > 1) RemoveZone(zone.Value.Node);
                    return true;
            }
            return base.ProcessCmdKey(ref message, key);
        }

        private void SelectZone(int index)
        {
            selected = index;
            Invalidate();
        }

        private void DragDividerTo(int position)
        {
            if (!dividerMoved) Remember();
            dividerMoved = true;
            ZoneNode.MoveDivider(draggedDivider, Magnetic(position), S(MinimumZone));
            Arrange();
            // The nodes stay the same while dragging, but the line has a new position.
            hoveredDivider = draggedDivider;
        }

        /// <summary>Pulls a divider to simple fractions of the monitor and in line with the other dividers.</summary>
        private int Magnetic(int position)
        {
            var length = draggedDivider.Vertical ? canvas.Width : canvas.Height;
            var fractions = new[] { 1 / 5.0, 1 / 4.0, 1 / 3.0, 2 / 5.0, 1 / 2.0, 3 / 5.0, 2 / 3.0, 3 / 4.0, 4 / 5.0 };
            var others = Zones.Dividers(canvas)
                .Where(d => d.Vertical == draggedDivider.Vertical && !(d.Node == draggedDivider.Node && d.Index == draggedDivider.Index))
                .Select(d => d.Position);
            var nearest = fractions.Select(f => (int)Math.Round(f * length)).Concat(others).OrderBy(p => Math.Abs(p - position)).First();
            return Math.Abs(nearest - position) <= S(8) ? nearest : position;
        }

        private void UpdateHover(Point at)
        {
            var button = buttons.FirstOrDefault(b => b.Bounds.Contains(at));
            var divider = button == null && !toolbar.Contains(at) ? DividerAt(at) : null;
            Cursor = divider != null ? (divider.Vertical ? Cursors.SizeWE : Cursors.SizeNS)
                : button != null && button.Enabled ? Cursors.Hand
                : button == null && toolbar.Contains(at) ? Cursors.SizeAll
                : Cursors.Default;
            var same = button == hoveredButton && SameDivider(divider, hoveredDivider);
            hoveredButton = button;
            hoveredDivider = divider;
            if (!same) Invalidate();
        }

        private Divider DividerAt(Point at)
        {
            var reach = Math.Max(S(8), Gap / 2);
            return Zones.Dividers(canvas).FirstOrDefault(d => HitArea(d, reach).Contains(at));
        }

        private static bool SameDivider(Divider a, Divider b)
        {
            return a == b || (a != null && b != null && a.Node == b.Node && a.Index == b.Index);
        }

        private static Rectangle HitArea(Divider d, int reach)
        {
            return d.Vertical
                ? new Rectangle(d.Position - reach, d.Span.Top, reach * 2, d.Span.Height)
                : new Rectangle(d.Span.Left, d.Position - reach, d.Span.Width, reach * 2);
        }

        // Painting

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.Half;

            var cells = Zones.Cells(canvas);
            for (var i = 0; i < cells.Count; i++) PaintZone(g, cells[i], i == selected);
            foreach (var divider in Zones.Dividers(canvas)) PaintDivider(g, divider);
            foreach (var button in buttons.Where(b => b.Glyph != Glyph.None)) PaintButton(g, button);

            Theme.Box(g, toolbar, S(14), Theme.Panel, Theme.PanelEdge, monitor.Scale);
            foreach (var button in buttons.Where(b => b.Glyph == Glyph.None)) PaintButton(g, button);
            TextRenderer.DrawText(g, "Gap " + Gap + " px", textFont, gapLabel, Theme.Text, Centered);
            TextRenderer.DrawText(g, "Drag the lines between zones to resize them. Drag this panel if it is in the way.", smallFont, helpLine, Theme.Muted, Centered | TextFormatFlags.EndEllipsis);
        }

        private void PaintZone(Graphics g, ZoneCell cell, bool isSelected)
        {
            var r = WindowAreaFor(cell.Bounds);
            Theme.Box(g, r, S(8), Theme.Zone, isSelected ? Theme.Accent : Theme.ZoneEdge, (isSelected ? 3 : 1.5f) * monitor.Scale);

            var room = LargestFreePart(r);
            var label = new Rectangle(room.Left, room.Top + room.Height / 2 - S(22) - S(44), room.Width, S(36));
            if (label.Top >= room.Top) TextRenderer.DrawText(g, r.Width + " \u00D7 " + r.Height, sizeFont, label, Theme.Text, Centered);
        }

        private void PaintDivider(Graphics g, Divider divider)
        {
            var active = SameDivider(divider, draggedDivider ?? hoveredDivider);
            var color = active ? Theme.Accent : Theme.Muted;
            var half = active ? S(2) : S(1.5f);
            var span = divider.Span;
            var grip = S(56);
            var line = divider.Vertical
                ? new Rectangle(divider.Position - half, active ? span.Top : span.Top + (span.Height - grip) / 2, half * 2, active ? span.Height : grip)
                : new Rectangle(active ? span.Left : span.Left + (span.Width - grip) / 2, divider.Position - half, active ? span.Width : grip, half * 2);
            Theme.Box(g, line, half, color, color, 0);
        }

        private void PaintButton(Graphics g, Button button)
        {
            var hot = button == hoveredButton && button.Enabled;
            var fill = button.Main ? Theme.Accent : hot ? Theme.ControlHover : Theme.Control;
            var ink = button.Main ? Theme.OnAccent : button.Enabled ? Theme.Text : Theme.Disabled;
            Theme.Box(g, button.Bounds, S(8), fill, hot ? (button.Main ? Theme.Text : Theme.Accent) : fill, 1.5f * monitor.Scale);

            if (button.Preset != null)
            {
                PaintPreset(g, button, hot);
            }
            else if (button.Glyph != Glyph.None)
            {
                PaintIcon(g, button, ink);
                if (button == hoveredButton) TextRenderer.DrawText(g, button.Caption, smallFont, button.CaptionBounds, button.Enabled ? Theme.Muted : Theme.Disabled, Centered);
            }
            else
            {
                TextRenderer.DrawText(g, button.Text, textFont, button.Bounds, ink, Centered);
            }
        }

        private void PaintPreset(Graphics g, Button button, bool hot)
        {
            var b = button.Bounds;
            var picture = new Rectangle(b.Left + S(12), b.Top + S(12), b.Width - S(24), S(38));
            foreach (var cell in button.Preset.Layout.Cells(picture))
                Theme.Box(g, ZoneGeometry.WithGap(cell.Bounds, Rectangle.Empty, S(3)), S(2), hot ? Theme.Accent : Theme.Muted, Color.Empty, 0);
            var label = Rectangle.FromLTRB(b.Left, picture.Bottom + S(4), b.Right, b.Bottom - S(4));
            TextRenderer.DrawText(g, button.Text, smallFont, label, Theme.Text, Centered);
        }

        private void PaintIcon(Graphics g, Button button, Color ink)
        {
            var size = S(20);
            var r = new Rectangle(button.Bounds.Left + (button.Bounds.Width - size) / 2, button.Bounds.Top + (button.Bounds.Height - size) / 2, size, size);
            using (var pen = new Pen(ink, 1.8f * monitor.Scale) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            using (var frame = Theme.Rounded(r, S(3)))
            {
                switch (button.Glyph)
                {
                    case Glyph.SplitColumns:
                        g.DrawPath(pen, frame);
                        g.DrawLine(pen, r.Left + size / 2f, r.Top, r.Left + size / 2f, r.Bottom);
                        break;
                    case Glyph.SplitRows:
                        g.DrawPath(pen, frame);
                        g.DrawLine(pen, r.Left, r.Top + size / 2f, r.Right, r.Top + size / 2f);
                        break;
                    case Glyph.Remove:
                        var inset = size * 0.15f;
                        g.DrawLine(pen, r.Left + inset, r.Top + inset, r.Right - inset, r.Bottom - inset);
                        g.DrawLine(pen, r.Right - inset, r.Top + inset, r.Left + inset, r.Bottom - inset);
                        break;
                }
            }
        }
    }
}
