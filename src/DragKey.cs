using System;
using System.Windows.Forms;

namespace QuickZone
{
    /// <summary>
    /// The key that opens the editor during a drag. Windows sends it here, and not to the app being dragged,
    /// but only while it is switched on. The rest of the time it is an ordinary letter.
    /// </summary>
    internal sealed class DragKey : NativeWindow, IDisposable
    {
        private const int Id = 1;
        private static readonly IntPtr MessageOnly = new IntPtr(-3);
        private bool on;

        public event Action Pressed;

        public DragKey()
        {
            CreateHandle(new CreateParams { Parent = MessageOnly });
        }

        public bool On
        {
            get { return on; }
            set
            {
                if (value == on) return;
                if (value)
                {
                    on = Native.RegisterHotKey(Handle, Id, Native.MOD_NOREPEAT, (uint)Keys.E);
                }
                else
                {
                    Native.UnregisterHotKey(Handle, Id);
                    on = false;
                }
            }
        }

        public void Dispose()
        {
            On = false;
            DestroyHandle();
        }

        protected override void WndProc(ref Message message)
        {
            if (message.Msg == Native.WM_HOTKEY && on) Pressed();
            base.WndProc(ref message);
        }
    }
}
