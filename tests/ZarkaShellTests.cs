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

        public static int Main()
        {
            // Keep self-tests completely isolated from live %APPDATA%\ZarkaShell files
            Log.Enabled = false;
            ClipboardHistoryStore.PersistToDisk = false;
            FileShelfStore.PersistToDisk = false;

            Console.WriteLine("=== ZarkaShell Self-Test Suite ===");
            TestUpdater();
            TestConfigSecurityAndRecovery();
            TestMonitorAndSensors();
            TestClipboardAndFileShelf();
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
                Assert(loadedCfg != null && loadedCfg.Theme == "DarkGlass", "Config recovery: valid JSON loads cleanly");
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
    }
}
