using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace AuraBar
{
    public class UpdateCheckResult
    {
        public bool Success { get; set; }
        public bool HasUpdate { get; set; }
        public string CurrentVersion { get; set; }
        public string LatestVersion { get; set; }
        public string ReleaseNotes { get; set; }
        public string ReleasePageUrl { get; set; }
        public string SetupDownloadUrl { get; set; }
        public string SetupAssetName { get; set; }
        public string PortableDownloadUrl { get; set; }
        public string PortableAssetName { get; set; }
        public string ChecksumsUrl { get; set; }
        public string ErrorMessage { get; set; }
    }

    public class UpdateInstallResult
    {
        public bool Started { get; set; }
        public string Message { get; set; }
    }

    /// <summary>
    /// Lightweight, zero-dependency GitHub Releases Auto-Updater for ZarkaShell.
    /// Enforces HTTPS TLS 1.2, strict repository download URL allowlist, and mandatory SHA-256 checksum verification
    /// against SHA256SUMS.txt before applying any update (both Installed --silent and Portable modes).
    /// </summary>
    public static class AppUpdater
    {
        public const string RepoOwner = "zarka-studio";
        public const string RepoName = "ZarkShell";
        private const string LatestReleaseApi = "https://api.github.com/repos/" + RepoOwner + "/" + RepoName + "/releases/latest";
        private const string AllowedDownloadPrefix = "https://github.com/" + RepoOwner + "/" + RepoName + "/releases/download/";
        private const string ReleasesPageUrl = "https://github.com/" + RepoOwner + "/" + RepoName + "/releases";

        public static UpdateCheckResult LatestResult { get; private set; }
        private static readonly object _updateLock = new object();
        public static bool IsUpdating { get; private set; }

        public static string GetCurrentVersionString()
        {
            try
            {
                var v = Assembly.GetExecutingAssembly().GetName().Version;
                if (v != null) return string.Format("{0}.{1}.{2}", v.Major, v.Minor, Math.Max(0, v.Build));
            }
            catch { }
            return "1.3.0";
        }

        public static bool IsInstalledMode()
        {
            try
            {
                string exePath = Path.GetFullPath(Assembly.GetExecutingAssembly().Location);
                string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                string studioDir = Path.GetFullPath(Path.Combine(localApp, "Zarka Studio", "ZarkaShell"));
                string legacyDir = Path.GetFullPath(Path.Combine(localApp, "ZarkaShell"));
                return exePath.StartsWith(studioDir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                    || exePath.StartsWith(legacyDir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        public static bool IsNewerVersion(string candidateTag, string currentVersion)
        {
            Version vLatest, vCurrent;
            if (!TryParseSemVer(candidateTag, out vLatest)) return false;
            if (!TryParseSemVer(currentVersion, out vCurrent)) return false;
            return vLatest > vCurrent;
        }

        private static bool TryParseSemVer(string raw, out Version ver)
        {
            ver = new Version(1, 0, 0);
            if (string.IsNullOrWhiteSpace(raw)) return false;
            string s = raw.Trim();
            if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase)) s = s.Substring(1);
            int plus = s.IndexOf('+');
            if (plus > 0) s = s.Substring(0, plus);
            int dash = s.IndexOf('-');
            if (dash > 0) return false;
            string[] parts = s.Split('.');
            if (parts.Length < 2) return false;
            int maj, min, pat = 0;
            if (!int.TryParse(parts[0], out maj) || !int.TryParse(parts[1], out min)) return false;
            if (parts.Length >= 3 && !int.TryParse(parts[2], out pat)) return false;
            ver = new Version(Math.Max(0, maj), Math.Max(0, min), Math.Max(0, pat));
            return true;
        }

        private static bool IsAllowedDownloadUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return false;
            return url.StartsWith(AllowedDownloadPrefix, StringComparison.OrdinalIgnoreCase);
        }

        private class UpdaterWebClient : WebClient
        {
            private readonly int _timeoutMs;
            public UpdaterWebClient(int timeoutMs = 12000) { _timeoutMs = timeoutMs; }
            protected override WebRequest GetWebRequest(Uri address)
            {
                var req = base.GetWebRequest(address);
                if (req != null) req.Timeout = _timeoutMs;
                var http = req as HttpWebRequest;
                if (http != null)
                {
                    http.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                    http.ReadWriteTimeout = _timeoutMs;
                }
                return req;
            }
        }

        public static Task<UpdateCheckResult> CheckForUpdatesAsync()
        {
            return Task.Run(() => CheckForUpdatesWorker());
        }

        private static UpdateCheckResult CheckForUpdatesWorker()
        {
            string curVer = GetCurrentVersionString();
            var res = new UpdateCheckResult
            {
                Success = false,
                HasUpdate = false,
                CurrentVersion = curVer,
                LatestVersion = curVer,
                ReleasePageUrl = ReleasesPageUrl
            };

            try
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
                using (var wc = new UpdaterWebClient(9000))
                {
                    wc.Encoding = Encoding.UTF8;
                    wc.Headers.Add("User-Agent", "ZarkaShell/" + curVer);
                    wc.Headers.Add("Accept", "application/vnd.github+json");
                    string json = wc.DownloadString(LatestReleaseApi);

                    var ser = new JavaScriptSerializer();
                    var root = ser.DeserializeObject(json) as Dictionary<string, object>;
                    if (root == null || !root.ContainsKey("tag_name"))
                    {
                        res.ErrorMessage = L.T("Respons rilis GitHub tidak valid.", "Invalid GitHub release response.");
                        return res;
                    }

                    string tag = (root["tag_name"] ?? "").ToString().Trim();
                    string cleanTag = tag.StartsWith("v", StringComparison.OrdinalIgnoreCase) ? tag.Substring(1) : tag;
                    res.LatestVersion = string.IsNullOrEmpty(cleanTag) ? curVer : cleanTag;
                    if (root.ContainsKey("body") && root["body"] != null)
                        res.ReleaseNotes = root["body"].ToString();
                    if (root.ContainsKey("html_url") && root["html_url"] != null)
                    {
                        string pageUrl = root["html_url"].ToString();
                        if (pageUrl.StartsWith("https://github.com/" + RepoOwner + "/" + RepoName + "/", StringComparison.OrdinalIgnoreCase))
                            res.ReleasePageUrl = pageUrl;
                    }

                    if (root.ContainsKey("assets"))
                    {
                        var assets = root["assets"] as object[];
                        if (assets != null)
                        {
                            foreach (var aObj in assets)
                            {
                                var a = aObj as Dictionary<string, object>;
                                if (a == null || !a.ContainsKey("name") || !a.ContainsKey("browser_download_url")) continue;
                                string name = (a["name"] ?? "").ToString().Trim();
                                string dlUrl = (a["browser_download_url"] ?? "").ToString().Trim();
                                if (!IsAllowedDownloadUrl(dlUrl)) continue;

                                if (name.Equals("SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase))
                                {
                                    res.ChecksumsUrl = dlUrl;
                                }
                                else if (name.StartsWith("ZarkaShell-Setup-", StringComparison.OrdinalIgnoreCase) &&
                                         name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                                {
                                    res.SetupAssetName = name;
                                    res.SetupDownloadUrl = dlUrl;
                                }
                                else if (name.StartsWith("ZarkaShell-", StringComparison.OrdinalIgnoreCase) &&
                                         name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                                {
                                    res.PortableAssetName = name;
                                    res.PortableDownloadUrl = dlUrl;
                                }
                            }
                        }
                    }

                    res.Success = true;
                    res.HasUpdate = IsNewerVersion(tag, curVer);
                    LatestResult = res;
                    return res;
                }
            }
            catch (WebException wex)
            {
                try
                {
                    var httpResp = wex.Response as HttpWebResponse;
                    if (httpResp != null && httpResp.StatusCode == HttpStatusCode.NotFound)
                    {
                        // No GitHub Release published yet — treat gracefully as up to date
                        res.Success = true;
                        res.HasUpdate = false;
                        res.ErrorMessage = L.T("Belum ada rilis publik yang dipublikasikan di GitHub.", "No public releases found on GitHub yet.");
                        LatestResult = res;
                        return res;
                    }
                    res.ErrorMessage = L.T("Gagal terhubung ke GitHub (", "Failed to reach GitHub (") + wex.Status + ").";
                    return res;
                }
                finally
                {
                    if (wex.Response != null) { try { wex.Response.Close(); } catch { } }
                }
            }
            catch (Exception ex)
            {
                res.ErrorMessage = L.T("Gagal memeriksa pembaruan: ", "Failed to check updates: ") + ex.Message;
                return res;
            }
        }

        public static Task<UpdateInstallResult> DownloadAndInstallUpdateAsync(UpdateCheckResult info, Action<string> onProgress)
        {
            return Task.Run(() => DownloadAndInstallWorker(info, onProgress));
        }

        private static UpdateInstallResult DownloadAndInstallWorker(UpdateCheckResult info, Action<string> onProgress)
        {
            if (info == null || !info.HasUpdate)
                return new UpdateInstallResult { Started = false, Message = L.T("Sudah menggunakan versi terbaru.", "Already using the latest version.") };

            bool installed = IsInstalledMode();
            bool useSetup = installed && !string.IsNullOrEmpty(info.SetupDownloadUrl);
            if (!useSetup && string.IsNullOrEmpty(info.PortableDownloadUrl))
                useSetup = !string.IsNullOrEmpty(info.SetupDownloadUrl);

            string targetUrl = useSetup ? info.SetupDownloadUrl : info.PortableDownloadUrl;
            string targetAssetName = useSetup ? info.SetupAssetName : info.PortableAssetName;

            if (!IsAllowedDownloadUrl(targetUrl) || !IsAllowedDownloadUrl(info.ChecksumsUrl))
            {
                return new UpdateInstallResult
                {
                    Started = false,
                    Message = L.T("Rilis tidak menyertakan paket lengkap + SHA256SUMS.txt.", "Release is missing the package or SHA256SUMS.txt.")
                };
            }

            lock (_updateLock)
            {
                if (IsUpdating)
                    return new UpdateInstallResult { Started = false, Message = L.T("Proses pembaruan sedang berjalan...", "Update is already in progress...") };
                IsUpdating = true;
            }
            string updatesDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ZarkaShell", "updates");
            string downloadedFile = "";

            try
            {
                Directory.CreateDirectory(updatesDir);
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;

                if (onProgress != null) onProgress(L.T("Mengambil checksum SHA-256...", "Fetching SHA-256 checksum..."));
                string sumsText;
                using (var wc = new UpdaterWebClient(10000))
                {
                    wc.Encoding = Encoding.UTF8;
                    wc.Headers.Add("User-Agent", "ZarkaShell/" + GetCurrentVersionString());
                    sumsText = wc.DownloadString(info.ChecksumsUrl);
                }

                string expectedHash = FindChecksumForAsset(sumsText, targetAssetName);
                if (string.IsNullOrEmpty(expectedHash))
                {
                    return new UpdateInstallResult
                    {
                        Started = false,
                        Message = L.Format("Hash SHA-256 untuk {0} tidak ditemukan — update dibatalkan.", "SHA-256 hash for {0} not found — update cancelled.", targetAssetName)
                    };
                }

                if (onProgress != null) onProgress(L.T("Mengunduh ZarkaShell v", "Downloading ZarkaShell v") + info.LatestVersion + "...");
                string ext = useSetup ? ".exe" : ".zip";
                downloadedFile = Path.Combine(updatesDir, "update_" + Guid.NewGuid().ToString("N") + ext);
                using (var wc = new UpdaterWebClient(45000))
                {
                    wc.Headers.Add("User-Agent", "ZarkaShell/" + GetCurrentVersionString());
                    wc.DownloadFile(targetUrl, downloadedFile);
                }

                if (onProgress != null) onProgress(L.T("Memverifikasi keamanan SHA-256...", "Verifying SHA-256 integrity..."));
                string actualHash = ComputeSha256Hex(downloadedFile);
                if (!string.Equals(actualHash, expectedHash, StringComparison.OrdinalIgnoreCase))
                {
                    try { File.Delete(downloadedFile); } catch { }
                    return new UpdateInstallResult
                    {
                        Started = false,
                        Message = L.T("Verifikasi SHA-256 tidak cocok — file ditolak demi keamanan.", "SHA-256 checksum mismatch — file rejected for security.")
                    };
                }

                if (useSetup)
                {
                    if (onProgress != null) onProgress(L.T("Memasang pembaruan v", "Installing update v") + info.LatestVersion + "...");
                    var psi = new ProcessStartInfo(downloadedFile, "--silent")
                    {
                        UseShellExecute = true
                    };
                    Process.Start(psi);
                    return new UpdateInstallResult
                    {
                        Started = true,
                        Message = L.T("Memasang ZarkaShell v", "Installing ZarkaShell v") + info.LatestVersion + "..."
                    };
                }
                else
                {
                    if (onProgress != null) onProgress(L.T("Mengekstrak versi portabel v", "Extracting portable build v") + info.LatestVersion + "...");
                    string stagedExe = Path.Combine(updatesDir, "ZarkaShell_new_" + Guid.NewGuid().ToString("N") + ".exe");
                    bool extracted = false;
                    using (var zip = ZipFile.OpenRead(downloadedFile))
                    {
                        foreach (var entry in zip.Entries)
                        {
                            if (entry.Name.Equals("ZarkaShell.exe", StringComparison.OrdinalIgnoreCase))
                            {
                                entry.ExtractToFile(stagedExe, true);
                                extracted = true;
                                break;
                            }
                        }
                    }
                    try { File.Delete(downloadedFile); } catch { }

                    if (!extracted || !File.Exists(stagedExe) || new FileInfo(stagedExe).Length < 50 * 1024)
                    {
                        try { if (File.Exists(stagedExe)) File.Delete(stagedExe); } catch { }
                        return new UpdateInstallResult
                        {
                            Started = false,
                            Message = L.T("ZarkaShell.exe tidak ditemukan di dalam arsip ZIP.", "ZarkaShell.exe was not found inside the ZIP archive.")
                        };
                    }

                    // Safely swap portable ZarkaShell.exe after current process exits using static -EncodedCommand + env vars
                    string currentExe = Path.GetFullPath(Assembly.GetExecutingAssembly().Location);
                    const string swapScript =
                        "$p = [int]$env:ZARKASHELL_UPD_PID;" +
                        "if ($p -gt 0) { Wait-Process -Id $p -Timeout 15 -ErrorAction SilentlyContinue };" +
                        "Start-Sleep -Milliseconds 350;" +
                        "$src = $env:ZARKASHELL_UPD_SRC; $dst = $env:ZARKASHELL_UPD_DST;" +
                        "if ($src -and $dst -and (Test-Path -LiteralPath $src)) {" +
                        "  try { Copy-Item -LiteralPath $src -Destination $dst -Force -ErrorAction Stop; Remove-Item -LiteralPath $src -Force -ErrorAction SilentlyContinue } catch {}" +
                        "  Start-Process -FilePath $dst" +
                        "}";
                    string b64 = Convert.ToBase64String(Encoding.Unicode.GetBytes(swapScript));
                    var psi = new ProcessStartInfo("powershell.exe", "-NoProfile -NonInteractive -WindowStyle Hidden -EncodedCommand " + b64)
                    {
                        CreateNoWindow = true,
                        UseShellExecute = false,
                        WindowStyle = ProcessWindowStyle.Hidden
                    };
                    psi.EnvironmentVariables["ZARKASHELL_UPD_PID"] = Process.GetCurrentProcess().Id.ToString();
                    psi.EnvironmentVariables["ZARKASHELL_UPD_SRC"] = stagedExe;
                    psi.EnvironmentVariables["ZARKASHELL_UPD_DST"] = currentExe;
                    Process.Start(psi);

                    return new UpdateInstallResult
                    {
                        Started = true,
                        Message = L.T("Memulai ulang dengan ZarkaShell v", "Restarting with ZarkaShell v") + info.LatestVersion + "..."
                    };
                }
            }
            catch (Exception ex)
            {
                try { if (!string.IsNullOrEmpty(downloadedFile) && File.Exists(downloadedFile)) File.Delete(downloadedFile); } catch { }
                return new UpdateInstallResult { Started = false, Message = L.T("Gagal update: ", "Update failed: ") + ex.Message };
            }
            finally
            {
                lock (_updateLock) { IsUpdating = false; }
            }
        }

        private static string FindChecksumForAsset(string sumsText, string assetName)
        {
            if (string.IsNullOrWhiteSpace(sumsText) || string.IsNullOrWhiteSpace(assetName)) return null;
            string[] lines = sumsText.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var rawLine in lines)
            {
                string line = rawLine.Trim();
                int sp = line.IndexOfAny(new[] { ' ', '\t' });
                if (sp != 64) continue;
                string hash = line.Substring(0, 64).Trim();
                string file = line.Substring(sp).Trim().TrimStart('*');
                if (string.Equals(file, assetName, StringComparison.OrdinalIgnoreCase) && IsHex64(hash))
                    return hash;
            }
            return null;
        }

        private static bool IsHex64(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length != 64) return false;
            for (int i = 0; i < 64; i++)
            {
                char c = s[i];
                bool ok = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
                if (!ok) return false;
            }
            return true;
        }

        private static string ComputeSha256Hex(string filePath)
        {
            using (var sha = SHA256.Create())
            using (var fs = File.OpenRead(filePath))
            {
                byte[] hash = sha.ComputeHash(fs);
                var sb = new StringBuilder(64);
                for (int i = 0; i < hash.Length; i++)
                    sb.Append(hash[i].ToString("x2"));
                return sb.ToString();
            }
        }
    }
}
