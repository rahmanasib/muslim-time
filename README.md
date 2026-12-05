# Muslim Time for Windows

A full prayer times app for Windows with a big window, plus a small
desktop widget card. Open source, MIT license.

## The full app

A large resizable window with a left navigation: Home, Calendar,
Qibla, Tracker, Tasbih and Settings, in Bangla and English.

- **Home**: the day at a glance. Hero panel with the current waqt,
  its time range, sunrise / sunset / sehri / iftar, and the countdown
  to the next prayer (or to its jamaat, when one is set). A true 180
  degree arc with a drawn sun by day and a crescent moon at night.
  The full prayer list with the next prayer highlighted, Tahajjud
  (start of the last third of the night), the forbidden times with
  the sunset info note (Sahih al-Bukhari 556, 585, 589), a daily
  hadith / Quran ayah card from a bundled offline dataset (390
  entries: sahih hadith from the six canonical books and well known
  Quran ayahs, each with the Arabic text and Bengali and English
  translations; hadith from the fawazahmed0/hadith-api dataset, The
  Unlicense; Quran text and the Bengali translation by Muhiuddin
  Khan via AlQuran Cloud), and a scrolling Ramadan
  ticker: days left until Ramadan, or the Ramadan day and sehri /
  iftar countdowns during Ramadan itself. Click the daily card to
  open the entry on a full reading page, with a Copy button. The
  card, the reading page and the copied text all follow the app
  language strictly: Bangla shows the Arabic and the Bangla
  translation only, English shows the Arabic and the English
  translation only.
- **Calendar**: a full Gregorian month grid. Pick any day to see its
  complete prayer times. Months come from the Aladhan calendar API
  and are cached locally with a SHA-256 integrity check.
- **Qibla**: the Qibla direction in degrees for your exact location,
  drawn as a compass with an arrow, plus the distance to the Kaaba.
  Two buttons under the compass open Google's Qibla Finder and the
  Kaaba on Google Maps in your browser, so you can check the
  direction on a map by eye. (There is no free Google Maps Qibla
  data API, so the bearing itself is computed in the app.)
- **Tracker**: tick off the five daily prayers, with a full-day
  streak, a weekly total and the last 7 days. Stored only on your PC.
- **Tasbih**: a calm counter. Click the button or press spacebar,
  targets 33 / 99 / custom, an optional click sound on each tap
  (played through a low latency audio path, so it stays in step
  even on Bluetooth speakers), and the day's total is kept.
- **Ramadan mode**: during Ramadan the Home page leads with big
  Sehri end and Iftar countdown cards and the Ramadan day number.
- **Jamaat times**: set a jamaat time per prayer in Settings, either
  as minutes after the waqt start or as a fixed clock time. The list
  then shows the jamaat next to each waqt.

## The widget

A separate small borderless card for the desktop, in the classic
Muslim Time compact look: current waqt, range, countdown, quick
times, the sun arc, and the full list one click away (পুরোটা দেখুন /
See Full). The widget has no settings controls of its own: location,
madhab, language and alarms all follow the app's Settings, which the
widget re-reads automatically. Configure the widget itself from the
app under Settings, Widget: show it when the app starts, keep it
always on top, start it with Windows
(`PrayerWidget.exe --widget-only`), or show it right away. It drags
anywhere and minimizes to the system tray.

## Location, madhab, languages

- Prayer times from the free Aladhan API for your GPS coordinates,
  so it works anywhere in the world. GPS uses the Windows Location
  API with an HTTPS IP fallback; all 64 districts of Bangladesh are
  available as manual choices.
- Madhab: Hanafi (default), Maliki, Shafi, Hanbali, Salafi. Changing
  the madhab or location refreshes everything at once.
- Bangla (Nirmala UI) and English (Inter) throughout. All prayer
  times are shown in one green; each waqt keeps its own accent color
  and red is reserved for forbidden times.
- If a VPN is on, the app pauses with a clear warning, because a VPN
  can make the location, and therefore the times, wrong. It resumes
  by itself when the VPN is turned off.

## Sounds

