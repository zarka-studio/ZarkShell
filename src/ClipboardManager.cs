using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Media.Imaging;

namespace AuraBar
{
    public class ClipboardEntry
    {
        public string Id { get; set; }
        public bool IsImage { get; set; }
        public string Text { get; set; }
        public string ImageBase64 { get; set; }
        public bool Pinned { get; set; }
        public long CapturedUtcTicks { get; set; }
    }

    public class FileShelfItem
    {
        public string Path { get; set; }
        public string Name { get; set; }
        public bool IsDirectory { get; set; }
        public long SizeBytes { get; set; }
    }

    /// <summary>
    /// DPAPI-encrypted (CurrentUser) local clipboard history supporting text, images, pin, and search.
    /// </summary>
    public static class ClipboardHistoryStore
    {
        public static volatile bool PersistToDisk = true;
        private static readonly string StorePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ZarkaShell", "clipboard.dat");
        private static readonly object _lock = new object();
        private const int MaxUnpinned = 20;
        private const int MaxUnpinnedImages = 5;
        private const int MaxImageBytes = 800 * 1024;

        public static List<ClipboardEntry> Load()
        {
            lock (_lock)
            {
                try
                {
                    if (!File.Exists(StorePath)) return new List<ClipboardEntry>();
                    byte[] protectedBytes = File.ReadAllBytes(StorePath);
                    byte[] rawBytes = ProtectedData.Unprotect(protectedBytes, null, DataProtectionScope.CurrentUser);
                    string json = Encoding.UTF8.GetString(rawBytes);
                    var ser = new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 };
                    var items = ser.Deserialize<List<ClipboardEntry>>(json);
                    if (items == null) return new List<ClipboardEntry>();
                    return items.Where(x => x != null && (!string.IsNullOrWhiteSpace(x.Text) || (x.IsImage && !string.IsNullOrEmpty(x.ImageBase64)))).ToList();
                }
                catch { return new List<ClipboardEntry>(); }
            }
        }

