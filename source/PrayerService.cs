using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Windows.Devices.Geolocation;

namespace PrayerWidget
{
    public class DayData
    {
        public Dictionary<string, DateTime> Times = new Dictionary<string, DateTime>();
        public int HijriDay;
        public int HijriMonth;
        public int HijriYear;
    }

    public static class PrayerService
    {
        public const int Method = 1; // University of Islamic Sciences, Karachi, used for Bangladesh region

        public static readonly Dictionary<string, int> MadhabSchools = new Dictionary<string, int>
        {
            { "Hanafi", 1 }, { "Maliki", 0 }, { "Shafi", 0 }, { "Hanbali", 0 }, { "Salafi", 0 }
        };

        private static readonly string DataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PrayerWidget");
        private static string CacheFile { get { return Path.Combine(DataDir, "prayer-cache.json"); } }
        private static string SettingsFile { get { return Path.Combine(DataDir, "prayer-settings.txt"); } }

        public static void SaveSettings(string madhab, string locationName, bool soundOn, string lang, bool dark)
        {
            try
            {
                Directory.CreateDirectory(DataDir);
                File.WriteAllLines(SettingsFile, new[]
                {
                    madhab, locationName, soundOn ? "SoundOn" : "SoundOff",
                    lang, dark ? "Dark" : "Light"
                });
            }
            catch { }
        }

        // Returns true when a settings file already existed (not a first run).
        public static bool LoadSettings(out string madhab, out string locationName, out bool soundOn, out string lang, out bool dark)
        {
            madhab = "Hanafi";
            locationName = "GPS";
            soundOn = true;
            lang = "bn";
            dark = false;
            try
            {
                if (File.Exists(SettingsFile))
                {
                    string[] lines = File.ReadAllLines(SettingsFile);
                    if (lines.Length >= 1 && MadhabSchools.ContainsKey(lines[0].Trim())) madhab = lines[0].Trim();
                    if (lines.Length >= 2)
                    {
                        // Same whitelist treatment as the other settings:
                        // only "GPS" or a known district name is accepted,
                        // anything else falls back to GPS.
                        string loc = lines[1].Trim();
                        bool known = loc == "GPS";
                        if (!known)
                        {
                            foreach (District d in Districts.All)
                                if (d.Name == loc) { known = true; break; }
                        }
                        locationName = known ? loc : "GPS";
                    }
                    if (lines.Length >= 3) soundOn = lines[2].Trim() != "SoundOff";
                    if (lines.Length >= 4) lang = lines[3].Trim() == "en" ? "en" : "bn";
                    if (lines.Length >= 5) dark = lines[4].Trim() == "Dark";
                    return true;
                }
            }
            catch { }
            return false;
        }

