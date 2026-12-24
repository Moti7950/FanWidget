Unicode true
!include MUI2.nsh
!define APP "FanWidget"
Name "FanWidget - מד המאוורר"
OutFile "..\build\FanWidget-Setup.exe"
InstallDir "$LOCALAPPDATA\Programs\FanWidget"
RequestExecutionLevel user
SetCompressor /SOLID lzma
!define MUI_ICON fan.ico
!define MUI_UNICON fan.ico
!define MUI_WELCOMEFINISHPAGE_BITMAP side.bmp
!define MUI_UNWELCOMEFINISHPAGE_BITMAP side.bmp
!define MUI_WELCOMEPAGE_TITLE "התקנת מד המאוורר"
!define MUI_WELCOMEPAGE_TEXT "התוכנה מראה מה מעמיס על המחשב כשהמאוורר עובד חזק, ואם העומס צפוי.$\r$\n$\r$\nאם גרסה קודמת פתוחה, ההתקנה תסגור אותה לבד."
!define MUI_COMPONENTSPAGE_NODESC
!define MUI_FINISHPAGE_RUN "$INSTDIR\FanWidget.exe"
!define MUI_FINISHPAGE_RUN_TEXT "הפעל עכשיו"
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "Hebrew"
VIProductVersion 3.3.0.0
VIAddVersionKey /LANG=${LANG_HEBREW} "ProductName" "FanWidget"
VIAddVersionKey /LANG=${LANG_HEBREW} "FileDescription" "FanWidget Setup"
VIAddVersionKey /LANG=${LANG_HEBREW} "FileVersion" "3.3"
VIAddVersionKey /LANG=${LANG_HEBREW} "LegalCopyright" ""
!define UN "Software\Microsoft\Windows\CurrentVersion\Uninstall\FanWidget"
!define RUN "Software\Microsoft\Windows\CurrentVersion\Run"
!macro CloseApp
  nsExec::Exec 'taskkill /f /im FanWidget.exe'
  Pop $0
  Sleep 800
!macroend
Section "מד המאוורר" SecApp
  SectionIn RO
  !insertmacro CloseApp
  SetOutPath "$INSTDIR"
  File ..\build\FanWidget.exe
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  CreateShortCut "$SMPROGRAMS\מד המאוורר.lnk" "$INSTDIR\FanWidget.exe"
  WriteRegStr HKCU "${UN}" "DisplayName" "FanWidget - מד המאוורר"
  WriteRegStr HKCU "${UN}" "DisplayVersion" "3.3"
  WriteRegStr HKCU "${UN}" "Publisher" "FanWidget"
  WriteRegStr HKCU "${UN}" "DisplayIcon" "$INSTDIR\FanWidget.exe"
  WriteRegStr HKCU "${UN}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegStr HKCU "${UN}" "InstallLocation" "$INSTDIR"
  WriteRegDWORD HKCU "${UN}" "NoModify" 1
  WriteRegDWORD HKCU "${UN}" "NoRepair" 1
  WriteRegDWORD HKCU "${UN}" "EstimatedSize" 200
  DeleteRegValue HKCU "${RUN}" "FanWidget"
SectionEnd
Section "הפעל אוטומטית עם Windows" SecRun
  WriteRegStr HKCU "${RUN}" "FanWidget" '"$INSTDIR\FanWidget.exe"'
SectionEnd
Section "קיצור דרך בשולחן העבודה" SecDesk
  CreateShortCut "$DESKTOP\מד המאוורר.lnk" "$INSTDIR\FanWidget.exe"
SectionEnd
Section "Uninstall"
  !insertmacro CloseApp
  Delete "$INSTDIR\FanWidget.exe"
  Delete "$INSTDIR\FanWidget.cs"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"
  Delete "$SMPROGRAMS\מד המאוורר.lnk"
  Delete "$DESKTOP\מד המאוורר.lnk"
  Delete "$APPDATA\FanWidget\settings.txt"
  Delete "$APPDATA\FanWidget\settings2.txt"
  RMDir "$APPDATA\FanWidget"
  DeleteRegKey HKCU "${UN}"
  DeleteRegValue HKCU "${RUN}" "FanWidget"
SectionEnd
