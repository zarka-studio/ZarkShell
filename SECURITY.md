# Security Policy — ZarkaShell

## Supported Versions

Only the latest release line receives active security updates and bug fixes.

| Version | Supported |
| ------- | --------- |
| 1.2.x   | Yes       |
| 1.1.x   | Security fixes only |
| <= 1.0  | No        |

## Reporting a Vulnerability

If you discover a security vulnerability in ZarkaShell (such as command execution, updater verification bypass, unsafe file deletion, or privilege escalation):

1. **Do not** disclose exploit details in public Issues before a fix is available.
2. Open a **Private Vulnerability Report** via the repository's **Security → Advisories → Report a vulnerability** tab on GitHub (or contact the maintainer directly through GitHub).
3. Include:
   - ZarkaShell version (e.g., `v1.2.0`) and Windows version/build
   - Clear reproduction steps or proof-of-concept
   - Impact assessment

## Binary Integrity Verification

Official release binaries are distributed only on [GitHub Releases](https://github.com/zarka-studio/ZarkShell/releases) alongside `SHA256SUMS.txt`. You can verify downloaded files in PowerShell before running:

```powershell
Get-FileHash .\ZarkaShell-Setup-v1.2.0-x64.exe -Algorithm SHA256
```

You can also compile ZarkaShell directly from source with zero external dependencies using `.\build.ps1`.
