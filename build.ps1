$ErrorActionPreference = "Stop"
$projDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$fw = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
$csc = "$fw\csc.exe"
$wpf = "$fw\WPF"
$facades = "$fw\Facades"
$winmd = "C:\Windows\System32\WinMetadata"
$outDir = Join-Path $projDir "dist"
New-Item -ItemType Directory -Force -Path $outDir | Out-Null
$outExe = Join-Path $outDir "ZarkaShell.exe"

# Gracefully stop running ZarkaShell (or legacy AuraBar) if any before rebuilding
foreach ($procName in @("ZarkaShell", "AuraBar")) {
    $running = Get-Process -Name $procName -ErrorAction SilentlyContinue
    if ($running) {
        $running | ForEach-Object { $_.CloseMainWindow() | Out-Null }
        Start-Sleep -Milliseconds 400
        Get-Process -Name $procName -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
        Start-Sleep -Milliseconds 200
    }
}

$sources = @(
    (Join-Path $projDir "src\Localization.cs"),
    (Join-Path $projDir "src\Config.cs"),
    (Join-Path $projDir "src\ClipboardManager.cs"),
    (Join-Path $projDir "src\NativeMethods.cs"),
    (Join-Path $projDir "src\MonitorManager.cs"),
    (Join-Path $projDir "src\LiquidGlassRenderer.cs"),
    (Join-Path $projDir "src\WallpaperStudio.cs"),
    (Join-Path $projDir "src\AppUpdater.cs"),
    (Join-Path $projDir "src\SystemMonitor.cs"),
    (Join-Path $projDir "src\JunkCleaner.cs"),
    (Join-Path $projDir "src\Themes.cs"),
    (Join-Path $projDir "src\FrameOverlay.cs"),
    (Join-Path $projDir "src\WindowPreviewPopup.cs"),
    (Join-Path $projDir "src\FlyoutWindows.cs"),
    (Join-Path $projDir "src\SmoothScroll.cs"),
    (Join-Path $projDir "src\DesktopWidget.cs"),
    (Join-Path $projDir "src\ExtraFlyouts.cs"),
    (Join-Path $projDir "src\CommandPalette.cs"),
    (Join-Path $projDir "src\SecondaryBarWindow.cs"),
    (Join-Path $projDir "src\MainBarWindow.cs"),
    (Join-Path $projDir "src\Program.cs")
)

$args = @(
    "/nologo",
    "/target:winexe",
    "/optimize+",
    "/platform:x64",
    "/win32manifest:$(Join-Path $projDir 'app.manifest')",
    "/win32icon:$(Join-Path $projDir 'assets\zarkashell.ico')",
    "/out:$outExe",
    "/r:$wpf\PresentationFramework.dll",
    "/r:$wpf\PresentationCore.dll",
    "/r:$wpf\WindowsBase.dll",
    "/r:$fw\System.Xaml.dll",
    "/r:$fw\System.Data.dll",
    "/r:$fw\System.Drawing.dll",
    "/r:$fw\System.Windows.Forms.dll",
    "/r:$fw\System.Management.dll",
    "/r:$fw\System.Web.Extensions.dll",
    "/r:$fw\System.Security.dll",
    "/r:$fw\System.IO.Compression.dll",
    "/r:$fw\System.IO.Compression.FileSystem.dll",
    "/r:$fw\System.Runtime.WindowsRuntime.dll",
    "/r:$fw\System.Runtime.dll",
    "/r:$winmd\Windows.Foundation.winmd",
    "/r:$winmd\Windows.Media.winmd",
    "/r:$winmd\Windows.Storage.winmd"
) + $sources

Write-Host "Compiling ZarkaShell.exe (by Zarka Studio)..."
& $csc @args
if ($LASTEXITCODE -ne 0) {
    throw "Compilation failed with exit code $LASTEXITCODE"
}
Write-Host "Built successfully: $outExe"
Get-Item $outExe | Select-Object Name, @{N='SizeKB';E={[math]::Round($_.Length/1KB,1)}}, LastWriteTime
