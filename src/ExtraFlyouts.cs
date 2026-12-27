using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;

namespace AuraBar
{
    public class GlassMenuItem
    {
        public string Glyph { get; set; }
        public string Label { get; set; }
        public bool IsDanger { get; set; }
        public Action OnClick { get; set; }
    }

    // 1. Custom Dark-Glass Right-Click Context Menu (replaces legacy white WPF ContextMenu!)
    public class DarkGlassMenuFlyout : GlassFlyoutBase
    {
        public DarkGlassMenuFlyout(AuraTheme theme, string headerTitle, List<GlassMenuItem> items) : base(theme, 224, 430)
        {
            RootBorder.Padding = new Thickness(8);
            var outer = new StackPanel();

            if (!string.IsNullOrEmpty(headerTitle))
            {
                var hdr = UiHelpers.CreateText(headerTitle, 11, theme.TextSecondary, FontWeights.SemiBold);
                hdr.Margin = new Thickness(8, 2, 8, 6);
                hdr.TextTrimming = TextTrimming.CharacterEllipsis;
                outer.Children.Add(hdr);

                outer.Children.Add(new Border
                {
                    Height = 1,
                    Background = theme.Separator,
                    Margin = new Thickness(4, 0, 4, 5)
                });
            }

            var stack = new StackPanel();
            foreach (var item in items)
            {
                var itCopy = item;
                var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                var fg = item.IsDanger ? AuraTheme.BrushFromHex("#FCA5A5") : theme.TextPrimary;
                var ic = UiHelpers.CreateGlyph(item.Glyph ?? "\uE737", 12, item.IsDanger ? fg : theme.Accent);
                ic.Margin = new Thickness(0, 0, 9, 0);
                var lbl = UiHelpers.CreateText(item.Label, 12, fg, FontWeights.Medium);
                row.Children.Add(ic);
                row.Children.Add(lbl);

                var btn = new Border
                {
                    Background = Brushes.Transparent,
                    CornerRadius = new CornerRadius(9),
                    Padding = new Thickness(9, 5.5, 9, 5.5),
                    Margin = new Thickness(0, 1, 0, 1),
                    Cursor = Cursors.Hand,
                    Child = row
                };
                btn.MouseEnter += (s, e) => btn.Background = theme.PillHoverBg;
                btn.MouseLeave += (s, e) => btn.Background = Brushes.Transparent;
                btn.MouseLeftButtonUp += (s, e) =>
                {
                    Close();
                    if (itCopy.OnClick != null) itCopy.OnClick();
                };
                stack.Children.Add(btn);
            }

            if (items != null && items.Count > 10)
            {
                outer.Children.Add(new SmoothScrollViewer
                {
                    MaxHeight = 355,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    Content = stack
                });
            }
            else
            {
                outer.Children.Add(stack);
            }

            RootBorder.Child = outer;
        }
    }

    // 2. Weather 3-Day Forecast & City Switcher Flyout
    public class WeatherForecastFlyout : GlassFlyoutBase
    {
        public WeatherForecastFlyout(AuraTheme theme, AppConfig cfg, SystemMonitor monitor, Action<string> onToast, Action onWeatherChanged)
            : base(theme, 315, 440)
        {
            var stack = new StackPanel();
            var w = monitor.Weather ?? new WeatherInfo { TempC = "--", Condition = L.T("Memuat...", "Loading..."), City = L.T("Lokal", "Local") };

            // Top vibrant sky banner
            var bannerGrad = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
            bannerGrad.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#38BDF8"), 0.0));
            bannerGrad.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#1D4ED8"), 1.0));

            var topDock = new DockPanel();
            var tempBig = UiHelpers.CreateText(w.TempC, 30, Brushes.White, FontWeights.Bold);
            tempBig.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(tempBig, Dock.Right);
            topDock.Children.Add(tempBig);

            var locStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            locStack.Children.Add(UiHelpers.CreateText(w.City, 15, Brushes.White, FontWeights.Bold));
            locStack.Children.Add(UiHelpers.CreateText(w.Condition, 12, AuraTheme.BrushFromHex("#E0F2FE")));
            if (!string.IsNullOrEmpty(w.HighLow))
                locStack.Children.Add(UiHelpers.CreateText(w.HighLow, 10.5, AuraTheme.BrushFromHex("#BAE6FD")));
            topDock.Children.Add(locStack);

            stack.Children.Add(new Border
            {
                Background = bannerGrad,
                CornerRadius = new CornerRadius(13),
                Padding = new Thickness(13, 10, 13, 10),
                Margin = new Thickness(0, 0, 0, 10),
                Child = topDock
            });

            // Quick metrics (Feels Like, Humidity, Wind)
            var statGrid = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            statGrid.ColumnDefinitions.Add(new ColumnDefinition());
            statGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            statGrid.ColumnDefinitions.Add(new ColumnDefinition());
            statGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            statGrid.ColumnDefinitions.Add(new ColumnDefinition());

            var m1 = CreateMiniMetric(L.T("Terasa", "Feels Like"), w.FeelsLikeC ?? w.TempC);
            var m2 = CreateMiniMetric(L.T("Lembap", "Humidity"), w.Humidity ?? "--");
            var m3 = CreateMiniMetric(L.T("Angin", "Wind"), w.WindKmph ?? "--");
            Grid.SetColumn(m1, 0); Grid.SetColumn(m2, 2); Grid.SetColumn(m3, 4);
            statGrid.Children.Add(m1); statGrid.Children.Add(m2); statGrid.Children.Add(m3);
            stack.Children.Add(statGrid);

            // 3-Day Forecast
            var fcTitle = UiHelpers.CreateText(L.T("Prakiraan 3 Hari", "3-Day Forecast"), 11.5, theme.TextSecondary, FontWeights.SemiBold);
            fcTitle.Margin = new Thickness(2, 0, 0, 6);
            stack.Children.Add(fcTitle);

            if (w.ForecastDays != null && w.ForecastDays.Count > 0)
            {
                foreach (var day in w.ForecastDays)
                {
                    var row = new DockPanel();
                    var range = UiHelpers.CreateText(day.MinC + " / " + day.MaxC, 12, theme.TextPrimary, FontWeights.SemiBold);
                    DockPanel.SetDock(range, Dock.Right);
                    row.Children.Add(range);

                    var dayName = UiHelpers.CreateText(day.DayLabel, 12, theme.TextPrimary, FontWeights.Medium);
                    dayName.Width = 76;
                    DockPanel.SetDock(dayName, Dock.Left);
                    row.Children.Add(dayName);

                    var cond = UiHelpers.CreateText(day.Condition, 11, theme.TextSecondary);
                    cond.TextTrimming = TextTrimming.CharacterEllipsis;
                    row.Children.Add(cond);

                    stack.Children.Add(new Border
                    {
                        Background = theme.PillBg,
                        CornerRadius = new CornerRadius(9),
                        Padding = new Thickness(10, 6, 10, 6),
                        Margin = new Thickness(0, 0, 0, 5),
                        Child = row
                    });
                }
            }
            else
            {
                stack.Children.Add(UiHelpers.CreateText(L.T("Prakiraan sedang dimuat...", "Loading forecast..."), 11.5, theme.TextSecondary));
            }

            // Change city input
            var cityGrid = new Grid { Margin = new Thickness(0, 8, 0, 0) };
            cityGrid.ColumnDefinitions.Add(new ColumnDefinition());
            cityGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            cityGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var cityBox = new TextBox
            {
                Text = cfg.WeatherCity ?? "",
                Background = theme.PillBg,
                Foreground = theme.TextPrimary,
                CaretBrush = theme.Accent,
                BorderBrush = theme.BorderStroke,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 5, 8, 5),
                FontSize = 12,
                FontFamily = UiHelpers.UiFont,
                ToolTip = L.T("Ketik nama kota (kosongkan untuk otomatis)", "Type city name (leave blank for auto)")
            };
            Action applyCity = () =>
            {
                cfg.WeatherCity = (cityBox.Text ?? "").Trim();
                ConfigManager.Save(cfg);
                monitor.RefreshWeatherIfNeeded(cfg.WeatherCity, true);
                monitor.RefreshPrayerTimesIfNeeded(cfg.WeatherCity, true);
                if (onToast != null) onToast(L.T("☁ Memperbarui cuaca & jadwal sholat", "☁ Updating weather & prayer times") + (string.IsNullOrEmpty(cfg.WeatherCity) ? L.T(" (Otomatis)", " (Auto)") : ": " + cfg.WeatherCity));
                if (onWeatherChanged != null) onWeatherChanged();
                Close();
            };
            cityBox.KeyDown += (s, e) => { if (e.Key == Key.Enter) applyCity(); };
            var setBtn = CreateActionButton(L.T("Ganti Kota", "Set City"), applyCity, true);

            Grid.SetColumn(cityBox, 0);
            Grid.SetColumn(setBtn, 2);
            cityGrid.Children.Add(cityBox);
            cityGrid.Children.Add(setBtn);
            stack.Children.Add(cityGrid);

            RootBorder.Child = stack;
        }

