using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

namespace AuraBar.Tests
{
    public static class TestRunner
    {
        private static int _passed;
        private static int _failed;

        private static void Assert(bool cond, string name)
        {
            if (cond)
            {
                _passed++;
                Console.WriteLine("[PASS] " + name);
            }
            else
            {
                _failed++;
                Console.WriteLine("[FAIL] " + name);
            }
        }

        [STAThread]
        public static int Main()
        {
            // Keep self-tests completely isolated from live %APPDATA%\ZarkaShell files
            Log.Enabled = false;
            ClipboardHistoryStore.PersistToDisk = false;
            FileShelfStore.PersistToDisk = false;

            Console.WriteLine("=== ZarkaShell Self-Test Suite ===");
            TestUpdater();
            TestConfigSecurityAndRecovery();
            TestJunkCleanerSecurity();
            TestMonitorAndSensors();
            TestClipboardAndFileShelf();
            TestDiagnosticsReport();
            TestWallpaperStudioV2();
            TestHudLayoutSmoke();
            Console.WriteLine(string.Format("=== Results: {0} passed, {1} failed ===", _passed, _failed));
            return _failed == 0 ? 0 : 1;
        }

        private static void TestUpdater()
        {
            Assert(AppUpdater.IsNewerVersion("v1.4.0", "1.3.0"), "SemVer: v1.4.0 > 1.3.0");
            Assert(!AppUpdater.IsNewerVersion("v1.3.0", "1.3.0"), "SemVer: v1.3.0 == 1.3.0");
            Assert(!AppUpdater.IsNewerVersion("v1.2.9", "1.3.0"), "SemVer: v1.2.9 < 1.3.0");
            Assert(!AppUpdater.IsNewerVersion("v2.0.0-beta.1", "1.3.0"), "SemVer: pre-release tag rejected");

            var allowUrlM = typeof(AppUpdater).GetMethod("IsAllowedDownloadUrl", BindingFlags.NonPublic | BindingFlags.Static);
            Assert((bool)allowUrlM.Invoke(null, new object[] { "https://github.com/zarka-studio/ZarkShell/releases/download/v1.4.0/ZarkaShell-Setup-v1.4.0-x64.exe" }), "Updater allowlist: official release URL allowed");
            Assert(!(bool)allowUrlM.Invoke(null, new object[] { "https://evil.example.com/ZarkaShell.exe" }), "Updater allowlist: external host blocked");
            Assert(!(bool)allowUrlM.Invoke(null, new object[] { "http://github.com/zarka-studio/ZarkShell/releases/download/v1.4.0/x.exe" }), "Updater allowlist: plaintext http blocked");

            var findSumM = typeof(AppUpdater).GetMethod("FindChecksumForAsset", BindingFlags.NonPublic | BindingFlags.Static);
            string fakeSums = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef  ZarkaShell-Setup-v1.4.0-x64.exe\r\n" +
                              "badhash  ZarkaShell-v1.4.0-Portable-x64.zip";
            string h1 = findSumM.Invoke(null, new object[] { fakeSums, "ZarkaShell-Setup-v1.4.0-x64.exe" }) as string;
            string h2 = findSumM.Invoke(null, new object[] { fakeSums, "ZarkaShell-v1.4.0-Portable-x64.zip" }) as string;
            Assert(h1 == "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef", "Updater checksum parser: extracts valid SHA-256");
            Assert(h2 == null, "Updater checksum parser: rejects malformed hash");
        }

