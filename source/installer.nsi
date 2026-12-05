!include "MUI2.nsh"
Name "Muslim Time"
OutFile "MuslimTime-Setup.exe"
InstallDir "$LOCALAPPDATA\Programs\PrayerWidget"
RequestExecutionLevel user
!define MUI_ICON "src\app.ico"
!define MUI_UNICON "src\app.ico"
!define MUI_FINISHPAGE_RUN "$INSTDIR\PrayerWidget.exe"
!define MUI_FINISHPAGE_RUN_TEXT "Run Muslim Time now"
!insertmacro MUI_PAGE_WELCOME
!define MUI_LICENSEPAGE_RADIOBUTTONS
!insertmacro MUI_PAGE_LICENSE "TERMS.txt"
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"
Section "Install"
  ExecWait 'taskkill /IM PrayerWidget.exe /F'
  SetOutPath "$INSTDIR"
  File "out\PrayerWidget.exe"
  File "TERMS.txt"
  CreateDirectory "$SMPROGRAMS\Muslim Time"
  CreateShortcut "$SMPROGRAMS\Muslim Time\Muslim Time.lnk" "$INSTDIR\PrayerWidget.exe"
  CreateShortcut "$DESKTOP\Muslim Time.lnk" "$INSTDIR\PrayerWidget.exe"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "PrayerTimesWidget" "$INSTDIR\PrayerWidget.exe"
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\PrayerWidget" "DisplayName" "Muslim Time"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\PrayerWidget" "UninstallString" "$INSTDIR\Uninstall.exe"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\PrayerWidget" "DisplayIcon" "$INSTDIR\PrayerWidget.exe"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\PrayerWidget" "Publisher" "Ummate Muhammad"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\PrayerWidget" "DisplayVersion" "0.1"
SectionEnd
Section "Uninstall"
  ExecWait 'taskkill /IM PrayerWidget.exe /F'
  Delete "$INSTDIR\PrayerWidget.exe"
  Delete "$INSTDIR\TERMS.txt"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"
  Delete "$SMPROGRAMS\Muslim Time\Muslim Time.lnk"
  RMDir "$SMPROGRAMS\Muslim Time"
  Delete "$DESKTOP\Muslim Time.lnk"
  DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "PrayerTimesWidget"
  DeleteRegKey HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\PrayerWidget"
SectionEnd
