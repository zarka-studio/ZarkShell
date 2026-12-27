$ErrorActionPreference = "Stop"
$testDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$projDir = Split-Path -Parent $testDir
$fw = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
$csc = "$fw\csc.exe"
$wpf = "$fw\WPF"
$winmd = "C:\Windows\System32\WinMetadata"
$outExe = Join-Path $testDir "ZarkaShellTests.exe"

$sources = @(
    (Join-Path $testDir "ZarkaShellTests.cs"),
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
    "/target:exe",
    "/main:AuraBar.Tests.TestRunner",
    "/platform:x64",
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

& $csc @args
if ($LASTEXITCODE -ne 0) { throw "Test compilation failed ($LASTEXITCODE)" }

try {
    & $outExe
    if ($LASTEXITCODE -ne 0) { throw "Self-tests failed ($LASTEXITCODE)" }
} finally {
    Remove-Item $outExe -Force -ErrorAction SilentlyContinue
}

& (Join-Path $testDir "check_localization.ps1")
if ($LASTEXITCODE -ne 0) { throw "Localization lint failed ($LASTEXITCODE)" }
