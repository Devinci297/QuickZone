using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace QuickZone
{
    /// <summary>Shows the zones during a drag and puts the window in the chosen zone afterwards.</summary>
    internal sealed class SnapController : IDisposable
    {
        /// <summary>A shaky click on a title bar must not snap the window, so a drop counts only after this distance.</summary>
        private const int ArmDistance = 16;

        /// <summary>Windows' own edge snapping or the app itself can move the window just after the drop.</summary>
        private const int CheckDelay = 150;

        private sealed class SnappedWindow
        {
            public uint Process;
            public Size SizeBefore;
            public Size SizeAfter;
        }

        private readonly Settings settings;
        private readonly DragWatcher watcher = new DragWatcher();
        private readonly Dictionary<IntPtr, SnappedWindow> snapped = new Dictionary<IntPtr, SnappedWindow>();
        private readonly Timer check = new Timer { Interval = CheckDelay };
        private List<Overlay> overlays = new List<Overlay>();
        private Action pendingCheck;

        private Point startedAt;
        private bool armed;
        private Size draggedSize;
        private Overlay target;
        private Rectangle targetCell;
        private Rectangle spanStart;

        /// <summary>The window title is passed along, for the message to the person.</summary>
        public event Action<string> SnapNotAllowed;

        /// <summary>The person asked for the editor during a drag.</summary>
        public event Action EditRequested;

        public SnapController(Settings settings)
        {
            this.settings = settings;
            watcher.Started += OnStarted;
            watcher.Moved += OnMoved;
            watcher.Ended += OnEnded;
            watcher.EditRequested += delegate { EditRequested(); };
            check.Tick += delegate { RunCheck(); };
            Rebuild();
        }

        public bool Enabled
        {
            get { return watcher.Enabled; }
            set { watcher.Enabled = value; }
        }

        /// <summary>Draws the zones again. Needed after a change to the layouts, the gap or the monitors.</summary>
        public void Rebuild()
        {
            var old = overlays;
            overlays = Monitors.All().Select(m => new Overlay(m, settings.LayoutFor(m), settings.Gap, settings.HintsLeft > 0)).ToList();
            target = null;
            foreach (var overlay in old) overlay.Dispose();
        }

        public void Dispose()
        {
            watcher.Dispose();
            check.Dispose();
            foreach (var overlay in overlays) overlay.Dispose();
        }

        private void OnStarted(IntPtr window)
        {
            if (MonitorsChanged()) Rebuild();
            RunCheck();
            startedAt = Native.CursorPosition();
            armed = false;
            spanStart = Rectangle.Empty;
            draggedSize = Native.VisibleBounds(window).Size;
            ShowOverlays(!Native.IsKeyDown(Native.VK_SHIFT));
        }

        private void OnMoved(IntPtr window)
        {
            draggedSize = Native.VisibleBounds(window).Size;
            Aim();
            ShowOverlays(!Native.IsKeyDown(Native.VK_SHIFT));
            foreach (var overlay in overlays) overlay.Highlight(overlay == target ? targetCell : Rectangle.Empty);
        }

        /// <summary>Works out where the window goes if it is dropped now.</summary>
        private void Aim()
        {
            var cursor = Native.CursorPosition();
            if (!armed)
            {
                var overlay = overlays.FirstOrDefault(o => o.Monitor.WorkArea.Contains(cursor));
                var distance = ArmDistance * (overlay == null ? 1 : overlay.Monitor.Scale);
                armed = Math.Abs(cursor.X - startedAt.X) + Math.Abs(cursor.Y - startedAt.Y) >= distance;
            }

            var hovered = !armed || Native.IsKeyDown(Native.VK_SHIFT) ? null : overlays.FirstOrDefault(o => !o.CellAt(cursor).IsEmpty);
            var cell = hovered == null ? Rectangle.Empty : hovered.CellAt(cursor);

            if (hovered == null || hovered != target || !Native.IsKeyDown(Native.VK_CONTROL)) spanStart = cell;
            if (!cell.IsEmpty) cell = Rectangle.Union(spanStart, cell);

            target = hovered;
            targetCell = cell;
        }

        private void OnEnded(IntPtr window, bool cancelled)
        {
            // The mouse can travel between the last timer tick and the drop.
            if (!cancelled) Aim();
            var overlay = target;
            var cell = targetCell;
            target = null;

            ShowOverlays(false);
            if (!cancelled)
            {
                if (overlay != null) Snap(window, overlay, cell);
                else if (armed) RestoreSize(window);
            }

            // Last, because the window should not wait for the zones to be drawn for the next drag.
            foreach (var o in overlays) o.Highlight(Rectangle.Empty);
        }

        private void Snap(IntPtr window, Overlay overlay, Rectangle cell)
        {
            var area = overlay.WindowAreaFor(cell);
            var workArea = overlay.Monitor.WorkArea;
            var result = WindowPlacer.Place(window, area, workArea);
            if (result == PlaceResult.NotAllowed) SnapNotAllowed(Native.TitleOf(window));
            if (result != PlaceResult.Placed) return;

            var placed = Native.VisibleBounds(window);
            Remember(window, placed.Size);
            pendingCheck = delegate
            {
                if (Native.IsWindow(window) && Native.VisibleBounds(window) != placed) WindowPlacer.Place(window, area, workArea);
            };
            check.Start();
            if (settings.HintsLeft > 0) UseHint();
        }

        private void ShowOverlays(bool show)
        {
            foreach (var overlay in overlays) overlay.Visible = show;
        }

        private void RunCheck()
        {
            check.Stop();
            var action = pendingCheck;
            pendingCheck = null;
            if (action != null) action();
        }

        private void UseHint()
        {
            settings.HintsLeft--;
            SettingsFile.TrySave(settings);
            if (settings.HintsLeft == 0) Rebuild();
        }

        private bool MonitorsChanged()
        {
            var now = Monitors.All();
            return now.Count != overlays.Count || now.Where((m, i) => !m.SameAs(overlays[i].Monitor)).Any();
        }

        private void Remember(IntPtr window, Size sizeAfter)
        {
            foreach (var gone in snapped.Keys.Where(w => !Native.IsWindow(w)).ToList()) snapped.Remove(gone);

            var known = Known(window);
            snapped[window] = new SnappedWindow
            {
                Process = Native.ProcessOf(window),
                SizeBefore = known == null ? draggedSize : known.SizeBefore,
                SizeAfter = sizeAfter
            };
        }

        /// <summary>
        /// The record of a window that still has the size QuickZone gave it. Null if it was never snapped,
        /// if the person has resized it since, or if Windows gave its handle to another app.
        /// </summary>
        private SnappedWindow Known(IntPtr window)
        {
            SnappedWindow record;
            var valid = snapped.TryGetValue(window, out record) && record.Process == Native.ProcessOf(window) && record.SizeAfter == draggedSize;
            return valid ? record : null;
        }

        /// <summary>A window that leaves the zones gets back the size it had before, still under the mouse.</summary>
        private void RestoreSize(IntPtr window)
        {
            var known = Known(window);
            snapped.Remove(window);
            if (known == null) return;

            var bounds = Native.VisibleBounds(window);
            var cursor = Native.CursorPosition();
            var grip = bounds.Width == 0 ? 0 : (double)(cursor.X - bounds.X) / bounds.Width;
            var area = new Rectangle(cursor.X - (int)(grip * known.SizeBefore.Width), bounds.Y, known.SizeBefore.Width, known.SizeBefore.Height);
            WindowPlacer.Place(window, area, Screen.FromPoint(cursor).WorkingArea);
        }
    }
}
