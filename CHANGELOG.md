# Changelog — ZarkaShell by Zarka Studio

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
