; Shared with the application palette in src/DComEasy.App/UiTheme.cs.
; Keep native navigation buttons (keyboard focus, disabled and high-contrast states).
!include "nsDialogs.nsh"

!define THEME_ACCENT "1677FF"
!define THEME_TEXT "1F2937"
!define THEME_MUTED "52637A"
!define THEME_SURFACE "FFFFFF"
!define THEME_WINDOW "F5F7FA"
!define THEME_SELECTED "E8F2FF"

; NSIS dialog resources use integral point sizes. 9 pt is the closest native
; dialog size to the application's 9.25 pt body font; retain DPI-scaled units.
SetFont "DComEasy Report Sans" 9
!ifdef NSIS_WIN32_MAKENSIS
  !define DCOMEASY_FONT_ASSETS "${__FILEDIR__}\..\..\src\DComEasy.App\Assets\Reports\"
!else
  !define DCOMEASY_FONT_ASSETS "${__FILEDIR__}/../../src/DComEasy.App/Assets/Reports/"
!endif

; Load before NSIS creates either wizard. FR_PRIVATE confines the fonts to
; this process; Windows unloads them on exit. No system font installation.
!macro DCOMEASY_LOAD_FONTS
  Push $0
  InitPluginsDir
  File /oname=$PLUGINSDIR\DComEasy-Regular.ttf "${DCOMEASY_FONT_ASSETS}ReportSans.ttf"
  File /oname=$PLUGINSDIR\DComEasy-Bold.ttf "${DCOMEASY_FONT_ASSETS}ReportSans-Bold.ttf"
  System::Call 'gdi32::AddFontResourceExW(w "$PLUGINSDIR\DComEasy-Regular.ttf", i 16, p 0) i .r0'
  ${If} $0 == 0
    SetErrorLevel 2
    Abort
  ${EndIf}
  System::Call 'gdi32::AddFontResourceExW(w "$PLUGINSDIR\DComEasy-Bold.ttf", i 16, p 0) i .r0'
  ${If} $0 == 0
    SetErrorLevel 2
    Abort
  ${EndIf}
  Pop $0
!macroend
BrandingText "DComEasy · OPC / DCOM 配置工具"
!define MUI_ICON "../../src/DComEasy.App/Assets/AppIcon.ico"
!define MUI_UNICON "../../src/DComEasy.App/Assets/AppIcon.ico"
!define MUI_BGCOLOR "${THEME_SURFACE}"
!define MUI_TEXTCOLOR "${THEME_TEXT}"
!define MUI_INSTFILESPAGE_COLORS "${THEME_TEXT} ${THEME_SURFACE}"
!define MUI_CUSTOMFUNCTION_GUIINIT ThemeGuiInit
!define MUI_CUSTOMFUNCTION_UNGUIINIT un.ThemeGuiInit
!define MUI_WELCOMEPAGE_TITLE "欢迎安装 DComEasy"
!define MUI_WELCOMEPAGE_TEXT "OPC / DCOM 配置与诊断工具$\r$\n$\r$\n安装向导将引导您选择安装位置并安装程序。$\r$\n$\r$\n建议先关闭正在运行的 DComEasy。$\r$\n$\r$\n点击“下一步”继续。"
!define MUI_DIRECTORYPAGE_TEXT_TOP "选择 DComEasy 的安装位置。安装完成后，可从开始菜单或桌面快捷方式打开程序。"
!define MUI_FINISHPAGE_TITLE "DComEasy 安装完成"
!define MUI_FINISHPAGE_TEXT "程序已安装到您的电脑。$\r$\n$\r$\n您可以从开始菜单或桌面快捷方式打开 DComEasy。$\r$\n$\r$\n点击“完成”关闭安装向导。"
; MUI checks this option by default and launches only when Finish is clicked.
!define MUI_FINISHPAGE_RUN "$INSTDIR\DComEasy.exe"
!define MUI_FINISHPAGE_RUN_TEXT "打开 DComEasy"

; Native MUI labels keep their own system-color brush: setting only the
; parent dialog's color leaves gray rectangles behind their text.
!macro DCOMEASY_THEME_PAGE_CONTROL ID
  GetDlgItem $1 $0 ${ID}
  ${If} $1 != 0
    SetCtlColors $1 "${THEME_TEXT}" "${THEME_SURFACE}"
  ${EndIf}
!macroend

!macro DCOMEASY_THEME_BASE PREFIX
Function ${PREFIX}ThemeGuiInit
  SetCtlColors $HWNDPARENT "${THEME_TEXT}" "${THEME_WINDOW}"
  SetCtlColors $mui.Header.Text "${THEME_ACCENT}" "${THEME_SURFACE}"
  SetCtlColors $mui.Header.SubText "${THEME_MUTED}" "${THEME_SURFACE}"
  ; MUI applies its own /BRANDING system brush to both controls by default.
  SetCtlColors $mui.Branding.Background "${THEME_MUTED}" "${THEME_WINDOW}"
  SetCtlColors $mui.Branding.Text "${THEME_MUTED}" "${THEME_WINDOW}"
FunctionEnd

