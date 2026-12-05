using System;
using System.Collections.Generic;

namespace PrayerWidget
{
    // Offline prayer time estimation from a standard solar position
    // algorithm (the same family of calculations used by the classic
    // PrayTimes method). Used ONLY when the network fetch fails and no
    // validated cache exists, so the user still gets an approximate
    // schedule instead of a blank widget. The UI always labels these
    // times as offline estimates.
    //
    // Conventions follow the app: Method 1 (Karachi) angles, Fajr 18
    // degrees, Isha 18 degrees, Asr factor 1 for Shafi/Maliki/Hanbali/
    // Salafi schools and 2 for Hanafi. Maghrib equals Sunset.
    public static class SolarCalc
    {
        private static double Dtr(double d) { return d * Math.PI / 180.0; }
        private static double Rtd(double r) { return r * 180.0 / Math.PI; }
        private static double Sin(double d) { return Math.Sin(Dtr(d)); }
        private static double Cos(double d) { return Math.Cos(Dtr(d)); }
        private static double Tan(double d) { return Math.Tan(Dtr(d)); }
        private static double Arcsin(double x) { return Rtd(Math.Asin(x)); }
        private static double Arccos(double x) { return Rtd(Math.Acos(x)); }
        private static double Arctan2(double y, double x) { return Rtd(Math.Atan2(y, x)); }
        private static double Arccot(double x) { return Rtd(Math.Atan(1.0 / x)); }

        private static double FixAngle(double a)
        {
            a = a - 360.0 * Math.Floor(a / 360.0);
            return a < 0 ? a + 360.0 : a;
        }

        private static double FixHour(double a)
        {
            a = a - 24.0 * Math.Floor(a / 24.0);
            return a < 0 ? a + 24.0 : a;
        }

        private static double Julian(int y, int m, int d)
        {
            if (m <= 2) { y -= 1; m += 12; }
            double a = Math.Floor(y / 100.0);
            double b = 2 - a + Math.Floor(a / 4.0);
            return Math.Floor(365.25 * (y + 4716)) + Math.Floor(30.6001 * (m + 1)) + d + b - 1524.5;
        }

        // Sun declination (degrees) and equation of time (hours) for a
        // Julian day at noon.
        private static void SunPosition(double jd, out double decl, out double eqTime)
        {
            double d = jd - 2451545.0;
            double g = FixAngle(357.529 + 0.98560028 * d);
            double q = FixAngle(280.459 + 0.98564736 * d);
            double l = FixAngle(q + 1.915 * Sin(g) + 0.020 * Sin(2 * g));
            double e = 23.439 - 0.00000036 * d;
            double ra = Arctan2(Cos(e) * Sin(l), Cos(l)) / 15.0;
            decl = Arcsin(Sin(e) * Sin(l));
            eqTime = q / 15.0 - FixHour(ra);
        }

        // Hour (local, fractional) at which the sun reaches the given
        // angle below/above the horizon, morning or evening.
        private static double SunAngleTime(double lat, double decl, double angle, double midday, bool morning)
        {
            double cosH = (-Sin(angle) - Sin(lat) * Sin(decl)) / (Cos(lat) * Cos(decl));
            if (cosH < -1 || cosH > 1) return double.NaN;
            double h = Arccos(cosH) / 15.0;
            return morning ? midday - h : midday + h;
        }

        private static DateTime ToTime(DateTime day, double hours)
        {
            if (double.IsNaN(hours)) hours = 12;
            hours = FixHour(hours);
            int h = (int)Math.Floor(hours);
            int min = (int)Math.Round((hours - h) * 60.0);
            if (min == 60) { min = 0; h = (h + 1) % 24; }
            return day.Date.AddHours(h).AddMinutes(min);
        }

        // Arithmetic (tabular) Hijri date for the offline path, so the
        // DayData still carries a sane Hijri date that passes the same
        // range checks as API data.
        public static void ToHijri(DateTime date, out int hDay, out int hMonth, out int hYear)
        {
            double jd = Julian(date.Year, date.Month, date.Day) + 0.5;
            int l = (int)(jd - 1948440 + 10632);
            int n = (l - 1) / 10631;
            l = l - 10631 * n + 354;
            int j = (int)(((10985 - l) / 5316.0) * ((50.0 * l) / 17719) + (l / 5670.0) * ((43.0 * l) / 15238));
            l = l - (int)(((30 - l) / 15.0) * ((17719.0 * l) / 50) - (l / 12.0) * ((15238.0 * l) / 43)) + 29;
            hMonth = (int)((24.0 * l) / 709);
            hDay = l - (int)((709.0 * hMonth) / 24);
            hYear = 30 * n + j - 30;
            if (hMonth < 1) hMonth = 1;
            if (hMonth > 12) hMonth = 12;
            if (hDay < 1) hDay = 1;
            if (hDay > 30) hDay = 30;
        }

