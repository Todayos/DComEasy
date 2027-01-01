# -*- coding: utf-8 -*-
Unicode true
Name "DComEasy"
OutFile "${OUTPUT_FILE}"
!ifndef PRODUCT_VERSION
  !define PRODUCT_VERSION "3.0.0"
!endif
VIProductVersion "${PRODUCT_VERSION}.0"
VIAddVersionKey /LANG=2052 "ProductName" "DComEasy"
VIAddVersionKey /LANG=2052 "FileDescription" "DComEasy 安装程序"
VIAddVersionKey /LANG=2052 "FileVersion" "${PRODUCT_VERSION}"
VIAddVersionKey /LANG=2052 "ProductVersion" "${PRODUCT_VERSION}"
VIAddVersionKey /LANG=2052 "LegalCopyright" "Copyright © 2026 Todayos"
!ifdef DCOMEASY_INSTALLER_FLOW_TEST
  !echo "FLOW_TEST_MODE_READY"
  !define UNINSTALL_ROOT HKCU
  !define UNINSTALL_KEY "Software\DComEasyInstallerFlowTest"
  !define DEFAULT_INSTALL_DIR "${FLOW_ROOT}\default"
  !define SHORTCUT_STEM "${FLOW_ROOT}\DComEasy"
  !define DESKTOP_SHORTCUT_STEM "${FLOW_ROOT}\DComEasy-desktop"
  RequestExecutionLevel user
!else
  !define UNINSTALL_ROOT HKLM
  !define UNINSTALL_KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\DComEasy"
  !define DEFAULT_INSTALL_DIR "$EXEDIR\DComEasy"
  !define SHORTCUT_STEM "$SMPROGRAMS\DComEasy"
  !define DESKTOP_SHORTCUT_STEM "$DESKTOP\DComEasy"
  RequestExecutionLevel admin
!endif
!define DESKTOP_SHORTCUT_PATH "${DESKTOP_SHORTCUT_STEM}.lnk"
InstallDir "${DEFAULT_INSTALL_DIR}"
SetCompressor /SOLID lzma
ShowInstDetails show
ShowUninstDetails show
Var RepairInstall
Var RepairPath
Var RelocateInstall
Var PreviousUninstaller
Var MenuShortcutPath
Var MenuShortcutFingerprint
Var DesktopShortcutPath
Var DesktopShortcutFingerprint
Var CurrentShortcutFingerprint

!include "MUI2.nsh"
!include "Theme.nsh"
!include "Dialogs.nsh"
!include "UserData.nsh"
!include "UninstallOptions.nsh"
!include "${PAYLOAD_INCLUDE}"

!define MUI_PAGE_CUSTOMFUNCTION_SHOW ThemeWelcomeShow
!insertmacro MUI_PAGE_WELCOME
!define MUI_PAGE_CUSTOMFUNCTION_SHOW ThemePageShow
!insertmacro MUI_PAGE_DIRECTORY
!define MUI_PAGE_CUSTOMFUNCTION_SHOW ThemeProgressShow
!insertmacro MUI_PAGE_INSTFILES
!define MUI_PAGE_CUSTOMFUNCTION_SHOW ThemeFinishShow
!insertmacro MUI_PAGE_FINISH
UninstPage custom un.OptionsShow un.OptionsLeave
!define MUI_PAGE_CUSTOMFUNCTION_SHOW un.ThemeProgressShow
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "SimpChinese"
!insertmacro DCOMEASY_THEME_FUNCTIONS

!macro EnsureAppClosed label_suffix
  IfFileExists "$INSTDIR\DComEasy.exe" 0 app_closed_${label_suffix}
  ClearErrors
  FileOpen $0 "$INSTDIR\DComEasy.exe" a
  IfErrors app_running_${label_suffix}
  FileClose $0
  Goto app_closed_${label_suffix}
app_running_${label_suffix}:
  SetErrorLevel 2
  !insertmacro DCOMEASY_ALERT "无法继续" "DComEasy 正在运行，或无法检查其程序文件。请关闭程序后重试。"
  Abort
app_closed_${label_suffix}:
!macroend

!macro ReadShortcutFingerprint shortcut_path result label_suffix
  StrCpy ${result} ""
  ClearErrors
  GetFileTime "${shortcut_path}" $0 $1
  IfErrors fingerprint_done_${label_suffix}
  ClearErrors
  FileOpen $2 "${shortcut_path}" r
  IfErrors fingerprint_done_${label_suffix}
  ClearErrors
  FileSeek $2 0 END $3
  IfErrors fingerprint_close_${label_suffix}
  StrCpy ${result} "$0:$1:$3"
fingerprint_close_${label_suffix}:
  FileClose $2
fingerprint_done_${label_suffix}:
!macroend

