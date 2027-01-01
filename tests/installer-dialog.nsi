Unicode true
Name "DComEasy dialog integration test"
OutFile "${OUTPUT_FILE}"
RequestExecutionLevel user
SilentInstall silent
SilentUnInstall silent
!pragma warning disable 6001
!include "MUI2.nsh"
!include "../scripts/installer/Theme.nsh"
!include "../scripts/installer/Dialogs.nsh"

!macro CHECK_SILENT_DIALOGS
  StrCpy $0 "register preserved"
  SetErrorLevel 17
  !insertmacro DCOMEASY_CONFIRM "Should never display in silent mode."
  ${If} $DialogResult != ${DCOMEASY_IDNO}
    SetErrorLevel 3
    Quit
  ${EndIf}
  !insertmacro DCOMEASY_ALERT "错误" "Should never display in silent mode."
  ${If} $DialogResult != ${DCOMEASY_IDOK}
    SetErrorLevel 4
    Quit
  ${EndIf}
  GetErrorLevel $1
  ${If} $1 != 17
  ${OrIf} $0 != "register preserved"
    SetErrorLevel 5
    Quit
  ${EndIf}
!macroend

!macro CHECK_NATIVE_EXPORTS
  ; Null arguments validate the packaged DLL's ABI without creating a dialog.
  System::Call '"$PLUGINSDIR\DComEasyDialogs.dll"::ShowDialogW(p 0, p 0, p 0, i 1) i .r1'
  ${If} $1 != -1
    SetErrorLevel 6
    Quit
  ${EndIf}
  ; Legal Windows path punctuation must not confuse System's DLL parser.
  CreateDirectory "$PLUGINSDIR\菜单 (中文)#"
  CopyFiles /SILENT "$PLUGINSDIR\DComEasyDialogs.dll" "$PLUGINSDIR\菜单 (中文)#\Dialog.dll"
  System::Call '"$PLUGINSDIR\菜单 (中文)#\Dialog.dll"::ShowDialogW(p 0, p 0, p 0, i 1) i .r1'
  ${If} $1 != -1
    SetErrorLevel 7
    Quit
  ${EndIf}
  ; Subclass a hidden native directory edit without showing it or touching data.
  System::Call 'user32::CreateWindowExW(i 0, w "EDIT", w "E:\DComEasy", i 0, i 0, i 0, i 200, i 30, p 0, p 0, p 0, p 0) p .r0'
  System::Call '"$PLUGINSDIR\DComEasyDialogs.dll"::AttachEditMenu(p r0) i .r1'
  System::Call 'user32::DestroyWindow(p r0)'
  ${If} $1 != 1
    SetErrorLevel 8
    Quit
  ${EndIf}
!macroend

Function .onInit
  !insertmacro DCOMEASY_LOAD_FONTS
  !insertmacro DCOMEASY_LOAD_DIALOGS
  !insertmacro CHECK_NATIVE_EXPORTS
  !insertmacro CHECK_SILENT_DIALOGS
FunctionEnd

Section
  WriteUninstaller "$EXEDIR\Uninstall-dialog-test.exe"
  SetErrorLevel 0
SectionEnd

Function un.onInit
  !insertmacro DCOMEASY_LOAD_FONTS
  !insertmacro DCOMEASY_LOAD_DIALOGS
  !insertmacro CHECK_NATIVE_EXPORTS
  !insertmacro CHECK_SILENT_DIALOGS
FunctionEnd

Section "Uninstall"
  SetErrorLevel 0
SectionEnd
