using System;
using System.Globalization;

namespace AuraBar
{
    /// <summary>
    /// Lightweight bilingual localization helper for ZarkaShell (Indonesian "id" & English "en").
    /// Uses inline L.T(id, en) so every UI string stays type-safe, zero-overhead, and live-switchable.
    /// </summary>
    public static class L
    {
        private static readonly CultureInfo IdCulture = CultureInfo.GetCultureInfo("id-ID");
        private static readonly CultureInfo EnCulture = CultureInfo.GetCultureInfo("en-US");

        public static string CurrentLang { get; private set; }
        public static bool IsEn { get { return CurrentLang == "en"; } }
        public static CultureInfo Culture { get { return IsEn ? EnCulture : IdCulture; } }

        static L()
        {
            CurrentLang = "en";
        }

        public static string Normalize(string lang)
        {
            if (string.IsNullOrWhiteSpace(lang)) return "en";
            string s = lang.Trim().ToLowerInvariant();
            if (s == "id" || s.StartsWith("id-") || s.StartsWith("id_") || s == "indonesia" || s == "indonesian" || s == "indo" || s == "bahasa")
                return "id";
            return "en";
        }

        /// <summary>Maps a Windows culture name (e.g. "id-ID", "en-US") to a supported UI language code.</summary>
        public static string DetectLanguage(string cultureName)
        {
            if (string.IsNullOrWhiteSpace(cultureName)) return "en";
            string s = cultureName.Trim().ToLowerInvariant();
            return (s == "id" || s.StartsWith("id-") || s.StartsWith("id_")) ? "id" : "en";
        }

        /// <summary>UI language that matches the current Windows display language.</summary>
        public static string SystemLanguage()
        {
            try { return DetectLanguage(CultureInfo.CurrentUICulture.Name); }
            catch { return "en"; }
        }

        public static void SetLanguage(string lang)
        {
            CurrentLang = Normalize(lang);
        }

        public static string T(string id, string en)
        {
            return IsEn ? en : id;
        }

        public static string Format(string idFmt, string enFmt, params object[] args)
        {
            return string.Format(Culture, IsEn ? enFmt : idFmt, args);
        }

        public static string FormatHoursMinutes(int hours, int minutes)
        {
            return IsEn
                ? string.Format("{0}h {1:00}m", hours, minutes)
                : string.Format("{0}j {1:00}m", hours, minutes);
        }

        public static string FormatRemainingCompact(TimeSpan diff)
        {
            if (diff.TotalHours >= 1)
                return IsEn
                    ? string.Format("{0}h {1}m", (int)diff.TotalHours, diff.Minutes)
                    : string.Format("{0}j {1}m", (int)diff.TotalHours, diff.Minutes);
            return string.Format("{0}m", Math.Max(1, (int)Math.Ceiling(diff.TotalMinutes)));
        }

        public static string PrayerDisplayName(string canonicalIdName)
        {
            if (!IsEn || string.IsNullOrEmpty(canonicalIdName)) return canonicalIdName ?? "";
            switch (canonicalIdName)
            {
                case "Subuh": return "Fajr";
                case "Dzuhur": return "Dhuhr";
                case "Ashar": return "Asr";
                case "Maghrib": return "Maghrib";
                case "Isya": return "Isha";
                default: return canonicalIdName;
            }
        }

        public static string WeatherCondition(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return T("Cerah", "Clear");
            string s = raw.Trim();
            string low = s.ToLowerInvariant();
            if (low.Contains("thunder") || low.Contains("petir")) return T("Hujan Petir", "Thunderstorm");
            if (low.Contains("heavy rain") || low.Contains("torrential") || low.Contains("lebat")) return T("Hujan Lebat", "Heavy Rain");
            if (low.Contains("moderate rain") || low.Contains("sedang")) return T("Hujan Sedang", "Moderate Rain");
            if (low.Contains("light rain") || low.Contains("rain shower") || low.Contains("light shower") || low.Contains("ringan")) return T("Hujan Ringan", "Light Rain");
            if (low.Contains("patchy rain") || low.Contains("drizzle") || low.Contains("gerimis")) return T("Gerimis", "Drizzle");
            if (low.Contains("rain") || low.Contains("hujan")) return T("Hujan", "Rain");
            if (low.Contains("partly cloudy") || low.Contains("cerah berawan")) return T("Cerah Berawan", "Partly Cloudy");
            if (low.Contains("overcast") || low.Contains("mendung")) return T("Mendung", "Overcast");
            if (low.Contains("cloudy") || low.Contains("berawan")) return T("Berawan", "Cloudy");
            if (low.Contains("mist") || low.Contains("fog") || low.Contains("haze") || low.Contains("kabut")) return T("Berkabut", "Misty");
            if (low.Contains("sunny") || low.Contains("clear") || low.Contains("cerah")) return T("Cerah", "Clear");
            return s;
        }

        public static string DeckDefaultLabel(string label, string target)
        {
            string s = (label ?? "").Trim();
            string t = (target ?? "").Trim().ToLowerInvariant();
            if (string.IsNullOrEmpty(s)) return "App";
            if (t == "downloads" && (s.Equals("Unduhan", StringComparison.OrdinalIgnoreCase) || s.Equals("Downloads", StringComparison.OrdinalIgnoreCase)))
                return T("Unduhan", "Downloads");
            if (t == "snip" && (s.Equals("Cuplik", StringComparison.OrdinalIgnoreCase) || s.Equals("Snip", StringComparison.OrdinalIgnoreCase)))
                return T("Cuplik", "Snip");
            if (t == "settings" && (s.Equals("Setelan", StringComparison.OrdinalIgnoreCase) || s.Equals("Settings", StringComparison.OrdinalIgnoreCase)))
                return T("Setelan", "Settings");
            if (t == "lock" && (s.Equals("Kunci", StringComparison.OrdinalIgnoreCase) || s.Equals("Lock", StringComparison.OrdinalIgnoreCase)))
                return T("Kunci", "Lock");
            return s;
        }
    }
}
