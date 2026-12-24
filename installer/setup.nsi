Unicode true
!include MUI2.nsh
!define APP "FanWidget"
Name "FanWidget"
OutFile "..\build\FanWidget-Setup.exe"
InstallDir "$LOCALAPPDATA\Programs\FanWidget"
RequestExecutionLevel user
SetCompressor /SOLID lzma
!define MUI_ICON fan.ico
!define MUI_UNICON fan.ico
!define MUI_WELCOMEFINISHPAGE_BITMAP side.bmp
!define MUI_UNWELCOMEFINISHPAGE_BITMAP side.bmp
!define MUI_WELCOMEPAGE_TITLE "$(T_TITLE)"
!define MUI_WELCOMEPAGE_TEXT "$(T_TEXT)"
!define MUI_COMPONENTSPAGE_NODESC
!define MUI_FINISHPAGE_RUN "$INSTDIR\FanWidget.exe"
!define MUI_FINISHPAGE_RUN_TEXT "$(T_RUN)"
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
; The installer follows the Windows display language. The first language is the fallback.
!insertmacro MUI_LANGUAGE "English"
!insertmacro MUI_LANGUAGE "Hebrew"
LangString T_TITLE ${LANG_ENGLISH} "Install FanWidget"
LangString T_TITLE ${LANG_HEBREW} "התקנת מד המאוורר"
LangString T_TEXT ${LANG_ENGLISH} "FanWidget shows what is loading your PC when the fan runs hard, and whether that load is expected.$\r$\n$\r$\nIf an earlier version is running, Setup will close it for you."
LangString T_TEXT ${LANG_HEBREW} "התוכנה מראה מה מעמיס על המחשב כשהמאוורר עובד חזק, ואם העומס צפוי.$\r$\n$\r$\nאם גרסה קודמת פתוחה, ההתקנה תסגור אותה לבד."
LangString T_RUN ${LANG_ENGLISH} "Run now"
LangString T_RUN ${LANG_HEBREW} "הפעל עכשיו"
LangString T_APP ${LANG_ENGLISH} "FanWidget"
LangString T_APP ${LANG_HEBREW} "מד המאוורר"
LangString T_START ${LANG_ENGLISH} "Start with Windows"
LangString T_START ${LANG_HEBREW} "הפעל אוטומטית עם Windows"
LangString T_DESK ${LANG_ENGLISH} "Desktop shortcut"
LangString T_DESK ${LANG_HEBREW} "קיצור דרך בשולחן העבודה"
VIProductVersion 3.4.0.0
VIAddVersionKey /LANG=${LANG_HEBREW} "ProductName" "FanWidget"
VIAddVersionKey /LANG=${LANG_ENGLISH} "ProductName" "FanWidget"
VIAddVersionKey /LANG=${LANG_HEBREW} "FileDescription" "FanWidget Setup"
VIAddVersionKey /LANG=${LANG_ENGLISH} "FileDescription" "FanWidget Setup"
VIAddVersionKey /LANG=${LANG_HEBREW} "FileVersion" "3.4"
VIAddVersionKey /LANG=${LANG_ENGLISH} "FileVersion" "3.4"
VIAddVersionKey /LANG=${LANG_HEBREW} "LegalCopyright" ""
VIAddVersionKey /LANG=${LANG_ENGLISH} "LegalCopyright" ""
!define UN "Software\Microsoft\Windows\CurrentVersion\Uninstall\FanWidget"
!define RUN "Software\Microsoft\Windows\CurrentVersion\Run"
!macro CloseApp
  nsExec::Exec 'taskkill /f /im FanWidget.exe'
  Pop $0
  Sleep 800
!macroend
Section "$(T_APP)" SecApp
  SectionIn RO
  !insertmacro CloseApp
  SetOutPath "$INSTDIR"
  File ..\build\FanWidget.exe
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  Delete "$SMPROGRAMS\FanWidget.lnk"
  Delete "$SMPROGRAMS\מד המאוורר.lnk"
  CreateShortCut "$SMPROGRAMS\$(T_APP).lnk" "$INSTDIR\FanWidget.exe"
  WriteRegStr HKCU "${UN}" "DisplayName" "FanWidget"
  WriteRegStr HKCU "${UN}" "DisplayVersion" "3.4"
  WriteRegStr HKCU "${UN}" "Publisher" "FanWidget"
  WriteRegStr HKCU "${UN}" "DisplayIcon" "$INSTDIR\FanWidget.exe"
  WriteRegStr HKCU "${UN}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegStr HKCU "${UN}" "InstallLocation" "$INSTDIR"
  WriteRegDWORD HKCU "${UN}" "NoModify" 1
  WriteRegDWORD HKCU "${UN}" "NoRepair" 1
  WriteRegDWORD HKCU "${UN}" "EstimatedSize" 200
  DeleteRegValue HKCU "${RUN}" "FanWidget"
SectionEnd
Section "$(T_START)" SecRun
  WriteRegStr HKCU "${RUN}" "FanWidget" '"$INSTDIR\FanWidget.exe"'
SectionEnd
Section "$(T_DESK)" SecDesk
  Delete "$DESKTOP\FanWidget.lnk"
  Delete "$DESKTOP\מד המאוורר.lnk"
  CreateShortCut "$DESKTOP\$(T_APP).lnk" "$INSTDIR\FanWidget.exe"
SectionEnd
Section "Uninstall"
  !insertmacro CloseApp
  Delete "$INSTDIR\FanWidget.exe"
  Delete "$INSTDIR\FanWidget.cs"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"
  Delete "$SMPROGRAMS\מד המאוורר.lnk"
  Delete "$SMPROGRAMS\FanWidget.lnk"
  Delete "$DESKTOP\מד המאוורר.lnk"
  Delete "$DESKTOP\FanWidget.lnk"
  Delete "$APPDATA\FanWidget\settings.txt"
  Delete "$APPDATA\FanWidget\settings2.txt"
  RMDir "$APPDATA\FanWidget"
  DeleteRegKey HKCU "${UN}"
  DeleteRegValue HKCU "${RUN}" "FanWidget"
SectionEnd
