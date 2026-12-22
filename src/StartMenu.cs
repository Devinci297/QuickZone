using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Windows.Forms;

namespace QuickZone
{
    /// <summary>
    /// The shortcut in the Start menu. Windows can only find an app in Start, and pin it from there,
    /// when it has one, and QuickZone has no installer that would make it.
    /// </summary>
    internal static class StartMenu
    {
        private static readonly string FilePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "QuickZone.lnk");

        public static bool Shown
        {
            get { return File.Exists(FilePath); }
        }

        public static bool TryShow(bool show)
        {
            try
            {
                if (show) CreateShortcut();
                else File.Delete(FilePath);
                return true;
            }
            catch (Exception e) when (e is COMException || e is IOException || e is UnauthorizedAccessException)
            {
                return false;
            }
        }

        private static void CreateShortcut()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            var link = (IShellLink)new ShellLink();
            try
            {
                link.SetPath(Application.ExecutablePath);
                link.SetWorkingDirectory(Path.GetDirectoryName(Application.ExecutablePath));
                link.SetDescription("Divide your monitor into zones and drop windows into them");
                ((IPersistFile)link).Save(FilePath, true);
            }
            finally
            {
                Marshal.ReleaseComObject(link);
            }
        }

        [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
        private class ShellLink
        {
        }

        /// <summary>The Windows interface for shortcuts. The order of the methods is fixed, so the unused ones must stay.</summary>
        [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellLink
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int size, IntPtr findData, uint flags);
            void GetIDList(out IntPtr list);
            void SetIDList(IntPtr list);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder text, int size);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string text);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int size);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string path);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder arguments, int size);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string arguments);
            void GetHotkey(out short key);
            void SetHotkey(short key);
            void GetShowCmd(out int command);
            void SetShowCmd(int command);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int size, out int index);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int index);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, uint reserved);
            void Resolve(IntPtr window, uint flags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string path);
        }
    }
}
