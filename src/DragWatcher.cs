using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace QuickZone
{
    /// <summary>
    /// Notices when the person starts and stops dragging any window.
    /// Windows announces almost every drag. Some apps move their own window without telling Windows,
    /// so a light timer also looks for a window that follows the mouse while the button is down.
    /// </summary>
    internal sealed class DragWatcher : IDisposable
    {
        private const int IdleInterval = 40;
        private const int DragInterval = 15;
        private const int MissedEndTicks = 20;
        private const int FollowDistance = 8;
        private const int FollowTolerance = 30;

        private static readonly HashSet<string> ShellClasses = new HashSet<string>
        {
            "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "Windows.UI.Core.CoreWindow", "XamlExplorerHostIslandWindow", "#32768"
        };

        private static readonly IntPtr Arrow = Native.LoadCursor(IntPtr.Zero, new IntPtr(32512));

        private static readonly HashSet<IntPtr> ResizeCursors = new HashSet<IntPtr>
        {
            Native.LoadCursor(IntPtr.Zero, new IntPtr(32642)),
            Native.LoadCursor(IntPtr.Zero, new IntPtr(32643)),
            Native.LoadCursor(IntPtr.Zero, new IntPtr(32644)),
            Native.LoadCursor(IntPtr.Zero, new IntPtr(32645))
        };

        private readonly uint ownProcess = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
        private readonly Native.WinEventProc onWinEvent;
        private readonly Timer timer = new Timer { Interval = IdleInterval };
        private readonly DragKey editKey = new DragKey();
        private IntPtr hook;

        private IntPtr announcedMove;
        private IntPtr dragged;
        private bool announced;
        private bool escaped;
        private int ticksSinceRelease;

        private bool ignorePress;
        private IntPtr pressedWindow;
        private Point pressedAt;
        private Rectangle pressedBounds;
        private bool pressSeen;

        public event Action<IntPtr> Started;
        public event Action<IntPtr> Moved;

        /// <summary>The flag is true when the person pressed Esc, so the window must stay where Windows put it.</summary>
        public event Action<IntPtr, bool> Ended;

        /// <summary>The person pressed the edit key during a drag. The drag has been cancelled.</summary>
        public event Action EditRequested;

        public DragWatcher()
        {
            // Held in a field: Windows keeps calling it, and the garbage collector does not know that.
            onWinEvent = OnWinEvent;
            timer.Tick += delegate { Tick(); };
            editKey.Pressed += OnEditKey;
        }

        public bool Enabled
        {
            get { return hook != IntPtr.Zero; }
            set
            {
                if (value == Enabled) return;
                if (value)
                {
                    hook = Native.SetWinEventHook(Native.EVENT_SYSTEM_MOVESIZESTART, Native.EVENT_SYSTEM_MOVESIZEEND, IntPtr.Zero, onWinEvent, 0, 0, Native.WINEVENT_SKIPOWNPROCESS);
                    timer.Start();
                }
                else
                {
                    if (dragged != IntPtr.Zero) Finish(true);
                    timer.Stop();
                    Native.UnhookWinEvent(hook);
                    hook = IntPtr.Zero;
                }
            }
        }

        public void Dispose()
        {
            Enabled = false;
            timer.Dispose();
            editKey.Dispose();
        }

        private void OnEditKey()
        {
            var window = dragged;
            if (window == IntPtr.Zero) return;
            Finish(true);
            // Lets go of the window. Otherwise it keeps following the mouse behind the editor.
            Native.PostMessage(window, Native.WM_CANCELMODE, IntPtr.Zero, IntPtr.Zero);
            EditRequested();
        }

        private void OnWinEvent(IntPtr source, uint eventType, IntPtr window, int objectId, int childId, uint thread, uint time)
        {
            if (eventType == Native.EVENT_SYSTEM_MOVESIZEEND)
            {
                announcedMove = IntPtr.Zero;
                // Still holding the button when Windows ends the drag means it was cancelled with Esc.
                if (window == dragged && announced) Finish(escaped || Native.IsKeyDown(Native.VK_ESCAPE) || Native.IsPrimaryButtonDown());
                return;
            }

            if (dragged != IntPtr.Zero) Finish(true);
            if (IsResizing(window))
            {
                ignorePress = true;
            }
            else if (CanSnap(window))
            {
                announcedMove = window;
                BeginAnnouncedMove();
            }
        }

        /// <summary>
        /// Moving a window with the keyboard is announced too, but then there is no button down and nothing to drop.
        /// The timer asks again, because the announcement can arrive a moment before the button press is registered.
        /// </summary>
        private void BeginAnnouncedMove()
        {
            if (!Native.IsWindow(announcedMove)) announcedMove = IntPtr.Zero;
            else if (Native.IsPrimaryButtonDown()) Begin(announcedMove, true);
        }

        private void Tick()
        {
            var down = Native.IsPrimaryButtonDown();
            if (dragged == IntPtr.Zero) BeginAnnouncedMove();
            if (dragged != IntPtr.Zero) TickDrag(down);
            else if (!down) ForgetPress();
            else if (!ignorePress) TickPress();
        }

        private void TickDrag(bool down)
        {
            if (Native.IsKeyDown(Native.VK_ESCAPE)) escaped = true;

            if (!Native.IsWindow(dragged))
            {
                Finish(true);
            }
            else if (down)
            {
                ticksSinceRelease = 0;
                Moved(dragged);
            }
            else if (!announced)
            {
                Finish(escaped);
            }
            else if (++ticksSinceRelease > MissedEndTicks)
            {
                // The end was never announced. Take the zones away instead of leaving them on the screen.
                Finish(true);
            }
        }

        private void TickPress()
        {
            var cursor = Native.CursorPosition();
            if (!pressSeen)
            {
                pressSeen = true;
                pressedAt = cursor;
                pressedWindow = Native.GetAncestor(Native.WindowFromPoint(new Native.POINT(cursor.X, cursor.Y)), Native.GA_ROOT);
                pressedBounds = Native.OuterBounds(pressedWindow);
                if (!CanSnap(pressedWindow) || Native.GetWindow(pressedWindow, Native.GW_OWNER) != IntPtr.Zero) ignorePress = true;
                return;
            }

            var bounds = Native.OuterBounds(pressedWindow);
            if (bounds == pressedBounds) return;
            if (bounds.Size != pressedBounds.Size)
            {
                ignorePress = true;
                return;
            }

            var movedX = bounds.X - pressedBounds.X;
            var movedY = bounds.Y - pressedBounds.Y;
            var follows = Math.Abs(movedX - (cursor.X - pressedAt.X)) <= FollowTolerance
                && Math.Abs(movedY - (cursor.Y - pressedAt.Y)) <= FollowTolerance;
            if (follows && Math.Abs(movedX) + Math.Abs(movedY) >= FollowDistance) Begin(pressedWindow, false);
        }

        private void Begin(IntPtr window, bool isAnnounced)
        {
            dragged = window;
            announced = isAnnounced;
            escaped = false;
            ticksSinceRelease = 0;
            timer.Interval = DragInterval;
            editKey.On = true;
            Started(window);
        }

        private void Finish(bool cancelled)
        {
            var window = dragged;
            dragged = IntPtr.Zero;
            announcedMove = IntPtr.Zero;
            editKey.On = false;
            timer.Interval = IdleInterval;
            ForgetPress();
            ignorePress = Native.IsPrimaryButtonDown();
            Ended(window, cancelled);
        }

        private void ForgetPress()
        {
            pressSeen = false;
            ignorePress = false;
            pressedWindow = IntPtr.Zero;
        }

        /// <summary>
        /// Windows announces moving and resizing in the same way. The mouse pointer tells them apart,
        /// because it keeps the shape it had when the button went down.
        /// </summary>
        private static bool IsResizing(IntPtr window)
        {
            var info = new Native.CURSORINFO { Size = System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.CURSORINFO)) };
            if (Native.GetCursorInfo(ref info))
            {
                if (ResizeCursors.Contains(info.Cursor)) return true;
                if (info.Cursor == Arrow) return false;
            }

            // The app has its own pointers, so ask which part of the window the pointer is on.
            var at = Native.CursorPosition();
            var packed = new IntPtr((at.Y << 16) | (at.X & 0xFFFF));
            IntPtr hit;
            if (Native.SendMessageTimeout(window, Native.WM_NCHITTEST, IntPtr.Zero, packed, Native.SMTO_ABORTIFHUNG, 50, out hit) == IntPtr.Zero) return false;
            var part = hit.ToInt64();
            return part == Native.HTGROWBOX || (part >= Native.HTLEFT && part <= Native.HTBOTTOMRIGHT);
        }

        /// <summary>Everything except the desktop, the taskbar, menus, floating tool palettes and QuickZone itself.</summary>
        private bool CanSnap(IntPtr window)
        {
            int cloaked;
            return window != IntPtr.Zero
                && Native.IsWindowVisible(window)
                && Native.GetAncestor(window, Native.GA_ROOT) == window
                && Native.ProcessOf(window) != ownProcess
                && (Native.GetWindowLong(window, Native.GWL_EXSTYLE) & Native.WS_EX_TOOLWINDOW) == 0
                && !(Native.DwmGetWindowAttribute(window, Native.DWMWA_CLOAKED, out cloaked, sizeof(int)) == 0 && cloaked != 0)
                && !ShellClasses.Contains(Native.ClassOf(window));
        }
    }
}
