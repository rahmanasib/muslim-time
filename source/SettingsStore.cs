using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace PrayerWidget
{
    // Extended settings for the full app: jamaat times, widget options.
    // Stored as plain key=value lines in the same per-user data folder
    // as the widget settings. Every value is parsed against a whitelist
    // or a strict format, so a hand edited or corrupted file can only
    // ever fall back to safe defaults, never inject behaviour.
    public static class AppSettings
    {
        private static readonly string DataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PrayerWidget");
        private static string FilePath { get { return Path.Combine(DataDir, "prayer-appsettings.txt"); } }

        // Jamaat per prayer key: Mode 0 = off, 1 = minutes after the
        // waqt start, 2 = fixed clock time (Value is "HH:mm" then).
        public class JamaatRule
        {
            public int Mode;
            public int OffsetMinutes;
            public string FixedTime = "";
        }

        public static readonly string[] JamaatKeys = { "Fajr", "Dhuhr", "Asr", "Maghrib", "Isha" };

        public static Dictionary<string, JamaatRule> Jamaat = new Dictionary<string, JamaatRule>();
        public static bool ShowWidget = true;
        public static bool WidgetTopMost = false;
        public static bool WidgetStartup = true;
        public static bool TasbihClick = true;

        static AppSettings()
        {
            foreach (string k in JamaatKeys) Jamaat[k] = new JamaatRule();
            Load();
        }

        public static void Load()
        {
            try
            {
                if (!File.Exists(FilePath)) return;
                foreach (string raw in File.ReadAllLines(FilePath))
                {
                    string line = raw.Trim();
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = line.Substring(0, eq).Trim();
                    string val = line.Substring(eq + 1).Trim();
                    if (key == "ShowWidget") ShowWidget = val == "1";
                    else if (key == "WidgetTopMost") WidgetTopMost = val == "1";
                    else if (key == "WidgetStartup") WidgetStartup = val == "1";
                    else if (key == "TasbihClick") TasbihClick = val == "1";
                    else if (key.StartsWith("Jamaat.") && Jamaat.ContainsKey(key.Substring(7)))
                    {
                        // Format: mode|offsetMinutes|HH:mm, all validated.
                        string[] parts = val.Split('|');
                        var rule = new JamaatRule();
                        int mode;
                        if (parts.Length >= 1 && int.TryParse(parts[0], out mode) && mode >= 0 && mode <= 2)
                            rule.Mode = mode;
                        int off;
                        if (parts.Length >= 2 && int.TryParse(parts[1], out off) && off >= 0 && off <= 240)
                            rule.OffsetMinutes = off;
                        if (parts.Length >= 3 && IsClockTime(parts[2]))
                            rule.FixedTime = parts[2];
                        if (rule.Mode == 2 && rule.FixedTime.Length == 0) rule.Mode = 0;
                        Jamaat[key.Substring(7)] = rule;
                    }
                }
            }
            catch { }
        }

        public static bool IsClockTime(string s)
        {
            DateTime t;
            return s != null && s.Length == 5 &&
                   DateTime.TryParseExact(s, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out t);
        }

        public static void Save()
        {
            try
            {
                Directory.CreateDirectory(DataDir);
                var lines = new List<string>
                {
                    "ShowWidget=" + (ShowWidget ? "1" : "0"),
                    "WidgetTopMost=" + (WidgetTopMost ? "1" : "0"),
                    "WidgetStartup=" + (WidgetStartup ? "1" : "0"),
                    "TasbihClick=" + (TasbihClick ? "1" : "0")
                };
                foreach (string k in JamaatKeys)
                {
                    JamaatRule r = Jamaat[k];
                    lines.Add("Jamaat." + k + "=" + r.Mode + "|" + r.OffsetMinutes + "|" + r.FixedTime);
                }
                File.WriteAllLines(FilePath, lines);
            }
            catch { }
        }

        // The effective jamaat moment for one prayer today, or null when
        // no rule is set for it.
        public static DateTime? JamaatTime(string key, DayData day)
        {
            if (day == null || !day.Times.ContainsKey(key)) return null;
            JamaatRule r;
            if (!Jamaat.TryGetValue(key, out r) || r.Mode == 0) return null;
            DateTime start = day.Times[key];
            if (r.Mode == 1) return start.AddMinutes(r.OffsetMinutes);
            DateTime ft;
            if (DateTime.TryParseExact(r.FixedTime, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out ft))
                return start.Date + ft.TimeOfDay;
            return null;
        }
    }

    // Prayer tracker: one line per date, "yyyy-MM-dd=Fajr,Dhuhr,..."
    // listing the prayers marked done. Kept entirely on the device.
    public static class TrackerStore
    {
        private static readonly string DataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PrayerWidget");
        private static string FilePath { get { return Path.Combine(DataDir, "prayer-tracker.txt"); } }

        public static Dictionary<string, HashSet<string>> LoadAll()
        {
            var map = new Dictionary<string, HashSet<string>>();
            try
            {
                if (!File.Exists(FilePath)) return map;
                foreach (string raw in File.ReadAllLines(FilePath))
                {
                    string line = raw.Trim();
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string date = line.Substring(0, eq).Trim();
                    DateTime d;
                    if (!DateTime.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d))
                        continue;
                    var set = new HashSet<string>();
                    foreach (string name in line.Substring(eq + 1).Split(','))
                    {
                        string n = name.Trim();
                        foreach (string k in AppSettings.JamaatKeys)
                            if (n == k) set.Add(n);
                    }
                    map[date] = set;
                }
            }
            catch { }
            return map;
        }

        public static void SaveDay(DateTime date, HashSet<string> done)
        {
            try
            {
                var map = LoadAll();
                map[date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)] = done;
                Directory.CreateDirectory(DataDir);
                var lines = new List<string>();
                var keys = new List<string>(map.Keys);
                keys.Sort();
                foreach (string k in keys)
                    lines.Add(k + "=" + string.Join(",", map[k]));
                File.WriteAllLines(FilePath, lines);
            }
            catch { }
        }
    }

    // Tasbih daily totals: one line per date, "yyyy-MM-dd=total".
    public static class TasbihStore
    {
        private static readonly string DataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PrayerWidget");
        private static string FilePath { get { return Path.Combine(DataDir, "tasbih.txt"); } }

        public static int LoadToday()
        {
            try
            {
                if (!File.Exists(FilePath)) return 0;
                string today = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                foreach (string raw in File.ReadAllLines(FilePath))
                {
                    string line = raw.Trim();
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    if (line.Substring(0, eq).Trim() != today) continue;
                    int n;
                    if (int.TryParse(line.Substring(eq + 1).Trim(), out n) && n >= 0) return n;
                }
            }
            catch { }
            return 0;
        }

        public static void SaveToday(int total)
        {
            try
            {
                string today = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                var lines = new List<string>();
                if (File.Exists(FilePath))
                {
                    foreach (string raw in File.ReadAllLines(FilePath))
                    {
                        string line = raw.Trim();
                        int eq = line.IndexOf('=');
                        if (eq > 0 && line.Substring(0, eq).Trim() == today) continue;
                        if (line.Length > 0) lines.Add(line);
                    }
                }
                lines.Add(today + "=" + Math.Max(0, total));
                Directory.CreateDirectory(DataDir);
                File.WriteAllLines(FilePath, lines);
            }
            catch { }
        }
    }

    // Daily hadith / Quran card content: a bundled, offline dataset
    // shipped inside the app as a GZip compressed embedded resource
    // (daily.json.gz, about 85 KB), decompressed once at startup. No
    // network is involved. 390 entries: sahih hadith from the six
    // canonical books (Arabic text, Bengali and English translation,
    // grade where the dataset gives one) and well known Quran ayahs
    // (Arabic, Bengali translation by Muhiuddin Khan, English). One
    // entry per day, picked by day of year.
    //
    // Sources: hadith dataset fawazahmed0/hadith-api (The Unlicense),
    // Quran text and translations via the AlQuran Cloud API.
    //
    // There is deliberately NO transliteration (Bengali or Latin
    // pronunciation) field anywhere in this dataset, and the note
    // below, shown with the daily content and in About, explains why.
    // Explanation fields exist in the entry shape but stay empty: no
    // explanation is ever written unless a real source provides one.
    public static class DailyContent
    {
        public class Entry
        {
            public string Type = "h";       // "h" hadith, "q" Quran ayah
            public string Arabic = "";
            public string Bn = "";
            public string En = "";
            public string SourceEn = "";
            public string SourceBn = "";
            public string Grade = "";       // hadith grade, "" when none
            public string ExplanationBn = "";
            public string ExplanationEn = "";
            public bool HasExplanation
            {
                get { return !string.IsNullOrWhiteSpace(ExplanationBn) || !string.IsNullOrWhiteSpace(ExplanationEn); }
            }
        }

        public const string NoteBn = "দ্রষ্টব্য: বাংলা অক্ষরে আরবির উচ্চারণ সঠিকভাবে প্রকাশ করা যায় না, এতে ভুল উচ্চারণের আশঙ্কা থাকে। তাই এই অ্যাপে বাংলা উচ্চারণ দেওয়া হয়নি।";
        public const string NoteEn = "Note: Arabic cannot be pronounced correctly from Bengali transliteration, and a wrong pronunciation is a real risk. That is why this app does not provide Bengali pronunciation (transliteration).";
        public const string CreditsBn = "তথ্যসূত্র: হাদিসের ডেটাসেট fawazahmed0/hadith-api (The Unlicense)। কুরআনের পাঠ ও অনুবাদ AlQuran Cloud এর মাধ্যমে, বাংলা অনুবাদ: মুহিউদ্দীন খান।";
        public const string CreditsEn = "Sources: hadith dataset fawazahmed0/hadith-api (The Unlicense). Quran text and translations via AlQuran Cloud, Bengali translation by Muhiuddin Khan.";

        private static List<Entry> _all;

        public static List<Entry> All
        {
            get
            {
                if (_all == null) _all = Load();
                return _all;
            }
        }

        private static List<Entry> Load()
        {
            var list = new List<Entry>();
            try
            {
                var asm = System.Reflection.Assembly.GetExecutingAssembly();
                using (Stream s = asm.GetManifestResourceStream("PrayerWidget.daily.json.gz"))
                {
                    if (s != null)
                    {
                        using (var gz = new System.IO.Compression.GZipStream(s, System.IO.Compression.CompressionMode.Decompress))
                        using (var ms = new MemoryStream())
                        {
                            gz.CopyTo(ms);
                            string json = System.Text.Encoding.UTF8.GetString(ms.ToArray());
                            using (var doc = System.Text.Json.JsonDocument.Parse(json))
                            {
                                foreach (var el in doc.RootElement.EnumerateArray())
                                {
                                    var e = new Entry();
                                    e.Type = Get(el, "t") ?? "h";
                                    e.Arabic = Get(el, "ar") ?? "";
                                    e.Bn = Get(el, "bn") ?? "";
                                    e.En = Get(el, "en") ?? "";
                                    e.SourceEn = Get(el, "src") ?? "";
                                    e.SourceBn = Get(el, "srcBn") ?? "";
                                    e.Grade = Get(el, "gr") ?? "";
                                    e.ExplanationBn = Get(el, "exBn") ?? "";
                                    e.ExplanationEn = Get(el, "exEn") ?? "";
                                    if (e.Arabic.Length > 0 && (e.Bn.Length > 0 || e.En.Length > 0))
                                        list.Add(e);
                                }
                            }
                        }
                    }
                }
            }
            catch { }
            if (list.Count == 0)
            {
                // Fallback if the embedded dataset cannot be read: one
                // well known hadith, so the card is never broken.
                list.Add(new Entry
                {
                    Type = "h",
                    Arabic = "إِنَّمَا الأَعْمَالُ بِالنِّيَّاتِ",
                    Bn = "সব কাজ নিয়তের উপর নির্ভরশীল, আর প্রত্যেক মানুষ তাই পাবে যার নিয়ত সে করেছে।",
                    En = "Actions are but by intentions, and every person shall have only that which he intended.",
                    SourceEn = "Sahih al-Bukhari 1",
                    SourceBn = "সহীহ বুখারী ১",
                    Grade = "Sahih"
                });
            }
            return list;
        }

        private static string Get(System.Text.Json.JsonElement el, string name)
        {
            System.Text.Json.JsonElement v;
            if (el.TryGetProperty(name, out v) && v.ValueKind == System.Text.Json.JsonValueKind.String)
                return v.GetString();
            return null;
        }

        public static Entry ForToday()
        {
            var all = All;
            int idx = (DateTime.Now.DayOfYear - 1) % all.Count;
            if (idx < 0) idx = 0;
            return all[idx];
        }
    }
}
