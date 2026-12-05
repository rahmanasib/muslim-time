using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Media;
using System.Net.NetworkInformation;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PrayerWidget
{
    // Main widget window. Everything except the buttons and dropdowns is
    // owner drawn in OnPaint: flat Nothing OS style, light and dark themes,
    // Bangla and English, one accent color per waqt, red only for forbidden
    // times, a real sun (or moon) travelling on a 180 degree arc.
    public class MainForm : Form
    {
        private const int CardW = 320;
        private const int CompactH = 263;
        private const int FullH = 736;

        private static readonly string[] HijriMonthsEn =
        {
            "Muharram", "Safar", "Rabi al-Awwal", "Rabi al-Thani", "Jumada al-Ula",
            "Jumada al-Akhirah", "Rajab", "Shaban", "Ramadan", "Shawwal",
            "Dhul-Qadah", "Dhul-Hijjah"
        };

        private class PDef
        {
            public string Key, En, Bn;
            public bool IsPrayer;
        }

        private static readonly PDef[] PrayerList =
        {
            new PDef { Key = "Fajr", En = "Fajr", Bn = "ফজর", IsPrayer = true },
            new PDef { Key = "Sunrise", En = "Sunrise", Bn = "সূর্যোদয়", IsPrayer = false },
            new PDef { Key = "Dhuhr", En = "Dhuhr", Bn = "যোহর", IsPrayer = true },
            new PDef { Key = "Asr", En = "Asr", Bn = "আসর", IsPrayer = true },
            new PDef { Key = "Sunset", En = "Sunset", Bn = "সূর্যাস্ত", IsPrayer = false },
            new PDef { Key = "Maghrib", En = "Maghrib", Bn = "মাগরিব", IsPrayer = true },
            new PDef { Key = "Isha", En = "Isha", Bn = "এশা", IsPrayer = true }
        };

        private static readonly string[] HijriMonthsBn =
        {
            "মুহাররম", "সফর", "রবিউল আউয়াল", "রবিউস সানি", "জুমাদাল উলা",
            "জুমাদাল আখিরা", "রজব", "শাবান", "রমজান", "শাওয়াল", "জিলকদ", "জিলহজ"
        };

        // Contributors shown on the About page. Anyone who contributes
        // code or releases an update adds their name here, and in
        // CONTRIBUTORS.md in the source. One obvious place, one line
        // per person.
        private static readonly string[] Contributors =
        {
            "Ummate Muhammad"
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

        // Gregorian (month, day) on which each Bengali month starts in the
        // Bangladesh revised calendar. Boishakh (index 0) starts in April
        // of the Gregorian year the Bengali year begins in; Magh, Falgun
        // and Chaitra (indices 9 to 11) start in the following Gregorian
        // year. Because every start date is fixed, month lengths, Falgun
        // included, come out right in leap and non-leap years alike.
        private static readonly int[,] BengaliMonthStart =
        {
            { 4, 14 }, { 5, 15 }, { 6, 15 }, { 7, 16 }, { 8, 16 }, { 9, 16 },
            { 10, 17 }, { 11, 16 }, { 12, 16 }, { 1, 15 }, { 2, 14 }, { 3, 15 }
        };

        // Bangladesh revised Bengali calendar: the Bengali year begins on
        // 14 April, so it is the Gregorian year minus 593 from 14 April to
        // 31 December and minus 594 from 1 January to 13 April.
        private static void ToBengaliDate(DateTime date, out int day, out int monthIdx, out int year)
        {
            DateTime d = date.Date;
            year = d >= new DateTime(d.Year, 4, 14) ? d.Year - 593 : d.Year - 594;
            int startYear = year + 593; // Gregorian year this Bengali year began in
            monthIdx = 0;
            day = 1;
            for (int i = 11; i >= 0; i--)
            {
                int gy = i <= 8 ? startYear : startYear + 1;
                var start = new DateTime(gy, BengaliMonthStart[i, 0], BengaliMonthStart[i, 1]);
                if (d >= start) { monthIdx = i; day = (d - start).Days + 1; return; }
            }
        }

        private readonly Timer _timer = new Timer();
        private DayData _data;
        private string _madhab = "Hanafi";
        private string _locationName = "GPS";
        private string _lang = "bn";
        private bool _dark;
        private bool _soundOn = true;
        private bool _firstRun;
        private double _lat = 23.8103, _lon = 90.4125;
        private bool _usingGps;
        private bool _coordsReady;
        private bool _expanded;
        private bool _showInfo;
        private bool _showAbout;
        private bool _vpnBlocked;
        private int _tickCount;
        private DateTime _lastLoadedDate = DateTime.MinValue;
        private DateTime _lastTick = DateTime.Now;
        private bool _primed, _wasForbidden;
        private int _activeForbidden = -1;
        private bool _infoPulse;
        private int _infoBtnSize = 22;
        private NotifyIcon _tray;
        private ToolStripMenuItem _trayOpenItem, _trayExitItem;
        private Bitmap _trayBmp;

        private Theme.Palette _pal;
        private Color _accent = Theme.Red;

        // display strings, recomputed every second in UpdateUI
        private string _hijriText = "";
        private string _dateText = "";
        private string _bengaliText = "";
        private string _currentText = "";
        private string _rangeText = "";
        private string _countText = "";
        private string _placeText = "";
        private readonly string[] _sideLines = new string[4];
        private float _sunX = -100, _sunY = -100;
        private bool _sunUp;

        private readonly Font _fHijriBn, _fHijriEn, _fHijriBnFit, _fHijriEnFit, _fDate, _fCurrentBn, _fCurrentEn,
            _fRange, _fCount, _fSideBn, _fSideEn, _fRowNameBn, _fRowNameEn,
            _fRowTimeBn, _fRowTimeEn, _fTitleBn, _fTitleEn, _fSmallBn, _fSmallEn, _fInfo,
            _fDateEn, _fRangeEn, _fCountEn, _fInfoTitleBn, _fInfoTitleEn, _fInfoBodyBn, _fInfoBodyEn;

        private readonly Label _minBtn, _maxBtn, _closeBtn,
            _iconLabel, _expandBtn, _infoBtn, _backBtn, _aboutBtn;
        private readonly Panel _iconPanel;
                private readonly List<Control> _expandedControls = new List<Control>();
        private readonly SoundPlayer _voicePlayer, _alarmPlayer;

        private bool _guard;
        private string _tickerText = "";
        private int _tickerX = 320;

        // Integration with the full app window. In standalone mode (the
        // --widget-only startup path) the widget owns the process: its
        // close button and tray Exit close the app. When the full app
        // hosts the widget, the close button only hides the card and
        // tray Exit asks the app to shut everything down.
        public bool StandaloneMode = true;
        public Action ExitAppAction;

        public void SetWidgetTopMost(bool on) { TopMost = on; }

        // Applies settings changed from the full app's Settings page:
        // stores them, saves, and reloads the times.
        public void ApplyExternalSettings(string madhab, string locationName, string lang, bool soundOn)
        {
            _madhab = madhab;
            _locationName = locationName;
            _lang = lang;
            _soundOn = soundOn;
            SaveAll();
            ApplyTheme();
            ApplyLanguage();
            if (_locationName == "GPS") { _coordsReady = false; _usingGps = false; }
            else
            {
                foreach (District d in Districts.All)
                    if (d.Name == _locationName) { _lat = d.Lat; _lon = d.Lon; break; }
                _coordsReady = true;
                _usingGps = false;
            }
            _data = null;
            _currentText = S("অপেক্ষা করুন...", "Please wait...");
            _ = ReloadAsync(true);
        }

        // The widget has no settings controls of its own. On the
        // regular tick it re-reads the shared settings file, so changes
        // made in the full app (or in another widget process) are
        // picked up here too: location mode and district, madhab,
        // language and the alarm on/off switch all follow the app.
        private void ReloadSettingsFromDisk()
        {
            string m, loc, lang;
            bool snd, dk;
            PrayerService.LoadSettings(out m, out loc, out snd, out lang, out dk);
            if (m == _madhab && loc == _locationName && lang == _lang && snd == _soundOn) return;
            _madhab = m;
            _locationName = loc;
            _lang = lang;
            _soundOn = snd;
            ApplyTheme();
            ApplyLanguage();
            if (_locationName == "GPS") { _coordsReady = false; _usingGps = false; }
            else
            {
                foreach (District d in Districts.All)
                    if (d.Name == _locationName) { _lat = d.Lat; _lon = d.Lon; break; }
                _coordsReady = true;
                _usingGps = false;
            }
            _data = null;
            _currentText = S("অপেক্ষা করুন...", "Please wait...");
            _ = ReloadAsync(true);
        }

        private bool _dragging;
        private Point _dragStart;

        public MainForm()
        {
            _firstRun = !PrayerService.LoadSettings(out _madhab, out _locationName, out _soundOn, out _lang, out _dark);
            _dark = true;
            _pal = Theme.Dark;

            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Location = new Point(Screen.PrimaryScreen.WorkingArea.Width - CardW - 16, 16);
            ClientSize = new Size(CardW, CompactH);
            BackColor = _pal.Bg;
            Text = "Muslim Time";
            Icon = AppIcon.Shared;
            TopMost = false;
            ShowInTaskbar = false;
            MaximizeBox = false;
            DoubleBuffered = true;

            _fHijriBn = Theme.BnFont(13.5f, true);
            _fHijriEn = Theme.DotFont(11f);
            _fHijriBnFit = Theme.BnFont(12f, true);
            _fHijriEnFit = Theme.DotFont(10f);
            _fDate = Theme.BnFont(10.5f, false);
            _fDateEn = Theme.DotFont(10.5f);
            _fCurrentBn = Theme.BnFont(24f, true);
            _fCurrentEn = Theme.DotFont(20f);
            _fRange = Theme.BnFont(11.5f, false);
            _fRangeEn = Theme.DotFont(11f);
            _fCount = Theme.BnFont(10.5f, false);
            _fCountEn = Theme.DotFont(10f);
            _fSideBn = Theme.BnFont(9f, false);
            _fSideEn = Theme.EnFont(9f, false);
            _fRowNameBn = Theme.BnFont(11.5f, false);
            _fRowNameEn = Theme.EnFont(11f, false);
            _fRowTimeBn = Theme.BnFont(11.5f, true);
            _fRowTimeEn = Theme.DotFont(12f);
            _fTitleBn = Theme.BnFont(11.5f, true);
            _fTitleEn = Theme.EnFont(11f, true);
            _fSmallBn = Theme.BnFont(8.5f, false);
            _fSmallEn = Theme.EnFont(8.5f, false);
            _fInfo = Theme.BnFont(9f, false);
            _fInfoTitleBn = Theme.BnFont(14f, true);
            _fInfoTitleEn = Theme.EnFont(13f, true);
            _fInfoBodyBn = Theme.BnFont(11.5f, false);
            _fInfoBodyEn = Theme.EnFont(11f, false);

            // top bar buttons, each on its own panel colored square so they
            // stay clearly visible against the card
            // Windows style caption buttons only: minimize, maximize, close
            _minBtn = TopButton(230, 26); _minBtn.Text = "—";
            _maxBtn = TopButton(258, 26); _maxBtn.Text = "□";
            _closeBtn = TopButton(286, 26); _closeBtn.Text = "✕";
            _minBtn.Font = Theme.SymbolFont(10f);
            _maxBtn.Font = Theme.SymbolFont(10f);
            _closeBtn.Font = Theme.SymbolFont(10f);
            _minBtn.Click += (s, e) => MinimizeToTray();
            _maxBtn.Click += (s, e) => ToggleExpand();
            _closeBtn.Click += (s, e) => { if (StandaloneMode) Close(); else Hide(); };
            foreach (Label b in new[] { _minBtn, _maxBtn })
            {
                b.MouseEnter += (s, e) => { b.BackColor = HoverShade(); };
                b.MouseLeave += (s, e) => { b.BackColor = _pal.Panel; b.ForeColor = _pal.Text; };
            }
            _closeBtn.MouseEnter += (s, e) => { _closeBtn.BackColor = Color.FromArgb(232, 17, 35); _closeBtn.ForeColor = Color.White; };
            _closeBtn.MouseLeave += (s, e) => { _closeBtn.BackColor = _pal.Panel; _closeBtn.ForeColor = _pal.Text; };
            _iconPanel = new Panel { Location = new Point(10, 37), Size = new Size(30, 30) };
            _iconLabel = new Label
            {
                Text = "☪",
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleCenter,
                Font = Theme.SymbolFont(14f)
            };
            _iconPanel.Controls.Add(_iconLabel);
            Controls.Add(_iconPanel);

            _infoBtn = new Label
            {
                Text = "",
                Location = new Point(284, 150),
                Size = new Size(22, 22),
                Visible = false,
                Cursor = Cursors.Hand
            };
            _infoBtn.Click += (s, e) => ShowAsrInfo();
            _infoBtn.Paint += PaintInfoBtn;
            using (var ip = new GraphicsPath()) { ip.AddEllipse(0, 0, 22, 22); _infoBtn.Region = new Region(ip); }
            Controls.Add(_infoBtn);

            _expandBtn = new Label
            {
                Location = new Point(187, 241),
                Size = new Size(125, 18),
                TextAlign = ContentAlignment.MiddleRight,
                Cursor = Cursors.Hand
            };
            _expandBtn.Click += (s, e) => ToggleExpand();
            Controls.Add(_expandBtn);

            // About button: bottom left of the expanded view only, next
            // to the Collapse control. Never in the top bar, which keeps
            // only the three Windows style buttons.
            _aboutBtn = new Label
            {
                Location = new Point(14, 704),
                Size = new Size(90, 18),
                TextAlign = ContentAlignment.MiddleLeft,
                Cursor = Cursors.Hand,
                Visible = false
            };
            _aboutBtn.Click += (s, e) => ShowAbout();
            Controls.Add(_aboutBtn);
            _expandedControls.Add(_aboutBtn);

            _backBtn = new Label
            {
                Location = new Point(14, 10),
                Size = new Size(120, 26),
                TextAlign = ContentAlignment.MiddleLeft,
                Cursor = Cursors.Hand,
                Visible = false
            };
            _backBtn.Click += (s, e) => { if (_showAbout) CloseAbout(); else CloseInfo(); };
            Controls.Add(_backBtn);

            // No settings controls on the widget: location, madhab,
            // language and alarm come from the shared settings (see
            // ReloadSettingsFromDisk). Only the initial district
            // coordinates are resolved here.
            if (_locationName != "GPS")
            {
                foreach (District d in Districts.All)
                {
                    if (d.Name == _locationName) { _lat = d.Lat; _lon = d.Lon; _coordsReady = true; break; }
                }
            }

            _voicePlayer = LoadSound("PrayerWidget.ForbiddenVoice.wav");
            _alarmPlayer = LoadSound("PrayerWidget.PrayerAlarm.wav");

            ApplyTheme();
            ApplyLanguage();
            _currentText = S("অপেক্ষা করুন...", "Please wait...");

            MouseDown += OnDragStart;
            MouseMove += OnDragMove;
            MouseUp += (s, e) => _dragging = false;

            _tray = new NotifyIcon { Icon = AppIcon.Shared ?? MakeTrayIcon(), Text = "Muslim Time", Visible = true };
            _trayOpenItem = new ToolStripMenuItem("Open", null, (s2, e2) => RestoreFromTray());
            _trayExitItem = new ToolStripMenuItem("Exit", null, (s2, e2) => { if (StandaloneMode) Close(); else if (ExitAppAction != null) ExitAppAction(); else Close(); });
            var trayMenu = new ContextMenuStrip();
            trayMenu.Items.Add(_trayOpenItem);
            trayMenu.Items.Add(_trayExitItem);
            _tray.ContextMenuStrip = trayMenu;
            _tray.DoubleClick += (s2, e2) => RestoreFromTray();
            FormClosed += (s2, e2) => { _tray.Visible = false; _tray.Dispose(); };

            _timer.Interval = 1000;
            _timer.Tick += OnTick;
            _timer.Start();

            Shown += async (s, e) =>
            {
                RefreshVpnState();
                if (_firstRun) ToggleExpand();
                await ReloadAsync(false);
            };
        }

        private bool Bn => _lang == "bn";
        private string S(string bn, string en) => Bn ? bn : en;

        private Color HoverShade()
        {
            Color c = _pal.Panel;
            int d = _dark ? 32 : -24;
            int Clamp(int v) => Math.Max(0, Math.Min(255, v));
            return Color.FromArgb(Clamp(c.R + d), Clamp(c.G + d), Clamp(c.B + d));
        }

        private Label TopButton(int x, int w)
        {
            var b = new Label
            {
                Location = new Point(x, 4),
                Size = new Size(w, 22),
                TextAlign = ContentAlignment.MiddleCenter,
                Cursor = Cursors.Hand
            };
            Controls.Add(b);
            return b;
        }

        private static SoundPlayer LoadSound(string resourceName)
        {
            try
            {
                Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName);
                if (stream == null) return null;
                return new SoundPlayer(stream);
            }
            catch { return null; }
        }

        private void SaveAll()
        {
            PrayerService.SaveSettings(_madhab, _locationName, _soundOn, _lang, _dark);
        }

        private void ApplyTheme()
        {
            _pal = _dark ? Theme.Dark : Theme.Light;
            BackColor = _pal.Bg;
            foreach (Label b in new[] { _minBtn, _maxBtn, _closeBtn })
            {
                b.BackColor = _pal.Panel;
                b.ForeColor = _pal.Text;
            }
            _iconPanel.BackColor = _pal.Panel;
            _iconLabel.BackColor = _pal.Panel;
            _iconLabel.ForeColor = Theme.Red;
            _expandBtn.ForeColor = _pal.Text;
            _aboutBtn.ForeColor = _pal.Text;
            _infoBtn.BackColor = _pal.Bg;
            _infoBtn.Invalidate();
            _backBtn.ForeColor = _pal.Text;
            _backBtn.BackColor = _pal.Bg;
            Invalidate();
        }

        private void ApplyLanguage()
        {
            if (_trayOpenItem != null) _trayOpenItem.Text = S("খুলুন", "Open");
            if (_trayExitItem != null) _trayExitItem.Text = S("বন্ধ করুন", "Exit");
            _backBtn.Text = S("‹ ফিরে যান", "‹ Back");
            _backBtn.Font = Bn ? _fTitleBn : _fTitleEn;
            if (_data == null) _currentText = S("অপেক্ষা করুন...", "Please wait...");
            if (_showInfo) ShowAsrInfo();
            if (_showAbout) ShowAbout();
            RefreshExpandText();
            Invalidate();
        }

        // Alarm Test: the forbidden time voice first, then the prayer
        // time beep, played one after the other on a background thread
        // so the user hears exactly what each alarm sounds like.
        private void TestAlarms()
        {
            var voice = LoadSound("PrayerWidget.ForbiddenVoice.wav");
            var alarm = LoadSound("PrayerWidget.PrayerAlarm.wav");
            System.Threading.Tasks.Task.Run(() =>
            {
                try
                {
                    if (voice != null) voice.PlaySync();
                    if (alarm != null) alarm.PlaySync();
                }
                catch { }
            });
        }

        private void RefreshExpandText()
        {
            _expandBtn.Text = _expanded ? S("ছোট করুন ▴", "Collapse ▴") : S("পুরোটা দেখুন ▾", "See Full ▾");
            _maxBtn.Text = _expanded ? "❐" : "□";
            _expandBtn.Font = Bn ? Theme.BnFont(9.5f, false) : Theme.EnFont(9.5f, false);
            _aboutBtn.Text = S("সম্পর্কে", "About");
            _aboutBtn.Font = Bn ? Theme.BnFont(9.5f, false) : Theme.EnFont(9.5f, false);
        }

        // The i button: a transparent circle outline with an i inside,
        // never a filled red disc. In compact view it appears while the
        // sunset forbidden time is running; in the expanded view it always
        // sits beside the Sunset forbidden row. This method only decides
        // visibility. The exact position is set during OnPaint with
        // Graphics.MeasureString on the very text the button belongs to,
        // so it always lands right after that text, fully inside the
        // card, never half cut off at the edge.
        private void LayoutInfoBtn(int active)
        {
            if (_showInfo || _showAbout) { _infoBtn.Visible = false; return; }
            _infoBtn.Visible = _expanded ? _data != null : active == 2;
        }

        // Places the i button at x, vertically centered on the exact line
        // box of the label text it belongs to. textTopY is the y the label
        // text is drawn at and labelFont is that label's font, so the
        // button's center lands on the text line's center, level with the
        // words, never riding up into the row above. The button size is
        // the label font's line height plus 2px (clamped 16..22), so it
        // always fits inside its own single row.
        private void PlaceInfoBtn(Graphics g, int bx, int textTopY, Font labelFont)
        {
            float lineH = labelFont.GetHeight(g);
            int bs = (int)Math.Round(lineH) + 2;
            if (bs > 22) bs = 22;
            if (bs < 16) bs = 16;
            int by = textTopY + (int)Math.Round((lineH - bs) / 2f);
            if (_infoBtnSize != bs)
            {
                _infoBtnSize = bs;
                _infoBtn.Size = new Size(bs, bs);
                using (var ip = new GraphicsPath()) { ip.AddEllipse(0, 0, bs, bs); _infoBtn.Region = new Region(ip); }
            }
            _infoBtn.Location = new Point(bx, by);
        }

        private void PaintInfoBtn(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            int bs = _infoBtn.ClientSize.Width;
            using (var b = new SolidBrush(_pal.Bg)) g.FillRectangle(b, 0, 0, bs, bs);
            // Subtle pulse so users can tell the button is clickable: the
            // existing 1 second tick flips _infoPulse and invalidates only
            // this small label, so the outline gently breathes between a
            // dimmer and a brighter state at negligible cost.
            int alpha = _infoPulse ? 255 : 165;
            Color ring = Color.FromArgb(alpha, _pal.Text);
            using (var p = new Pen(ring, _infoPulse ? 1.6f : 1.3f)) g.DrawEllipse(p, 1, 1, bs - 2, bs - 2);
            using (var f = new Font("Segoe UI", Math.Max(9f, bs * 0.5f), FontStyle.Bold))
            using (var b = new SolidBrush(ring))
            {
                var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                g.DrawString("i", f, b, new RectangleF(0, 1, bs, bs), fmt);
            }
        }

        private string InfoTitle => S("সূর্যাস্তের নিষিদ্ধ সময়", "Sunset Forbidden Time");

        private string InfoBody => S(
            "শুধুমাত্র আজকের দিনের আসরের সালাতটাই এই নিষিদ্ধ সময়ে পড়া যাবে। তাছাড়া অন্য কোনো দিনের আসরের সালাত অথবা এই দিনের অন্য কোনো সালাত এই সময়ে পড়া যাবে না।\n\nকেন এই ব্যতিক্রম:\n\nরাসূলুল্লাহ (সা.) বলেছেন, তোমাদের কেউ যেন সূর্যোদয় ও সূর্যাস্তের সময়কে সালাতের জন্য বেছে না নেয় (সহীহ বুখারী ৫৮৫)। ইবনে উমর (রা.) বলেন, তিনি সাহাবীদের যেভাবে সালাত পড়তে দেখেছেন সেভাবেই পড়েন, আর সূর্যোদয় ও সূর্যাস্তের সময় ছাড়া দিনে বা রাতে সালাত পড়তে তিনি কাউকে বাধা দেন না (সহীহ বুখারী ৫৮৯)।\n\nতবে আজকের আসর তখনো পড়া না হয়ে থাকলে তা সূর্যাস্তের আগেই শুরু করতে হবে। রাসূলুল্লাহ (সা.) বলেছেন, যে ব্যক্তি সূর্যাস্তের আগে আসরের এক রাকাত পেয়ে গেল, সে যেন তার সালাত পূর্ণ করে (সহীহ বুখারী ৫৫৬)। তাই আজকের আসর এই সময়েও তার ওয়াক্তের মধ্যেই পড়া যায়, কিন্তু অন্য কোনো সালাত নতুন করে এই সময়ে শুরু করা যাবে না।",
            "Only today's Asr prayer may be prayed in this forbidden time. No other day's Asr prayer, and no other prayer of today, may be prayed in this time.\n\nWhy this exception:\n\nThe Messenger of Allah, Hazrat Muhammad (peace be upon him) said: None of you should choose to pray at sunrise or at sunset (Sahih al-Bukhari 585). Ibn Umar (may Allah be pleased with him) said he prayed as he saw the Companions pray, and he forbade no one from praying at any time of the day or night, except at sunrise and sunset (Sahih al-Bukhari 589).\n\nBut if today's Asr has not yet been prayed, it must be started before the sun sets. The Messenger of Allah, Hazrat Muhammad (peace be upon him) said: Whoever catches one rak'a of the Asr prayer before sunset should complete his prayer (Sahih al-Bukhari 556). So today's Asr is still prayed within its own time in this period, while no other prayer may be newly started in this time.");

        // Clicking the i button grows the card itself into a reading page
        // with the explanation, sized to fit the text, not a popup box.
        private void ShowAsrInfo()
        {
            _showInfo = true;
            int h = 560;
            using (Graphics g = CreateGraphics())
            {
                SizeF sz = g.MeasureString(InfoBody, Bn ? _fInfoBodyBn : _fInfoBodyEn, CardW - 28);
                h = 92 + (int)Math.Ceiling(sz.Height) + 58;
            }
            ClientSize = new Size(CardW, h);
            foreach (Control c in _expandedControls) c.Visible = false;
            _expandBtn.Visible = false;
            _infoBtn.Visible = false;
            _iconPanel.Visible = false;
            _backBtn.Location = new Point(14, h - 40);
            _backBtn.Visible = true;
            Invalidate();
        }

        private void CloseInfo()
        {
            _showInfo = false;
            ClientSize = new Size(CardW, _expanded ? FullH : CompactH);
            foreach (Control c in _expandedControls) c.Visible = _expanded;
            _expandBtn.Visible = true;
            _iconPanel.Visible = true;
            _backBtn.Visible = false;
            LayoutInfoBtn(_activeForbidden);
            Invalidate();
        }

        private void DrawInfo(Graphics g)
        {
            DrawText(g, InfoTitle, Bn ? _fInfoTitleBn : _fInfoTitleEn, 14, 46, _pal.Text);
            using (var b = new SolidBrush(_pal.Text))
                g.DrawString(InfoBody, Bn ? _fInfoBodyBn : _fInfoBodyEn, b, new RectangleF(14, 84, CardW - 28, ClientSize.Height - 140));
        }

        // About page body: version read from the single Program.AppVersion
        // constant, developer credit, the contributors list, license line.
        private string AboutBody
        {
            get
            {
                string names = string.Join("\n", Contributors);
                string body = S(
                    "সংস্করণ " + BanglaText.ToBn(Program.AppVersion) +
                    "\n\nডেভেলপার: উম্মতে মুহাম্মদ\n\nঅবদানকারী:\n" + names +
                    "\n\nএটি সম্পূর্ণ ফ্রি এবং ওপেন সোর্স সফটওয়্যার (MIT License)।",
                    "Version " + Program.AppVersion +
                    "\n\nDeveloped by Ummate Muhammad\n\nContributors:\n" + names +
                    "\n\nFree and open source software, under the MIT License.");
                return body + "\n\n" + S(DailyContent.CreditsBn, DailyContent.CreditsEn) + "\n\n" + S(DailyContent.NoteBn, DailyContent.NoteEn);
            }
        }

        // The About page works like the info page: the card itself grows
        // into a reading page sized to its text, with a Back button.
        private void ShowAbout()
        {
            _showAbout = true;
            int h = 300;
            using (Graphics g = CreateGraphics())
            {
                SizeF sz = g.MeasureString(AboutBody, Bn ? _fInfoBodyBn : _fInfoBodyEn, CardW - 28);
                h = 92 + (int)Math.Ceiling(sz.Height) + 58;
                if (h < 260) h = 260;
            }
            ClientSize = new Size(CardW, h);
            foreach (Control c in _expandedControls) c.Visible = false;
            _expandBtn.Visible = false;
            _infoBtn.Visible = false;
            _iconPanel.Visible = false;
            _backBtn.Location = new Point(14, h - 40);
            _backBtn.Visible = true;
            Invalidate();
        }

        private void CloseAbout()
        {
            _showAbout = false;
            // About is only reachable from the expanded view, so Back
            // always returns to that previous expanded state.
            ClientSize = new Size(CardW, FullH);
            foreach (Control c in _expandedControls) c.Visible = true;
            _expandBtn.Visible = true;
            _iconPanel.Visible = true;
            _backBtn.Visible = false;
            LayoutInfoBtn(_activeForbidden);
            Invalidate();
        }

        private void DrawAbout(Graphics g)
        {
            DrawText(g, "Muslim Time", Bn ? _fInfoTitleBn : _fInfoTitleEn, 14, 46, _pal.Text);
            using (var b = new SolidBrush(_pal.Text))
                g.DrawString(AboutBody, Bn ? _fInfoBodyBn : _fInfoBodyEn, b, new RectangleF(14, 84, CardW - 28, ClientSize.Height - 140));
        }

        // Minimize goes to the system tray, never to nowhere: the tray icon
        // by the clock brings the widget back with a double click.
        private void MinimizeToTray()
        {
            _tray.ShowBalloonTip(2500, "Muslim Time",
                S("Muslim Time সিস্টেম ট্রেতে গেছে। ফিরিয়ে আনতে ট্রে আইকনে ডাবল ক্লিক করুন।",
                  "Muslim Time moved to the system tray. Double click the tray icon to bring it back."),
                ToolTipIcon.Info);
            Hide();
        }

        private void RestoreFromTray()
        {
            Show();
            WindowState = FormWindowState.Normal;
            Activate();
        }

        private Icon MakeTrayIcon()
        {
            _trayBmp = new Bitmap(32, 32);
            using (Graphics g = Graphics.FromImage(_trayBmp))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.Clear(Color.FromArgb(10, 10, 10));
                using (var path = new GraphicsPath())
                {
                    path.FillMode = FillMode.Alternate;
                    path.AddEllipse(6, 5, 22, 22);
                    path.AddEllipse(14, 3, 20, 20);
                    using (var b = new SolidBrush(Color.FromArgb(255, 200, 45)))
                        g.FillPath(b, path);
                }
            }
            return Icon.FromHandle(_trayBmp.GetHicon());
        }

        // Drag the borderless card from anywhere on its surface: report the
        // client area as a title bar so Windows moves the window natively.
        // Child controls (buttons, dropdowns) keep their own mouse handling.
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == 0x0084 && m.Result.ToInt32() == 1) // WM_NCHITTEST, HTCLIENT
            {
                m.Result = (IntPtr)2; // HTCAPTION
            }
        }

        private void ToggleExpand()
        {
            if (_vpnBlocked) return;
            _expanded = !_expanded;
            ClientSize = new Size(CardW, _expanded ? FullH : CompactH);
            foreach (Control c in _expandedControls) c.Visible = _expanded;
            _expandBtn.Location = _expanded ? new Point(187, 704) : new Point(187, 241);
            RefreshExpandText();
            LayoutInfoBtn(_activeForbidden);
            Invalidate();
        }

        // A VPN makes the IP based location wrong, so prayer times could
        // be shown for the wrong place. While any VPN style adapter is up,
        // the app shows a warning and cannot be used; it recovers by
        // itself as soon as the VPN is turned off.
        private static bool IsVpnActive()
        {
            try
            {
                foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel ||
                        ni.NetworkInterfaceType == NetworkInterfaceType.Ppp)
                        return true;
                    string s = (ni.Name + " " + ni.Description).ToLowerInvariant();
                    if (s.Contains("vpn") || s.Contains("tap") || s.Contains("wintun") ||
                        s.Contains("wireguard") || s.Contains("openvpn") || s.Contains("tailscale") ||
                        s.Contains("zerotier") || s.Contains("hamachi") || s.Contains("radmin") ||
                        s.Contains("nordvpn") || s.Contains("expressvpn") || s.Contains("surfshark") ||
                        s.Contains("proton") || s.Contains("fortinet") || s.Contains("cisco anyconnect"))
                        return true;
                }
            }
            catch { }
            return false;
        }

        private void RefreshVpnState()
        {
            bool v = IsVpnActive();
            if (v == _vpnBlocked) return;
            _vpnBlocked = v;
            if (_vpnBlocked)
            {
                foreach (Control c in _expandedControls) c.Visible = false;
                _expandBtn.Visible = false;
                _infoBtn.Visible = false;
                _iconPanel.Visible = false;
                _backBtn.Visible = false;
            }
            else if (_showInfo) { ShowAsrInfo(); }
            else if (_showAbout) { ShowAbout(); }
            else
            {
                foreach (Control c in _expandedControls) c.Visible = _expanded;
                _expandBtn.Visible = true;
                _iconPanel.Visible = true;
                _backBtn.Visible = false;
                LayoutInfoBtn(_activeForbidden);
            }
            Invalidate();
        }

        private void DrawVpnWarning(Graphics g)
        {
            int cy = ClientSize.Height / 2;
            // warning triangle
            var tri = new PointF[]
            {
                new PointF(CardW / 2f, cy - 78),
                new PointF(CardW / 2f - 30, cy - 26),
                new PointF(CardW / 2f + 30, cy - 26)
            };
            using (var b = new SolidBrush(Color.FromArgb(240, 180, 30)))
                g.FillPolygon(b, tri);
            using (var b = new SolidBrush(Color.FromArgb(20, 20, 20)))
            {
                g.FillRectangle(b, CardW / 2f - 2.5f, cy - 64, 5, 22);
                g.FillEllipse(b, CardW / 2f - 2.5f, cy - 38, 5, 5);
            }
            string title = S("VPN চালু আছে", "VPN is on");
            Font tf = Bn ? _fInfoTitleBn : _fInfoTitleEn;
            float tw = g.MeasureString(title, tf).Width;
            DrawText(g, title, tf, (CardW - tw) / 2f, cy - 12, Color.FromArgb(240, 180, 30));
            string body = S(
                "VPN চালু থাকলে এই অ্যাপ ব্যবহার করা যাবে না। VPN এর কারণে লোকেশন ভুল হতে পারে, তাই সালাতের সময়ও ভুল দেখাতে পারে। VPN বন্ধ করলেই অ্যাপ আবার আগের মতো চলবে।",
                "This app cannot be used while a VPN is on. A VPN can make your location wrong, so the prayer times may be incorrect. Turn the VPN off and the app will work as before.");
            using (var b = new SolidBrush(_pal.Muted))
                g.DrawString(body, Bn ? _fInfoBodyBn : _fInfoBodyEn, b,
                    new RectangleF(26, cy + 22, CardW - 52, 130));
        }

        private async void OnTick(object sender, EventArgs e)
        {
            DateTime now = DateTime.Now;
            _tickCount++;
            if (_tickCount % 5 == 1) { RefreshVpnState(); ReloadSettingsFromDisk(); }
            if (_vpnBlocked) { _lastTick = now; return; }
            if (_data != null) CheckPrayerAlarm(_lastTick, now);
            _lastTick = now;
            if (now.Date != _lastLoadedDate && _lastLoadedDate != DateTime.MinValue)
            {
                await ReloadAsync(false);
                return;
            }
            UpdateUI();
            if (_expanded && _data != null) _tickerX -= 8;
            // Drive the i button pulse from this existing 1 second tick;
            // repaint only the button itself, never the whole card.
            if (_infoBtn.Visible) { _infoPulse = !_infoPulse; _infoBtn.Invalidate(); }
        }

        private void CheckPrayerAlarm(DateTime prev, DateTime now)
        {
            if (!_soundOn) return;
            foreach (PDef p in PrayerList)
            {
                if (!p.IsPrayer) continue;
                DateTime t = _data.Times[p.Key];
                if (prev < t && now >= t && _alarmPlayer != null) { _alarmPlayer.Play(); break; }
            }
        }

        private async Task ReloadAsync(bool force)
        {
            try
            {
                if (!_coordsReady)
                {
                    double[] gps = await PrayerService.GetGpsAsync();
                    if (gps != null)
                    {
                        _lat = gps[0]; _lon = gps[1]; _usingGps = true;
                    }
                    else if (_locationName == "GPS")
                    {
                        _lat = 23.8103; _lon = 90.4125; _usingGps = false;
                    }
                    _coordsReady = true;
                }
                _data = await PrayerService.GetTimingsAsync(_lat, _lon, _madhab, force);
                _lastLoadedDate = DateTime.Now.Date;
                UpdateUI();
            }
            catch
            {
                _currentText = S("ইন্টারনেট দরকার", "Internet needed");
                Invalidate();
            }
        }

        private string Fmt(DateTime t)
        {
            return Bn ? BanglaText.Time(t) : t.ToString("hh:mm tt", CultureInfo.InvariantCulture);
        }

        private string FmtS(DateTime t)
        {
            return Bn ? BanglaText.TimeShort(t) : t.ToString("hh:mm", CultureInfo.InvariantCulture);
        }

        private string PName(PDef p)
        {
            return Bn ? p.Bn : p.En;
        }

        private static double Haversine(double lat1, double lon1, double lat2, double lon2)
        {
            double r = Math.PI / 180.0;
            double dLat = (lat2 - lat1) * r, dLon = (lon2 - lon1) * r;
            double a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                       Math.Cos(lat1 * r) * Math.Cos(lat2 * r) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
            return 6371.0 * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
        }

        private void UpdatePlaceText()
        {
            if (_usingGps)
            {
                District best = null;
                double bd = double.MaxValue;
                foreach (District d in Districts.All)
                {
                    double dd = Haversine(_lat, _lon, d.Lat, d.Lon);
                    if (dd < bd) { bd = dd; best = d; }
                }
                if (best != null && bd <= 250)
                {
                    _placeText = "GPS: " + best.Name;
                }
                else
                {
                    // Anywhere else in the world: show the coordinates the
                    // times were calculated for.
                    _placeText = "GPS: " + _lat.ToString("0.00", CultureInfo.InvariantCulture) +
                                 ", " + _lon.ToString("0.00", CultureInfo.InvariantCulture);
                }
            }
            else if (_locationName == "GPS")
            {
                _placeText = S("Dhaka (GPS পাওয়া যায়নি)", "Dhaka (GPS not found)");
            }
            else
            {
                _placeText = S("জেলা: " + _locationName, "District: " + _locationName);
            }
            // Compact view marker for the same state the expanded status
            // line reports: these are last confirmed, unverified times.
            if (PrayerService.LastDataUnverified)
                _placeText += S(" • যাচাই হয়নি", " • unverified");
        }

        private void UpdateUI()
        {
            if (_data == null) { Invalidate(); return; }
            DateTime now = DateTime.Now;
            Dictionary<string, DateTime> t = _data.Times;

            int hmi = Math.Max(1, Math.Min(12, _data.HijriMonth)) - 1;
            if (Bn)
            {
                _hijriText = BanglaText.ToBn(_data.HijriDay.ToString()) + " " + HijriMonthsBn[hmi] +
                             " " + BanglaText.ToBn(_data.HijriYear.ToString());
                _dateText = BanglaText.ToBn(now.ToString("dddd, dd MMMM yyyy", new CultureInfo("bn-BD")));
            }
            else
            {
                _hijriText = _data.HijriDay + " " + HijriMonthsEn[hmi] + " " + _data.HijriYear;
                _dateText = now.ToString("dddd, dd MMMM yyyy", new CultureInfo("en-GB"));
            }

            // Bengali (Bangabda) date, same pattern as the other two date
            // lines: weekday, day, month name, year. Bangla mode renders it
            // fully in Bangla script and digits, English mode in Latin
            // transliteration, mirroring the Hijri line.
            ToBengaliDate(now, out int bDay, out int bMonth, out int bYear);
            if (Bn)
            {
                _bengaliText = BanglaText.ToBn(now.ToString("dddd", new CultureInfo("bn-BD")) + ", " +
                    bDay + " " + BengaliMonthsBn[bMonth] + " " + bYear);
            }
            else
            {
                _bengaliText = now.ToString("dddd", new CultureInfo("en-GB")) + ", " +
                    bDay + " " + BengaliMonthsEn[bMonth] + " " + bYear;
            }
            UpdatePlaceText();

            // Ramadan ticker text (drawn only in the expanded view).
            {
                bool inRam;
                int daysLeft = PrayerHelpers.DaysUntilRamadan(_data.HijriDay, _data.HijriMonth, _data.HijriYear, out inRam);
                if (inRam)
                {
                    _tickerText = S(
                        "রমজান চলছে, আজ " + BanglaText.ToBn(_data.HijriDay.ToString()) + " রমজান  •  সাহরি শেষ " + FmtS(t["Fajr"]) + "  •  ইফতার " + FmtS(t["Maghrib"]),
                        "Ramadan is ongoing, today is day " + _data.HijriDay + " of Ramadan  •  Sehri ends " + t["Fajr"].ToString("hh:mm tt", CultureInfo.InvariantCulture) + "  •  Iftar " + t["Maghrib"].ToString("hh:mm tt", CultureInfo.InvariantCulture));
                }
                else
                {
                    _tickerText = S(
                        "রমজান আসতে বাকি " + BanglaText.ToBn(daysLeft.ToString()) + " দিন",
                        daysLeft + (daysLeft == 1 ? " day" : " days") + " left until Ramadan");
                }
            }

            // forbidden periods: sunrise +20m, zawal 10m before Dhuhr, sunset -20m
            var forb = new List<(string bn, string en, DateTime start, DateTime end)>
            {
                ("সূর্যোদয়ের সময়", "Sunrise", t["Sunrise"], t["Sunrise"].AddMinutes(20)),
                ("দ্বিপ্রহর (জাওয়াল)", "Zawal", t["Dhuhr"].AddMinutes(-10), t["Dhuhr"]),
                ("সূর্যাস্তের সময়", "Sunset", t["Sunset"].AddMinutes(-20), t["Sunset"])
            };
            int active = -1;
            for (int i = 0; i < forb.Count; i++)
            {
                if (now >= forb[i].start && now < forb[i].end) { active = i; break; }
            }
            _activeForbidden = active;
            LayoutInfoBtn(active);

            bool forbiddenNow = active >= 0;
            if (forbiddenNow && _primed && !_wasForbidden && _soundOn && _voicePlayer != null)
            {
                _voicePlayer.Play();
            }
            if (forbiddenNow) _wasForbidden = true;
            else if (_primed) _wasForbidden = false;
            _primed = true;

            if (forbiddenNow)
            {
                _accent = Theme.Red;
                _currentText = S("নিষিদ্ধ সময়", "Forbidden Time");
                _rangeText = Fmt(forb[active].start) + " - " + Fmt(forb[active].end);
                TimeSpan left = forb[active].end - now;
                _countText = S("শেষ হতে বাকি: ", "Ends in ") + DurText(left);
            }
            else
            {
                PDef current = null, next = null;
                foreach (PDef p in PrayerList)
                {
                    if (t[p.Key] <= now) current = p;
                    if (t[p.Key] > now && next == null) next = p;
                }
                if (current == null) current = PrayerList[PrayerList.Length - 1];
                _accent = current.IsPrayer && Theme.WaqtColors.ContainsKey(current.Key)
                    ? Theme.WaqtColors[current.Key] : _pal.Text;
                _currentText = PName(current);
                DateTime rangeEnd;
                if (next != null) rangeEnd = t[next.Key];
                else rangeEnd = t["Fajr"].AddDays(1);
                _rangeText = Fmt(t[current.Key]) + " - " + Fmt(rangeEnd);
                if (next != null)
                {
                    _countText = NextCountText(PName(next), t[next.Key] - now);
                }
                else
                {
                    _countText = NextCountText(PName(PrayerList[0]), t["Fajr"].AddDays(1) - now);
                }
            }

            _sideLines[0] = S("সূর্যোদয় ", "Sunrise ") + FmtS(t["Sunrise"]);
            _sideLines[1] = S("সূর্যাস্ত ", "Sunset ") + FmtS(t["Sunset"]);
            _sideLines[2] = S("সাহরি ", "Sehri ") + FmtS(t["Fajr"]);
            _sideLines[3] = S("ইফতার ", "Iftar ") + FmtS(t["Maghrib"]);

            // sun on its 180 degree arc between sunrise and sunset
            DateTime sr = t["Sunrise"], ss = t["Sunset"];
            double frac = (now - sr).TotalSeconds / (ss - sr).TotalSeconds;
            _sunUp = frac >= 0 && frac <= 1;
            double fc = Math.Max(0, Math.Min(1, frac));
            double ang = Math.PI * (1 - fc);
            _sunX = 160 + (float)(138 * Math.Cos(ang));
            _sunY = 233 - (float)(20 * Math.Sin(ang));

            Invalidate();
        }

        // Duration with a dot after every unit, as the user asked:
        // English "7h. 11m. 12s.", Bangla "৭ঘ. ১১মি. ১২সে." (Bangla
        // digits, no AM/PM style markers in Bangla).
        private string DurText(TimeSpan left)
        {
            if (left < TimeSpan.Zero) left = TimeSpan.Zero;
            if (Bn)
                return BanglaText.ToBn(left.Hours + "ঘ. " + left.Minutes + "মি. " + left.Seconds + "সে.");
            return left.Hours + "h. " + left.Minutes + "m. " + left.Seconds + "s.";
        }

        private string NextCountText(string name, TimeSpan left)
        {
            if (Bn) return "পরের সালাতের ওয়াক্ত: " + name + " " + DurText(left);
            return "Next prayer: " + name + ", in " + DurText(left);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

            using (var bg = new SolidBrush(_pal.Bg))
                g.FillRectangle(bg, ClientRectangle);
            // accent bar across the very top, in the current waqt color
            using (var ab = new SolidBrush(_accent))
                g.FillRectangle(ab, 0, 0, CardW, 3);
            using (var pen = new Pen(_pal.Border, 1f))
            {
                var rect = new Rectangle(0, 0, CardW - 1, ClientSize.Height - 1);
                using (GraphicsPath path = RoundedRect(rect, Theme.CornerRadius))
                    g.DrawPath(pen, path);
                g.DrawLine(pen, 10, 33, CardW - 10, 33);
            }

            if (_vpnBlocked) { DrawVpnWarning(g); return; }
            if (_showInfo) { DrawInfo(g); return; }
            if (_showAbout) { DrawAbout(g); return; }

            // hijri and gregorian dates, aligned with the crescent icon.
            // Both lines share the same right boundary as the side times
            // column (CardW - 14), so every right edge lines up in one
            // clean column and no character ever touches the card border.
            {
                Font hf = Bn ? _fHijriBn : _fHijriEn;
                float availW = CardW - 48 - 14;
                float hx = 48;
                if (g.MeasureString(_hijriText, hf).Width > availW)
                {
                    // Too wide at the normal size: use the slightly smaller
                    // fit font, and if it still would not fit from x 48,
                    // right-align it so it ends on the shared boundary.
                    hf = Bn ? _fHijriBnFit : _fHijriEnFit;
                    float w = g.MeasureString(_hijriText, hf).Width;
                    if (w > availW) hx = CardW - 14 - w;
                }
                DrawText(g, _hijriText, hf, hx, 39, _pal.Text);
            }
            {
                // Gregorian date, right-aligned to end on the same
                // CardW - 14 boundary as the Hijri line and the side
                // times, whatever its rendered width is.
                Font df = Bn ? _fDate : _fDateEn;
                float dw = g.MeasureString(_dateText, df).Width;
                DrawText(g, _dateText, df, CardW - 14 - dw, 70, _pal.Muted);
            }
            {
                // Bengali (Bangabda) date on its own line, one full date
                // line pitch (25px) below the Gregorian line, same font,
                // same muted colour, right-aligned to the same boundary.
                // Everything below the date block sits 25px lower than
                // before to give this line its own clear space.
                Font bf = Bn ? _fDate : _fDateEn;
                float bw = g.MeasureString(_bengaliText, bf).Width;
                DrawText(g, _bengaliText, bf, CardW - 14 - bw, 97, _pal.Muted);
            }

            // current waqt, in its own accent color
            {
                Font f = Bn ? _fCurrentBn : _fCurrentEn;
                using (var b = new SolidBrush(_accent))
                    DrawText(g, _currentText, f, 12, 118, _accent, b);
            }
            DrawText(g, _rangeText, Bn ? _fRange : _fRangeEn, 14, 171, Theme.TimeGreen);
            if (!_expanded && _activeForbidden == 2)
            {
                // After the words of the big label, not after the time numbers.
                // The big label text is drawn at y 111 with this same font.
                Font cf = Bn ? _fCurrentBn : _fCurrentEn;
                int bx = 12 + (int)g.MeasureString(_currentText, cf).Width + 6;
                if (bx > CardW - 28) bx = CardW - 28;
                PlaceInfoBtn(g, bx, 118, cf);
            }
            DrawText(g, _countText, Bn ? _fCount : _fCountEn, 14, 194, _pal.Muted);

            // right side quick times
            Font sf = Bn ? _fSideBn : _fSideEn;
            for (int i = 0; i < 4; i++)
            {
                if (_sideLines[i] != null)
                {
                    string line = _sideLines[i];
                    string tm = line.Length > 5 ? line.Substring(line.Length - 5) : line;
                    string lb = line.Length > 5 ? line.Substring(0, line.Length - 5) : "";
                    SizeF tz = g.MeasureString(tm, sf);
                    float tx = CardW - 14 - tz.Width;
                    using (var tb = new SolidBrush(Theme.TimeGreen))
                        DrawText(g, tm, sf, tx, 118 + i * 15, Theme.TimeGreen, tb);
                    if (lb.Length > 0)
                    {
                        SizeF lz = g.MeasureString(lb, sf);
                        DrawText(g, lb, sf, tx - 5 - lz.Width, 118 + i * 15, _pal.Text);
                    }
                }
            }

            // sun arc, 180 degrees
            using (var pen = new Pen(_pal.Border, 1.2f))
            {
                g.DrawArc(pen, 160 - 138, 233 - 20, 276, 40, 180, 180);
                g.DrawLine(pen, 22, 233, 298, 233);
            }
            if (_sunX > -50) DrawSun(g, _sunX, _sunY);

            DrawText(g, _placeText, Bn ? _fSmallBn : _fSmallEn, 12, 242, _pal.Muted);

            if (_expanded && _data != null) DrawExpanded(g);
            if (_expanded && _data != null) DrawTicker(g);
        }

        private void DrawExpanded(Graphics g)
        {
            DateTime now = DateTime.Now;
            Dictionary<string, DateTime> t = _data.Times;
            Font nf = Bn ? _fRowNameBn : _fRowNameEn;
            Font tf = Bn ? _fRowTimeBn : _fRowTimeEn;

            PDef next = null;
            foreach (PDef p in PrayerList)
            {
                if (t[p.Key] > now) { next = p; break; }
            }

            int y = 271;
            foreach (PDef p in PrayerList)
            {
                bool isNext = next != null && p.Key == next.Key;
                if (isNext)
                {
                    using (var b = new SolidBrush(_pal.Panel))
                        g.FillRectangle(b, 8, y - 3, CardW - 16, 26);
                }
                DrawText(g, PName(p), nf, 14, y, _pal.Text);
                Color tc = Theme.TimeGreen;
                string ts = Fmt(t[p.Key]);
                SizeF sz = g.MeasureString(ts, tf);
                using (var b = new SolidBrush(tc))
                    DrawText(g, ts, tf, CardW - 14 - sz.Width, y, tc, b);
                y += 30;
            }

            // Tahajjud row: the start of the last third of the night.
            {
                DateTime tah = PrayerHelpers.TahajjudStart(_data);
                DrawText(g, S("তাহাজ্জুদ", "Tahajjud"), nf, 14, y, _pal.Text);
                string tts = Fmt(tah);
                SizeF tsz = g.MeasureString(tts, tf);
                using (var b = new SolidBrush(Theme.TimeGreen))
                    DrawText(g, tts, tf, CardW - 14 - tsz.Width, y, Theme.TimeGreen, b);
                y += 30;
            }

            y += 8;
            DrawText(g, S("নিষিদ্ধ সময়", "Forbidden Times"), Bn ? _fTitleBn : _fTitleEn, 14, y, Theme.Red);
            y += 30;
            var forb = new List<(string bn, string en, DateTime start, DateTime end)>
            {
                ("সূর্যোদয়ের সময়", "Sunrise", t["Sunrise"], t["Sunrise"].AddMinutes(20)),
                ("দ্বিপ্রহর (জাওয়াল)", "Zawal", t["Dhuhr"].AddMinutes(-10), t["Dhuhr"]),
                ("সূর্যাস্তের সময়", "Sunset", t["Sunset"].AddMinutes(-20), t["Sunset"])
            };
            int fi = 0;
            foreach (var f in forb)
            {
                bool on = now >= f.start && now < f.end;
                Color c = on ? Theme.Red : _pal.Text;
                DrawText(g, S(f.bn, f.en), nf, 14, y, c);
                string ts = FmtS(f.start) + " - " + FmtS(f.end);
                using (var b = new SolidBrush(Theme.TimeGreen))
                    DrawText(g, ts, tf, 168, y, Theme.TimeGreen, b);
                if (fi == 2)
                {
                    // Right after the "Sunset" words, not after the time numbers,
                    // centered on this row's own text line (drawn at this y
                    // with this font just above), so it stays level with the
                    // Sunset label and clear of the Zawal row above it.
                    int bx = 14 + (int)g.MeasureString(S(f.bn, f.en), nf).Width + 6;
                    if (bx > 140) bx = 140;
                    PlaceInfoBtn(g, bx, y, nf);
                }
                y += 23;
                fi++;
            }

            y += 10;
            // No source note at the bottom (the user asked for it gone).
            // The status slot shows, in priority order: that the times on
            // screen could not be verified (last validated data is being
            // shown), or the live warning while a forbidden time runs.
            if (PrayerService.LastDataOffline)
            {
                string status = S("ইন্টারনেট নেই, অফলাইন হিসাবে দেখানো হচ্ছে (আনুমানিক)।",
                                  "No internet: showing offline estimates.");
                using (var b = new SolidBrush(Theme.Red))
                {
                    g.DrawString(status, Bn ? _fSmallBn : _fSmallEn, b, new RectangleF(14, y, 292, 36));
                }
            }
            else if (PrayerService.LastDataUnverified)
            {
                string status = S("সময় যাচাই করা যায়নি, শেষ নিশ্চিত সময় দেখানো হচ্ছে।",
                                  "Times could not be verified, showing the last confirmed times.");
                using (var b = new SolidBrush(Theme.Red))
                {
                    g.DrawString(status, Bn ? _fSmallBn : _fSmallEn, b, new RectangleF(14, y, 292, 36));
                }
            }
            else if (_activeForbidden >= 0)
            {
                string status = S("এখন নিষিদ্ধ সময় চলছে, সালাত পড়া যাবে না।", "A forbidden time is running now, prayer is not allowed.");
                using (var b = new SolidBrush(_pal.Muted))
                {
                    g.DrawString(status, Bn ? _fSmallBn : _fSmallEn, b, new RectangleF(14, y, 292, 42));
                }
            }
        }

        // Ramadan ticker: a dark green strip at the bottom of the
        // expanded view only (never on the compact card), scrolling
        // slowly on the existing 1 second tick. The text is drawn twice
        // so the wrap is seamless.
        private void DrawTicker(Graphics g)
        {
            if (string.IsNullOrEmpty(_tickerText)) return;
            var strip = new Rectangle(8, 672, CardW - 16, 26);
            using (GraphicsPath path = RoundedRect(strip, 8))
            {
                using (var b = new SolidBrush(Color.FromArgb(16, 58, 38)))
                    g.FillPath(b, path);
                GraphicsState state = g.Save();
                g.SetClip(path);
                Font f = Bn ? _fSmallBn : _fSmallEn;
                string text = "•••  " + _tickerText + "  •••";
                float tw = g.MeasureString(text, f).Width;
                if (tw < 1) tw = 1;
                if (_tickerX < -tw) _tickerX += (int)tw;
                using (var b = new SolidBrush(Theme.TimeGreen))
                {
                    g.DrawString(text, f, b, _tickerX, 678);
                    g.DrawString(text, f, b, _tickerX + tw, 678);
                }
                g.Restore(state);
            }
        }

        private void DrawText(Graphics g, string text, Font font, float x, float y, Color color)
        {
            using (var b = new SolidBrush(color))
                DrawText(g, text, font, x, y, color, b);
        }

        private void DrawText(Graphics g, string text, Font font, float x, float y, Color color, Brush brush)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (_dark)
            {
                using (var sb = new SolidBrush(_pal.Shadow))
                    g.DrawString(text, font, sb, x, y + 1);
            }
            g.DrawString(text, font, brush, x, y);
        }

        private void DrawSun(Graphics g, float x, float y)
        {
            if (_sunUp)
            {
                using (var pen = new Pen(Color.FromArgb(240, 180, 30), 1.6f))
                {
                    for (int i = 0; i < 8; i++)
                    {
                        double a = i * Math.PI / 4.0;
                        float x1 = x + (float)(Math.Cos(a) * 8.5);
                        float y1 = y + (float)(Math.Sin(a) * 8.5);
                        float x2 = x + (float)(Math.Cos(a) * 12.0);
                        float y2 = y + (float)(Math.Sin(a) * 12.0);
                        g.DrawLine(pen, x1, y1, x2, y2);
                    }
                }
                using (var b = new SolidBrush(Color.FromArgb(255, 200, 45)))
                    g.FillEllipse(b, x - 6, y - 6, 12, 12);
            }
            else
            {
                using (var path = new GraphicsPath())
                {
                    path.FillMode = FillMode.Alternate;
                    path.AddEllipse(x - 7, y - 7, 14, 14);
                    path.AddEllipse(x - 2, y - 9, 12, 12);
                    using (var b = new SolidBrush(Color.FromArgb(205, 205, 195)))
                        g.FillPath(b, path);
                }
            }
        }

        private static GraphicsPath RoundedRect(Rectangle rect, int radius)
        {
            var path = new GraphicsPath();
            int d = radius * 2;
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            // painted fully in OnPaint
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (WindowState == FormWindowState.Minimized) { Hide(); return; }
            if (ClientSize.Width <= 0 || ClientSize.Height <= 0) return;
            var rect = new Rectangle(0, 0, CardW, ClientSize.Height);
            using (GraphicsPath path = RoundedRect(rect, Theme.CornerRadius))
                Region = new Region(path);
        }

        private void OnDragStart(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && e.Y > 34)
            {
                _dragging = true;
                _dragStart = e.Location;
            }
        }

        private void OnDragMove(object sender, MouseEventArgs e)
        {
            if (_dragging)
            {
                Location = new Point(Location.X + e.X - _dragStart.X, Location.Y + e.Y - _dragStart.Y);
            }
        }
    }
}
