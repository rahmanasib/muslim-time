using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace PrayerWidget
{
    internal static class Program
    {
        // The one and only place the public app version lives. The About
        // page reads this. For a new release: change this constant, set
        // the installer DisplayVersion in installer.nsi to the same value,
        // rebuild, and publish a GitHub Release with that version tag.
        // (The compiled assembly version in the .csproj is the numeric
        // dotted form of this, e.g. 0.1 is built as 0.1.0.)
        public const string AppVersion = "0.1";

        [STAThread]
        private static void Main(string[] args)
        {
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(true);

            // Two ways to run: the full app window (default), or only
            // the small desktop widget card (--widget-only), which is
            // what the "start with Windows" widget option launches.
            bool widgetOnly = false;
            foreach (string a in args)
                if (a != null && a.Trim().ToLowerInvariant() == "--widget-only") widgetOnly = true;

            if (widgetOnly)
            {
                Application.Run(new MainForm());
            }
            else
            {
                Application.Run(new AppForm());
            }
        }
    }

    // The app icon (Arabic calligraphy artwork), embedded once as
    // app.ico and shared by both forms and the tray icon, so every
    // surface shows the same icon without extra files on disk.
    internal static class AppIcon
    {
        private static Icon _shared;
        public static Icon Shared
        {
            get
            {
                if (_shared == null)
                {
                    try
                    {
                        Stream s = typeof(AppIcon).Assembly.GetManifestResourceStream("PrayerWidget.app.ico");
                        if (s != null) { _shared = new Icon(s); s.Dispose(); }
                    }
                    catch { }
                }
                return _shared;
            }
        }
    }
}