!macro ChooseFreeShortcut shortcut_stem result label_suffix
  StrCpy ${result} "${shortcut_stem}.lnk"
  IfFileExists "${result}" 0 shortcut_free_${label_suffix}
  StrCpy $5 2
shortcut_search_${label_suffix}:
  StrCpy ${result} "${shortcut_stem} ($5).lnk"
  IfFileExists "${result}" 0 shortcut_free_${label_suffix}
  IntOp $5 $5 + 1
  Goto shortcut_search_${label_suffix}
shortcut_free_${label_suffix}:
!macroend

!macro InstallManagedShortcut shortcut_stem shortcut_path fingerprint path_value fingerprint_value label_suffix
  StrCmp ${shortcut_path} "" shortcut_select_${label_suffix}
  IfFileExists "${shortcut_path}" 0 shortcut_select_${label_suffix}
  StrCmp ${fingerprint} "" shortcut_select_${label_suffix}
  !insertmacro ReadShortcutFingerprint ${shortcut_path} $CurrentShortcutFingerprint "install_${label_suffix}"
  StrCmp $CurrentShortcutFingerprint ${fingerprint} 0 shortcut_select_${label_suffix}
  StrCmp $RelocateInstall 1 shortcut_replace_${label_suffix} shortcut_keep_${label_suffix}
shortcut_replace_${label_suffix}:
  ClearErrors
  Delete "${shortcut_path}"
  IfErrors install_failed
  Goto shortcut_select_${label_suffix}
shortcut_keep_${label_suffix}:
  Goto shortcut_record_${label_suffix}
shortcut_select_${label_suffix}:
  !insertmacro ChooseFreeShortcut ${shortcut_stem} ${shortcut_path} ${label_suffix}
  ClearErrors
  CreateShortcut "${shortcut_path}" "$INSTDIR\DComEasy.exe"
  IfErrors install_failed
  !insertmacro ReadShortcutFingerprint ${shortcut_path} ${fingerprint} "created_${label_suffix}"
  StrCmp ${fingerprint} "" install_failed
shortcut_record_${label_suffix}:
  ClearErrors
  WriteRegStr ${UNINSTALL_ROOT} "${UNINSTALL_KEY}" "${path_value}" "${shortcut_path}"
  IfErrors install_failed
  ClearErrors
  WriteRegStr ${UNINSTALL_ROOT} "${UNINSTALL_KEY}" "${fingerprint_value}" "${fingerprint}"
  IfErrors install_failed
!macroend

!macro UninstallManagedShortcut shortcut_path fingerprint label_suffix
  StrCmp ${shortcut_path} "" shortcut_uninstall_done_${label_suffix}
  IfFileExists "${shortcut_path}" 0 shortcut_uninstall_done_${label_suffix}
  StrCmp ${fingerprint} "" shortcut_uninstall_done_${label_suffix}
  !insertmacro ReadShortcutFingerprint ${shortcut_path} $CurrentShortcutFingerprint "uninstall_${label_suffix}"
  StrCmp $CurrentShortcutFingerprint ${fingerprint} 0 shortcut_uninstall_done_${label_suffix}
  ClearErrors
  Delete "${shortcut_path}"
  IfErrors uninstall_failed
shortcut_uninstall_done_${label_suffix}:
!macroend

Function .onInit
  !insertmacro DCOMEASY_LOAD_FONTS
  !insertmacro DCOMEASY_LOAD_DIALOGS
  SetRegView 32
  ReadRegStr $0 ${UNINSTALL_ROOT} "${UNINSTALL_KEY}" "InstallLocation"
  StrCmp $0 "" new_install
  ; Retain an explicit /D selection for both upgrades and repairs.
  StrCpy $RepairInstall 1
  StrCpy $RepairPath "$0"
  StrCmp $INSTDIR "${DEFAULT_INSTALL_DIR}" 0 repair_path_selected
  StrCpy $INSTDIR "$RepairPath"
repair_path_selected:
  StrCpy $1 "$INSTDIR"
  StrCpy $INSTDIR "$RepairPath"
  !insertmacro EnsureAppClosed repair_existing
  StrCpy $INSTDIR "$1"
  IfFileExists "$RepairPath\Uninstall.exe" new_install
  !insertmacro DCOMEASY_ALERT "修复安装" \
    "检测到此前安装目录：$RepairPath$\r$\n可以选原目录修复，也可以选择其他空目录。旧目录中的文件不会自动删除或搬迁。"
new_install:
FunctionEnd

Function un.onInit
  !insertmacro DCOMEASY_LOAD_FONTS
  !insertmacro DCOMEASY_LOAD_DIALOGS
  Call un.InitDataOptions
  Call un.CheckInstallLocation
  !insertmacro EnsureAppClosed direct_uninstall
