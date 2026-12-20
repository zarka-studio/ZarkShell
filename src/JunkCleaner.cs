using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security;
using System.Security.Principal;
using System.Threading.Tasks;

namespace AuraBar
{
    public class JunkCategoryInfo
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
        public bool DefaultEnabled { get; set; }
        public bool RequiresAdmin { get; set; }
        public bool IsVirtualRecycleBin { get; set; }
        public string[] Paths { get; set; }

        public long ScannedBytes { get; set; }
        public int ScannedFiles { get; set; }
        public bool NeedsElevationToScan { get; set; }
    }

    public class JunkCleanResult
    {
        public long DeletedBytes { get; set; }
        public int DeletedFiles { get; set; }
        public int DeletedDirs { get; set; }
        public int SkippedInUse { get; set; }
        public bool NeededElevation { get; set; }
        public bool ElevationCancelled { get; set; }
        public bool ElevatedRan { get; set; }
    }

    /// <summary>
    /// Permanent Windows junk cleaner (no Recycle Bin):
    /// Targets %TEMP%, C:\Windows\Temp, C:\Windows\Prefetch, WER/CrashDumps,
    /// DirectX/Explorer caches, Windows Update Download cache, Recent items, and Recycle Bin.
    /// Skips reparse points/junctions and gracefully skips files currently locked by running apps.
    /// </summary>
    public static class JunkCleaner
    {
        private static readonly string WinDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        private static readonly string LocalApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        private static readonly string ProgramDataDir = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);

        public static List<JunkCategoryInfo> GetCategories()
        {
            string userTemp = Path.GetTempPath().TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string winTemp = Path.Combine(WinDir, "Temp");
            string prefetch = Path.Combine(WinDir, "Prefetch");
            string wuDownload = Path.Combine(WinDir, "SoftwareDistribution", "Download");
            string crashDumps = Path.Combine(LocalApp, "CrashDumps");
            string werUserArch = Path.Combine(LocalApp, "Microsoft", "Windows", "WER", "ReportArchive");
            string werUserQueue = Path.Combine(LocalApp, "Microsoft", "Windows", "WER", "ReportQueue");
            string werSysArch = Path.Combine(ProgramDataDir, "Microsoft", "Windows", "WER", "ReportArchive");
            string werSysQueue = Path.Combine(ProgramDataDir, "Microsoft", "Windows", "WER", "ReportQueue");
            string d3dCache = Path.Combine(LocalApp, "D3DSCache");
            string inetCache = Path.Combine(LocalApp, "Microsoft", "Windows", "INetCache", "IE");
            string thumbToDel = Path.Combine(LocalApp, "Microsoft", "Windows", "Explorer", "ThumbCacheToDelete");
            string recentDir = Environment.GetFolderPath(Environment.SpecialFolder.Recent);

            return new List<JunkCategoryInfo>
            {
                new JunkCategoryInfo
                {
                    Id = "user_temp",
                    Name = "User Temp (%TEMP%)",
                    Description = "File sementara aplikasi & installer pengguna",
                    DefaultEnabled = true,
                    RequiresAdmin = false,
                    Paths = new[] { userTemp }
                },
                new JunkCategoryInfo
                {
                    Id = "win_temp",
                    Name = "Windows Temp (temp)",
                    Description = "Folder sementara sistem C:\\Windows\\Temp",
                    DefaultEnabled = true,
                    RequiresAdmin = false,
                    Paths = new[] { winTemp }
                },
                new JunkCategoryInfo
                {
                    Id = "prefetch",
                    Name = "Prefetch (prefetch)",
                    Description = "Cache peluncuran aplikasi Windows (butuh izin Admin)",
                    DefaultEnabled = true,
                    RequiresAdmin = true,
                    Paths = new[] { prefetch }
                },
                new JunkCategoryInfo
                {
                    Id = "crash_wer",
                    Name = "Crash Dumps & Laporan Error",
                    Description = "Dump aplikasi crash & log Windows Error Reporting",
                    DefaultEnabled = true,
                    RequiresAdmin = false,
                    Paths = new[] { crashDumps, werUserArch, werUserQueue, werSysArch, werSysQueue }
                },
                new JunkCategoryInfo
                {
                    Id = "cache_gpu",
                    Name = "Cache Shader & Browser Lama",
                    Description = "D3DSCache, INetCache IE, dan sisa thumbnail",
                    DefaultEnabled = true,
                    RequiresAdmin = false,
                    Paths = new[] { d3dCache, inetCache, thumbToDel }
                },
                new JunkCategoryInfo
                {
                    Id = "wu_cache",
                    Name = "Cache Unduhan Windows Update",
                    Description = "Sisa paket instalasi update di SoftwareDistribution (Admin)",
                    DefaultEnabled = true,
                    RequiresAdmin = true,
                    Paths = new[] { wuDownload }
                },
                new JunkCategoryInfo
                {
                    Id = "recent",
                    Name = "Daftar File Terbaru (recent)",
                    Description = "Shortcut riwayat file terakhir dibuka di Explorer",
                    DefaultEnabled = false,
                    RequiresAdmin = false,
                    Paths = new[] { recentDir }
                },
                new JunkCategoryInfo
                {
                    Id = "recycle_bin",
                    Name = "Kosongkan Recycle Bin",
                    Description = "Hapus permanen seluruh isi tempat sampah Windows",
                    DefaultEnabled = false,
                    RequiresAdmin = false,
                    IsVirtualRecycleBin = true,
                    Paths = new string[0]
                }
            };
        }

        public static bool IsCurrentProcessElevated()
        {
            try
            {
                using (var id = WindowsIdentity.GetCurrent())
                {
                    var principal = new WindowsPrincipal(id);
                    return principal.IsInRole(WindowsBuiltInRole.Administrator);
                }
            }
            catch { return false; }
        }

        public static Task<List<JunkCategoryInfo>> ScanAllAsync()
        {
            return Task.Run(() => ScanAllSync());
        }

        public static List<JunkCategoryInfo> ScanAllSync()
        {
            var cats = GetCategories();
            bool elevated = IsCurrentProcessElevated();
            foreach (var cat in cats)
            {
                if (cat.IsVirtualRecycleBin)
                {
                    long rbItems, rbBytes;
                    NativeMethods.QueryRecycleBin(out rbItems, out rbBytes);
                    cat.ScannedFiles = (int)Math.Min(int.MaxValue, rbItems);
                    cat.ScannedBytes = rbBytes;
                    continue;
                }

                long totalBytes = 0;
                int totalFiles = 0;
                bool denied = false;
                if (cat.Paths != null)
                {
                    foreach (var p in cat.Paths)
                    {
                        if (string.IsNullOrEmpty(p) || !Directory.Exists(p)) continue;
                        long b;
                        int f;
                        bool d;
                        ScanDirectory(p, out b, out f, out d);
                        totalBytes += b;
                        totalFiles += f;
                        if (d) denied = true;
                    }
                }
                cat.ScannedBytes = totalBytes;
                cat.ScannedFiles = totalFiles;
                cat.NeedsElevationToScan = !elevated && (denied || (cat.RequiresAdmin && totalFiles == 0 && HasAnyExistingDir(cat.Paths)));
            }
            return cats;
        }

        private static bool HasAnyExistingDir(string[] paths)
        {
            if (paths == null) return false;
            foreach (var p in paths)
            {
                if (!string.IsNullOrEmpty(p) && Directory.Exists(p)) return true;
            }
            return false;
        }

        private static void ScanDirectory(string rootDir, out long bytes, out int files, out bool accessDenied)
        {
            bytes = 0;
            files = 0;
            accessDenied = false;

            var stack = new Stack<string>();
            stack.Push(rootDir);

            while (stack.Count > 0)
            {
                string dir = stack.Pop();
                try
                {
                    var di = new DirectoryInfo(dir);
                    if (!di.Exists) continue;
                    if ((di.Attributes & FileAttributes.ReparsePoint) != 0) continue;

                    foreach (var f in di.EnumerateFiles())
                    {
                        try
                        {
                            if ((f.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                            if (IsProtectedMetadataFile(f.Name)) continue;
                            bytes += f.Length;
                            files++;
                        }
                        catch (UnauthorizedAccessException) { accessDenied = true; }
                        catch { }
                    }

                    foreach (var sub in di.EnumerateDirectories())
                    {
                        try
                        {
                            if ((sub.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                            stack.Push(sub.FullName);
                        }
                        catch { }
                    }
                }
                catch (UnauthorizedAccessException) { accessDenied = true; }
                catch (SecurityException) { accessDenied = true; }
                catch { }
            }
        }

        private static bool IsProtectedMetadataFile(string name)
        {
            if (string.IsNullOrEmpty(name)) return true;
            return string.Equals(name, "desktop.ini", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "Layout.ini", StringComparison.OrdinalIgnoreCase);
        }

        public static Task<JunkCleanResult> CleanCategoriesAsync(IEnumerable<string> categoryIds, bool allowUacForAdmin)
        {
            var idList = categoryIds != null ? categoryIds.ToList() : new List<string>();
            return Task.Run(() => CleanCategoriesSync(idList, allowUacForAdmin));
        }

        public static JunkCleanResult CleanCategoriesSync(List<string> categoryIds, bool allowUacForAdmin)
        {
            var result = new JunkCleanResult();
            if (categoryIds == null || categoryIds.Count == 0) return result;

            var selected = new HashSet<string>(categoryIds, StringComparer.OrdinalIgnoreCase);
            var allCats = GetCategories();
            bool isElevated = IsCurrentProcessElevated();
            var adminOnlyIds = new List<string>();

            foreach (var cat in allCats)
            {
                if (!selected.Contains(cat.Id)) continue;

                if (cat.IsVirtualRecycleBin)
                {
                    long rbItems, rbBytes;
                    NativeMethods.QueryRecycleBin(out rbItems, out rbBytes);
                    if (rbItems > 0)
                    {
                        try
                        {
                            // SHERB_NOCONFIRMATION (1) | SHERB_NOPROGRESSUI (2) | SHERB_NOSOUND (4) = 7
                            int hr = NativeMethods.SHEmptyRecycleBin(IntPtr.Zero, null, 7);
                            if (hr == 0)
                            {
                                result.DeletedBytes += rbBytes;
                                result.DeletedFiles += (int)Math.Min(int.MaxValue, rbItems);
                            }
                        }
                        catch { }
                    }
                    continue;
                }

                if (cat.RequiresAdmin && !isElevated)
                {
                    if (!adminOnlyIds.Contains(cat.Id)) adminOnlyIds.Add(cat.Id);
                    result.NeededElevation = true;
                    continue;
                }

                if (cat.Paths == null) continue;
                bool anyDenied = false;
                foreach (var root in cat.Paths)
                {
                    if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) continue;
                    bool deniedHere;
                    CleanDirectoryContents(root, result, out deniedHere);
                    if (deniedHere) anyDenied = true;
                }
                if (anyDenied && !isElevated)
                {
                    result.NeededElevation = true;
                    if (!adminOnlyIds.Contains(cat.Id)) adminOnlyIds.Add(cat.Id);
                }
            }

            if (allowUacForAdmin && !isElevated && adminOnlyIds.Count > 0)
            {
                var elevRes = RunElevatedCleanupHelper(adminOnlyIds);
                if (elevRes != null)
                {
                    result.ElevatedRan = true;
                    result.DeletedBytes += elevRes.DeletedBytes;
                    result.DeletedFiles += elevRes.DeletedFiles;
                    result.DeletedDirs += elevRes.DeletedDirs;
                    result.SkippedInUse += elevRes.SkippedInUse;
                }
                else
                {
                    result.ElevationCancelled = true;
                }
            }

            return result;
        }

        private static void CleanDirectoryContents(string rootDir, JunkCleanResult acc, out bool anyAccessDenied)
        {
            anyAccessDenied = false;
            try
            {
                var rootInfo = new DirectoryInfo(rootDir);
                if (!rootInfo.Exists || (rootInfo.Attributes & FileAttributes.ReparsePoint) != 0) return;

                // Clean files in root first
                foreach (var f in SafeEnumFiles(rootInfo, ref anyAccessDenied))
                {
                    DeleteFileSafe(f, acc, ref anyAccessDenied);
                }

                // Clean subdirectories recursively (never delete rootDir itself!)
                foreach (var sub in SafeEnumDirs(rootInfo, ref anyAccessDenied))
                {
                    CleanSubtreeRecursive(sub, acc, ref anyAccessDenied);
                }
            }
            catch (UnauthorizedAccessException) { anyAccessDenied = true; }
            catch (SecurityException) { anyAccessDenied = true; }
            catch { }
        }

        private static void CleanSubtreeRecursive(DirectoryInfo dir, JunkCleanResult acc, ref bool anyAccessDenied)
        {
            if (dir == null || !dir.Exists) return;
            if ((dir.Attributes & FileAttributes.ReparsePoint) != 0) return;

            foreach (var f in SafeEnumFiles(dir, ref anyAccessDenied))
            {
                DeleteFileSafe(f, acc, ref anyAccessDenied);
            }

            foreach (var sub in SafeEnumDirs(dir, ref anyAccessDenied))
            {
                CleanSubtreeRecursive(sub, acc, ref anyAccessDenied);
            }

            try
            {
                if ((dir.Attributes & FileAttributes.ReadOnly) != 0)
                    dir.Attributes &= ~FileAttributes.ReadOnly;
                dir.Delete(false);
                acc.DeletedDirs++;
            }
            catch (UnauthorizedAccessException) { anyAccessDenied = true; }
            catch (IOException) { /* still contains locked files */ }
            catch { }
        }

        private static void DeleteFileSafe(FileInfo f, JunkCleanResult acc, ref bool anyAccessDenied)
        {
            try
            {
                if ((f.Attributes & FileAttributes.ReparsePoint) != 0) return;
                if (IsProtectedMetadataFile(f.Name)) return;
                long len = f.Length;
                if ((f.Attributes & FileAttributes.ReadOnly) != 0)
                    f.Attributes &= ~FileAttributes.ReadOnly;
                f.Delete();
                acc.DeletedBytes += len;
                acc.DeletedFiles++;
            }
            catch (UnauthorizedAccessException)
            {
                anyAccessDenied = true;
                acc.SkippedInUse++;
            }
            catch (IOException)
            {
                acc.SkippedInUse++;
            }
            catch
            {
                acc.SkippedInUse++;
            }
        }

        private static List<FileInfo> SafeEnumFiles(DirectoryInfo dir, ref bool anyAccessDenied)
        {
            var list = new List<FileInfo>();
            try
            {
                foreach (var f in dir.EnumerateFiles()) list.Add(f);
            }
            catch (UnauthorizedAccessException) { anyAccessDenied = true; }
            catch (SecurityException) { anyAccessDenied = true; }
            catch { }
            return list;
        }

        private static List<DirectoryInfo> SafeEnumDirs(DirectoryInfo dir, ref bool anyAccessDenied)
        {
            var list = new List<DirectoryInfo>();
            try
            {
                foreach (var d in dir.EnumerateDirectories()) list.Add(d);
            }
            catch (UnauthorizedAccessException) { anyAccessDenied = true; }
            catch (SecurityException) { anyAccessDenied = true; }
            catch { }
            return list;
        }

        private static JunkCleanResult RunElevatedCleanupHelper(List<string> catIds)
        {
            string outFile = Path.Combine(Path.GetTempPath(), "zarkashell_clean_" + Guid.NewGuid().ToString("N") + ".txt");
            try
            {
                string exe = Assembly.GetExecutingAssembly().Location;
                if (string.IsNullOrEmpty(exe) || !File.Exists(exe)) return null;

                string csv = string.Join(",", catIds.Where(c => !string.IsNullOrEmpty(c)));
                string args = "--clean-admin \"" + csv + "\" \"" + outFile + "\"";
                var psi = new ProcessStartInfo(exe, args)
                {
                    UseShellExecute = true,
                    Verb = "runas",
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                using (var p = Process.Start(psi))
                {
                    if (p == null) return null;
                    p.WaitForExit(30000);
                }

                if (!File.Exists(outFile)) return null;
                string raw = File.ReadAllText(outFile).Trim();
                string[] parts = raw.Split('|');
                if (parts.Length >= 4)
                {
                    long b; int f, d, s;
                    long.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out b);
                    int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out f);
                    int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out d);
                    int.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out s);
                    return new JunkCleanResult { DeletedBytes = b, DeletedFiles = f, DeletedDirs = d, SkippedInUse = s };
                }
            }
            catch { }
            finally
            {
                try { if (File.Exists(outFile)) File.Delete(outFile); } catch { }
            }
            return null;
        }

        /// <summary>
        /// Entry point when ZarkaShell.exe is spawned elevated with --clean-admin.
        /// Validates that output file lies inside a temp directory before writing.
        /// </summary>
        public static int RunElevatedCli(string[] args)
        {
            try
            {
                if (args == null || args.Length < 3) return 1;
                string csv = args[1] ?? "";
                string outFile = Path.GetFullPath(args[2] ?? "");
                string fileName = Path.GetFileName(outFile);
                string tempRoot = Path.GetFullPath(Path.GetTempPath()).TrimEnd('\\') + "\\";
                bool inTemp = outFile.StartsWith(tempRoot, StringComparison.OrdinalIgnoreCase)
                    || outFile.IndexOf("\\AppData\\Local\\Temp\\", StringComparison.OrdinalIgnoreCase) >= 0;
                if (!inTemp || !fileName.StartsWith("zarkashell_clean_", StringComparison.OrdinalIgnoreCase) || !fileName.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
                    return 2;

                var cats = csv.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).ToList();
                var res = CleanCategoriesSync(cats, false);
                string payload = string.Format(CultureInfo.InvariantCulture, "{0}|{1}|{2}|{3}",
                    res.DeletedBytes, res.DeletedFiles, res.DeletedDirs, res.SkippedInUse);
                File.WriteAllText(outFile, payload);
                return 0;
            }
            catch
            {
                return 3;
            }
        }

        public static string FormatSize(long bytes)
        {
            if (bytes < 1024) return bytes + " B";
            double kb = bytes / 1024.0;
            if (kb < 1024) return kb.ToString("0.#", CultureInfo.InvariantCulture) + " KB";
            double mb = kb / 1024.0;
            if (mb < 1024) return mb.ToString("0.#", CultureInfo.InvariantCulture) + " MB";
            return (mb / 1024.0).ToString("0.##", CultureInfo.InvariantCulture) + " GB";
        }
    }
}
