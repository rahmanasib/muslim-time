using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Text;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace PrayerWidget
{
    // Nothing OS inspired theme: flat, minimal, monochrome with a red accent.
    // Light and dark palettes, a plain readable font (Inter) for English,
    // Hind Siliguri for Bangla, and one accent color per waqt.
    // Copy this class into a new widget project to reuse the whole style.
    public static class Theme
    {
        public static readonly Color Red = Color.FromArgb(215, 25, 33);
        public static readonly Color TimeGreen = Color.FromArgb(72, 226, 138);
        public const int CornerRadius = 10;

        public class Palette
        {
            public Color Bg, Panel, Text, Muted, Border, Shadow;
        }

        public static readonly Palette Light = new Palette
        {
            Bg = Color.FromArgb(243, 243, 240),
            Panel = Color.FromArgb(226, 226, 221),
            Text = Color.FromArgb(20, 20, 20),
            Muted = Color.FromArgb(105, 105, 100),
            Border = Color.FromArgb(196, 196, 190),
            Shadow = Color.FromArgb(35, 0, 0, 0)
        };

        public static readonly Palette Dark = new Palette
        {
            Bg = Color.FromArgb(10, 10, 10),
            Panel = Color.FromArgb(32, 32, 32),
            Text = Color.FromArgb(242, 242, 242),
            Muted = Color.FromArgb(150, 150, 148),
            Border = Color.FromArgb(60, 60, 60),
            Shadow = Color.FromArgb(120, 0, 0, 0)
        };

        // One accent color per prayer waqt. Red is reserved for forbidden times.
        public static readonly Dictionary<string, Color> WaqtColors = new Dictionary<string, Color>
        {
            { "Fajr",    Color.FromArgb(58, 160, 95) },
            { "Dhuhr",   Color.FromArgb(216, 158, 22) },
            { "Asr",     Color.FromArgb(230, 112, 40) },
            { "Maghrib", Color.FromArgb(183, 90, 156) },
            { "Isha",    Color.FromArgb(96, 116, 205) }
        };

        private static PrivateFontCollection _bnFonts;
        private static PrivateFontCollection _enFonts;

        // Bangla uses Nirmala UI, the standard Windows Bangla font. Its
        // digits, especially 1, stay clear and unambiguous at small sizes,
        // which the Hind Siliguri digits did not.
        public static Font BnFont(float size, bool bold)
        {
            return new Font("Nirmala UI", size, bold ? FontStyle.Bold : FontStyle.Regular);
        }

        private static PrivateFontCollection EnFonts()
        {
            if (_enFonts == null)
            {
                _enFonts = new PrivateFontCollection();
                AddFont(_enFonts, "PrayerWidget.Inter-Regular.ttf");
                AddFont(_enFonts, "PrayerWidget.Inter-Bold.ttf");
            }
            return _enFonts;
        }

        // Plain, highly readable font for English headings and times.
        // Segoe UI is a Windows system font: text drawn from a memory
        // loaded private font (the embedded Inter) renders without
        // ClearType in standard WinForms controls and looks jagged,
        // which users reported across the app. A system font renders
        // smooth everywhere, in both the widget and the full app.
        public static Font DotFont(float size)
        {
            return new Font("Segoe UI", size, FontStyle.Regular);
        }

        // Every English text in the app uses the same plain font.
        public static Font EnFont(float size, bool bold)
        {
            return new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular);
        }

        public static Font SymbolFont(float size)
        {
            return new Font("Segoe UI", size, FontStyle.Bold);
        }

        private static FontFamily PickFamily(PrivateFontCollection col, string namePart)
        {
            FontFamily fam = col.Families[0];
            foreach (FontFamily f in col.Families)
            {
                if (f.Name.IndexOf(namePart, StringComparison.OrdinalIgnoreCase) >= 0) { fam = f; break; }
            }
            return fam;
        }

        private static void AddFont(PrivateFontCollection col, string resourceName)
        {
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName))
            {
                if (stream == null) return;
                byte[] data = new byte[stream.Length];
                int read = 0;
                while (read < data.Length)
                {
                    int n = stream.Read(data, read, data.Length - read);
                    if (n <= 0) break;
                    read += n;
                }
                IntPtr ptr = Marshal.AllocCoTaskMem(data.Length);
                Marshal.Copy(data, 0, ptr, data.Length);
                col.AddMemoryFont(ptr, data.Length);
            }
        }
    }
}
