using System;
using System.Drawing;
using System.Runtime.InteropServices;

namespace QuickZone
{
    internal enum PlaceResult
    {
        Placed,
        NotAllowed,
        Unavailable
    }

    internal static class WindowPlacer
    {
        /// <summary>
        /// Makes the visible frame of a window fill <paramref name="target"/>. Windows that cannot be
        /// resized keep their size and go to the middle of it.
        /// </summary>
        public static PlaceResult Place(IntPtr window, Rectangle target, Rectangle workArea)
        {
            if (!Native.IsWindow(window) || Native.IsHungAppWindow(window)) return PlaceResult.Unavailable;
            if (Native.IsZoomed(window) || Native.IsIconic(window)) Native.ShowWindow(window, Native.SW_RESTORE);

            var resizable = (Native.GetWindowLong(window, Native.GWL_STYLE) & Native.WS_THICKFRAME) != 0;

            // Moving to a monitor with another scale makes the app resize itself, so a second round can be needed.
            for (var round = 0; round < 3; round++)
            {
                var goal = resizable ? target : ZoneGeometry.KeepInside(ZoneGeometry.CenterIn(Native.VisibleBounds(window).Size, target), workArea);
                if (Native.VisibleBounds(window) == goal) return PlaceResult.Placed;
                var result = Move(window, goal, resizable);
                if (result != PlaceResult.Placed) return result;
            }

            // An app can refuse to get as small as the zone. Then at least keep all of it on the screen.
            var actual = Native.VisibleBounds(window);
            var inside = ZoneGeometry.KeepInside(actual, workArea);
            return inside == actual ? PlaceResult.Placed : Move(window, inside, false);
        }

        private static PlaceResult Move(IntPtr window, Rectangle visibleGoal, bool resize)
        {
            var outer = ZoneGeometry.OuterFor(visibleGoal, Native.OuterBounds(window), Native.VisibleBounds(window));
            var flags = Native.SWP_NOZORDER | Native.SWP_NOACTIVATE | (resize ? 0 : Native.SWP_NOSIZE);
            if (Native.SetWindowPos(window, IntPtr.Zero, outer.X, outer.Y, outer.Width, outer.Height, flags)) return PlaceResult.Placed;
            return Marshal.GetLastWin32Error() == Native.ERROR_ACCESS_DENIED ? PlaceResult.NotAllowed : PlaceResult.Unavailable;
        }
    }
}