        private static void TestConfigSecurityAndRecovery()
        {
            Assert(ConfigManager.IsSafeLocalOrWebTarget("https://github.com/zarka-studio/ZarkShell"), "Config target: https:// allowed");
            Assert(!ConfigManager.IsSafeLocalOrWebTarget("http://example.com"), "Config target: plaintext http:// blocked");
            Assert(!ConfigManager.IsSafeLocalOrWebTarget(@"\\attacker\share\evil.exe"), "Config target: UNC path blocked");
            Assert(!ConfigManager.IsSafeLocalOrWebTarget("javascript:alert(1)"), "Config target: javascript URI blocked");
            Assert(ConfigManager.IsSafeLocalOrWebTarget("downloads"), "Config target: built-in deck action allowed");
            Assert(ConfigManager.IsSafeLocalOrWebTarget(@"C:\Windows\explorer.exe"), "Config target: explorer.exe allowed");

            string tmpDir = Path.Combine(Path.GetTempPath(), "zarkashell_test_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmpDir);
            try
            {
                string ps1 = Path.Combine(tmpDir, "malicious.ps1");
                File.WriteAllText(ps1, "Write-Host test");
                Assert(ConfigManager.IsRiskyScriptFile(ps1), "Config script guard: .ps1 flagged risky");
                Assert(!ConfigManager.IsSafeLocalOrWebTarget(ps1), "Config target: .ps1 blocked");

                string backupFile = Path.Combine(tmpDir, "import_test.json");
                string ps1Esc = ps1.Replace("\\", "\\\\");
                string json =
                    "{" +
                    "\"Theme\":\"DarkGlass\"," +
                    "\"PinnedApps\":[" +
                    "{\"Name\":\"BadScript\",\"Path\":\"" + ps1Esc + "\",\"Args\":\"\"}," +
                    "{\"Name\":\"PowerShell\",\"Path\":\"C:\\\\Windows\\\\System32\\\\WindowsPowerShell\\\\v1.0\\\\powershell.exe\",\"Args\":\"-NoP -Enc AAAA\"}," +
                    "{\"Name\":\"Explorer\",\"Path\":\"C:\\\\Windows\\\\explorer.exe\",\"Args\":\"\"}" +
                    "]," +
                    "\"DesktopShortcuts\":[" +
                    "{\"Label\":\"BadDeck\",\"Glyph\":\"\\uE737\",\"AccentHex\":\"#FFFFFF\",\"Target\":\"" + ps1Esc + "\"}," +
                    "{\"Label\":\"HttpDeck\",\"Glyph\":\"\\uE737\",\"AccentHex\":\"#FFFFFF\",\"Target\":\"http://insecure.local\"}," +
                    "{\"Label\":\"SafeDeck\",\"Glyph\":\"\\uE774\",\"AccentHex\":\"#FFFFFF\",\"Target\":\"https://github.com\"}" +
                    "]" +
                    "}";
                File.WriteAllText(backupFile, json);

                // Verify deserialization + sanitization logic without overwriting live user config
                var tryLoadM = typeof(ConfigManager).GetMethod("TryLoadFromPath", BindingFlags.NonPublic | BindingFlags.Static);
                string corruptFile = Path.Combine(tmpDir, "corrupt.json");
                File.WriteAllText(corruptFile, "{ invalid json !!!");
                var corruptRes = tryLoadM.Invoke(null, new object[] { corruptFile, false });
                Assert(corruptRes == null, "Config recovery: corrupted JSON returns null safely");

                var loadedCfg = tryLoadM.Invoke(null, new object[] { backupFile, false }) as AppConfig;
                Assert(loadedCfg != null && loadedCfg.Theme == "LiquidGlass", "Config recovery: legacy DarkGlass migrates to LiquidGlass");
                Assert(ConfigManager.NormalizeTheme("CatppuccinMocha") == "ObsidianMatte" && ConfigManager.NormalizeTheme("NordFrost") == "ObsidianMatte" && ConfigManager.NormalizeTheme("WarmPaper") == "WarmPaper" && ConfigManager.NormalizeTheme("CyberNeon") == "CyberNeon",
                    "Theme curation: maps legacy themes cleanly to 4 signature styles");
                Assert(ConfigManager.NormalizeCardFrameStyle("gold") == "OrnamentalGold" && ConfigManager.NormalizeCardFrameStyle("CyberHud") == "CyberHud" && ConfigManager.NormalizeCardFrameStyle("minimal") == "MinimalGlow" && ConfigManager.NormalizeCardFrameStyle("") == "None",
                    "CardFrameStyle: normalizes all 4 live frame styles");
                Assert(loadedCfg != null && loadedCfg.HudScalePercent == 100, "Config defaults: HudScalePercent defaults to 100");
                Assert(loadedCfg != null && loadedCfg.ShowHudCpuCard && loadedCfg.ShowHudRamCard && loadedCfg.ShowHudNetCard && loadedCfg.ShowHudStorageCard,
                    "Config defaults: modular HUD stat cards default to true");

                string customHudJson = "{\"Theme\":\"DarkGlass\",\"HudScalePercent\":85,\"ShowHudCpuCard\":true,\"ShowHudRamCard\":true,\"ShowHudNetCard\":false,\"ShowHudStorageCard\":false,\"MinimalBarMigrated\":true}";
                string customHudFile = Path.Combine(tmpDir, "hud_custom.json");
                File.WriteAllText(customHudFile, customHudJson);
                var customHudCfg = tryLoadM.Invoke(null, new object[] { customHudFile, false }) as AppConfig;
                Assert(customHudCfg != null && customHudCfg.HudScalePercent == 85 && customHudCfg.ShowHudCpuCard && !customHudCfg.ShowHudNetCard && !customHudCfg.ShowHudStorageCard,
                    "Config custom HUD: preserves HudScalePercent and per-card toggles");
                Assert(loadedCfg != null && loadedCfg.Language == "id", "Config migration: legacy config without Language stays Indonesian (id)");
                string enJsonFile = Path.Combine(tmpDir, "lang_en.json");
                File.WriteAllText(enJsonFile, "{\"Theme\":\"DarkGlass\",\"Language\":\"en\",\"MinimalBarMigrated\":true}");
                var enCfg = tryLoadM.Invoke(null, new object[] { enJsonFile, false }) as AppConfig;
                Assert(enCfg != null && enCfg.Language == "en", "Config migration: explicit Language=en is preserved");
                Assert(L.Normalize("") == "en" && L.Normalize("id") == "id", "Localization: defaults to en and preserves id");
                Assert(L.DetectLanguage("id-ID") == "id" && L.DetectLanguage("en-US") == "en" && L.DetectLanguage("fr-FR") == "en" && L.DetectLanguage("") == "en",
                    "Localization: fresh install follows Windows display language");
                L.SetLanguage("id");
                Assert(SystemMonitor.TranslateWeatherCondition("Light rain shower") == "Hujan Ringan", "Weather copy (ID): translates Light rain shower to Hujan Ringan");
                L.SetLanguage("en");
                Assert(L.IsEn && L.T("Beranda", "Home") == "Home", "Localization (EN): switches text to English");
                Assert(SystemMonitor.TranslateWeatherCondition("Light rain shower") == "Light Rain", "Weather copy (EN): translates Light rain shower to Light Rain");
                Assert(L.PrayerDisplayName("Subuh") == "Fajr" && L.PrayerDisplayName("Isya") == "Isha", "Localization (EN): maps prayer names");
                Assert(L.DeckDefaultLabel("Unduhan", "downloads") == "Downloads" && L.DeckDefaultLabel("Kunci", "lock") == "Lock", "Localization (EN): maps built-in deck tile labels");
                L.SetLanguage("id");
                Assert(!L.IsEn && L.T("Beranda", "Home") == "Beranda", "Localization (ID): switches text back to Indonesian");
                L.SetLanguage("en");

                // Test ImportFromFile sanitization logic on an isolated AppConfig instance
                // Note: ImportFromFile calls Save(targetCfg), so test validator helpers directly to keep live %APPDATA% untouched!
                Assert(!ConfigManager.IsSafeLocalOrWebTarget(ps1), "Import guard: risky script shortcut rejected");
                Assert(!ConfigManager.IsSafeLocalOrWebTarget("http://insecure.local"), "Import guard: http:// shortcut rejected");
                Assert(ConfigManager.IsSafeLocalOrWebTarget("https://github.com"), "Import guard: https:// shortcut accepted");
            }
            finally
            {
                try { Directory.Delete(tmpDir, true); } catch { }
            }
        }

        private static void TestJunkCleanerSecurity()
        {
            var cats = JunkCleaner.GetCategories();
            Assert(cats.Count >= 8, "JunkCleaner: exposes all 8 categories");
            foreach (var c in cats)
            {
                if (c.RequiresAdmin)
                    Assert(!c.DefaultEnabled, "JunkCleaner safe default (" + c.Id + "): Admin category unchecked by default");
                if (c.Paths == null) continue;
                foreach (var p in c.Paths)
                {
                    Assert(!string.Equals(p.TrimEnd('\\'), @"C:\Windows\System32", StringComparison.OrdinalIgnoreCase),
                        "JunkCleaner path safety (" + c.Id + "): never targets System32");
                }
            }

            var safeDefaults = cats.FindAll(c => c.DefaultEnabled);
            Assert(safeDefaults.Count == 4 && safeDefaults.TrueForAll(c => !c.RequiresAdmin && !c.IsOptional),
                "JunkCleaner safe defaults: exactly 4 non-Admin safe categories enabled by default");

            Assert(JunkCleaner.RunElevatedCli(new[] { "--clean-admin" }) == 1, "JunkCleaner CLI: rejects missing args");
            Assert(JunkCleaner.RunElevatedCli(new[] { "--clean-admin", "user_temp", @"C:\Windows\System32\evil.txt" }) == 2,
                "JunkCleaner CLI: rejects output outside TEMP");
            Assert(JunkCleaner.RunElevatedCli(new[] { "--clean-admin", "user_temp", Path.Combine(Path.GetTempPath(), "not_allowed.txt") }) == 2,
                "JunkCleaner CLI: rejects invalid filename prefix");
            Assert(JunkCleaner.FormatSize(1536) == "1.5 KB", "JunkCleaner: FormatSize formats KB accurately");
        }

        private static void TestMonitorAndSensors()
        {
            var screens = MonitorManager.GetAllScreens();
            Assert(screens != null && screens.Count >= 1, "MonitorManager: detects >= 1 screen");
            Assert(screens[0].DpiScale >= 0.75 && screens[0].DpiScale <= 4.0, "MonitorManager: valid DPI scale");
            Assert(screens[0].WidthDip >= 320 && screens[0].HeightDip >= 240, "MonitorManager: valid DIP dimensions");

            var mon = new SystemMonitor();
            mon.UpdateMetrics();
            Assert(mon.RamTotalGB > 0.5, "SystemMonitor: reads total RAM");
            Assert(mon.CpuPercent >= 0 && mon.CpuPercent <= 100, "SystemMonitor: CPU percent in [0,100]");
            Assert(mon.CpuHistory.Count > 0 && mon.GpuHistory.Count > 0, "SystemMonitor: rolling history initialized");
        }

        private static void TestClipboardAndFileShelf()
        {
            var clips = new List<ClipboardEntry>();
            Assert(ClipboardHistoryStore.AddText(clips, "hello zarkashell"), "ClipboardHistory: adds text entry");
            clips[0].Pinned = true;
            for (int i = 0; i < 25; i++) ClipboardHistoryStore.AddText(clips, "item_" + i);
            Assert(clips.Exists(x => x.Pinned && x.Text == "hello zarkashell"), "ClipboardHistory: pinned item survives trim");
            Assert(clips.Count <= 21, "ClipboardHistory: caps unpinned items");

            var imgClips = new List<ClipboardEntry>();
            for (int i = 0; i < 10; i++)
                imgClips.Add(new ClipboardEntry { Id = "img" + i, IsImage = true, ImageBase64 = "AA==", Pinned = false });
            ClipboardHistoryStore.TrimAndSort(imgClips);
            Assert(imgClips.Count == 5, "ClipboardHistory: caps unpinned images to 5");

            string tmp = Path.Combine(Path.GetTempPath(), "zarka_shelf_" + Guid.NewGuid().ToString("N") + ".txt");
            File.WriteAllText(tmp, "test");
            try
            {
                var shelf = new List<FileShelfItem>();
                int added = FileShelfStore.AddPaths(shelf, new[] { tmp, @"\\unc\evil\share.txt", tmp });
                Assert(added == 1 && shelf.Count == 1, "FileShelf: deduplicates & rejects UNC paths");
            }
            finally
            {
                try { File.Delete(tmp); } catch { }
            }
        }

        private static void TestDiagnosticsReport()
        {
            var cfg = new AppConfig { Language = "en", Theme = "DarkGlass", HudScalePercent = 100 };
            string report = Log.BuildDiagnosticsReport(cfg);
            Assert(!string.IsNullOrWhiteSpace(report) && report.Contains("=== ZarkaShell Diagnostics ==="), "Diagnostics: generates structured header");
            Assert(report.Contains("Version: v") && report.Contains("Displays (") && report.Contains("Lang=en"), "Diagnostics: includes version, displays, and config");
            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!string.IsNullOrEmpty(userProfile))
                Assert(!report.Contains(userProfile), "Diagnostics: scrubs user profile path for privacy");
        }

