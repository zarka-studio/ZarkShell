# Contributing to ZarkaShell

Thank you for helping improve **ZarkaShell** by **Zarka Studio**!

## Development Requirements

- Windows 10 / 11 (x64)
- .NET Framework 4.x (`C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`)
- PowerShell 5.1+

## Building Locally

1. Fork and clone the repository:
   ```powershell
   git clone https://github.com/zarka-studio/ZarkShell.git
   cd ZarkShell
   ```
2. Compile `dist\ZarkaShell.exe`:
   ```powershell
   powershell -ExecutionPolicy Bypass -File .\build.ps1
   ```
3. *(Optional)* Build installer and portable release artifacts into `release\`:
   ```powershell
   powershell -ExecutionPolicy Bypass -File .\package.ps1
   ```

## Coding Guidelines

- **C# 5 compatibility:** All code must compile cleanly under `csc.exe` v4.0.30319 (avoid C# 6+ features such as `?.`, `$""` string interpolation, `nameof`, or `out var`).
- **Per-Monitor DPI & UI positioning:** Keep Windows DPI scaling (`100%`–`150%+`) and both `Bottom` and `Top` bar positions in mind when modifying UI windows or flyouts.
- **Safety:** Do not add telemetry, hardcode secrets, or weaken SHA-256 verification / safe-target validation.

## Submitting Pull Requests

1. Create a focused branch (`feat/...` or `fix/...`).
2. Verify `.\build.ps1` completes without warnings or errors.
3. Describe the problem, your solution, and how you tested it using the PR template.