        private Border CreateMiniMetric(string label, string val)
        {
            var sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            var l = UiHelpers.CreateText(label, 10, Theme.TextSecondary);
            l.HorizontalAlignment = HorizontalAlignment.Center;
            var v = UiHelpers.CreateText(val, 12.5, Theme.TextPrimary, FontWeights.SemiBold);
            v.HorizontalAlignment = HorizontalAlignment.Center;
            sp.Children.Add(l);
            sp.Children.Add(v);
            return new Border
            {
                Background = Theme.PillBg,
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(6, 6, 6, 6),
                Child = sp
            };
        }
    }

    // 3. DPAPI-Encrypted Clipboard History Flyout (Text + Images + Search + Pin)
    public class ClipboardHistoryFlyout : GlassFlyoutBase
    {
        private readonly List<ClipboardEntry> _history;
        private readonly Action<string> _onToast;
        private readonly StackPanel _listPanel;
        private readonly TextBox _searchBox;
        private List<ClipboardEntry> _currentFiltered = new List<ClipboardEntry>();

        public ClipboardHistoryFlyout(AuraTheme theme, List<ClipboardEntry> history, Action<string> onToast) : base(theme, 344, 470)
        {
            _history = history;
            _onToast = onToast;

            var stack = new StackPanel();
            var topDock = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };

            var clearBtn = CreateActionButton(L.T("Bersihkan", "Clear"), () =>
            {
                _history.RemoveAll(x => !x.Pinned);
                ClipboardHistoryStore.Save(_history);
                RenderItems();
                if (_onToast != null) _onToast(L.T("Clipboard non-pin dibersihkan", "Cleared unpinned clipboard"));
            });
            clearBtn.Padding = new Thickness(8, 3, 8, 3);
            clearBtn.FontSize = 11;
            DockPanel.SetDock(clearBtn, Dock.Right);
            topDock.Children.Add(clearBtn);
            topDock.Children.Add(UiHelpers.CreateText(L.T("Riwayat Clipboard", "Clipboard History"), 13, theme.TextPrimary, FontWeights.SemiBold));
            stack.Children.Add(topDock);

            var searchHost = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            _searchBox = new TextBox
            {
                Background = theme.PillBg,
                Foreground = theme.TextPrimary,
                CaretBrush = theme.Accent,
                BorderBrush = theme.BorderStroke,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 5, 8, 5),
                FontSize = 11.5,
                ToolTip = L.T("Cari riwayat clipboard (Enter untuk menyalin)", "Search clipboard history (Enter to copy)")
            };
            var searchHint = UiHelpers.CreateText(L.T("Cari teks… (Enter untuk salin)", "Search text… (Enter to copy)"), 11.2, theme.TextSecondary);
            searchHint.Margin = new Thickness(10, 0, 0, 0);
            searchHint.VerticalAlignment = VerticalAlignment.Center;
            searchHint.IsHitTestVisible = false;
            _searchBox.TextChanged += (s, e) =>
            {
                searchHint.Visibility = string.IsNullOrEmpty(_searchBox.Text) ? Visibility.Visible : Visibility.Collapsed;
                RenderItems();
            };
            _searchBox.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter && _currentFiltered.Count > 0)
                {
                    e.Handled = true;
                    CopyAndClose(_currentFiltered[0]);
                }
            };
            searchHost.Children.Add(_searchBox);
            searchHost.Children.Add(searchHint);
            stack.Children.Add(searchHost);

            _listPanel = new StackPanel();
            var scroller = new SmoothScrollViewer
            {
                MaxHeight = 330,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = _listPanel
            };
            stack.Children.Add(scroller);

            RootBorder.Child = stack;
            RenderItems();
            Loaded += (s, e) => { try { _searchBox.Focus(); Keyboard.Focus(_searchBox); } catch { } };
        }

        private void CopyAndClose(ClipboardEntry entry)
        {
            if (entry == null) return;
            try
            {
                if (entry.IsImage && !string.IsNullOrEmpty(entry.ImageBase64))
                {
                    var full = ClipboardHistoryStore.DecodeImage(entry.ImageBase64, 0);
                    if (full != null) Clipboard.SetImage(full);
                }
                else
                {
                    Clipboard.SetText(entry.Text ?? "");
                }
                if (_onToast != null) _onToast(L.T("Disalin ulang ke Clipboard", "Copied back to Clipboard"));
            }
            catch { }
            Close();
        }

        private void RenderItems()
        {
            _listPanel.Children.Clear();
            string q = (_searchBox != null ? _searchBox.Text : "") ?? "";
            q = q.Trim().ToLowerInvariant();

            _currentFiltered = _history.Where(x =>
                string.IsNullOrEmpty(q) ||
                (!string.IsNullOrEmpty(x.Text) && x.Text.ToLowerInvariant().Contains(q))).ToList();
            var filtered = _currentFiltered;

            if (filtered.Count == 0)
            {
                _listPanel.Children.Add(UiHelpers.CreateText(
                    _history.Count == 0
                        ? L.T("Belum ada riwayat teks/gambar.\nTekan Ctrl+C atau Win+Shift+S untuk mulai menyimpan.", "No text or image history yet.\nPress Ctrl+C or Win+Shift+S to capture.")
                        : L.T("Tidak ada item yang cocok dengan pencarian.", "No matching clipboard items."),
                    11.5, Theme.TextSecondary));
                return;
            }

            foreach (var item in filtered)
            {
                var entry = item;
                var dock = new DockPanel();

                var del = new TextBlock
                {
                    Text = "×",
                    FontSize = 14,
                    Foreground = Theme.TextSecondary,
                    Cursor = Cursors.Hand,
                    Margin = new Thickness(6, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    ToolTip = L.T("Hapus item", "Delete item")
                };
                del.MouseLeftButtonUp += (s, e) =>
                {
                    e.Handled = true;
                    _history.Remove(entry);
                    ClipboardHistoryStore.Save(_history);
                    RenderItems();
                };
                DockPanel.SetDock(del, Dock.Right);
                dock.Children.Add(del);

                var pinBtn = UiHelpers.CreateGlyph("\uE718", 11.5, entry.Pinned ? Theme.Accent : Theme.TextSecondary);
                pinBtn.Cursor = Cursors.Hand;
                pinBtn.Margin = new Thickness(6, 0, 2, 0);
                pinBtn.VerticalAlignment = VerticalAlignment.Center;
                pinBtn.ToolTip = entry.Pinned ? L.T("Lepas Sematan", "Unpin") : L.T("Sematkan agar tidak terhapus", "Pin to keep");
                pinBtn.MouseLeftButtonUp += (s, e) =>
                {
                    e.Handled = true;
                    entry.Pinned = !entry.Pinned;
                    ClipboardHistoryStore.TrimAndSort(_history);
                    ClipboardHistoryStore.Save(_history);
                    RenderItems();
                };
                DockPanel.SetDock(pinBtn, Dock.Right);
                dock.Children.Add(pinBtn);

                if (entry.IsImage && !string.IsNullOrEmpty(entry.ImageBase64))
                {
                    var thumb = ClipboardHistoryStore.DecodeImage(entry.ImageBase64, 96);
                    var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                    if (thumb != null)
                    {
                        var img = new Image { Source = thumb, Width = 54, Height = 36, Stretch = Stretch.UniformToFill, Margin = new Thickness(0, 0, 9, 0) };
                        row.Children.Add(new Border { CornerRadius = new CornerRadius(5), ClipToBounds = true, Child = img });
                    }
                    row.Children.Add(UiHelpers.CreateText(entry.Text ?? "Gambar Clipboard", 11.5, Theme.TextPrimary, FontWeights.Medium));
                    dock.Children.Add(row);
                }
                else
                {
                    string preview = (entry.Text ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
                    if (preview.Length > 95) preview = preview.Substring(0, 95) + "...";
                    var txt = UiHelpers.CreateText(preview, 11.8, Theme.TextPrimary);
                    txt.TextWrapping = TextWrapping.Wrap;
                    dock.Children.Add(txt);
                }

                var card = new Border
                {
                    Background = entry.Pinned ? Theme.AccentSoft : Theme.PillBg,
                    BorderBrush = entry.Pinned ? Theme.Accent : Brushes.Transparent,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(9),
                    Padding = new Thickness(9, 7, 9, 7),
                    Margin = new Thickness(0, 0, 0, 5),
                    Cursor = Cursors.Hand,
                    ToolTip = L.T("Klik untuk salin ulang ke Clipboard", "Click to copy back to Clipboard"),
                    Child = dock
                };
                card.MouseEnter += (s, e) => card.Background = Theme.PillHoverBg;
                card.MouseLeave += (s, e) => card.Background = entry.Pinned ? Theme.AccentSoft : Theme.PillBg;
                card.MouseLeftButtonUp += (s, e) => CopyAndClose(entry);
                _listPanel.Children.Add(card);
            }
        }
    }

    // 3B. Drag-and-Drop File Shelf Flyout (temporary holding tray across folders/apps)
    public class FileShelfFlyout : GlassFlyoutBase
    {
        private readonly List<FileShelfItem> _items;
        private readonly Action<string> _onToast;
        private readonly Action _onChanged;
        private readonly StackPanel _listPanel;
        private readonly TextBlock _titleTb;
        private Point _dragStart;
        private bool _dragCandidate;

        public FileShelfFlyout(AuraTheme theme, List<FileShelfItem> items, Action<string> onToast, Action onChanged = null)
            : base(theme, 344, 470)
        {
            _items = items;
            _onToast = onToast;
            _onChanged = onChanged;

            var stack = new StackPanel();
            var topDock = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };

            var copyPathsBtn = CreateActionButton(L.T("Salin Path", "Copy Paths"), () =>
            {
                if (_items.Count == 0) return;
                try { Clipboard.SetText(string.Join("\r\n", _items.Select(x => x.Path))); } catch { }
                if (_onToast != null) _onToast(_items.Count + L.T(" path file disalin", " file paths copied"));
            });
            copyPathsBtn.Padding = new Thickness(8, 3, 8, 3);
            copyPathsBtn.FontSize = 11;
            copyPathsBtn.Margin = new Thickness(0, 0, 5, 0);

            var clearBtn = CreateActionButton(L.T("Kosongkan", "Clear"), () =>
            {
                _items.Clear();
                FileShelfStore.Save(_items);
                if (_onChanged != null) _onChanged();
                RenderItems();
                if (_onToast != null) _onToast(L.T("Rak File dikosongkan", "File Shelf cleared"));
            });
            clearBtn.Padding = new Thickness(8, 3, 8, 3);
            clearBtn.FontSize = 11;
            DockPanel.SetDock(clearBtn, Dock.Right);
            DockPanel.SetDock(copyPathsBtn, Dock.Right);
            topDock.Children.Add(clearBtn);
            topDock.Children.Add(copyPathsBtn);
            _titleTb = UiHelpers.CreateText(L.T("Rak File (", "File Shelf (") + _items.Count + ")", 13, theme.TextPrimary, FontWeights.SemiBold);
            topDock.Children.Add(_titleTb);
            stack.Children.Add(topDock);

            // Drop Zone + Add button
            var dropContent = new DockPanel();
            var addBtn = CreateActionButton(L.T("+ Tambah", "+ Add"), () =>
            {
                SuspendAutoClose = true;
                try
                {
                    var dlg = new OpenFileDialog { Title = L.T("Pilih File untuk Ditaruh di Rak File", "Select Files to Add to File Shelf"), Multiselect = true };
                    if (dlg.ShowDialog() == true)
                    {
                        int added = FileShelfStore.AddPaths(_items, dlg.FileNames);
                        if (added > 0 && _onChanged != null) _onChanged();
                        RenderItems();
                    }
                }
                finally
                {
                    SuspendAutoClose = false;
                    Activate();
                }
            }, true);
            addBtn.Padding = new Thickness(9, 4, 9, 4);
            addBtn.FontSize = 11;
            DockPanel.SetDock(addBtn, Dock.Right);
            dropContent.Children.Add(addBtn);
            dropContent.Children.Add(UiHelpers.CreateText(L.T("Seret file ke sini untuk simpan sementara", "Drop files here to hold temporarily"), 11, theme.TextSecondary));

            var dropZone = new Border
            {
                Background = theme.PillBg,
                BorderBrush = theme.Accent,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(10, 7, 10, 7),
                Margin = new Thickness(0, 0, 0, 8),
                AllowDrop = true,
                Child = dropContent
            };
            dropZone.DragEnter += (s, e) =>
            {
                e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            };
            dropZone.Drop += (s, e) =>
            {
                if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
                var files = e.Data.GetData(DataFormats.FileDrop) as string[];
                int added = FileShelfStore.AddPaths(_items, files);
                if (added > 0)
                {
                    if (_onChanged != null) _onChanged();
                    RenderItems();
                    if (_onToast != null) _onToast("📥 " + added + " file masuk ke File Shelf");
                }
            };
            stack.Children.Add(dropZone);

            _listPanel = new StackPanel();
            stack.Children.Add(new SmoothScrollViewer
            {
                MaxHeight = 310,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = _listPanel
            });

            RootBorder.Child = stack;
            RenderItems();
        }

        private void RenderItems()
        {
            _listPanel.Children.Clear();
            _items.RemoveAll(x => x == null || (!File.Exists(x.Path) && !Directory.Exists(x.Path)));
            if (_titleTb != null) _titleTb.Text = L.T("Rak File (", "File Shelf (") + _items.Count + ")";
            if (_items.Count == 0)
            {
                _listPanel.Children.Add(UiHelpers.CreateText(L.T("Rak file kosong.\nSeret file ke sini atau ke ikon Rak File di taskbar.", "File shelf is empty.\nDrop files here or onto the File Shelf taskbar icon."), 11.5, Theme.TextSecondary));
                return;
            }

            foreach (var it in _items.ToArray())
            {
                var item = it;
                var dock = new DockPanel();

                var delBtn = new TextBlock
                {
                    Text = "×",
                    FontSize = 14,
                    Foreground = Theme.TextSecondary,
                    Cursor = Cursors.Hand,
                    Margin = new Thickness(8, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    ToolTip = "Keluarkan dari Shelf"
                };
                delBtn.MouseLeftButtonUp += (s, e) =>
                {
                    e.Handled = true;
                    _items.Remove(item);
                    FileShelfStore.Save(_items);
                    if (_onChanged != null) _onChanged();
                    RenderItems();
                };
                DockPanel.SetDock(delBtn, Dock.Right);
                dock.Children.Add(delBtn);

                var openBtn = UiHelpers.CreateGlyph("\uE8B7", 12, Theme.Accent);
                openBtn.Cursor = Cursors.Hand;
                openBtn.Margin = new Thickness(6, 0, 0, 0);
                openBtn.VerticalAlignment = VerticalAlignment.Center;
                openBtn.ToolTip = L.T("Buka Lokasi di Explorer", "Open Location in Explorer");
                openBtn.MouseLeftButtonUp += (s, e) =>
                {
                    e.Handled = true;
                    try { Process.Start("explorer.exe", "/select,\"" + item.Path + "\""); } catch { }
                };
                DockPanel.SetDock(openBtn, Dock.Right);
                dock.Children.Add(openBtn);

                var icSrc = NativeMethods.GetFileIcon(item.Path);
                if (icSrc != null)
                {
                    var img = new Image { Source = icSrc, Width = 20, Height = 20, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
                    DockPanel.SetDock(img, Dock.Left);
                    dock.Children.Add(img);
                }

                var meta = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                var nameTb = UiHelpers.CreateText(item.Name ?? System.IO.Path.GetFileName(item.Path), 11.8, Theme.TextPrimary, FontWeights.SemiBold);
                nameTb.TextTrimming = TextTrimming.CharacterEllipsis;
                meta.Children.Add(nameTb);
                string sub = item.IsDirectory
                    ? L.T("Folder · Seret keluar untuk pindahkan", "Folder · Drag out to move")
                    : (FormatFileSize(item.SizeBytes) + L.T(" · Seret keluar untuk tempel", " · Drag out to drop"));
                var subTb = UiHelpers.CreateText(sub, 10, Theme.TextSecondary);
                subTb.TextTrimming = TextTrimming.CharacterEllipsis;
                meta.Children.Add(subTb);
                dock.Children.Add(meta);

                var card = new Border
                {
                    Background = Theme.PillBg,
                    CornerRadius = new CornerRadius(9),
                    Padding = new Thickness(9, 6, 9, 6),
                    Margin = new Thickness(0, 0, 0, 5),
                    Cursor = Cursors.Hand,
                    ToolTip = L.T("Seret keluar ke folder/browser lain, atau klik untuk membuka", "Drag out to another folder/app, or click to open"),
                    Child = dock
                };
                card.MouseEnter += (s, e) => card.Background = Theme.PillHoverBg;
                card.MouseLeave += (s, e) => card.Background = Theme.PillBg;
                card.PreviewMouseLeftButtonDown += (s, e) =>
                {
                    _dragStart = e.GetPosition(card);
                    _dragCandidate = true;
                };
                card.PreviewMouseMove += (s, e) =>
                {
                    if (!_dragCandidate || e.LeftButton != MouseButtonState.Pressed) return;
                    var cur = e.GetPosition(card);
                    if (Math.Abs(cur.X - _dragStart.X) > 6 || Math.Abs(cur.Y - _dragStart.Y) > 6)
                    {
                        _dragCandidate = false;
                        SuspendAutoClose = true;
                        try
                        {
                            var data = new DataObject(DataFormats.FileDrop, new[] { item.Path });
                            DragDrop.DoDragDrop(card, data, DragDropEffects.Copy);
                        }
                        catch { }
                        finally { SuspendAutoClose = false; }
                    }
                };
                card.MouseLeftButtonUp += (s, e) =>
                {
                    _dragCandidate = false;
                    if (!ConfigManager.IsRiskyScriptFile(item.Path))
                    {
                        try { Process.Start(new ProcessStartInfo(item.Path) { UseShellExecute = true }); } catch { }
                    }
                    else
                    {
                        try { Process.Start("explorer.exe", "/select,\"" + item.Path + "\""); } catch { }
                    }
                };
                _listPanel.Children.Add(card);
            }
        }

        private static string FormatFileSize(long bytes)
        {
            if (bytes < 0) bytes = 0;
            if (bytes >= 1024L * 1024L * 1024L) return string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:0.00} GB", bytes / (1024.0 * 1024.0 * 1024.0));
            if (bytes >= 1024L * 1024L) return string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:0.0} MB", bytes / (1024.0 * 1024.0));
            if (bytes >= 1024L) return string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:0.0} KB", bytes / 1024.0);
            return bytes + " B";
        }
    }

    // 4. Dedicated Pomodoro & Stopwatch Focus Flyout
    public class TimerFocusFlyout : GlassFlyoutBase
    {
        private readonly DispatcherTimer _uiTimer;

        public TimerFocusFlyout(
            AuraTheme theme,
            Func<string> getFormattedTime,
            Func<bool> getIsRunning,
            Func<bool> getIsStopwatch,
            Action<int, bool> onSetPreset,
            Action onToggleRun,
            Action onReset,
            Action<bool> onSwitchMode) : base(theme, 290, 320)
        {
            var stack = new StackPanel();

            // Mode switcher tabs (Pomodoro / Stopwatch)
            var modeGrid = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            modeGrid.ColumnDefinitions.Add(new ColumnDefinition());
            modeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            modeGrid.ColumnDefinitions.Add(new ColumnDefinition());

            var pomoTab = CreateActionButton("Pomodoro", () => { onSwitchMode(false); Close(); }, !getIsStopwatch());
            var swTab = CreateActionButton("Stopwatch", () => { onSwitchMode(true); Close(); }, getIsStopwatch());
            Grid.SetColumn(pomoTab, 0);
            Grid.SetColumn(swTab, 2);
            modeGrid.Children.Add(pomoTab);
            modeGrid.Children.Add(swTab);
            stack.Children.Add(modeGrid);

            // Big live readout
            var bigTime = UiHelpers.CreateText(getFormattedTime(), 36, theme.TextPrimary, FontWeights.Bold);
            bigTime.HorizontalAlignment = HorizontalAlignment.Center;
            bigTime.Margin = new Thickness(0, 4, 0, 12);
            stack.Children.Add(bigTime);

            // Presets row (when in Pomodoro mode)
            if (!getIsStopwatch())
            {
                var pGrid = new Grid { Margin = new Thickness(0, 0, 0, 10) };
                for (int i = 0; i < 4; i++)
                {
                    if (i > 0) pGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
                    pGrid.ColumnDefinitions.Add(new ColumnDefinition());
                }
                int[] mins = { 5, 15, 25, 45 };
                string[] lbls = { "5m", "15m", "25m", "45m" };
                for (int i = 0; i < 4; i++)
                {
                    int mCopy = mins[i];
                    var b = CreateActionButton(lbls[i], () =>
                    {
                        onSetPreset(mCopy * 60, mCopy == 5);
                        bigTime.Text = getFormattedTime();
                    });
                    Grid.SetColumn(b, i * 2);
                    pGrid.Children.Add(b);
                }
                stack.Children.Add(pGrid);
            }

            // Start/Pause & Reset buttons
            var ctrlGrid = new Grid();
            ctrlGrid.ColumnDefinitions.Add(new ColumnDefinition());
            ctrlGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            ctrlGrid.ColumnDefinitions.Add(new ColumnDefinition());

            Button startBtn = null;
            startBtn = CreateActionButton(getIsRunning() ? L.T("Jeda", "Pause") : L.T("Mulai", "Start"), () =>
            {
                onToggleRun();
                startBtn.Content = getIsRunning() ? L.T("Jeda", "Pause") : L.T("Mulai", "Start");
                bigTime.Text = getFormattedTime();
            }, true);
            var resetBtn = CreateActionButton("Reset", () =>
            {
                onReset();
                startBtn.Content = getIsRunning() ? L.T("Jeda", "Pause") : L.T("Mulai", "Start");
                bigTime.Text = getFormattedTime();
            });
            Grid.SetColumn(startBtn, 0);
            Grid.SetColumn(resetBtn, 2);
            ctrlGrid.Children.Add(startBtn);
            ctrlGrid.Children.Add(resetBtn);
            stack.Children.Add(ctrlGrid);

            RootBorder.Child = stack;

            _uiTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            _uiTimer.Tick += (s, e) => { bigTime.Text = getFormattedTime(); };
            _uiTimer.Start();
            Closed += (s, e) => _uiTimer.Stop();
        }
    }

    // 5. Sleek Non-Activating Glass Hover Preview Card (replaces default pale Windows ToolTip!)
    public class HoverPreviewPopup : Window
    {
        private readonly Border _card;
        private readonly StackPanel _contentStack;

        public HoverPreviewPopup()
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            IsHitTestVisible = false;
            SizeToContent = SizeToContent.WidthAndHeight;
            MaxWidth = 270;
            Background = Brushes.Transparent;
            FontFamily = UiHelpers.UiFont;

            _contentStack = new StackPanel();
            _card = new Border
            {
                CornerRadius = new CornerRadius(12),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(11, 7, 11, 7),
                Margin = new Thickness(10),
                Child = _contentStack,
                Effect = new DropShadowEffect { BlurRadius = 14, ShadowDepth = 3, Opacity = 0.42, Color = Colors.Black }
            };
            Content = _card;

            SourceInitialized += (s, e) =>
            {
                var hwnd = new WindowInteropHelper(this).Handle;
                int ex = NativeMethods.GetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE);
                ex |= NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE;
                NativeMethods.SetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE, ex);
            };
        }

        public void ShowPreview(AuraTheme theme, string title, string badgeText, List<string> subLines, double anchorCenterX, Window barWindow, bool barAtTop)
        {
            _card.Background = theme.FlyoutTint;
            _card.BorderBrush = theme.BorderStroke;
            _contentStack.Children.Clear();

            var topRow = new DockPanel();
            if (!string.IsNullOrEmpty(badgeText))
            {
                var badge = new Border
                {
                    Background = theme.AccentSoft,
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(6, 1, 6, 1),
                    Margin = new Thickness(8, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = UiHelpers.CreateText(badgeText, 9.5, theme.Accent, FontWeights.SemiBold)
                };
                DockPanel.SetDock(badge, Dock.Right);
                topRow.Children.Add(badge);
            }
            var t = UiHelpers.CreateText(title, 12, theme.TextPrimary, FontWeights.SemiBold);
            t.TextTrimming = TextTrimming.CharacterEllipsis;
            topRow.Children.Add(t);
            _contentStack.Children.Add(topRow);

            if (subLines != null && subLines.Count > 0)
            {
                foreach (var line in subLines.Take(3))
                {
                    var s = UiHelpers.CreateText(line, 10.5, theme.TextSecondary);
                    s.TextTrimming = TextTrimming.CharacterEllipsis;
                    s.Margin = new Thickness(0, 2, 0, 0);
                    _contentStack.Children.Add(s);
                }
            }

            bool wasVis = IsVisible;
            if (!wasVis)
            {
                _card.Opacity = 0.0;
                Show();
            }
            UpdateLayout();

            var mon = MonitorManager.GetScreenFromWindow(barWindow);
            double dpi = mon.DpiScale > 0 ? mon.DpiScale : 1.0;
            double barLeftDip = barWindow.Left;
            double barTopDip = barWindow.Top;
            try
            {
                var p = barWindow.PointToScreen(new Point(0, 0));
                barLeftDip = p.X / dpi;
                barTopDip = p.Y / dpi;
            }
            catch { }

            double relAnchor = anchorCenterX - barWindow.Left;
            if (relAnchor < 0 || relAnchor > Math.Max(barWindow.Width, barWindow.ActualWidth) + 80)
                relAnchor = (barWindow.ActualWidth > 0 ? barWindow.ActualWidth : barWindow.Width) / 2.0;
            double absAnchorDip = barLeftDip + relAnchor;

            double mLeft = mon.BoundsPx.Left / dpi;
            double mTop = mon.BoundsPx.Top / dpi;
            double mWidth = mon.WidthDip;
            double mHeight = mon.HeightDip;

            double left = absAnchorDip - (ActualWidth / 2.0);
            if (left < mLeft + 4) left = mLeft + 4;
            if (left + ActualWidth > mLeft + mWidth - 4) left = Math.Max(mLeft + 4, mLeft + mWidth - ActualWidth - 4);

            double top = barAtTop
                ? (barTopDip + Math.Max(28, barWindow.ActualHeight - 25) + 4)
                : Math.Max(mTop + 4, barTopDip + 22 - ActualHeight);
            if (top + ActualHeight > mTop + mHeight - 4) top = Math.Max(mTop + 4, mTop + mHeight - ActualHeight - 4);

            MonitorManager.MoveWindowPhysical(this, (int)Math.Round(left * dpi), (int)Math.Round(top * dpi));
            if (!wasVis)
                _card.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(110)));
        }

        public void HidePreview()
        {
            if (IsVisible) Hide();
        }
    }

    // 6. Per-App Volume Mixer Flyout (EarTrumpet / PhoneBox style: Master + every active app!)
    public class VolumeMixerFlyout : GlassFlyoutBase
    {
        private readonly Action _onVolumeChanged;

        public VolumeMixerFlyout(AuraTheme theme, Action onVolumeChanged) : base(theme, 326, 470)
        {
            _onVolumeChanged = onVolumeChanged;
            BuildContent();
        }

        private void BuildContent()
        {
            var outer = new StackPanel();

            // Header
            var hdr = new DockPanel { Margin = new Thickness(2, 0, 2, 10) };
            var refreshBtn = UiHelpers.CreateIconButton(Theme, "\uE72C", 11, L.T("Segarkan daftar aplikasi", "Refresh app list"), BuildContent);
            var closeBtn = UiHelpers.CreateIconButton(Theme, "\uE711", 11, L.T("Tutup (Esc)", "Close (Esc)"), () => Close());
            DockPanel.SetDock(closeBtn, Dock.Right);
            DockPanel.SetDock(refreshBtn, Dock.Right);
            hdr.Children.Add(closeBtn);
            hdr.Children.Add(refreshBtn);

            var titleStack = new StackPanel();
            titleStack.Children.Add(UiHelpers.CreateText(L.T("Mixer Volume", "Volume Mixer"), 14, Theme.TextPrimary, FontWeights.SemiBold));
            titleStack.Children.Add(UiHelpers.CreateText(L.T("Atur volume Master & per aplikasi", "Control Master & per-app volume"), 10.5, Theme.TextSecondary));
            hdr.Children.Add(titleStack);
            outer.Children.Add(hdr);
            outer.Children.Add(new Border { Height = 1, Background = Theme.Separator, Margin = new Thickness(0, 0, 0, 10) });

            // Master Volume card
            bool masterMuted = AudioController.IsMuted();
            int masterVol = AudioController.GetVolumePercent();
            outer.Children.Add(BuildVolumeRow(
                L.T("Speaker Utama", "Master Speakers"),
                null,
                "\uE767",
                masterVol,
                masterMuted,
                true,
                true,
                v => { AudioController.SetVolumePercent(v); if (_onVolumeChanged != null) _onVolumeChanged(); },
                () => { AudioController.ToggleMute(); if (_onVolumeChanged != null) _onVolumeChanged(); BuildContent(); }));

            // Per-App sessions list
            var sessions = AudioController.GetActiveAppSessions();
            var secHdr = UiHelpers.CreateText(L.T("APLIKASI AKTIF (", "ACTIVE APPS (") + sessions.Count + ")", 10, Theme.Accent, FontWeights.Bold);
            secHdr.Margin = new Thickness(2, 10, 0, 6);
            outer.Children.Add(secHdr);

            var listPanel = new StackPanel { Margin = new Thickness(0, 0, 4, 2) };
            if (sessions.Count == 0)
            {
                listPanel.Children.Add(UiHelpers.CreateText(L.T("Belum ada aplikasi yang memutar suara.", "No apps are currently playing audio."), 11.5, Theme.TextSecondary));
            }
            else
            {
                foreach (var s in sessions)
                {
                    var ses = s;
                    listPanel.Children.Add(BuildVolumeRow(
                        ses.DisplayName,
                        ses.Icon,
                        ses.IsSystemSounds ? "\uE7F3" : "\uE737",
                        ses.VolumePercent,
                        ses.IsMuted,
                        ses.IsActive,
                        false,
                        v => AudioController.SetAppVolumePercent(ses.AppKey, v),
                        () => { AudioController.ToggleAppMute(ses.AppKey); BuildContent(); }));
                }
            }

            var scroller = new SmoothScrollViewer { MaxHeight = 290, Content = listPanel };
            outer.Children.Add(scroller);

            // Footer button: open Windows Sound Settings
            var footerBtn = CreateActionButton(L.T("Pengaturan Suara Windows", "Windows Sound Settings"), () =>
            {
                Close();
                try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:apps-volume") { UseShellExecute = true }); } catch { }
            });
            footerBtn.Margin = new Thickness(0, 8, 0, 0);
            outer.Children.Add(footerBtn);

            RootBorder.Child = outer;
        }

        private UIElement BuildVolumeRow(
            string name,
            ImageSource icon,
            string fallbackGlyph,
            int volumePct,
            bool isMuted,
            bool isActive,
            bool isMaster,
            Action<int> onSetVolume,
            Action onToggleMute)
        {
            var stack = new StackPanel();
            var top = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };

            var pctTb = UiHelpers.CreateText(isMuted ? "Mute" : (volumePct + "%"), 11.5, isMuted ? AuraTheme.BrushFromHex("#F87171") : Theme.TextPrimary, FontWeights.SemiBold);
            pctTb.Width = 38;
            pctTb.TextAlignment = TextAlignment.Right;
            DockPanel.SetDock(pctTb, Dock.Right);
            top.Children.Add(pctTb);

            var muteGlyph = UiHelpers.CreateGlyph(isMuted || volumePct == 0 ? "\uE74F" : (volumePct < 45 ? "\uE993" : "\uE767"), 12.5, isMuted ? AuraTheme.BrushFromHex("#F87171") : Theme.Accent);
            muteGlyph.HorizontalAlignment = HorizontalAlignment.Center;
            var muteBtn = new Border
            {
                Width = 24,
                Height = 24,
                CornerRadius = new CornerRadius(12),
                Background = Brushes.Transparent,
                Margin = new Thickness(0, 0, 4, 0),
                Cursor = Cursors.Hand,
                ToolTip = isMuted ? L.T("Bunyikan", "Unmute") : L.T("Bisukan", "Mute"),
                Child = new Grid { Children = { muteGlyph } }
            };
            muteBtn.MouseEnter += (s, e) => muteBtn.Background = Theme.PillHoverBg;
            muteBtn.MouseLeave += (s, e) => muteBtn.Background = Brushes.Transparent;
            muteBtn.MouseLeftButtonUp += (s, e) => { e.Handled = true; if (onToggleMute != null) onToggleMute(); };
            DockPanel.SetDock(muteBtn, Dock.Right);
            top.Children.Add(muteBtn);

            var nameRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (icon != null)
            {
                var img = new Image { Source = icon, Width = 18, Height = 18, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                nameRow.Children.Add(img);
            }
            else
            {
                var g = UiHelpers.CreateGlyph(fallbackGlyph, 14, isMaster ? Theme.Accent : Theme.TextSecondary);
                g.Margin = new Thickness(0, 0, 8, 0);
                nameRow.Children.Add(g);
            }
            var lbl = UiHelpers.CreateText(name, isMaster ? 12.5 : 12, Theme.TextPrimary, isMaster ? FontWeights.SemiBold : FontWeights.Medium);
            lbl.TextTrimming = TextTrimming.CharacterEllipsis;
            lbl.MaxWidth = 165;
            nameRow.Children.Add(lbl);

            if (isActive && !isMaster)
            {
                nameRow.Children.Add(new Ellipse
                {
                    Width = 6,
                    Height = 6,
                    Fill = AuraTheme.BrushFromHex("#34D399"),
                    Margin = new Thickness(6, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    ToolTip = L.T("Sedang bersuara", "Playing audio")
                });
            }
            top.Children.Add(nameRow);
            stack.Children.Add(top);

            var slider = new Slider
            {
                Minimum = 0,
                Maximum = 100,
                Value = isMuted ? 0 : volumePct,
                SmallChange = 2,
                LargeChange = 10
            };
            slider.ValueChanged += (s, e) =>
            {
                int v = (int)Math.Round(e.NewValue);
                pctTb.Text = v + "%";
                pctTb.Foreground = Theme.TextPrimary;
                muteGlyph.Text = v == 0 ? "\uE74F" : (v < 45 ? "\uE993" : "\uE767");
                muteGlyph.Foreground = Theme.Accent;
                if (onSetVolume != null) onSetVolume(v);
            };
            stack.Children.Add(slider);

            return new Border
            {
                Background = isMaster ? Theme.AccentSoft : Theme.PillBg,
                BorderBrush = isMaster ? Theme.Accent : (Theme.IsDark ? AuraTheme.BrushFromHex("#16FFFFFF") : AuraTheme.BrushFromHex("#30FFFFFF")),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(11),
                Padding = new Thickness(10, 8, 10, 7),
                Margin = new Thickness(0, 0, 0, 6),
                Child = stack
            };
        }
    }

    // 7. Control Deck Tile Glass Customizer Flyout (Label, .exe / Folder / URL / Built-in Action, Accent Color)
    public class DeckTileConfigFlyout : GlassFlyoutBase
    {
        public DeckTileConfigFlyout(AuraTheme theme, DeckShortcutItem item, int slotNumber, Action onSave, Action onResetAll)
            : base(theme, 320, 500)
        {
            var stack = new StackPanel();

            // Header
            var header = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            var closeBtn = UiHelpers.CreateIconButton(theme, "\uE711", 11, L.T("Tutup (Esc)", "Close (Esc)"), () => Close());
            DockPanel.SetDock(closeBtn, Dock.Right);
            header.Children.Add(closeBtn);
            var titles = new StackPanel();
            titles.Children.Add(UiHelpers.CreateText(L.T("Atur Tombol #", "Customize Tile #") + slotNumber, 13.5, theme.TextPrimary, FontWeights.SemiBold));
            titles.Children.Add(UiHelpers.CreateText(L.T("Pilih aplikasi, folder, URL, atau aksi sistem", "Pick an app, folder, URL, or system action"), 10.5, theme.TextSecondary));
            header.Children.Add(titles);
            stack.Children.Add(header);

            // Label input
            stack.Children.Add(MakeFieldLabel(theme, L.T("Label Tombol", "Button Label")));
            var labelBox = MakeGlassTextBox(theme, item.Label ?? "");
            labelBox.Margin = new Thickness(0, 0, 0, 8);
            stack.Children.Add(labelBox);

            // Target input
            stack.Children.Add(MakeFieldLabel(theme, L.T("Target (.exe, Folder, https://..., atau aksi)", "Target (.exe, Folder, https://..., or action)")));
            var targetBox = MakeGlassTextBox(theme, item.Target ?? "");
            targetBox.Margin = new Thickness(0, 0, 0, 6);
            stack.Children.Add(targetBox);

            string selectedGlyph = string.IsNullOrEmpty(item.Glyph) ? "\uE737" : item.Glyph;
            string selectedHex = string.IsNullOrEmpty(item.AccentHex) ? "#60A5FA" : item.AccentHex;

            // Browse App / Folder buttons
            var browseGrid = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            browseGrid.ColumnDefinitions.Add(new ColumnDefinition());
            browseGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            browseGrid.ColumnDefinitions.Add(new ColumnDefinition());

            var pickExeBtn = CreateActionButton(L.T("Pilih Aplikasi…", "Choose App…"), () =>
            {
                SuspendAutoClose = true;
                try
                {
                    var dlg = new Microsoft.Win32.OpenFileDialog
                    {
                        Title = L.T("Pilih Aplikasi (.exe / .lnk)", "Choose Application (.exe / .lnk)"),
                        Filter = L.T("Aplikasi (*.exe;*.lnk)|*.exe;*.lnk|Semua File (*.*)|*.*", "Apps (*.exe;*.lnk)|*.exe;*.lnk|All Files (*.*)|*.*")
                    };
                    if (dlg.ShowDialog() == true)
                    {
                        targetBox.Text = dlg.FileName;
                        if (string.IsNullOrWhiteSpace(labelBox.Text) || IsBuiltinLabel(labelBox.Text))
                            labelBox.Text = System.IO.Path.GetFileNameWithoutExtension(dlg.FileName);
                        selectedGlyph = "\uE737";
                    }
                }
                finally
                {
                    SuspendAutoClose = false;
                    Activate();
                }
            });
            var pickDirBtn = CreateActionButton(L.T("Pilih Folder…", "Choose Folder…"), () =>
            {
                SuspendAutoClose = true;
                try
                {
                    using (var dlg = new System.Windows.Forms.FolderBrowserDialog { Description = L.T("Pilih Folder untuk Tombol Aksi", "Select Folder for Action Tile") })
                    {
                        if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK && !string.IsNullOrEmpty(dlg.SelectedPath))
                        {
                            targetBox.Text = dlg.SelectedPath;
                            string leaf = System.IO.Path.GetFileName(dlg.SelectedPath.TrimEnd('\\', '/'));
                            labelBox.Text = string.IsNullOrEmpty(leaf) ? dlg.SelectedPath : leaf;
                            selectedGlyph = "\uE8B7";
                        }
                    }
                }
                finally
                {
                    SuspendAutoClose = false;
                    Activate();
                }
            });
            Grid.SetColumn(pickExeBtn, 0);
            Grid.SetColumn(pickDirBtn, 2);
            browseGrid.Children.Add(pickExeBtn);
            browseGrid.Children.Add(pickDirBtn);
            stack.Children.Add(browseGrid);

            // Built-in quick actions (2x3 pills)
            stack.Children.Add(MakeFieldLabel(theme, L.T("Aksi Cepat Sistem", "System Quick Actions")));
            var presetGrid = new Grid { Margin = new Thickness(0, 2, 0, 10) };
            presetGrid.ColumnDefinitions.Add(new ColumnDefinition());
            presetGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
            presetGrid.ColumnDefinitions.Add(new ColumnDefinition());
            presetGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
            presetGrid.ColumnDefinitions.Add(new ColumnDefinition());
            presetGrid.RowDefinitions.Add(new RowDefinition());
            presetGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(5) });
            presetGrid.RowDefinitions.Add(new RowDefinition());

            string[,] builtins = {
                { L.T("Unduhan", "Downloads"), "downloads", "\uE896" },
                { "Browser",                   "browser",   "\uE774" },
                { "Terminal",                  "terminal",  "\uE756" },
                { L.T("Cuplik", "Snip"),       "snip",      "\uE722" },
                { L.T("Setelan", "Settings"),  "settings",  "\uE713" },
                { L.T("Kunci", "Lock"),        "lock",      "\uE72E" }
            };
            for (int i = 0; i < 6; i++)
            {
                string bLbl = builtins[i, 0];
                string bTgt = builtins[i, 1];
                string bGlp = builtins[i, 2];
                var b = CreateActionButton(bLbl, () =>
                {
                    labelBox.Text = bLbl;
                    targetBox.Text = bTgt;
                    selectedGlyph = bGlp;
                });
                b.FontSize = 11;
                b.Padding = new Thickness(6, 5, 6, 5);
                Grid.SetRow(b, (i / 3) * 2);
                Grid.SetColumn(b, (i % 3) * 2);
                presetGrid.Children.Add(b);
            }
            stack.Children.Add(presetGrid);

            // Accent color picker (8 glowing colors)
            stack.Children.Add(MakeFieldLabel(theme, L.T("Warna Aksen", "Accent Color")));
            var colorWrap = new WrapPanel { Margin = new Thickness(0, 2, 0, 14) };
            string[] colors = { "#F59E0B", "#38BDF8", "#34D399", "#EC4899", "#A78BFA", "#60A5FA", "#F97316", "#2DD4BF" };
            var dots = new List<Tuple<string, Border>>();
            Action refreshDots = () =>
            {
                foreach (var d in dots)
                    d.Item2.BorderBrush = string.Equals(d.Item1, selectedHex, StringComparison.OrdinalIgnoreCase) ? Brushes.White : Brushes.Transparent;
            };
            foreach (var hex in colors)
            {
                string hCopy = hex;
                var dot = new Border
                {
                    Width = 24,
                    Height = 24,
                    CornerRadius = new CornerRadius(12),
                    Background = AuraTheme.BrushFromHex(hCopy),
                    BorderThickness = new Thickness(2),
                    Margin = new Thickness(0, 0, 8, 0),
                    Cursor = Cursors.Hand
                };
                dot.MouseLeftButtonUp += (s, e) => { selectedHex = hCopy; refreshDots(); };
                dots.Add(Tuple.Create(hCopy, dot));
                colorWrap.Children.Add(dot);
            }
            refreshDots();
            stack.Children.Add(colorWrap);

            // Footer: Reset Default | Simpan
            var footer = new Grid();
            footer.ColumnDefinitions.Add(new ColumnDefinition());
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            footer.ColumnDefinitions.Add(new ColumnDefinition());

            var resetBtn = CreateActionButton(L.T("Reset 6 Tombol", "Reset 6 Tiles"), () =>
            {
                Close();
                if (onResetAll != null) onResetAll();
            });
            var saveBtn = CreateActionButton(L.T("Simpan", "Save"), () =>
            {
                string newLbl = (labelBox.Text ?? "").Trim();
                string newTgt = (targetBox.Text ?? "").Trim();
                if (string.IsNullOrEmpty(newTgt)) return;
                if (string.IsNullOrEmpty(newLbl)) newLbl = "Shortcut";

                if (newTgt.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                    newTgt.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                    newTgt.StartsWith("www.", StringComparison.OrdinalIgnoreCase))
                {
                    if (newTgt.StartsWith("www.", StringComparison.OrdinalIgnoreCase)) newTgt = "https://" + newTgt;
                    selectedGlyph = "\uE774";
                }
                else if (System.IO.Directory.Exists(newTgt))
                {
                    selectedGlyph = "\uE8B7";
                }

                if (!ConfigManager.IsSafeLocalOrWebTarget(newTgt))
                {
                    targetBox.BorderBrush = AuraTheme.BrushFromHex("#F87171");
                    targetBox.ToolTip = L.T("Target ditolak: hanya mendukung file/folder lokal, https://, atau aksi sistem.", "Target rejected: only local files/folders, https://, or system actions are allowed.");
                    return;
                }

                item.Label = newLbl;
                item.Target = newTgt;
                item.Glyph = selectedGlyph;
                item.AccentHex = selectedHex;
                Close();
                if (onSave != null) onSave();
            }, true);
            Grid.SetColumn(resetBtn, 0);
            Grid.SetColumn(saveBtn, 2);
            footer.Children.Add(resetBtn);
            footer.Children.Add(saveBtn);
            stack.Children.Add(footer);

            RootBorder.Child = stack;
        }

        private static bool IsBuiltinLabel(string s)
        {
            string[] names = { "Unduhan", "Downloads", "Browser", "Terminal", "Cuplik", "Snip", "Setelan", "Settings", "Kunci", "Lock" }; // l10n-ok
            return names.Any(n => string.Equals(n, s.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        private static TextBlock MakeFieldLabel(AuraTheme theme, string text)
        {
            var tb = UiHelpers.CreateText(text, 11, theme.TextSecondary, FontWeights.SemiBold);
            tb.Margin = new Thickness(2, 0, 0, 4);
            return tb;
        }

        private static TextBox MakeGlassTextBox(AuraTheme theme, string initial)
        {
            return new TextBox
            {
                Text = initial,
                Background = theme.PillBg,
                Foreground = theme.TextPrimary,
                CaretBrush = theme.Accent,
                BorderBrush = theme.Separator,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(9, 6, 9, 6),
                FontFamily = UiHelpers.UiFont,
                FontSize = 12
            };
        }
    }

    // 8. Jadwal Sholat 5 Waktu (Kemenag RI) Glass Flyout
    public class PrayerTimesFlyout : GlassFlyoutBase
    {
        public PrayerTimesFlyout(AuraTheme theme, SystemMonitor monitor, AppConfig cfg, Action onRefresh)
            : base(theme, 296, 400)
        {
            var stack = new StackPanel();
            var pt = monitor.PrayerTimes;

            // Emerald-Teal Banner
            var bannerGrad = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
            bannerGrad.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#10B981"), 0.0));
            bannerGrad.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#0F766E"), 1.0));
            bannerGrad.Freeze();

            var topDock = new DockPanel();
            var closeBtn = UiHelpers.CreateIconButton(theme, "\uE711", 10.5, L.T("Tutup (Esc)", "Close (Esc)"), () => Close());
            closeBtn.Background = AuraTheme.BrushFromHex("#28FFFFFF");
            DockPanel.SetDock(closeBtn, Dock.Right);
            topDock.Children.Add(closeBtn);

            var titleStack = new StackPanel();
            string city = (pt != null && !string.IsNullOrEmpty(pt.City)) ? pt.City : (string.IsNullOrWhiteSpace(cfg.WeatherCity) ? L.T("Lokal", "Local") : cfg.WeatherCity);
            titleStack.Children.Add(UiHelpers.CreateText(L.T("Jadwal Sholat · ", "Prayer Times · ") + city, 14, Brushes.White, FontWeights.Bold));
            string nextSum = (pt != null && pt.Loaded) ? pt.GetNextPrayerSummary() : L.T("Memuat jadwal Kemenag RI...", "Loading prayer schedule...");
            titleStack.Children.Add(UiHelpers.CreateText("Kemenag RI · " + nextSum, 11, AuraTheme.BrushFromHex("#D1FAE5")));
            topDock.Children.Add(titleStack);

            stack.Children.Add(new Border
            {
                Background = bannerGrad,
                CornerRadius = new CornerRadius(13),
                Padding = new Thickness(13, 10, 11, 10),
                Margin = new Thickness(0, 0, 0, 10),
                Child = topDock
            });

            if (pt != null && pt.Loaded && pt.Timings != null && pt.Timings.Count > 0)
            {
                var now = DateTime.Now.TimeOfDay;
                string[] order = { "Subuh", "Dzuhur", "Ashar", "Maghrib", "Isya" };
                string nextName = null;
                foreach (var n in order)
                {
                    TimeSpan t;
                    if (pt.Timings.TryGetValue(n, out t) && t > now) { nextName = n; break; }
                }

                foreach (var name in order)
                {
                    TimeSpan t;
                    if (!pt.Timings.TryGetValue(name, out t)) continue;
                    bool isNext = (name == nextName);
                    bool passed = (t <= now);

                    var row = new DockPanel();
                    var timeTb = UiHelpers.CreateText(string.Format("{0:00}:{1:00}", t.Hours, t.Minutes), 13.5,
                        isNext ? AuraTheme.BrushFromHex("#34D399") : (passed ? theme.TextSecondary : theme.TextPrimary),
                        isNext ? FontWeights.Bold : FontWeights.SemiBold);
                    DockPanel.SetDock(timeTb, Dock.Right);
                    row.Children.Add(timeTb);

                    var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                    left.Children.Add(new Ellipse
                    {
                        Width = 7,
                        Height = 7,
                        Fill = isNext ? AuraTheme.BrushFromHex("#34D399") : (passed ? theme.Separator : theme.Accent),
                        Margin = new Thickness(0, 0, 9, 0),
                        VerticalAlignment = VerticalAlignment.Center
                    });
                    left.Children.Add(UiHelpers.CreateText(L.PrayerDisplayName(name), 12.5,
                        isNext ? theme.TextPrimary : (passed ? theme.TextSecondary : theme.TextPrimary),
                        isNext ? FontWeights.SemiBold : FontWeights.Medium));

                    if (isNext)
                    {
                        var diff = t - now;
                        string rem = L.FormatRemainingCompact(diff);
                        left.Children.Add(new Border
                        {
                            Background = AuraTheme.BrushFromHex("#2434D399"),
                            CornerRadius = new CornerRadius(6),
                            Padding = new Thickness(6, 1.5, 6, 1.5),
                            Margin = new Thickness(8, 0, 0, 0),
                            Child = UiHelpers.CreateText(L.T("Berikutnya · ", "Next · ") + rem, 9.8, AuraTheme.BrushFromHex("#6EE7B7"), FontWeights.SemiBold)
                        });
                    }
                    row.Children.Add(left);

                    stack.Children.Add(new Border
                    {
                        Background = isNext ? AuraTheme.BrushFromHex("#1834D399") : theme.PillBg,
                        BorderBrush = isNext ? AuraTheme.BrushFromHex("#8834D399") : Brushes.Transparent,
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(10),
                        Padding = new Thickness(11, 8, 11, 8),
                        Margin = new Thickness(0, 0, 0, 5),
                        Opacity = passed ? 0.68 : 1.0,
                        Child = row
                    });
                }
            }
            else
            {
                var empty = UiHelpers.CreateText(L.T("Jadwal sholat belum dimuat. Pastikan koneksi internet aktif lalu klik Muat Ulang.", "Prayer schedule not loaded yet. Check your internet connection and click Reload."), 11.5, theme.TextSecondary);
                empty.TextWrapping = TextWrapping.Wrap;
                empty.Margin = new Thickness(4, 6, 4, 10);
                stack.Children.Add(empty);
            }

            var refreshBtn = CreateActionButton(L.T("Muat Ulang Jadwal", "Reload Schedule"), () =>
            {
                monitor.RefreshPrayerTimesIfNeeded(cfg.WeatherCity, true);
                if (onRefresh != null) onRefresh();
                Close();
            });
            refreshBtn.Margin = new Thickness(0, 6, 0, 0);
            stack.Children.Add(refreshBtn);

            RootBorder.Child = stack;
        }
    }

    // 9. Redesigned Safe-First System Junk Cleaner Flyout
    public class JunkCleanerFlyout : GlassFlyoutBase
    {
        private readonly Action<string> _onToast;
        private readonly Action _onCleaned;
        private readonly StackPanel _catListPanel;
        private readonly TextBlock _heroSizeTb;
        private readonly TextBlock _heroMetaTb;
        private readonly TextBlock _statusTb;
        private readonly Border _progressTrack;
        private readonly TranslateTransform _progressShift;
        private readonly Button _cleanBtn;
        private readonly Button _rescanBtn;
        private readonly Dictionary<string, CheckBox> _checks = new Dictionary<string, CheckBox>();
        private List<JunkCategoryInfo> _categories = new List<JunkCategoryInfo>();
        private bool _busy;

        public JunkCleanerFlyout(AuraTheme theme, Action<string> onToast = null, Action onCleaned = null)
            : base(theme, 384, 540)
        {
            _onToast = onToast;
            _onCleaned = onCleaned;

            var root = new StackPanel();

            // Header
            var hdr = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            var closeBtn = UiHelpers.CreateIconButton(theme, "\uE711", 11, L.T("Tutup (Esc)", "Close (Esc)"), () => { if (!_busy) Close(); });
            DockPanel.SetDock(closeBtn, Dock.Right);
            hdr.Children.Add(closeBtn);

            var badgeGlyph = UiHelpers.CreateGlyph("\uE74D", 15, theme.Accent);
            badgeGlyph.HorizontalAlignment = HorizontalAlignment.Center;
            badgeGlyph.VerticalAlignment = VerticalAlignment.Center;
            var badge = new Border
            {
                Width = 34,
                Height = 34,
                CornerRadius = new CornerRadius(11),
                Background = theme.AccentSoft,
                BorderBrush = theme.Accent,
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 10, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new Grid { Children = { badgeGlyph } }
            };
            DockPanel.SetDock(badge, Dock.Left);
            hdr.Children.Add(badge);

            var titleStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            titleStack.Children.Add(UiHelpers.CreateText(L.T("Pembersih Sampah", "Junk Cleaner"), 13.8, theme.TextPrimary, FontWeights.Bold));
            var hdrSub = UiHelpers.CreateText(L.T("Hapus cache & file sementara dengan aman", "Safely remove temporary & cache files"), 10.3, theme.TextSecondary);
            hdrSub.TextTrimming = TextTrimming.CharacterEllipsis;
            hdrSub.MaxWidth = 270;
            titleStack.Children.Add(hdrSub);
            hdr.Children.Add(titleStack);
            root.Children.Add(hdr);

            // Hero Summary Card
            var heroStack = new StackPanel();
            var heroTop = new DockPanel();
            _heroMetaTb = UiHelpers.CreateText(L.T("Memindai...", "Scanning..."), 10.8, theme.TextSecondary, FontWeights.SemiBold);
            _heroMetaTb.VerticalAlignment = VerticalAlignment.Bottom;
            _heroMetaTb.Margin = new Thickness(8, 0, 0, 3);
            DockPanel.SetDock(_heroMetaTb, Dock.Right);
            heroTop.Children.Add(_heroMetaTb);

            _heroSizeTb = new TextBlock
            {
                Text = "...",
                FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI"),
                FontSize = 23,
                FontWeight = FontWeights.Bold,
                Foreground = theme.Accent,
                LineHeight = 27,
                LineStackingStrategy = LineStackingStrategy.BlockLineHeight
            };
            heroTop.Children.Add(_heroSizeTb);
            heroStack.Children.Add(heroTop);

            _statusTb = UiHelpers.CreateText(L.T("Menghapus permanen (melewati file aktif & symlink dengan aman).", "Deletes permanently (safely skips locked files & symlinks)."), 10.2, theme.TextSecondary);
            _statusTb.TextWrapping = TextWrapping.Wrap;
            _statusTb.Margin = new Thickness(0, 3, 0, 0);
            heroStack.Children.Add(_statusTb);

            _progressTrack = new Border
            {
                Height = 3.5,
                CornerRadius = new CornerRadius(2),
                Background = theme.Separator,
                ClipToBounds = true,
                Margin = new Thickness(0, 8, 0, 0),
                Visibility = Visibility.Collapsed
            };
            _progressShift = new TranslateTransform(0, 0);
            var progressBar = new Border
            {
                Height = 3.5,
                Width = 96,
                CornerRadius = new CornerRadius(2),
                Background = theme.Accent,
                HorizontalAlignment = HorizontalAlignment.Left,
                RenderTransform = _progressShift
            };
            _progressTrack.Child = progressBar;
            heroStack.Children.Add(_progressTrack);

            root.Children.Add(new Border
            {
                Background = theme.PillBg,
                BorderBrush = theme.BorderStroke,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(12, 9, 12, 9),
                Margin = new Thickness(0, 0, 0, 8),
                Child = heroStack
            });

            // Quick Select Preset Bar (Safe | + Recycle Bin | All | None)
            var presetGrid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            string[] presetLabels = {
                L.T("Aman", "Safe"),
                L.T("+ Recycle", "+ Recycle"),
                L.T("Semua", "All"),
                L.T("Kosong", "None")
            };
            for (int pi = 0; pi < presetLabels.Length; pi++)
            {
                if (pi > 0) presetGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
                presetGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                int mode = pi;
                var pb = CreateActionButton(presetLabels[pi], () => ApplyQuickPreset(mode), false);
                pb.FontSize = 10.5;
                pb.Padding = new Thickness(4, 4, 4, 4);
                Grid.SetColumn(pb, pi * 2);
                presetGrid.Children.Add(pb);
            }
            root.Children.Add(presetGrid);

            // Adaptive scrollable category list (safe on 1280x720 @ 150% DPI!)
            var curMon = MonitorManager.GetScreenFromCursor();
            double monH = curMon != null ? curMon.HeightDip : SystemParameters.PrimaryScreenHeight;
            double maxListH = Math.Max(180, Math.Min(275, monH - 350));

            _catListPanel = new StackPanel { Margin = new Thickness(0, 0, 6, 0) };
            var scroller = new SmoothScrollViewer
            {
                MaxHeight = maxListH,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = _catListPanel
            };
            root.Children.Add(scroller);

            // Footer buttons
            var btnGrid = new Grid { Margin = new Thickness(0, 10, 0, 0) };
            btnGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            btnGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            btnGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _cleanBtn = CreateActionButton(L.T("Memindai...", "Scanning..."), RunCleanAsync, true);
            _cleanBtn.FontWeight = FontWeights.SemiBold;
            _cleanBtn.Padding = new Thickness(12, 8, 12, 8);
            _cleanBtn.IsEnabled = false;

            _rescanBtn = CreateActionButton(L.T("Pindai Ulang", "Rescan"), StartScanAsync, false);
            _rescanBtn.Padding = new Thickness(11, 8, 11, 8);

            Grid.SetColumn(_cleanBtn, 0);
            Grid.SetColumn(_rescanBtn, 2);
            btnGrid.Children.Add(_cleanBtn);
            btnGrid.Children.Add(_rescanBtn);
            root.Children.Add(btnGrid);

            RootBorder.Child = root;

            _categories = JunkCleaner.GetCategories();
            RenderCategories(true);
            Loaded += (s, e) => StartScanAsync();
        }

        private void SetProgressActive(bool active)
        {
            if (active)
            {
                _progressTrack.Visibility = Visibility.Visible;
                var anim = new DoubleAnimation(-96, 350, TimeSpan.FromSeconds(1.05)) { RepeatBehavior = RepeatBehavior.Forever };
                _progressShift.BeginAnimation(TranslateTransform.XProperty, anim);
            }
            else
            {
                _progressShift.BeginAnimation(TranslateTransform.XProperty, null);
                _progressTrack.Visibility = Visibility.Collapsed;
            }
        }

        private void ApplyQuickPreset(int mode)
        {
            if (_busy) return;
            foreach (var cat in _categories)
            {
                CheckBox cb;
                if (!_checks.TryGetValue(cat.Id, out cb)) continue;
                if (mode == 0) cb.IsChecked = cat.DefaultEnabled;
                else if (mode == 1) cb.IsChecked = cat.DefaultEnabled || cat.IsVirtualRecycleBin;
                else if (mode == 2) cb.IsChecked = true;
                else cb.IsChecked = false;
            }
            UpdateSelectedSummary();
        }

        private async void StartScanAsync()
        {
            if (_busy) return;
            _busy = true;
            _cleanBtn.IsEnabled = false;
            _rescanBtn.IsEnabled = false;
            _cleanBtn.Content = L.T("Memindai...", "Scanning...");
            _heroSizeTb.Text = "...";
            _heroSizeTb.Foreground = Theme.Accent;
            _heroMetaTb.Text = L.T("Memindai folder...", "Scanning folders...");
            SetProgressActive(true);

            try
            {
                _categories = await JunkCleaner.ScanAllAsync();
                RenderCategories(false);
            }
            catch (Exception ex)
            {
                _heroSizeTb.Text = L.T("Gagal", "Error");
                _heroSizeTb.Foreground = AuraTheme.BrushFromHex("#F87171");
                _statusTb.Text = L.T("Gagal memindai: ", "Scan failed: ") + ex.Message;
            }
            finally
            {
                SetProgressActive(false);
                _busy = false;
                _rescanBtn.IsEnabled = true;
                UpdateSelectedSummary();
            }
        }

        private void RenderCategories(bool scanningPlaceholder)
        {
            var prevChecked = new Dictionary<string, bool>();
            foreach (var kv in _checks)
                prevChecked[kv.Key] = kv.Value.IsChecked == true;
            _checks.Clear();
            _catListPanel.Children.Clear();

            long maxCatBytes = 1;
            if (!scanningPlaceholder)
            {
                foreach (var c in _categories)
                    if (c.ScannedBytes > maxCatBytes) maxCatBytes = c.ScannedBytes;
            }

            var safeCats = _categories.Where(c => !c.IsOptional).ToList();
            var optCats = _categories.Where(c => c.IsOptional).ToList();

            AddGroupHeader(L.T("PEMBERSIHAN AMAN (TANPA ADMIN)", "SAFE QUICK CLEAN (NO ADMIN)"), Theme.Accent, false);
            foreach (var cat in safeCats)
                _catListPanel.Children.Add(BuildCategoryCard(cat, prevChecked, scanningPlaceholder, maxCatBytes));

            if (optCats.Count > 0)
            {
                AddGroupHeader(L.T("OPSIONAL & LANJUTAN", "OPTIONAL & ADVANCED"), Theme.TextSecondary, true);
                foreach (var cat in optCats)
                    _catListPanel.Children.Add(BuildCategoryCard(cat, prevChecked, scanningPlaceholder, maxCatBytes));
            }

            if (!scanningPlaceholder) UpdateSelectedSummary();
        }

        private void AddGroupHeader(string text, Brush color, bool addTopMargin)
        {
            var tb = UiHelpers.CreateText(text, 9.6, color, FontWeights.Bold);
            tb.Margin = new Thickness(3, addTopMargin ? 7 : 1, 0, 4);
            _catListPanel.Children.Add(tb);
        }

        private Border BuildCategoryCard(JunkCategoryInfo cat, Dictionary<string, bool> prevChecked, bool scanningPlaceholder, long maxCatBytes)
        {
            bool isChecked = prevChecked.ContainsKey(cat.Id) ? prevChecked[cat.Id] : cat.DefaultEnabled;

            var cardBody = new StackPanel();
            var row = new DockPanel();

            string sizeStr = scanningPlaceholder
                ? "..."
                : (cat.NeedsElevationToScan
                    ? "Admin"
                    : (cat.ScannedFiles > 0 ? JunkCleaner.FormatSize(cat.ScannedBytes) : L.T("Bersih", "Clean")));

            Brush sizeBrush = Theme.TextSecondary;
            if (!scanningPlaceholder)
            {
                if (cat.NeedsElevationToScan) sizeBrush = Theme.Accent;
                else if (cat.ScannedBytes >= 250L * 1024 * 1024) sizeBrush = AuraTheme.BrushFromHex("#F87171");
                else if (cat.ScannedBytes >= 50L * 1024 * 1024) sizeBrush = AuraTheme.BrushFromHex("#FBBF24");
                else if (cat.ScannedFiles == 0) sizeBrush = AuraTheme.BrushFromHex("#34D399");
            }

            var sizeTb = UiHelpers.CreateText(sizeStr, 11, sizeBrush, FontWeights.SemiBold);
            sizeTb.VerticalAlignment = VerticalAlignment.Center;
            sizeTb.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(sizeTb, Dock.Right);
            row.Children.Add(sizeTb);

            var cb = new CheckBox
            {
                IsChecked = isChecked,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)
            };
            cb.Checked += (s, e) => UpdateSelectedSummary();
            cb.Unchecked += (s, e) => UpdateSelectedSummary();
            _checks[cat.Id] = cb;
            DockPanel.SetDock(cb, Dock.Left);
            row.Children.Add(cb);

            var txtStack = new StackPanel();
            var titleRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            titleRow.Children.Add(UiHelpers.CreateText(cat.Name, 11.4, Theme.TextPrimary, FontWeights.SemiBold));
            if (cat.RequiresAdmin)
            {
                titleRow.Children.Add(new Border
                {
                    Background = Theme.AccentSoft,
                    CornerRadius = new CornerRadius(5),
                    Padding = new Thickness(5, 0.5, 5, 1),
                    Margin = new Thickness(6, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = UiHelpers.CreateText("UAC", 8.8, Theme.Accent, FontWeights.Bold)
                });
            }
            txtStack.Children.Add(titleRow);

            string sub = (scanningPlaceholder || cat.NeedsElevationToScan)
                ? cat.Description
                : (cat.ScannedFiles > 0 ? (cat.ScannedFiles + (L.IsEn ? " items · " : " item · ") + cat.Description) : cat.Description);
            var subTb = UiHelpers.CreateText(sub, 9.7, Theme.TextSecondary);
            subTb.TextTrimming = TextTrimming.CharacterEllipsis;
            txtStack.Children.Add(subTb);
            row.Children.Add(txtStack);
            cardBody.Children.Add(row);

            // Subtle size-impact bar when category has reclaimable files
            if (!scanningPlaceholder && !cat.NeedsElevationToScan && cat.ScannedBytes > 0)
            {
                double ratio = Math.Max(0.04, Math.Min(1.0, (double)cat.ScannedBytes / maxCatBytes));
                var impactTrack = new Border
                {
                    Height = 2.5,
                    CornerRadius = new CornerRadius(1.5),
                    Background = Theme.Separator,
                    Margin = new Thickness(24, 5, 0, 0),
                    ClipToBounds = true
                };
                impactTrack.Child = new Border
                {
                    Height = 2.5,
                    CornerRadius = new CornerRadius(1.5),
                    Background = sizeBrush == Theme.TextSecondary ? Theme.Accent : sizeBrush,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Width = Math.Round(ratio * 288.0)
                };
                cardBody.Children.Add(impactTrack);
            }

            var card = new Border
            {
                Background = Theme.PillBg,
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(9, 7, 10, 7),
                Margin = new Thickness(0, 0, 0, 5),
                Cursor = Cursors.Hand,
                Child = cardBody
            };
            card.MouseEnter += (s, e) => card.Background = Theme.PillHoverBg;
            card.MouseLeave += (s, e) => card.Background = Theme.PillBg;
            card.MouseLeftButtonUp += (s, e) =>
            {
                if (e.OriginalSource is CheckBox) return;
                cb.IsChecked = !(cb.IsChecked == true);
            };
            return card;
        }

        private void UpdateSelectedSummary()
        {
            if (_busy) return;
            long bytes = 0;
            int files = 0;
            int selectedCount = 0;
            int adminSelected = 0;
            foreach (var cat in _categories)
            {
                CheckBox cb;
                if (_checks.TryGetValue(cat.Id, out cb) && cb.IsChecked == true)
                {
                    selectedCount++;
                    bytes += cat.ScannedBytes;
                    files += cat.ScannedFiles;
                    if (cat.RequiresAdmin || cat.NeedsElevationToScan) adminSelected++;
                }
            }

            bool hasWork = bytes > 0 || files > 0 || adminSelected > 0;
            if (selectedCount == 0)
            {
                _heroSizeTb.Text = "0 B";
                _heroSizeTb.Foreground = Theme.TextSecondary;
                _heroMetaTb.Text = L.T("Tidak ada yang dipilih", "Nothing selected");
                _cleanBtn.Content = L.T("Pilih Kategori Dulu", "Select a Category");
                _cleanBtn.IsEnabled = false;
                return;
            }

            if (!hasWork)
            {
                _heroSizeTb.Text = L.T("Bersih", "Clean");
                _heroSizeTb.Foreground = AuraTheme.BrushFromHex("#34D399");
                _heroMetaTb.Text = L.T("0 file siap hapus", "0 files to clean");
                _cleanBtn.Content = L.T("✓ Sudah Bersih", "✓ Already Clean");
                _cleanBtn.IsEnabled = false;
                return;
            }

            string sizeFmt = JunkCleaner.FormatSize(bytes);
            _heroSizeTb.Text = bytes > 0 ? sizeFmt : L.T("Siap (Admin)", "Ready (Admin)");
            _heroSizeTb.Foreground = bytes >= 250L * 1024 * 1024 ? AuraTheme.BrushFromHex("#F87171")
                                   : bytes >= 50L * 1024 * 1024 ? AuraTheme.BrushFromHex("#FBBF24")
                                   : Theme.Accent;

            string adminSuffix = adminSelected > 0 ? (" · +" + adminSelected + " Admin") : "";
            _heroMetaTb.Text = files + (L.IsEn ? " files" : " file") + adminSuffix;
            _cleanBtn.Content = adminSelected > 0
                ? (bytes > 0 ? L.Format("Hapus {0} (Admin)", "Clean {0} (Admin)", sizeFmt) : L.T("Bersihkan (Admin UAC)", "Clean (Admin UAC)"))
                : L.Format("Hapus {0} Sekarang", "Clean {0} Now", sizeFmt);
            _cleanBtn.IsEnabled = true;
        }

        private async void RunCleanAsync()
        {
            if (_busy) return;
            var ids = new List<string>();
            foreach (var kv in _checks)
            {
                if (kv.Value.IsChecked == true) ids.Add(kv.Key);
            }
            if (ids.Count == 0)
            {
                _statusTb.Text = L.T("Pilih minimal satu kategori terlebih dahulu.", "Select at least one category first.");
                return;
            }

            _busy = true;
            SuspendAutoClose = true;
            _cleanBtn.IsEnabled = false;
            _rescanBtn.IsEnabled = false;
            _cleanBtn.Content = L.T("Membersihkan...", "Cleaning...");
            _heroMetaTb.Text = L.T("Menghapus permanen...", "Cleaning permanently...");
            _heroSizeTb.Foreground = Theme.Accent;
            SetProgressActive(true);

            bool cleanSucceeded = false;
            try
            {
                var res = await JunkCleaner.CleanCategoriesAsync(ids, true);
                string freed = JunkCleaner.FormatSize(res.DeletedBytes);
                string note = res.SkippedInUse > 0
                    ? L.Format("{0} file sedang dipakai aplikasi dilewati dengan aman.", "{0} files in use by running apps were safely skipped.", res.SkippedInUse)
                    : L.T("Semua sampah terpilih berhasil dibersihkan.", "All selected junk items were cleanly removed.");
                if (res.ElevationCancelled)
                    note += L.T(" (Izin Admin dibatalkan — folder Admin dilewati)", " (Admin prompt cancelled — Admin folders skipped)");
                _statusTb.Text = note;

                if (_onToast != null)
                    _onToast("✓ " + freed + L.T(" sampah dibersihkan (", " junk cleaned (") + res.DeletedFiles + (L.IsEn ? " files)" : " file)"));
                if (_onCleaned != null)
                    _onCleaned();

                _categories = await JunkCleaner.ScanAllAsync();
                RenderCategories(false);
                _busy = false;
                UpdateSelectedSummary();
                _heroSizeTb.Foreground = AuraTheme.BrushFromHex("#34D399");
                _heroSizeTb.Text = "✓ " + freed;
                _heroMetaTb.Text = L.Format("Selesai · {0} file dihapus", "Done · {0} files removed", res.DeletedFiles);
                cleanSucceeded = true;
            }
            catch (Exception ex)
            {
                _heroSizeTb.Foreground = AuraTheme.BrushFromHex("#F87171");
                _heroSizeTb.Text = L.T("Gagal", "Failed");
                _statusTb.Text = L.T("Gagal membersihkan: ", "Cleanup failed: ") + ex.Message;
            }
            finally
            {
                SetProgressActive(false);
                _busy = false;
                _rescanBtn.IsEnabled = true;
                SuspendAutoClose = false;
                if (!cleanSucceeded) UpdateSelectedSummary();
                try { Activate(); } catch { }
            }
        }
    }
}