Function ${PREFIX}ThemePageShow
  Push $0
  Push $1
  FindWindow $0 "#32770" "" $HWNDPARENT
  SetCtlColors $0 "${THEME_TEXT}" "${THEME_SURFACE}"
  ; IDs from MUI Directory, UninstallConfirm and InstallFiles pages.
  ; Missing controls are deliberately skipped; navigation buttons untouched.
  !insertmacro DCOMEASY_THEME_PAGE_CONTROL 1006 ; Page description / status
  !insertmacro DCOMEASY_THEME_PAGE_CONTROL 1020 ; Directory group box
  !insertmacro DCOMEASY_THEME_PAGE_CONTROL 1019 ; Directory edit
  !insertmacro DCOMEASY_THEME_PAGE_CONTROL 1023 ; Required space
  !insertmacro DCOMEASY_THEME_PAGE_CONTROL 1024 ; Available space
  !insertmacro DCOMEASY_THEME_PAGE_CONTROL 1029 ; Uninstall directory label
  !insertmacro DCOMEASY_THEME_PAGE_CONTROL 1000 ; Uninstall directory value
  !ifdef DCOMEASY_DIALOGS_INCLUDED
    ; The path edit's native popup menu does not inherit the wizard font.
    GetDlgItem $1 $0 1019
    ${If} $1 != 0
      System::Call '"$PLUGINSDIR\DComEasyDialogs.dll"::AttachEditMenu(p r1) i .s'
      Pop $1
      ${If} $1 != 1
        SetErrorLevel 2
        Abort
      ${EndIf}
    ${EndIf}
  !endif
  Pop $1
  Pop $0
FunctionEnd

Function ${PREFIX}ThemeProgressShow
  Call ${PREFIX}ThemePageShow
  ; COLORREF is BGR. Disabling progress visual styles permits the app's blue.
  System::Call 'uxtheme::SetWindowTheme(p $mui.InstFilesPage.ProgressBar, w "", w "")'
  SendMessage $mui.InstFilesPage.ProgressBar ${PBM_SETBARCOLOR} 0 0xFF7716
  SendMessage $mui.InstFilesPage.ProgressBar ${PBM_SETBKCOLOR} 0 0xFAF7F5
FunctionEnd
!macroend

!macro DCOMEASY_THEME_BRAND PAGE
  ; Replace the stock NSIS artwork with a DPI-scaled, code-native brand panel.
  ; This runs while the MUI nsDialogs page is being created.
  ShowWindow $mui.${PAGE}Page.Image ${SW_HIDE}
  ${NSD_CreateLabel} 0u 0u 109u 193u ""
  Pop $0
  SetCtlColors $0 "${THEME_ACCENT}" "${THEME_SELECTED}"
  ${NSD_CreateLabel} 10u 24u 92u 28u "DComEasy"
  Pop $0
  SendMessage $0 ${WM_SETFONT} $mui.${PAGE}Page.Title.Font 0
  SetCtlColors $0 "${THEME_ACCENT}" "${THEME_SELECTED}"
  ${NSD_CreateLabel} 10u 60u 90u 48u "OPC / DCOM$\r$\n配置与诊断工具"
  Pop $0
  SetCtlColors $0 "${THEME_MUTED}" "${THEME_SELECTED}"
  SetCtlColors $mui.${PAGE}Page.Title "${THEME_ACCENT}" "${THEME_SURFACE}"
  SetCtlColors $mui.${PAGE}Page.Text "${THEME_MUTED}" "${THEME_SURFACE}"
!macroend

!macro DCOMEASY_THEME_FUNCTIONS
!insertmacro DCOMEASY_THEME_BASE ""
!insertmacro DCOMEASY_THEME_BASE "un."
Function ThemeWelcomeShow
  Push $0
  !insertmacro DCOMEASY_THEME_BRAND Welcome
  Pop $0
FunctionEnd
Function ThemeFinishShow
  Push $0
  !insertmacro DCOMEASY_THEME_BRAND Finish
  Pop $0
  ; Keep the launch option at the bottom of the finish page, above the
  ; navigation bar, with a DPI-scaled 6-dialog-unit bottom inset.
  Push $0
  Push $1
  Push $2
  Push $3
  Push $4
  System::Alloc 16
  Pop $0
  System::Call 'user32::GetWindowRect(p $mui.FinishPage.Run, p r0)'
  System::Call 'user32::MapWindowPoints(p 0, p $mui.FinishPage, p r0, i 2)'
  System::Call '*$0(i .r1, i .r2, i .r3, i .r4)'
  IntOp $4 $4 - $2
  System::Call 'user32::GetClientRect(p $mui.FinishPage, p r0)'
  System::Call '*$0(i, i, i, i .r2)'
  System::Call '*$0(i 0, i 0, i 0, i 6)'
  System::Call 'user32::MapDialogRect(p $HWNDPARENT, p r0)'
  System::Call '*$0(i, i, i, i .r3)'
  IntOp $2 $2 - $3
  IntOp $2 $2 - $4
  System::Call 'user32::SetWindowPos(p $mui.FinishPage.Run, p 0, i r1, i r2, i 0, i 0, i 21)'
  System::Free $0
  Pop $4
  Pop $3
  Pop $2
  Pop $1
  Pop $0
FunctionEnd
!macroend
