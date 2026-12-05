using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Windows.Forms;

namespace PrayerWidget
{
    // Font cache for the full app window. English uses Inter, Bangla
    // uses Nirmala UI, matching the widget.
    internal static class F
    {
        private static readonly Dictionary<string, Font> Cache = new Dictionary<string, Font>();
        public static Font En(float size, bool bold = false)
        {
            string k = "en" + size + bold;
            Font f;
            if (!Cache.TryGetValue(k, out f)) { f = Theme.EnFont(size, bold); Cache[k] = f; }
            return f;
        }
        public static Font Bn(float size, bool bold = false)
        {
            string k = "bn" + size + bold;
            Font f;
            if (!Cache.TryGetValue(k, out f)) { f = Theme.BnFont(size, bold); Cache[k] = f; }
            return f;
        }
        public static Font Pick(bool bn, float size, bool bold = false)
        {
            return bn ? Bn(size, bold) : En(size, bold);
        }
    }

    // Left navigation item for the full app. This is an owner drawn
    // control, not a standard Button, on purpose: the English font
    // (Inter) is loaded from memory through a PrivateFontCollection,
    // and standard WinForms buttons render memory loaded fonts
    // without smoothing, which made the nav labels look jagged and
    // pixelated. Painting the text here with Graphics.DrawString and
    // an anti-aliased rendering hint keeps it smooth, with the same
    // look as before: panel background, a lighter hover, the green
    // pill background and green text on the selected page, hand
    // cursor, and a click that switches pages.
    public class NavButton : Control
    {
        public bool Selected;
        public Action Activated;
        private bool _hover;

