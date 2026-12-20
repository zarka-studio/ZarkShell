using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;

namespace AuraBar
{
    public class PinnedAppItem
    {
        public string Name { get; set; }
        public string Path { get; set; }
        public string Args { get; set; }
    }

    public class DeckShortcutItem
    {
        public string Label { get; set; }
        public string Glyph { get; set; }
        public string AccentHex { get; set; }
        public string Target { get; set; } // exe path, special command ("lock", "snip", "downloads", "settings", "browser", "terminal"), or URL
    }

    public class TodoItem
    {
        public string Text { get; set; }
        public bool Done { get; set; }
        public string DateKey { get; set; } // yyyy-MM-dd optional
    }

    public class AppConfig
    {
        public string Position { get; set; }
        public string Theme { get; set; }
        public string AccentName { get; set; }
        public string AccentHex { get; set; }
        public int CornerRadiusPercent { get; set; } // 0..100
        public int DockSizePercent { get; set; }     // 75..110
        public int OpacityPercent { get; set; }      // 15..95 (glass tint opacity)
        public int HudOpacityPercent { get; set; }   // 5..95 (HUD card opacity; low = wallpaper shines through!)
        public bool HideNativeTaskbar { get; set; }
        public bool AutoHideFullscreen { get; set; }
        public bool SmartDodgeBar { get; set; }
        public bool AutoDayNightTheme { get; set; }
        public bool AutoCheckUpdates { get; set; }
        public bool AutoInstallUpdates { get; set; }
        public bool AutoSyncWallpaperAccent { get; set; }
        public string WallpaperFitMode { get; set; }
        public bool EnableLiquidRefraction { get; set; }
        public bool EnableLivePreviews { get; set; }

        // Minimal bar toggles (heavy ambient widgets live on the Wallpaper HUD by default!)
        public bool ShowPinnedApps { get; set; }
        public bool ShowActiveWindows { get; set; }
        public bool ShowSearchPill { get; set; }
        public bool ShowTaskView { get; set; }
        public bool ShowClockSeconds { get; set; }
        public bool ShowSpeakers { get; set; }
        public bool ShowMedia { get; set; }
        public bool ShowPomodoro { get; set; }
        public bool ShowStats { get; set; }
        public bool ShowNotes { get; set; }
        public bool ShowWeather { get; set; }

        // Permanent Adaptive Wallpaper HUD settings
        public bool ShowDesktopWidget { get; set; }
        public bool DesktopWidgetLocked { get; set; }
        public bool ShowHudWeather { get; set; }
        public bool ShowHudMedia { get; set; }
        public bool ShowHudStats { get; set; }
        public bool ShowHudAgenda { get; set; }
        public bool ShowPrayerTimes { get; set; }
        public int DesktopWidgetLeft { get; set; }   // -1 = default corner
        public int DesktopWidgetTop { get; set; }

        public bool MinimalBarMigrated { get; set; }
        public bool KeepAwake { get; set; }
        public string WeatherCity { get; set; }
        public string Scratchpad { get; set; }
        public string ScreenTimeDate { get; set; }
        public int ScreenTimeSeconds { get; set; }
        public List<string> RecentCommands { get; set; }
        public List<PinnedAppItem> PinnedApps { get; set; }
        public List<DeckShortcutItem> DesktopShortcuts { get; set; }
        public List<TodoItem> Todos { get; set; }

