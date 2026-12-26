$ErrorActionPreference = "Stop"
$projDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$version = "1.4.0"
$fw = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
$csc = "$fw\csc.exe"
$wpf = "$fw\WPF"

# 1. Run self-test suite & build core ZarkaShell.exe
& (Join-Path $projDir "tests\run_tests.ps1")
if ($LASTEXITCODE -ne 0) { throw "Self-test suite failed ($LASTEXITCODE)" }
& (Join-Path $projDir "build.ps1")
$coreExe = Join-Path $projDir "dist\ZarkaShell.exe"
if (-not (Test-Path $coreExe)) { throw "Core executable not found: $coreExe" }

# 2. Prepare clean release directory
$relDir = Join-Path $projDir "release"
New-Item -ItemType Directory -Force -Path $relDir | Out-Null
Remove-Item (Join-Path $relDir "*") -Recurse -Force -ErrorAction SilentlyContinue

# 3. Compile single-file GUI Installer (embeds ZarkaShell.exe directly inside!)
$setupExe = Join-Path $relDir "ZarkaShell-Setup-v$version-x64.exe"
$setupArgs = @(
    "/nologo",
    "/target:winexe",
    "/optimize+",
    "/platform:x64",
    "/win32manifest:$(Join-Path $projDir 'app.manifest')",
    "/win32icon:$(Join-Path $projDir 'assets\zarkashell.ico')",
    "/resource:$coreExe,ZarkaShell.exe",
    "/out:$setupExe",
    "/r:$wpf\PresentationFramework.dll",
    "/r:$wpf\PresentationCore.dll",
    "/r:$wpf\WindowsBase.dll",
    "/r:$fw\System.Xaml.dll",
    (Join-Path $projDir "installer\ZarkaShellSetup.cs")
)
Write-Host "Compiling single-file installer: $setupExe ..."
& $csc @setupArgs
if ($LASTEXITCODE -ne 0) { throw "Installer compilation failed ($LASTEXITCODE)" }

# 4. Build Portable ZIP package
$stageDir = Join-Path $relDir "_portable_stage"
New-Item -ItemType Directory -Force -Path $stageDir | Out-Null
Copy-Item $coreExe (Join-Path $stageDir "ZarkaShell.exe")
Copy-Item (Join-Path $projDir "README.md") (Join-Path $stageDir "README.md")
Copy-Item (Join-Path $projDir "LICENSE") (Join-Path $stageDir "LICENSE")
Copy-Item (Join-Path $projDir "CHANGELOG.md") (Join-Path $stageDir "CHANGELOG.md")

$portableZip = Join-Path $relDir "ZarkaShell-v$version-Portable-x64.zip"
Compress-Archive -Path (Join-Path $stageDir "*") -DestinationPath $portableZip -CompressionLevel Optimal -Force
Remove-Item $stageDir -Recurse -Force

# 5. Generate SHA256SUMS.txt for download integrity verification
$sumFile = Join-Path $relDir "SHA256SUMS.txt"
$lines = @()
foreach ($f in @($setupExe, $portableZip)) {
    $h = (Get-FileHash -Path $f -Algorithm SHA256).Hash.ToLowerInvariant()
    $lines += "$h  $(Split-Path -Leaf $f)"
}
Set-Content -Path $sumFile -Value ($lines -join "`r`n") -Encoding ASCII

Write-Host ""
Write-Host "=== ZarkaShell v$version Release Ready ==="
Get-ChildItem $relDir | Select-Object Name, @{N='SizeKB';E={[math]::Round($_.Length/1KB,1)}}, LastWriteTime | Format-Table -AutoSize
Write-Host "SHA-256 Checksums:"
Get-Content $sumFile