FunctionEnd

Function un.CheckInstallLocation
  SetRegView 32
  ReadRegStr $0 ${UNINSTALL_ROOT} "${UNINSTALL_KEY}" "InstallLocation"
  StrCmp $0 "" un_missing_registration
  StrCmp "$INSTDIR" "$0" un_location_ok
  SetErrorLevel 2
  !insertmacro DCOMEASY_ALERT "卸载已中止" "此卸载器与当前安装目录不匹配。请从 Windows 已安装的应用中卸载 DComEasy。"
  Abort
un_location_ok:
  Return
un_missing_registration:
  SetErrorLevel 2
  !insertmacro DCOMEASY_ALERT "卸载已中止" \
    "找不到 DComEasy 安装登记，无法确认卸载目录。卸载已中止。"
  Abort
FunctionEnd

Section "Install"
  ; Payload files are counted automatically; reserve space for the generated uninstaller and shortcuts.
  AddSize 1024
  SetShellVarContext all
  SetRegView 32

  StrCmp $RepairInstall 1 repair_install check_registration
repair_install:
  StrCmp $INSTDIR "$RepairPath" install_payload
  IfFileExists "$INSTDIR\DComEasy.exe" unmanaged_install
  IfFileExists "$INSTDIR\*.*" nonempty_install
  StrCpy $RelocateInstall 1
  ; Older uninstallers follow the shared InstallLocation even after relocation.
  IfFileExists "$RepairPath\Uninstall.exe" 0 install_payload
  ReadRegStr $0 ${UNINSTALL_ROOT} "${UNINSTALL_KEY}" "UninstallString"
  StrCmp $0 '"$RepairPath\Uninstall.exe"' 0 relocation_blocked
  IfFileExists "$RepairPath\Uninstall.exe.disabled" relocation_blocked
  StrCpy $PreviousUninstaller "$RepairPath\Uninstall.exe"
  Goto install_payload
relocation_blocked:
  SetErrorLevel 2
  !insertmacro DCOMEASY_ALERT "安装已中止" "无法安全停用旧目录中的卸载器。请检查原安装登记和备份文件，或选择原目录升级。"
  Abort
check_registration:
  ReadRegStr $0 ${UNINSTALL_ROOT} "${UNINSTALL_KEY}" "InstallLocation"
  StrCmp $0 "" check_unmanaged already_registered
check_unmanaged:
  IfFileExists "$INSTDIR\DComEasy.exe" unmanaged_install
  IfFileExists "$INSTDIR\*.*" nonempty_install
  Goto install_payload
already_registered:
  SetErrorLevel 2
  !insertmacro DCOMEASY_ALERT "安装已中止" "安装过程中检测到已有 DComEasy 安装登记。安装已中止；请关闭安装器后重试，安装器会在已登记目录执行覆盖升级。"
  Abort
unmanaged_install:
  SetErrorLevel 2
  !insertmacro DCOMEASY_ALERT "安装已中止" "目标目录已有非安装器管理的 DComEasy.exe。为保护现有文件，安装已中止。"
  Abort
nonempty_install:
  SetErrorLevel 2
  !insertmacro DCOMEASY_ALERT "安装已中止" "目标目录不是空目录。为避免覆盖或卸载用户文件，请选择一个空目录安装 DComEasy。"
  Abort
install_payload:
  !insertmacro InstallPayload
  ClearErrors
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  IfErrors install_failed
  ClearErrors
  SetOutPath "$INSTDIR"
  IfErrors install_failed
  ReadRegStr $MenuShortcutPath ${UNINSTALL_ROOT} "${UNINSTALL_KEY}" "MenuShortcutPath"
  ReadRegStr $MenuShortcutFingerprint ${UNINSTALL_ROOT} "${UNINSTALL_KEY}" "MenuShortcutFingerprint"
  !insertmacro InstallManagedShortcut "${SHORTCUT_STEM}" $MenuShortcutPath $MenuShortcutFingerprint \
    "MenuShortcutPath" "MenuShortcutFingerprint" "menu"
  ReadRegStr $DesktopShortcutPath ${UNINSTALL_ROOT} "${UNINSTALL_KEY}" "DesktopShortcutPath"
  ReadRegStr $DesktopShortcutFingerprint ${UNINSTALL_ROOT} "${UNINSTALL_KEY}" "DesktopShortcutFingerprint"
  StrCmp $RepairInstall 1 0 desktop_shortcut_ready
  StrCmp $DesktopShortcutPath "" 0 desktop_shortcut_ready
  StrCmp $DesktopShortcutFingerprint "" desktop_shortcut_ready
  StrCpy $DesktopShortcutPath "${DESKTOP_SHORTCUT_PATH}"