        private static DisplayScreenInfo MakeTestMonitor(int physW, int physH, double dpiScale)
        {
            return new DisplayScreenInfo
            {
                DeviceName = "\\\\.\\DISPLAY_TEST",
                IsPrimary = true,
                BoundsPx = new System.Drawing.Rectangle(0, 0, physW, physH),
                WorkingAreaPx = new System.Drawing.Rectangle(0, 0, physW, physH - (int)Math.Round(48 * dpiScale)),
                DpiScale = dpiScale
            };
        }

        private static void TestWallpaperStudioV2()
        {
            Assert(WallpaperStudio.ArtworkPresets.Length >= 5, "WallpaperStudio v2: exposes 5 artistic scenic presets");
            string tmpDir = Path.Combine(Path.GetTempPath(), "zarka_wp_test_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmpDir);
            try
            {
                foreach (var p in WallpaperStudio.ArtworkPresets)
                {
                    string outPng = Path.Combine(tmpDir, p.Id + ".png");
                    WallpaperStudio.RenderPresetToPath(p.Id, outPng, 960, 540);
                    var fi = new FileInfo(outPng);
                    Assert(fi.Exists && fi.Length > 20 * 1024, "WallpaperStudio v2 (" + p.Id + "): renders valid PNG (" + (fi.Length / 1024) + " KB)");
                }
            }
            finally
            {
                try { Directory.Delete(tmpDir, true); } catch { }
            }
        }

        private static void TestHudLayoutSmoke()
        {
            L.SetLanguage("en");
            var scenarios = new[]
            {
                new { Name = "1280x720@150%DPI", Mon = MakeTestMonitor(1920, 1080, 1.5), Scale = 100 },
                new { Name = "1280x720@150%DPI (Small 85%)", Mon = MakeTestMonitor(1920, 1080, 1.5), Scale = 85 },
                new { Name = "1280x720@150%DPI (Large 112%)", Mon = MakeTestMonitor(1920, 1080, 1.5), Scale = 112 },
                new { Name = "1920x1080@100%DPI", Mon = MakeTestMonitor(1920, 1080, 1.0), Scale = 100 },
                new { Name = "1920x1080@100%DPI (Large 112%)", Mon = MakeTestMonitor(1920, 1080, 1.0), Scale = 112 }
            };

            foreach (var sc in scenarios)
            {
                var cfg = new AppConfig
                {
                    Language = "en",
                    Theme = "DarkGlass",
                    HudScalePercent = sc.Scale,
                    ShowHudShortcutsShelf = true,
                    ShowHudDeckRail = true,
                    ShowHudStats = true,
                    ShowHudCpuCard = true,
                    ShowHudRamCard = true,
                    ShowHudNetCard = true,
                    ShowHudStorageCard = true,
                    DesktopShortcuts = ConfigManager.GetDefaultDeckShortcuts()
                };

                for (int page = 0; page <= 2; page++)
                {
                    var r = DesktopWidgetWindow.RunLayoutSmokeCheck(cfg, sc.Mon, page);
                    Assert(r.DashboardWidth > 400 && r.MeasuredWidth <= r.SafeWidth + 1.0,
                        string.Format("HUD Layout [{0} P{1}]: width fits ({2:0} <= {3:0})", sc.Name, page, r.MeasuredWidth, r.SafeWidth));
                    Assert(r.MeasuredHeight > 200 && r.MeasuredHeight <= r.SafeHeight + 1.0,
                        string.Format("HUD Layout [{0} P{1}]: height fits zero-clip ({2:0} <= {3:0})", sc.Name, page, r.MeasuredHeight, r.SafeHeight));
                    if (page == 0)
                    {
                        Assert(r.ClockHeight >= 40 && r.StatusStripHeight >= 10,
                            string.Format("HUD Layout [{0} P0]: hero clock & status visible ({1:0}px / {2:0}px)", sc.Name, r.ClockHeight, r.StatusStripHeight));
                    }
                }
            }

            // Modular stat cards: 0 cards yields compact stage vs 4 cards at 1280x720 DIP
            var mon720 = MakeTestMonitor(1920, 1080, 1.5);
            var cfgFull = new AppConfig { Language = "en", ShowHudStats = true, DesktopShortcuts = ConfigManager.GetDefaultDeckShortcuts() };
            var cfgNoStats = new AppConfig { Language = "en", ShowHudStats = false, DesktopShortcuts = ConfigManager.GetDefaultDeckShortcuts() };
            var rFull = DesktopWidgetWindow.RunLayoutSmokeCheck(cfgFull, mon720, 0);
            var rCompact = DesktopWidgetWindow.RunLayoutSmokeCheck(cfgNoStats, mon720, 0);
            Assert(rCompact.MainStageHeight < rFull.MainStageHeight && rCompact.MeasuredHeight <= rCompact.SafeHeight + 1.0,
                string.Format("HUD Layout [Modular Stats]: 0-card stage ({0:0}) is more compact than 4-card ({1:0})", rCompact.MainStageHeight, rFull.MainStageHeight));

            // Ornamental Gold live dynamic frame on 1280x720@150%DPI across all 3 pages (includes framed Clock & Weather box)
            var cfgGold = new AppConfig
            {
                Language = "en",
                Theme = "LiquidGlass",
                CardFrameStyle = "OrnamentalGold",
                HudScalePercent = 100,
                ShowHudShortcutsShelf = true,
                ShowHudDeckRail = true,
                DesktopShortcuts = ConfigManager.GetDefaultDeckShortcuts()
            };
            for (int p = 0; p <= 2; p++)
            {
                var rg = DesktopWidgetWindow.RunLayoutSmokeCheck(cfgGold, mon720, p);
                Assert(rg.MeasuredWidth <= rg.SafeWidth + 1.0 && rg.MeasuredHeight <= rg.SafeHeight + 1.0,
                    string.Format("HUD Layout [OrnamentalGold 720p P{0}]: fits zero-clip ({1:0}x{2:0} <= {3:0}x{4:0})", p, rg.MeasuredWidth, rg.MeasuredHeight, rg.SafeWidth, rg.SafeHeight));
            }
        }
    }
}
