using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

namespace QuickZone
{
    public sealed class Settings
    {
        public const int MaxGap = 40;

        /// <summary>Space around snapped windows, in pixels.</summary>
        public int Gap { get; set; }

        /// <summary>One layout for each monitor, by monitor id.</summary>
        public Dictionary<string, ZoneNode> Monitors { get; set; }

        /// <summary>How many more drags show the reminder about Shift and Ctrl.</summary>
        public int HintsLeft { get; set; }

        /// <summary>The Start menu shortcut is made once. Someone who removes it does not want it back.</summary>
        public bool AddedToStartMenu { get; set; }

        public Settings()
        {
            Gap = 8;
            HintsLeft = 15;
            Monitors = new Dictionary<string, ZoneNode>();
        }

        public ZoneNode LayoutFor(MonitorArea monitor)
        {
            ZoneNode layout;
            return Monitors.TryGetValue(monitor.Id, out layout) ? layout : Layouts.DefaultFor(monitor.WorkArea);
        }
    }

    internal static class SettingsFile
    {
        public static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "QuickZone");
        private static readonly string FilePath = Path.Combine(Folder, "settings.json");

        public static bool Exists
        {
            get { return File.Exists(FilePath); }
        }

        public static Settings Load()
        {
            if (!Exists) return new Settings();
            try
            {
                var settings = new JavaScriptSerializer().Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings();
                settings.Gap = Math.Max(0, Math.Min(Settings.MaxGap, settings.Gap));
                settings.Monitors = (settings.Monitors ?? new Dictionary<string, ZoneNode>())
                    .Where(m => m.Value != null && m.Value.IsValid())
                    .ToDictionary(m => m.Key, m => m.Value);
                return settings;
            }
            catch (Exception e) when (e is ArgumentException || e is InvalidOperationException || e is IOException || e is UnauthorizedAccessException)
            {
                // Keep the unreadable file for the person to look at, and start from the defaults.
                TryCopy(FilePath, FilePath + ".unreadable");
                return new Settings();
            }
        }

        /// <summary>Writes to a second file first, so a crash half way cannot damage the saved layouts.</summary>
        public static void Save(Settings settings)
        {
            Directory.CreateDirectory(Folder);
            var temporary = FilePath + ".new";
            File.WriteAllText(temporary, new JavaScriptSerializer().Serialize(settings));
            if (Exists) File.Replace(temporary, FilePath, null);
            else File.Move(temporary, FilePath);
        }

        /// <summary>For changes that are not worth a message when they cannot be written.</summary>
        public static bool TrySave(Settings settings)
        {
            try
            {
                Save(settings);
                return true;
            }
            catch (IOException)
            {
                return false;
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }
        }

        private static void TryCopy(string from, string to)
        {
            try
            {
                File.Copy(from, to, true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
}