        public AppConfig()
        {
            Position = "Bottom";
            Theme = "DarkGlass";
            AccentName = "Auto";
            AccentHex = "#DC4C3E";
            CornerRadiusPercent = 100;
            DockSizePercent = 100;
            OpacityPercent = 44;
            HudOpacityPercent = 34;
            HideNativeTaskbar = true;
            AutoHideFullscreen = true;
            SmartDodgeBar = false;
            AutoDayNightTheme = false;
            AutoCheckUpdates = true;
            AutoInstallUpdates = false;
            AutoSyncWallpaperAccent = true;
            WallpaperFitMode = "Fill";
            EnableLiquidRefraction = true;
            EnableLivePreviews = true;

            // Spacious Monolith-style bar defaults (ambient widgets reside on the Wallpaper HUD)
            ShowPinnedApps = true;
            ShowActiveWindows = true;
            ShowSearchPill = false; // compact Search icon is always available + Alt+Space
            ShowTaskView = true;
            ShowClockSeconds = false;
            ShowSpeakers = false;
            ShowMedia = false;
            ShowPomodoro = false;
            ShowStats = false;
            ShowNotes = false;
            ShowWeather = false;

            // Permanent Adaptive Wallpaper HUD defaults
            ShowDesktopWidget = true;
            DesktopWidgetLocked = true;
            ShowHudWeather = true;
            ShowHudMedia = true;
            ShowHudStats = true;
            ShowHudAgenda = true;
            ShowPrayerTimes = true;
            DesktopWidgetLeft = -1;
            DesktopWidgetTop = -1;

            MinimalBarMigrated = true;
            KeepAwake = false;
            WeatherCity = "";
            Scratchpad = "";
            ScreenTimeDate = DateTime.Today.ToString("yyyy-MM-dd");
            ScreenTimeSeconds = 0;
            RecentCommands = new List<string>();
            PinnedApps = new List<PinnedAppItem>();
            DesktopShortcuts = new List<DeckShortcutItem>();
            Todos = new List<TodoItem>();
        }
    }

    public static class ConfigManager
    {
        private static readonly string ConfigDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ZarkaShell");
        private static readonly string LegacyConfigPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AuraBar", "config.json");
        public static readonly string ConfigPath = Path.Combine(ConfigDir, "config.json");

