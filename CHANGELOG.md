# Changelog — ZarkaShell by Zarka Studio

## v1.4.1 (2026-12-26)
Upgrade-safe language migration and automated localization regression guard.

### Fixes & Quality Gates
- **Smooth Language Migration on Upgrade:** Legacy pre-v1.4.0 configs without a `Language` key automatically preserve Bahasa Indonesia (`id`) on upgrade instead of abruptly switching to English, while fresh installations follow the Windows display language (`id-ID` → Indonesian, others → English).
- **Automated Localization Lint (`tests/check_localization.ps1`):** Added a static UI string check integrated into `tests/run_tests.ps1` and GitHub Actions CI to prevent untranslated UI strings from slipping into future releases.

## v1.4.0 (2026-12-26)
Major UX clarity, layout precision, bilingual localization (English default + Bahasa Indonesia), modular customization, and streamlined focus as a pure desktop shell.

### Layout, Clarity & Flexibility
- **Zero-Clipping Adaptive HUD:** Fixed vertical font overhang clipping on `1920×1080 @ 150% DPI` screens using `LineStackingStrategy.BlockLineHeight`, added readable contrast floor, frosted navigation pill capsule, Control Deck tile max-height cap, and horizontal `‹ / ›` scroll controls on the Shortcuts shelf.
- **Taskbar Polish & Drag-and-Drop Reorder:** Added smart width compaction, symmetric right-zone capsule sizing (`MinWidth = 28` for `100%` CPU/RAM readouts), and live horizontal drag-and-drop reordering for pinned dock apps.
- **HUD Scale Presets & Modular Stat Cards:** Added `Small (85%)` / `Medium (100%)` / `Large (112%)` HUD scale presets plus individual toggles for `CPU`, `RAM`, `Network`, and `Storage` stat cards in Settings and the HUD Customize menu.
- **Bilingual Localization (English Default + Bahasa Indonesia):** Full live language switching across HUD, Taskbar, System Tray, Settings, all Flyouts, and Command Palette (`english` / `indonesia`), with automatic mapping of weather conditions, prayer names, and built-in Control Deck labels.

### Streamlining, Stability & Release Hygiene
- **Focused Desktop Shell Footprint:** Removed out-of-scope system booster utilities (`JunkCleaner`, system-wide `OptimizeSystemRamMB`, and static offline currency rates) to eliminate UAC/antivirus false positives and reduce binary size (`~655 KB`).
- **Runtime Hygiene & Smart Defaults:** Added clean `error.log` rotation (`error.log.old` at 256 KB), bounded clipboard image history (`MaxUnpinnedImages = 5`, max `800 KB`/image), explicit `asInvoker` execution level in `app.manifest`, region-aware first-run default for Prayer Times, and full `%APPDATA%` isolation for the self-test suite.
- **Installer & CI:** Updated `ZarkaShellSetup` installer to v1.4.0 (English UI), integrated self-tests into `package.ps1`, and added GitHub Actions CI (`.github/workflows/ci.yml`).

## v1.3.0 (2026-12-24)
Upgrade menyeluruh pada **Floating Taskbar Multi-Monitor**, **Wallpaper Widget Responsif**, optimasi performa *event-driven*, monitor sistem, otomatisasi cerdas, serta keamanan & pemulihan konfigurasi.

### Taskbar & Performa Event-Driven
- **Floating Taskbar Multi-Monitor (`MonitorManager` & `SecondaryBarWindow`):** Mendukung mode **Semua Monitor**, **Monitor Utama**, **Ikuti Kursor**, atau **Layar Spesifik** dengan `Filter Jendela per Monitor`, DPI campuran `PerMonitorV2`, penanganan taskbar sekunder & `Smart Dodge` per layar.
- **Event-Driven Shell Hook (`SetWinEventHook`):** Hook Win32 native (`EVENT_SYSTEM_FOREGROUND` & `EVENT_SYSTEM_MINIMIZESTART/END`) dengan *coalescing* `60 ms` agar sorotan aplikasi aktif di Dock dan deteksi fullscreen bereaksi instan tanpa membebani CPU saat idle (`UnhookWinEvent` bersih saat keluar).
- **Taskbar Polish & Quick Window Snap:** Ukuran tombol kapsul seragam (`26×26`), spasi tepi bar seimbang, dot indikator **File Shelf**, simetri kapsul jam dengan cache string, indikator bar aplikasi aktif `14 px`, serta menu klik kanan **`Tempel Kiri (50%)`**, **`Tempel Kanan (50%)`**, dan **`Tengah Fokus (80%)`**.
- **File Shelf & Clipboard Terenkripsi DPAPI:** Rak transit drag-and-drop (`FileShelfFlyout` lengkap dengan jumlah item & `Salin Path`), serta riwayat clipboard teks & gambar DPAPI dengan kotak pencarian, `Enter` salin teratas, dan pin.

