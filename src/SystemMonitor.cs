using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Net;
using System.Net.NetworkInformation;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace AuraBar
{
    public class WeatherDayForecast
    {
        public string DayLabel { get; set; }
        public string MinC { get; set; }
        public string MaxC { get; set; }
        public string Condition { get; set; }
    }

    public class WeatherInfo
    {
        public bool Loaded { get; set; }
        public string TempC { get; set; }
        public string FeelsLikeC { get; set; }
        public string Humidity { get; set; }
        public string WindKmph { get; set; }
        public string Condition { get; set; }
        public string City { get; set; }
        public string HighLow { get; set; }
        public bool IsNight { get; set; }
        public List<WeatherDayForecast> ForecastDays { get; set; }

        public WeatherInfo()
        {
            ForecastDays = new List<WeatherDayForecast>();
        }
    }

    public class PrayerTimesInfo
    {
        public bool Loaded { get; set; }
        public string DateKey { get; set; }
        public string City { get; set; }
        public Dictionary<string, TimeSpan> Timings { get; set; }

        public PrayerTimesInfo()
        {
            Timings = new Dictionary<string, TimeSpan>();
        }

        public string GetNextPrayerSummary()
        {
            if (!Loaded || Timings == null || Timings.Count == 0) return "";
            var now = DateTime.Now.TimeOfDay;
            string[] order = { "Subuh", "Dzuhur", "Ashar", "Maghrib", "Isya" };
            foreach (var name in order)
            {
                TimeSpan t;
                if (Timings.TryGetValue(name, out t) && t > now)
                {
                    var diff = t - now;
                    string rem = L.FormatRemainingCompact(diff);
                    return string.Format("{0} {1:00}:{2:00} ({3})", L.PrayerDisplayName(name), t.Hours, t.Minutes, rem);
                }
            }
            // Past Isya -> show tomorrow's Subuh
            TimeSpan subuh;
            if (Timings.TryGetValue("Subuh", out subuh))
                return string.Format("{0} {1:00}:{2:00}", L.PrayerDisplayName("Subuh"), subuh.Hours, subuh.Minutes);
            return "";
        }
    }

    public class DiskUsageInfo
    {
        public string Name { get; set; }
        public double UsedPercent { get; set; }
        public double UsedGB { get; set; }
        public double TotalGB { get; set; }
        public double FreeGB { get; set; }
    }

    public class RamProcessInfo
    {
        public int Pid { get; set; }
        public string Name { get; set; }
        public double RamMB { get; set; }
    }

    public class MediaStateInfo
    {
        public bool HasMedia { get; set; }
        public bool IsPlaying { get; set; }
        public string Title { get; set; }
        public string Artist { get; set; }
        public string Album { get; set; }
        public string SourceName { get; set; }
        public int SessionCount { get; set; }
        public bool CanSeek { get; set; }
        public TimeSpan Position { get; set; }
        public TimeSpan Duration { get; set; }
        public DateTimeOffset TimelineUpdatedAt { get; set; }
        public ImageSource Thumbnail { get; set; }
        public Color? DominantColor { get; set; }
    }

    public class SystemMonitor
    {
        private ulong _prevIdle;
        private ulong _prevKernel;
        private ulong _prevUser;
        private bool _cpuInit;

        private string _cachedWifi = "";
        private DateTime _lastWifiCheck = DateTime.MinValue;
        private int _cachedBrightness = 80;
        private DateTime _lastBrightnessCheck = DateTime.MinValue;
        private DateTime _lastWeatherCheck = DateTime.MinValue;
        private DateTime _lastPrayerCheck = DateTime.MinValue;
        private DateTime _lastDiskCheck = DateTime.MinValue;
        private readonly DateTime _sessionStart = DateTime.Now;
        private long _prevNetRecv;
        private long _prevNetSent;
        private DateTime _prevNetTime = DateTime.MinValue;
        private const int HistoryCap = 40;

        public List<double> CpuHistory { get; private set; }
        public List<double> RamHistory { get; private set; }
        public List<double> GpuHistory { get; private set; }
        public List<double> NetDownHistory { get; private set; }
        public List<double> NetUpHistory { get; private set; }
        public List<DiskUsageInfo> Drives { get; private set; }
        public string CpuModelName { get; private set; }
        public string GpuModelName { get; private set; }

        public WeatherInfo Weather { get; private set; }
        public PrayerTimesInfo PrayerTimes { get; private set; }
        public TimeSpan SessionDuration { get { return DateTime.Now - _sessionStart; } }
        public double DownloadKBps { get; private set; }
        public double UploadKBps { get; private set; }

        public static string FormatSpeed(double kbps)
        {
            if (kbps >= 1024.0) return string.Format("{0:0.0} MB/s", kbps / 1024.0);
            if (kbps >= 10.0) return string.Format("{0:0} KB/s", kbps);
            return string.Format("{0:0.0} KB/s", kbps);
        }

        public SystemMonitor()
        {
            Weather = new WeatherInfo { Loaded = false, TempC = "29°", Condition = "Cerah Berawan", City = "Lokal", HighLow = "31° / 24°", IsNight = DateTime.Now.Hour >= 18 || DateTime.Now.Hour < 6 };
            PrayerTimes = new PrayerTimesInfo();
            CpuHistory = new List<double>();
            RamHistory = new List<double>();
            GpuHistory = new List<double>();
            NetDownHistory = new List<double>();
            NetUpHistory = new List<double>();
            Drives = new List<DiskUsageInfo>();
            try
            {
                using (var k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0"))
                {
                    if (k != null) CpuModelName = ((k.GetValue("ProcessorNameString") as string) ?? "").Trim();
                }
            }
            catch { }
            if (string.IsNullOrEmpty(CpuModelName)) CpuModelName = Environment.ProcessorCount + "-Core Processor";

            try
            {
                using (var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}\0000"))
                {
                    if (k != null) GpuModelName = ((k.GetValue("DriverDesc") as string) ?? "").Trim();
                }
            }
            catch { }
            if (string.IsNullOrEmpty(GpuModelName)) GpuModelName = "GPU";
        }

        private static void PushHistory(List<double> list, double val)
        {
            if (list.Count == 0)
            {
                for (int i = 0; i < 12; i++) list.Add(val);
            }
            list.Add(val);
            while (list.Count > HistoryCap) list.RemoveAt(0);
        }

        private void RefreshDrives()
        {
            try
            {
                var result = new List<DiskUsageInfo>();
                foreach (var d in DriveInfo.GetDrives())
                {
                    if (!d.IsReady || d.DriveType != DriveType.Fixed) continue;
                    double tot = d.TotalSize / (1024.0 * 1024.0 * 1024.0);
                    double free = d.AvailableFreeSpace / (1024.0 * 1024.0 * 1024.0);
                    double used = Math.Max(0, tot - free);
                    double pct = tot > 0.01 ? (used / tot) * 100.0 : 0;
                    result.Add(new DiskUsageInfo
                    {
                        Name = d.Name.TrimEnd('\\'),
                        UsedPercent = Math.Max(0, Math.Min(100, pct)),
                        UsedGB = used,
                        TotalGB = tot,
                        FreeGB = free
                    });
                }
                Drives = result;
            }
            catch { }
        }

        public void RefreshPrayerTimesIfNeeded(string preferredCity, bool force = false)
        {
            string today = DateTime.Today.ToString("yyyy-MM-dd");
            if (!force && PrayerTimes.Loaded && PrayerTimes.DateKey == today) return;
            if (!force && (DateTime.Now - _lastPrayerCheck).TotalMinutes < 10) return;
            if (!IsOnline) return;
            _lastPrayerCheck = DateTime.Now;
            string city = !string.IsNullOrWhiteSpace(preferredCity)
                ? preferredCity.Trim()
                : (Weather != null && Weather.Loaded && !string.IsNullOrWhiteSpace(Weather.City) && Weather.City != "Lokal" ? Weather.City : "Jakarta");
            Task.Run(() => FetchPrayerTimesWorker(city, today));
        }

        private class TimeoutWebClient : WebClient
        {
            private readonly int _timeoutMs;
            public TimeoutWebClient(int timeoutMs = 8000)
            {
                _timeoutMs = timeoutMs;
                Encoding = System.Text.Encoding.UTF8;
            }
            protected override WebRequest GetWebRequest(Uri address)
            {
                var req = base.GetWebRequest(address);
                if (req != null) req.Timeout = _timeoutMs;
                return req;
            }
        }

        private void FetchPrayerTimesWorker(string city, string today)
        {
            try
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
                if (!TryFetchPrayerForCity(city, today) && !string.Equals(city, "Jakarta", StringComparison.OrdinalIgnoreCase))
                {
                    if (!TryFetchPrayerByAddress(city + ", Indonesia", city, today))
                        TryFetchPrayerForCity("Jakarta", today);
                }
            }
            catch { }
        }

        private bool TryFetchPrayerByAddress(string address, string displayCity, string today)
        {
            try
            {
                using (var wc = new TimeoutWebClient(8000))
                {
                    wc.Headers.Add("User-Agent", "ZarkaShell/1.0");
                    string url = "https://api.aladhan.com/v1/timingsByAddress?address=" + Uri.EscapeDataString(address) + "&method=20";
                    return ParseAndStorePrayerJson(wc.DownloadString(url), displayCity, today);
                }
            }
            catch { return false; }
        }

        private bool TryFetchPrayerForCity(string city, string today)
        {
            try
            {
                using (var wc = new TimeoutWebClient(8000))
                {
                    wc.Headers.Add("User-Agent", "ZarkaShell/1.0");
                    // Method 20 = Kemenag RI (Kementerian Agama Republik Indonesia)
                    string url = "https://api.aladhan.com/v1/timingsByCity?city=" + Uri.EscapeDataString(city) + "&country=Indonesia&method=20";
                    return ParseAndStorePrayerJson(wc.DownloadString(url), city, today);
                }
            }
            catch { }
            return false;
        }

        private bool ParseAndStorePrayerJson(string json, string city, string today)
        {
            var ser = new JavaScriptSerializer();
            var root = ser.DeserializeObject(json) as Dictionary<string, object>;
            if (root == null || !root.ContainsKey("data")) return false;
            var data = root["data"] as Dictionary<string, object>;
            if (data == null || !data.ContainsKey("timings")) return false;
            var tMap = data["timings"] as Dictionary<string, object>;
            if (tMap == null) return false;

            var parsed = new Dictionary<string, TimeSpan>();
            TryAddPrayer(tMap, "Fajr", "Subuh", parsed);
            TryAddPrayer(tMap, "Dhuhr", "Dzuhur", parsed);
            TryAddPrayer(tMap, "Asr", "Ashar", parsed);
            TryAddPrayer(tMap, "Maghrib", "Maghrib", parsed);
            TryAddPrayer(tMap, "Isha", "Isya", parsed);

            if (parsed.Count >= 5)
            {
                PrayerTimes = new PrayerTimesInfo
                {
                    Loaded = true,
                    DateKey = today,
                    City = city,
                    Timings = parsed
                };
                return true;
            }
            return false;
        }

        private static void TryAddPrayer(Dictionary<string, object> raw, string apiKey, string idName, Dictionary<string, TimeSpan> dst)
        {
            if (!raw.ContainsKey(apiKey) || raw[apiKey] == null) return;
            string s = raw[apiKey].ToString().Trim();
            int sp = s.IndexOf(' ');
            if (sp > 0) s = s.Substring(0, sp);
            TimeSpan ts;
            if (TimeSpan.TryParse(s, System.Globalization.CultureInfo.InvariantCulture, out ts)) dst[idName] = ts;
        }

        public void RefreshWeatherIfNeeded(string preferredCity, bool force = false)
        {
            if (!force && (DateTime.Now - _lastWeatherCheck).TotalMinutes < 30 && Weather.Loaded) return;
            if (!IsOnline) return;
            _lastWeatherCheck = DateTime.Now;
            Task.Run(() => FetchWeatherWorker(preferredCity));
        }

        public static string TranslateWeatherCondition(string raw)
        {
            return L.WeatherCondition(raw);
        }

        private void FetchWeatherWorker(string preferredCity)
        {
            try
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
                using (var wc = new TimeoutWebClient(8000))
                {
                    wc.Headers.Add("User-Agent", "ZarkaShell/1.0");
                    string loc = string.IsNullOrWhiteSpace(preferredCity) ? "" : Uri.EscapeDataString(preferredCity.Trim());
                    string url = "https://wttr.in/" + loc + "?format=j1";
                    string json = wc.DownloadString(url);
                    var ser = new JavaScriptSerializer();
                    var root = ser.DeserializeObject(json) as Dictionary<string, object>;
                    if (root == null || !root.ContainsKey("current_condition")) return;

                    var curArr = root["current_condition"] as object[];
                    if (curArr == null || curArr.Length == 0) return;
                    var cur = curArr[0] as Dictionary<string, object>;
                    if (cur == null) return;

                    string tempC = (cur.ContainsKey("temp_C") && cur["temp_C"] != null) ? cur["temp_C"].ToString() + "°" : "29°";
                    string desc = "Cerah";
                    if (cur.ContainsKey("weatherDesc"))
                    {
                        var dArr = cur["weatherDesc"] as object[];
                        if (dArr != null && dArr.Length > 0)
                        {
                            var dObj = dArr[0] as Dictionary<string, object>;
                            if (dObj != null && dObj.ContainsKey("value") && dObj["value"] != null) desc = dObj["value"].ToString().Trim();
                        }
                    }

                    string city = preferredCity;
                    string region = "";
                    if (string.IsNullOrWhiteSpace(city) && root.ContainsKey("nearest_area"))
                    {
                        var aArr = root["nearest_area"] as object[];
                        if (aArr != null && aArr.Length > 0)
                        {
                            var aObj = aArr[0] as Dictionary<string, object>;
                            if (aObj != null && aObj.ContainsKey("areaName"))
                            {
                                var nArr = aObj["areaName"] as object[];
                                if (nArr != null && nArr.Length > 0)
                                {
                                    var nObj = nArr[0] as Dictionary<string, object>;
                                    if (nObj != null && nObj.ContainsKey("value") && nObj["value"] != null) city = nObj["value"].ToString().Trim();
                                }
                            }
                            if (aObj != null && aObj.ContainsKey("region"))
                            {
                                var rArr = aObj["region"] as object[];
                                if (rArr != null && rArr.Length > 0)
                                {
                                    var rObj = rArr[0] as Dictionary<string, object>;
                                    if (rObj != null && rObj.ContainsKey("value") && rObj["value"] != null) region = rObj["value"].ToString().Trim();
                                }
                            }
                        }
                    }

                    string hiLo = "";
                    var forecastList = new List<WeatherDayForecast>();
                    if (root.ContainsKey("weather"))
                    {
                        var wArr = root["weather"] as object[];
                        if (wArr != null && wArr.Length > 0)
                        {
                            var idCult = System.Globalization.CultureInfo.GetCultureInfo("id-ID");
                            for (int i = 0; i < Math.Min(3, wArr.Length); i++)
                            {
                                var wd = wArr[i] as Dictionary<string, object>;
                                if (wd == null) continue;
                                string minC = (wd.ContainsKey("mintempC") && wd["mintempC"] != null) ? wd["mintempC"].ToString() : "--";
                                string maxC = (wd.ContainsKey("maxtempC") && wd["maxtempC"] != null) ? wd["maxtempC"].ToString() : "--";
                                if (i == 0) hiLo = maxC + "° / " + minC + "°";

                                string dayLbl = i == 0 ? L.T("Hari Ini", "Today") : (i == 1 ? L.T("Besok", "Tomorrow") : L.T("Lusa", "In 2 Days"));
                                if (wd.ContainsKey("date") && wd["date"] != null)
                                {
                                    DateTime parsedDt;
                                    if (DateTime.TryParse(wd["date"].ToString(), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out parsedDt) && i >= 2)
                                        dayLbl = parsedDt.ToString("dddd", L.Culture);
                                }

                                string dayCond = desc;
                                if (wd.ContainsKey("hourly"))
                                {
                                    var hArr = wd["hourly"] as object[];
                                    if (hArr != null && hArr.Length > 4)
                                    {
                                        var mid = hArr[4] as Dictionary<string, object>;
                                        if (mid != null && mid.ContainsKey("weatherDesc"))
                                        {
                                            var hd = mid["weatherDesc"] as object[];
                                            if (hd != null && hd.Length > 0)
                                            {
                                                var hObj = hd[0] as Dictionary<string, object>;
                                                if (hObj != null && hObj.ContainsKey("value") && hObj["value"] != null)
                                                    dayCond = hObj["value"].ToString().Trim();
                                            }
                                        }
                                    }
                                }

                                forecastList.Add(new WeatherDayForecast
                                {
                                    DayLabel = dayLbl,
                                    MinC = minC + "°",
                                    MaxC = maxC + "°",
                                    Condition = TranslateWeatherCondition(dayCond)
                                });
                            }
                        }
                    }

                    string feels = (cur.ContainsKey("FeelsLikeC") && cur["FeelsLikeC"] != null) ? cur["FeelsLikeC"].ToString() + "°" : tempC;
                    string hum = (cur.ContainsKey("humidity") && cur["humidity"] != null) ? cur["humidity"].ToString() + "%" : "--";
                    string wind = (cur.ContainsKey("windspeedKmph") && cur["windspeedKmph"] != null) ? cur["windspeedKmph"].ToString() + " km/j" : "--";

                    Weather = new WeatherInfo
                    {
                        Loaded = true,
                        TempC = tempC,
                        FeelsLikeC = feels,
                        Humidity = hum,
                        WindKmph = wind,
                        Condition = TranslateWeatherCondition(desc),
                        City = string.IsNullOrWhiteSpace(city) ? "Lokal" : city,
                        HighLow = hiLo,
                        IsNight = DateTime.Now.Hour >= 18 || DateTime.Now.Hour < 6,
                        ForecastDays = forecastList
                    };

                    // Once real IP city is detected on any user's PC, align Prayer Times automatically if user hasn't set a custom city
                    if (string.IsNullOrWhiteSpace(preferredCity) && !string.IsNullOrWhiteSpace(city) &&
                        !string.Equals(PrayerTimes.City, city, StringComparison.OrdinalIgnoreCase))
                    {
                        string queryAddr = !string.IsNullOrWhiteSpace(region) ? (city + ", " + region + ", Indonesia") : (city + ", Indonesia");
                        Task.Run(() =>
                        {
                            string today = DateTime.Today.ToString("yyyy-MM-dd");
                            if (!TryFetchPrayerForCity(city, today) && !TryFetchPrayerByAddress(queryAddr, city, today))
                                TryFetchPrayerForCity("Jakarta", today);
                        });
                    }
                }
            }
            catch { }
        }

        public double CpuPercent { get; private set; }
        public double RamPercent { get; private set; }
        public double RamUsedGB { get; private set; }
        public double RamTotalGB { get; private set; }
        public double GpuPercent { get; private set; }
        public bool HasGpuSensor { get; private set; }
        public double CpuTempC { get; private set; }
        public bool HasTempSensor { get; private set; }
        public int BatteryPercent { get; private set; }
        public bool IsCharging { get; private set; }
        public bool HasBattery { get; private set; }
        public string BatteryRemainingText { get; private set; }
        public bool IsOnline { get; private set; }
        public string WifiName { get { return _cachedWifi == "__CONNECTED__" ? L.T("Terhubung", "Connected") : _cachedWifi; } }
        public int BrightnessPercent { get { return _cachedBrightness; } }

        private DateTime _lastGpuCheck = DateTime.MinValue;
        private DateTime _lastGpuEnum = DateTime.MinValue;
        private DateTime _lastTempCheck = DateTime.MinValue;
        private volatile bool _hwSensorBusy;
        private readonly Dictionary<string, PerformanceCounter> _gpuCounters = new Dictionary<string, PerformanceCounter>();
        private bool _gpuCategoryChecked;
        private bool _gpuCategoryExists;

        public void UpdateMetrics()
        {
            // 1. CPU via GetSystemTimes (super lightweight!)
            NativeMethods.FILETIME idle, kernel, user;
            if (NativeMethods.GetSystemTimes(out idle, out kernel, out user))
            {
                ulong i = idle.ToUInt64();
                ulong k = kernel.ToUInt64();
                ulong u = user.ToUInt64();
                if (_cpuInit)
                {
                    ulong dIdle = i - _prevIdle;
                    ulong dKernel = k - _prevKernel;
                    ulong dUser = u - _prevUser;
                    ulong total = dKernel + dUser;
                    if (total > 0)
                    {
                        double pct = (1.0 - ((double)dIdle / total)) * 100.0;
                        CpuPercent = Math.Max(0, Math.Min(100, pct));
                    }
                }
                _prevIdle = i;
                _prevKernel = k;
                _prevUser = u;
                _cpuInit = true;
            }

            // 2. RAM via GlobalMemoryStatusEx
            var mem = new NativeMethods.MEMORYSTATUSEX();
            if (NativeMethods.GlobalMemoryStatusEx(mem))
            {
                RamPercent = mem.dwMemoryLoad;
                RamTotalGB = mem.ullTotalPhys / (1024.0 * 1024.0 * 1024.0);
                RamUsedGB = (mem.ullTotalPhys - mem.ullAvailPhys) / (1024.0 * 1024.0 * 1024.0);
            }

            // 3. Battery
            var ps = SystemInformation.PowerStatus;
            HasBattery = (ps.BatteryChargeStatus & BatteryChargeStatus.NoSystemBattery) == 0;
            BatteryPercent = (int)Math.Round(ps.BatteryLifePercent * 100.0);
            if (BatteryPercent > 100) BatteryPercent = 100;
            IsCharging = ps.PowerLineStatus == PowerLineStatus.Online;
            if (!HasBattery) BatteryRemainingText = L.T("Daya AC (Desktop)", "AC Power (Desktop)");
            else if (IsCharging) BatteryRemainingText = BatteryPercent >= 99 ? L.T("Baterai Penuh · Daya AC", "Fully Charged · AC Power") : L.T("Mengisi daya · Terhubung AC", "Charging · AC Power");
            else if (ps.BatteryLifeRemaining > 60)
            {
                var rem = TimeSpan.FromSeconds(ps.BatteryLifeRemaining);
                BatteryRemainingText = L.T("Mode Baterai · ~" + L.FormatHoursMinutes((int)rem.TotalHours, rem.Minutes) + " tersisa",
                    "On Battery · ~" + L.FormatHoursMinutes((int)rem.TotalHours, rem.Minutes) + " left");
            }
            else
            {
                BatteryRemainingText = L.T("Mode Baterai", "On Battery");
            }

            // 4. Network + Live Download/Upload Speed
            IsOnline = NetworkInterface.GetIsNetworkAvailable();
            try
            {
                long totalRecv = 0, totalSent = 0;
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                        ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                    try
                    {
                        var st = ni.GetIPStatistics();
                        totalRecv += st.BytesReceived;
                        totalSent += st.BytesSent;
                    }
                    catch { }
                }
                var now = DateTime.Now;
                if (_prevNetTime != DateTime.MinValue)
                {
                    double secs = (now - _prevNetTime).TotalSeconds;
                    if (secs > 0.3)
                    {
                        if (totalRecv >= _prevNetRecv && totalSent >= _prevNetSent)
                        {
                            DownloadKBps = ((totalRecv - _prevNetRecv) / 1024.0) / secs;
                            UploadKBps = ((totalSent - _prevNetSent) / 1024.0) / secs;
                        }
                        else
                        {
                            DownloadKBps = 0;
                            UploadKBps = 0;
                        }
                    }
                }
                _prevNetRecv = totalRecv;
                _prevNetSent = totalSent;
                _prevNetTime = now;
            }
            catch { }

            if ((DateTime.Now - _lastWifiCheck).TotalSeconds > 60)
            {
                _lastWifiCheck = DateTime.Now;
                Task.Run(() => RefreshWifiName());
            }

            // 5. Brightness & Drives (poll lazily every 30s so zero WMI/disk spam)
            if ((DateTime.Now - _lastBrightnessCheck).TotalSeconds > 30)
            {
                _lastBrightnessCheck = DateTime.Now;
                Task.Run(() => RefreshBrightness());
            }
            if ((DateTime.Now - _lastDiskCheck).TotalSeconds > 30 || Drives.Count == 0)
            {
                _lastDiskCheck = DateTime.Now;
                RefreshDrives();
            }

            // 6. Append rolling sparkline history points + throttled GPU/Thermal sensor poll
            PushHistory(CpuHistory, CpuPercent);
            PushHistory(RamHistory, RamPercent);
            PushHistory(GpuHistory, GpuPercent);
            PushHistory(NetDownHistory, DownloadKBps);
            PushHistory(NetUpHistory, UploadKBps);

            if (!_hwSensorBusy && ((DateTime.Now - _lastGpuCheck).TotalSeconds >= 4 || (DateTime.Now - _lastTempCheck).TotalSeconds >= 8))
            {
                _hwSensorBusy = true;
                Task.Run(() => RefreshHardwareSensorsWorker());
            }
        }

        private void RefreshHardwareSensorsWorker()
        {
            try
            {
                var now = DateTime.Now;
                if ((now - _lastGpuCheck).TotalSeconds >= 4)
                {
                    _lastGpuCheck = now;
                    SampleGpuUtilization(now);
                }
                if ((now - _lastTempCheck).TotalSeconds >= 8)
                {
                    _lastTempCheck = now;
                    SampleThermalSensor();
                }
            }
            catch { }
            finally { _hwSensorBusy = false; }
        }

        private void SampleGpuUtilization(DateTime now)
        {
            try
            {
                if (!_gpuCategoryChecked)
                {
                    _gpuCategoryChecked = true;
                    _gpuCategoryExists = PerformanceCounterCategory.Exists("GPU Engine");
                }
                if (!_gpuCategoryExists)
                {
                    HasGpuSensor = false;
                    return;
                }

                if ((now - _lastGpuEnum).TotalSeconds >= 12 || _gpuCounters.Count == 0)
                {
                    _lastGpuEnum = now;
                    var cat = new PerformanceCounterCategory("GPU Engine");
                    string[] names = cat.GetInstanceNames();
                    var activeSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < names.Length; i++)
                    {
                        string inst = names[i];
                        if (inst.IndexOf("engtype_3D", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            inst.IndexOf("engtype_Compute", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            inst.IndexOf("engtype_VideoDecode", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            activeSet.Add(inst);
                            if (!_gpuCounters.ContainsKey(inst) && _gpuCounters.Count < 80)
                            {
                                try
                                {
                                    var pc = new PerformanceCounter("GPU Engine", "Utilization Percentage", inst, true);
                                    pc.NextValue();
                                    _gpuCounters[inst] = pc;
                                }
                                catch { }
                            }
                        }
                    }

                    var stale = _gpuCounters.Keys.Where(k => !activeSet.Contains(k)).ToList();
                    foreach (var s in stale)
                    {
                        try { _gpuCounters[s].Dispose(); } catch { }
                        _gpuCounters.Remove(s);
                    }
                }

                double sum = 0;
                foreach (var kv in _gpuCounters.ToList())
                {
                    try { sum += kv.Value.NextValue(); }
                    catch { }
                }
                GpuPercent = Math.Max(0, Math.Min(100, sum));
                HasGpuSensor = _gpuCounters.Count > 0;
            }
            catch
            {
                HasGpuSensor = false;
            }
        }

        private void SampleThermalSensor()
        {
            double maxC = 0;
            bool found = false;

            try
            {
                using (var searcher = new ManagementObjectSearcher(@"root\WMI", "SELECT CurrentTemperature FROM MSAcpi_ThermalZoneTemperature"))
                using (var results = searcher.Get())
                {
                    foreach (ManagementObject obj in results)
                    {
                        using (obj)
                        {
                            object val = obj["CurrentTemperature"];
                            if (val == null) continue;
                            double c = (Convert.ToDouble(val) - 2732.0) / 10.0;
                            if (c >= 15.0 && c <= 115.0)
                            {
                                if (!found || c > maxC) maxC = c;
                                found = true;
                            }
                        }
                    }
                }
            }
            catch { }

            if (!found)
            {
                try
                {
                    using (var searcher = new ManagementObjectSearcher(@"root\cimv2", "SELECT HighPrecisionTemperature, Temperature FROM Win32_PerfFormattedData_Counters_ThermalZoneInformation"))
                    using (var results = searcher.Get())
                    {
                        foreach (ManagementObject obj in results)
                        {
                            using (obj)
                            {
                                object hp = obj["HighPrecisionTemperature"];
                                object tp = obj["Temperature"];
                                double c = 0;
                                if (hp != null && Convert.ToDouble(hp) > 2000)
                                    c = (Convert.ToDouble(hp) - 2732.0) / 10.0;
                                else if (tp != null && Convert.ToDouble(tp) > 200)
                                    c = Convert.ToDouble(tp) - 273.15;

                                if (c >= 15.0 && c <= 115.0)
                                {
                                    if (!found || c > maxC) maxC = c;
                                    found = true;
                                }
                            }
                        }
                    }
                }
                catch { }
            }

            HasTempSensor = found;
            if (found) CpuTempC = Math.Round(maxC, 1);
        }

        private void RefreshWifiName()
        {
            try
            {
                if (!NetworkInterface.GetIsNetworkAvailable())
                {
                    _cachedWifi = "Offline";
                    return;
                }
                var psi = new ProcessStartInfo("netsh", "wlan show interfaces")
                {
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    RedirectStandardOutput = true
                };
                using (var p = Process.Start(psi))
                {
                    if (p == null) { _cachedWifi = "__CONNECTED__"; return; }
                    var readTask = p.StandardOutput.ReadToEndAsync();
                    if (!p.WaitForExit(1800))
                    {
                        try { p.Kill(); } catch { }
                        _cachedWifi = "__CONNECTED__";
                        return;
                    }
                    string outStr = readTask.Wait(500) ? readTask.Result : "";
                    foreach (var line in outStr.Split('\n'))
                    {
                        string trimmed = line.Trim();
                        if (trimmed.StartsWith("SSID") && !trimmed.StartsWith("BSSID"))
                        {
                            int idx = trimmed.IndexOf(':');
                            if (idx > 0)
                            {
                                string ssid = trimmed.Substring(idx + 1).Trim();
                                if (!string.IsNullOrEmpty(ssid))
                                {
                                    _cachedWifi = ssid;
                                    return;
                                }
                            }
                        }
                    }
                }
                _cachedWifi = "__CONNECTED__";
            }
            catch
            {
                _cachedWifi = IsOnline ? "Online" : "Offline";
            }
        }

        public void RefreshBrightness()
        {
            try
            {
                using (var searcher = new ManagementObjectSearcher("root\\WMI", "SELECT CurrentBrightness FROM WmiMonitorBrightness"))
                using (var results = searcher.Get())
                {
                    foreach (ManagementObject obj in results)
                    {
                        using (obj)
                        {
                            _cachedBrightness = Convert.ToInt32(obj["CurrentBrightness"]);
                            break;
                        }
                    }
                }
            }
            catch { }
        }

        public void SetBrightness(int level)
        {
            if (level < 5) level = 5;
            if (level > 100) level = 100;
            _cachedBrightness = level;
            _lastBrightnessCheck = DateTime.Now;

            Task.Run(() =>
            {
                try
                {
                    using (var searcher = new ManagementObjectSearcher("root\\WMI", "SELECT * FROM WmiMonitorBrightnessMethods"))
                    using (var results = searcher.Get())
                    {
                        foreach (ManagementObject obj in results)
                        {
                            using (obj)
                            {
                                obj.InvokeMethod("WmiSetBrightness", new object[] { (uint)1, (byte)level });
                                break;
                            }
                        }
                    }
                }
                catch { }
            });
        }

        public static List<RamProcessInfo> GetTopRamProcesses(int count)
        {
            var dict = new Dictionary<string, RamProcessInfo>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (var p in Process.GetProcesses())
                {
                    try
                    {
                        double mb = p.WorkingSet64 / (1024.0 * 1024.0);
                        if (mb < 15) continue;
                        string name = p.ProcessName;
                        if (name == "Idle" || name == "System" || name == "Memory Compression" || name == "ZarkaShell" || name == "AuraBar") continue;

                        RamProcessInfo existing;
                        if (dict.TryGetValue(name, out existing))
                        {
                            existing.RamMB += mb;
                        }
                        else
                        {
                            dict[name] = new RamProcessInfo { Pid = p.Id, Name = name, RamMB = mb };
                        }
                    }
                    catch { }
                    finally { p.Dispose(); }
                }
            }
            catch { }

            return dict.Values.OrderByDescending(x => x.RamMB).Take(count).ToList();
        }

        public static bool IsAutoStartEnabled()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", false))
                {
                    return key != null && key.GetValue("ZarkaShell") != null;
                }
            }
            catch { return false; }
        }

        public static void SetAutoStart(bool enable)
        {
            try
            {
                string exe;
                using (var curProc = Process.GetCurrentProcess())
                {
                    exe = curProc.MainModule.FileName;
                }
                using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
                {
                    if (key != null)
                    {
                        key.DeleteValue("AuraBar", false);
                        if (enable) key.SetValue("ZarkaShell", "\"" + exe + "\"");
                        else key.DeleteValue("ZarkaShell", false);
                    }
                }

                // Also sync Instant Logon Scheduled Task via XML (preserves laptop battery launch + unlimited runtime!)
                Task.Run(() =>
                {
                    try
                    {
                        var delOld = new ProcessStartInfo("schtasks.exe", "/Delete /F /TN \"AuraBar_InstantLogon\"") { CreateNoWindow = true, UseShellExecute = false };
                        using (var po = Process.Start(delOld)) { if (po != null) po.WaitForExit(2000); }

                        if (enable)
                        {
                            string userId = Environment.UserDomainName + "\\" + Environment.UserName;
                            string xmlEscExe = System.Security.SecurityElement.Escape(exe);
                            string xmlEscUser = System.Security.SecurityElement.Escape(userId);
                            string xml =
                                "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n" +
                                "<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\r\n" +
                                "  <Triggers><LogonTrigger><Enabled>true</Enabled><UserId>" + xmlEscUser + "</UserId></LogonTrigger></Triggers>\r\n" +
                                "  <Principals><Principal id=\"Author\"><UserId>" + xmlEscUser + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal></Principals>\r\n" +
                                "  <Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><ExecutionTimeLimit>PT0S</ExecutionTimeLimit><Priority>4</Priority></Settings>\r\n" +
                                "  <Actions Context=\"Author\"><Exec><Command>" + xmlEscExe + "</Command></Exec></Actions>\r\n" +
                                "</Task>";
                            string privateDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ZarkaShell");
                            Directory.CreateDirectory(privateDir);
                            string tmpXml = Path.Combine(privateDir, "task_" + Guid.NewGuid().ToString("N") + ".xml");
                            File.WriteAllText(tmpXml, xml, System.Text.Encoding.Unicode);
                            try
                            {
                                var psi = new ProcessStartInfo("schtasks.exe", "/Create /F /TN \"ZarkaShell_InstantLogon\" /XML \"" + tmpXml + "\"") { CreateNoWindow = true, UseShellExecute = false };
                                using (var p = Process.Start(psi)) { if (p != null) p.WaitForExit(4000); }
                            }
                            finally { try { File.Delete(tmpXml); } catch { } }
                        }
                        else
                        {
                            var psi = new ProcessStartInfo("schtasks.exe", "/Delete /F /TN \"ZarkaShell_InstantLogon\"") { CreateNoWindow = true, UseShellExecute = false };
                            using (var p = Process.Start(psi)) { if (p != null) p.WaitForExit(4000); }
                        }
                    }
                    catch { }
                });
            }
            catch { }
        }

        public static bool IsWindowsDarkMode()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", false))
                {
                    if (key == null) return true;
                    object val = key.GetValue("AppsUseLightTheme");
                    return val != null && Convert.ToInt32(val) == 0;
                }
            }
            catch { return true; }
        }

        public static void ToggleWindowsDarkMode()
        {
            try
            {
                bool currentlyDark = IsWindowsDarkMode();
                int nextVal = currentlyDark ? 1 : 0;
                using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", true))
                {
                    if (key != null)
                    {
                        key.SetValue("AppsUseLightTheme", nextVal, RegistryValueKind.DWord);
                        key.SetValue("SystemUsesLightTheme", nextVal, RegistryValueKind.DWord);
                    }
                }
            }
            catch { }
        }

        // WinRT SMTC Media Info + Real Timeline/Seek + Multi-Session Picker + Crisp 192px Album Art
        private static GlobalSystemMediaTransportControlsSessionManager _smtcManager;
        private static GlobalSystemMediaTransportControlsSession _activeSession;
        private static int _preferredSessionOffset = 0;
        private static string _cachedThumbKey = "";
        private static ImageSource _cachedThumbImg;
        private static Color? _cachedThumbColor;

        private static string FriendlySourceName(string appId)
        {
            if (string.IsNullOrWhiteSpace(appId)) return "MEDIA";
            string s = appId.ToLowerInvariant();
            if (s.Contains("spotify")) return "SPOTIFY";
            if (s.Contains("chrome")) return "CHROME";
            if (s.Contains("msedge") || s.Contains("edge")) return "EDGE";
            if (s.Contains("firefox")) return "FIREFOX";
            if (s.Contains("brave")) return "BRAVE";
            if (s.Contains("opera")) return "OPERA";
            if (s.Contains("zunemusic") || s.Contains("mediaplayer")) return "MEDIA PLAYER";
            if (s.Contains("vlc")) return "VLC";
            if (s.Contains("applemusic")) return "APPLE MUSIC";
            if (s.Contains("foobar")) return "FOOBAR2000";
            if (s.Contains("musicbee")) return "MUSICBEE";
            string clean = appId;
            int bang = clean.IndexOf('!');
            if (bang > 0) clean = clean.Substring(0, bang);
            int slash = clean.LastIndexOfAny(new[] { '\\', '/' });
            if (slash >= 0 && slash + 1 < clean.Length) clean = clean.Substring(slash + 1);
            if (clean.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) clean = clean.Substring(0, clean.Length - 4);
            int underscore = clean.IndexOf('_');
            if (underscore > 2) clean = clean.Substring(0, underscore);
            if (clean.Length > 14) clean = clean.Substring(0, 14);
            return clean.ToUpperInvariant();
        }

        public static void CycleMediaSession()
        {
            _preferredSessionOffset++;
        }

        private static async Task<GlobalSystemMediaTransportControlsSession> ResolveActiveSessionAsync()
        {
            try
            {
                if (_smtcManager == null)
                    _smtcManager = await AwaitWinRt(GlobalSystemMediaTransportControlsSessionManager.RequestAsync());
                if (_smtcManager == null) return null;

                var sessions = _smtcManager.GetSessions();
                if (sessions == null || sessions.Count == 0)
                {
                    _activeSession = _smtcManager.GetCurrentSession();
                    return _activeSession;
                }

                // If user cycled sessions explicitly and multiple exist, honor selection
                if (sessions.Count > 1 && _preferredSessionOffset > 0)
                {
                    _activeSession = sessions[_preferredSessionOffset % sessions.Count];
                    return _activeSession;
                }

                // Prefer actively Playing session first
                for (int i = 0; i < sessions.Count; i++)
                {
                    try
                    {
                        var pb = sessions[i].GetPlaybackInfo();
                        if (pb != null && pb.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
                        {
                            _activeSession = sessions[i];
                            return _activeSession;
                        }
                    }
                    catch { }
                }

                _activeSession = _smtcManager.GetCurrentSession() ?? sessions[0];
                return _activeSession;
            }
            catch
            {
                // Self-heal SMTC manager if Explorer / Windows Audio service restarted
                _smtcManager = null;
                _activeSession = null;
                return null;
            }
        }

        public static async Task<bool> MediaTogglePlayPauseAsync()
        {
            try
            {
                var session = await ResolveActiveSessionAsync();
                if (session != null)
                {
                    bool ok = await AwaitWinRt(session.TryTogglePlayPauseAsync());
                    if (ok) return true;
                }
            }
            catch { }
            NativeMethods.SendMediaKey(NativeMethods.VK_MEDIA_PLAY_PAUSE);
            return false;
        }

        public static async Task<bool> MediaSkipNextAsync()
        {
            try
            {
                var session = await ResolveActiveSessionAsync();
                if (session != null)
                {
                    bool ok = await AwaitWinRt(session.TrySkipNextAsync());
                    if (ok) return true;
                }
            }
            catch { }
            NativeMethods.SendMediaKey(NativeMethods.VK_MEDIA_NEXT_TRACK);
            return false;
        }

        public static async Task<bool> MediaSkipPreviousAsync()
        {
            try
            {
                var session = await ResolveActiveSessionAsync();
                if (session != null)
                {
                    bool ok = await AwaitWinRt(session.TrySkipPreviousAsync());
                    if (ok) return true;
                }
            }
            catch { }
            NativeMethods.SendMediaKey(NativeMethods.VK_MEDIA_PREV_TRACK);
            return false;
        }

        public static async Task<bool> MediaSeekAsync(TimeSpan targetPosition)
        {
            try
            {
                var session = await ResolveActiveSessionAsync();
                if (session != null)
                {
                    long ticks = Math.Max(0, targetPosition.Ticks);
                    return await AwaitWinRt(session.TryChangePlaybackPositionAsync(ticks));
                }
            }
            catch { }
            return false;
        }

        private static Color? ExtractDominantColor(byte[] imgBytes)
        {
            try
            {
                using (var ms = new MemoryStream(imgBytes))
                using (var bmp = new System.Drawing.Bitmap(ms))
                {
                    long rSum = 0, gSum = 0, bSum = 0, count = 0;
                    int stepX = Math.Max(1, bmp.Width / 8);
                    int stepY = Math.Max(1, bmp.Height / 8);
                    for (int y = stepY; y < bmp.Height - stepY; y += stepY)
                    {
                        for (int x = stepX; x < bmp.Width - stepX; x += stepX)
                        {
                            var px = bmp.GetPixel(x, y);
                            // Favor vibrant mid-bright pixels (skip pure black/white)
                            int max = Math.Max(px.R, Math.Max(px.G, px.B));
                            int min = Math.Min(px.R, Math.Min(px.G, px.B));
                            if (max < 35 || min > 230) continue;
                            int weight = (max - min) > 40 ? 3 : 1;
                            rSum += px.R * weight;
                            gSum += px.G * weight;
                            bSum += px.B * weight;
                            count += weight;
                        }
                    }
                    if (count == 0) return null;
                    byte r = (byte)Math.Min(210, Math.Max(30, rSum / count));
                    byte g = (byte)Math.Min(210, Math.Max(30, gSum / count));
                    byte b = (byte)Math.Min(210, Math.Max(30, bSum / count));
                    return Color.FromRgb(r, g, b);
                }
            }
            catch { return null; }
        }

        private static Task<T> AwaitWinRt<T>(Windows.Foundation.IAsyncOperation<T> op)
        {
            var tcs = new TaskCompletionSource<T>();
            op.Completed = (asyncInfo, status) =>
            {
                if (status == Windows.Foundation.AsyncStatus.Completed)
                {
                    try { tcs.TrySetResult(asyncInfo.GetResults()); }
                    catch (Exception ex) { tcs.TrySetException(ex); }
                }
                else
                {
                    tcs.TrySetCanceled();
                }
            };
            return tcs.Task;
        }

        private static Task<uint> AwaitWinRtLoad(DataReaderLoadOperation op)
        {
            var tcs = new TaskCompletionSource<uint>();
            op.Completed = (asyncInfo, status) =>
            {
                if (status == Windows.Foundation.AsyncStatus.Completed)
                {
                    try { tcs.TrySetResult(asyncInfo.GetResults()); }
                    catch (Exception ex) { tcs.TrySetException(ex); }
                }
                else
                {
                    tcs.TrySetCanceled();
                }
            };
            return tcs.Task;
        }

        public static async Task<MediaStateInfo> GetMediaStateAsync()
        {
            var info = new MediaStateInfo();
            try
            {
                var session = await ResolveActiveSessionAsync();
                if (session == null) return info;

                try
                {
                    var all = _smtcManager != null ? _smtcManager.GetSessions() : null;
                    info.SessionCount = all != null ? all.Count : 1;
                }
                catch { info.SessionCount = 1; }

                info.SourceName = FriendlySourceName(session.SourceAppUserModelId);

                var pb = session.GetPlaybackInfo();
                info.IsPlaying = pb != null && pb.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                info.CanSeek = pb != null && pb.Controls != null && pb.Controls.IsPlaybackPositionEnabled;

                // Read real SMTC Timeline (Position, Duration, LastUpdatedTime)
                try
                {
                    var tl = session.GetTimelineProperties();
                    if (tl != null)
                    {
                        info.Duration = tl.EndTime > tl.StartTime ? (tl.EndTime - tl.StartTime) : TimeSpan.Zero;
                        var pos = tl.Position > tl.StartTime ? (tl.Position - tl.StartTime) : TimeSpan.Zero;
                        if (info.IsPlaying && tl.LastUpdatedTime != DateTimeOffset.MinValue)
                        {
                            var elapsed = DateTimeOffset.UtcNow - tl.LastUpdatedTime.ToUniversalTime();
                            if (elapsed.TotalSeconds > 0 && elapsed.TotalHours < 4)
                                pos += elapsed;
                        }
                        if (info.Duration > TimeSpan.Zero && pos > info.Duration) pos = info.Duration;
                        info.Position = pos;
                        info.TimelineUpdatedAt = DateTimeOffset.UtcNow;
                    }
                }
                catch { }

                var props = await AwaitWinRt(session.TryGetMediaPropertiesAsync());
                if (props != null && !string.IsNullOrWhiteSpace(props.Title))
                {
                    info.HasMedia = true;
                    info.Title = props.Title.Trim();
                    info.Artist = (props.Artist ?? "").Trim();
                    info.Album = (props.AlbumTitle ?? "").Trim();

                    string key = info.Title + "|" + info.Artist + "|" + info.SourceName;
                    if (key == _cachedThumbKey)
                    {
                        info.Thumbnail = _cachedThumbImg;
                        info.DominantColor = _cachedThumbColor;
                    }
                    else if (props.Thumbnail != null)
                    {
                        try
                        {
                            using (var stream = await AwaitWinRt(props.Thumbnail.OpenReadAsync()))
                            {
                                uint size = (uint)Math.Min(stream.Size, 4 * 1024 * 1024);
                                if (size > 0)
                                {
                                    using (var reader = new DataReader(stream.GetInputStreamAt(0)))
                                    {
                                        uint loaded = await AwaitWinRtLoad(reader.LoadAsync(size));
                                        if (loaded > 0)
                                        {
                                            byte[] buf = new byte[loaded];
                                            reader.ReadBytes(buf);
                                            var domCol = ExtractDominantColor(buf);
                                            using (var ms = new MemoryStream(buf))
                                            {
                                                var bmp = new BitmapImage();
                                                bmp.BeginInit();
                                                bmp.CacheOption = BitmapCacheOption.OnLoad;
                                                bmp.DecodePixelWidth = 192;
                                                bmp.StreamSource = ms;
                                                bmp.EndInit();
                                                bmp.Freeze();
                                                _cachedThumbColor = domCol;
                                                _cachedThumbImg = bmp;
                                                _cachedThumbKey = key;
                                                info.DominantColor = domCol;
                                                info.Thumbnail = bmp;
                                            }
                                        }
                                    }
                                }
                            }
                        }
                        catch { }
                    }
                    else
                    {
                        _cachedThumbKey = key;
                        _cachedThumbImg = null;
                        _cachedThumbColor = null;
                    }
                }
            }
            catch { }
            return info;
        }
    }
}