        public static AppConfig Load()
        {
            try
            {
                if (!File.Exists(ConfigPath) && File.Exists(LegacyConfigPath))
                {
                    try { Directory.CreateDirectory(ConfigDir); File.Copy(LegacyConfigPath, ConfigPath, false); } catch { }
                }
                if (File.Exists(ConfigPath))
                {
                    string json = File.ReadAllText(ConfigPath, System.Text.Encoding.UTF8);
                    var ser = new JavaScriptSerializer();
                    var cfg = ser.Deserialize<AppConfig>(json);
                    if (cfg != null)
                    {
                        if (cfg.PinnedApps == null) cfg.PinnedApps = new List<PinnedAppItem>();
                        cfg.PinnedApps.RemoveAll(p => p == null || string.IsNullOrWhiteSpace(p.Path));
                        if (cfg.PinnedApps.Count == 0) cfg.PinnedApps = GetDefaultPinnedApps();
                        if (cfg.DesktopShortcuts == null || cfg.DesktopShortcuts.Count == 0) cfg.DesktopShortcuts = GetDefaultDeckShortcuts();
                        bool healedGlyphs = SanitizeDeckShortcuts(cfg.DesktopShortcuts);
                        if (cfg.Todos == null) cfg.Todos = new List<TodoItem>();
                        cfg.Todos.RemoveAll(t => t == null || string.IsNullOrWhiteSpace(t.Text));
                        if (string.IsNullOrEmpty(cfg.Position)) cfg.Position = "Bottom";
                        if (string.IsNullOrEmpty(cfg.Theme)) cfg.Theme = "DarkGlass";
                        if (string.IsNullOrEmpty(cfg.AccentHex)) { cfg.AccentName = "Auto"; cfg.AccentHex = "#DC4C3E"; }
                        cfg.WallpaperFitMode = NormalizeWallpaperFitMode(cfg.WallpaperFitMode);
                        if (!json.Contains("\"CornerRadiusPercent\"")) cfg.CornerRadiusPercent = 100;
                        if (cfg.CornerRadiusPercent < 0) cfg.CornerRadiusPercent = 0;
                        if (cfg.CornerRadiusPercent > 100) cfg.CornerRadiusPercent = 100;
                        if (cfg.DockSizePercent < 70 || cfg.DockSizePercent > 115) cfg.DockSizePercent = 100;
                        if (!json.Contains("\"OpacityPercent\"")) cfg.OpacityPercent = 44;
                        if (cfg.OpacityPercent < 10) cfg.OpacityPercent = 10;
                        if (cfg.OpacityPercent > 95) cfg.OpacityPercent = 95;
                        if (!json.Contains("\"HudOpacityPercent\"")) cfg.HudOpacityPercent = 58;
                        if (cfg.HudOpacityPercent < 5) cfg.HudOpacityPercent = 5;
                        if (cfg.HudOpacityPercent > 95) cfg.HudOpacityPercent = 95;

                        if (!json.Contains("AutoSyncWallpaperAccent")) cfg.AutoSyncWallpaperAccent = true;
                        if (!json.Contains("AutoCheckUpdates")) cfg.AutoCheckUpdates = true;
                        if (!json.Contains("EnableLiquidRefraction")) cfg.EnableLiquidRefraction = true;
                        if (!json.Contains("EnableLivePreviews")) cfg.EnableLivePreviews = true;
                        if (!json.Contains("ShowTaskView")) cfg.ShowTaskView = true;
                        if (!json.Contains("ShowDesktopWidget")) { cfg.ShowDesktopWidget = true; cfg.DesktopWidgetLeft = -1; cfg.DesktopWidgetTop = -1; }
                        if (!json.Contains("DesktopWidgetLocked")) cfg.DesktopWidgetLocked = true;
                        if (!json.Contains("ShowHudWeather")) cfg.ShowHudWeather = true;
                        if (!json.Contains("ShowHudMedia")) cfg.ShowHudMedia = true;
                        if (!json.Contains("ShowHudStats")) cfg.ShowHudStats = true;
                        if (!json.Contains("ShowHudAgenda")) cfg.ShowHudAgenda = true;
                        if (!json.Contains("ShowPrayerTimes")) cfg.ShowPrayerTimes = true;

                        // One-time migration from v5 cluttered bar -> v6 clean Monolith bar + Permanent Wallpaper HUD
                        if (!json.Contains("MinimalBarMigrated") || !cfg.MinimalBarMigrated)
                        {
                            cfg.ShowWeather = false;
                            cfg.ShowMedia = false;
                            cfg.ShowStats = false;
                            cfg.ShowSpeakers = false;
                            cfg.ShowSearchPill = false;
                            cfg.ShowClockSeconds = false;
                            cfg.ShowDesktopWidget = true;
                            cfg.DesktopWidgetLocked = true;
                            cfg.ShowHudWeather = true;
                            cfg.ShowHudMedia = true;
                            cfg.ShowHudStats = true;
                            cfg.ShowHudAgenda = true;
                            cfg.AutoSyncWallpaperAccent = true;
                            cfg.EnableLiquidRefraction = true;
                            cfg.EnableLivePreviews = true;
                            cfg.OpacityPercent = 44;
                            cfg.DesktopWidgetLeft = 42;
                            cfg.DesktopWidgetTop = 26;
                            cfg.MinimalBarMigrated = true;
                            Save(cfg);
                        }

                        if (cfg.RecentCommands == null) cfg.RecentCommands = new List<string>();
                        string todayKey = DateTime.Today.ToString("yyyy-MM-dd");
                        if (cfg.ScreenTimeDate != todayKey) { cfg.ScreenTimeDate = todayKey; cfg.ScreenTimeSeconds = 0; }
                        if (healedGlyphs) Save(cfg);
                        return cfg;
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Error("ConfigManager.Load", ex);
                try
                {
                    if (File.Exists(ConfigPath))
                    {
                        string bak = ConfigPath + ".bak_" + DateTime.Now.ToString("yyyyMMdd_HHmmss");
                        File.Copy(ConfigPath, bak, true);
                    }
                }
                catch { }
            }

            var fresh = new AppConfig();
            fresh.PinnedApps = GetDefaultPinnedApps();
            fresh.DesktopShortcuts = GetDefaultDeckShortcuts();
            fresh.Todos = new List<TodoItem>
            {
                new TodoItem { Text = "Klik lingkaran ini untuk menandai selesai", Done = false, DateKey = DateTime.Today.ToString("yyyy-MM-dd") }
            };
            Save(fresh);
            return fresh;
        }

        private static readonly object _saveLock = new object();

        public static bool SanitizeDeckShortcuts(List<DeckShortcutItem> items)
        {
            if (items == null) return false;
            bool changed = false;
            foreach (var it in items)
            {
                if (it == null) continue;
                string g = it.Glyph;
                bool validIcon = !string.IsNullOrEmpty(g) && g.Length == 1 && g[0] >= '\uE000' && g[0] <= '\uF8FF';
                if (!validIcon)
                {
                    it.Glyph = DefaultGlyphForDeckItem(it.Target, it.Label);
                    changed = true;
                }
            }
            return changed;
        }

        private static string DefaultGlyphForDeckItem(string target, string label)
        {
            string t = (target ?? "").Trim().ToLowerInvariant();
            string l = (label ?? "").Trim().ToLowerInvariant();
            if (t == "downloads" || l.Contains("unduh") || l.Contains("download")) return "\uE896";
            if (t == "browser" || l.Contains("browser") || l.Contains("chrome") || l.Contains("edge")) return "\uE774";
            if (t == "terminal" || l.Contains("terminal") || l.Contains("cmd")) return "\uE756";
            if (t == "snip" || l.Contains("cuplik") || l.Contains("snip")) return "\uE722";
            if (t == "settings" || l.Contains("setelan") || l.Contains("setting")) return "\uE713";
            if (t == "lock" || l.Contains("kunci") || l.Contains("lock")) return "\uE72E";
            return "\uE737";
        }

        private static string SerializeAsciiSafeJson(AppConfig cfg)
        {
            var ser = new JavaScriptSerializer();
            string raw = ser.Serialize(cfg);
            var sb = new System.Text.StringBuilder(raw.Length + 64);
            for (int i = 0; i < raw.Length; i++)
            {
                char ch = raw[i];
                if (ch >= '\uE000' && ch <= '\uF8FF')
                {
                    sb.Append("\\u");
                    sb.Append(((int)ch).ToString("X4"));
                }
                else
                {
                    sb.Append(ch);
                }
            }
            return sb.ToString();
        }

        public static string NormalizeWallpaperFitMode(string mode)
        {
            if (string.IsNullOrWhiteSpace(mode)) return "Fill";
            switch (mode.Trim().ToLowerInvariant())
            {
                case "fit": return "Fit";
                case "stretch": return "Stretch";
                case "center": return "Center";
                default: return "Fill";
            }
        }

        public static void Save(AppConfig cfg)
        {
            if (cfg == null) return;
            try
            {
                lock (_saveLock)
                {
                    Directory.CreateDirectory(ConfigDir);
                    SanitizeDeckShortcuts(cfg.DesktopShortcuts);
                    string json = SerializeAsciiSafeJson(cfg);
                    string tmp = ConfigPath + ".tmp";
                    File.WriteAllText(tmp, json, new System.Text.UTF8Encoding(false));
                    if (File.Exists(ConfigPath))
                        File.Replace(tmp, ConfigPath, null, true);
                    else
                        File.Move(tmp, ConfigPath);
                }
            }
            catch (Exception ex) { Log.Error("ConfigManager.Save", ex); }
        }

        public static bool ExportToFile(AppConfig cfg, string destPath)
        {
            try
            {
                SanitizeDeckShortcuts(cfg.DesktopShortcuts);
                File.WriteAllText(destPath, SerializeAsciiSafeJson(cfg), new System.Text.UTF8Encoding(false));
                return true;
            }
            catch { return false; }
        }

        public static bool IsSafeLocalOrWebTarget(string target)
        {
            if (string.IsNullOrWhiteSpace(target)) return false;
            string t = target.Trim();
            foreach (char ch in t)
            {
                if (char.IsControl(ch)) return false;
            }
            string low = t.ToLowerInvariant();
            if (low == "downloads" || low == "browser" || low == "terminal" || low == "snip" || low == "settings" || low == "lock")
                return true;

            // Block UNC network paths (\\, //, /\, \/) and non-HTTP(S) protocol handlers before touching filesystem
            if (t.StartsWith(@"\\") || t.StartsWith("//") || t.StartsWith(@"/\") || t.StartsWith(@"\/"))
                return false;

            Uri uri;
            if (Uri.TryCreate(t, UriKind.Absolute, out uri))
            {
                if (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
                    return true;
                if (!uri.IsFile) return false;
            }

            return Path.IsPathRooted(t) && (File.Exists(t) || Directory.Exists(t));
        }

        private static bool IsRiskyScriptEngine(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            string name = Path.GetFileName(path.Trim()).ToLowerInvariant();
            return name == "cmd.exe" || name == "powershell.exe" || name == "pwsh.exe" ||
                   name == "wscript.exe" || name == "cscript.exe" || name == "mshta.exe" ||
                   name == "rundll32.exe" || name == "regsvr32.exe";
        }

        public static bool ImportFromFile(string srcPath, AppConfig targetCfg)
        {
            try
            {
                if (!File.Exists(srcPath) || targetCfg == null) return false;
                string json = File.ReadAllText(srcPath, System.Text.Encoding.UTF8);
                var ser = new JavaScriptSerializer();
                var loaded = ser.Deserialize<AppConfig>(json);
                if (loaded == null || string.IsNullOrEmpty(loaded.Theme)) return false;

                targetCfg.Position = string.IsNullOrEmpty(loaded.Position) ? "Bottom" : loaded.Position;
                targetCfg.Theme = loaded.Theme;
                targetCfg.AccentName = loaded.AccentName ?? "Auto";
                targetCfg.AccentHex = string.IsNullOrEmpty(loaded.AccentHex) ? "#3B82F6" : loaded.AccentHex;
                targetCfg.CornerRadiusPercent = Math.Max(0, Math.Min(100, loaded.CornerRadiusPercent));
                targetCfg.DockSizePercent = Math.Max(75, Math.Min(110, loaded.DockSizePercent == 0 ? 100 : loaded.DockSizePercent));
                targetCfg.OpacityPercent = Math.Max(10, Math.Min(95, loaded.OpacityPercent == 0 ? 44 : loaded.OpacityPercent));
                targetCfg.HudOpacityPercent = Math.Max(5, Math.Min(95, loaded.HudOpacityPercent == 0 ? 58 : loaded.HudOpacityPercent));
                targetCfg.HideNativeTaskbar = loaded.HideNativeTaskbar;
                targetCfg.AutoHideFullscreen = loaded.AutoHideFullscreen;
                targetCfg.SmartDodgeBar = loaded.SmartDodgeBar;
                targetCfg.AutoDayNightTheme = loaded.AutoDayNightTheme;
                targetCfg.AutoCheckUpdates = loaded.AutoCheckUpdates;
                targetCfg.AutoInstallUpdates = loaded.AutoInstallUpdates;
                targetCfg.AutoSyncWallpaperAccent = loaded.AutoSyncWallpaperAccent;
                targetCfg.WallpaperFitMode = NormalizeWallpaperFitMode(loaded.WallpaperFitMode);
                targetCfg.EnableLiquidRefraction = loaded.EnableLiquidRefraction;
                targetCfg.EnableLivePreviews = loaded.EnableLivePreviews;
                targetCfg.ShowPinnedApps = loaded.ShowPinnedApps;
                targetCfg.ShowActiveWindows = loaded.ShowActiveWindows;
                targetCfg.ShowSearchPill = loaded.ShowSearchPill;
                targetCfg.ShowTaskView = loaded.ShowTaskView;
                targetCfg.ShowClockSeconds = loaded.ShowClockSeconds;
                targetCfg.ShowSpeakers = loaded.ShowSpeakers;
                targetCfg.ShowMedia = loaded.ShowMedia;
                targetCfg.ShowStats = loaded.ShowStats;
                targetCfg.ShowWeather = loaded.ShowWeather;
                targetCfg.ShowDesktopWidget = loaded.ShowDesktopWidget;
                targetCfg.DesktopWidgetLocked = loaded.DesktopWidgetLocked;
                targetCfg.ShowPomodoro = loaded.ShowPomodoro;
                targetCfg.ShowNotes = loaded.ShowNotes;
                targetCfg.ShowHudWeather = loaded.ShowHudWeather;
                targetCfg.ShowHudMedia = loaded.ShowHudMedia;
                targetCfg.ShowHudStats = loaded.ShowHudStats;
                targetCfg.ShowHudAgenda = loaded.ShowHudAgenda;
                targetCfg.ShowPrayerTimes = loaded.ShowPrayerTimes;
                targetCfg.WeatherCity = loaded.WeatherCity ?? "";
                targetCfg.Scratchpad = loaded.Scratchpad ?? "";
                if (loaded.PinnedApps != null && loaded.PinnedApps.Count > 0)
                {
                    var safePinned = new List<PinnedAppItem>();
                    foreach (var p in loaded.PinnedApps)
                    {
                        if (p == null || string.IsNullOrWhiteSpace(p.Path)) continue;
                        string pp = p.Path.Trim();
                        if (pp.StartsWith(@"\\") || pp.StartsWith("//") || pp.StartsWith(@"/\") || pp.StartsWith(@"\/") || !Path.IsPathRooted(pp) || !File.Exists(pp)) continue;
                        string args = IsRiskyScriptEngine(pp) ? "" : (p.Args ?? "");
                        safePinned.Add(new PinnedAppItem { Name = string.IsNullOrWhiteSpace(p.Name) ? Path.GetFileNameWithoutExtension(pp) : p.Name, Path = pp, Args = args });
                    }
                    if (safePinned.Count > 0) targetCfg.PinnedApps = safePinned;
                }
                if (loaded.DesktopShortcuts != null && loaded.DesktopShortcuts.Count > 0)
                {
                    var safeDeck = new List<DeckShortcutItem>();
                    foreach (var d in loaded.DesktopShortcuts)
                    {
                        if (d == null || !IsSafeLocalOrWebTarget(d.Target)) continue;
                        safeDeck.Add(d);
                    }
                    if (safeDeck.Count > 0) targetCfg.DesktopShortcuts = safeDeck;
                }
                if (loaded.Todos != null)
                {
                    loaded.Todos.RemoveAll(t => t == null || string.IsNullOrWhiteSpace(t.Text));
                    targetCfg.Todos = loaded.Todos;
                }
                Save(targetCfg);
                return true;
            }
            catch { return false; }
        }

        private static List<PinnedAppItem> GetDefaultPinnedApps()
        {
            var list = new List<PinnedAppItem>();
            list.Add(new PinnedAppItem { Name = "File Explorer", Path = @"C:\Windows\explorer.exe", Args = "" });

            string[] chromePaths = {
                @"C:\Program Files\Google\Chrome\Application\chrome.exe",
                @"C:\Program Files (x86)\Google\Chrome\Application\chrome.exe",
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Google\Chrome\Application\chrome.exe")
            };
            foreach (var p in chromePaths)
            {
                if (File.Exists(p))
                {
                    list.Add(new PinnedAppItem { Name = "Chrome", Path = p, Args = "" });
                    break;
                }
            }

            string vscode = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\Microsoft VS Code\Code.exe");
            if (File.Exists(vscode))
            {
                list.Add(new PinnedAppItem { Name = "VS Code", Path = vscode, Args = "" });
            }

            string wt = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WindowsApps\wt.exe");
            if (File.Exists(wt))
            {
                list.Add(new PinnedAppItem { Name = "Terminal", Path = wt, Args = "" });
            }
            else
            {
                list.Add(new PinnedAppItem { Name = "Notepad", Path = @"C:\Windows\System32\notepad.exe", Args = "" });
            }

            return list;
        }

        public static List<DeckShortcutItem> GetDefaultDeckShortcuts()
        {
            return new List<DeckShortcutItem>
            {
                new DeckShortcutItem { Label = "Unduhan", Glyph = "\uE896", AccentHex = "#F59E0B", Target = "downloads" },
                new DeckShortcutItem { Label = "Browser", Glyph = "\uE774", AccentHex = "#38BDF8", Target = "browser" },
                new DeckShortcutItem { Label = "Terminal", Glyph = "\uE756", AccentHex = "#34D399", Target = "terminal" },
                new DeckShortcutItem { Label = "Cuplik", Glyph = "\uE722", AccentHex = "#EC4899", Target = "snip" },
                new DeckShortcutItem { Label = "Setelan", Glyph = "\uE713", AccentHex = "#A78BFA", Target = "settings" },
                new DeckShortcutItem { Label = "Kunci", Glyph = "\uE72E", AccentHex = "#60A5FA", Target = "lock" }
            };
        }
    }
}
