using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Media;
using System.Net.NetworkInformation;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace PrayerWidget
{
    // The full Muslim Time app window: a large resizable window with a
    // left navigation (Home, Calendar, Qibla, Tracker, Tasbih,
    // Settings). The small desktop widget is a separate form (MainForm)
    // that this app can show, hide and configure from Settings.
    public class AppForm : Form
    {
        private string _madhab = "Hanafi";
        private string _locationName = "GPS";
        private string _lang = "bn";
        private bool _soundOn = true;
        private bool _darkUnused;
        private double _lat = 23.8103, _lon = 90.4125;
        private bool _usingGps;
        private bool _coordsReady;
        private DayData _data;
        private MainForm _widget;
        private bool _vpnBlocked;
        private int _tickCount;
        private DateTime _lastLoadedDate = DateTime.MinValue;
        private bool _loading;
        private bool _guard;
        private string _updateText = "";

        private readonly Panel _nav;
        private readonly Panel _content;
        private readonly Panel _vpnPanel;
        private readonly Label _vpnTitle, _vpnBody, _updateLabel, _statusLabel;
        private readonly NavButton[] _navBtns = new NavButton[6];
        private readonly string[] _pageNames = { "home", "calendar", "qibla", "tracker", "tasbih", "settings" };
        private string _currentPage = "home";

        // pages
        private readonly Panel _homePage, _infoPage, _calPage, _qiblaPage, _trackerPage, _tasbihPage, _settingsPage;
        private readonly HomeView _home;
        private readonly Label _infoTitle, _infoBody;
        private readonly Button _infoBack;

        // calendar
        private readonly Label _calMonthLabel, _calDetail, _calStatus;
        private readonly Button _calPrev, _calNext;
        private readonly CalGrid _calGrid;
        private Dictionary<int, DayData> _monthData = new Dictionary<int, DayData>();
        private int _calYear, _calMonth;

        // qibla
        private readonly CompassControl _compass;
        private readonly Label _qiblaDeg, _qiblaDist, _qiblaPlace;
        private readonly Button _qiblaMapsBtn;
        private readonly Label _qiblaKaabaLink;

        // daily reading page
        private readonly Panel _dailyPage;
        private readonly Label _dailyTitle, _dailyArabic, _dailyTrans, _dailyExpl, _dailySource, _dailyCredits, _dailyNote;
        private readonly Button _dailyBackBtn, _dailyCopyBtn;

        // tracker
        private readonly Label _trackerDate, _trackerSummary, _trackerHistory;
        private readonly CheckBox[] _trackerBoxes = new CheckBox[5];

        // tasbih
        private readonly Label _tasbihCount, _tasbihInfo;
        private readonly Button _tasbihTap, _tasbihReset;
        private readonly ComboBox _tasbihTarget;
        private readonly NumericUpDown _tasbihCustom;
        private CheckBox _tasbihClick;
        private readonly SoundPlayer _clickPlayer;
        private readonly LowLatencyClick _clickFast;
        private int _tasbihRound, _tasbihRounds, _tasbihToday;

        // settings
        private ComboBox _setLocBox, _setMadhabBox, _setAlarmBox;
        private Button _langBnBtn, _langEnBtn;
        private Button _alarmTestBtn, _jamaatSaveBtn, _widgetShowBtn, _updateBtn;
        private CheckBox _wShow, _wTop, _wStart;
        private Label _updateStatus;
        private Label _aboutLabel;
        private string _aboutBnText, _aboutEnText;
        private int _aboutTopY;
        private readonly ComboBox[] _jamMode = new ComboBox[5];
        private readonly NumericUpDown[] _jamMins = new NumericUpDown[5];
        private readonly TextBox[] _jamTime = new TextBox[5];

        private readonly List<Tuple<Control, string, string>> _texts = new List<Tuple<Control, string, string>>();
        private readonly List<Tuple<Control, float, bool>> _fontReg = new List<Tuple<Control, float, bool>>();
        private readonly Timer _timer = new Timer();

        private bool Bn { get { return _lang == "bn"; } }
        private string S(string bn, string en) { return Bn ? bn : en; }

        public AppForm()
        {
            PrayerService.LoadSettings(out _madhab, out _locationName, out _soundOn, out _lang, out _darkUnused);

            Text = "Muslim Time";
            Icon = AppIcon.Shared;
            ClientSize = new Size(960, 660);
            MinimumSize = new Size(860, 560);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = AppColors.Bg;
            ForeColor = AppColors.Text;
            KeyPreview = true;

            // ---------- navigation ----------
            _nav = new Panel { Dock = DockStyle.Left, Width = 176, BackColor = AppColors.Panel };
            Controls.Add(_nav);
            var title = new Label
            {
                Text = "Muslim Time",
                Location = new Point(16, 14),
                Size = new Size(162, 26),
                ForeColor = AppColors.Text
            };
            _nav.Controls.Add(title);
            RegFont(title, 14, true);
            string[] navBn = { "হোম", "ক্যালেন্ডার", "কিবলা", "ট্র্যাকার", "তাসবিহ", "সেটিংস" };
            string[] navEn = { "Home", "Calendar", "Qibla", "Tracker", "Tasbih", "Settings" };
            for (int i = 0; i < 6; i++)
            {
                // Owner drawn nav items (see NavButton in AppViews.cs):
                // standard buttons render the memory loaded Inter font
                // without smoothing, which looked jagged.
                var b = new NavButton
                {
                    Location = new Point(10, 56 + i * 46),
                    Size = new Size(156, 38),
                    BackColor = AppColors.Panel,
                    ForeColor = AppColors.Text,
                    Tag = _pageNames[i]
                };
                int idx = i;
                b.Activated = () => ShowPage(_pageNames[idx]);
                _nav.Controls.Add(b);
                _navBtns[i] = b;
                RegText(b, navBn[i], navEn[i]);
                RegFont(b, 12.5f, false);
            }
            _statusLabel = new Label
            {
                Location = new Point(12, 348),
                Size = new Size(156, 60),
                ForeColor = AppColors.Muted
            };
            _nav.Controls.Add(_statusLabel);
            RegFont(_statusLabel, 10, false);
            _updateLabel = new Label
            {
                Location = new Point(12, 416),
                Size = new Size(156, 64),
                ForeColor = Theme.TimeGreen,
                Cursor = Cursors.Hand,
                Visible = false
            };
            _updateLabel.Click += (s, e) =>
            {
                if (!string.IsNullOrEmpty(PrayerService.LatestReleaseUrl))
                {
                    try { Process.Start(new ProcessStartInfo(PrayerService.LatestReleaseUrl) { UseShellExecute = true }); }
                    catch { }
                }
            };
            _nav.Controls.Add(_updateLabel);
            RegFont(_updateLabel, 10.5f, true);
            var ver = new Label
            {
                Text = "v" + Program.AppVersion,
                Location = new Point(12, 630),
                Size = new Size(60, 18),
                ForeColor = AppColors.Muted,
                Anchor = AnchorStyles.Left | AnchorStyles.Bottom
            };
            _nav.Controls.Add(ver);
            RegFont(ver, 9, false);

            _content = new Panel { Dock = DockStyle.Fill, BackColor = AppColors.Bg };
            Controls.Add(_content);
            _content.BringToFront();

            // ---------- home page ----------
            _homePage = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = AppColors.Bg };
            _home = new HomeView { Location = new Point(0, 0), Width = 700 };
            _home.OnAsrInfo = () => ShowPage("info");
            _home.OnDailyOpen = () => ShowPage("daily");
            _homePage.Controls.Add(_home);
            _content.Controls.Add(_homePage);

            // ---------- info page ----------
            _infoPage = new Panel { Dock = DockStyle.Fill, BackColor = AppColors.Bg, Visible = false };
            _infoTitle = new Label { Location = new Point(24, 20), Size = new Size(700, 30), ForeColor = AppColors.Text };
            _infoBody = new Label { Location = new Point(24, 58), Size = new Size(720, 520), ForeColor = AppColors.Text };
            _infoBack = new Button
            {
                Location = new Point(24, 592),
                Size = new Size(120, 34),
                FlatStyle = FlatStyle.Flat,
                BackColor = AppColors.Panel,
                ForeColor = AppColors.Text,
                Cursor = Cursors.Hand
            };
            _infoBack.FlatAppearance.BorderColor = AppColors.Border;
            _infoBack.Click += (s, e) => ShowPage("home");
            _infoPage.Controls.Add(_infoTitle);
            _infoPage.Controls.Add(_infoBody);
            _infoPage.Controls.Add(_infoBack);
            _content.Controls.Add(_infoPage);
            RegFont(_infoTitle, 15, true);
            RegFont(_infoBody, 12, false);
            RegFont(_infoBack, 11.5f, false);

            // ---------- daily reading page ----------
            // Opened by clicking the daily hadith / ayah card on Home.
            // Same pattern as the info page, but the labels are laid
            // out by measurement in FillDailyPage, so the whole entry
            // can be read large: Arabic, translation, source, credits
            // and the no transliteration note, plus a Copy button.
            _dailyPage = new Panel { Dock = DockStyle.Fill, BackColor = AppColors.Bg, Visible = false, AutoScroll = true };
            _dailyTitle = new Label { Location = new Point(24, 20), Size = new Size(700, 32), ForeColor = AppColors.Text };
            _dailyArabic = new Label { Location = new Point(24, 64), Size = new Size(700, 40), ForeColor = AppColors.Text, TextAlign = ContentAlignment.TopRight };
            _dailyTrans = new Label { Location = new Point(24, 120), Size = new Size(700, 40), ForeColor = AppColors.Text };
            _dailyExpl = new Label { Location = new Point(24, 170), Size = new Size(700, 30), ForeColor = AppColors.Text };
            _dailySource = new Label { Location = new Point(24, 210), Size = new Size(700, 26), ForeColor = AppColors.Muted };
            _dailyCredits = new Label { Location = new Point(24, 240), Size = new Size(700, 26), ForeColor = AppColors.Muted };
            _dailyNote = new Label { Location = new Point(24, 270), Size = new Size(700, 26), ForeColor = AppColors.Muted };
            _dailyBackBtn = new Button
            {
                Location = new Point(24, 320),
                Size = new Size(120, 34),
                FlatStyle = FlatStyle.Flat,
                BackColor = AppColors.Panel,
                ForeColor = AppColors.Text,
                Cursor = Cursors.Hand
            };
            _dailyBackBtn.FlatAppearance.BorderColor = AppColors.Border;
            _dailyBackBtn.Click += (s, e) => ShowPage("home");
            _dailyCopyBtn = new Button
            {
                Location = new Point(160, 320),
                Size = new Size(120, 34),
                FlatStyle = FlatStyle.Flat,
                BackColor = AppColors.Panel,
                ForeColor = AppColors.Text,
                Cursor = Cursors.Hand
            };
            _dailyCopyBtn.FlatAppearance.BorderColor = AppColors.Border;
            _dailyCopyBtn.Click += (s, e) =>
            {
                try
                {
                    Clipboard.SetText(DailyCopyText());
                    _dailyCopyBtn.Text = S("কপি হয়েছে ✓", "Copied ✓");
                }
                catch { }
            };
            _dailyPage.Controls.Add(_dailyTitle);
            _dailyPage.Controls.Add(_dailyArabic);
            _dailyPage.Controls.Add(_dailyTrans);
            _dailyPage.Controls.Add(_dailyExpl);
            _dailyPage.Controls.Add(_dailySource);
            _dailyPage.Controls.Add(_dailyCredits);
            _dailyPage.Controls.Add(_dailyNote);
            _dailyPage.Controls.Add(_dailyBackBtn);
            _dailyPage.Controls.Add(_dailyCopyBtn);
            _content.Controls.Add(_dailyPage);

            // ---------- calendar page ----------
            _calPage = new Panel { Dock = DockStyle.Fill, BackColor = AppColors.Bg, Visible = false };
            _calPrev = NavPageButton(_calPage, "‹", 24, 16, 44);
            _calNext = NavPageButton(_calPage, "›", 300, 16, 44);
            _calMonthLabel = new Label { Location = new Point(76, 20), Size = new Size(216, 26), TextAlign = ContentAlignment.MiddleCenter, ForeColor = AppColors.Text };
            _calPage.Controls.Add(_calMonthLabel);
            RegFont(_calMonthLabel, 13, true);
            _calPrev.Click += async (s, e) => { ShiftMonth(-1); await LoadMonthAsync(); };
            _calNext.Click += async (s, e) => { ShiftMonth(1); await LoadMonthAsync(); };
            _calGrid = new CalGrid { Location = new Point(24, 56), Size = new Size(560, 310) };
            _calGrid.DaySelected = async d => { ShowCalDay(d); };
            _calPage.Controls.Add(_calGrid);
            _calStatus = new Label { Location = new Point(24, 372), Size = new Size(560, 20), ForeColor = AppColors.Muted };
            _calPage.Controls.Add(_calStatus);
            RegFont(_calStatus, 10.5f, false);
            _calDetail = new Label { Location = new Point(24, 398), Size = new Size(700, 220), ForeColor = AppColors.Text };
            _calPage.Controls.Add(_calDetail);
            RegFont(_calDetail, 12.5f, false);
            _content.Controls.Add(_calPage);
            _calYear = DateTime.Now.Year;
            _calMonth = DateTime.Now.Month;

            // ---------- qibla page ----------
            _qiblaPage = new Panel { Dock = DockStyle.Fill, BackColor = AppColors.Bg, Visible = false };
            _compass = new CompassControl { Location = new Point(150, 20), Size = new Size(400, 400) };
            _qiblaPage.Controls.Add(_compass);
            _qiblaDeg = new Label { Location = new Point(24, 436), Size = new Size(650, 30), TextAlign = ContentAlignment.MiddleCenter, ForeColor = Theme.TimeGreen };
            _qiblaDist = new Label { Location = new Point(24, 470), Size = new Size(650, 24), TextAlign = ContentAlignment.MiddleCenter, ForeColor = AppColors.Text };
            _qiblaPlace = new Label { Location = new Point(24, 498), Size = new Size(650, 24), TextAlign = ContentAlignment.MiddleCenter, ForeColor = AppColors.Muted };
            _qiblaPage.Controls.Add(_qiblaDeg);
            _qiblaPage.Controls.Add(_qiblaDist);
            _qiblaPage.Controls.Add(_qiblaPlace);
            RegFont(_qiblaDeg, 17, true);
            RegFont(_qiblaDist, 12.5f, false);
            RegFont(_qiblaPlace, 11, false);
            // Visual check on a map: there is no free Google Maps
            // Qibla data API, so the bearing above stays computed in
            // the app (the standard great circle formula). These two
            // buttons open Google's own pages in the browser so the
            // direction can be verified by eye.
            _qiblaMapsBtn = new Button
            {
                Location = new Point(149, 536),
                Size = new Size(400, 36),
                FlatStyle = FlatStyle.Flat,
                BackColor = AppColors.Panel,
                ForeColor = AppColors.Text,
                Cursor = Cursors.Hand,
                AutoEllipsis = false
            };
            _qiblaMapsBtn.FlatAppearance.BorderColor = AppColors.Border;
            _qiblaMapsBtn.Click += (s, e) => OpenUrl(
                "https://www.google.com/maps/dir/?api=1&origin=" +
                _lat.ToString(CultureInfo.InvariantCulture) + "," +
                _lon.ToString(CultureInfo.InvariantCulture) +
                "&destination=21.4225,39.8262");
            _qiblaPage.Controls.Add(_qiblaMapsBtn);
            RegText(_qiblaMapsBtn, "Google Map এ Qibla দেখি", "See Qibla on Google Maps");
            RegFont(_qiblaMapsBtn, 12, false);
            _qiblaKaabaLink = new Label
            {
                Location = new Point(24, 582),
                Size = new Size(650, 22),
                TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = Theme.TimeGreen,
                Cursor = Cursors.Hand
            };
            _qiblaKaabaLink.Click += (s, e) => OpenUrl("https://www.google.com/maps/search/?api=1&query=Kaaba+Makkah");
            _qiblaPage.Controls.Add(_qiblaKaabaLink);
            RegText(_qiblaKaabaLink, "কাবা শরীফ, Google Maps", "Kaaba on Google Maps");
            RegFont(_qiblaKaabaLink, 10.5f, false);
            _content.Controls.Add(_qiblaPage);

            // ---------- tracker page ----------
            _trackerPage = new Panel { Dock = DockStyle.Fill, BackColor = AppColors.Bg, Visible = false };
            _trackerDate = new Label { Location = new Point(24, 18), Size = new Size(600, 26), ForeColor = AppColors.Text };
            _trackerPage.Controls.Add(_trackerDate);
            RegFont(_trackerDate, 13.5f, true);
            string[] pBn = { "ফজর", "যোহর", "আসর", "মাগরিব", "এশা" };
            string[] pEn = { "Fajr", "Dhuhr", "Asr", "Maghrib", "Isha" };
            for (int i = 0; i < 5; i++)
            {
                var cb = new CheckBox
                {
                    Location = new Point(28, 60 + i * 40),
                    Size = new Size(300, 30),
                    ForeColor = AppColors.Text,
                    Tag = AppSettings.JamaatKeys[i]
                };
                int idx = i;
                cb.CheckedChanged += (s, e) => { if (!_guard) SaveTrackerFromBoxes(); };
                _trackerPage.Controls.Add(cb);
                _trackerBoxes[i] = cb;
                RegText(cb, pBn[i], pEn[i]);
                RegFont(cb, 13, false);
            }
            _trackerSummary = new Label { Location = new Point(24, 280), Size = new Size(650, 30), ForeColor = Theme.TimeGreen };
            _trackerPage.Controls.Add(_trackerSummary);
            RegFont(_trackerSummary, 13, true);
            var histTitle = new Label { Location = new Point(24, 322), Size = new Size(400, 24), ForeColor = AppColors.Text };
            _trackerPage.Controls.Add(histTitle);
            RegText(histTitle, "গত ৭ দিন", "Last 7 days");
            RegFont(histTitle, 12.5f, true);
            _trackerHistory = new Label { Location = new Point(24, 350), Size = new Size(650, 180), ForeColor = AppColors.Text };
            _trackerPage.Controls.Add(_trackerHistory);
            RegFont(_trackerHistory, 12, false);
            _content.Controls.Add(_trackerPage);

            // ---------- tasbih page ----------
            _tasbihPage = new Panel { Dock = DockStyle.Fill, BackColor = AppColors.Bg, Visible = false };
            _tasbihCount = new Label
            {
                Location = new Point(24, 30),
                Size = new Size(650, 90),
                TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = Theme.TimeGreen,
                Text = "0"
            };
            _tasbihPage.Controls.Add(_tasbihCount);
            _tasbihCount.Font = F.En(52, true);
            _tasbihTap = new Button
            {
                Location = new Point(225, 140),
                Size = new Size(250, 64),
                FlatStyle = FlatStyle.Flat,
                BackColor = AppColors.Panel,
                ForeColor = AppColors.Text,
                Cursor = Cursors.Hand
            };
            _tasbihTap.FlatAppearance.BorderColor = AppColors.Border;
            _tasbihTap.Click += (s, e) => TasbihCount();
            _tasbihPage.Controls.Add(_tasbihTap);
            RegText(_tasbihTap, "গুনুন", "Count");
            RegFont(_tasbihTap, 15, true);
            _tasbihInfo = new Label { Location = new Point(24, 224), Size = new Size(650, 26), TextAlign = ContentAlignment.MiddleCenter, ForeColor = AppColors.Text };
            _tasbihPage.Controls.Add(_tasbihInfo);
            RegFont(_tasbihInfo, 12.5f, false);
            var tLabel = new Label { Location = new Point(225, 272), Size = new Size(120, 24), ForeColor = AppColors.Text };
            _tasbihPage.Controls.Add(tLabel);
            RegText(tLabel, "লক্ষ্য", "Target");
            RegFont(tLabel, 12, false);
            _tasbihTarget = new ComboBox
            {
                Location = new Point(345, 270),
                Size = new Size(130, 26),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = AppColors.PanelHi,
                ForeColor = AppColors.Text
            };
            _tasbihTarget.Items.AddRange(new object[] { "33", "99", "Custom" });
            _tasbihTarget.SelectedIndex = 0;
            _tasbihTarget.SelectedIndexChanged += (s, e) =>
            {
                _tasbihCustom.Visible = _tasbihTarget.SelectedIndex == 2;
                UpdateTasbihInfo();
            };
            _tasbihPage.Controls.Add(_tasbihTarget);
            RegFont(_tasbihTarget, 11.5f, false);
            _tasbihCustom = new NumericUpDown
            {
                Location = new Point(485, 270),
                Size = new Size(80, 26),
                Minimum = 1,
                Maximum = 100000,
                Value = 100,
                BackColor = AppColors.PanelHi,
                ForeColor = AppColors.Text,
                Visible = false
            };
            _tasbihCustom.ValueChanged += (s, e) => UpdateTasbihInfo();
            _tasbihPage.Controls.Add(_tasbihCustom);
            RegFont(_tasbihCustom, 11.5f, false);
            _tasbihReset = new Button
            {
                Location = new Point(285, 366),
                Size = new Size(130, 36),
                FlatStyle = FlatStyle.Flat,
                BackColor = AppColors.Panel,
                ForeColor = AppColors.Text,
                Cursor = Cursors.Hand
            };
            _tasbihReset.FlatAppearance.BorderColor = AppColors.Border;
            _tasbihReset.Click += (s, e) => { _tasbihRound = 0; UpdateTasbihInfo(); _tasbihCount.Text = "0"; };
            _tasbihClick = new CheckBox
            {
                Location = new Point(225, 326),
                Size = new Size(250, 24),
                ForeColor = AppColors.Text,
                Checked = AppSettings.TasbihClick
            };
            _tasbihPage.Controls.Add(_tasbihClick);
            RegText(_tasbihClick, "ক্লিক সাউন্ড", "Click sound");
            RegFont(_tasbihClick, 11.5f, false);
            _tasbihClick.CheckedChanged += (s2, e2) => { AppSettings.TasbihClick = _tasbihClick.Checked; AppSettings.Save(); };
            _tasbihPage.Controls.Add(_tasbihReset);
            RegText(_tasbihReset, "রিসেট", "Reset");
            RegFont(_tasbihReset, 12, false);
            _content.Controls.Add(_tasbihPage);
            _tasbihToday = TasbihStore.LoadToday();
            _clickPlayer = LoadSound("PrayerWidget.TasbihClick.wav");
            // Open the low latency click player once, here at app
            // start, and keep the device open for the app's life.
            // Null when waveOut is unavailable; TasbihCount then
            // falls back to the SoundPlayer above.
            _clickFast = LowLatencyClick.TryCreateFromResource("PrayerWidget.TasbihClick.wav");
            FormClosed += (s, e) => { if (_clickFast != null) _clickFast.Dispose(); };

            // ---------- settings page ----------
            _settingsPage = new Panel { Dock = DockStyle.Fill, BackColor = AppColors.Bg, Visible = false, AutoScroll = true };
            _content.Controls.Add(_settingsPage);
            BuildSettings();

            // ---------- VPN overlay ----------
            _vpnPanel = new Panel { Dock = DockStyle.Fill, BackColor = AppColors.Bg, Visible = false };
            _vpnTitle = new Label
            {
                Location = new Point(60, 180),
                Size = new Size(800, 40),
                TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = Color.FromArgb(240, 180, 30)
            };
            _vpnBody = new Label
            {
                Location = new Point(110, 230),
                Size = new Size(700, 120),
                TextAlign = ContentAlignment.TopCenter,
                ForeColor = AppColors.Muted
            };
            _vpnPanel.Controls.Add(_vpnTitle);
            _vpnPanel.Controls.Add(_vpnBody);
            Controls.Add(_vpnPanel);
            RegFont(_vpnTitle, 18, true);
            RegFont(_vpnBody, 12.5f, false);

            ApplyLanguage();
            ShowPage("home");

            _timer.Interval = 1000;
            _timer.Tick += OnTick;
            _timer.Start();

            Shown += async (s, e) =>
            {
                RefreshVpnState();
                if (AppSettings.ShowWidget) ShowWidget();
                await ReloadAsync(false);
                await LoadMonthAsync();
                RefreshTracker();
                UpdateTasbihInfo();
                var newer = await PrayerService.CheckLatestVersionAsync();
                if (newer != null)
                {
                    _updateText = newer;
                    _updateLabel.Text = S("নতুন সংস্করণ পাওয়া গেছে: " + BanglaText.ToBn(newer) + "\nদেখতে এখানে চাপ দিন।",
                                          "New version available: " + newer + "\nTap to open the release page.");
                    _updateLabel.Visible = true;
                    _updateStatus.Text = S("নতুন সংস্করণ পাওয়া গেছে: " + BanglaText.ToBn(newer),
                                           "New version available: " + newer);
                }
            };
            FormClosing += (s, e) =>
            {
                if (_widget != null && !_widget.IsDisposed)
                {
                    _widget.StandaloneMode = true;
                    _widget.Close();
                }
            };
            Resize += (s, e) => LayoutHome();
            LayoutHome();
        }

        private Button NavPageButton(Panel parent, string text, int x, int y, int w)
        {
            var b = new Button
            {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(w, 34),
                FlatStyle = FlatStyle.Flat,
                BackColor = AppColors.Panel,
                ForeColor = AppColors.Text,
                Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderColor = AppColors.Border;
            parent.Controls.Add(b);
            RegFont(b, 14, true);
            return b;
        }

        private void RegText(Control c, string bn, string en) { _texts.Add(Tuple.Create(c, bn, en)); }
        private void RegFont(Control c, float size, bool bold) { _fontReg.Add(Tuple.Create(c, size, bold)); c.Font = F.Pick(Bn, size, bold); }
        private Font U(float size, bool bold = false) { return F.Pick(Bn, size, bold); }

        // Label height from the font size, with generous room below
        // the text. The old fixed 24px height clipped the bottom of
        // Bangla glyphs in Nirmala UI (the descender of জ in
        // "জামাতের সময়", the dots below letters like য়), in the
        // Jamaat section and elsewhere.
        private static int LabelHeight(float size)
        {
            int h = (int)Math.Ceiling(size * 96.0 / 72.0) + 16;
            return h < 30 ? 30 : h;
        }

        private Label MakeLabel(Control parent, int x, int y, int w, string bn, string en, float size = 12.5f, bool bold = false)
        {
            var l = new Label
            {
                Location = new Point(x, y),
                Size = new Size(w, LabelHeight(size)),
                ForeColor = bold ? AppColors.Text : AppColors.Muted
            };
            parent.Controls.Add(l);
            RegText(l, bn, en);
            RegFont(l, size, bold);
            return l;
        }

        private Button MakeLangToggleBtn(int x, int y, string text, bool bnSide)
        {
            var b = new Button
            {
                Location = new Point(x, y),
                Size = new Size(90, 28),
                FlatStyle = FlatStyle.Flat,
                BackColor = AppColors.PanelHi,
                ForeColor = AppColors.Text,
                Cursor = Cursors.Hand,
                Text = text
            };
            b.FlatAppearance.BorderColor = AppColors.Border;
            b.Font = bnSide ? F.Bn(11.5f, true) : F.En(11.5f, true);
            b.Click += (s, e) => SetLanguage(bnSide ? "bn" : "en");
            _settingsPage.Controls.Add(b);
            return b;
        }

        private void UpdateLangToggle()
        {
            if (_langBnBtn == null || _langEnBtn == null) return;
            _langBnBtn.BackColor = Bn ? AppColors.PillBg : AppColors.PanelHi;
            _langBnBtn.ForeColor = Bn ? Theme.TimeGreen : AppColors.Text;
            _langEnBtn.BackColor = Bn ? AppColors.PanelHi : AppColors.PillBg;
            _langEnBtn.ForeColor = Bn ? AppColors.Text : Theme.TimeGreen;
        }

        private void SetLanguage(string lang)
        {
            if (_lang == lang) { UpdateLangToggle(); return; }
            _lang = lang;
            SaveCoreSettings();
            ApplyLanguage();
            UpdateLangToggle();
            SyncWidget();
            RefreshAllViews();
        }

        private ComboBox MakeCombo(Control parent, int x, int y, int w)
        {
            var c = new ComboBox
            {
                Location = new Point(x, y),
                Size = new Size(w, 26),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = AppColors.PanelHi,
                ForeColor = AppColors.Text
            };
            parent.Controls.Add(c);
            RegFont(c, 11.5f, false);
            return c;
        }

        private Button MakeButton(Control parent, int x, int y, int w, string bn, string en)
        {
            var b = new Button
            {
                Location = new Point(x, y),
                Size = new Size(w, 32),
                FlatStyle = FlatStyle.Flat,
                BackColor = AppColors.Panel,
                ForeColor = AppColors.Text,
                Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderColor = AppColors.Border;
            parent.Controls.Add(b);
            RegText(b, bn, en);
            RegFont(b, 11.5f, false);
            return b;
        }

        private CheckBox MakeCheck(Control parent, int x, int y, int w, string bn, string en)
        {
            var c = new CheckBox
            {
                Location = new Point(x, y),
                Size = new Size(w, 24),
                ForeColor = AppColors.Text
            };
            parent.Controls.Add(c);
            RegText(c, bn, en);
            RegFont(c, 12, false);
            return c;
        }

        private void BuildSettings()
        {
            int x = 28, y = 18;
            MakeLabel(_settingsPage, x, y, 500, "সাধারণ", "General", 14, true); y += 40;
            var langLabel = new Label
            {
                Location = new Point(x, y + 3),
                Size = new Size(130, 32),
                ForeColor = AppColors.Text,
                Text = "ভাষা / Language"
            };
            _settingsPage.Controls.Add(langLabel);
            langLabel.Font = F.Bn(12.5f, true);
            _langBnBtn = MakeLangToggleBtn(x + 140, y, "বাংলা", true);
            _langEnBtn = MakeLangToggleBtn(x + 232, y, "English", false);
            UpdateLangToggle();
            y += 38;
            MakeLabel(_settingsPage, x, y + 3, 130, "এলাকা", "Location");
            _setLocBox = MakeCombo(_settingsPage, x + 140, y, 180);
            _setLocBox.Items.Add("GPS (Auto)");
            foreach (District d in Districts.All) _setLocBox.Items.Add(d.Name);
            _setLocBox.SelectedIndex = _locationName == "GPS" ? 0 : _setLocBox.Items.IndexOf(_locationName);
            if (_setLocBox.SelectedIndex < 0) _setLocBox.SelectedIndex = 0;
            var gpsHint = new Label
            {
                Location = new Point(x + 336, y + 3),
                Size = new Size(370, 48),
                ForeColor = AppColors.Muted
            };
            _settingsPage.Controls.Add(gpsHint);
            RegText(gpsHint, "GPS (Auto) দিলে লোকেশন নিজে থেকেই পাওয়া যাবে", "GPS (Auto) detects the location automatically");
            RegFont(gpsHint, 10.5f, false);
            y += 38;
            MakeLabel(_settingsPage, x, y + 3, 130, "মাজহাব", "Madhab");
            _setMadhabBox = MakeCombo(_settingsPage, x + 140, y, 180);
            foreach (string m in PrayerService.MadhabSchools.Keys) _setMadhabBox.Items.Add(m == "Hanafi" ? "Hanafi (Default)" : m);
            _setMadhabBox.SelectedIndex = _setMadhabBox.Items.IndexOf(_madhab == "Hanafi" ? "Hanafi (Default)" : _madhab);
            if (_setMadhabBox.SelectedIndex < 0) _setMadhabBox.SelectedIndex = 0;
            y += 38;
            MakeLabel(_settingsPage, x, y + 3, 130, "অ্যালার্ম", "Alarm");
            _setAlarmBox = MakeCombo(_settingsPage, x + 140, y, 180);
            _alarmTestBtn = MakeButton(_settingsPage, x + 336, y - 2, 130, "অ্যালার্ম টেস্ট", "Alarm Test");
            y += 52;

            MakeLabel(_settingsPage, x, y, 500, "জামাতের সময়", "Jamaat times", 14, true); y += 40;
            var jamHint = MakeLabel(_settingsPage, x, y, 560, "প্রতি ওয়াক্তে জামাতের নিয়ম: বন্ধ, ওয়াক্ত শুরুর কত মিনিট পরে, অথবা নির্দিষ্ট সময়।",
                      "Per prayer: off, minutes after the waqt starts, or a fixed time.", 10.5f);
            // The instruction wraps to two lines at this width; give
            // it room for both lines so nothing is clipped.
            jamHint.Height = 48;
            y += 56;
            string[] pBn = { "ফজর", "যোহর", "আসর", "মাগরিব", "এশা" };
            string[] pEn = { "Fajr", "Dhuhr", "Asr", "Maghrib", "Isha" };
            for (int i = 0; i < 5; i++)
            {
                MakeLabel(_settingsPage, x, y + 3, 90, pBn[i], pEn[i], 12);
                _jamMode[i] = MakeCombo(_settingsPage, x + 100, y, 170);
                _jamMins[i] = new NumericUpDown
                {
                    Location = new Point(x + 282, y),
                    Size = new Size(70, 26),
                    Minimum = 0,
                    Maximum = 240,
                    BackColor = AppColors.PanelHi,
                    ForeColor = AppColors.Text
                };
                _settingsPage.Controls.Add(_jamMins[i]);
                RegFont(_jamMins[i], 11.5f, false);
                _jamTime[i] = new TextBox
                {
                    Location = new Point(x + 364, y),
                    Size = new Size(80, 26),
                    BackColor = AppColors.PanelHi,
                    ForeColor = AppColors.Text,
                    Text = "HH:mm"
                };
                _settingsPage.Controls.Add(_jamTime[i]);
                RegFont(_jamTime[i], 11.5f, false);
                y += 36;
            }
            _jamaatSaveBtn = MakeButton(_settingsPage, x, y, 170, "জামাত সেভ করুন", "Save jamaat times");
            y += 52;

            MakeLabel(_settingsPage, x, y, 500, "উইজেট", "Widget", 14, true); y += 40;
            _wShow = MakeCheck(_settingsPage, x, y, 420, "অ্যাপ খুললে উইজেট দেখাও", "Show the widget when the app starts"); y += 30;
            _wTop = MakeCheck(_settingsPage, x, y, 420, "উইজেট সবসময় উপরে রাখো", "Keep the widget always on top"); y += 30;
            _wStart = MakeCheck(_settingsPage, x, y, 420, "Windows এর সাথে উইজেট চালু হোক", "Start the widget with Windows"); y += 36;
            _widgetShowBtn = MakeButton(_settingsPage, x, y, 170, "উইজেট এখন দেখাও", "Show widget now");
            y += 52;

            MakeLabel(_settingsPage, x, y, 500, "সম্পর্কে", "About", 14, true); y += 40;
            _aboutTopY = y;
            _aboutBnText = "Muslim Time\nসংস্করণ " + BanglaText.ToBn(Program.AppVersion) + "\n\nডেভেলপার: উম্মতে মুহাম্মদ\nঅবদানকারী: উম্মতে মুহাম্মদ\n\nসম্পূর্ণ ফ্রি এবং ওপেন সোর্স সফটওয়্যার (MIT License)।" + "\n\n" + DailyContent.CreditsBn + "\n\n" + DailyContent.NoteBn;
            _aboutEnText = "Muslim Time\nVersion " + Program.AppVersion + "\n\nDeveloped by Ummate Muhammad\nContributors: Ummate Muhammad\n\nFree and open source software, under the MIT License." + "\n\n" + DailyContent.CreditsEn + "\n\n" + DailyContent.NoteEn;
            var about = new Label
            {
                Location = new Point(x, y),
                Size = new Size(640, 250),
                ForeColor = AppColors.Text
            };
            _settingsPage.Controls.Add(about);
            RegFont(about, 12, false);
            about.Tag = "about";
            _aboutLabel = about;
            _texts.Add(Tuple.Create<Control, string, string>(about, _aboutBnText, _aboutEnText));
            // Provisional positions: FixAboutLayout measures the
            // text and moves these to their exact places.
            _updateBtn = MakeButton(_settingsPage, x, y + 268, 190, "আপডেট আছে কিনা দেখুন", "Check for updates");
            _updateStatus = new Label
            {
                Location = new Point(x + 206, y + 272),
                Size = new Size(430, 30),
                ForeColor = AppColors.Muted
            };
            _settingsPage.Controls.Add(_updateStatus);
            RegFont(_updateStatus, 11, false);
            _settingsPage.AutoScrollMinSize = new Size(0, y + 340);

            // wire events (after all controls exist)
            _setLocBox.SelectedIndexChanged += async (s, e) =>
            {
                if (_guard || _setLocBox.SelectedItem == null) return;
                string picked = _setLocBox.SelectedItem.ToString();
                _locationName = picked.StartsWith("GPS") ? "GPS" : picked;
                SaveCoreSettings();
                SyncWidget();
                _coordsReady = false;
                await ReloadAsync(true);
                await LoadMonthAsync();
            };
            _setMadhabBox.SelectedIndexChanged += async (s, e) =>
            {
                if (_guard || _setMadhabBox.SelectedItem == null) return;
                _madhab = _setMadhabBox.SelectedItem.ToString().Replace(" (Default)", "");
                SaveCoreSettings();
                SyncWidget();
                await ReloadAsync(true);
                await LoadMonthAsync();
            };
            RefreshAlarmItems();
            _setAlarmBox.SelectedIndexChanged += (s, e) =>
            {
                if (_guard || _setAlarmBox.SelectedIndex < 0) return;
                if (_setAlarmBox.SelectedIndex == 2)
                {
                    TestAlarms();
                    _guard = true;
                    _setAlarmBox.SelectedIndex = _soundOn ? 0 : 1;
                    _guard = false;
                    return;
                }
                _soundOn = _setAlarmBox.SelectedIndex == 0;
                SaveCoreSettings();
                SyncWidget();
            };
            _alarmTestBtn.Click += (s, e) => TestAlarms();
            _jamaatSaveBtn.Click += (s, e) => SaveJamaat();
            _wShow.CheckedChanged += (s, e) => { if (_guard) return; AppSettings.ShowWidget = _wShow.Checked; AppSettings.Save(); };
            _wTop.CheckedChanged += (s, e) =>
            {
                if (_guard) return;
                AppSettings.WidgetTopMost = _wTop.Checked;
                AppSettings.Save();
                if (_widget != null && !_widget.IsDisposed) _widget.SetWidgetTopMost(_wTop.Checked);
            };
            _wStart.CheckedChanged += (s, e) => { if (_guard) return; AppSettings.WidgetStartup = _wStart.Checked; AppSettings.Save(); SetWidgetStartup(_wStart.Checked); };
            _widgetShowBtn.Click += (s, e) => ShowWidget();
            _updateBtn.Click += async (s, e) =>
            {
                _updateStatus.Text = S("দেখা হচ্ছে...", "Checking...");
                var newer = await PrayerService.CheckLatestVersionAsync();
                if (newer != null)
                {
                    _updateText = newer;
                    _updateStatus.Text = S("নতুন সংস্করণ পাওয়া গেছে: " + BanglaText.ToBn(newer) + " (GitHub Releases থেকে নিন)",
                                           "New version available: " + newer + " (get it from GitHub Releases)");
                    _updateLabel.Text = S("নতুন সংস্করণ পাওয়া গেছে: " + BanglaText.ToBn(newer) + "\nদেখতে এখানে চাপ দিন।",
                                          "New version available: " + newer + "\nTap to open the release page.");
                    _updateLabel.Visible = true;
                }
                else
                {
                    _updateStatus.Text = S("কোনো নতুন সংস্করণ পাওয়া যায়নি।", "No newer version found.");
                }
            };
            LoadJamaatIntoEditor();
            _guard = true;
            _wShow.Checked = AppSettings.ShowWidget;
            _wTop.Checked = AppSettings.WidgetTopMost;
            _wStart.Checked = GetWidgetStartup();
            _guard = false;
        }

        // The About label used to have a fixed 250px height, which
        // clipped its last lines (the credits line and the note) in
        // both languages. Measure the current language's About text
        // at the label's width with its font and fit the label to
        // it, then move the update button, its status label and the
        // settings scroll area down by the same amount, so no About
        // line is ever clipped in either language. Called when the
        // settings page is built and whenever the language changes.
        private void FixAboutLayout()
        {
            if (_aboutLabel == null || _updateBtn == null || _updateStatus == null) return;
            string text = Bn ? _aboutBnText : _aboutEnText;
            if (string.IsNullOrEmpty(text)) return;
            Font f = F.Pick(Bn, 12, false);
            Size sz = TextRenderer.MeasureText(text, f, new Size(640, int.MaxValue), TextFormatFlags.WordBreak);
            int h = sz.Height + 10;
            _aboutLabel.Size = new Size(640, h);
            int btnY = _aboutTopY + h + 18;
            _updateBtn.Location = new Point(28, btnY);
            _updateStatus.Location = new Point(28 + 206, btnY + 4);
            _settingsPage.AutoScrollMinSize = new Size(0, btnY + 60);
        }

        private void RefreshAlarmItems()
        {
            if (_setAlarmBox == null) return;
            _guard = true;
            _setAlarmBox.Items.Clear();
            _setAlarmBox.Items.Add(S("অ্যালার্ম চালু", "Alarm On"));
            _setAlarmBox.Items.Add(S("অ্যালার্ম বন্ধ", "Alarm Off"));
            _setAlarmBox.Items.Add(S("অ্যালার্ম টেস্ট", "Alarm Test"));
            _setAlarmBox.SelectedIndex = _soundOn ? 0 : 1;
            _guard = false;
        }

        private void LoadJamaatIntoEditor()
        {
            _guard = true;
            for (int i = 0; i < 5; i++)
            {
                _jamMode[i].Items.Clear();
                _jamMode[i].Items.Add(S("বন্ধ", "Off"));
                _jamMode[i].Items.Add(S("পরে (মিনিট)", "After (minutes)"));
                _jamMode[i].Items.Add(S("নির্দিষ্ট সময়", "Fixed time"));
                var rule = AppSettings.Jamaat[AppSettings.JamaatKeys[i]];
                _jamMode[i].SelectedIndex = rule.Mode;
                _jamMins[i].Value = rule.OffsetMinutes;
                _jamTime[i].Text = rule.FixedTime.Length > 0 ? rule.FixedTime : "HH:mm";
            }
            _guard = false;
        }

        private void SaveJamaat()
        {
            for (int i = 0; i < 5; i++)
            {
                var rule = AppSettings.Jamaat[AppSettings.JamaatKeys[i]];
                rule.Mode = _jamMode[i].SelectedIndex < 0 ? 0 : _jamMode[i].SelectedIndex;
                rule.OffsetMinutes = (int)_jamMins[i].Value;
                string ft = _jamTime[i].Text.Trim();
                rule.FixedTime = AppSettings.IsClockTime(ft) ? ft : "";
                if (rule.Mode == 2 && rule.FixedTime.Length == 0) rule.Mode = 0;
            }
            AppSettings.Save();
            _home.Invalidate();
        }

        private void SaveCoreSettings()
        {
            PrayerService.SaveSettings(_madhab, _locationName, _soundOn, _lang, true);
        }

        private void SyncWidget()
        {
            if (_widget != null && !_widget.IsDisposed)
                _widget.ApplyExternalSettings(_madhab, _locationName, _lang, _soundOn);
        }

        // ---------- widget management ----------
        private void ShowWidget()
        {
            if (_widget == null || _widget.IsDisposed)
            {
                _widget = new MainForm
                {
                    StandaloneMode = false,
                    ExitAppAction = () => { if (!IsDisposed) Close(); }
                };
                _widget.SetWidgetTopMost(AppSettings.WidgetTopMost);
                _widget.FormClosed += (s, e) => { _widget = null; };
            }
            _widget.Show();
            _widget.Activate();
        }

        private static bool GetWidgetStartup()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))
                {
                    var v = key == null ? null : key.GetValue("PrayerTimesWidget") as string;
                    return v != null && v.IndexOf("--widget-only", StringComparison.OrdinalIgnoreCase) >= 0;
                }
            }
            catch { return false; }
        }

        private static void SetWidgetStartup(bool on)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
                {
                    if (key == null) return;
                    if (on)
                        key.SetValue("PrayerTimesWidget", "\"" + Application.ExecutablePath + "\" --widget-only");
                    else
                        key.DeleteValue("PrayerTimesWidget", false);
                }
            }
            catch { }
        }

        // ---------- pages ----------
        private void ShowPage(string name)
        {
            _currentPage = name;
            _homePage.Visible = name == "home";
            _infoPage.Visible = name == "info";
            _dailyPage.Visible = name == "daily";
            _calPage.Visible = name == "calendar";
            _qiblaPage.Visible = name == "qibla";
            _trackerPage.Visible = name == "tracker";
            _tasbihPage.Visible = name == "tasbih";
            _settingsPage.Visible = name == "settings";
            for (int i = 0; i < 6; i++)
            {
                bool active = _pageNames[i] == name;
                _navBtns[i].Selected = active;
                _navBtns[i].ForeColor = active ? Theme.TimeGreen : AppColors.Text;
                _navBtns[i].Invalidate();
            }
            if (name == "info") FillInfo();
            if (name == "daily") FillDailyPage();
            if (name == "tracker") RefreshTracker();
            if (name == "qibla") RefreshQibla();
            if (name == "calendar") { _calGrid.Bn = Bn; _calGrid.Invalidate(); ShowCalDay(_calGrid.SelectedDay); }
            if (name == "tasbih") UpdateTasbihInfo();
        }

        private void FillInfo()
        {
            _infoTitle.Text = S("সূর্যাস্তের নিষিদ্ধ সময়", "Sunset Forbidden Time");
            _infoBody.Text = S(
                "শুধুমাত্র আজকের দিনের আসরের সালাতটাই এই নিষিদ্ধ সময়ে পড়া যাবে। তাছাড়া অন্য কোনো দিনের আসরের সালাত অথবা এই দিনের অন্য কোনো সালাত এই সময়ে পড়া যাবে না।\n\nকেন এই ব্যতিক্রম:\n\nরাসূলুল্লাহ (সা.) বলেছেন, তোমাদের কেউ যেন সূর্যোদয় ও সূর্যাস্তের সময়কে সালাতের জন্য বেছে না নেয় (সহীহ বুখারী ৫৮৫)। ইবনে উমর (রা.) বলেন, তিনি সাহাবীদের যেভাবে সালাত পড়তে দেখেছেন সেভাবেই পড়েন, আর সূর্যোদয় ও সূর্যাস্তের সময় ছাড়া দিনে বা রাতে সালাত পড়তে তিনি কাউকে বাধা দেন না (সহীহ বুখারী ৫৮৯)।\n\nতবে আজকের আসর তখনো পড়া না হয়ে থাকলে তা সূর্যাস্তের আগেই শুরু করতে হবে। রাসূলুল্লাহ (সা.) বলেছেন, যে ব্যক্তি সূর্যাস্তের আগে আসরের এক রাকাত পেয়ে গেল, সে যেন তার সালাত পূর্ণ করে (সহীহ বুখারী ৫৫৬)। তাই আজকের আসর এই সময়েও তার ওয়াক্তের মধ্যেই পড়া যায়, কিন্তু অন্য কোনো সালাত নতুন করে এই সময়ে শুরু করা যাবে না।",
                "Only today's Asr prayer may be prayed in this forbidden time. No other day's Asr prayer, and no other prayer of today, may be prayed in this time.\n\nWhy this exception:\n\nThe Messenger of Allah, Hazrat Muhammad (peace be upon him) said: None of you should choose to pray at sunrise or at sunset (Sahih al-Bukhari 585). Ibn Umar (may Allah be pleased with him) said he prayed as he saw the Companions pray, and he forbade no one from praying at any time of the day or night, except at sunrise and sunset (Sahih al-Bukhari 589).\n\nBut if today's Asr has not yet been prayed, it must be started before the sun sets. The Messenger of Allah, Hazrat Muhammad (peace be upon him) said: Whoever catches one rak'a of the Asr prayer before sunset should complete his prayer (Sahih al-Bukhari 556). So today's Asr is still prayed within its own time in this period, while no other prayer may be newly started in this time.");
            _infoBack.Text = S("‹ ফিরে যান", "‹ Back");
        }

        private static void OpenUrl(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch { }
        }

        // The exact text the daily Copy buttons put on the clipboard:
        // the Arabic, the translation in the active language only,
        // the explanation when one is shown, and the source line
        // (with the grade). Identical to the Home card's Copy button.
        private string DailyCopyText()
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
            return text + "\r\n\r\n" + srcLine;
        }

        private static int MeasureLabelHeight(Label l, int width)
        {
            if (string.IsNullOrEmpty(l.Text)) return 0;
            Size sz = TextRenderer.MeasureText(l.Text, l.Font, new Size(width, int.MaxValue), TextFormatFlags.WordBreak);
            return sz.Height + 6;
        }

        // Lay out the daily reading page for today's entry, in the
        // active language only: Bangla mode shows Arabic plus the
        // Bangla translation, credits and note; English mode shows
        // Arabic plus English. Nothing from the other language
        // appears on this page.
        private void FillDailyPage()
        {
            if (_dailyTitle == null) return;
            var entry = DailyContent.ForToday();
            const int w = 700;
            int y = 64;
            _dailyTitle.Text = entry.Type == "q"
                ? S("আজকের আয়াত", "Ayah of the day")
                : S("আজকের হাদিস", "Hadith of the day");
            _dailyTitle.Font = F.Pick(Bn, 15, true);
            _dailyCopyBtn.Text = S("কপি", "Copy");
            _dailyBackBtn.Text = S("‹ ফিরে যান", "‹ Back");
            _dailyCopyBtn.Font = F.Pick(Bn, 11.5f, false);
            _dailyBackBtn.Font = F.Pick(Bn, 11.5f, false);

            _dailyArabic.Font = F.En(19, false);
            _dailyArabic.Text = entry.Arabic;
            _dailyArabic.Location = new Point(24, y);
            _dailyArabic.Size = new Size(w, MeasureLabelHeight(_dailyArabic, w));
            y += _dailyArabic.Height + 16;

            _dailyTrans.Font = F.Pick(Bn, 14, false);
            _dailyTrans.Text = Bn ? entry.Bn : entry.En;
            _dailyTrans.Location = new Point(24, y);
            _dailyTrans.Size = new Size(w, MeasureLabelHeight(_dailyTrans, w));
            y += _dailyTrans.Height + 14;

            string expl = entry.HasExplanation ? (Bn ? entry.ExplanationBn : entry.ExplanationEn) : "";
            if (!string.IsNullOrWhiteSpace(expl))
            {
                _dailyExpl.Visible = true;
                _dailyExpl.Font = F.Pick(Bn, 12.5f, false);
                _dailyExpl.Text = S("ব্যাখ্যা: ", "Explanation: ") + expl;
                _dailyExpl.Location = new Point(24, y);
                _dailyExpl.Size = new Size(w, MeasureLabelHeight(_dailyExpl, w));
                y += _dailyExpl.Height + 14;
            }
            else _dailyExpl.Visible = false;

            string srcLine = Bn ? entry.SourceBn : entry.SourceEn;
            if (entry.Type == "h" && !string.IsNullOrEmpty(entry.Grade))
                srcLine += Bn ? "  •  গ্রেড: " + entry.Grade : "  •  Grade: " + entry.Grade;
            _dailySource.Font = F.Pick(Bn, 11.5f, false);
            _dailySource.Text = srcLine;
            _dailySource.Location = new Point(24, y);
            _dailySource.Size = new Size(w, MeasureLabelHeight(_dailySource, w));
            y += _dailySource.Height + 12;

            _dailyCredits.Font = F.Pick(Bn, 10.5f, false);
            _dailyCredits.Text = Bn ? DailyContent.CreditsBn : DailyContent.CreditsEn;
            _dailyCredits.Location = new Point(24, y);
            _dailyCredits.Size = new Size(w, MeasureLabelHeight(_dailyCredits, w));
            y += _dailyCredits.Height + 8;

            _dailyNote.Font = F.Pick(Bn, 10.5f, false);
            _dailyNote.Text = Bn ? DailyContent.NoteBn : DailyContent.NoteEn;
            _dailyNote.Location = new Point(24, y);
            _dailyNote.Size = new Size(w, MeasureLabelHeight(_dailyNote, w));
            y += _dailyNote.Height + 20;

            _dailyBackBtn.Location = new Point(24, y);
            _dailyCopyBtn.Location = new Point(160, y);
            _dailyPage.AutoScrollMinSize = new Size(0, y + 58);
            _dailyPage.VerticalScroll.Value = 0;
        }

        private void ApplyLanguage()
        {
            UpdateLangToggle();
            foreach (var t in _texts) t.Item1.Text = Bn ? t.Item2 : t.Item3;
            foreach (var f in _fontReg) f.Item1.Font = F.Pick(Bn, f.Item2, f.Item3);
            _home.Bn = Bn;
            _home.Invalidate();
            _compass.Bn = Bn;
            _compass.Invalidate();
            _calGrid.Bn = Bn;
            _calGrid.Invalidate();
            _vpnTitle.Text = S("VPN চালু আছে", "VPN is on");
            _vpnBody.Text = S(
                "VPN চালু থাকলে এই অ্যাপ ব্যবহার করা যাবে না। VPN এর কারণে লোকেশন ভুল হতে পারে, তাই সালাতের সময়ও ভুল দেখাতে পারে। VPN বন্ধ করলেই অ্যাপ আবার আগের মতো চলবে।",
                "This app cannot be used while a VPN is on. A VPN can make your location wrong, so the prayer times may be incorrect. Turn the VPN off and the app will work as before.");
            RefreshAlarmItems();
            LoadJamaatIntoEditor();
            UpdateCalMonthLabel();
            ShowCalDay(_calGrid.SelectedDay);
            RefreshQibla();
            RefreshTracker();
            UpdateTasbihInfo();
            FillInfo();
            FillDailyPage();
            FixAboutLayout();
        }

        private void RefreshAllViews()
        {
            _home.Bn = Bn;
            _home.Data = _data;
            _home.Unverified = PrayerService.LastDataUnverified;
            _home.Offline = PrayerService.LastDataOffline;
            LayoutHome();
            _home.Invalidate();
            RefreshQibla();
        }

        private void LayoutHome()
        {
            if (_home == null || _homePage == null) return;
            int w = _homePage.ClientSize.Width - 4;
            if (w < 320) w = 320;
            _home.Width = w;
            _home.Height = _home.ContentHeight;
        }

        // ---------- data ----------
        private async Task ReloadAsync(bool force)
        {
            if (_loading) return;
            _loading = true;
            try
            {
                if (!_coordsReady)
                {
                    if (_locationName != "GPS")
                    {
                        foreach (District d in Districts.All)
                            if (d.Name == _locationName) { _lat = d.Lat; _lon = d.Lon; break; }
                        _usingGps = false;
                    }
                    else
                    {
                        double[] gps = await PrayerService.GetGpsAsync();
                        if (gps != null) { _lat = gps[0]; _lon = gps[1]; _usingGps = true; }
                        else { _lat = 23.8103; _lon = 90.4125; _usingGps = false; }
                    }
                    _coordsReady = true;
                }
                _data = await PrayerService.GetTimingsAsync(_lat, _lon, _madhab, force);
                _lastLoadedDate = DateTime.Now.Date;
                _home.PlaceText = PlaceText();
                RefreshAllViews();
                _statusLabel.Text = PlaceText();
            }
            catch
            {
                _statusLabel.Text = S("ইন্টারনেট দরকার", "Internet needed");
            }
            finally { _loading = false; }
        }

        private string PlaceText()
        {
            if (_locationName != "GPS") return S("জেলা: " + _locationName, "District: " + _locationName);
            if (_usingGps)
            {
                District best = PrayerService.NearestDistrict(_lat, _lon);
                if (best != null)
                {
                    double dist = QiblaCalc.DistanceKm(_lat, _lon) >= 0
                        ? Math.Sqrt(Math.Pow(best.Lat - _lat, 2) + Math.Pow(best.Lon - _lon, 2)) * 111.0
                        : 999;
                    if (dist <= 250) return "GPS: " + best.Name;
                }
                return "GPS: " + _lat.ToString("0.00", CultureInfo.InvariantCulture) + ", " + _lon.ToString("0.00", CultureInfo.InvariantCulture);
            }
            return S("Dhaka (GPS পাওয়া যায়নি)", "Dhaka (GPS not found)");
        }

        private void OnTick(object sender, EventArgs e)
        {
            _tickCount++;
            if (_tickCount % 5 == 1) RefreshVpnState();
            if (_vpnBlocked) return;
            if (_currentPage == "home") _home.Tick();
            if (DateTime.Now.Date != _lastLoadedDate && _lastLoadedDate != DateTime.MinValue)
            {
                _ = ReloadAsync(false);
                RefreshTracker();
            }
        }

        // ---------- VPN ----------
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
            _vpnPanel.Visible = v;
            if (v) _vpnPanel.BringToFront();
        }

        // ---------- calendar ----------
        private void ShiftMonth(int delta)
        {
            _calMonth += delta;
            if (_calMonth < 1) { _calMonth = 12; _calYear--; }
            if (_calMonth > 12) { _calMonth = 1; _calYear++; }
            _calGrid.Year = _calYear;
            _calGrid.Month = _calMonth;
            _calGrid.SelectedDay = 1;
            UpdateCalMonthLabel();
        }

        private void UpdateCalMonthLabel()
        {
            if (_calMonthLabel == null) return;
            var dt = new DateTime(_calYear, _calMonth, 1);
            _calMonthLabel.Text = Bn
                ? BanglaText.ToBn(dt.ToString("MMMM yyyy", new CultureInfo("bn-BD")))
                : dt.ToString("MMMM yyyy", new CultureInfo("en-GB"));
            if (_calGrid != null) { _calGrid.Year = _calYear; _calGrid.Month = _calMonth; _calGrid.Invalidate(); }
        }

        private async Task LoadMonthAsync()
        {
            if (!_coordsReady) return;
            try
            {
                _monthData = await PrayerService.GetMonthAsync(_calYear, _calMonth, _lat, _lon, _madhab);
                _calStatus.Text = "";
            }
            catch
            {
                _monthData = PrayerService.GetMonthOffline(_calYear, _calMonth, _lat, _lon, _madhab);
                _calStatus.Text = S("ইন্টারনেট নেই, অফলাইন আনুমানিক সময় দেখানো হচ্ছে।", "No internet: showing offline estimates for this month.");
            }
            _calGrid.DaysWithData = new HashSet<int>(_monthData.Keys);
            _calGrid.Invalidate();
            ShowCalDay(_calGrid.SelectedDay);
        }

        private void ShowCalDay(int day)
        {
            if (_calDetail == null) return;
            DayData d;
            if (!_monthData.TryGetValue(day, out d))
            {
                _calDetail.Text = S("এই দিনের সময় পাওয়া যায়নি।", "No times available for this day.");
                return;
            }
            var t = d.Times;
            string dateLine = new DateTime(_calYear, _calMonth, day).ToString("dddd, dd MMMM yyyy", new CultureInfo(Bn ? "bn-BD" : "en-GB"));
            if (Bn) dateLine = BanglaText.ToBn(dateLine);
            string hijri = Bn
                ? BanglaText.ToBn(d.HijriDay + " / " + d.HijriMonth + " / " + d.HijriYear + " হিজরি")
                : "Hijri: " + d.HijriDay + " / " + d.HijriMonth + " / " + d.HijriYear;
            string F1(DateTime x) { return Bn ? BanglaText.Time(x) : x.ToString("hh:mm tt", CultureInfo.InvariantCulture); }
            _calDetail.Text =
                dateLine + "\n" + hijri + "\n\n" +
                S("ফজর", "Fajr") + ": " + F1(t["Fajr"]) + "    " +
                S("সূর্যোদয়", "Sunrise") + ": " + F1(t["Sunrise"]) + "    " +
                S("যোহর", "Dhuhr") + ": " + F1(t["Dhuhr"]) + "\n" +
                S("আসর", "Asr") + ": " + F1(t["Asr"]) + "    " +
                S("মাগরিব", "Maghrib") + ": " + F1(t["Maghrib"]) + "    " +
                S("এশা", "Isha") + ": " + F1(t["Isha"]) + "\n" +
                S("তাহাজ্জুদ", "Tahajjud") + ": " + F1(PrayerHelpers.TahajjudStart(d));
        }

        // ---------- qibla ----------
        private void RefreshQibla()
        {
            if (_compass == null) return;
            double bearing = QiblaCalc.BearingDegrees(_lat, _lon);
            double dist = QiblaCalc.DistanceKm(_lat, _lon);
            _compass.Bearing = bearing;
            _compass.Bn = Bn;
            _compass.Invalidate();
            string deg = bearing.ToString("0.0", CultureInfo.InvariantCulture);
            string km = ((int)Math.Round(dist)).ToString("N0", CultureInfo.InvariantCulture);
            _qiblaDeg.Text = Bn
                ? "কিবলার দিক: " + BanglaText.ToBn(deg) + "°"
                : "Qibla direction: " + deg + "°";
            _qiblaDist.Text = Bn
                ? "কাবা থেকে দূরত্ব: " + BanglaText.ToBn(km) + " কিমি"
                : "Distance to the Kaaba: " + km + " km";
            _qiblaPlace.Text = PlaceText();
        }

        // ---------- tracker ----------
        private void RefreshTracker()
        {
            if (_trackerDate == null) return;
            var map = TrackerStore.LoadAll();
            string todayKey = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            HashSet<string> done;
            if (!map.TryGetValue(todayKey, out done)) done = new HashSet<string>();
            _guard = true;
            for (int i = 0; i < 5; i++)
                _trackerBoxes[i].Checked = done.Contains(AppSettings.JamaatKeys[i]);
            _guard = false;
            _trackerDate.Text = Bn
                ? BanglaText.ToBn(DateTime.Now.ToString("dddd, dd MMMM yyyy", new CultureInfo("bn-BD")))
                : DateTime.Now.ToString("dddd, dd MMMM yyyy", new CultureInfo("en-GB"));
            // streak: consecutive full days ending today or yesterday
            int streak = 0;
            DateTime cursor = DateTime.Now.Date;
            if (!IsFullDay(map, cursor) ) cursor = cursor.AddDays(-1);
            while (IsFullDay(map, cursor)) { streak++; cursor = cursor.AddDays(-1); }
            int weekTotal = 0;
            for (int i = 0; i < 7; i++)
            {
                HashSet<string> s;
                if (map.TryGetValue(DateTime.Now.Date.AddDays(-i).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), out s))
                    weekTotal += s.Count;
            }
            _trackerSummary.Text = Bn
                ? "আজ: " + BanglaText.ToBn(done.Count + " / ৫") + "  •  ধারাবাহিক পূর্ণ দিন: " + BanglaText.ToBn(streak.ToString()) + "  •  এই সপ্তাহে মোট: " + BanglaText.ToBn(weekTotal.ToString())
                : "Today: " + done.Count + " / 5  •  Full-day streak: " + streak + "  •  This week: " + weekTotal + " / 35";
            var lines = new List<string>();
            string[] pShort = { "F", "D", "A", "M", "I" };
            for (int i = 0; i < 7; i++)
            {
                DateTime d = DateTime.Now.Date.AddDays(-i);
                HashSet<string> s;
                map.TryGetValue(d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), out s);
                string marks = "";
                foreach (string k in AppSettings.JamaatKeys)
                    marks += (s != null && s.Contains(k)) ? "✓" : "–";
                string dl = Bn
                    ? BanglaText.ToBn(d.ToString("dd MMM", new CultureInfo("bn-BD")))
                    : d.ToString("dd MMM", new CultureInfo("en-GB"));
                lines.Add(dl + ":  " + marks + "   (" + (s == null ? 0 : s.Count) + "/5)");
            }
            _trackerHistory.Text = string.Join("\n", lines);
        }

        private static bool IsFullDay(Dictionary<string, HashSet<string>> map, DateTime date)
        {
            HashSet<string> s;
            return map.TryGetValue(date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), out s) && s.Count >= 5;
        }

        private void SaveTrackerFromBoxes()
        {
            var done = new HashSet<string>();
            for (int i = 0; i < 5; i++)
                if (_trackerBoxes[i].Checked) done.Add(AppSettings.JamaatKeys[i]);
            TrackerStore.SaveDay(DateTime.Now.Date, done);
            RefreshTracker();
        }

        // ---------- tasbih ----------
        private int TasbihTarget()
        {
            if (_tasbihTarget.SelectedIndex == 1) return 99;
            if (_tasbihTarget.SelectedIndex == 2) return (int)_tasbihCustom.Value;
            return 33;
        }

        private void TasbihCount()
        {
            if (AppSettings.TasbihClick)
            {
                // The winmm waveOut path starts within a few
                // milliseconds; SoundPlayer.Play has a long start
                // delay that is very noticeable on Bluetooth
                // speakers, so it is only the fallback for machines
                // where the waveOut device could not be opened.
                if (_clickFast == null || !_clickFast.Play())
                {
                    if (_clickPlayer != null) { try { _clickPlayer.Play(); } catch { } }
                }
            }
            _tasbihRound++;
            _tasbihToday++;
            TasbihStore.SaveToday(_tasbihToday);
            if (_tasbihRound >= TasbihTarget())
            {
                _tasbihRound = 0;
                _tasbihRounds++;
                try { SystemSounds.Beep.Play(); } catch { }
            }
            _tasbihCount.Text = Bn ? BanglaText.ToBn(_tasbihRound.ToString()) : _tasbihRound.ToString();
            UpdateTasbihInfo();
        }

        private void UpdateTasbihInfo()
        {
            if (_tasbihInfo == null) return;
            _tasbihCount.Font = F.Pick(Bn, 52, true);
            _tasbihCount.Text = Bn ? BanglaText.ToBn(_tasbihRound.ToString()) : _tasbihRound.ToString();
            _tasbihInfo.Text = Bn
                ? "লক্ষ্য: " + BanglaText.ToBn(TasbihTarget().ToString()) + "  •  সম্পূর্ণ রাউন্ড: " + BanglaText.ToBn(_tasbihRounds.ToString()) + "  •  আজ মোট: " + BanglaText.ToBn(_tasbihToday.ToString())
                : "Target: " + TasbihTarget() + "  •  Rounds done: " + _tasbihRounds + "  •  Today total: " + _tasbihToday;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Space && _currentPage == "tasbih" &&
                !(ActiveControl is TextBox) && !(ActiveControl is ComboBox) && !(ActiveControl is NumericUpDown) && !(ActiveControl is Button))
            {
                TasbihCount();
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
        }

        // ---------- sounds ----------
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

        private void TestAlarms()
        {
            var voice = LoadSound("PrayerWidget.ForbiddenVoice.wav");
            var alarm = LoadSound("PrayerWidget.PrayerAlarm.wav");
            Task.Run(() =>
            {
                try
                {
                    if (voice != null) voice.PlaySync();
                    if (alarm != null) alarm.PlaySync();
                }
                catch { }
            });
        }
    }

    // Low latency playback for the tasbih click. SoundPlayer.Play
    // has a long start delay before any sound comes out, which is
    // very noticeable on Bluetooth speakers. This class uses the
    // classic winmm waveOut API instead: the output device is opened
    // once and kept open, the click sample (45 ms of PCM, decoded
    // once from the WAV) is kept in memory, and each tap only queues
    // a buffer with waveOutWrite, so the click starts within a few
    // milliseconds. A pool of four prepared buffers lets rapid taps
    // play without waiting for the previous click to finish. If
    // anything fails (no output device, an unexpected WAV layout),
    // creation returns null and the caller silently falls back to
    // SoundPlayer. No external packages are involved.
    internal sealed class LowLatencyClick : IDisposable
    {
        private const uint WhdrInQueue = 0x00000010;
        private const uint WaveMapper = 0xFFFFFFFF;
        private const int PoolSize = 4;

        [StructLayout(LayoutKind.Sequential)]
        private struct WaveFormatEx
        {
            public ushort wFormatTag;
            public ushort nChannels;
            public uint nSamplesPerSec;
            public uint nAvgBytesPerSec;
            public ushort nBlockAlign;
            public ushort wBitsPerSample;
            public ushort cbSize;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WaveHdr
        {
            public IntPtr lpData;
            public uint dwBufferLength;
            public uint dwBytesRecorded;
            public IntPtr dwUser;
            public uint dwFlags;
            public uint dwLoops;
            public IntPtr lpNext;
            public IntPtr reserved;
        }

        [DllImport("winmm.dll")]
        private static extern int waveOutOpen(out IntPtr hWaveOut, uint uDeviceID, ref WaveFormatEx lpFormat, IntPtr dwCallback, IntPtr dwInstance, uint dwFlags);

        [DllImport("winmm.dll")]
        private static extern int waveOutPrepareHeader(IntPtr hWaveOut, IntPtr lpWaveHdr, uint cbwh);

        [DllImport("winmm.dll")]
        private static extern int waveOutWrite(IntPtr hWaveOut, IntPtr lpWaveHdr, uint cbwh);

        [DllImport("winmm.dll")]
        private static extern int waveOutUnprepareHeader(IntPtr hWaveOut, IntPtr lpWaveHdr, uint cbwh);

        [DllImport("winmm.dll")]
        private static extern int waveOutReset(IntPtr hWaveOut);

        [DllImport("winmm.dll")]
        private static extern int waveOutClose(IntPtr hWaveOut);

        private IntPtr _device;
        private readonly IntPtr[] _headers = new IntPtr[PoolSize];
        private readonly IntPtr[] _buffers = new IntPtr[PoolSize];
        private int _next;
        private bool _ready;

        private LowLatencyClick() { }

        public static LowLatencyClick TryCreateFromResource(string resourceName)
        {
            try
            {
                Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName);
                if (stream == null) return null;
                byte[] wav;
                using (stream)
                using (var ms = new MemoryStream())
                {
                    stream.CopyTo(ms);
                    wav = ms.ToArray();
                }
                var player = new LowLatencyClick();
                if (!player.Init(wav)) { player.Dispose(); return null; }
                return player;
            }
            catch { return null; }
        }

        private bool Init(byte[] wav)
        {
            // Minimal RIFF/WAVE walk: find the fmt and data chunks.
            if (wav == null || wav.Length < 44) return false;
            if (Encoding.ASCII.GetString(wav, 0, 4) != "RIFF" || Encoding.ASCII.GetString(wav, 8, 4) != "WAVE") return false;
            ushort formatTag = 0, channels = 0, bits = 0;
            uint sampleRate = 0;
            byte[] pcm = null;
            int pos = 12;
            while (pos + 8 <= wav.Length)
            {
                string id = Encoding.ASCII.GetString(wav, pos, 4);
                int len = BitConverter.ToInt32(wav, pos + 4);
                if (len < 0 || pos + 8 + len > wav.Length) return false;
                if (id == "fmt ")
                {
                    if (len < 16) return false;
                    formatTag = BitConverter.ToUInt16(wav, pos + 8);
                    channels = BitConverter.ToUInt16(wav, pos + 10);
                    sampleRate = BitConverter.ToUInt32(wav, pos + 12);
                    bits = BitConverter.ToUInt16(wav, pos + 22);
                }
                else if (id == "data")
                {
                    pcm = new byte[len];
                    Array.Copy(wav, pos + 8, pcm, 0, len);
                }
                pos += 8 + len + (len & 1);
            }
            if (pcm == null || pcm.Length == 0 || formatTag != 1 || channels == 0 || sampleRate == 0 || bits == 0) return false;

            var fmt = new WaveFormatEx
            {
                wFormatTag = formatTag,
                nChannels = channels,
                nSamplesPerSec = sampleRate,
                wBitsPerSample = bits,
                nBlockAlign = (ushort)(channels * (bits / 8)),
                nAvgBytesPerSec = sampleRate * (uint)(channels * (bits / 8)),
                cbSize = 0
            };
            if (waveOutOpen(out _device, WaveMapper, ref fmt, IntPtr.Zero, IntPtr.Zero, 0) != 0) return false;
            int hdrSize = Marshal.SizeOf(typeof(WaveHdr));
            for (int i = 0; i < PoolSize; i++)
            {
                _buffers[i] = Marshal.AllocHGlobal(pcm.Length);
                Marshal.Copy(pcm, 0, _buffers[i], pcm.Length);
                _headers[i] = Marshal.AllocHGlobal(hdrSize);
                var hdr = new WaveHdr { lpData = _buffers[i], dwBufferLength = (uint)pcm.Length };
                Marshal.StructureToPtr(hdr, _headers[i], false);
                if (waveOutPrepareHeader(_device, _headers[i], (uint)hdrSize) != 0) return false;
            }
            _ready = true;
            return true;
        }

        // Queue the click for immediate playback. Returns false only
        // when the device is not open, so the caller can fall back
        // to SoundPlayer. When every pooled buffer is still playing
        // (extremely rapid tapping) the tap is dropped silently
        // instead, so the fallback never double plays the click.
        public bool Play()
        {
            if (!_ready || _device == IntPtr.Zero) return false;
            try
            {
                int hdrSize = Marshal.SizeOf(typeof(WaveHdr));
                for (int k = 0; k < PoolSize; k++)
                {
                    int i = (_next + k) % PoolSize;
                    var hdr = (WaveHdr)Marshal.PtrToStructure(_headers[i], typeof(WaveHdr));
                    if ((hdr.dwFlags & WhdrInQueue) == 0)
                    {
                        if (waveOutWrite(_device, _headers[i], (uint)hdrSize) == 0)
                        {
                            _next = (i + 1) % PoolSize;
                            return true;
                        }
                    }
                }
                return true;
            }
            catch { return false; }
        }

        public void Dispose()
        {
            _ready = false;
            try
            {
                if (_device != IntPtr.Zero)
                {
                    int hdrSize = Marshal.SizeOf(typeof(WaveHdr));
                    waveOutReset(_device);
                    for (int i = 0; i < PoolSize; i++)
                        if (_headers[i] != IntPtr.Zero) waveOutUnprepareHeader(_device, _headers[i], (uint)hdrSize);
                    waveOutClose(_device);
                    _device = IntPtr.Zero;
                }
            }
            catch { }
            for (int i = 0; i < PoolSize; i++)
            {
                if (_headers[i] != IntPtr.Zero) { Marshal.FreeHGlobal(_headers[i]); _headers[i] = IntPtr.Zero; }
                if (_buffers[i] != IntPtr.Zero) { Marshal.FreeHGlobal(_buffers[i]); _buffers[i] = IntPtr.Zero; }
            }
        }
    }
}
