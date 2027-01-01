!ifndef DCOMEASY_DIALOGS_INCLUDED
!define DCOMEASY_DIALOGS_INCLUDED
!include "LogicLib.nsh"
!ifdef NSIS_WIN32_MAKENSIS
  !define DCOMEASY_DIALOG_DLL "${__FILEDIR__}\native\DComEasyDialogs.dll"
!else
  !define DCOMEASY_DIALOG_DLL "${__FILEDIR__}/native/DComEasyDialogs.dll"
!endif
; NSIS recognizes IDOK/IDYES/IDNO only in the MessageBox instruction.
!define DCOMEASY_IDOK 1
!define DCOMEASY_IDYES 6
!define DCOMEASY_IDNO 7
Var DialogResult

; This x86 helper has a static CRT and uses only Windows desktop APIs.
; Rebuild from native/Dialog.cpp using native/build.ps1 after any source edit.
!macro DCOMEASY_LOAD_DIALOGS
  InitPluginsDir
  File /oname=$PLUGINSDIR\DComEasyDialogs.dll "${DCOMEASY_DIALOG_DLL}"
!macroend

; The result is kept out of NSIS scratch registers. System::Call preserves
; the caller's error level; silent operation never creates a window.
!macro DCOMEASY_DIALOG TITLE TEXT YESNO DEFAULT
  StrCpy $DialogResult ${DEFAULT}
  ${IfNot} ${Silent}
    System::Call '"$PLUGINSDIR\DComEasyDialogs.dll"::ShowDialogW(p $HWNDPARENT, w "${TITLE}", w "${TEXT}", i ${YESNO}) i .s'
    Pop $DialogResult
    ${If} $DialogResult != ${DCOMEASY_IDOK}
    ${AndIf} $DialogResult != ${DCOMEASY_IDYES}
    ${AndIf} $DialogResult != ${DCOMEASY_IDNO}
      ; A missing/failed UI must never implicitly authorize an operation.
      DetailPrint "DComEasy 无法创建提示窗口。请重新运行安装包。"
      SetErrorLevel 2
      Abort
    ${EndIf}
  ${EndIf}
!macroend

!macro DCOMEASY_ALERT TITLE TEXT
  !insertmacro DCOMEASY_DIALOG "${TITLE}" "${TEXT}" 0 ${DCOMEASY_IDOK}
!macroend

!macro DCOMEASY_CONFIRM TEXT
  !insertmacro DCOMEASY_DIALOG "确认卸载 DComEasy" "${TEXT}" 1 ${DCOMEASY_IDNO}
!macroend
!endif