- A classic digital clock style 5 second pip pip alarm at every
  prayer start, synthesized for this app.
- A Bangla male voice announcement when a forbidden time starts
  ("সালাতের নিষিদ্ধ সময় শুরু").
- One Alarm control switches both off or on, and Alarm Test plays
  both so you can hear them first.

## Trust and offline behaviour

- HTTPS only. Every fetched timing set is strictly validated and
  drift checked against the last verified day; caches carry a
  SHA-256 integrity hash. Wrong or tampered data is never shown: the
  app falls back to the last verified times and says so.
- If there is no network and no valid cache, times are estimated
  locally with a standard solar calculation and clearly labelled as
  offline estimates.
- No accounts, no tracking, no auto update. The app only checks
  GitHub Releases for a newer version and shows a notice; downloads
  are always manual.
- Location is read on your own computer and sent only to the prayer
  time service over HTTPS.

## What is new in this build

- Qibla page: buttons to open Google's Qibla Finder and the Kaaba
  on Google Maps for a visual check of the direction.
- The daily hadith / ayah card now opens a full reading page, and
  the daily content follows the app language strictly (Arabic plus
  Bangla only, or Arabic plus English only).
- Settings: the About text is no longer clipped in either language,
  and the Jamaat section labels no longer cut off Bangla letters.
- The left navigation text renders smoothly (owner drawn, anti
  aliased) instead of the jagged look the standard buttons gave.
- Tasbih click sound plays with low latency, in step even on
  Bluetooth speakers.
- Credit: developed by Ummate Muhammad.

## Install

Run `MuslimTime-Setup.exe`. The installer opens with the Terms and
Conditions; install continues only if you accept them. It installs
for the current user only, no admin needed, adds Start Menu and
Desktop shortcuts, and can be removed from Windows Settings, Apps.
The app is a single self contained build, so it runs on any
Windows 10 or 11 PC with nothing else to install.

Note: the app is not code signed. On PCs with Smart App Control
turned on, Windows may block it. Turning Smart App Control off
cannot be undone without resetting Windows, so read the Windows
prompt carefully. You can verify your download with the SHA-256
hashes in `SHA256SUMS.txt`.

## Build from source

Needs the .NET 8 SDK.

```
cd src
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o ../out
```

The installer is built with NSIS from `installer.nsi`.

Source layout: `Program.cs` (entry point, full app or `--widget-only`),
`AppForm.cs` and `AppViews.cs` (the full app window and its pages),
`MainForm.cs` (the widget card), `PrayerService.cs` (API, validation,
caches, month calendar, update check), `SolarCalc.cs` (offline solar
calculation and Qibla), `SettingsStore.cs` (jamaat, widget options,
tracker, tasbih, the bundled daily hadith / ayah dataset),
`Theme.cs` (the visual style).

## Versioning and releases

Current version: **0.1**. The version lives in exactly one place in
the code, the `AppVersion` constant in `src/Program.cs`, and the About
page reads it from there.

To release a new version:

1. Change `AppVersion` in `src/Program.cs` to the new version.
2. Set the installer `DisplayVersion` in `installer.nsi` to the same
   value, and the numeric dotted form in `src/PrayerWidget.csproj`
   (for example, 0.1 is built as 0.1.0).
3. Add yourself to `CONTRIBUTORS.md` and to the contributors list on
   the About page (the `Contributors` array in `src/MainForm.cs`).
4. Rebuild the app and the installer.
5. Publish a GitHub Release with the new version as the tag and attach
   the setup zip.

## Credits and licenses

- Prayer times: Aladhan API (free)
- Daily hadith: fawazahmed0/hadith-api dataset (The Unlicense)
- Quran text and translations: AlQuran Cloud; Bengali translation by
  Muhiuddin Khan
- Note: the app intentionally provides no Bengali transliteration
  (pronunciation) of Arabic text, because Arabic cannot be pronounced
  correctly from Bengali transliteration.
- Fonts: Hind Siliguri and Inter, both under the SIL Open Font License
- Alarm sound: synthesized for this app. Voice announcement: generated speech
- Code: MIT License, see LICENSE

Made by Ummate Muhammad.
