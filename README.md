# ZarkaShell — by Zarka Studio

[![Latest Release](https://img.shields.io/github/v/release/zarka-studio/ZarkShell?label=release&color=2563EB)](https://github.com/zarka-studio/ZarkShell/releases/latest)
[![License: MIT](https://img.shields.io/badge/license-MIT-10B981)](LICENSE)
[![Platform](https://img.shields.io/badge/platform-Windows%2010%20%2F%2011%20x64-0EA5E9)](#persyaratan-sistem)
[![Runtime](https://img.shields.io/badge/.NET%20Framework-4.x-64748B)](#persyaratan-sistem)

**ZarkaShell** adalah *desktop shell* ringan, modern, dan tanpa dependensi eksternal untuk **Windows 10 & Windows 11 (x64)** — menggabungkan **Floating Taskbar Multi-Monitor** elegan, **Interactive Wallpaper Dashboard**, **Pembersih Sampah Permanen 1-Klik**, dan **Theme & Wallpaper Studio** dalam satu aplikasi native (`~625 KB`, RAM aktif rata-rata `~20–65 MB`, CPU idle `< 1%`).

---

## Fitur Utama

### 1. Multi-Style Theme Engine (8 Gaya Kaca & Non-Kaca)
- **Glass (Kaca):** `Dark Glass`, `Liquid Clear` (refraksi optik real-time), `Light Glass`
- **Solid Matte & Developer (0% Blur GPU):** `OLED Pitch`, `Warm Paper`, `Catppuccin Mocha`, `Nord Frost`, `Cyber Neon`
- **Studio Tema & Wallpaper (1-Klik):** 6 preset wallpaper adaptif sesuai resolusi layar aktual mulus anti-banding (*Obsidian Glass, Soft Mist Glass, OLED Pitch, Warm Paper, Catppuccin, Nord Frost*), **4 koleksi gambar pemandangan HD** (*Senja Pegunungan, Aurora Malam, Sakura Pagi, Neon Horizon*), **Pilih Gambar Sendiri**, serta **Penyesuaian Layar Wallpaper** (`Penuh / Fill`, `Pas Utuh / Fit`, `Rentang / Stretch`, `Tengah / Center`) — langsung menyelaraskan **semua Virtual Desktop Windows 11 + Lock Screen + Bar + Dashboard**.
- **HUD Transparan & Intip Gambar:** Atur transparansi kartu HUD secara live (`5%–95%`, preset cepat `Bening` / `Seimbang` / `Solid`) plus tombol **ikon mata** di HUD untuk menyamarkan kartu sementara agar gambar wallpaper terlihat utuh tanpa mengubah posisi widget.
- **Auto Tema Siang / Malam** (opsional 06:00 & 18:00).

### 2. Floating Taskbar Multi-Monitor & Power Controls
- **Dukungan Multi-Monitor & DPI Campuran (`PerMonitorV2`):** Tampilkan Floating Bar di **Semua Monitor**, **Monitor Utama**, **Ikuti Kursor**, atau **Layar Spesifik**, lengkap dengan opsi **Filter Jendela per Monitor**, Fullscreen Auto-Hide per layar, Smart Dodge per layar, dan Command Palette (`Alt + Space`) yang terbuka di layar kursor aktif.
- **60 FPS Spring Wave Dock** dengan **Multi-Window Live Preview 60 FPS** (GPU DWM `DwmRegisterThumbnail`), termasuk menampilkan isi jendela yang sedang di-minimize seperti taskbar bawaan Windows.
- **Volume Mixer Per-Aplikasi** (WASAPI `IAudioSessionManager2`) langsung dari bar.
- **Drag-and-Drop Pin:** Seret file `.exe` atau `.lnk` langsung ke atas bar untuk menyematkan aplikasi.
- **Smart Dodge Mode:** Otomatis mundur saat tertutup jendela maksimal & muncul kembali saat kursor menyentuh tepi layar.
- **Tahan Game Fullscreen & `Win + D`:** Otomatis bersembunyi saat bermain game fullscreen dan tetap tampil sempurna di atas desktop saat menekan `Win + D`.
- **Smart Battery Guardian:** Pengingat otomatis saat baterai ≤ 20% dan saat baru mencapai 100%.
- **Auto-Updater & Notifikasi Pembaruan GitHub Releases:** Cek rilis otomatis di latar belakang (saat startup & tiap 4 jam), tombol badge **`Update vX.Y.Z`** persisten di taskbar, popup **Pembaruan Tersedia** lengkap dengan catatan rilis & progress bar 1-klik, notifikasi balon Windows System Tray, serta verifikasi wajib **SHA-256** untuk mode Installer (`--silent`) & Portabel.

### 3. Interactive Wallpaper Dashboard (3 Halaman + Control Deck + Shortcuts)
- **Halaman Home:** Jam digital besar, Cuaca live + prakiraan 3 hari, **Jadwal Sholat 5 Waktu (Kemenag RI)** + pengingat masuk waktu, **Kartu Musik SMTC** (sampul album, latar blur, seek bar interaktif, equalizer live, pindah sesi audio), serta 4 grafik sparkline (`CPU`, `RAM`, `NETWORK`, `STORAGE`).
- **Halaman Planner:** Agenda harian (*Quick-Add*), **Focus Timer / Pomodoro**, dan **Catatan Cepat (Scratchpad)** tersimpan otomatis.
- **Halaman System & Performance Monitor:** Telemetri lengkap **CPU, GPU, Suhu (bila sensor tersedia), RAM, Network, Storage, & estimasi sisa baterai**, tombol **Optimalkan RAM 1-Klik**, serta **Pembersih Sampah Permanen 1-Klik (`JunkCleaner`)** untuk menghapus `%TEMP%`, `Windows\Temp`, `Prefetch`, `CrashDumps`/WER, cache GPU/Explorer, `SoftwareDistribution\Download`, `Recent`, hingga mengosongkan `Recycle Bin` langsung tanpa lewat Recycle Bin (dengan dukungan elevasi UAC bila diperlukan).
- **File Shelf & Clipboard Terenkripsi DPAPI:** Rak transit drag-and-drop file lintas folder/aplikasi, serta riwayat clipboard teks & gambar dengan fitur cari, pin, dan enkripsi lokal Windows DPAPI.
- **Pengingat Bahasa Alami:** Ketik `tugas kirim laporan jam 15:30` di `Alt+Space` untuk menjadwalkan pengingat otomatis.
- **Control Deck (Sisi Kanan):** 6 tombol cepat yang bisa dikustomisasi klik kanan (`.exe`, Folder, URL, atau aksi sistem seperti *Bersihkan Sampah* + 8 warna aksen).
- **Rak `SHORTCUTS` (Bawah):** Sinkronisasi otomatis ikon Desktop tanpa panah biru **termasuk akses Recycle Bin** (klik untuk buka / klik kanan untuk kosongkan) + menu aplikasi (*Buka, Admin, Pin ke Dock, Explorer*).

### 4. Command Palette (`Alt + Space`)
Tekan **`Alt + Space`** dari aplikasi mana saja untuk:
- Cari & jalankan aplikasi/file, pindah jendela aktif, kalkulator (`12*8.5`), konversi kurs (`100 usd to idr`), jam dunia (`time in tokyo`).
- Perintah instan: `sampah` / `temp` / `prefetch` (pembersih sampah permanen), `ram`, `sholat`, `mixer`, `catppuccin`, `warm paper`, `nord`, `cyber neon`, `wallpaper fill` / `fit` / `stretch` / `center`, `dodge`, `catatan <isi>`, `tugas <isi>`, `volume 50`, `kecerahan 70`.

---

## Unduh & Instalasi

> **Paling Mudah (Tanpa Coding / Tanpa CMD):** Langsung unduh file siap pakai di halaman **[Releases](https://github.com/zarka-studio/ZarkShell/releases)**.

### Opsi A — Installer Resmi (Disarankan)
1. Buka halaman **[Releases](https://github.com/zarka-studio/ZarkShell/releases)** dan unduh **`ZarkaShell-Setup-v1.3.0-x64.exe`**.
2. Jalankan file installer (tidak perlu hak Administrator / UAC).
3. Selesai! ZarkaShell terpasang rapi di `%LOCALAPPDATA%\Zarka Studio\ZarkaShell`, muncul di folder **Start Menu → Zarka Studio**, terdaftar di **Windows Settings → Installed Apps**, lengkap dengan opsi **Uninstall** bersih.

### Opsi B — Versi Portabel (Tanpa Instalasi)
1. Unduh **`ZarkaShell-v1.3.0-Portable-x64.zip`** dari halaman **[Releases](https://github.com/zarka-studio/ZarkShell/releases)**.
2. Ekstrak ke folder mana saja, lalu jalankan **`ZarkaShell.exe`**.

> **Catatan Windows SmartScreen:** Karena aplikasi indie open-source ini belum menggunakan sertifikat *code-signing* berbayar, Windows SmartScreen mungkin menampilkan peringatan *"Windows protected your PC"* pada klik pertama. Klik **More info → Run anyway** (atau verifikasi hash melalui `SHA256SUMS.txt` / kompilasi langsung dari source di bawah).

---

## Persyaratan Sistem
- **OS:** Windows 10 (1903+) atau Windows 11 (64-bit / x64)
- **Runtime:** .NET Framework 4.x (sudah terpasang bawaan di setiap Windows 10/11 — tanpa unduhan tambahan)
- **RAM:** ~20–65 MB (termasuk Wallpaper HUD & Glass Backdrop)

---

## Keamanan & Privasi
- Berjalan strictly sebagai **user biasa (`LeastPrivilege`)**, tanpa port terbuka, tanpa telemetri/analitik.
- Filter privasi clipboard otomatis menghormati format Password Manager (`ExcludeClipboardContentFromMonitorProcessing` & `CanIncludeInClipboardHistory`) sehingga password tidak pernah tercatat di riwayat.
- Konfigurasi disimpan secara atomik di `%APPDATA%\ZarkaShell\config.json` (mendukung Ekspor/Impor `.json` tervalidasi).
- Komunikasi cuaca & jadwal sholat menggunakan **HTTPS + TLS 1.2** dengan timeout 8 detik.

---

## Build dari Source Code (Opsional untuk Developer)
Tidak perlu Visual Studio — cukup memakai `csc.exe` bawaan Windows.

**1. Unduh source code dulu** (lewat tombol hijau **Code → Download ZIP** lalu ekstrak, atau lewat Git):

```bat
git clone https://github.com/zarka-studio/ZarkShell.git
cd ZarkShell
```

**2. Compile `ZarkaShell.exe` saja** (hasil di folder `dist\ZarkaShell.exe`):

```bat
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

**3. Atau build paket rilis lengkap** (Installer EXE + Portable ZIP + `SHA256SUMS.txt` di folder `release\`):

```bat
powershell -ExecutionPolicy Bypass -File .\package.ps1
```

---

## Lisensi
Dirilis di bawah lisensi **MIT** — © 2026 **Zarka Studio**.