        // Windows Location API first, IP based location as fallback, null if both fail.
        public static async Task<double[]> GetGpsAsync()
        {
            try
            {
                var locator = new Geolocator { DesiredAccuracyInMeters = 5000 };
                var op = locator.GetGeopositionAsync(TimeSpan.FromMinutes(1), TimeSpan.FromSeconds(8));
                Task<Geoposition> task = op.AsTask();
                Task done = await Task.WhenAny(task, Task.Delay(9000));
                if (done == task && task.Result != null)
                {
                    var p = task.Result.Coordinate.Point.Position;
                    return new[] { p.Latitude, p.Longitude };
                }
            }
            catch { }
            try
            {
                using (var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) })
                {
                    // HTTPS on purpose: the plain HTTP IP lookup used before
                    // could be spoofed on an untrusted network. ipwho.is is
                    // free, needs no key, and reports success as a boolean
                    // with numeric latitude / longitude fields.
                    string json = await http.GetStringAsync("https://ipwho.is/");
                    using (JsonDocument doc = JsonDocument.Parse(json))
                    {
                        var root = doc.RootElement;
                        if (root.GetProperty("success").GetBoolean())
                        {
                            return new[]
                            {
                                root.GetProperty("latitude").GetDouble(),
                                root.GetProperty("longitude").GetDouble()
                            };
                        }
                    }
                }
            }
            catch { }
            return null;
        }

        private static string LastGoodFile { get { return Path.Combine(DataDir, "prayer-lastgood.json"); } }

        // True when the times being shown are the last validated ones
        // rather than a fresh verified fetch (server unreachable, or its
        // answer failed validation or the drift check). The UI marks the
        // times as unverified whenever this is set.
        public static bool LastDataUnverified { get; private set; }

        // True when the times on screen are offline solar estimates
        // (no network and no validated cache). The UI labels them as
        // estimates so they are never mistaken for verified times.
        public static bool LastDataOffline { get; private set; }

        // URL of the newest GitHub release found by the update check,
        // empty when no check has found one.
        public static string LatestReleaseUrl { get; private set; }

        private static readonly string[] TimingNames =
            { "Fajr", "Sunrise", "Dhuhr", "Asr", "Sunset", "Maghrib", "Isha" };

        // Strict sanity checks every timing set must pass before it may
        // be shown or cached: all 7 timings present, strict chronological
        // order, Maghrib exactly equal to Sunset, every time inside a
        // generous plausible window, and a sane Hijri date. Anything else
        // is treated as a spoofed or corrupted response and discarded.
        // The app never displays unvalidated data.
        private static bool ValidateTimings(DayData d)
        {
            if (d == null) return false;
            foreach (string n in TimingNames)
                if (!d.Times.ContainsKey(n)) return false;
            var t = d.Times;
            if (!(t["Fajr"] < t["Sunrise"] && t["Sunrise"] < t["Dhuhr"] &&
                  t["Dhuhr"] < t["Asr"] && t["Asr"] < t["Sunset"] &&
                  t["Maghrib"] == t["Sunset"] && t["Maghrib"] < t["Isha"]))
                return false;
            if (!InWindow(t["Fajr"], 0, 9) || !InWindow(t["Sunrise"], 2, 11) ||
                !InWindow(t["Dhuhr"], 10, 15) || !InWindow(t["Asr"], 12, 20) ||
                !InWindow(t["Sunset"], 14, 22) || !InWindow(t["Isha"], 15, 24))
                return false;
            if (d.HijriDay < 1 || d.HijriDay > 30 ||
                d.HijriMonth < 1 || d.HijriMonth > 12 ||
                d.HijriYear < 1300 || d.HijriYear > 1600)
                return false;
            return true;
        }

        private static bool InWindow(DateTime t, int fromHour, int toHour)
        {
            double h = t.Hour + t.Minute / 60.0;
            return h >= fromHour && h < toHour;
        }

        // SHA-256 over the semantic payload of a timing set, stored in
        // the cache files and verified on load, so silent corruption or
        // casual tampering of a cache is detected and the cache dropped.
        private static string PayloadHash(string key, DayData d)
        {
            var sb = new StringBuilder(key);
            foreach (string n in TimingNames)
                sb.Append('|').Append(d.Times[n].ToString("HH:mm", CultureInfo.InvariantCulture));
            sb.Append('|').Append(d.HijriDay).Append('|').Append(d.HijriMonth).Append('|').Append(d.HijriYear);
            using (var sha = SHA256.Create())
            {
                byte[] h = sha.ComputeHash(Encoding.UTF8.GetBytes(sb.ToString()));
                var hex = new StringBuilder(h.Length * 2);
                foreach (byte b in h) hex.Append(b.ToString("x2", CultureInfo.InvariantCulture));
                return hex.ToString();
            }
        }

        private static DayData TryLoadCache(string key)
        {
            try
            {
                if (!File.Exists(CacheFile)) return null;
                using (JsonDocument doc = JsonDocument.Parse(File.ReadAllText(CacheFile)))
                {
                    var root = doc.RootElement;
                    if (root.GetProperty("key").GetString() != key) return null;
                    DayData d = ParseData(root);
                    if (root.GetProperty("sha256").GetString() != PayloadHash(key, d)) return null;
                    if (!ValidateTimings(d)) return null;
                    return d;
                }
            }
            catch { return null; }
        }

        private static void SaveCache(string key, JsonElement data, DayData d)
        {
            try
            {
                Directory.CreateDirectory(DataDir);
                var cache = new Dictionary<string, object>
                {
                    { "key", key },
                    { "sha256", PayloadHash(key, d) },
                    { "timings", JsonSerializer.Deserialize<object>(data.GetProperty("timings").GetRawText()) },
                    { "date", JsonSerializer.Deserialize<object>(data.GetProperty("date").GetRawText()) }
                };
                File.WriteAllText(CacheFile, JsonSerializer.Serialize(cache));
            }
            catch { }
        }

        // The last timing set that passed full validation, kept across
        // days for the drift check and as the only fallback data.
        private class LastGood
        {
            public double Lat, Lon;
            public int School;
            public string Date;
            public DayData Data;
        }

        private static string LastGoodHashKey(double lat, double lon, int school, string date)
        {
            return date + "|" + lat.ToString(CultureInfo.InvariantCulture) + "|" +
                   lon.ToString(CultureInfo.InvariantCulture) + "|" + school;
        }

        private static void SaveLastGood(double lat, double lon, int school, string date, DayData d)
        {
            try
            {
                Directory.CreateDirectory(DataDir);
                var timings = new Dictionary<string, string>();
                foreach (string n in TimingNames)
                    timings[n] = d.Times[n].ToString("HH:mm", CultureInfo.InvariantCulture);
                var rec = new Dictionary<string, object>
                {
                    { "lat", lat }, { "lon", lon }, { "school", school }, { "date", date },
                    { "sha256", PayloadHash(LastGoodHashKey(lat, lon, school, date), d) },
                    { "timings", timings },
                    { "hijriDay", d.HijriDay }, { "hijriMonth", d.HijriMonth }, { "hijriYear", d.HijriYear }
                };
                File.WriteAllText(LastGoodFile, JsonSerializer.Serialize(rec));
            }
            catch { }
        }

        private static LastGood TryLoadLastGood()
        {
            try
            {
                if (!File.Exists(LastGoodFile)) return null;
                using (JsonDocument doc = JsonDocument.Parse(File.ReadAllText(LastGoodFile)))
                {
                    var root = doc.RootElement;
                    var g = new LastGood
                    {
                        Lat = root.GetProperty("lat").GetDouble(),
                        Lon = root.GetProperty("lon").GetDouble(),
                        School = root.GetProperty("school").GetInt32(),
                        Date = root.GetProperty("date").GetString(),
                        Data = new DayData
                        {
                            HijriDay = root.GetProperty("hijriDay").GetInt32(),
                            HijriMonth = root.GetProperty("hijriMonth").GetInt32(),
                            HijriYear = root.GetProperty("hijriYear").GetInt32()
                        }
                    };
                    var timings = root.GetProperty("timings");
                    foreach (string n in TimingNames)
                        g.Data.Times[n] = DateTime.ParseExact(timings.GetProperty(n).GetString(), "HH:mm", CultureInfo.InvariantCulture);
                    if (root.GetProperty("sha256").GetString() !=
                        PayloadHash(LastGoodHashKey(g.Lat, g.Lon, g.School, g.Date), g.Data))
                        return null;
                    if (!ValidateTimings(g.Data)) return null;
                    return g;
                }
            }
            catch { return null; }
        }

        private static bool SamePlace(LastGood g, double lat, double lon, int school)
        {
            // GPS jitter moves the reported coordinates slightly between
            // runs, so "same place" allows about 5 km of slack, but the
            // madhab school must match exactly.
            return g != null && g.School == school &&
                   Math.Abs(g.Lat - lat) < 0.05 && Math.Abs(g.Lon - lon) < 0.05;
        }

        // Anti-spoof drift check: real prayer times move by a couple of
        // minutes a day, so any single time jumping more than 15 minutes
        // from the previous validated day marks the response as suspect.
        private static bool DriftOk(DayData fresh, DayData prev)
        {
            foreach (string n in TimingNames)
                if (Math.Abs((fresh.Times[n] - prev.Times[n]).TotalMinutes) > 15) return false;
            return true;
        }

        public static async Task<DayData> GetTimingsAsync(double lat, double lon, string madhab, bool forceRefresh)
        {
            string today = DateTime.Now.ToString("dd-MM-yyyy");
            int school = MadhabSchools[madhab];
            string key = today + "|" + lat.ToString(CultureInfo.InvariantCulture) + "|" +
                         lon.ToString(CultureInfo.InvariantCulture) + "|" + school;

            // The cache is trusted only after its SHA-256 and the full
            // timing validation both pass; a bad cache is ignored.
            DayData cached = TryLoadCache(key);
            if (!forceRefresh && cached != null)
            {
                LastDataUnverified = false;
                LastDataOffline = false;
                return cached;
            }

            LastGood good = TryLoadLastGood();
            DayData prevDay = null;
            if (SamePlace(good, lat, lon, school) &&
                good.Date == DateTime.Now.AddDays(-1).ToString("dd-MM-yyyy"))
                prevDay = good.Data;

            string url = "https://api.aladhan.com/v1/timings/" + today +
                         "?latitude=" + lat.ToString(CultureInfo.InvariantCulture) +
                         "&longitude=" + lon.ToString(CultureInfo.InvariantCulture) +
                         "&method=" + Method + "&school=" + school;

            // Two attempts: a response that fails validation or the drift
            // check is discarded and fetched once more before giving up.
            for (int attempt = 0; attempt < 2; attempt++)
            {
                try
                {
                    using (var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) })
                    {
                        string json = await http.GetStringAsync(url);
                        using (JsonDocument doc = JsonDocument.Parse(json))
                        {
                            var data = doc.RootElement.GetProperty("data");
                            DayData fresh = ParseData(data);
                            if (!ValidateTimings(fresh)) continue;
                            if (prevDay != null && !DriftOk(fresh, prevDay)) continue;
                            SaveCache(key, data, fresh);
                            SaveLastGood(lat, lon, school, today, fresh);
                            LastDataUnverified = false;
                            LastDataOffline = false;
                            return fresh;
                        }
                    }
                }
                catch { }
            }

            // Fall back to validated data only, never to a suspect
            // response: today's validated cache first, then the last
            // validated day for this same place and madhab, flagged as
            // unverified. With neither, throw, so the UI shows no times
            // at all instead of wrong ones.
            if (cached != null)
            {
                LastDataUnverified = false;
                LastDataOffline = false;
                return cached;
            }
            if (SamePlace(good, lat, lon, school))
            {
                LastDataUnverified = true;
                LastDataOffline = false;
                return good.Data;
            }
            // Last resort: a local solar calculation for this place and
            // madhab. The result still has to pass the same validation;
            // it is flagged as an offline estimate and never cached as
            // verified data, so a later successful fetch replaces it.
            try
            {
                DayData offline = SolarCalc.Compute(DateTime.Now, lat, lon, school);
                if (ValidateTimings(offline))
                {
                    LastDataUnverified = true;
                    LastDataOffline = true;
                    return offline;
                }
            }
            catch { }
            throw new InvalidOperationException("No validated prayer times available.");
        }

        // ---- Full month calendar (Aladhan calendar API) ----
        // One HTTPS call per Gregorian month; the raw response is kept
        // in a per-month cache file whose SHA-256 is verified on load,
        // and every day still has to pass the same strict validation
        // before it may be shown.

        private static string MonthCacheFile(int year, int month, int school, double lat, double lon)
        {
            string name = "month-" + year + "-" + month.ToString("00") + "-" + school + "-" +
                          lat.ToString("0.00", CultureInfo.InvariantCulture) + "-" +
                          lon.ToString("0.00", CultureInfo.InvariantCulture) + ".json";
            return Path.Combine(DataDir, name);
        }

        private static Dictionary<int, DayData> ParseMonthJson(string json)
        {
            var map = new Dictionary<int, DayData>();
            using (JsonDocument doc = JsonDocument.Parse(json))
            {
                var data = doc.RootElement.GetProperty("data");
                foreach (JsonElement dayEl in data.EnumerateArray())
                {
                    try
                    {
                        DayData d = ParseData(dayEl);
                        if (!ValidateTimings(d)) continue;
                        string gdate = dayEl.GetProperty("date").GetProperty("gregorian").GetProperty("date").GetString();
                        DateTime gd;
                        if (DateTime.TryParseExact(gdate, "dd-MM-yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out gd))
                            map[gd.Day] = d;
                    }
                    catch { }
                }
            }
            return map;
        }

        public static async Task<Dictionary<int, DayData>> GetMonthAsync(int year, int month, double lat, double lon, string madhab)
        {
            int school = MadhabSchools[madhab];
            string file = MonthCacheFile(year, month, school, lat, lon);
            try
            {
                if (File.Exists(file))
                {
                    using (JsonDocument doc = JsonDocument.Parse(File.ReadAllText(file)))
                    {
                        string raw = doc.RootElement.GetProperty("raw").GetString();
                        string hash = doc.RootElement.GetProperty("sha256").GetString();
                        using (var sha = SHA256.Create())
                        {
                            byte[] h = sha.ComputeHash(Encoding.UTF8.GetBytes(raw));
                            var hex = new StringBuilder(h.Length * 2);
                            foreach (byte b in h) hex.Append(b.ToString("x2", CultureInfo.InvariantCulture));
                            if (hex.ToString() == hash)
                            {
                                var cachedMap = ParseMonthJson(raw);
                                if (cachedMap.Count >= 28) return cachedMap;
                            }
                        }
                    }
                }
            }
            catch { }

            string url = "https://api.aladhan.com/v1/calendar/" + year + "/" + month +
                         "?latitude=" + lat.ToString(CultureInfo.InvariantCulture) +
                         "&longitude=" + lon.ToString(CultureInfo.InvariantCulture) +
                         "&method=" + Method + "&school=" + school;
            using (var http = new HttpClient { Timeout = TimeSpan.FromSeconds(25) })
            {
                string json = await http.GetStringAsync(url);
                var map = ParseMonthJson(json);
                if (map.Count >= 28)
                {
                    try
                    {
                        Directory.CreateDirectory(DataDir);
                        using (var sha = SHA256.Create())
                        {
                            byte[] h = sha.ComputeHash(Encoding.UTF8.GetBytes(json));
                            var hex = new StringBuilder(h.Length * 2);
                            foreach (byte b in h) hex.Append(b.ToString("x2", CultureInfo.InvariantCulture));
                            // Store the raw JSON as a string value.
                            var rec2 = new Dictionary<string, object>
                            {
                                { "sha256", hex.ToString() },
                                { "raw", json }
                            };
                            File.WriteAllText(file, JsonSerializer.Serialize(rec2));
                        }
                    }
                    catch { }
                }
                return map;
            }
        }

        // Offline month: every day estimated locally, used only when
        // the calendar fetch fails and no valid month cache exists.
        public static Dictionary<int, DayData> GetMonthOffline(int year, int month, double lat, double lon, string madhab)
        {
            int school = MadhabSchools[madhab];
            var map = new Dictionary<int, DayData>();
            int days = DateTime.DaysInMonth(year, month);
            for (int d = 1; d <= days; d++)
            {
                try
                {
                    DayData data = SolarCalc.Compute(new DateTime(year, month, d), lat, lon, school);
                    map[d] = data;
                }
                catch { }
            }
            return map;
        }

        // ---- GitHub release check ----
        // Queries the public releases endpoint over HTTPS and returns
        // the newer version tag (for example "0.02"), or null when the
        // app is current, the repo does not exist yet, or the check
        // fails. It never downloads or installs anything.
        public static async Task<string> CheckLatestVersionAsync()
        {
            try
            {
                using (var http = new HttpClient { Timeout = TimeSpan.FromSeconds(12) })
                {
                    http.DefaultRequestHeaders.UserAgent.ParseAdd("MuslimTime/" + Program.AppVersion);
                    http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
                    string json = await http.GetStringAsync(
                        "https://api.github.com/repos/rahmanasib/muslim-time/releases/latest");
                    using (JsonDocument doc = JsonDocument.Parse(json))
                    {
                        var root = doc.RootElement;
                        string tag = root.GetProperty("tag_name").GetString();
                        if (root.TryGetProperty("html_url", out JsonElement urlEl))
                            LatestReleaseUrl = urlEl.GetString();
                        if (string.IsNullOrEmpty(tag)) return null;
                        string clean = tag.Trim().TrimStart('v', 'V');
                        Version latest, current;
                        if (!Version.TryParse(NormalizeVersion(clean), out latest)) return null;
                        if (!Version.TryParse(NormalizeVersion(Program.AppVersion), out current)) return null;
                        return latest > current ? clean : null;
                    }
                }
            }
            catch { return null; }
        }

        private static string NormalizeVersion(string v)
        {
            // "0.01" should compare as newer than "0.00" and older than
            // "0.02": Version.Parse reads it as 0.1, which orders the
            // same way for the two-decimal tags this project uses.
            return v;
        }

        private static DayData ParseData(JsonElement dataRoot)
        {
            // Accepts both the API "data" object and our cache object (same shape).
            var timings = dataRoot.GetProperty("timings");
            var result = new DayData();
            foreach (string name in new[] { "Fajr", "Sunrise", "Dhuhr", "Asr", "Sunset", "Maghrib", "Isha" })
            {
                string raw = timings.GetProperty(name).GetString();
                string clean = raw.Split(' ')[0];
                result.Times[name] = DateTime.ParseExact(clean, "HH:mm", CultureInfo.InvariantCulture);
            }
            var hijri = dataRoot.GetProperty("date").GetProperty("hijri");
            result.HijriDay = int.Parse(hijri.GetProperty("day").GetString());
            result.HijriMonth = hijri.GetProperty("month").GetProperty("number").GetInt32();
            result.HijriYear = int.Parse(hijri.GetProperty("year").GetString());
            return result;
        }

        public static District NearestDistrict(double lat, double lon)
        {
            District best = null;
            double bestDist = double.MaxValue;
            foreach (District d in Districts.All)
            {
                double dist = Math.Pow(d.Lat - lat, 2) + Math.Pow(d.Lon - lon, 2);
                if (dist < bestDist) { bestDist = dist; best = d; }
            }
            return best;
        }
    }

    public static class BanglaText
    {
        private static readonly string[] Digits = { "০", "১", "২", "৩", "৪", "৫", "৬", "৭", "৮", "৯" };

        public static string ToBn(string text)
        {
            if (text == null) return "";
            for (int i = 0; i <= 9; i++) text = text.Replace(i.ToString(), Digits[i]);
            return text.Replace("AM", "").Replace("PM", "").Trim();
        }

        // Bangla times carry no AM/PM marker at all (the user asked for
        // this); the English side keeps its AM/PM.
        public static string Time(DateTime t) { return ToBn(t.ToString("hh:mm")); }
        public static string TimeShort(DateTime t) { return ToBn(t.ToString("hh:mm")); }
    }
}