### Wallpaper Widget, Monitor Performa, Otomatisasi, & Keamanan
- **Wallpaper HUD Responsif & Hover Polish:** Penyesuaian otomatis lebar, tinggi panggung, jam hero, & posisi aman terhadap ukuran layar PC, DPI, dan taskbar Windows; efek hover lift halus pada kartu (`1.012×`) & tombol Play (`1.06×`), perbaikan klik kartu `STORAGE` ke halaman System (`Page 2`), 4 preset tata letak cepat (**Lengkap / Minimalis / Kerja / Monitor**), dan sakelar Control Deck / Rak Shortcuts.
- **Monitor Performa & Baterai Adaptif:** Pemantauan utilitas **GPU**, **sensor suhu CPU** (ACPI Thermal Zone bila tersedia), estimasi **sisa baterai**, pengingat waktu sholat & agenda berjadwal (`tugas ... jam HH:mm`), serta interval polling adaptif baterai (`2 dtk` di AC → `4 dtk` di baterai).
- **Smart Automation (`EvaluateSmartAutomation`):** Mode Hemat Baterai Otomatis, Mode Gaming Otomatis saat fullscreen, dan Jadwal Kerja Otomatis.
- **Keamanan, Pemulihan Config, & Pengujian (`tests/`):** Validasi & sanitasi `PinnedApps` serta `DesktopShortcuts` saat load & impor (memblokir UNC, `.ps1`, URL `http://`, & argumen script berisiko), cadangan otomatis `config.lastgood.json`, serta suite unit self-test (`tests\run_tests.ps1`).

## v1.2.0 (2026-12-20)
Pembersih sampah permanen 1-klik, penyesuaian wallpaper sesuai layar, perbaikan tata letak bar/flyout, dan peningkatan stabilitas sistem.

### Fitur & Perbaikan Baru
- **Pembersih Sampah Permanen 1-Klik (`JunkCleaner`):** Hapus langsung file di `%TEMP%`, `Windows\Temp`, `Prefetch`, `CrashDumps`/WER, cache GPU/Explorer, `SoftwareDistribution\Download`, opsional `Recent`, dan `Recycle Bin` tanpa melalui Recycle Bin (dengan dukungan elevasi UAC `--clean-admin` untuk folder terproteksi). Dapat diakses dari `Alt+Space`, `SystemStatsFlyout`, dan Desktop HUD.
- **Wallpaper Studio Adaptif Layar & Mode Penyesuaian (`WallpaperFitMode`):** Semua preset wallpaper Studio kini dirender mengikuti resolusi layar aktual (termasuk saat startup dan `DisplaySettingsChanged`), mendukung 4 mode tampilan (`Fill` / *Penuh*, `Fit` / *Pas Utuh*, `Stretch` / *Rentang*, `Center` / *Tengah*), serta menyelaraskan analisis kaca dan warna aksen pada DPI aktual.
- **Tata Letak Bar, Radius Konsentris, & Flyout Presisi:** Menyesuaikan tinggi dock (`44` DIP) dan margin agar kapsul bar tidak menimpa jendela maximize, menyamakan kelengkungan kapsul toggle terhadap tepi luar, dan menyelaraskan jangkar `GlassFlyoutBase`, `SystemStatsFlyout`, `JunkCleanerFlyout`, `HoverPreviewPopup`, serta `WindowPreviewPopup` untuk posisi bar atas maupun bawah.
- **Stabilitas, Keamanan, & HUD Responsif:**
  - Pemulihan error channel render WPF `DUCE.Channel.SyncFlush()` (`OutOfMemoryException`) di `Program.cs` dengan fallback `RenderMode.SoftwareOnly`.
  - Ukuran `DesktopWidgetWindow` kini responsif pada layar beresolusi kecil atau DPI tinggi.
  - Perbaikan struct P/Invoke `DWM_THUMBNAIL_PROPERTIES`, COM `IAudioEndpointVolume`, thread-safety cache, atomicity `ConfigManager`, fallback jadwal sholat, dan sinkronisasi shortcut/Task Scheduler pada silent upgrade `ZarkaShellSetup`.

