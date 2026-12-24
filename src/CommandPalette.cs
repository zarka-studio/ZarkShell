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

        // Static approximate rates (IDR base) for instant offline conversion
        private static readonly Dictionary<string, double> CurrencyToUsd = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase)
        {
            { "usd", 1.0 },
            { "idr", 1.0 / 16200.0 },
            { "rp", 1.0 / 16200.0 },
            { "eur", 1.08 },
            { "gbp", 1.27 },
            { "jpy", 1.0 / 152.0 },
            { "sgd", 0.74 },
            { "myr", 0.225 },
            { "aud", 0.65 },
            { "krw", 1.0 / 1380.0 }
        };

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

            // 1. Smart Dock Natural Commands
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
                Title = "Cari di Google: \"" + q + "\"",
                Subtitle = "Buka pencarian web di browser",
                ActionLabel = "Cari",
                Execute = () =>
                {
                    try { Process.Start(new ProcessStartInfo("https://www.google.com/search?q=" + Uri.EscapeDataString(q)) { UseShellExecute = true }); } catch { }
                }
            });

            RedrawSuggestionList();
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
                    Title = "Atur Lokasi Cuaca: " + cCopy,
                    Subtitle = "Perbarui kartu cuaca di dock ke kota " + cCopy,
                    ActionLabel = "Atur",
                    Execute = () =>
                    {
                        _cfg.WeatherCity = cCopy;
                        ConfigManager.Save(_cfg);
                        _monitor.RefreshWeatherIfNeeded(cCopy, true);
                        if (_onToast != null) _onToast("☁ Lokasi cuaca: " + cCopy);
                    }
                });
            }
            else if (_monitor.Weather != null)
            {
                var w = _monitor.Weather;
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE753",
                    Title = w.TempC + " · " + w.Condition + " (" + w.City + ")",
                    Subtitle = (string.IsNullOrEmpty(w.HighLow) ? "Cuaca saat ini" : w.HighLow) + " · Ketik 'cuaca <kota>' untuk ganti kota",
                    ActionLabel = "Refresh",
                    Execute = () =>
                    {
                        _monitor.RefreshWeatherIfNeeded(_cfg.WeatherCity, true);
                        if (_onToast != null) _onToast("↻ Memperbarui cuaca...");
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
                        Subtitle = "Sedang Berjalan (" + wProc + ") · Pindah ke jendela",
                        ActionLabel = "Switch to",
                        Execute = () => NativeMethods.ToggleWindowFocus(wCopy.Handle)
                    });
                }
            }
        }

        private void RenderEmptyHints()
        {
            // Recently used ("Terakhir Digunakan" — like LumaBar "Asked lately"!)
            if (_cfg.RecentCommands != null && _cfg.RecentCommands.Count > 0)
            {
                var recTitle = UiHelpers.CreateText("Terakhir digunakan:", 11.5, Theme.Accent, FontWeights.SemiBold);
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

            var hintTitle = UiHelpers.CreateText("Coba ketik perintah atau cari cepat:", 11.5, Theme.TextSecondary, FontWeights.SemiBold);
            hintTitle.Margin = new Thickness(2, 0, 0, 8);
            _resultsPanel.Children.Add(hintTitle);

            var chipsWrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
            string[] samples = {
                "sampah", "catppuccin", "warm paper", "nord",
                "ram", "sholat", "mixer", "dodge",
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

            var tip = UiHelpers.CreateText("Tips: Ketik nama aplikasi (vsc, chrome), file di Downloads/Documents, matematika, mata uang, zona waktu, atau perintah gaya dock.", 11, Theme.TextSecondary);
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
                        Title = "Ubah Warna Aksen: " + colorName,
                        Subtitle = "Perintah Dock · Langsung ganti tema warna",
                        ActionLabel = "Terapkan",
                        Execute = () =>
                        {
                            _cfg.AccentName = colorName;
                            _cfg.AccentHex = hex;
                            ConfigManager.Save(_cfg);
                            _onApplySettings();
                            if (_onToast != null) _onToast("✓ Warna Aksen: " + colorName);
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
                    Title = "Atur Corner Radius ke " + val + "%",
                    Subtitle = "Perintah Dock · Kelengkungan kapsul bar",
                    ActionLabel = "Terapkan",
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
                    Title = "Atur Opasitas Kaca ke " + val + "%",
                    Subtitle = "Perintah Dock · Makin kecil makin transparan/bening",
                    ActionLabel = "Terapkan",
                    Execute = () =>
                    {
                        _cfg.OpacityPercent = val;
                        ConfigManager.Save(_cfg);
                        _onApplySettings();
                        if (_onToast != null) _onToast("✓ Opasitas Kaca: " + val + "%");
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
                    Title = "Atur Ukuran Dock ke " + val + "%",
                    Subtitle = "Perintah Dock · Skala tinggi bar",
                    ActionLabel = "Terapkan",
                    Execute = () =>
                    {
                        _cfg.DockSizePercent = val;
                        ConfigManager.Save(_cfg);
                        _onApplySettings();
                        if (_onToast != null) _onToast("✓ Ukuran Dock " + val + "%");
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
                    Title = "Atur Volume ke " + val + "%",
                    Subtitle = "Kontrol Sistem · Master Speakers",
                    ActionLabel = "Atur",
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
                    Title = "Atur Kecerahan Layar ke " + val + "%",
                    Subtitle = "Kontrol Sistem · Display",
                    ActionLabel = "Atur",
                    Execute = () =>
                    {
                        _monitor.SetBrightness(val);
                        if (_onToast != null) _onToast("✓ Kecerahan " + val + "%");
                    }
                });
            }

            // Clipboard / Timer / Mixer / Prayer / Studio Theme / Dodge / Quick Note / Quick Todo
            if (_onCheckUpdates != null && (lower.Contains("update") || lower.Contains("perbarui") || lower.Contains("versi")))
            {
                var cached = AppUpdater.LatestResult;
                bool hasUpd = cached != null && cached.HasUpdate;
                string sub = hasUpd
                    ? ("Versi baru v" + cached.LatestVersion + " tersedia — klik untuk lihat catatan rilis & pasang 1-klik")
                    : ("Cek rilis terbaru di GitHub (saat ini v" + AppUpdater.GetCurrentVersionString() + ")");
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = hasUpd ? "\uE896" : "\uE895",
                    Title = hasUpd ? ("Update ZarkaShell ke v" + cached.LatestVersion) : "Cek Pembaruan ZarkaShell (GitHub Releases)",
                    Subtitle = sub,
                    ActionLabel = hasUpd ? "Update" : "Cek",
                    Execute = _onCheckUpdates
                });
            }
            if (_onOpenMixer != null && (lower.Contains("mixer") || lower.Contains("audio") || lower == "vol" || lower == "volume"))
            {
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE767",
                    Title = "Buka Volume Mixer Per-Aplikasi",
                    Subtitle = "Atur volume Chrome, Game, Media Player secara terpisah",
                    ActionLabel = "Buka",
                    Execute = _onOpenMixer
                });
            }
            if (lower.Contains("sholat") || lower.Contains("shalat") || lower.Contains("adzan") || lower.Contains("jadwal"))
            {
                string nextSum = (_monitor.PrayerTimes != null && _monitor.PrayerTimes.Loaded)
                    ? _monitor.PrayerTimes.GetNextPrayerSummary()
                    : "Kemenag RI (Memuat...)";
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE708",
                    Title = "Jadwal Sholat Hari Ini · " + nextSum,
                    Subtitle = "Lihat 5 waktu lengkap (Subuh, Dzuhur, Ashar, Maghrib, Isya)",
                    ActionLabel = "Lihat",
                    Execute = () => { if (_onOpenPrayer != null) _onOpenPrayer(); }
                });
            }
            if (lower.Contains("sampah") || lower.Contains("junk") || lower.Contains("temp") || lower.Contains("prefetch") || lower.Contains("bersih") || lower.Contains("clean"))
            {
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE74D",
                    Title = "Hapus Sampah Permanen Sekarang (1-Klik)",
                    Subtitle = "Hapus %TEMP%, temp, prefetch, crash & cache langsung tanpa Recycle Bin",
                    ActionLabel = "Hapus",
                    Execute = () =>
                    {
                        if (_onToast != null) _onToast("🗑 Menghapus sampah (%TEMP%, temp, prefetch)...");
                        var defaultIds = JunkCleaner.GetCategories().Where(c => c.DefaultEnabled).Select(c => c.Id).ToList();
                        JunkCleaner.CleanCategoriesAsync(defaultIds, true).ContinueWith(t =>
                        {
                            Application.Current.Dispatcher.BeginInvoke(new Action(() =>
                            {
                                if (t.IsFaulted || t.Result == null)
                                {
                                    if (_onToast != null) _onToast("⚠ Gagal membersihkan sebagian folder sampah");
                                    return;
                                }
                                var r = t.Result;
                                _monitor.UpdateMetrics();
                                string msg = "✓ " + JunkCleaner.FormatSize(r.DeletedBytes) + " sampah dihapus permanen (" + r.DeletedFiles + " file)";
                                if (r.ElevationCancelled) msg += " · Prefetch perlu Admin";
                                if (_onToast != null) _onToast(msg);
                            }));
                        });
                    }
                });
                if (_onOpenJunkCleaner != null)
                {
                    _currentItems.Add(new CommandSuggestion
                    {
                        Glyph = "\uE74D",
                        Title = "Buka Pembersih Sampah (Pilih Folder & Pindai)",
                        Subtitle = "Lihat ukuran %TEMP%, temp, prefetch, recent & Recycle Bin sebelum hapus",
                        ActionLabel = "Buka",
                        Execute = _onOpenJunkCleaner
                    });
                }
            }
            if (lower == "ram" || lower.Contains("bersihkan ram") || lower.Contains("optimalkan") || lower.Contains("trim ram"))
            {
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE9D9",
                    Title = "Optimalkan RAM Sistem Sekarang",
                    Subtitle = "Pangkas cache RAM tak terpakai secara aman tanpa menutup aplikasi",
                    ActionLabel = "Optimalkan",
                    Execute = () =>
                    {
                        System.Threading.Tasks.Task.Run(() =>
                        {
                            int freed = NativeMethods.OptimizeSystemRamMB();
                            Application.Current.Dispatcher.BeginInvoke(new Action(() =>
                            {
                                _monitor.UpdateMetrics();
                                if (_onToast != null) _onToast(freed > 0 ? ("✓ RAM dioptimalkan: -" + freed + " MB dibebaskan") : "✓ RAM sudah optimal");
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
                    Title = nextDodge ? "Aktifkan Smart Dodge Bar" : "Matikan Smart Dodge Bar",
                    Subtitle = nextDodge ? "Bar otomatis mundur saat tertutup jendela maksimal" : "Bar selalu terlihat di layar",
                    ActionLabel = nextDodge ? "Aktifkan" : "Matikan",
                    Execute = () =>
                    {
                        _cfg.SmartDodgeBar = nextDodge;
                        ConfigManager.Save(_cfg);
                        _onApplySettings();
                        if (_onToast != null) _onToast(nextDodge ? "✓ Smart Dodge Aktif" : "✓ Smart Dodge Dimatikan");
                    }
                });
            }
            if (lower.Contains("cyber") || lower.Contains("neon"))
            {
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE790",
                    Title = "Gaya Tema: Cyber Neon (Non-Kaca)",
                    Subtitle = "Dasar arang solid + garis tepi neon tajam",
                    ActionLabel = "Terapkan",
                    Execute = () =>
                    {
                        _cfg.Theme = "CyberNeon";
                        _cfg.AutoDayNightTheme = false;
                        ConfigManager.Save(_cfg);
                        _onApplySettings();
                        if (_onToast != null) _onToast("⚡ Tema: Cyber Neon");
                    }
                });
            }
            if (lower.Contains("wallpaper") || lower.Contains("fit") || lower.Contains("stretch") || lower.Contains("center"))
            {
                string[,] fits = { { "Fill", "Penuh (Fill)" }, { "Fit", "Pas Utuh (Fit)" }, { "Stretch", "Rentang (Stretch)" }, { "Center", "Tengah (Center)" } };
                for (int fi = 0; fi < fits.GetLength(0); fi++)
                {
                    string fMode = fits[fi, 0];
                    string fLabel = fits[fi, 1];
                    if (lower.Contains(fMode.ToLowerInvariant()) || (lower.Contains("wallpaper") && fi == 0))
                    {
                        _currentItems.Add(new CommandSuggestion
                        {
                            Glyph = "\uEB9F",
                            Title = "Penyesuaian Wallpaper: " + fLabel,
                            Subtitle = "Atur cara gambar wallpaper menyesuaikan resolusi layar",
                            ActionLabel = "Terapkan",
                            Execute = () =>
                            {
                                _cfg.WallpaperFitMode = fMode;
                                ConfigManager.Save(_cfg);
                                string curWp = NativeMethods.GetWallpaperPath();
                                if (!string.IsNullOrEmpty(curWp)) WallpaperStudio.ApplyWallpaperEverywhere(curWp, fMode);
                                LiquidGlassRenderer.ReleaseWallpaperCache();
                                _onApplySettings();
                                if (_onToast != null) _onToast("🖼 Mode Wallpaper: " + fLabel);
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
                        Title = (pCopy.IsArtwork ? "Wallpaper Pemandangan: " : "Terapkan Studio Preset: ") + pCopy.Name,
                        Subtitle = pCopy.IsArtwork
                            ? ("Ilustrasi HD + HUD Bening (" + pCopy.HudOpacityPercent + "%) + Sinkron Lock Screen")
                            : "Ganti wallpaper semua Virtual Desktop + Lock Screen + Tema Bar",
                        ActionLabel = "Terapkan",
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
                            if (_onToast != null) _onToast("🎨 Wallpaper & Tema: " + pCopy.Name);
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
                    Title = "Atur Transparansi Kartu HUD ke " + val + "%",
                    Subtitle = "Makin kecil, gambar wallpaper di belakang makin jelas",
                    ActionLabel = "Terapkan",
                    Execute = () =>
                    {
                        _cfg.HudOpacityPercent = val;
                        ConfigManager.Save(_cfg);
                        _onApplySettings();
                        if (_onToast != null) _onToast("✓ Transparansi HUD: " + val + "%");
                    }
                });
            }
            else if (lower.Contains("pamer gambar") || lower.Contains("hud bening"))
            {
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE7B3",
                    Title = "Mode HUD Bening (22%) — Pamer Gambar Wallpaper",
                    Subtitle = "Membuat kartu dashboard bening agar gambar wallpaper terlihat jelas",
                    ActionLabel = "Terapkan",
                    Execute = () =>
                    {
                        _cfg.HudOpacityPercent = 22;
                        ConfigManager.Save(_cfg);
                        _onApplySettings();
                        if (_onToast != null) _onToast("✨ Mode HUD Bening Aktif (22%)");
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
                        Title = "Tambah ke Catatan Cepat: \"" + noteText + "\"",
                        Subtitle = "Langsung tersimpan di halaman Planner Dashboard",
                        ActionLabel = "Simpan",
                        Execute = () =>
                        {
                            _cfg.Scratchpad = string.IsNullOrWhiteSpace(_cfg.Scratchpad)
                                ? ("• " + noteText)
                                : (_cfg.Scratchpad.TrimEnd() + "\r\n• " + noteText);
                            ConfigManager.Save(_cfg);
                            _onApplySettings();
                            if (_onToast != null) _onToast("✓ Ditambahkan ke Catatan Cepat");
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
                    var tm = Regex.Match(rawTodo, @"(?:\s+(?:jam|pukul)|@)\s*(\d{1,2})[:.](\d{2})\b", RegexOptions.IgnoreCase);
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
                        Title = (dueTime != null ? ("⏰ Pengingat " + dueTime + ": \"") : "Tambah Tugas Hari Ini: \"") + cleanTodo + "\"",
                        Subtitle = dueTime != null ? "Masuk Agenda Hari Ini + notifikasi otomatis pukul " + dueTime : "Masuk ke Agenda Hari Ini di Planner",
                        ActionLabel = "Tambah",
                        Execute = () =>
                        {
                            _cfg.Todos.Insert(0, new TodoItem { Text = cleanTodo, Done = false, DateKey = DateTime.Today.ToString("yyyy-MM-dd"), DueTime = dueTime });
                            ConfigManager.Save(_cfg);
                            _onApplySettings();
                            if (_onToast != null) _onToast(dueTime != null ? ("⏰ Pengingat " + dueTime + ": " + cleanTodo) : ("✓ Tugas ditambahkan: " + cleanTodo));
                        }
                    });
                }
            }

            if (_onOpenFileShelf != null && (lower.Contains("shelf") || lower.Contains("rak file") || lower.Contains("transit")))
            {
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE8F1",
                    Title = "Buka File Shelf (Rak Transit Drag-and-Drop)",
                    Subtitle = "Simpan sementara & seret file lintas folder/aplikasi",
                    ActionLabel = "Buka",
                    Execute = _onOpenFileShelf
                });
            }

            // Clipboard / Timer quick actions
            if (_onOpenClipboard != null && (lower.Contains("clip") || lower.Contains("copy") || lower.Contains("riwayat")))
            {
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uF0E3",
                    Title = "Buka Riwayat Clipboard (10 Terakhir)",
                    Subtitle = "Salin ulang teks yang baru saja di-copy",
                    ActionLabel = "Buka",
                    Execute = _onOpenClipboard
                });
            }
            if (_onOpenTimer != null && (lower.Contains("timer") || lower.Contains("pomo") || lower.Contains("stopwatch") || lower.Contains("fokus")))
            {
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE916",
                    Title = "Buka Pomodoro & Stopwatch",
                    Subtitle = "Timer fokus 15m / 25m / 45m & Stopwatch",
                    ActionLabel = "Buka",
                    Execute = _onOpenTimer
                });
            }

            if (lower.Contains("monitor") || lower.Contains("layar") || lower.Contains("multi"))
            {
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE7F4",
                    Title = "Bar Multi-Monitor: Semua Layar",
                    Subtitle = "Tampilkan Floating Taskbar di setiap monitor yang terhubung",
                    ActionLabel = "Terapkan",
                    Execute = () =>
                    {
                        _cfg.BarMonitorMode = "All";
                        ConfigManager.Save(_cfg);
                        _onApplySettings();
                        if (_onToast != null) _onToast("🖥 Taskbar aktif di Semua Monitor");
                    }
                });
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE7F4",
                    Title = "Bar Multi-Monitor: Ikuti Kursor",
                    Subtitle = "Floating Taskbar otomatis berpindah ke monitor aktif kursor",
                    ActionLabel = "Terapkan",
                    Execute = () =>
                    {
                        _cfg.BarMonitorMode = "FollowCursor";
                        ConfigManager.Save(_cfg);
                        _onApplySettings();
                        if (_onToast != null) _onToast("🖱 Taskbar mengikuti monitor kursor");
                    }
                });
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE7F4",
                    Title = "Bar Multi-Monitor: Monitor Utama Saja",
                    Subtitle = "Tampilkan Floating Taskbar hanya di layar utama",
                    ActionLabel = "Terapkan",
                    Execute = () =>
                    {
                        _cfg.BarMonitorMode = "Primary";
                        ConfigManager.Save(_cfg);
                        _onApplySettings();
                        if (_onToast != null) _onToast("🖥 Taskbar hanya di Monitor Utama");
                    }
                });
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE8A7",
                    Title = _cfg.PerMonitorWindowFilter ? "Matikan Filter Jendela per Monitor" : "Aktifkan Filter Jendela per Monitor",
                    Subtitle = "Setiap monitor hanya menampilkan aplikasi yang terbuka di layar tersebut",
                    ActionLabel = "Toggle",
                    Execute = () =>
                    {
                        _cfg.PerMonitorWindowFilter = !_cfg.PerMonitorWindowFilter;
                        ConfigManager.Save(_cfg);
                        _onApplySettings();
                        if (_onToast != null) _onToast(_cfg.PerMonitorWindowFilter ? "✓ Filter Jendela per Monitor Aktif" : "✓ Semua jendela tampil di setiap bar");
                    }
                });
            }

            if (lower.Contains("hemat") || lower.Contains("gaming") || lower.Contains("kerja") || lower.Contains("otomat"))
            {
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uEBA7",
                    Title = (_cfg.AutoBatterySaver ? "Matikan" : "Aktifkan") + " Mode Hemat Baterai Otomatis",
                    Subtitle = "Otomatis hemat GPU & redupkan layar saat baterai ≤ " + _cfg.BatterySaverThreshold + "%",
                    ActionLabel = "Toggle",
                    Execute = () =>
                    {
                        _cfg.AutoBatterySaver = !_cfg.AutoBatterySaver;
                        ConfigManager.Save(_cfg);
                        _onApplySettings();
                        if (_onToast != null) _onToast(_cfg.AutoBatterySaver ? "🔋 Hemat Baterai Otomatis Aktif" : "Hemat Baterai Otomatis Dimatikan");
                    }
                });
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE7FC",
                    Title = (_cfg.AutoGamingMode ? "Matikan" : "Aktifkan") + " Mode Gaming Otomatis",
                    Subtitle = "Sembunyikan notifikasi & jeda tugas latar saat game fullscreen",
                    ActionLabel = "Toggle",
                    Execute = () =>
                    {
                        _cfg.AutoGamingMode = !_cfg.AutoGamingMode;
                        ConfigManager.Save(_cfg);
                        _onApplySettings();
                        if (_onToast != null) _onToast(_cfg.AutoGamingMode ? "🎮 Mode Gaming Otomatis Aktif" : "Mode Gaming Otomatis Dimatikan");
                    }
                });
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE823",
                    Title = (_cfg.WorkScheduleEnabled ? "Matikan" : "Aktifkan") + " Jadwal Kerja Otomatis",
                    Subtitle = string.Format("Buka Planner otomatis Senin–Jumat ({0:00}:00–{1:00}:00)", _cfg.WorkStartHour, _cfg.WorkEndHour),
                    ActionLabel = "Toggle",
                    Execute = () =>
                    {
                        _cfg.WorkScheduleEnabled = !_cfg.WorkScheduleEnabled;
                        ConfigManager.Save(_cfg);
                        _onApplySettings();
                        if (_onToast != null) _onToast(_cfg.WorkScheduleEnabled ? "💼 Jadwal Kerja Otomatis Aktif" : "Jadwal Kerja Dimatikan");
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
                    Title = nextState ? "Tampilkan Widget Desktop" : "Sembunyikan Widget Desktop",
                    Subtitle = "Kartu Jam Besar, Cuaca & Agenda di Desktop",
                    ActionLabel = nextState ? "Tampilkan" : "Sembunyikan",
                    Execute = () =>
                    {
                        _cfg.ShowDesktopWidget = nextState;
                        ConfigManager.Save(_cfg);
                        _onApplySettings();
                        if (_onToast != null) _onToast(nextState ? "✓ Widget Desktop Aktif" : "✓ Widget Desktop Disembunyikan");
                    }
                });
            }

            // Quick System Power / Hardware Actions ("mute", "mic", "lock", "sleep", "screenshot", "bluetooth", "wifi", "tray")
            if (lower == "mute" || lower == "unmute" || lower.Contains("bisu"))
            {
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE74F",
                    Title = AudioController.IsMuted() ? "Unmute Speakers" : "Mute Speakers",
                    Subtitle = "Perintah Sistem · Audio",
                    ActionLabel = "Toggle",
                    Execute = () => { AudioController.ToggleMute(); if (_onToast != null) _onToast(AudioController.IsMuted() ? "🔇 Speakers Muted" : "🔊 Speakers Aktif"); }
                });
            }
            if (lower == "mic" || lower.Contains("mikrofon") || lower.Contains("mute mic"))
            {
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE720",
                    Title = AudioController.IsMicMuted() ? "Aktifkan Mikrofon" : "Bisukan Mikrofon (Mute Mic)",
                    Subtitle = "Perintah Sistem · Mikrofon",
                    ActionLabel = "Toggle",
                    Execute = () => { AudioController.ToggleMicMute(); if (_onToast != null) _onToast(AudioController.IsMicMuted() ? "🎙 Mikrofon Dibisukan" : "🎙 Mikrofon Aktif"); }
                });
            }
            if (lower == "lock" || lower == "kunci" || lower.Contains("kunci layar"))
            {
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE72E",
                    Title = "Kunci Layar (Lock PC)",
                    Subtitle = "Perintah Sistem · Keamanan",
                    ActionLabel = "Kunci",
                    Execute = () => NativeMethods.LockWorkStation()
                });
            }
            if (lower == "sleep" || lower == "tidur")
            {
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE708",
                    Title = "Mode Tidur (Sleep Laptop)",
                    Subtitle = "Perintah Sistem · Daya",
                    ActionLabel = "Sleep",
                    Execute = () => NativeMethods.SleepComputer()
                });
            }
            if (lower == "wifi" || lower == "wi-fi")
            {
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE701",
                    Title = "Pengaturan Wi-Fi",
                    Subtitle = "Buka pengaturan jaringan Windows",
                    ActionLabel = "Buka",
                    Execute = () => { try { Process.Start(new ProcessStartInfo("ms-settings:network-wifi") { UseShellExecute = true }); } catch { } }
                });
            }
            if (lower == "bluetooth" || lower == "bt")
            {
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE702",
                    Title = "Pengaturan Bluetooth",
                    Subtitle = "Buka pengaturan Bluetooth & perangkat",
                    ActionLabel = "Buka",
                    Execute = () => { try { Process.Start(new ProcessStartInfo("ms-settings:bluetooth") { UseShellExecute = true }); } catch { } }
                });
            }
            if (_onPeekTray != null && (lower == "tray" || lower.Contains("system tray") || lower.Contains("usb")))
            {
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE70E",
                    Title = "Intip System Tray & Taskbar Bawaan",
                    Subtitle = "Tampilkan ikon tray tersembunyi (USB, VPN, dll.)",
                    ActionLabel = "Intip",
                    Execute = _onPeekTray
                });
            }

            // Position top / bottom
            if (lower == "atas" || lower == "top" || lower.Contains("pindah atas"))
            {
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE74A",
                    Title = "Pindahkan Dock ke Atas",
                    Subtitle = "Perintah Dock · Top Bar",
                    ActionLabel = "Pindah",
                    Execute = () =>
                    {
                        _cfg.Position = "Top";
                        ConfigManager.Save(_cfg);
                        _onApplySettings();
                        if (_onToast != null) _onToast("✓ Posisi Dock: Atas");
                    }
                });
            }
            else if (lower == "bawah" || lower == "bottom" || lower.Contains("pindah bawah"))
            {
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE74B",
                    Title = "Pindahkan Dock ke Bawah",
                    Subtitle = "Perintah Dock · Ganti Taskbar",
                    ActionLabel = "Pindah",
                    Execute = () =>
                    {
                        _cfg.Position = "Bottom";
                        _cfg.HideNativeTaskbar = true;
                        ConfigManager.Save(_cfg);
                        _onApplySettings();
                        if (_onToast != null) _onToast("✓ Posisi Dock: Bawah");
                    }
                });
            }

            // Theme modes
            if (lower.Contains("light") || lower.Contains("terang"))
            {
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE706",
                    Title = "Tema Light Glass",
                    Subtitle = "Perintah Dock · Kaca Terang",
                    ActionLabel = "Terapkan",
                    Execute = () => { _cfg.Theme = "LightGlass"; ConfigManager.Save(_cfg); _onApplySettings(); }
                });
            }
            else if (lower.Contains("liquid") || lower.Contains("clear") || lower.Contains("bening"))
            {
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE790",
                    Title = "Tema Liquid Clear",
                    Subtitle = "Perintah Dock · Transparan Bening",
                    ActionLabel = "Terapkan",
                    Execute = () => { _cfg.Theme = "LiquidClear"; ConfigManager.Save(_cfg); _onApplySettings(); }
                });
            }
            else if (lower.Contains("dark") || lower.Contains("gelap"))
            {
                _currentItems.Add(new CommandSuggestion
                {
                    Glyph = "\uE708",
                    Title = "Tema Dark Glass",
                    Subtitle = "Perintah Dock · Kaca Gelap",
                    ActionLabel = "Terapkan",
                    Execute = () => { _cfg.Theme = "DarkGlass"; ConfigManager.Save(_cfg); _onApplySettings(); }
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
                        Subtitle = "Kalkulator · " + q + " = " + formatted,
                        ActionLabel = "Copy",
                        Execute = () =>
                        {
                            try { Clipboard.SetText(formatted); } catch { }
                            if (_onToast != null) _onToast("✓ Disalin: " + formatted);
                        }
                    });
                }
            }
            catch { }
        }

        private void TryAddConversions(string q)
        {
            // Currency: "100 usd to idr" or "50 eur ke rp"
            var curM = Regex.Match(q.ToLowerInvariant(), @"^([\d\.]+)\s*([a-z]{2,3})\s*(?:to|ke|in)\s*([a-z]{2,3})$");
            if (curM.Success)
            {
                double amt;
                string from = curM.Groups[2].Value;
                string to = curM.Groups[3].Value;
                if (double.TryParse(curM.Groups[1].Value, NumberStyles.Any, CultureInfo.InvariantCulture, out amt))
                {
                    if (CurrencyToUsd.ContainsKey(from) && CurrencyToUsd.ContainsKey(to))
                    {
                        double usd = amt * CurrencyToUsd[from];
                        double result = usd / CurrencyToUsd[to];
                        string outStr = (to == "idr" || to == "rp" || to == "jpy" || to == "krw")
                            ? string.Format("{0:N0} {1}", result, to.ToUpperInvariant())
                            : string.Format("{0:N2} {1}", result, to.ToUpperInvariant());

                        _currentItems.Add(new CommandSuggestion
                        {
                            Glyph = "\uE8C7",
                            Title = outStr,
                            Subtitle = string.Format("Kurs estimasi · {0} {1} → {2}", amt, from.ToUpperInvariant(), to.ToUpperInvariant()),
                            ActionLabel = "Copy",
                            Execute = () =>
                            {
                                try { Clipboard.SetText(outStr); } catch { }
                                if (_onToast != null) _onToast("✓ Disalin: " + outStr);
                            }
                        });
                        return;
                    }

                    // Simple temp/length units
                    string unitRes = null;
                    if (from == "c" && to == "f") unitRes = string.Format("{0:0.##} °F", (amt * 9.0 / 5.0) + 32.0);
                    else if (from == "f" && to == "c") unitRes = string.Format("{0:0.##} °C", (amt - 32.0) * 5.0 / 9.0);
                    else if (from == "km" && (to == "mi" || to == "mil")) unitRes = string.Format("{0:0.##} miles", amt * 0.621371);
                    else if ((from == "mi" || from == "mil") && to == "km") unitRes = string.Format("{0:0.##} km", amt * 1.60934);
                    else if (from == "kg" && to == "lb") unitRes = string.Format("{0:0.##} lb", amt * 2.20462);
                    else if (from == "lb" && to == "kg") unitRes = string.Format("{0:0.##} kg", amt * 0.453592);

                    if (unitRes != null)
                    {
                        _currentItems.Add(new CommandSuggestion
                        {
                            Glyph = "\uE8AB",
                            Title = unitRes,
                            Subtitle = "Konversi Satuan · " + q,
                            ActionLabel = "Copy",
                            Execute = () =>
                            {
                                try { Clipboard.SetText(unitRes); } catch { }
                                if (_onToast != null) _onToast("✓ Disalin: " + unitRes);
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
                    string diffStr = diff == 0 ? "Sama dengan lokal" : ((diff > 0 ? "+" : "") + diff + " jam dari lokal");
                    string timeStr = cityTime.ToString("HH:mm");

                    _currentItems.Add(new CommandSuggestion
                    {
                        Glyph = "\uE823",
                        Title = timeStr + " — " + kv.Value.Item1,
                        Subtitle = cityTime.ToString("dddd, dd MMM yyyy") + " · " + diffStr,
                        ActionLabel = "Copy",
                        Execute = () =>
                        {
                            try { Clipboard.SetText(timeStr + " (" + kv.Value.Item1 + ")"); } catch { }
                            if (_onToast != null) _onToast("✓ Disalin: " + timeStr);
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
                        Subtitle = "Aplikasi Pinned · " + app.Path,
                        ActionLabel = "Buka",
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
                        Subtitle = "Aplikasi Windows",
                        ActionLabel = "Buka",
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
                                Subtitle = riskyScript ? ("File skrip/installer (buka lokasi aman) · " + dir) : dir,
                                ActionLabel = riskyScript ? "Folder" : "Buka",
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
                Child = UiHelpers.CreateText(item.ActionLabel ?? "Buka", 11, isPrimary ? Brushes.White : Theme.TextSecondary, FontWeights.SemiBold)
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
