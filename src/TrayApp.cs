using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace QuickZone
{
    internal static class AppIcon
    {
        public static Icon Load(Size size)
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("QuickZone.ico")) return new Icon(stream, size);
        }
    }

    /// <summary>The icon next to the clock and its menu.</summary>
    internal sealed class TrayApp : ApplicationContext
    {
        private readonly Settings settings = SettingsFile.Load();
        private readonly SnapController snapping;
        private readonly NotifyIcon icon;
        private readonly ContextMenuStrip menu = new ContextMenuStrip();
        private readonly SynchronizationContext ui;
        private EditorForm editor;
        private bool warnedAboutAdmin;

        public TrayApp(WaitHandle openRequested, bool background)
        {
            // WinForms makes its message queue context together with the first control, which is the menu above.
            ui = SynchronizationContext.Current;
            snapping = new SnapController(settings) { Enabled = true };
            snapping.SnapNotAllowed += OnSnapNotAllowed;
            snapping.EditRequested += delegate { ui.Post(delegate { EditZones(MonitorUnderCursor()); }, null); };

            icon = new NotifyIcon { Icon = AppIcon.Load(SystemInformation.SmallIconSize), Text = "QuickZone", ContextMenuStrip = menu, Visible = true };
            icon.MouseClick += (sender, e) => { if (e.Button == MouseButtons.Left) EditZones(MonitorUnderCursor()); };
            menu.Opening += (sender, e) => { FillMenu(); e.Cancel = false; };
            FillMenu();

            SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
            ThreadPool.RegisterWaitForSingleObject(openRequested, delegate { ui.Post(delegate { EditZones(MonitorUnderCursor()); }, null); }, null, Timeout.Infinite, false);

            var firstTime = !SettingsFile.Exists;
            StartWithWindows.RefreshPath();
            AddToStartMenu();
            if (!background) ui.Post(delegate { Welcome(firstTime); }, null);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
                snapping.Dispose();
                icon.Dispose();
                menu.Dispose();
            }
            base.Dispose(disposing);
        }

        private void AddToStartMenu()
        {
            if (settings.AddedToStartMenu)
            {
                // Writing it again keeps it right after the .exe has been moved to another folder.
                if (StartMenu.Shown) StartMenu.TryShow(true);
                return;
            }
            if (!StartMenu.TryShow(true)) return;
            settings.AddedToStartMenu = true;
            SettingsFile.TrySave(settings);
        }

        /// <summary>Someone who starts QuickZone by hand, for example from the taskbar, wants to see it.</summary>
        private void Welcome(bool firstTime)
        {
            icon.ShowBalloonTip(8000, "QuickZone is running", "Drag any window and drop it in a zone. Click this icon to change your zones.", ToolTipIcon.None);
            EditZones(firstTime ? Monitors.All().OrderByDescending(m => m.WorkArea.Width).FirstOrDefault() : MonitorUnderCursor());
        }

        private void FillMenu()
        {
            menu.Items.Clear();
            var monitors = Monitors.All();
            if (monitors.Count == 1)
            {
                menu.Items.Add("Edit zones\u2026", null, delegate { EditZones(monitors[0]); });
            }
            else
            {
                for (var i = 0; i < monitors.Count; i++)
                {
                    var monitor = monitors[i];
                    var name = "Edit zones on monitor " + (i + 1) + " (" + monitor.WorkArea.Width + " \u00D7 " + monitor.WorkArea.Height + (monitor.Primary ? ", main" : "") + ")\u2026";
                    menu.Items.Add(name, null, delegate { EditZones(monitor); });
                }
            }
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(Toggle("Snap windows when I drag them", snapping.Enabled, on => snapping.Enabled = on));
            menu.Items.Add(Toggle("Start with Windows", StartWithWindows.Enabled, on => StartWithWindows.Enabled = on));
            menu.Items.Add(Toggle("Show in the Start menu", StartMenu.Shown, on => StartMenu.TryShow(on)));
            menu.Items.Add("Windows' own snapping settings\u2026", null, delegate { Process.Start("ms-settings:multitasking"); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Quit QuickZone", null, delegate { icon.Visible = false; ExitThread(); });
        }

        private static ToolStripMenuItem Toggle(string text, bool on, Action<bool> change)
        {
            var item = new ToolStripMenuItem(text) { Checked = on };
            item.Click += delegate { change(!on); };
            return item;
        }

        private void EditZones(MonitorArea monitor)
        {
            if (monitor == null) return;
            if (editor != null)
            {
                editor.Activate();
                return;
            }

            using (editor = new EditorForm(monitor, settings.LayoutFor(monitor), settings.Gap))
            {
                var result = editor.ShowDialog();
                if (result == DialogResult.OK)
                {
                    settings.Monitors[monitor.Id] = editor.Zones;
                    settings.Gap = editor.Gap;
                    snapping.Rebuild();
                    if (!SettingsFile.TrySave(settings))
                        MessageBox.Show("Your zones work now, but they could not be saved for the next time. Check that " + SettingsFile.Folder + " can be written to.", "QuickZone", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
            editor = null;
        }

        private static MonitorArea MonitorUnderCursor()
        {
            var cursor = Native.CursorPosition();
            List<MonitorArea> all = Monitors.All();
            return all.OrderBy(m => Distance(m.WorkArea, cursor)).FirstOrDefault();
        }

        private static long Distance(Rectangle r, Point p)
        {
            long x = Math.Max(Math.Max(r.Left - p.X, 0), p.X - r.Right);
            long y = Math.Max(Math.Max(r.Top - p.Y, 0), p.Y - r.Bottom);
            return x * x + y * y;
        }

        private void OnDisplayChanged(object sender, EventArgs e)
        {
            ui.Post(delegate { snapping.Rebuild(); }, null);
        }

        private void OnSnapNotAllowed(string title)
        {
            if (warnedAboutAdmin) return;
            warnedAboutAdmin = true;
            icon.ShowBalloonTip(8000, "Windows did not allow that", "\"" + title + "\" runs as administrator. To snap it too, quit QuickZone and start it with Run as administrator.", ToolTipIcon.Info);
        }
    }

    internal static class StartWithWindows
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string Name = "QuickZone";

        private static string Command
        {
            get { return "\"" + Application.ExecutablePath + "\" --background"; }
        }

        public static bool Enabled
        {
            get
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunKey)) return key != null && key.GetValue(Name) != null;
            }
            set
            {
                using (var key = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (value) key.SetValue(Name, Command);
                    else key.DeleteValue(Name, false);
                }
            }
        }

        /// <summary>Keeps the entry right after the .exe has been moved to another folder.</summary>
        public static void RefreshPath()
        {
            if (Enabled) Enabled = true;
        }
    }
}
