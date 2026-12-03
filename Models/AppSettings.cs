using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace KiroSSH.Models
{
    public class OpenTabInfo
    {
        public string SessionId { get; set; }
        public string Kind { get; set; } // "ssh" or "sftp"
    }

    public class AppSettings
    {
        public string FontFamily { get; set; } = "Consolas";
        public double FontSize { get; set; } = 15.0;
        public string ForegroundColor { get; set; } = "#D4D4D4";
        public string BackgroundColor { get; set; } = "#1E1E1E";
        public string CursorColor { get; set; } = "#D4D4D4";
        public int ScrollbackLines { get; set; } = 5000;
        public bool LogSessions { get; set; }
        public string LogDirectory { get; set; } = "";
        public string Language { get; set; } = "en";
        public bool RestoreTabs { get; set; }
        public bool CommandBarVisible { get; set; }
        public string LastLocalDirectory { get; set; } = "";

        // Window state (null / 0 = not saved yet). NaN must not be used: JSON cannot store it.
        public double? WindowLeft { get; set; }
        public double? WindowTop { get; set; }
        public double WindowWidth { get; set; }
        public double WindowHeight { get; set; }
        public bool WindowMaximized { get; set; }
        public double SidebarWidth { get; set; } = 250;

        public List<OpenTabInfo> OpenTabs { get; set; } = new List<OpenTabInfo>();

        private static AppSettings _current;

        // Settings shared by the whole application, loaded on first use.
        public static AppSettings Current
        {
            get { return _current ?? (_current = Load()); }
            set { _current = value; }
        }

        public static string SettingsPath()
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "KiroSSH");
            Directory.CreateDirectory(dir);
            return Path.Combine(dir, "settings.json");
        }

        public static AppSettings Load()
        {
            try
            {
                var path = SettingsPath();
                if (!File.Exists(path)) return new AppSettings();
                var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path)) ?? new AppSettings();
                if (s.OpenTabs == null) s.OpenTabs = new List<OpenTabInfo>();
                return s;
            }
            catch
            {
                return new AppSettings();
            }
        }

        public void Save()
        {
            try
            {
                var opts = new JsonSerializerOptions { WriteIndented = true };
                File.WriteAllText(SettingsPath(), JsonSerializer.Serialize(this, opts));
            }
            catch
            {
                // Settings are a convenience; failing to save must not crash the app.
            }
        }

        public AppSettings Clone()
        {
            var copy = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(this));
            if (copy.OpenTabs == null) copy.OpenTabs = new List<OpenTabInfo>();
            return copy;
        }

        // Parses "#RRGGBB" (or "RRGGBB") into 0xRRGGBB. Returns -1 when invalid.
        public static int ParseColor(string hex)
        {
            if (string.IsNullOrWhiteSpace(hex)) return -1;
            hex = hex.Trim().TrimStart('#');
            if (hex.Length != 6) return -1;
            try
            {
                return Convert.ToInt32(hex, 16);
            }
            catch
            {
                return -1;
            }
        }

        public static string ToHex(int rgb)
        {
            if (rgb < 0) return "#D4D4D4";
            return "#" + ((rgb >> 16) & 0xFF).ToString("X2") + ((rgb >> 8) & 0xFF).ToString("X2") + (rgb & 0xFF).ToString("X2");
        }
    }
}
