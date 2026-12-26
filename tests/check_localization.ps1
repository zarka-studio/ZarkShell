$ErrorActionPreference = "Stop"
$testDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$projDir = Split-Path -Parent $testDir
$srcDir = Join-Path $projDir "src"

# Guards against accidentally introducing raw Indonesian UI strings without L.T(...) / L.Format(...).
# Add '// l10n-ok' on a line only for intentional bilingual entries (e.g., language switcher items).
$idUiPattern = '\b(Tampilkan|Sembunyikan|Buka|Tutup|Hapus|Simpan|Atur|Klik|Ketik|Pilih|Ubah|Ganti|Aktifkan|Matikan|Memuat|Gagal|Berhasil|Perbarui|Pembaruan|Pengaturan|Jendela|Layar|Baterai|Kecerahan|Suara|Mikrofon|Jadwal|Sholat|Cuaca|Catatan|Tugas|Agenda|Riwayat|Kosongkan|Menghapus|Memindai|Pindai|Pindahkan|Keluar|Kunci|Tidur|Terapkan|Salin|Disalin|Selesai|Belum|Tidak|Saat ini|Tersedia|Terbaru|Semua|Utama|Sekunder|Otomatis|Bawaan|Permanen|Sisa|Bebas|Terpakai|Koneksi|Terhubung|Terputus|Sedang|Berjalan|Berhenti|Mulai|Jeda|Lanjut|Ulang|Kembali|Berikutnya|Sebelumnya|Hari ini|Besok|Kemarin|Prakiraan|Lembap|Segarkan|Bunyikan|Bisukan)\b'

$ignoredFiles = @("Localization.cs", "WallpaperStudio.cs")
$files = Get-ChildItem -LiteralPath $srcDir -Filter "*.cs" | Where-Object { $ignoredFiles -notcontains $_.Name }

$violations = @()
foreach ($f in $files) {
    $lines = Get-Content -LiteralPath $f.FullName -Encoding UTF8
    for ($i = 0; $i -lt $lines.Count; $i++) {
        $line = $lines[$i]
        $trim = $line.Trim()

        # Skip comments and lines without string literals
        if ($trim.StartsWith("//") -or $trim.StartsWith("/*") -or $trim.StartsWith("*")) { continue }
        if ($line -notmatch '"[^"]*"') { continue }

        # Skip explicitly localized or intentional command-matching lines
        if ($line -match 'L\.(T|Format)\(|//\s*l10n-ok|Regex\.Match|lower\.Contains|lower\.StartsWith|lower\s*==|\.Contains\("|TryAddPrayer|Timings\[|Timings\.TryGetValue|PrayerDisplayName|WeatherCondition') {
            continue
        }

        # Check enclosing multiline statement (stop at previous statement terminator ';')
        $inLocalizedBlock = $false
        for ($back = 1; $back -le 12 -and ($i - $back) -ge 0; $back++) {
            $prev = $lines[$i - $back]
            if ($prev.TrimEnd().EndsWith(";")) { break }
            if ($prev -match 'L\.(T|Format)\(|L\.IsEn\b') { $inLocalizedBlock = $true; break }
        }
        if ($inLocalizedBlock) { continue }

        $matches = [regex]::Matches($line, '"((?:[^"\\]|\\.)*)"')
        foreach ($m in $matches) {
            if ($m.Groups[1].Value -match $idUiPattern) {
                $violations += "$($f.Name):$($i + 1): $trim"
                break
            }
        }
    }
}

if ($violations.Count -gt 0) {
    Write-Host "=== Localization Lint FAILED ($($violations.Count) untranslated UI string(s) found) ===" -ForegroundColor Red
    foreach ($v in $violations) { Write-Host "  [FAIL] $v" -ForegroundColor Red }
    Write-Host "Wrap user-facing strings with L.T(id, en) / L.Format(...) or annotate intentional bilingual literals with '// l10n-ok'."
    exit 1
}

Write-Host "[PASS] Localization lint: 0 untranslated UI strings across $($files.Count) source files"
exit 0