## v1.1.0 (2026-12-14)
Pembaruan pengalaman preview jendela & notifikasi update yang jauh lebih informatif.

### Fitur & Perbaikan Baru
- **Live Preview Jendela Minimized (seperti Taskbar Bawaan Windows):** Hover preview di dock kini tetap mendaftarkan `DwmRegisterThumbnail` untuk jendela yang sedang di-minimize agar isi terakhir jendela langsung terlihat (dengan fallback otomatis hanya jika Windows DWM benar-benar tidak menyimpan cached surface).
- **Notifikasi Update Interaktif 4-Lapis:**
  - **Tombol Badge `Update vX.Y.Z` Persisten di Bar** + titik indikator di ikon Pengaturan yang tetap terlihat selama ada versi baru.
  - **Popup Kartu `Pembaruan ZarkaShell Tersedia!` (`UpdateAvailableFlyout`):** Menampilkan perubahan versi, catatan rilis dari GitHub, progress bar unduhan & verifikasi SHA-256, tombol **Update Sekarang (1-Klik)**, **Lihat di GitHub**, dan **Nanti Saja** (otomatis muncul sekali saat rilis baru terdeteksi tanpa mengganggu game fullscreen).
  - **Notifikasi System Tray Windows (Balloon Tip)** + menu klik kanan tray untuk cek/pasang pembaruan — klik notifikasi langsung membuka popup update.
  - **Timer Cek Berkala Tiap 4 Jam** di latar belakang (memperbaiki pengecekan yang sebelumnya hanya berjalan satu kali saat startup).

## v1.0.0 (2026-12-13)
Rilis publik perdana **ZarkaShell** oleh **Zarka Studio**.

### Fitur Utama
- **Multi-Style Theme Engine (8 Tema):** Dark Glass, Liquid Clear, Light Glass, OLED Pitch, Warm Paper, Catppuccin Mocha, Nord Frost, dan Cyber Neon.
- **Studio Tema & Wallpaper (1-Klik):** 6 preset wallpaper 1920×1080 minimalis + **4 koleksi gambar pemandangan HD** (*Senja Pegunungan, Aurora Malam, Sakura Pagi, Neon Horizon*) + dukungan gambar kustom (otomatis menyesuaikan HUD jadi bening) yang menyinkronkan seluruh Virtual Desktop Windows 11 dan Lock Screen.
- **Kejelasan Gambar di Balik HUD:** Slider live `Transparansi Kartu HUD` (`5%–95%`), 3 preset cepat (`Bening` / `Seimbang` / `Solid`), bayangan teks tajam untuk keterbacaan di atas foto, serta tombol 1-klik **Intip Wallpaper** (ikon mata) di Dashboard.
- **Interactive 3-Page Wallpaper Dashboard:** Home (Jam, Cuaca, Jadwal Sholat Kemenag RI 5 waktu, Kartu Musik SMTC + Seek + Equalizer, Sparklines), Planner (Agenda Quick-Add, Focus Timer, Catatan Cepat), dan System (Telemetri 2×2 + Optimalkan RAM 1-Klik).
- **Floating Taskbar Modern:** 60 FPS Spring Wave Dock, Multi-Window Live Preview 60 FPS (DWM), Volume Mixer Per-Aplikasi (WASAPI), Drag-and-Drop Pin, Smart Dodge, Battery Guardian, dan `Alt+Space` Command Palette.
- **Installer & Uninstaller Native (`ZarkaShell-Setup-v1.0.0-x64.exe`):** Instalasi per-user tanpa Admin, mode upgrade senyap (`--silent`), terdaftar resmi di Windows Installed Apps, Startup kilat (`ZarkaShell_InstantLogon`), serta paket Portabel ZIP + `SHA256SUMS.txt`.
- **Auto-Updater GitHub Releases:** Cek pembaruan otomatis tiap startup & 12 jam, tombol cek/update 1-klik di Pengaturan & `Alt+Space`, opsi auto-update di background, serta verifikasi wajib SHA-256 terhadap `SHA256SUMS.txt`.

### Stabilitas & Keamanan
- Persistensi Dashboard saat `Win + D` melalui owner desktop (`Progman`/`SHELLDLL_DefView`).
- WorkArea cerdas berbasis `SHAppBarMessage(ABM_GETSTATE)` untuk mencegah jendela aplikasi terpotong ganda.
- Filter privasi clipboard Password Manager, penulisan `config.json` atomik, validasi ketat impor backup `.json`, dan penghapusan interpolasi perintah PowerShell pada Lock Screen.