        public NavButton()
        {
            DoubleBuffered = true;
            Cursor = Cursors.Hand;
            TabStop = false;
            BackColor = AppColors.Panel;
            ForeColor = AppColors.Text;
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            _hover = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hover = false;
            Invalidate();
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button == MouseButtons.Left && Activated != null) Activated();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            Color bg = Selected ? AppColors.PillBg : (_hover ? AppColors.PanelHi : AppColors.Panel);
            using (var b = new SolidBrush(bg)) g.FillRectangle(b, ClientRectangle);
            if (Selected)
            {
                using (var b = new SolidBrush(Theme.TimeGreen))
                    g.FillRectangle(b, 0, 0, 3, Height);
            }
            using (var b = new SolidBrush(ForeColor))
            using (var fmt = new StringFormat
            {
                LineAlignment = StringAlignment.Center,
                Trimming = StringTrimming.EllipsisCharacter,
                FormatFlags = StringFormatFlags.NoWrap
            })
                g.DrawString(Text ?? "", Font, b, new RectangleF(14, 0, Width - 18, Height), fmt);
        }
    }

    internal static class AppColors
    {
        public static readonly Color Bg = Color.FromArgb(10, 10, 10);
        public static readonly Color Panel = Color.FromArgb(24, 24, 24);
        public static readonly Color PanelHi = Color.FromArgb(38, 38, 38);
        public static readonly Color Border = Color.FromArgb(60, 60, 60);
        public static readonly Color Text = Color.FromArgb(242, 242, 242);
        public static readonly Color Muted = Color.FromArgb(150, 150, 148);
        public static readonly Color PillBg = Color.FromArgb(16, 58, 38);
    }

    // The full app's Home page: the approved panel design. Hero panel,
    // true 180 degree arc panel, prayer list panel with the next prayer
    // highlighted, forbidden times panel with the sunset i button, the
    // daily dua card, and the Ramadan ticker at the bottom. In Ramadan
    // the hero switches to Sehri / Iftar countdown cards.
    public class HomeView : Control
    {
        public DayData Data;
        public bool Bn = true;
        public string PlaceText = "";
        public bool Unverified;
        public bool Offline;
        public Action OnAsrInfo;
        public Action OnDailyOpen;

        private int _tickerX = 400;
        private string _tickerText = "";
        private Rectangle _infoRect = Rectangle.Empty;
        private Rectangle _copyRect = Rectangle.Empty;
        private Rectangle _dailyRect = Rectangle.Empty;
        private DateTime _copiedAt = DateTime.MinValue;

        private static readonly string[] Keys = { "Fajr", "Sunrise", "Dhuhr", "Asr", "Sunset", "Maghrib", "Isha" };
        private static readonly string[] NamesEn = { "Fajr", "Sunrise", "Dhuhr", "Asr", "Sunset", "Maghrib", "Isha" };
        private static readonly string[] NamesBn = { "ফজর", "সূর্যোদয়", "যোহর", "আসর", "সূর্যাস্ত", "মাগরিব", "এশা" };
        private static readonly bool[] IsPrayer = { true, false, true, true, false, true, true };

        private static readonly string[] HijriMonthsEn =
        {
            "Muharram", "Safar", "Rabi al-Awwal", "Rabi al-Thani", "Jumada al-Ula",
            "Jumada al-Akhirah", "Rajab", "Shaban", "Ramadan", "Shawwal", "Dhul-Qadah", "Dhul-Hijjah"
        };
        private static readonly string[] HijriMonthsBn =
        {
            "মুহাররম", "সফর", "রবিউল আউয়াল", "রবিউস সানি", "জুমাদাল উলা",
            "জুমাদাল আখিরা", "রজব", "শাবান", "রমজান", "শাওয়াল", "জিলকদ", "জিলহজ"
        };
        private static readonly string[] BengaliMonthsBn =
        {
            "বৈশাখ", "জ্যৈষ্ঠ", "আষাঢ়", "শ্রাবণ", "ভাদ্র", "আশ্বিন",
            "কার্তিক", "অগ্রহায়ণ", "পৌষ", "মাঘ", "ফাল্গুন", "চৈত্র"
        };
        private static readonly string[] BengaliMonthsEn =
        {
            "Boishakh", "Joishtho", "Asharh", "Srabon", "Bhadro", "Ashwin",
            "Kartik", "Agrahayan", "Poush", "Magh", "Falgun", "Chaitra"
        };
        private static readonly int[,] BengaliMonthStart =
        {
            { 4, 14 }, { 5, 15 }, { 6, 15 }, { 7, 16 }, { 8, 16 }, { 9, 16 },
            { 10, 17 }, { 11, 16 }, { 12, 16 }, { 1, 15 }, { 2, 14 }, { 3, 15 }
        };

        public HomeView()
        {
            DoubleBuffered = true;
            BackColor = AppColors.Bg;
        }

        private string S(string bn, string en) { return Bn ? bn : en; }

        private string Fmt(DateTime t)
        {
            return Bn ? BanglaText.Time(t) : t.ToString("hh:mm tt", CultureInfo.InvariantCulture);
        }

        private string FmtS(DateTime t)
        {
            return Bn ? BanglaText.TimeShort(t) : t.ToString("hh:mm", CultureInfo.InvariantCulture);
        }

        private string DurText(TimeSpan left)
        {
            if (left < TimeSpan.Zero) left = TimeSpan.Zero;
            int h = (int)left.TotalHours;
            if (Bn) return BanglaText.ToBn(h + "ঘ. " + left.Minutes + "মি. " + left.Seconds + "সে.");
            return h + "h. " + left.Minutes + "m. " + left.Seconds + "s.";
        }

        public int ContentHeight
        {
            get
            {
                bool ramadan = Data != null && Data.HijriMonth == 9;
                int heroH = ramadan ? 208 : 150;
                // dates 70 + hero + arc 186 + place 26 + list (8 rows) + forbidden 132 + daily card (measured) + ticker 44 + gaps
                return 70 + heroH + 10 + 186 + 26 + (8 * 36 + 20) + 10 + 132 + 10 + DailyCardHeight + 10 + 52;
            }
        }

        public void Tick()
        {
            _tickerX -= 4;
            Invalidate();
        }

        // ---- daily hadith / ayah card layout ----
        // Heights are measured for today's actual entry, so the card
        // always fits the Arabic text, the translation, the source and
        // the fixed note, in either language. Shared by OnPaint and
        // ContentHeight. TextRenderer keeps this cheap: it runs once
        // per paint of one short card, not per frame.
        private static int MeasureH(string text, Font f, int width)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            Size sz = TextRenderer.MeasureText(text, f, new Size(width, int.MaxValue), TextFormatFlags.WordBreak);
            return sz.Height;
        }

        private int DailyArabicH(DailyContent.Entry e, int w) { return MeasureH(e.Arabic, F.En(13.5f), w); }
        private int DailyTransH(DailyContent.Entry e, int w) { return MeasureH(Bn ? e.Bn : e.En, F.Pick(Bn, 11.5f), w); }
        private int DailyExplH(DailyContent.Entry e, int w)
        {
            if (!e.HasExplanation) return 0;
            return MeasureH(Bn ? e.ExplanationBn : e.ExplanationEn, F.Pick(Bn, 11), w);
        }
        private int DailyNoteH(int w)
        {
            // The note follows the app language strictly, like the
            // rest of the daily content: Bangla mode shows only the
            // Bangla note, English mode only the English note.
            return MeasureH(Bn ? DailyContent.NoteBn : DailyContent.NoteEn, F.Pick(Bn, 9), w);
        }

        private int DailyCardHeight
        {
            get
            {
                var e = DailyContent.ForToday();
                int w = (Width > 300 ? Width : 700) - 24 - 32;
                int h = 34 + DailyArabicH(e, w) + 6 + DailyTransH(e, w) + 6 + 18;
                int ex = DailyExplH(e, w);
                if (ex > 0) h += 6 + 16 + ex;
                h += 8 + DailyNoteH(w) + 12;
                return h;
            }
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (Data != null && !_copyRect.IsEmpty && _copyRect.Contains(e.Location)) { CopyDaily(); return; }
            if (_infoRect.Contains(e.Location) && OnAsrInfo != null) { OnAsrInfo(); return; }
            // Anywhere else on the daily card opens the full reading
            // page for today's entry.
            if (Data != null && !_dailyRect.IsEmpty && _dailyRect.Contains(e.Location) && OnDailyOpen != null) OnDailyOpen();
        }

        // Copy button on the daily card: copies exactly what the card
        // shows, as plain text: the Arabic, a blank line, the
        // translation in the active language, the explanation when
        // one is shown, and the source line (with the grade). Plain
        // Clipboard API only, nothing else.
        private void CopyDaily()
        {
            var entry = DailyContent.ForToday();
            string text = entry.Arabic + "\r\n\r\n" + (Bn ? entry.Bn : entry.En);
            if (entry.HasExplanation)
            {
                string ex = Bn ? entry.ExplanationBn : entry.ExplanationEn;
                if (!string.IsNullOrWhiteSpace(ex)) text += "\r\n\r\n" + ex;
            }
            string srcLine = Bn ? entry.SourceBn : entry.SourceEn;
            if (entry.Type == "h" && !string.IsNullOrEmpty(entry.Grade))
                srcLine += Bn ? "  •  গ্রেড: " + entry.Grade : "  •  Grade: " + entry.Grade;
            text += "\r\n\r\n" + srcLine;
            try
            {
                Clipboard.SetText(text);
                _copiedAt = DateTime.Now;
                Invalidate();
            }
            catch { }
        }

        private static GraphicsPath Rounded(Rectangle r, int radius)
        {
            var path = new GraphicsPath();
            int d = radius * 2;
            if (r.Width < d || r.Height < d) { path.AddRectangle(r); return path; }
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private void DrawPanel(Graphics g, Rectangle r)
        {
            using (GraphicsPath path = Rounded(r, 12))
            {
                using (var b = new SolidBrush(AppColors.Panel)) g.FillPath(b, path);
                using (var p = new Pen(AppColors.Border, 1f)) g.DrawPath(p, path);
            }
        }

        private void Text(Graphics g, string s, Font f, float x, float y, Color c)
        {
            using (var b = new SolidBrush(c)) g.DrawString(s, f, b, x, y);
        }

        private void TextR(Graphics g, string s, Font f, float right, float y, Color c)
        {
            float w = g.MeasureString(s, f).Width;
            Text(g, s, f, right - w, y, c);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            int W = Width;
            if (W < 300) return;
            DateTime now = DateTime.Now;

            if (Data == null)
            {
                _dailyRect = Rectangle.Empty;
                _copyRect = Rectangle.Empty;
                Text(g, S("অপেক্ষা করুন...", "Please wait..."), F.Pick(Bn, 16, true), 20, 30, AppColors.Text);
                return;
            }

            var t = Data.Times;
            bool ramadan = Data.HijriMonth == 9;

            // ---- date lines, right aligned ----
            int hmi = Math.Max(1, Math.Min(12, Data.HijriMonth)) - 1;
            string hijri = Bn
                ? BanglaText.ToBn(Data.HijriDay.ToString()) + " " + HijriMonthsBn[hmi] + " " + BanglaText.ToBn(Data.HijriYear.ToString())
                : Data.HijriDay + " " + HijriMonthsEn[hmi] + " " + Data.HijriYear;
            string greg = Bn
                ? BanglaText.ToBn(now.ToString("dddd, dd MMMM yyyy", new CultureInfo("bn-BD")))
                : now.ToString("dddd, dd MMMM yyyy", new CultureInfo("en-GB"));
            int bDay, bMonth, bYear;
            ToBengaliDate(now, out bDay, out bMonth, out bYear);
            string beng = Bn
                ? BanglaText.ToBn(now.ToString("dddd", new CultureInfo("bn-BD")) + ", " + bDay + " " + BengaliMonthsBn[bMonth] + " " + bYear)
                : now.ToString("dddd", new CultureInfo("en-GB")) + ", " + bDay + " " + BengaliMonthsEn[bMonth] + " " + bYear;
            TextR(g, hijri, F.Pick(Bn, 13, true), W - 16, 6, AppColors.Text);
            TextR(g, greg, F.Pick(Bn, 11), W - 16, 30, AppColors.Muted);
            TextR(g, beng, F.Pick(Bn, 11), W - 16, 50, AppColors.Muted);
            if (!string.IsNullOrEmpty(PlaceText))
                Text(g, PlaceText, F.Pick(Bn, 11), 16, 30, AppColors.Muted);

            // ---- hero panel ----
            int heroY = 74;
            int heroH = ramadan ? 208 : 150;
            var hero = new Rectangle(12, heroY, W - 24, heroH);
            DrawPanel(g, hero);

            // current and next
            string curKey = Keys[Keys.Length - 1];
            string nextKey = null;
            for (int i = 0; i < Keys.Length; i++)
            {
                if (t[Keys[i]] <= now) curKey = Keys[i];
                if (t[Keys[i]] > now && nextKey == null) nextKey = Keys[i];
            }
            int curIdx = Array.IndexOf(Keys, curKey);
            Color accent = IsPrayer[curIdx] && Theme.WaqtColors.ContainsKey(curKey)
                ? Theme.WaqtColors[curKey] : AppColors.Text;
            string curName = Bn ? NamesBn[curIdx] : NamesEn[curIdx];
            DateTime rangeEnd = nextKey != null ? t[nextKey] : t["Fajr"].AddDays(1);

            if (!ramadan)
            {
                Text(g, curName, F.Pick(Bn, 30, true), hero.X + 16, hero.Y + 12, accent);
                Text(g, Fmt(t[curKey]) + " - " + Fmt(rangeEnd), F.Pick(Bn, 17, true), hero.X + 16, hero.Y + 62, Theme.TimeGreen);
                // side block
                string[,] side =
                {
                    { S("সূর্যোদয়", "Sunrise"), FmtS(t["Sunrise"]) },
                    { S("সূর্যাস্ত", "Sunset"), FmtS(t["Sunset"]) },
                    { S("সাহরি", "Sehri"), FmtS(t["Fajr"]) },
                    { S("ইফতার", "Iftar"), FmtS(t["Maghrib"]) }
                };
                for (int i = 0; i < 4; i++)
                {
                    float yy = hero.Y + 14 + i * 22;
                    TextR(g, side[i, 1], F.Pick(Bn, 12, true), hero.Right - 16, yy, Theme.TimeGreen);
                    float tw = g.MeasureString(side[i, 1], F.Pick(Bn, 12, true)).Width;
                    TextR(g, side[i, 0], F.Pick(Bn, 12, true), hero.Right - 22 - tw, yy, AppColors.Text);
                }
                // countdown pill
                string nextName = nextKey != null ? (Bn ? NamesBn[Array.IndexOf(Keys, nextKey)] : NamesEn[Array.IndexOf(Keys, nextKey)]) : (Bn ? NamesBn[0] : NamesEn[0]);
                DateTime nextT = nextKey != null ? t[nextKey] : t["Fajr"].AddDays(1);
                // jamaat countdown takes over when a jamaat is set for the next prayer
                DateTime? jam = nextKey != null ? AppSettings.JamaatTime(nextKey, Data) : null;
                string pill;
                if (jam.HasValue && jam.Value > now)
                {
                    pill = Bn
                        ? "পরের সালাতের ওয়াক্ত: " + nextName + " • জামাত " + DurText(jam.Value - now)
                        : "Next prayer: " + nextName + " • Jamaat in " + DurText(jam.Value - now);
                }
                else
                {
                    pill = Bn
                        ? "পরের সালাতের ওয়াক্ত: " + nextName + " " + DurText(nextT - now)
                        : "Next prayer: " + nextName + ", in " + DurText(nextT - now);
                }
                Font pf = F.Pick(Bn, 12, true);
                float pw = g.MeasureString(pill, pf).Width + 30;
                var pillRect = new Rectangle(hero.X + 16, hero.Bottom - 44, (int)pw, 30);
                using (GraphicsPath path = Rounded(pillRect, 15))
                using (var b = new SolidBrush(AppColors.PillBg)) g.FillPath(b, path);
                Text(g, pill, pf, pillRect.X + 15, pillRect.Y + 6, Theme.TimeGreen);
            }
            else
            {
                // Ramadan hero: day number + Sehri / Iftar countdown cards
                Text(g, S("রমজান মোবারক", "Ramadan Mubarak"), F.Pick(Bn, 22, true), hero.X + 16, hero.Y + 10, Theme.TimeGreen);
                string dayLine = Bn
                    ? "আজ " + BanglaText.ToBn(Data.HijriDay.ToString()) + " রমজান"
                    : "Today is day " + Data.HijriDay + " of Ramadan";
                Text(g, dayLine, F.Pick(Bn, 13), hero.X + 16, hero.Y + 46, AppColors.Text);
                int cardW = (hero.Width - 48) / 2;
                var c1 = new Rectangle(hero.X + 16, hero.Y + 78, cardW, 112);
                var c2 = new Rectangle(c1.Right + 16, hero.Y + 78, cardW, 112);
                using (GraphicsPath p1 = Rounded(c1, 10)) using (var b = new SolidBrush(AppColors.PanelHi)) g.FillPath(b, p1);
                using (GraphicsPath p2 = Rounded(c2, 10)) using (var b = new SolidBrush(AppColors.PanelHi)) g.FillPath(b, p2);
                DateTime sehriEnd = t["Fajr"] > now ? t["Fajr"] : t["Fajr"].AddDays(1);
                DateTime iftar = t["Maghrib"] > now ? t["Maghrib"] : t["Maghrib"].AddDays(1);
                Text(g, S("সাহরি শেষ", "Sehri ends"), F.Pick(Bn, 12, true), c1.X + 14, c1.Y + 10, AppColors.Muted);
                Text(g, Fmt(t["Fajr"]), F.Pick(Bn, 20, true), c1.X + 14, c1.Y + 34, Theme.TimeGreen);
                Text(g, DurText(sehriEnd - now), F.Pick(Bn, 13), c1.X + 14, c1.Y + 72, AppColors.Text);
                Text(g, S("ইফতার", "Iftar"), F.Pick(Bn, 12, true), c2.X + 14, c2.Y + 10, AppColors.Muted);
                Text(g, Fmt(t["Maghrib"]), F.Pick(Bn, 20, true), c2.X + 14, c2.Y + 34, Theme.TimeGreen);
                Text(g, DurText(iftar - now), F.Pick(Bn, 13), c2.X + 14, c2.Y + 72, AppColors.Text);
            }

            // ---- arc panel: true 180 degree semicircle ----
            int arcY = hero.Bottom + 10;
            var arcPanel = new Rectangle(12, arcY, W - 24, 186);
            DrawPanel(g, arcPanel);
            DateTime sr = t["Sunrise"], ss = t["Sunset"];
            bool day = now >= sr && now < ss;
            Text(g, day ? S("দিন", "Day") : S("রাত", "Night"), F.Pick(Bn, 11), arcPanel.X + 14, arcPanel.Y + 10, AppColors.Muted);
            double R = Math.Min((arcPanel.Width - 120) / 2.0, 118);
            double cx = arcPanel.X + arcPanel.Width / 2.0;
            double baseline = arcPanel.Y + 152;
            using (var pen = new Pen(AppColors.Border, 1.4f))
            {
                g.DrawArc(pen, (float)(cx - R), (float)(baseline - R), (float)(2 * R), (float)(2 * R), 180, 180);
                g.DrawLine(pen, arcPanel.X + 16, (float)baseline, arcPanel.Right - 16, (float)baseline);
                for (int i = 0; i <= 12; i++)
                {
                    double a = Math.PI * i / 12.0;
                    float x1 = (float)(cx - R * Math.Cos(a)), y1 = (float)(baseline - R * Math.Sin(a));
                    float x2 = (float)(cx - (R - 7) * Math.Cos(a)), y2 = (float)(baseline - (R - 7) * Math.Sin(a));
                    g.DrawLine(pen, x1, y1, x2, y2);
                }
            }
            double frac;
            if (day)
            {
                frac = (now - sr).TotalSeconds / (ss - sr).TotalSeconds;
            }
            else
            {
                DateTime nextSr = sr > now ? sr : sr.AddDays(1);
                DateTime prevSs = ss <= now ? ss : ss.AddDays(-1);
                double total = (nextSr - prevSs).TotalSeconds;
                double elapsed = (now - prevSs).TotalSeconds;
                if (now < sr) elapsed = (now.AddDays(1) - prevSs).TotalSeconds - 86400 + (prevSs.Date == now.Date ? 0 : 0);
                frac = total > 0 ? elapsed / total : 0;
                if (frac < 0 || frac > 1)
                {
                    // Simpler robust night fraction: position by clock
                    // between sunset and next sunrise on a continuous axis.
                    DateTime axisStart = now >= ss ? ss : ss.AddDays(-1);
                    DateTime axisEnd = now >= ss ? sr.AddDays(1) : sr;
                    double tot = (axisEnd - axisStart).TotalSeconds;
                    frac = tot > 0 ? (now - axisStart).TotalSeconds / tot : 0;
                }
            }
            frac = Math.Max(0, Math.Min(1, frac));
            double ang = Math.PI * frac;
            float bx = (float)(cx - R * Math.Cos(ang));
            float by = (float)(baseline - R * Math.Sin(ang));
            if (day) DrawSunBody(g, bx, by); else DrawMoonBody(g, bx, by);
            Text(g, FmtS(sr), F.Pick(Bn, 10), arcPanel.X + 14, (float)baseline + 6, AppColors.Muted);
            TextR(g, FmtS(ss), F.Pick(Bn, 10), arcPanel.Right - 14, (float)baseline + 6, AppColors.Muted);

            // ---- place line ----
            int y = arcPanel.Bottom + 4;
            if (!string.IsNullOrEmpty(PlaceText))
                Text(g, PlaceText, F.Pick(Bn, 11), 16, y, AppColors.Muted);
            if (Offline)
                TextR(g, S("অফলাইন আনুমানিক সময়", "Offline estimates"), F.Pick(Bn, 11), W - 16, y, Theme.Red);
            else if (Unverified)
                TextR(g, S("যাচাই হয়নি", "Unverified"), F.Pick(Bn, 11), W - 16, y, Theme.Red);
            y += 24;

            // ---- prayer list panel ----
            int listY = y;
            int rowH = 36;
            var listPanel = new Rectangle(12, listY, W - 24, 8 * rowH + 16);
            DrawPanel(g, listPanel);
            int ry = listY + 8;
            for (int i = 0; i < Keys.Length; i++)
            {
                bool isNext = nextKey == Keys[i];
                DrawListRow(g, listPanel, ry, Bn ? NamesBn[i] : NamesEn[i], Keys[i], t[Keys[i]], isNext);
                ry += rowH;
            }
            {
                DateTime tah = PrayerHelpers.TahajjudStart(Data);
                DrawListRow(g, listPanel, ry, S("তাহাজ্জুদ", "Tahajjud"), null, tah, false);
                ry += rowH;
            }
            y = listPanel.Bottom + 10;

            // ---- forbidden panel ----
            var forbPanel = new Rectangle(12, y, W - 24, 122);
            DrawPanel(g, forbPanel);
            Text(g, S("নিষিদ্ধ সময়", "Forbidden Times"), F.Pick(Bn, 13, true), forbPanel.X + 16, forbPanel.Y + 10, Theme.Red);
            var forb = new List<string[]>
            {
                new[] { S("সূর্যোদয়ের সময়", "Sunrise"), FmtS(t["Sunrise"]) + " - " + FmtS(t["Sunrise"].AddMinutes(20)) },
                new[] { S("দ্বিপ্রহর (জাওয়াল)", "Zawal"), FmtS(t["Dhuhr"].AddMinutes(-10)) + " - " + FmtS(t["Dhuhr"]) },
                new[] { S("সূর্যাস্তের সময়", "Sunset"), FmtS(t["Sunset"].AddMinutes(-20)) + " - " + FmtS(t["Sunset"]) }
            };
            int fy = forbPanel.Y + 40;
            _infoRect = Rectangle.Empty;
            for (int i = 0; i < forb.Count; i++)
            {
                Text(g, forb[i][0], F.Pick(Bn, 12), forbPanel.X + 16, fy, AppColors.Text);
                if (i == 2)
                {
                    float lw = g.MeasureString(forb[i][0], F.Pick(Bn, 12)).Width;
                    int bx2 = forbPanel.X + 16 + (int)lw + 8;
                    _infoRect = new Rectangle(bx2, fy, 20, 20);
                    using (var pen = new Pen(AppColors.Text, 1.4f)) g.DrawEllipse(pen, _infoRect);
                    Text(g, "i", F.En(11, true), bx2 + 6, fy + 2, AppColors.Text);
                    Cursor = Cursors.Hand;
                }
                TextR(g, forb[i][1], F.Pick(Bn, 12, true), forbPanel.Right - 16, fy, Theme.TimeGreen);
                fy += 26;
            }
            y = forbPanel.Bottom + 10;

            // ---- daily hadith / ayah card ----
            // Arabic first, then the translation in the active
            // language, then the source (and the hadith grade), then
            // an explanation only when a real source provided one,
            // and finally the fixed note, in the active language
            // only, saying why no Bengali pronunciation is given.
            // There is no transliteration anywhere in this card.
            // Clicking the card (outside the Copy button) opens the
            // full reading page for the entry.
            var entry = DailyContent.ForToday();
            int textW = W - 24 - 32;
            int arH = DailyArabicH(entry, textW);
            int trH = DailyTransH(entry, textW);
            int exH = DailyExplH(entry, textW);
            int cardH = DailyCardHeight;
            var duaPanel = new Rectangle(12, y, W - 24, cardH);
            _dailyRect = duaPanel;
            DrawPanel(g, duaPanel);
            int dcx = duaPanel.X + 16;
            int dcy = duaPanel.Y + 10;
            Text(g, S("আজকের হাদিস / আয়াত", "Hadith / Ayah of the day"), F.Pick(Bn, 12, true), dcx, dcy, AppColors.Text);
            {
                bool copied = (DateTime.Now - _copiedAt).TotalSeconds < 2.5;
                string label = copied ? S("কপি হয়েছে ✓", "Copied ✓") : S("কপি", "Copy");
                Font bf = F.Pick(Bn, 10, true);
                int bw = (int)g.MeasureString(label, bf).Width + 22;
                _copyRect = new Rectangle(duaPanel.Right - 16 - bw, duaPanel.Y + 7, bw, 23);
                using (GraphicsPath bp = Rounded(_copyRect, 7))
                {
                    using (var b = new SolidBrush(AppColors.PanelHi)) g.FillPath(b, bp);
                    using (var p = new Pen(AppColors.Border, 1f)) g.DrawPath(p, bp);
                }
                using (var b = new SolidBrush(copied ? Theme.TimeGreen : AppColors.Text))
                using (var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    g.DrawString(label, bf, b, _copyRect, fmt);
                Cursor = Cursors.Hand;
            }
            dcy += 24;
            using (var b = new SolidBrush(AppColors.Text))
            using (var fmt = new StringFormat { Alignment = StringAlignment.Far })
                g.DrawString(entry.Arabic, F.En(13.5f), b, new RectangleF(dcx, dcy, textW, arH + 4), fmt);
            dcy += arH + 6;
            using (var b = new SolidBrush(AppColors.Text))
                g.DrawString(Bn ? entry.Bn : entry.En, F.Pick(Bn, 11.5f), b, new RectangleF(dcx, dcy, textW, trH + 4));
            dcy += trH + 6;
            string srcLine = Bn ? entry.SourceBn : entry.SourceEn;
            if (entry.Type == "h" && !string.IsNullOrEmpty(entry.Grade))
                srcLine += Bn ? "  •  গ্রেড: " + entry.Grade : "  •  Grade: " + entry.Grade;
            Text(g, srcLine, F.Pick(Bn, 10), dcx, dcy, AppColors.Muted);
            dcy += 18;
            if (exH > 0)
            {
                dcy += 6;
                Text(g, S("ব্যাখ্যা", "Explanation"), F.Pick(Bn, 10.5f, true), dcx, dcy, AppColors.Text);
                dcy += 16;
                using (var b = new SolidBrush(AppColors.Text))
                    g.DrawString(Bn ? entry.ExplanationBn : entry.ExplanationEn, F.Pick(Bn, 11), b, new RectangleF(dcx, dcy, textW, exH + 4));
                dcy += exH;
            }
            dcy += 8;
            using (var b = new SolidBrush(AppColors.Muted))
            {
                string note = Bn ? DailyContent.NoteBn : DailyContent.NoteEn;
                int nbh = MeasureH(note, F.Pick(Bn, 9), textW);
                g.DrawString(note, F.Pick(Bn, 9), b, new RectangleF(dcx, dcy, textW, nbh + 2));
            }
            y = duaPanel.Bottom + 10;

            // ---- Ramadan ticker ----
            bool inRam;
            int daysLeft = PrayerHelpers.DaysUntilRamadan(Data.HijriDay, Data.HijriMonth, Data.HijriYear, out inRam);
            _tickerText = inRam
                ? S("রমজান চলছে, আজ " + BanglaText.ToBn(Data.HijriDay.ToString()) + " রমজান  •  সাহরি শেষ " + FmtS(t["Fajr"]) + "  •  ইফতার " + FmtS(t["Maghrib"]),
                    "Ramadan is ongoing, today is day " + Data.HijriDay + " of Ramadan  •  Sehri ends " + Fmt(t["Fajr"]) + "  •  Iftar " + Fmt(t["Maghrib"]))
                : S("রমজান আসতে বাকি " + BanglaText.ToBn(daysLeft.ToString()) + " দিন",
                    daysLeft + (daysLeft == 1 ? " day" : " days") + " left until Ramadan");
            var strip = new Rectangle(12, Height - 40, W - 24, 28);
            using (GraphicsPath path = Rounded(strip, 9))
            {
                using (var b = new SolidBrush(AppColors.PillBg)) g.FillPath(b, path);
                GraphicsState state = g.Save();
                g.SetClip(path);
                Font tf2 = F.Pick(Bn, 11, true);
                string text = "•••  " + _tickerText + "  •••";
                float tw2 = g.MeasureString(text, tf2).Width;
                if (tw2 < 1) tw2 = 1;
                if (_tickerX < -tw2) _tickerX += (int)tw2;
                if (_tickerX > W) _tickerX = W - (int)tw2 < 0 ? 0 : _tickerX;
                using (var b = new SolidBrush(Theme.TimeGreen))
                {
                    g.DrawString(text, tf2, b, _tickerX, strip.Y + 5);
                    g.DrawString(text, tf2, b, _tickerX + tw2, strip.Y + 5);
                }
                g.Restore(state);
            }
        }

        private void DrawListRow(Graphics g, Rectangle panel, int ry, string name, string key, DateTime time, bool isNext)
        {
            if (isNext)
            {
                using (var b = new SolidBrush(AppColors.PanelHi))
                    g.FillRectangle(b, panel.X + 1, ry, panel.Width - 2, 34);
                using (var b = new SolidBrush(Theme.TimeGreen))
                    g.FillRectangle(b, panel.X + 1, ry, 4, 34);
            }
            Text(g, name, F.Pick(Bn, 13), panel.X + 18, ry + 7, AppColors.Text);
            string ts = Fmt(time);
            TextR(g, ts, F.Pick(Bn, 13, true), panel.Right - 16, ry + 7, Theme.TimeGreen);
            if (key != null)
            {
                DateTime? jam = AppSettings.JamaatTime(key, Data);
                if (jam.HasValue)
                {
                    string js = S("জামাত ", "Jamaat ") + Fmt(jam.Value);
                    float tw = g.MeasureString(ts, F.Pick(Bn, 13, true)).Width;
                    TextR(g, js, F.Pick(Bn, 11), panel.Right - 24 - tw, ry + 8, AppColors.Muted);
                }
            }
            using (var pen = new Pen(Color.FromArgb(40, 40, 40), 1f))
                g.DrawLine(pen, panel.X + 14, ry + 35, panel.Right - 14, ry + 35);
        }

        private void DrawSunBody(Graphics g, float x, float y)
        {
            using (var pen = new Pen(Color.FromArgb(240, 180, 30), 1.8f))
            {
                for (int i = 0; i < 8; i++)
                {
                    double a = i * Math.PI / 4.0;
                    g.DrawLine(pen,
                        x + (float)(Math.Cos(a) * 10), y + (float)(Math.Sin(a) * 10),
                        x + (float)(Math.Cos(a) * 14.5), y + (float)(Math.Sin(a) * 14.5));
                }
            }
            using (var b = new SolidBrush(Color.FromArgb(255, 200, 45)))
                g.FillEllipse(b, x - 7, y - 7, 14, 14);
        }

        private void DrawMoonBody(Graphics g, float x, float y)
        {
            using (var path = new GraphicsPath())
            {
                path.FillMode = FillMode.Alternate;
                path.AddEllipse(x - 8, y - 8, 16, 16);
                path.AddEllipse(x - 3, y - 10, 14, 14);
                using (var b = new SolidBrush(Color.FromArgb(210, 210, 200)))
                    g.FillPath(b, path);
            }
        }

        private static void ToBengaliDate(DateTime date, out int day, out int monthIdx, out int year)
        {
            DateTime d = date.Date;
            year = d >= new DateTime(d.Year, 4, 14) ? d.Year - 593 : d.Year - 594;
            int startYear = year + 593;
            monthIdx = 0;
            day = 1;
            for (int i = 11; i >= 0; i--)
            {
                int gy = i <= 8 ? startYear : startYear + 1;
                var start = new DateTime(gy, BengaliMonthStart[i, 0], BengaliMonthStart[i, 1]);
                if (d >= start) { monthIdx = i; day = (d - start).Days + 1; return; }
            }
        }
    }

    // Qibla compass: a drawn circle with ticks, cardinal letters, and
    // an arrow pointing at the Qibla bearing for the current place.
    public class CompassControl : Control
    {
        public double Bearing;
        public bool Bn = true;

        public CompassControl()
        {
            DoubleBuffered = true;
            BackColor = AppColors.Bg;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            float cx = Width / 2f, cy = Height / 2f;
            float R = Math.Min(Width, Height) / 2f - 28;
            if (R < 40) return;
            using (var pen = new Pen(AppColors.Border, 2f)) g.DrawEllipse(pen, cx - R, cy - R, 2 * R, 2 * R);
            for (int i = 0; i < 72; i++)
            {
                double a = i * 5 * Math.PI / 180.0;
                float len = i % 18 == 0 ? 14 : (i % 6 == 0 ? 10 : 5);
                using (var pen = new Pen(AppColors.Muted, i % 18 == 0 ? 2f : 1f))
                    g.DrawLine(pen,
                        cx + (float)(Math.Sin(a) * (R - len)), cy - (float)(Math.Cos(a) * (R - len)),
                        cx + (float)(Math.Sin(a) * R), cy - (float)(Math.Cos(a) * R));
            }
            string[] cards = { "N", "E", "S", "W" };
            string[] cardsBn = { "উ", "পূ", "দ", "প" };
            for (int i = 0; i < 4; i++)
            {
                double a = i * Math.PI / 2.0;
                string label = Bn ? cardsBn[i] : cards[i];
                Font f = F.Pick(Bn, 13, true);
                SizeF sz = g.MeasureString(label, f);
                using (var b = new SolidBrush(i == 0 ? Theme.Red : AppColors.Text))
                    g.DrawString(label, f, b,
                        cx + (float)(Math.Sin(a) * (R - 30)) - sz.Width / 2,
                        cy - (float)(Math.Cos(a) * (R - 30)) - sz.Height / 2);
            }
            // Qibla arrow
            double ba = Bearing * Math.PI / 180.0;
            float ax = cx + (float)(Math.Sin(ba) * (R - 44));
            float ay = cy - (float)(Math.Cos(ba) * (R - 44));
            using (var pen = new Pen(Theme.TimeGreen, 3.5f))
            {
                g.DrawLine(pen, cx, cy, ax, ay);
                double ha1 = ba + Math.PI - 0.42, ha2 = ba + Math.PI + 0.42;
                g.DrawLine(pen, ax, ay, ax + (float)(Math.Sin(ha1) * 16), ay - (float)(Math.Cos(ha1) * 16));
                g.DrawLine(pen, ax, ay, ax + (float)(Math.Sin(ha2) * 16), ay - (float)(Math.Cos(ha2) * 16));
            }
            // Kaaba marker: a small dark square with a gold band
            g.FillRectangle(Brushes.Black, ax - 8, ay - 8, 16, 16);
            using (var pen = new Pen(Color.FromArgb(200, 170, 60), 2f)) g.DrawRectangle(pen, ax - 8, ay - 8, 16, 16);
            g.FillEllipse(Brushes.White, cx - 4, cy - 4, 8, 8);
        }
    }

    // Month grid for the calendar page. Sunday first.
    public class CalGrid : Control
    {
        public int Year = DateTime.Now.Year;
        public int Month = DateTime.Now.Month;
        public int SelectedDay = DateTime.Now.Day;
        public bool Bn = true;
        public HashSet<int> DaysWithData = new HashSet<int>();
        public Action<int> DaySelected;

        public CalGrid()
        {
            DoubleBuffered = true;
            BackColor = AppColors.Bg;
        }

        private Rectangle CellRect(int index)
        {
            int cw = Width / 7;
            int hh = 26;
            int row = index / 7, col = index % 7;
            return new Rectangle(col * cw + 2, hh + row * 46 + 2, cw - 4, 42);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            int first = (int)new DateTime(Year, Month, 1).DayOfWeek;
            int days = DateTime.DaysInMonth(Year, Month);
            for (int d = 1; d <= days; d++)
            {
                if (CellRect(first + d - 1).Contains(e.Location))
                {
                    SelectedDay = d;
                    Invalidate();
                    if (DaySelected != null) DaySelected(d);
                    return;
                }
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            string[] wdEn = { "Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat" };
            string[] wdBn = { "রবি", "সোম", "মঙ্গল", "বুধ", "বৃহ", "শুক্র", "শনি" };
            int cw = Width / 7;
            for (int i = 0; i < 7; i++)
            {
                string s = Bn ? wdBn[i] : wdEn[i];
                Font f = F.Pick(Bn, 11, true);
                float w = g.MeasureString(s, f).Width;
                using (var b = new SolidBrush(AppColors.Muted))
                    g.DrawString(s, f, b, i * cw + (cw - w) / 2, 4);
            }
            int first = (int)new DateTime(Year, Month, 1).DayOfWeek;
            int days = DateTime.DaysInMonth(Year, Month);
            DateTime today = DateTime.Now.Date;
            for (int d = 1; d <= days; d++)
            {
                Rectangle r = CellRect(first + d - 1);
                bool isToday = today.Year == Year && today.Month == Month && today.Day == d;
                bool isSel = d == SelectedDay;
                if (isSel)
                {
                    using (var path = new GraphicsPath())
                    {
                        path.AddEllipse(r.X, r.Y, r.Width, r.Height);
                        using (var b = new SolidBrush(AppColors.PillBg)) g.FillPath(b, path);
                    }
                }
                else if (isToday)
                {
                    using (var pen = new Pen(Theme.TimeGreen, 1.6f)) g.DrawEllipse(pen, r.X, r.Y, r.Width, r.Height);
                }
                string s = Bn ? BanglaText.ToBn(d.ToString()) : d.ToString();
                Font f = F.Pick(Bn, 13, isSel || isToday);
                SizeF sz = g.MeasureString(s, f);
                using (var b = new SolidBrush(isSel ? Theme.TimeGreen : AppColors.Text))
                    g.DrawString(s, f, b, r.X + (r.Width - sz.Width) / 2, r.Y + (r.Height - sz.Height) / 2);
                if (DaysWithData.Contains(d))
                {
                    using (var b = new SolidBrush(AppColors.Muted))
                        g.FillEllipse(b, r.X + r.Width / 2 - 2, r.Bottom - 8, 4, 4);
                }
            }
        }
    }
}