        public static DayData Compute(DateTime date, double lat, double lon, int school)
        {
            double jd = Julian(date.Year, date.Month, date.Day);
            double decl, eqTime;
            SunPosition(jd, out decl, out eqTime);

            double tzOffset = TimeZoneInfo.Local.GetUtcOffset(date).TotalHours;
            double midday = 12 - eqTime - lon / 15.0 + tzOffset;

            double sunrise = SunAngleTime(lat, decl, 0.833, midday, true);
            double sunset = SunAngleTime(lat, decl, 0.833, midday, false);
            double fajr = SunAngleTime(lat, decl, 18.0, midday, true);
            double isha = SunAngleTime(lat, decl, 18.0, midday, false);

            // Asr: sun altitude whose shadow ratio equals the factor.
            double factor = school == 1 ? 2.0 : 1.0;
            double asrAngle = -Arccot(factor + Tan(Math.Abs(lat - decl)));
            double asr = SunAngleTime(lat, decl, asrAngle, midday, false);

            var result = new DayData();
            var times = new Dictionary<string, DateTime>
            {
                { "Fajr", ToTime(date, fajr) },
                { "Sunrise", ToTime(date, sunrise) },
                { "Dhuhr", ToTime(date, midday) },
                { "Asr", ToTime(date, asr) },
                { "Sunset", ToTime(date, sunset) },
                { "Maghrib", ToTime(date, sunset) },
                { "Isha", ToTime(date, isha) }
            };
            // Guard the strict chronological order the app validates:
            // clamp any degenerate high-latitude result into order.
            string[] order = { "Fajr", "Sunrise", "Dhuhr", "Asr", "Sunset", "Isha" };
            for (int i = 1; i < order.Length; i++)
            {
                if (times[order[i]] <= times[order[i - 1]])
                    times[order[i]] = times[order[i - 1]].AddMinutes(1);
            }
            times["Maghrib"] = times["Sunset"];
            result.Times = times;
            int hd, hm, hy;
            ToHijri(date, out hd, out hm, out hy);
            result.HijriDay = hd;
            result.HijriMonth = hm;
            result.HijriYear = hy;
            return result;
        }
    }

    // Qibla direction and distance to the Kaaba (21.4225, 39.8262)
    // using the standard great-circle bearing formula.
    public static class QiblaCalc
    {
        public const double KaabaLat = 21.4225;
        public const double KaabaLon = 39.8262;

        public static double BearingDegrees(double lat, double lon)
        {
            double r = Math.PI / 180.0;
            double phi1 = lat * r, phi2 = KaabaLat * r;
            double dLambda = (KaabaLon - lon) * r;
            double y = Math.Sin(dLambda);
            double x = Math.Cos(phi1) * Math.Tan(phi2) - Math.Sin(phi1) * Math.Cos(dLambda);
            double b = Math.Atan2(y, x) / r;
            b = b - 360.0 * Math.Floor(b / 360.0);
            return b < 0 ? b + 360.0 : b;
        }

        public static double DistanceKm(double lat, double lon)
        {
            double r = Math.PI / 180.0;
            double dLat = (KaabaLat - lat) * r, dLon = (KaabaLon - lon) * r;
            double a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                       Math.Cos(lat * r) * Math.Cos(KaabaLat * r) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
            return 6371.0 * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
        }
    }

    // Shared helpers used by both the widget and the full app.
    public static class PrayerHelpers
    {
        // Start of the last third of the night: the night runs from
        // Maghrib to the next Fajr; Tahajjud begins two thirds through.
        public static DateTime TahajjudStart(DayData day)
        {
            DateTime maghrib = day.Times["Maghrib"];
            DateTime fajrNext = day.Times["Fajr"].AddDays(1);
            double nightMinutes = (fajrNext - maghrib).TotalMinutes;
            return maghrib.AddMinutes(nightMinutes * 2.0 / 3.0);
        }

        // Tabular Islamic month length: odd months 30, even months 29,
        // month 12 has 30 in leap years (11 leap years in a 30 year cycle).
        public static int HijriMonthLength(int year, int month)
        {
            if (month == 12)
            {
                int[] leapYears = { 2, 5, 7, 10, 13, 16, 18, 21, 24, 26, 29 };
                int y = ((year % 30) + 30) % 30;
                foreach (int ly in leapYears) if (y == ly) return 30;
                return 29;
            }
            return month % 2 == 1 ? 30 : 29;
        }

        // Days from the given Hijri date until 1 Ramadan. Negative or
        // zero handling: if month is Ramadan itself, returns 0 and sets
        // inRamadan. If Ramadan has passed this year, counts into the
        // next Hijri year.
        public static int DaysUntilRamadan(int hDay, int hMonth, int hYear, out bool inRamadan)
        {
            inRamadan = hMonth == 9;
            if (inRamadan) return 0;
            int days = 0;
            if (hMonth < 9)
            {
                days += HijriMonthLength(hYear, hMonth) - hDay;
                for (int m = hMonth + 1; m < 9; m++) days += HijriMonthLength(hYear, m);
            }
            else
            {
                days += HijriMonthLength(hYear, hMonth) - hDay;
                for (int m = hMonth + 1; m <= 12; m++) days += HijriMonthLength(hYear, m);
                for (int m = 1; m < 9; m++) days += HijriMonthLength(hYear + 1, m);
            }
            return days;
        }
    }
}