desktop_shortcut_ready:
  !insertmacro InstallManagedShortcut "${DESKTOP_SHORTCUT_STEM}" $DesktopShortcutPath $DesktopShortcutFingerprint \
    "DesktopShortcutPath" "DesktopShortcutFingerprint" "desktop"
  ClearErrors
  WriteRegStr ${UNINSTALL_ROOT} "${UNINSTALL_KEY}" "DisplayName" "DComEasy"
  IfErrors install_failed
  ClearErrors
  WriteRegStr ${UNINSTALL_ROOT} "${UNINSTALL_KEY}" "DisplayVersion" "${PRODUCT_VERSION}"
  IfErrors install_failed
  StrCmp $PreviousUninstaller "" register_location
  ClearErrors
  Rename "$PreviousUninstaller" "$PreviousUninstaller.disabled"
  IfErrors install_failed
register_location:
  ClearErrors
  WriteRegStr ${UNINSTALL_ROOT} "${UNINSTALL_KEY}" "InstallLocation" "$INSTDIR"
  IfErrors register_location_failed
  ClearErrors
  WriteRegStr ${UNINSTALL_ROOT} "${UNINSTALL_KEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  IfErrors install_failed
  ClearErrors
  WriteRegDWORD ${UNINSTALL_ROOT} "${UNINSTALL_KEY}" "NoModify" 1
  IfErrors install_failed
  ClearErrors
  WriteRegDWORD ${UNINSTALL_ROOT} "${UNINSTALL_KEY}" "NoRepair" 1
  IfErrors install_failed
  Goto install_done
register_location_failed:
  StrCmp $PreviousUninstaller "" install_failed
  Rename "$PreviousUninstaller.disabled" "$PreviousUninstaller"
install_failed:
  SetErrorLevel 2
  !insertmacro DCOMEASY_ALERT "安装不完整" "DComEasy 安装不完整：写入文件、快捷方式或注册信息失败。请检查安装明细并重试。"
  Abort
install_done:
SectionEnd

Section "Uninstall"
  SetShellVarContext all
  SetRegView 32
  Call un.CheckInstallLocation
  !insertmacro EnsureAppClosed uninstall_data
  !insertmacro UninstallPayload
  !ifdef DCOMEASY_INSTALLER_FLOW_TEST
    !insertmacro DCOMEASY_CLEAN_USER_DATA $KeepUserData "${FLOW_ROOT}\local" "${FLOW_ROOT}\shared" "DComEasy/InstallerFlowTest" uninstall_failed
  !else
    !insertmacro DCOMEASY_CLEAN_USER_DATA $KeepUserData "$UninstallLocalData" "$UninstallSharedData" "DComEasy/OPCUser" uninstall_failed
  !endif
  ReadRegStr $MenuShortcutPath ${UNINSTALL_ROOT} "${UNINSTALL_KEY}" "MenuShortcutPath"
  ReadRegStr $MenuShortcutFingerprint ${UNINSTALL_ROOT} "${UNINSTALL_KEY}" "MenuShortcutFingerprint"
  !insertmacro UninstallManagedShortcut $MenuShortcutPath $MenuShortcutFingerprint "menu"
  ReadRegStr $DesktopShortcutPath ${UNINSTALL_ROOT} "${UNINSTALL_KEY}" "DesktopShortcutPath"
  ReadRegStr $DesktopShortcutFingerprint ${UNINSTALL_ROOT} "${UNINSTALL_KEY}" "DesktopShortcutFingerprint"
  StrCmp $DesktopShortcutPath "" 0 desktop_uninstall_ready
  StrCpy $DesktopShortcutPath "${DESKTOP_SHORTCUT_PATH}"
desktop_uninstall_ready:
  !insertmacro UninstallManagedShortcut $DesktopShortcutPath $DesktopShortcutFingerprint "desktop"
  IfFileExists "$INSTDIR\Uninstall.exe" 0 uninstaller_done
  ClearErrors
  Delete "$INSTDIR\Uninstall.exe"
  IfErrors uninstall_failed
uninstaller_done:
  SetOutPath "$TEMP"
  RMDir "$INSTDIR"
  ClearErrors
  DeleteRegKey ${UNINSTALL_ROOT} "${UNINSTALL_KEY}"
  IfErrors uninstall_failed
  Goto uninstall_done
uninstall_failed:
  SetErrorLevel 2
  !insertmacro DCOMEASY_ALERT "卸载不完整" "DComEasy 卸载不完整：文件、所选用户数据、凭据、快捷方式或注册信息清理失败。部分内容可能已删除，卸载登记已尽量保留，请检查卸载明细后重试。"
  Abort
uninstall_done:
SectionEnd
