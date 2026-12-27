# ZarkaShell — by Zarka Studio

[![Latest Release](https://img.shields.io/github/v/release/zarka-studio/ZarkShell?label=release&color=2563EB)](https://github.com/zarka-studio/ZarkShell/releases/latest)
[![License: MIT](https://img.shields.io/badge/license-MIT-10B981)](LICENSE)
[![Platform](https://img.shields.io/badge/platform-Windows%2010%20%2F%2011%20x64-0EA5E9)](#system-requirements)
[![Runtime](https://img.shields.io/badge/.NET%20Framework-4.x-64748B)](#system-requirements)

**ZarkaShell** is a lightweight, zero-dependency desktop shell for **Windows 10 & Windows 11 (x64)** — combining a **Multi-Monitor Floating Taskbar**, an **Adaptive Wallpaper Dashboard (HUD)**, **Live Dynamic Card Frames**, an **Artistic Theme & Wallpaper Studio**, and an instant **Command Palette (`Alt + Space`)** in a single native executable (`~730 KB`, `< 1%` idle CPU).

Built-in **English (default) & Bahasa Indonesia** live language switching across the entire interface.

---

## Key Features

### 1. Multi-Monitor Floating Taskbar & Dock
- **Multi-Monitor & Mixed-DPI (`PerMonitorV2`):** Display the floating taskbar on **All Displays**, **Primary Only**, **Follow Cursor**, or a **Specific Display**, with optional **Per-Monitor Window Filter**, fullscreen auto-hide, and per-display Smart Dodge.
- **Drag-and-Drop Dock Reordering & Pinning:** Drag pinned icons horizontally to reorder them live, or drop `.exe`/`.lnk` files onto the bar to pin new apps.
- **Smart Width Compaction:** Automatically keeps icons, dividers, and system pills aligned without clipping on smaller screens or high-DPI (`150%`) setups.
- **60 FPS Live Window Previews:** GPU-accelerated DWM thumbnails (`DwmRegisterThumbnail`) including minimized window previews, plus quick window snap (`Snap Left`, `Snap Right`, `Focus Center`).
- **Per-App Volume Mixer (WASAPI):** Adjust Master and per-application volumes directly from the taskbar.
- **Event-Driven Shell Hook & Smart Automation:** Native `SetWinEventHook` foreground tracking, automatic **Battery Saver** & **Gaming Mode** when fullscreen, and **Smart Battery Guardian** alerts.

### 2. Adaptive Wallpaper Dashboard (HUD)
- **Zero-Clipping Responsive Layout:** Scales cleanly across standard, ultrawide, and high-DPI laptop screens with **HUD Scale Presets** (`Small 85%` / `Medium 100%` / `Large 112%`) and 4 layout presets (`Full`, `Minimal`, `Work`, `Monitor`).
- **Home Page:** Hero digital clock, live weather + 3-day forecast, **SMTC Media Card** (album art, blurred backdrop, interactive seek bar, equalizer, multi-session switcher), optional **Prayer Times** (auto-enabled in Indonesia region, toggleable in Settings), and **Modular Stat Cards** (`CPU`, `RAM`, `Network`, `Storage` — toggle each card individually).
- **Planner Page:** Daily tasks with natural-language reminders (`todo send report at 15:30`), **Focus Timer / Pomodoro**, and auto-saving **Quick Notes (Scratchpad)**.
- **System Page:** Live CPU, GPU, thermal sensor (when available), RAM, network throughput, disk usage, battery estimate, 1-click **RAM Optimizer** (with before/after stats), **Safe-First Junk Cleaner**, and quick access to Task Manager.
- **Control Deck & Shortcuts Shelf:** 6 customizable right-rail action tiles (apps, folders, `https://` URLs, or system actions) + auto-synced Desktop Shortcuts shelf (including Recycle Bin) with horizontal scroll controls.
- **Peek Wallpaper Toggle:** One-click eye button fades HUD cards temporarily so you can admire your wallpaper unobstructed.

### 3. Curated Theme Studio, Live Dynamic Frames & Artistic Wallpapers
- **4 Curated Signature Themes:** **Liquid Glass** (auto-adaptive light/dark), **Obsidian Matte**, **Warm Paper**, and **Cyber Neon**.
- **Live Dynamic Card Frames:** Real-time vector overlays (`None`, `Ornamental Gold`, `Cyber HUD`, `Minimal Glow`) that adapt seamlessly to HUD cards, Navigation Pill, Shortcuts Shelf, and Taskbar.
- **HUD-Aware Artistic Wallpaper Studio:** 5 resolution-matched scenic artworks (**Senja Nusantara**, **Crimson Ridge**, **Arctic Aurora**, **Kyoto Dawn**, **Neon Horizon**) composed for crisp HUD contrast, plus custom image picker, wallpaper fit modes (`Fill`, `Fit`, `Stretch`, `Center`), and live HUD card opacity (`5%–95%`).
- **Optional Auto Day/Night Theme** switching at 06:00 & 18:00.

### 4. Productivity Utilities & Command Palette (`Alt + Space`)
- **Command Palette (`Alt + Space`):** Launch apps, switch open windows, search Desktop/Documents/Downloads files, calculate math (`12*8.5`), convert units (`30 c to f`, `10 km to miles`, `5 kg to lb`), check world time (`time in tokyo`), add notes/tasks, and control dock/theme/language settings (`english`, `indonesia`, `volume 50`, `mixer`, `dodge`).
- **DPAPI-Encrypted Clipboard History:** Stores text and bounded image history locally using Windows CurrentUser DPAPI, with search, pin, and automatic password-manager exclusion.
- **File Shelf:** Temporary drag-and-drop holding tray for moving files across folders and apps.
- **SHA-256 Verified Auto-Updater:** Checks GitHub Releases in the background, previews release notes, and verifies mandatory `SHA256SUMS.txt` checksums before updating (supports both Installed `--silent` and Portable modes).

---

## Download & Installation

> **Easiest way:** Download the ready-to-run build from **[GitHub Releases](https://github.com/zarka-studio/ZarkShell/releases)**.

### Option A — Official Installer (Recommended)
1. Download **`ZarkaShell-Setup-v1.3.0-x64.exe`** from **[Releases](https://github.com/zarka-studio/ZarkShell/releases)**.
2. Run the installer (no Administrator / UAC prompt required).
3. Installs cleanly to `%LOCALAPPDATA%\Zarka Studio\ZarkaShell`, adds Start Menu shortcuts, registers in **Windows Settings → Installed Apps**, and restores the native Windows taskbar cleanly if uninstalled.

### Option B — Portable Build (No Installation)
1. Download **`ZarkaShell-v1.3.0-Portable-x64.zip`** from **[Releases](https://github.com/zarka-studio/ZarkShell/releases)**.
2. Extract anywhere and run **`ZarkaShell.exe`**.

> **Windows SmartScreen Note:** Because this open-source app is not signed with a paid EV certificate, Windows SmartScreen may show *"Windows protected your PC"* on first launch. Click **More info → Run anyway**, or verify the file hash against `SHA256SUMS.txt`, or compile directly from source below.

---

## System Requirements
- **OS:** Windows 10 (1903+) or Windows 11 (64-bit / x64)
- **Runtime:** .NET Framework 4.x (pre-installed on Windows 10 & 11 — no extra downloads)
- **Footprint:** ~730 KB binary, ~60 MB working set, `< 1%` idle CPU

---

## Security & Privacy
- Runs strictly as a standard user (`asInvoker` / `LeastPrivilege`) — no admin elevation, no open listening ports, no telemetry.
- Clipboard history respects Windows Password Manager privacy flags (`ExcludeClipboardContentFromMonitorProcessing` & `CanIncludeInClipboardHistory`) so passwords are never recorded.
- Configuration is written atomically to `%APPDATA%\ZarkaShell\config.json` with automatic recovery (`config.lastgood.json`) and strict validation on `.json` backup imports (blocks UNC paths, insecure `http://`, and risky script targets).
- Weather and optional prayer-time lookups use **HTTPS + TLS 1.2** with an 8-second timeout.

---

## Build & Test from Source
No Visual Studio required — uses the built-in Windows `csc.exe` compiler.

```bat
git clone https://github.com/zarka-studio/ZarkShell.git
cd ZarkShell
```

- **Build `dist\ZarkaShell.exe`:**
  ```bat
  powershell -ExecutionPolicy Bypass -File .\build.ps1
  ```
- **Run Self-Test Suite & Localization Lint (117 isolated unit & HUD layout tests):**
  ```bat
  powershell -ExecutionPolicy Bypass -File .\tests\run_tests.ps1
  ```
- **Build Full Release Package (tests + Installer EXE + Portable ZIP + `SHA256SUMS.txt`):**
  ```bat
  powershell -ExecutionPolicy Bypass -File .\package.ps1
  ```

---

## License
Released under the **MIT License** — © 2026 **Zarka Studio**.
