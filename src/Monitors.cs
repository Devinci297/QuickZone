using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;

namespace QuickZone
{
    public sealed class MonitorArea
    {
        /// <summary>Identifies the physical monitor, so its layout survives a reboot or a changed cable order.</summary>
        public string Id;

        /// <summary>The screen without the taskbar.</summary>
        public Rectangle WorkArea;

        public float Scale;
        public bool Primary;

        public bool SameAs(MonitorArea other)
        {
            return Id == other.Id && WorkArea == other.WorkArea && Scale == other.Scale;
        }
    }

    internal static class Monitors
    {
        private const uint EDD_GET_DEVICE_INTERFACE_NAME = 1;

        /// <summary>All monitors, from left to right.</summary>
        public static List<MonitorArea> All()
        {
            var found = new List<MonitorArea>();
            Native.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate(IntPtr handle, IntPtr dc, ref Native.RECT rect, IntPtr data)
            {
                var info = new Native.MONITORINFOEX { Size = Marshal.SizeOf(typeof(Native.MONITORINFOEX)) };
                if (!Native.GetMonitorInfo(handle, ref info)) return true;

                uint dpiX, dpiY;
                if (Native.GetDpiForMonitor(handle, 0, out dpiX, out dpiY) != 0) dpiX = 96;
                found.Add(new MonitorArea
                {
                    Id = IdOf(info.Device),
                    WorkArea = info.Work.ToRectangle(),
                    Scale = dpiX / 96f,
                    Primary = (info.Flags & 1) != 0
                });
                return true;
            }, IntPtr.Zero);
            return found.OrderBy(m => m.WorkArea.Left).ThenBy(m => m.WorkArea.Top).ToList();
        }

        private static string IdOf(string device)
        {
            var info = new Native.DISPLAY_DEVICE { Size = Marshal.SizeOf(typeof(Native.DISPLAY_DEVICE)) };
            var ok = Native.EnumDisplayDevices(device, 0, ref info, EDD_GET_DEVICE_INTERFACE_NAME);
            return ok && !string.IsNullOrEmpty(info.DeviceID) ? info.DeviceID : device;
        }
    }
}
