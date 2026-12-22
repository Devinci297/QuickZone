using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace QuickZone
{
    internal static class Program
    {
        private const string InstanceName = "QuickZone.Instance";

        [STAThread]
        private static void Main(string[] args)
        {
            bool first;
            using (var openRequested = new EventWaitHandle(false, EventResetMode.AutoReset, InstanceName, out first))
            {
                // Starting it a second time opens the editor of the one that is already running.
                if (!first)
                {
                    // Windows lets only the app that was just started come to the front, so pass that right on.
                    Native.AllowSetForegroundWindow(Native.ASFW_ANY);
                    openRequested.Set();
                    return;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += (sender, e) => Stop(e.Exception);
                using (var app = new TrayApp(openRequested, args.Contains("--background"))) Application.Run(app);
            }
        }

        private static void Stop(Exception error)
        {
            var log = Path.Combine(SettingsFile.Folder, "error.log");
            Directory.CreateDirectory(SettingsFile.Folder);
            File.AppendAllText(log, DateTime.Now.ToString("s") + " " + error + Environment.NewLine);
            MessageBox.Show("QuickZone ran into a problem and has to close. The details are in " + log, "QuickZone", MessageBoxButtons.OK, MessageBoxIcon.Error);
            Environment.Exit(1);
        }
    }
}
