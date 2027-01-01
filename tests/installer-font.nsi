Unicode true
Name "DComEasy private font test"
OutFile "${OUTPUT_FILE}"
RequestExecutionLevel user
SilentInstall silent
SilentUnInstall silent
; This fixture deliberately never creates the MUI controls.
!pragma warning disable 6001
!include "MUI2.nsh"
!include "../scripts/installer/Theme.nsh"

!macro CHECK_PRIVATE_FACE WEIGHT
  CreateFont $0 "DComEasy Report Sans" 9 ${WEIGHT}
  System::Call 'gdi32::CreateCompatibleDC(p 0) p .r1'
  System::Call 'gdi32::SelectObject(p r1, p r0) p .r2'
  System::Call 'gdi32::GetTextFaceW(p r1, i ${NSIS_MAX_STRLEN}, w .r3)'
  System::Call 'gdi32::SelectObject(p r1, p r2)'
  System::Call 'gdi32::DeleteObject(p r0)'
  System::Call 'gdi32::DeleteDC(p r1)'
  ${If} $3 != "DComEasy Report Sans"
    SetErrorLevel 3
    Quit
  ${EndIf}
!macroend

!macro CHECK_FONT_FILES_RELEASED
  ClearErrors
  Delete "$PLUGINSDIR\DComEasy-Regular.ttf"
  Delete "$PLUGINSDIR\DComEasy-Bold.ttf"
  ${If} ${Errors}
    SetErrorLevel 4
    Quit
  ${EndIf}
!macroend

Function .onInit
  !ifmacrodef DCOMEASY_LOAD_FONTS
    !insertmacro DCOMEASY_LOAD_FONTS
  !endif
  !insertmacro CHECK_FONT_FILES_RELEASED
  !insertmacro CHECK_PRIVATE_FACE 400
  !insertmacro CHECK_PRIVATE_FACE 700
FunctionEnd

Section
  WriteUninstaller "$EXEDIR\Uninstall-font-test.exe"
  SetErrorLevel 0
SectionEnd

Function un.onInit
  !ifmacrodef DCOMEASY_LOAD_FONTS
    !insertmacro DCOMEASY_LOAD_FONTS
  !endif
  !insertmacro CHECK_FONT_FILES_RELEASED
  !insertmacro CHECK_PRIVATE_FACE 400
  !insertmacro CHECK_PRIVATE_FACE 700
FunctionEnd

Section "Uninstall"
  SetErrorLevel 0
SectionEnd
