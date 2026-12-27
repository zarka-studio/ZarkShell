using System;
using System.Collections.Generic;
using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AuraBar
{
    public class CommandSuggestion
    {
        public string Glyph { get; set; }
        public string Title { get; set; }
        public string Subtitle { get; set; }
        public string ActionLabel { get; set; }
        public ImageSource PreviewImage { get; set; }
        public Action Execute { get; set; }
    }

    public class CommandPaletteFlyout : GlassFlyoutBase
    {
        private readonly AppConfig _cfg;
        private readonly SystemMonitor _monitor;
        private readonly Action _onApplySettings;
        private readonly Action<string> _onToast;
        private readonly Action _onOpenClipboard;
        private readonly Action _onOpenTimer;
        private readonly Action _onPeekTray;
        private readonly Action _onOpenMixer;
        private readonly Action _onOpenPrayer;
        private readonly Action _onCheckUpdates;
        private readonly Action _onOpenJunkCleaner;
        private readonly Action _onOpenFileShelf;
        private readonly TextBox _inputBox;
        private readonly StackPanel _resultsPanel;
        private List<CommandSuggestion> _currentItems = new List<CommandSuggestion>();
        private int _selectedIndex = 0;

        private static readonly Dictionary<string, Tuple<string, double>> CityTimeOffsets = new Dictionary<string, Tuple<string, double>>(StringComparer.OrdinalIgnoreCase)
        {
            { "jakarta", Tuple.Create("Jakarta (WIB)", 7.0) },
            { "bali", Tuple.Create("Bali (WITA)", 8.0) },
            { "makassar", Tuple.Create("Makassar (WITA)", 8.0) },
            { "papua", Tuple.Create("Jayapura (WIT)", 9.0) },
            { "tokyo", Tuple.Create("Tokyo (JST)", 9.0) },
            { "seoul", Tuple.Create("Seoul (KST)", 9.0) },
            { "singapore", Tuple.Create("Singapore (SGT)", 8.0) },
            { "singapura", Tuple.Create("Singapura (SGT)", 8.0) },
            { "london", Tuple.Create("London (UTC)", 0.0) },
            { "paris", Tuple.Create("Paris (CET)", 1.0) },
            { "dubai", Tuple.Create("Dubai (GST)", 4.0) },
            { "mekkah", Tuple.Create("Mekkah (AST)", 3.0) },
            { "mecca", Tuple.Create("Mecca (AST)", 3.0) },
            { "new york", Tuple.Create("New York (EST)", -5.0) },
            { "los angeles", Tuple.Create("Los Angeles (PST)", -8.0) },
            { "sydney", Tuple.Create("Sydney (AEDT)", 11.0) }
        };

        public CommandPaletteFlyout(AuraTheme theme, AppConfig cfg, SystemMonitor monitor, Action onApplySettings, Action<string> onToast, Action onOpenClipboard = null, Action onOpenTimer = null, Action onPeekTray = null, Action onOpenMixer = null, Action onOpenPrayer = null, Action onCheckUpdates = null, Action onOpenJunkCleaner = null, Action onOpenFileShelf = null)
            : base(theme, 400, 495)
        {
            _cfg = cfg;
            _monitor = monitor;
            _onApplySettings = onApplySettings;
            _onToast = onToast;
            _onOpenClipboard = onOpenClipboard;
            _onOpenTimer = onOpenTimer;
            _onPeekTray = onPeekTray;
            _onOpenMixer = onOpenMixer;
            _onOpenPrayer = onOpenPrayer;
            _onCheckUpdates = onCheckUpdates;
            _onOpenJunkCleaner = onOpenJunkCleaner;
            _onOpenFileShelf = onOpenFileShelf;

            var stack = new StackPanel();

            // Header input box
            var inputBorder = new Border
            {
                Background = theme.PillBg,
                BorderBrush = theme.Accent,
                BorderThickness = new Thickness(1.2),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(10, 7, 10, 7),
                Margin = new Thickness(0, 0, 0, 10)
            };

            var inputDock = new DockPanel();
            var searchGlyph = UiHelpers.CreateGlyph("\uE721", 13.5, theme.Accent);
            searchGlyph.Margin = new Thickness(0, 0, 8, 0);
            DockPanel.SetDock(searchGlyph, Dock.Left);
            inputDock.Children.Add(searchGlyph);

            var runBtn = CreateActionButton("Enter", () => RunFirstSuggestion(), true);
            runBtn.Padding = new Thickness(10, 3, 10, 3);
            runBtn.FontSize = 11;
            DockPanel.SetDock(runBtn, Dock.Right);
            inputDock.Children.Add(runBtn);

            _inputBox = new TextBox
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = theme.TextPrimary,
                CaretBrush = theme.Accent,
                FontFamily = UiHelpers.UiFont,
                FontSize = 13,
                VerticalContentAlignment = VerticalAlignment.Center
            };
            _inputBox.TextChanged += (s, e) => UpdateSuggestions(_inputBox.Text);
            _inputBox.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Down && _currentItems.Count > 0)
                {
                    e.Handled = true;
                    int max = Math.Min(7, _currentItems.Count) - 1;
                    _selectedIndex = (_selectedIndex >= max) ? 0 : (_selectedIndex + 1);
                    RedrawSuggestionList();
                }
                else if (e.Key == Key.Up && _currentItems.Count > 0)
                {
                    e.Handled = true;
                    int max = Math.Min(7, _currentItems.Count) - 1;
                    _selectedIndex = (_selectedIndex <= 0) ? max : (_selectedIndex - 1);
                    RedrawSuggestionList();
                }
                else if (e.Key == Key.Enter)
                {
                    e.Handled = true;
                    RunSelectedSuggestion();
                }
            };
            inputDock.Children.Add(_inputBox);
            inputBorder.Child = inputDock;
            stack.Children.Add(inputBorder);

            _resultsPanel = new StackPanel();
            var scroller = new SmoothScrollViewer
            {
                MaxHeight = 360,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = _resultsPanel
            };
            stack.Children.Add(scroller);

            RootBorder.Child = stack;

            Loaded += (s, e) =>
            {
                _inputBox.Focus();
                UpdateSuggestions("");
            };
        }

        private void RunFirstSuggestion()
        {
            RunSelectedSuggestion();
        }

        private void RecordRecentCommand(string cmd)
        {
            string c = (cmd ?? "").Trim();
            if (string.IsNullOrEmpty(c) || c.Length < 2) return;
            _cfg.RecentCommands.RemoveAll(x => string.Equals(x, c, StringComparison.OrdinalIgnoreCase));
            _cfg.RecentCommands.Insert(0, c);
            if (_cfg.RecentCommands.Count > 6) _cfg.RecentCommands.RemoveRange(6, _cfg.RecentCommands.Count - 6);
            ConfigManager.Save(_cfg);
        }

        private void RunSelectedSuggestion()
        {
            if (_currentItems.Count > 0)
            {
                int idx = Math.Max(0, Math.Min(_selectedIndex, _currentItems.Count - 1));
                var act = _currentItems[idx].Execute;
                if (act != null)
                {
                    RecordRecentCommand(_inputBox.Text);
                    Close();
                    act();
                }
            }
        }

        private void RedrawSuggestionList()
        {
            _resultsPanel.Children.Clear();
            var top = _currentItems.Take(7).ToList();
            for (int i = 0; i < top.Count; i++)
            {
                _resultsPanel.Children.Add(RenderSuggestionCard(top[i], i == _selectedIndex));
            }
        }

        private void UpdateSuggestions(string raw)
        {
            _resultsPanel.Children.Clear();
            _currentItems.Clear();
            _selectedIndex = 0;

            string q = (raw ?? "").Trim();

            if (string.IsNullOrEmpty(q))
            {
                RenderEmptyHints();
                return;
            }

            // 1. Smart Dock Natural Commands + Language switch
            TryAddLanguageCommands(q);
            TryAddDockCommands(q);

            // 2. Live Weather inside Search ("weather", "cuaca", "cuaca bandung")
            TryAddWeatherMatch(q);

            // 3. Live Math Evaluator ("12*8.5", "(250+50)/2")
            TryAddMath(q);

            // 4. Currency & Unit Conversions ("100 usd to idr", "30 c to f", "10 km to miles")
            TryAddConversions(q);

            // 5. World Time ("time in tokyo", "jam di london")
            TryAddWorldTime(q);

            // 6. Running Windows (Switch to) + Fuzzy Apps
            TryAddRunningWindowMatches(q);
            TryAddAppMatches(q);

            // 7. Quick File Search (Desktop, Documents, Downloads)
            if (q.Length >= 3) TryAddFileMatches(q);

            // 8. Google Search fallback
            _currentItems.Add(new CommandSuggestion
            {
                Glyph = "\uE774",
                Title = L.T("Cari di Google: \"", "Search Google: \"") + q + "\"",
                Subtitle = L.T("Buka pencarian web di browser", "Open web search in browser"),
                ActionLabel = L.T("Cari", "Search"),
                Execute = () =>
                {
                    try { Process.Start(new ProcessStartInfo("https://www.google.com/search?q=" + Uri.EscapeDataString(q)) { UseShellExecute = true }); } catch { }
                }
            });

            RedrawSuggestionList();
        }

        private void TryAddLanguageCommands(string q)
        {
            string low = (q ?? "").Trim().ToLowerInvariant();
            if (low.Contains("english") || low.Contains("inggris") || low == "en" || low == "lang en")
            {
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE775",
                    Title = "Switch Language to English",
                    Subtitle = "Ubah seluruh antarmuka ZarkaShell ke Bahasa Inggris", // l10n-ok
                    ActionLabel = "English",
                    Execute = () =>
                    {
                        _cfg.Language = "en";
                        L.SetLanguage("en");
                        ConfigManager.Save(_cfg);
                        if (_onApplySettings != null) _onApplySettings();
                        if (_onToast != null) _onToast("Language switched to English");
                    }
                });
            }
            if (low.Contains("indonesia") || low.Contains("indo") || low == "id" || low == "lang id" || low.Contains("bahasa"))
            {
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE775",
                    Title = "Ubah Bahasa ke Indonesia", // l10n-ok
                    Subtitle = "Switch ZarkaShell interface to Bahasa Indonesia",
                    ActionLabel = "Indonesia",
                    Execute = () =>
                    {
                        _cfg.Language = "id";
                        L.SetLanguage("id");
                        ConfigManager.Save(_cfg);
                        if (_onApplySettings != null) _onApplySettings();
                        if (_onToast != null) _onToast("Bahasa diubah ke Indonesia");
                    }
                });
            }
        }

        private void TryAddWeatherMatch(string q)
        {
            string lower = q.ToLowerInvariant();
            if (!lower.StartsWith("weather") && !lower.StartsWith("cuaca")) return;

            string cityArg = "";
            if (lower.StartsWith("weather ")) cityArg = q.Substring(8).Trim();
            else if (lower.StartsWith("cuaca ")) cityArg = q.Substring(6).Trim();

            if (!string.IsNullOrEmpty(cityArg))
            {
                string cCopy = cityArg;
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE753",
                    Title = L.T("Atur Lokasi Cuaca: ", "Set Weather City: ") + cCopy,
                    Subtitle = L.T("Perbarui kartu cuaca di dock ke kota ", "Update weather card to ") + cCopy,
                    ActionLabel = L.T("Atur", "Set"),
                    Execute = () =>
                    {
                        _cfg.WeatherCity = cCopy;
                        ConfigManager.Save(_cfg);
                        _monitor.RefreshWeatherIfNeeded(cCopy, true);
                        if (_onToast != null) _onToast(L.T("☁ Lokasi cuaca: ", "☁ Weather city: ") + cCopy);
                    }
                });
            }
            else if (_monitor.Weather != null)
            {
                var w = _monitor.Weather;
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE753",
                    Title = w.TempC + " · " + L.WeatherCondition(w.Condition) + " (" + w.City + ")",
                    Subtitle = (string.IsNullOrEmpty(w.HighLow) ? L.T("Cuaca saat ini", "Current weather") : w.HighLow) + L.T(" · Ketik 'cuaca <kota>' untuk ganti kota", " · Type 'weather <city>' to change city"),
                    ActionLabel = L.T("Muat Ulang", "Refresh"),
                    Execute = () =>
                    {
                        _monitor.RefreshWeatherIfNeeded(_cfg.WeatherCity, true);
                        if (_onToast != null) _onToast(L.T("↻ Memperbarui cuaca...", "↻ Refreshing weather..."));
                    }
                });
            }
        }

        private void TryAddRunningWindowMatches(string q)
        {
            string lower = q.ToLowerInvariant();
            var wins = NativeMethods.GetOpenWindows(IntPtr.Zero);
            foreach (var w in wins)
            {
                string wTitle = w.Title ?? "";
                string wProc = w.ProcessName ?? "";
                if (wTitle.ToLowerInvariant().Contains(lower) ||
                    wProc.ToLowerInvariant().Contains(lower))
                {
                    var wCopy = w;
                    _currentItems.Add(new CommandSuggestion
                    {
                        Glyph = "\uE737",
                        Title = wTitle,
                        Subtitle = L.T("Sedang Berjalan (", "Running (") + wProc + L.T(") · Pindah ke jendela", ") · Switch to window"),
                        ActionLabel = L.T("Buka", "Switch"),
                        Execute = () => NativeMethods.ToggleWindowFocus(wCopy.Handle)
                    });
                }
            }
        }

        private void RenderEmptyHints()
        {
            // Recently used
            if (_cfg.RecentCommands != null && _cfg.RecentCommands.Count > 0)
            {
                var recTitle = UiHelpers.CreateText(L.T("Terakhir digunakan:", "Recently used:"), 11.5, Theme.Accent, FontWeights.SemiBold);
                recTitle.Margin = new Thickness(2, 0, 0, 6);
                _resultsPanel.Children.Add(recTitle);

                var recWrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
                foreach (var rec in _cfg.RecentCommands.Take(6))
                {
                    string rCopy = rec;
                    var chip = new Border
                    {
                        Background = Theme.AccentSoft,
                        BorderBrush = Theme.Accent,
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(9),
                        Padding = new Thickness(9, 4, 9, 4),
                        Margin = new Thickness(0, 0, 6, 6),
                        Cursor = Cursors.Hand,
                        Child = UiHelpers.CreateText("↺ " + rec, 11.3, Theme.TextPrimary, FontWeights.Medium)
                    };
                    chip.MouseEnter += (s, e) => chip.Opacity = 0.85;
                    chip.MouseLeave += (s, e) => chip.Opacity = 1.0;
                    chip.MouseLeftButtonUp += (s, e) =>
                    {
                        _inputBox.Text = rCopy;
                        _inputBox.CaretIndex = rCopy.Length;
                        _inputBox.Focus();
                    };
                    recWrap.Children.Add(chip);
                }
                _resultsPanel.Children.Add(recWrap);
            }

            var hintTitle = UiHelpers.CreateText(L.T("Coba ketik perintah atau cari cepat:", "Try typing a command or quick search:"), 11.5, Theme.TextSecondary, FontWeights.SemiBold);
            hintTitle.Margin = new Thickness(2, 0, 0, 8);
            _resultsPanel.Children.Add(hintTitle);

            var chipsWrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
            string[] samples = L.IsEn
                ? new[] {
                    "frame", "clean", "ram", "obsidian",
                    "warm paper", "mixer", "dodge", "clipboard",
                    "note new idea", "todo review", "12*8.5", "30 c to f"
                }
                : new[] {
                    "bingkai", "sampah", "ram", "obsidian",
                    "warm paper", "mixer", "dodge", "clipboard",
                    "catatan ide baru", "tugas review", "12*8.5", "cuaca"
                };
            foreach (var sample in samples)
            {
                string sCopy = sample;
                var chip = new Border
                {
                    Background = Theme.PillBg,
                    BorderBrush = Theme.BorderStroke,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(9),
                    Padding = new Thickness(9, 4, 9, 4),
                    Margin = new Thickness(0, 0, 6, 6),
                    Cursor = Cursors.Hand,
                    Child = UiHelpers.CreateText(sample, 11.5, Theme.TextPrimary)
                };
                chip.MouseEnter += (s, e) => chip.Background = Theme.PillHoverBg;
                chip.MouseLeave += (s, e) => chip.Background = Theme.PillBg;
                chip.MouseLeftButtonUp += (s, e) =>
                {
                    _inputBox.Text = sCopy;
                    _inputBox.CaretIndex = sCopy.Length;
                    _inputBox.Focus();
                };
                chipsWrap.Children.Add(chip);
            }
            _resultsPanel.Children.Add(chipsWrap);

            var tip = UiHelpers.CreateText(L.T("Tips: Ketik nama aplikasi (vsc, chrome), file di Downloads/Documents, matematika, konversi satuan, zona waktu, atau perintah gaya dock.", "Tips: Type an app name (vsc, chrome), a file in Downloads/Documents, math, unit conversion, world time, or dock commands."), 11, Theme.TextSecondary);
            tip.TextWrapping = TextWrapping.Wrap;
            tip.Margin = new Thickness(2, 2, 2, 0);
            _resultsPanel.Children.Add(tip);
        }

        private void TryAddDockCommands(string q)
        {
            string lower = q.ToLowerInvariant();

            // Accent color ("make it pink", "warna ungu", "accent blue", or just color name!)
            foreach (var kv in AuraTheme.NamedAccents)
            {
                if (lower == kv.Key ||
                    lower.Contains("make it " + kv.Key) ||
                    lower.Contains("warna " + kv.Key) ||
                    lower.Contains("accent " + kv.Key) ||
                    lower.Contains("color " + kv.Key))
                {
                    string colorName = CultureInfo.CurrentCulture.TextInfo.ToTitleCase(kv.Key);
                    string hex = kv.Value;
                    _currentItems.Add(new CommandSuggestion
                    {
                        Glyph = "\uE790",
                        Title = L.T("Ubah Warna Aksen: ", "Change Accent Color: ") + colorName,
                        Subtitle = L.T("Perintah Dock · Langsung ganti tema warna", "Dock Command · Switch accent immediately"),
                        ActionLabel = L.T("Terapkan", "Apply"),
                        Execute = () =>
                        {
                            _cfg.AccentName = colorName;
                            _cfg.AccentHex = hex;
                            ConfigManager.Save(_cfg);
                            _onApplySettings();
                            if (_onToast != null) _onToast(L.T("✓ Warna Aksen: ", "✓ Accent Color: ") + colorName);
                        }
                    });
                    break;
                }
            }

            // Corner radius ("corner radius 100", "sudut 50")
            var radMatch = Regex.Match(lower, @"(?:corner\s*radius|radius|sudut)\s*(\d{1,3})");
            if (radMatch.Success)
            {
                int val = Math.Max(0, Math.Min(100, int.Parse(radMatch.Groups[1].Value)));
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE740",
                    Title = L.Format("Atur Corner Radius ke {0}%", "Set Corner Radius to {0}%", val),
                    Subtitle = L.T("Perintah Dock · Kelengkungan kapsul bar", "Dock Command · Bar corner curvature"),
                    ActionLabel = L.T("Terapkan", "Apply"),
                    Execute = () =>
                    {
                        _cfg.CornerRadiusPercent = val;
                        ConfigManager.Save(_cfg);
                        _onApplySettings();
                        if (_onToast != null) _onToast("✓ Corner Radius " + val + "%");
                    }
                });
            }

            // Opacity / transparency ("opacity 30", "transparan 25", "bening 20")
            var opMatch = Regex.Match(lower, @"(?:opacity|opasitas|transparan|transparansi|bening)\s*(\d{1,3})");
            if (opMatch.Success)
            {
                int val = Math.Max(10, Math.Min(95, int.Parse(opMatch.Groups[1].Value)));
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE790",
                    Title = L.Format("Atur Opasitas Kaca ke {0}%", "Set Glass Opacity to {0}%", val),
                    Subtitle = L.T("Perintah Dock · Makin kecil makin transparan/bening", "Dock Command · Lower values are more transparent"),
                    ActionLabel = L.T("Terapkan", "Apply"),
                    Execute = () =>
                    {
                        _cfg.OpacityPercent = val;
                        ConfigManager.Save(_cfg);
                        _onApplySettings();
                        if (_onToast != null) _onToast(L.Format("✓ Opasitas Kaca: {0}%", "✓ Glass Opacity: {0}%", val));
                    }
                });
            }

            // Dock size ("dock size 80", "ukuran 90")
            var sizeMatch = Regex.Match(lower, @"(?:dock\s*size|size|ukuran)\s*(\d{1,3})");
            if (sizeMatch.Success)
            {
                int val = Math.Max(75, Math.Min(110, int.Parse(sizeMatch.Groups[1].Value)));
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE740",
                    Title = L.Format("Atur Ukuran Dock ke {0}%", "Set Dock Size to {0}%", val),
                    Subtitle = L.T("Perintah Dock · Skala tinggi bar", "Dock Command · Bar height scale"),
                    ActionLabel = L.T("Terapkan", "Apply"),
                    Execute = () =>
                    {
                        _cfg.DockSizePercent = val;
                        ConfigManager.Save(_cfg);
                        _onApplySettings();
                        if (_onToast != null) _onToast(L.Format("✓ Ukuran Dock {0}%", "✓ Dock Size {0}%", val));
                    }
                });
            }

            // Volume ("volume 50", "vol 30")
            var volMatch = Regex.Match(lower, @"(?:volume|vol|suara)\s*(\d{1,3})");
            if (volMatch.Success)
            {
                int val = Math.Max(0, Math.Min(100, int.Parse(volMatch.Groups[1].Value)));
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE767",
                    Title = L.Format("Atur Volume ke {0}%", "Set Volume to {0}%", val),
                    Subtitle = L.T("Kontrol Sistem · Master Speakers", "System Control · Master Speakers"),
                    ActionLabel = L.T("Atur", "Set"),
                    Execute = () =>
                    {
                        AudioController.SetVolumePercent(val);
                        if (_onToast != null) _onToast("✓ Volume " + val + "%");
                    }
                });
            }

            // Brightness ("brightness 70", "kecerahan 60")
            var briMatch = Regex.Match(lower, @"(?:brightness|kecerahan|layar)\s*(\d{1,3})");
            if (briMatch.Success)
            {
                int val = Math.Max(5, Math.Min(100, int.Parse(briMatch.Groups[1].Value)));
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE706",
                    Title = L.Format("Atur Kecerahan Layar ke {0}%", "Set Screen Brightness to {0}%", val),
                    Subtitle = L.T("Kontrol Sistem · Display", "System Control · Display"),
                    ActionLabel = L.T("Atur", "Set"),
                    Execute = () =>
                    {
                        _monitor.SetBrightness(val);
                        if (_onToast != null) _onToast(L.Format("✓ Kecerahan {0}%", "✓ Brightness {0}%", val));
                    }
                });
            }

            // Clipboard / Timer / Mixer / Prayer / Studio Theme / Dodge / Quick Note / Quick Todo
            if (_onCheckUpdates != null && (lower.Contains("update") || lower.Contains("perbarui") || lower.Contains("versi")))
            {
                var cached = AppUpdater.LatestResult;
                bool hasUpd = cached != null && cached.HasUpdate;
                string sub = hasUpd
                    ? L.Format("Versi baru v{0} tersedia — klik untuk lihat catatan rilis & pasang 1-klik", "New version v{0} available — click to view release notes & install", cached.LatestVersion)
                    : L.Format("Cek rilis terbaru di GitHub (saat ini v{0})", "Check latest GitHub release (currently v{0})", AppUpdater.GetCurrentVersionString());
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = hasUpd ? "\uE896" : "\uE895",
                    Title = hasUpd ? L.Format("Update ZarkaShell ke v{0}", "Update ZarkaShell to v{0}", cached.LatestVersion) : L.T("Cek Pembaruan ZarkaShell (GitHub Releases)", "Check ZarkaShell Updates (GitHub Releases)"),
                    Subtitle = sub,
                    ActionLabel = hasUpd ? "Update" : L.T("Cek", "Check"),
                    Execute = _onCheckUpdates
                });
            }
            if (_onOpenMixer != null && (lower.Contains("mixer") || lower.Contains("audio") || lower == "vol" || lower == "volume"))
            {
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE767",
                    Title = L.T("Buka Volume Mixer Per-Aplikasi", "Open Per-App Volume Mixer"),
                    Subtitle = L.T("Atur volume Chrome, Game, Media Player secara terpisah", "Adjust Chrome, Game, and Media Player volumes individually"),
                    ActionLabel = L.T("Buka", "Open"),
                    Execute = _onOpenMixer
                });
            }
            if (lower.Contains("sholat") || lower.Contains("shalat") || lower.Contains("adzan") || lower.Contains("jadwal") || lower.Contains("prayer"))
            {
                string nextSum = (_monitor.PrayerTimes != null && _monitor.PrayerTimes.Loaded)
                    ? _monitor.PrayerTimes.GetNextPrayerSummary()
                    : L.T("Kemenag RI (Memuat...)", "Prayer API (Loading...)");
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE708",
                    Title = L.T("Jadwal Sholat Hari Ini · ", "Today's Prayer Times · ") + nextSum,
                    Subtitle = L.T("Lihat 5 waktu lengkap (Subuh, Dzuhur, Ashar, Maghrib, Isya)", "View all 5 daily prayer times (Fajr, Dhuhr, Asr, Maghrib, Isha)"),
                    ActionLabel = L.T("Lihat", "View"),
                    Execute = () => { if (_onOpenPrayer != null) _onOpenPrayer(); }
                });
            }
            if (lower.Contains("sampah") || lower.Contains("junk") || lower.Contains("temp") || lower.Contains("bersih") || lower.Contains("clean"))
            {
                if (_onOpenJunkCleaner != null)
                {
                    _currentItems.Add(new CommandSuggestion
                    {
                        Glyph = "\uE74D",
                        Title = L.T("Buka Pembersih Sampah (Pindai & Pilih)", "Open Junk Cleaner (Scan & Choose)"),
                        Subtitle = L.T("Lihat ukuran file sementara & cache per kategori sebelum menghapus", "Inspect temp & cache folder sizes by category before cleaning"),
                        ActionLabel = L.T("Buka", "Open"),
                        Execute = _onOpenJunkCleaner
                    });
                }
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE74D",
                    Title = L.T("Pembersihan Cepat Aman (Tanpa Admin)", "Quick Safe Clean (No Admin)"),
                    Subtitle = L.T("Hapus %TEMP%, Windows Temp, crash dumps & cache tanpa UAC", "Clean %TEMP%, Windows Temp, crash dumps & caches without UAC"),
                    ActionLabel = L.T("Hapus", "Clean"),
                    Execute = () =>
                    {
                        if (_onToast != null) _onToast(L.T("🗑 Membersihkan file sementara aman...", "🗑 Running safe temp cleanup..."));
                        var safeIds = JunkCleaner.GetCategories().Where(c => c.DefaultEnabled && !c.RequiresAdmin).Select(c => c.Id).ToList();
                        JunkCleaner.CleanCategoriesAsync(safeIds, false).ContinueWith(t =>
                        {
                            Application.Current.Dispatcher.BeginInvoke(new Action(() =>
                            {
                                if (t.IsFaulted || t.Result == null)
                                {
                                    if (_onToast != null) _onToast(L.T("⚠ Gagal membersihkan sebagian folder sampah", "⚠ Failed to clean some temp folders"));
                                    return;
                                }
                                var r = t.Result;
                                _monitor.UpdateMetrics();
                                string msg = L.Format("✓ {0} sampah dibersihkan ({1} file)", "✓ {0} junk cleaned ({1} files)", JunkCleaner.FormatSize(r.DeletedBytes), r.DeletedFiles);
                                if (_onToast != null) _onToast(msg);
                            }));
                        });
                    }
                });
            }
            if (lower == "ram" || lower.Contains("bersihkan ram") || lower.Contains("optimalkan") || lower.Contains("trim ram") || lower.Contains("optimize"))
            {
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE9D9",
                    Title = L.T("Optimalkan RAM Sekarang", "Optimize RAM Now"),
                    Subtitle = L.T("Pangkas cache memori latar belakang secara aman tanpa menutup aplikasi", "Safely trim unused background memory cache without closing apps"),
                    ActionLabel = L.T("Optimalkan", "Optimize"),
                    Execute = () =>
                    {
                        System.Threading.Tasks.Task.Run(() =>
                        {
                            var res = NativeMethods.OptimizeSystemRam();
                            Application.Current.Dispatcher.BeginInvoke(new Action(() =>
                            {
                                _monitor.UpdateMetrics();
                                if (_onToast == null) return;
                                if (res.CooldownSkipped)
                                    _onToast(L.T("✓ RAM baru saja dioptimalkan", "✓ RAM was just optimized"));
                                else if (res.FreedMB > 0)
                                    _onToast(string.Format("✓ RAM: -{0} MB ({1}% → {2}%)", res.FreedMB, res.BeforePercent, res.AfterPercent));
                                else
                                    _onToast(L.T("✓ RAM sudah optimal", "✓ RAM is already optimal"));
                            }));
                        });
                    }
                });
            }
            if (lower.Contains("dodge") || lower.Contains("sembunyi bar"))
            {
                bool nextDodge = !_cfg.SmartDodgeBar;
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE75B",
                    Title = nextDodge ? L.T("Aktifkan Smart Dodge Bar", "Enable Smart Dodge Bar") : L.T("Matikan Smart Dodge Bar", "Disable Smart Dodge Bar"),
                    Subtitle = nextDodge ? L.T("Bar otomatis mundur saat tertutup jendela maksimal", "Bar automatically hides when overlapped by maximized windows") : L.T("Bar selalu terlihat di layar", "Bar stays always visible on screen"),
                    ActionLabel = nextDodge ? L.T("Aktifkan", "Enable") : L.T("Matikan", "Disable"),
                    Execute = () =>
                    {
                        _cfg.SmartDodgeBar = nextDodge;
                        ConfigManager.Save(_cfg);
                        _onApplySettings();
                        if (_onToast != null) _onToast(nextDodge ? L.T("✓ Smart Dodge Aktif", "✓ Smart Dodge Enabled") : L.T("✓ Smart Dodge Dimatikan", "✓ Smart Dodge Disabled"));
                    }
                });
            }
            if (lower.Contains("cyber") || lower.Contains("neon"))
            {
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE790",
                    Title = L.T("Gaya Tema: Cyber Neon (Non-Kaca)", "Theme Style: Cyber Neon (Opaque)"),
                    Subtitle = L.T("Dasar arang solid + garis tepi neon tajam", "Solid charcoal base + crisp neon border"),
                    ActionLabel = L.T("Terapkan", "Apply"),
                    Execute = () =>
                    {
                        _cfg.Theme = "CyberNeon";
                        _cfg.AutoDayNightTheme = false;
                        ConfigManager.Save(_cfg);
                        _onApplySettings();
                        if (_onToast != null) _onToast(L.T("⚡ Tema: Cyber Neon", "⚡ Theme: Cyber Neon"));
                    }
                });
            }
            if (lower.Contains("wallpaper") || lower.Contains("fit") || lower.Contains("stretch") || lower.Contains("center"))
            {
                string[,] fits = {
                    { "Fill", L.T("Penuh (Fill)", "Fill") },
                    { "Fit", L.T("Pas Utuh (Fit)", "Fit") },
                    { "Stretch", L.T("Rentang (Stretch)", "Stretch") },
                    { "Center", L.T("Tengah (Center)", "Center") }
                };
                for (int fi = 0; fi < fits.GetLength(0); fi++)
                {
                    string fMode = fits[fi, 0];
                    string fLabel = fits[fi, 1];
                    if (lower.Contains(fMode.ToLowerInvariant()) || (lower.Contains("wallpaper") && fi == 0))
                    {
                        _currentItems.Add(new CommandSuggestion
                        {
                            Glyph = "\uEB9F",
                            Title = L.T("Penyesuaian Wallpaper: ", "Wallpaper Fit: ") + fLabel,
                            Subtitle = L.T("Atur cara gambar wallpaper menyesuaikan resolusi layar", "Adjust how the wallpaper scales to your screen"),
                            ActionLabel = L.T("Terapkan", "Apply"),
                            Execute = () =>
                            {
                                _cfg.WallpaperFitMode = fMode;
                                ConfigManager.Save(_cfg);
                                string curWp = NativeMethods.GetWallpaperPath();
                                if (!string.IsNullOrEmpty(curWp)) WallpaperStudio.ApplyWallpaperEverywhere(curWp, fMode);
                                LiquidGlassRenderer.ReleaseWallpaperCache();
                                _onApplySettings();
                                if (_onToast != null) _onToast(L.T("🖼 Mode Wallpaper: ", "🖼 Wallpaper Fit: ") + fLabel);
                            }
                        });
                    }
                }
            }
            foreach (var preset in WallpaperStudio.GetAllPresets())
            {
                string pNameLower = preset.Name.ToLowerInvariant();
                if (lower.Contains(preset.Id) || pNameLower.Contains(lower) && lower.Length >= 3 || (lower.Contains("tema") && lower.Contains(pNameLower.Split(' ')[0])))
                {
                    var pCopy = preset;
                    _currentItems.Add(new CommandSuggestion
                    {
                        Glyph = pCopy.IsArtwork ? "\uEB9F" : "\uE790",
                        Title = (pCopy.IsArtwork ? L.T("Wallpaper Pemandangan: ", "Scenic Wallpaper: ") : L.T("Terapkan Studio Preset: ", "Apply Studio Preset: ")) + pCopy.Name,
                        Subtitle = pCopy.IsArtwork
                            ? L.Format("Ilustrasi HD + HUD Bening ({0}%) + Sinkron Lock Screen", "HD Artwork + Clear HUD ({0}%) + Lock Screen Sync", pCopy.HudOpacityPercent)
                            : L.T("Ganti wallpaper semua Virtual Desktop + Lock Screen + Tema Bar", "Update wallpaper across Virtual Desktops + Lock Screen + Bar Theme"),
                        ActionLabel = L.T("Terapkan", "Apply"),
                        Execute = () =>
                        {
                            string path = WallpaperStudio.EnsurePresetWallpaperFile(pCopy.Id);
                            WallpaperStudio.ApplyWallpaperEverywhere(path, _cfg.WallpaperFitMode);
                            _cfg.Theme = pCopy.BarTheme;
                            _cfg.AccentName = pCopy.Name;
                            _cfg.AccentHex = pCopy.AccentHex;
                            _cfg.OpacityPercent = pCopy.OpacityPercent;
                            _cfg.HudOpacityPercent = pCopy.HudOpacityPercent;
                            _cfg.AutoSyncWallpaperAccent = false;
                            _cfg.AutoDayNightTheme = false;
                            ConfigManager.Save(_cfg);
                            _onApplySettings();
                            if (_onToast != null) _onToast(L.T("🎨 Wallpaper & Tema: ", "🎨 Wallpaper & Theme: ") + pCopy.Name);
                        }
                    });
                }
            }
            var hudOpMatch = Regex.Match(lower, @"hud\s*(\d{1,3})");
            if (hudOpMatch.Success)
            {
                int val = Math.Max(5, Math.Min(95, int.Parse(hudOpMatch.Groups[1].Value)));
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE7B3",
                    Title = L.Format("Atur Transparansi Kartu HUD ke {0}%", "Set HUD Card Opacity to {0}%", val),
                    Subtitle = L.T("Makin kecil, gambar wallpaper di belakang makin jelas", "Lower values make the background wallpaper clearer"),
                    ActionLabel = L.T("Terapkan", "Apply"),
                    Execute = () =>
                    {
                        _cfg.HudOpacityPercent = val;
                        ConfigManager.Save(_cfg);
                        _onApplySettings();
                        if (_onToast != null) _onToast(L.Format("✓ Transparansi HUD: {0}%", "✓ HUD Opacity: {0}%", val));
                    }
                });
            }
            else if (lower.Contains("pamer gambar") || lower.Contains("hud bening") || lower.Contains("clear hud"))
            {
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE7B3",
                    Title = L.T("Mode HUD Bening (22%) — Pamer Gambar Wallpaper", "Clear HUD Mode (22%) — Showcase Wallpaper"),
                    Subtitle = L.T("Membuat kartu dashboard bening agar gambar wallpaper terlihat jelas", "Makes HUD cards translucent so your wallpaper shines through"),
                    ActionLabel = L.T("Terapkan", "Apply"),
                    Execute = () =>
                    {
                        _cfg.HudOpacityPercent = 22;
                        ConfigManager.Save(_cfg);
                        _onApplySettings();
                        if (_onToast != null) _onToast(L.T("✨ Mode HUD Bening Aktif (22%)", "✨ Clear HUD Mode Enabled (22%)"));
                    }
                });
            }
            if (lower.StartsWith("catatan ") || lower.StartsWith("note "))
            {
                string noteText = q.Substring(q.IndexOf(' ') + 1).Trim();
                if (!string.IsNullOrEmpty(noteText))
                {
                    _currentItems.Add(new CommandSuggestion
                    {
                        Glyph = "\uE70B",
                        Title = L.T("Tambah ke Catatan Cepat: \"", "Add to Quick Note: \"") + noteText + "\"",
                        Subtitle = L.T("Langsung tersimpan di halaman Planner Dashboard", "Saved directly to Planner scratchpad"),
                        ActionLabel = L.T("Simpan", "Save"),
                        Execute = () =>
                        {
                            _cfg.Scratchpad = string.IsNullOrWhiteSpace(_cfg.Scratchpad)
                                ? ("• " + noteText)
                                : (_cfg.Scratchpad.TrimEnd() + "\r\n• " + noteText);
                            ConfigManager.Save(_cfg);
                            _onApplySettings();
                            if (_onToast != null) _onToast(L.T("✓ Ditambahkan ke Catatan Cepat", "✓ Added to Quick Note"));
                        }
                    });
                }
            }
            if (lower.StartsWith("tugas ") || lower.StartsWith("todo "))
            {
                string rawTodo = q.Substring(q.IndexOf(' ') + 1).Trim();
                if (!string.IsNullOrEmpty(rawTodo))
                {
                    string dueTime = null;
                    string cleanTodo = rawTodo;
                    var tm = Regex.Match(rawTodo, @"(?:\s+(?:jam|pukul|at)|@)\s*(\d{1,2})[:.](\d{2})\b", RegexOptions.IgnoreCase);
                    if (tm.Success)
                    {
                        int hh, mm;
                        if (int.TryParse(tm.Groups[1].Value, out hh) && int.TryParse(tm.Groups[2].Value, out mm) && hh >= 0 && hh <= 23 && mm >= 0 && mm <= 59)
                        {
                            dueTime = string.Format("{0:00}:{1:00}", hh, mm);
                            cleanTodo = (rawTodo.Substring(0, tm.Index) + rawTodo.Substring(tm.Index + tm.Length)).Trim();
                            if (string.IsNullOrEmpty(cleanTodo)) cleanTodo = rawTodo;
                        }
                    }

                    _currentItems.Add(new CommandSuggestion
                    {
                        Glyph = dueTime != null ? "\uE823" : "\uE73A",
                        Title = (dueTime != null ? (L.T("⏰ Pengingat ", "⏰ Reminder ") + dueTime + ": \"") : L.T("Tambah Tugas Hari Ini: \"", "Add Today's Task: \"")) + cleanTodo + "\"",
                        Subtitle = dueTime != null ? (L.T("Masuk Agenda Hari Ini + notifikasi otomatis pukul ", "Added to Today's Agenda + auto reminder at ") + dueTime) : L.T("Masuk ke Agenda Hari Ini di Planner", "Added to Today's Agenda in Planner"),
                        ActionLabel = L.T("Tambah", "Add"),
                        Execute = () =>
                        {
                            _cfg.Todos.Insert(0, new TodoItem { Text = cleanTodo, Done = false, DateKey = DateTime.Today.ToString("yyyy-MM-dd"), DueTime = dueTime });
                            ConfigManager.Save(_cfg);
                            _onApplySettings();
                            if (_onToast != null) _onToast(dueTime != null ? (L.T("⏰ Pengingat ", "⏰ Reminder ") + dueTime + ": " + cleanTodo) : (L.T("✓ Tugas ditambahkan: ", "✓ Task added: ") + cleanTodo));
                        }
                    });
                }
            }

            if (_onOpenFileShelf != null && (lower.Contains("shelf") || lower.Contains("rak file") || lower.Contains("transit")))
            {
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE8F1",
                    Title = L.T("Buka File Shelf (Rak Transit Drag-and-Drop)", "Open File Shelf (Drag-and-Drop Tray)"),
                    Subtitle = L.T("Simpan sementara & seret file lintas folder/aplikasi", "Hold & drag files across folders and apps"),
                    ActionLabel = L.T("Buka", "Open"),
                    Execute = _onOpenFileShelf
                });
            }

            // Clipboard / Timer quick actions
            if (_onOpenClipboard != null && (lower.Contains("clip") || lower.Contains("copy") || lower.Contains("riwayat")))
            {
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uF0E3",
                    Title = L.T("Buka Riwayat Clipboard (10 Terakhir)", "Open Clipboard History (Last 10)"),
                    Subtitle = L.T("Salin ulang teks yang baru saja di-copy", "Re-copy recently copied text"),
                    ActionLabel = L.T("Buka", "Open"),
                    Execute = _onOpenClipboard
                });
            }
            if (_onOpenTimer != null && (lower.Contains("timer") || lower.Contains("pomo") || lower.Contains("stopwatch") || lower.Contains("fokus") || lower.Contains("focus")))
            {
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE916",
                    Title = L.T("Buka Pomodoro & Stopwatch", "Open Pomodoro & Stopwatch"),
                    Subtitle = L.T("Timer fokus 15m / 25m / 45m & Stopwatch", "15m / 25m / 45m focus timer & stopwatch"),
                    ActionLabel = L.T("Buka", "Open"),
                    Execute = _onOpenTimer
                });
            }

            if (lower.Contains("monitor") || lower.Contains("layar") || lower.Contains("multi"))
            {
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE7F4",
                    Title = L.T("Bar Multi-Monitor: Semua Layar", "Multi-Monitor Bar: All Displays"),
                    Subtitle = L.T("Tampilkan Floating Taskbar di setiap monitor yang terhubung", "Show Floating Taskbar on every connected display"),
                    ActionLabel = L.T("Terapkan", "Apply"),
                    Execute = () =>
                    {
                        _cfg.BarMonitorMode = "All";
                        ConfigManager.Save(_cfg);
                        _onApplySettings();
                        if (_onToast != null) _onToast(L.T("🖥 Taskbar aktif di Semua Monitor", "🖥 Taskbar enabled on All Displays"));
                    }
                });
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE7F4",
                    Title = L.T("Bar Multi-Monitor: Ikuti Kursor", "Multi-Monitor Bar: Follow Cursor"),
                    Subtitle = L.T("Floating Taskbar otomatis berpindah ke monitor aktif kursor", "Floating Taskbar automatically moves to the active display"),
                    ActionLabel = L.T("Terapkan", "Apply"),
                    Execute = () =>
                    {
                        _cfg.BarMonitorMode = "FollowCursor";
                        ConfigManager.Save(_cfg);
                        _onApplySettings();
                        if (_onToast != null) _onToast(L.T("🖱 Taskbar mengikuti monitor kursor", "🖱 Taskbar follows cursor display"));
                    }
                });
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE7F4",
                    Title = L.T("Bar Multi-Monitor: Monitor Utama Saja", "Multi-Monitor Bar: Primary Only"),
                    Subtitle = L.T("Tampilkan Floating Taskbar hanya di layar utama", "Show Floating Taskbar on the primary display only"),
                    ActionLabel = L.T("Terapkan", "Apply"),
                    Execute = () =>
                    {
                        _cfg.BarMonitorMode = "Primary";
                        ConfigManager.Save(_cfg);
                        _onApplySettings();
                        if (_onToast != null) _onToast(L.T("🖥 Taskbar hanya di Monitor Utama", "🖥 Taskbar on Primary Display only"));
                    }
                });
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE8A7",
                    Title = _cfg.PerMonitorWindowFilter ? L.T("Matikan Filter Jendela per Monitor", "Disable Per-Monitor Window Filter") : L.T("Aktifkan Filter Jendela per Monitor", "Enable Per-Monitor Window Filter"),
                    Subtitle = L.T("Setiap monitor hanya menampilkan aplikasi yang terbuka di layar tersebut", "Each display only shows apps open on that monitor"),
                    ActionLabel = "Toggle",
                    Execute = () =>
                    {
                        _cfg.PerMonitorWindowFilter = !_cfg.PerMonitorWindowFilter;
                        ConfigManager.Save(_cfg);
                        _onApplySettings();
                        if (_onToast != null) _onToast(_cfg.PerMonitorWindowFilter ? L.T("✓ Filter Jendela per Monitor Aktif", "✓ Per-Monitor Window Filter Enabled") : L.T("✓ Semua jendela tampil di setiap bar", "✓ All windows shown on every bar"));
                    }
                });
            }

            if (lower.Contains("hemat") || lower.Contains("gaming") || lower.Contains("kerja") || lower.Contains("otomat") || lower.Contains("battery") || lower.Contains("work"))
            {
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uEBA7",
                    Title = (_cfg.AutoBatterySaver ? L.T("Matikan", "Disable") : L.T("Aktifkan", "Enable")) + L.T(" Mode Hemat Baterai Otomatis", " Auto Battery Saver"),
                    Subtitle = L.Format("Otomatis hemat GPU & redupkan layar saat baterai ≤ {0}%", "Automatically save GPU & dim display when battery ≤ {0}%", _cfg.BatterySaverThreshold),
                    ActionLabel = "Toggle",
                    Execute = () =>
                    {
                        _cfg.AutoBatterySaver = !_cfg.AutoBatterySaver;
                        ConfigManager.Save(_cfg);
                        _onApplySettings();
                        if (_onToast != null) _onToast(_cfg.AutoBatterySaver ? L.T("🔋 Hemat Baterai Otomatis Aktif", "🔋 Auto Battery Saver Enabled") : L.T("Hemat Baterai Otomatis Dimatikan", "Auto Battery Saver Disabled"));
                    }
                });
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE7FC",
                    Title = (_cfg.AutoGamingMode ? L.T("Matikan", "Disable") : L.T("Aktifkan", "Enable")) + L.T(" Mode Gaming Otomatis", " Auto Gaming Mode"),
                    Subtitle = L.T("Sembunyikan notifikasi & jeda tugas latar saat game fullscreen", "Silence notifications & pause background work during fullscreen games"),
                    ActionLabel = "Toggle",
                    Execute = () =>
                    {
                        _cfg.AutoGamingMode = !_cfg.AutoGamingMode;
                        ConfigManager.Save(_cfg);
                        _onApplySettings();
                        if (_onToast != null) _onToast(_cfg.AutoGamingMode ? L.T("🎮 Mode Gaming Otomatis Aktif", "🎮 Auto Gaming Mode Enabled") : L.T("Mode Gaming Otomatis Dimatikan", "Auto Gaming Mode Disabled"));
                    }
                });
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE823",
                    Title = (_cfg.WorkScheduleEnabled ? L.T("Matikan", "Disable") : L.T("Aktifkan", "Enable")) + L.T(" Jadwal Kerja Otomatis", " Auto Work Schedule"),
                    Subtitle = L.Format("Buka Planner otomatis Senin–Jumat ({0:00}:00–{1:00}:00)", "Auto-open Planner Mon–Fri ({0:00}:00–{1:00}:00)", _cfg.WorkStartHour, _cfg.WorkEndHour),
                    ActionLabel = "Toggle",
                    Execute = () =>
                    {
                        _cfg.WorkScheduleEnabled = !_cfg.WorkScheduleEnabled;
                        ConfigManager.Save(_cfg);
                        _onApplySettings();
                        if (_onToast != null) _onToast(_cfg.WorkScheduleEnabled ? L.T("💼 Jadwal Kerja Otomatis Aktif", "💼 Auto Work Schedule Enabled") : L.T("Jadwal Kerja Dimatikan", "Auto Work Schedule Disabled"));
                    }
                });
            }

            if (lower.Contains("widget") || lower.Contains("desktop"))
            {
                bool nextState = !lower.Contains("sembunyi") && !lower.Contains("hide") && !lower.Contains("mati")
                    ? (lower.Contains("tampil") || lower.Contains("show") || lower.Contains("nyala") ? true : !_cfg.ShowDesktopWidget)
                    : false;
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE7F4",
                    Title = nextState ? L.T("Tampilkan Widget Desktop", "Show Desktop Widget") : L.T("Sembunyikan Widget Desktop", "Hide Desktop Widget"),
                    Subtitle = L.T("Kartu Jam Besar, Cuaca & Agenda di Desktop", "Clock, Weather & Planner HUD on Desktop"),
                    ActionLabel = nextState ? L.T("Tampilkan", "Show") : L.T("Sembunyikan", "Hide"),
                    Execute = () =>
                    {
                        _cfg.ShowDesktopWidget = nextState;
                        ConfigManager.Save(_cfg);
                        _onApplySettings();
                        if (_onToast != null) _onToast(nextState ? L.T("✓ Widget Desktop Aktif", "✓ Desktop Widget Enabled") : L.T("✓ Widget Desktop Disembunyikan", "✓ Desktop Widget Hidden"));
                    }
                });
            }

            // Quick System Power / Hardware Actions ("mute", "mic", "lock", "sleep", "screenshot", "bluetooth", "wifi", "tray")
            if (lower == "mute" || lower == "unmute" || lower.Contains("bisu"))
            {
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE74F",
                    Title = AudioController.IsMuted() ? L.T("Aktifkan Speaker (Unmute)", "Unmute Speakers") : L.T("Bisukan Speaker (Mute)", "Mute Speakers"),
                    Subtitle = L.T("Perintah Sistem · Audio", "System Command · Audio"),
                    ActionLabel = "Toggle",
                    Execute = () => { AudioController.ToggleMute(); if (_onToast != null) _onToast(AudioController.IsMuted() ? L.T("🔇 Speaker Dibisukan", "🔇 Speakers Muted") : L.T("🔊 Speaker Aktif", "🔊 Speakers Active")); }
                });
            }
            if (lower == "mic" || lower.Contains("mikrofon") || lower.Contains("mute mic"))
            {
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE720",
                    Title = AudioController.IsMicMuted() ? L.T("Aktifkan Mikrofon", "Unmute Microphone") : L.T("Bisukan Mikrofon (Mute Mic)", "Mute Microphone"),
                    Subtitle = L.T("Perintah Sistem · Mikrofon", "System Command · Microphone"),
                    ActionLabel = "Toggle",
                    Execute = () => { AudioController.ToggleMicMute(); if (_onToast != null) _onToast(AudioController.IsMicMuted() ? L.T("🎙 Mikrofon Dibisukan", "🎙 Microphone Muted") : L.T("🎙 Mikrofon Aktif", "🎙 Microphone Active")); }
                });
            }
            if (lower == "lock" || lower == "kunci" || lower.Contains("kunci layar"))
            {
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE72E",
                    Title = L.T("Kunci Layar (Lock PC)", "Lock Screen (Lock PC)"),
                    Subtitle = L.T("Perintah Sistem · Keamanan", "System Command · Security"),
                    ActionLabel = L.T("Kunci", "Lock"),
                    Execute = () => NativeMethods.LockWorkStation()
                });
            }
            if (lower == "sleep" || lower == "tidur")
            {
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE708",
                    Title = L.T("Mode Tidur (Sleep)", "Sleep Mode"),
                    Subtitle = L.T("Perintah Sistem · Daya", "System Command · Power"),
                    ActionLabel = "Sleep",
                    Execute = () => NativeMethods.SleepComputer()
                });
            }
            if (lower == "wifi" || lower == "wi-fi")
            {
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE701",
                    Title = L.T("Pengaturan Wi-Fi", "Wi-Fi Settings"),
                    Subtitle = L.T("Buka pengaturan jaringan Windows", "Open Windows network settings"),
                    ActionLabel = L.T("Buka", "Open"),
                    Execute = () => { try { Process.Start(new ProcessStartInfo("ms-settings:network-wifi") { UseShellExecute = true }); } catch { } }
                });
            }
            if (lower == "bluetooth" || lower == "bt")
            {
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE702",
                    Title = L.T("Pengaturan Bluetooth", "Bluetooth Settings"),
                    Subtitle = L.T("Buka pengaturan Bluetooth & perangkat", "Open Bluetooth & devices settings"),
                    ActionLabel = L.T("Buka", "Open"),
                    Execute = () => { try { Process.Start(new ProcessStartInfo("ms-settings:bluetooth") { UseShellExecute = true }); } catch { } }
                });
            }
            if (_onPeekTray != null && (lower == "tray" || lower.Contains("system tray") || lower.Contains("usb")))
            {
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE70E",
                    Title = L.T("Intip System Tray & Taskbar Bawaan", "Peek System Tray & Native Taskbar"),
                    Subtitle = L.T("Tampilkan ikon tray tersembunyi (USB, VPN, dll.)", "Reveal hidden tray icons (USB, VPN, etc.)"),
                    ActionLabel = L.T("Intip", "Peek"),
                    Execute = _onPeekTray
                });
            }

            // Position top / bottom
            if (lower == "atas" || lower == "top" || lower.Contains("pindah atas"))
            {
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE74A",
                    Title = L.T("Pindahkan Dock ke Atas", "Move Dock to Top"),
                    Subtitle = L.T("Perintah Dock · Top Bar", "Dock Command · Top Bar"),
                    ActionLabel = L.T("Pindah", "Move"),
                    Execute = () =>
                    {
                        _cfg.Position = "Top";
                        ConfigManager.Save(_cfg);
                        _onApplySettings();
                        if (_onToast != null) _onToast(L.T("✓ Posisi Dock: Atas", "✓ Dock Position: Top"));
                    }
                });
            }
            else if (lower == "bawah" || lower == "bottom" || lower.Contains("pindah bawah"))
            {
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE74B",
                    Title = L.T("Pindahkan Dock ke Bawah", "Move Dock to Bottom"),
                    Subtitle = L.T("Perintah Dock · Ganti Taskbar", "Dock Command · Bottom Taskbar"),
                    ActionLabel = L.T("Pindah", "Move"),
                    Execute = () =>
                    {
                        _cfg.Position = "Bottom";
                        _cfg.HideNativeTaskbar = true;
                        ConfigManager.Save(_cfg);
                        _onApplySettings();
                        if (_onToast != null) _onToast(L.T("✓ Posisi Dock: Bawah", "✓ Dock Position: Bottom"));
                    }
                });
            }

            // Live Dynamic Frame commands ("frame", "bingkai", "gold", "ornamental", "cyber hud", "minimal glow")
            if (lower.Contains("frame") || lower.Contains("bingkai") || lower.Contains("ornament") || lower.Contains("gold") || lower.Contains("emas") || lower.Contains("nusantara"))
            {
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE790",
                    Title = L.T("Bingkai Dinamis: Emas Nusantara", "Dynamic Frame: Ornamental Gold"),
                    Subtitle = L.T("Sudut terpancung + permata warna kartu mengikuti perpindahan widget", "Chamfered gold frame + card-colored gems following widget shapes"),
                    ActionLabel = L.T("Terapkan", "Apply"),
                    Execute = () => { _cfg.CardFrameStyle = "OrnamentalGold"; ConfigManager.Save(_cfg); _onApplySettings(); if (_onToast != null) _onToast(L.T("✨ Bingkai: Emas Nusantara", "✨ Frame: Ornamental Gold")); }
                });
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE790",
                    Title = L.T("Bingkai Dinamis: Cyber HUD", "Dynamic Frame: Cyber HUD"),
                    Subtitle = L.T("Sudut braket teknis neon mengikuti bentuk kartu & taskbar", "Sharp tech corner brackets following cards & taskbar"),
                    ActionLabel = L.T("Terapkan", "Apply"),
                    Execute = () => { _cfg.CardFrameStyle = "CyberHud"; ConfigManager.Save(_cfg); _onApplySettings(); if (_onToast != null) _onToast(L.T("⚡ Bingkai: Cyber HUD", "⚡ Frame: Cyber HUD")); }
                });
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE790",
                    Title = L.T("Bingkai Dinamis: Kilau Minimal", "Dynamic Frame: Minimal Glow"),
                    Subtitle = L.T("Garis tipis berkilau halus di tepi kartu & taskbar", "Subtle luminous perimeter line on cards & taskbar"),
                    ActionLabel = L.T("Terapkan", "Apply"),
                    Execute = () => { _cfg.CardFrameStyle = "MinimalGlow"; ConfigManager.Save(_cfg); _onApplySettings(); if (_onToast != null) _onToast(L.T("✓ Bingkai: Kilau Minimal", "✓ Frame: Minimal Glow")); }
                });
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE711",
                    Title = L.T("Matikan Bingkai Dinamis (Polos)", "Disable Dynamic Frame (None)"),
                    Subtitle = L.T("Kembali ke tampilan kaca/kartu polos tanpa ornamen", "Return to clean borderless glass/card look"),
                    ActionLabel = L.T("Matikan", "Off"),
                    Execute = () => { _cfg.CardFrameStyle = "None"; ConfigManager.Save(_cfg); _onApplySettings(); if (_onToast != null) _onToast(L.T("✓ Bingkai Dinamis Dimatikan", "✓ Dynamic Frame Disabled")); }
                });
            }

            // 4 Curated Signature Theme modes
            if (lower.Contains("liquid") || lower.Contains("glass") || lower.Contains("kaca") || lower.Contains("bening"))
            {
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE790",
                    Title = L.T("Tema: Liquid Glass (Adaptif)", "Theme: Liquid Glass (Adaptive)"),
                    Subtitle = L.T("Kaca transparan otomatis menyesuaikan terang/gelap wallpaper", "Translucent glass auto-adapting to light/dark wallpapers"),
                    ActionLabel = L.T("Terapkan", "Apply"),
                    Execute = () => { _cfg.Theme = "LiquidGlass"; _cfg.AutoDayNightTheme = false; ConfigManager.Save(_cfg); _onApplySettings(); }
                });
            }
            if (lower.Contains("obsidian") || lower.Contains("matte") || lower.Contains("oled") || lower.Contains("dark") || lower.Contains("gelap"))
            {
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE708",
                    Title = L.T("Tema: Obsidian Matte (Solid Gelap)", "Theme: Obsidian Matte (Solid Dark)"),
                    Subtitle = L.T("Dasar arang pekat 0% blur GPU — kontras paling tajam", "Deep matte charcoal with 0% GPU blur — razor-sharp contrast"),
                    ActionLabel = L.T("Terapkan", "Apply"),
                    Execute = () => { _cfg.Theme = "ObsidianMatte"; _cfg.AutoDayNightTheme = false; ConfigManager.Save(_cfg); _onApplySettings(); }
                });
            }
            if (lower.Contains("paper") || lower.Contains("light") || lower.Contains("terang"))
            {
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE706",
                    Title = L.T("Tema: Warm Paper (Solid Terang)", "Theme: Warm Paper (Solid Light)"),
                    Subtitle = L.T("Kertas krem hangat editorial 0% blur — nyaman di siang hari", "Warm editorial paper with 0% blur — great for daytime"),
                    ActionLabel = L.T("Terapkan", "Apply"),
                    Execute = () => { _cfg.Theme = "WarmPaper"; _cfg.AutoDayNightTheme = false; ConfigManager.Save(_cfg); _onApplySettings(); }
                });
            }
        }

        private void TryAddMath(string q)
        {
            if (!Regex.IsMatch(q, @"^[\d\.\+\-\*\/\(\)\s]+$")) return;
            if (!Regex.IsMatch(q, @"[\+\-\*\/]")) return;
            try
            {
                var dt = new DataTable();
                object res = dt.Compute(q, "");
                if (res != null)
                {
                    double num = Convert.ToDouble(res);
                    if (double.IsNaN(num) || double.IsInfinity(num)) return;
                    string formatted = (Math.Abs(num % 1) < 0.000001)
                        ? num.ToString("N0", CultureInfo.InvariantCulture)
                        : num.ToString("0.####", CultureInfo.InvariantCulture);

                    _currentItems.Add(new CommandSuggestion
                    {
                        Glyph = "\uE8EF",
                        Title = formatted,
                        Subtitle = L.T("Kalkulator · ", "Calculator · ") + q + " = " + formatted,
                        ActionLabel = L.T("Salin", "Copy"),
                        Execute = () =>
                        {
                            try { Clipboard.SetText(formatted); } catch { }
                            if (_onToast != null) _onToast(L.T("✓ Disalin: ", "✓ Copied: ") + formatted);
                        }
                    });
                }
            }
            catch { }
        }

        private void TryAddConversions(string q)
        {
            // Unit conversions: "30 c to f", "10 km to miles", "5 kg to lb"
            var curM = Regex.Match(q.ToLowerInvariant(), @"^([\d\.]+)\s*([a-z]{1,5})\s*(?:to|ke|in)\s*([a-z]{1,5})$");
            if (curM.Success)
            {
                double amt;
                string from = curM.Groups[2].Value;
                string to = curM.Groups[3].Value;
                if (double.TryParse(curM.Groups[1].Value, NumberStyles.Any, CultureInfo.InvariantCulture, out amt))
                {
                    string unitRes = null;
                    if (from == "c" && to == "f") unitRes = string.Format("{0:0.##} °F", (amt * 9.0 / 5.0) + 32.0);
                    else if (from == "f" && to == "c") unitRes = string.Format("{0:0.##} °C", (amt - 32.0) * 5.0 / 9.0);
                    else if (from == "km" && (to == "mi" || to == "mil" || to == "miles")) unitRes = string.Format("{0:0.##} miles", amt * 0.621371);
                    else if ((from == "mi" || from == "mil" || from == "miles") && to == "km") unitRes = string.Format("{0:0.##} km", amt * 1.60934);
                    else if (from == "kg" && (to == "lb" || to == "lbs")) unitRes = string.Format("{0:0.##} lb", amt * 2.20462);
                    else if ((from == "lb" || from == "lbs") && to == "kg") unitRes = string.Format("{0:0.##} kg", amt * 0.453592);

                    if (unitRes != null)
                    {
                        _currentItems.Add(new CommandSuggestion
                        {
                            Glyph = "\uE8AB",
                            Title = unitRes,
                            Subtitle = L.T("Konversi Satuan · ", "Unit Conversion · ") + q,
                            ActionLabel = L.T("Salin", "Copy"),
                            Execute = () =>
                            {
                                try { Clipboard.SetText(unitRes); } catch { }
                                if (_onToast != null) _onToast(L.T("✓ Disalin: ", "✓ Copied: ") + unitRes);
                            }
                        });
                    }
                }
            }
        }

        private void TryAddWorldTime(string q)
        {
            var tm = Regex.Match(q.ToLowerInvariant(), @"(?:time\s+in|jam\s+di|waktu\s+di)\s+(.+)");
            if (!tm.Success) return;
            string cityQuery = tm.Groups[1].Value.Trim();
            if (cityQuery.Length < 2) return;
            foreach (var kv in CityTimeOffsets)
            {
                if (kv.Key.Contains(cityQuery) || cityQuery.Contains(kv.Key))
                {
                    DateTime utc = DateTime.UtcNow;
                    DateTime cityTime = utc.AddHours(kv.Value.Item2);
                    double diff = kv.Value.Item2 - TimeZoneInfo.Local.GetUtcOffset(DateTime.Now).TotalHours;
                    string diffStr = diff == 0 ? L.T("Sama dengan lokal", "Same as local") : ((diff > 0 ? "+" : "") + diff + L.T(" jam dari lokal", "h from local"));
                    string timeStr = cityTime.ToString("HH:mm");

                    _currentItems.Add(new CommandSuggestion
                    {
                        Glyph = "\uE823",
                        Title = timeStr + " — " + kv.Value.Item1,
                        Subtitle = cityTime.ToString("dddd, dd MMM yyyy", L.Culture) + " · " + diffStr,
                        ActionLabel = L.T("Salin", "Copy"),
                        Execute = () =>
                        {
                            try { Clipboard.SetText(timeStr + " (" + kv.Value.Item1 + ")"); } catch { }
                            if (_onToast != null) _onToast(L.T("✓ Disalin: ", "✓ Copied: ") + timeStr);
                        }
                    });
                    break;
                }
            }
        }

        private void TryAddAppMatches(string q)
        {
            string lower = q.ToLowerInvariant();
            var builtIns = new List<Tuple<string, string, string>>
            {
                Tuple.Create("Notepad", "notepad.exe", ""),
                Tuple.Create("Calculator / Kalkulator", "calc.exe", ""),
                Tuple.Create("Task Manager", "taskmgr.exe", ""),
                Tuple.Create("Windows Settings", "ms-settings:", ""),
                Tuple.Create("Snipping Tool / Screenshot", "ms-screenclip:", ""),
                Tuple.Create("Paint", "mspaint.exe", ""),
                Tuple.Create("Command Prompt (CMD)", "cmd.exe", "")
            };

            foreach (var app in (_cfg.PinnedApps ?? new List<PinnedAppItem>()))
            {
                if (app == null || string.IsNullOrWhiteSpace(app.Path)) continue;
                string appName = app.Name ?? Path.GetFileNameWithoutExtension(app.Path);
                if (appName.ToLowerInvariant().Contains(lower) ||
                    Path.GetFileNameWithoutExtension(app.Path).ToLowerInvariant().Contains(lower))
                {
                    var appCopy = app;
                    _currentItems.Add(new CommandSuggestion
                    {
                        Glyph = "\uE737",
                        Title = appName,
                        Subtitle = L.T("Aplikasi Pinned · ", "Pinned App · ") + app.Path,
                        ActionLabel = L.T("Buka", "Open"),
                        Execute = () =>
                        {
                            try { Process.Start(new ProcessStartInfo(appCopy.Path, appCopy.Args ?? "") { UseShellExecute = true }); } catch { }
                        }
                    });
                }
            }

            foreach (var b in builtIns)
            {
                if (b.Item1.ToLowerInvariant().Contains(lower) || b.Item2.ToLowerInvariant().Contains(lower))
                {
                    var bCopy = b;
                    _currentItems.Add(new CommandSuggestion
                    {
                        Glyph = "\uE737",
                        Title = b.Item1,
                        Subtitle = L.T("Aplikasi Windows", "Windows App"),
                        ActionLabel = L.T("Buka", "Open"),
                        Execute = () =>
                        {
                            try { Process.Start(new ProcessStartInfo(bCopy.Item2, bCopy.Item3) { UseShellExecute = true }); } catch { }
                        }
                    });
                }
            }
        }

        private static ImageSource TryLoadImageThumb(string path)
        {
            try
            {
                string ext = Path.GetExtension(path).ToLowerInvariant();
                if (ext != ".jpg" && ext != ".jpeg" && ext != ".png" && ext != ".bmp") return null;
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.DecodePixelWidth = 84;
                bmp.UriSource = new Uri(path, UriKind.Absolute);
                bmp.EndInit();
                bmp.Freeze();
                return bmp;
            }
            catch { return null; }
        }

        private static readonly HashSet<string> RiskyScriptExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".bat", ".cmd", ".ps1", ".vbs", ".vbe", ".js", ".jse", ".wsf", ".wsh", ".hta", ".scr", ".pif", ".reg", ".msi"
        };

        private void TryAddFileMatches(string q)
        {
            string lower = q.ToLowerInvariant();
            string[] dirs = {
                Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"),
                Environment.GetFolderPath(Environment.SpecialFolder.MyPictures)
            };

            int found = 0;
            foreach (var dir in dirs)
            {
                if (!Directory.Exists(dir) || found >= 4) continue;
                try
                {
                    foreach (var file in Directory.EnumerateFileSystemEntries(dir))
                    {
                        string name = Path.GetFileName(file);
                        if (name.ToLowerInvariant().Contains(lower))
                        {
                            string fileCopy = file;
                            bool isDir = Directory.Exists(file);
                            bool riskyScript = !isDir && RiskyScriptExts.Contains(Path.GetExtension(file));
                            _currentItems.Add(new CommandSuggestion
                            {
                                Glyph = isDir ? "\uE8B7" : (riskyScript ? "\uE7BA" : "\uE8A5"),
                                Title = name,
                                Subtitle = riskyScript ? (L.T("File skrip/installer (buka lokasi aman) · ", "Script/installer file (open folder safely) · ") + dir) : dir,
                                ActionLabel = riskyScript ? "Folder" : L.T("Buka", "Open"),
                                PreviewImage = isDir ? null : TryLoadImageThumb(file),
                                Execute = () =>
                                {
                                    try
                                    {
                                        if (riskyScript)
                                            Process.Start("explorer.exe", "/select,\"" + fileCopy + "\"");
                                        else
                                            Process.Start(new ProcessStartInfo(fileCopy) { UseShellExecute = true });
                                    }
                                    catch { }
                                }
                            });
                            found++;
                            if (found >= 4) break;
                        }
                    }
                }
                catch { }
            }
        }

        private Border RenderSuggestionCard(CommandSuggestion item, bool isPrimary)
        {
            var dock = new DockPanel();

            UIElement leftVisual;
            if (item.PreviewImage != null)
            {
                var img = new Image { Source = item.PreviewImage, Width = 40, Height = 30, Stretch = Stretch.UniformToFill };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                leftVisual = new Border
                {
                    Width = 40,
                    Height = 30,
                    CornerRadius = new CornerRadius(7),
                    Clip = new RectangleGeometry(new Rect(0, 0, 40, 30), 7, 7),
                    Margin = new Thickness(0, 0, 10, 0),
                    Child = img
                };
            }
            else
            {
                leftVisual = new Border
                {
                    Width = 30,
                    Height = 30,
                    CornerRadius = new CornerRadius(9),
                    Background = isPrimary ? Theme.AccentSoft : Theme.PillBg,
                    Margin = new Thickness(0, 0, 10, 0),
                    Child = new Grid
                    {
                        Children = {
                            new TextBlock {
                                Text = item.Glyph,
                                FontFamily = UiHelpers.IconFont,
                                FontSize = 13.5,
                                Foreground = isPrimary ? Theme.Accent : Theme.TextPrimary,
                                HorizontalAlignment = HorizontalAlignment.Center,
                                VerticalAlignment = VerticalAlignment.Center
                            }
                        }
                    }
                };
            }
            DockPanel.SetDock(leftVisual, Dock.Left);
            dock.Children.Add(leftVisual);

            var badge = new Border
            {
                Background = isPrimary ? Theme.Accent : Theme.PillBg,
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(8, 3, 8, 3),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 0, 0),
                Child = UiHelpers.CreateText(item.ActionLabel ?? L.T("Buka", "Open"), 11, isPrimary ? Brushes.White : Theme.TextSecondary, FontWeights.SemiBold)
            };
            DockPanel.SetDock(badge, Dock.Right);
            dock.Children.Add(badge);

            var textStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var t1 = UiHelpers.CreateText(item.Title, 12.5, Theme.TextPrimary, FontWeights.SemiBold);
            t1.TextTrimming = TextTrimming.CharacterEllipsis;
            var t2 = UiHelpers.CreateText(item.Subtitle, 11, Theme.TextSecondary);
            t2.TextTrimming = TextTrimming.CharacterEllipsis;
            textStack.Children.Add(t1);
            textStack.Children.Add(t2);
            dock.Children.Add(textStack);

            var card = new Border
            {
                Background = isPrimary ? Theme.PillHoverBg : Theme.PillBg,
                BorderBrush = isPrimary ? Theme.Accent : Brushes.Transparent,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(9, 7, 9, 7),
                Margin = new Thickness(0, 0, 0, 6),
                Cursor = Cursors.Hand,
                Child = dock
            };
            card.MouseEnter += (s, e) => card.Background = Theme.PillHoverBg;
            card.MouseLeave += (s, e) => card.Background = isPrimary ? Theme.PillHoverBg : Theme.PillBg;
            card.MouseLeftButtonUp += (s, e) =>
            {
                var act = item.Execute;
                RecordRecentCommand(_inputBox.Text);
                Close();
                if (act != null) act();
            };
            return card;
        }
    }
}