        public static void Save(List<ClipboardEntry> items)
        {
            if (!PersistToDisk) return;
            lock (_lock)
            {
                try
                {
                    string dir = Path.GetDirectoryName(StorePath);
                    Directory.CreateDirectory(dir);
                    var ser = new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 };
                    string json = ser.Serialize(items ?? new List<ClipboardEntry>());
                    byte[] rawBytes = Encoding.UTF8.GetBytes(json);
                    byte[] protectedBytes = ProtectedData.Protect(rawBytes, null, DataProtectionScope.CurrentUser);
                    string tmp = StorePath + ".tmp";
                    File.WriteAllBytes(tmp, protectedBytes);
                    if (File.Exists(StorePath))
                        File.Replace(tmp, StorePath, null, true);
                    else
                        File.Move(tmp, StorePath);
                }
                catch { }
            }
        }

        public static bool AddText(List<ClipboardEntry> items, string text)
        {
            if (items == null || string.IsNullOrWhiteSpace(text)) return false;
            if (text.Length > 4000) text = text.Substring(0, 4000);
            var existing = items.FirstOrDefault(x => !x.IsImage && string.Equals(x.Text, text, StringComparison.Ordinal));
            bool wasPinned = existing != null && existing.Pinned;
            if (existing != null) items.Remove(existing);

            items.Insert(0, new ClipboardEntry
            {
                Id = Guid.NewGuid().ToString("N"),
                IsImage = false,
                Text = text,
                Pinned = wasPinned,
                CapturedUtcTicks = DateTime.UtcNow.Ticks
            });
            TrimAndSort(items);
            Save(items);
            return true;
        }

        public static bool AddImage(List<ClipboardEntry> items, BitmapSource bmp)
        {
            if (items == null || bmp == null) return false;
            try
            {
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bmp));
                byte[] pngBytes;
                using (var ms = new MemoryStream())
                {
                    encoder.Save(ms);
                    pngBytes = ms.ToArray();
                }
                if (pngBytes.Length == 0 || pngBytes.Length > MaxImageBytes) return false;
                string b64 = Convert.ToBase64String(pngBytes);
                if (items.Count > 0 && items[0].IsImage && string.Equals(items[0].ImageBase64, b64, StringComparison.Ordinal))
                    return false;

                items.RemoveAll(x => x.IsImage && string.Equals(x.ImageBase64, b64, StringComparison.Ordinal) && !x.Pinned);
                items.Insert(0, new ClipboardEntry
                {
                    Id = Guid.NewGuid().ToString("N"),
                    IsImage = true,
                    Text = string.Format(L.T("Gambar {0}×{1}", "Image {0}×{1}"), bmp.PixelWidth, bmp.PixelHeight),
                    ImageBase64 = b64,
                    Pinned = false,
                    CapturedUtcTicks = DateTime.UtcNow.Ticks
                });
                TrimAndSort(items);
                Save(items);
                return true;
            }
            catch { return false; }
        }

        public static BitmapImage DecodeImage(string base64, int decodeWidth = 0)
        {
            if (string.IsNullOrEmpty(base64)) return null;
            try
            {
                byte[] bytes = Convert.FromBase64String(base64);
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                if (decodeWidth > 0) bmp.DecodePixelWidth = decodeWidth;
                bmp.StreamSource = new MemoryStream(bytes);
                bmp.EndInit();
                bmp.Freeze();
                return bmp;
            }
            catch { return null; }
        }

        public static void TrimAndSort(List<ClipboardEntry> items)
        {
            if (items == null) return;
            var pinned = items.Where(x => x.Pinned).ToList();
            var unpinned = new List<ClipboardEntry>();
            int imgCount = 0;
            foreach (var entry in items.Where(x => !x.Pinned))
            {
                if (unpinned.Count >= MaxUnpinned) break;
                if (entry.IsImage)
                {
                    if (imgCount >= MaxUnpinnedImages) continue;
                    imgCount++;
                }
                unpinned.Add(entry);
            }
            items.Clear();
            items.AddRange(pinned);
            items.AddRange(unpinned);
        }
    }

    /// <summary>
    /// Drag-and-drop File Shelf store for temporarily holding files across folder/app switches.
    /// </summary>
    public static class FileShelfStore
    {
        public static volatile bool PersistToDisk = true;
        private static readonly string ShelfPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ZarkaShell", "fileshelf.json");
        private static readonly object _lock = new object();

        public static List<FileShelfItem> Load()
        {
            lock (_lock)
            {
                try
                {
                    if (!File.Exists(ShelfPath)) return new List<FileShelfItem>();
                    string json = File.ReadAllText(ShelfPath, Encoding.UTF8);
                    var ser = new JavaScriptSerializer();
                    var list = ser.Deserialize<List<FileShelfItem>>(json);
                    if (list == null) return new List<FileShelfItem>();
                    return list.Where(x => x != null && !string.IsNullOrWhiteSpace(x.Path) && (File.Exists(x.Path) || Directory.Exists(x.Path))).ToList();
                }
                catch { return new List<FileShelfItem>(); }
            }
        }

        public static void Save(List<FileShelfItem> items)
        {
            if (!PersistToDisk) return;
            lock (_lock)
            {
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(ShelfPath));
                    var ser = new JavaScriptSerializer();
                    File.WriteAllText(ShelfPath, ser.Serialize(items ?? new List<FileShelfItem>()), Encoding.UTF8);
                }
                catch { }
            }
        }

        public static int AddPaths(List<FileShelfItem> items, IEnumerable<string> paths)
        {
            if (items == null || paths == null) return 0;
            int added = 0;
            foreach (var raw in paths)
            {
                if (string.IsNullOrWhiteSpace(raw)) continue;
                string p = raw.Trim();
                if (p.StartsWith(@"\\") || p.StartsWith("//") || !Path.IsPathRooted(p)) continue;
                bool isDir = Directory.Exists(p);
                bool isFile = !isDir && File.Exists(p);
                if (!isDir && !isFile) continue;
                if (items.Any(x => string.Equals(x.Path, p, StringComparison.OrdinalIgnoreCase))) continue;

                long len = 0;
                if (isFile) { try { len = new FileInfo(p).Length; } catch { } }
                items.Insert(0, new FileShelfItem
                {
                    Path = p,
                    Name = Path.GetFileName(p.TrimEnd('\\')),
                    IsDirectory = isDir,
                    SizeBytes = len
                });
                added++;
            }
            if (items.Count > 30) items.RemoveRange(30, items.Count - 30);
            if (added > 0) Save(items);
            return added;
        }
    }
}
