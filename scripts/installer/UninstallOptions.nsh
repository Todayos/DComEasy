Var KeepUserData
Var KeepUserDataCheckbox
Var UninstallOptionsDialog
Var UninstallLocalData
Var UninstallSharedData

Function un.InitDataOptions
  ; Silent uninstall must preserve data, too. No command-line purge option.
  StrCpy $KeepUserData 1
  SetShellVarContext current
  StrCpy $UninstallLocalData "$LOCALAPPDATA\DComEasy"
  SetShellVarContext all
  StrCpy $UninstallSharedData "$APPDATA\DComEasy"
FunctionEnd

Function un.OptionsShow
  !insertmacro MUI_HEADER_TEXT "卸载 DComEasy" "选择是否保留用户数据。"
  nsDialogs::Create 1018
  Pop $UninstallOptionsDialog
  ${If} $UninstallOptionsDialog == error
    Abort
  ${EndIf}
  SetCtlColors $UninstallOptionsDialog "${THEME_TEXT}" "${THEME_SURFACE}"
  ; Keep the option and its explanation together near the bottom edge, with balanced horizontal inset.
  ${NSD_CreateCheckbox} 5% 72u 90% 16u "保留用户数据"
  Pop $KeepUserDataCheckbox
  SetCtlColors $KeepUserDataCheckbox "${THEME_TEXT}" "${THEME_SURFACE}"
  ${NSD_SetState} $KeepUserDataCheckbox ${BST_CHECKED}
  ; Set multiline/wrapping at creation: changing ES_AUTOHSCROLL afterwards
  ; does not reliably change an existing native edit control's wrapping.
  ; A borderless read-only edit looks like body text, but remains copyable.
  nsDialogs::CreateControl "EDIT" ${WS_CHILD}|${WS_VISIBLE}|${WS_TABSTOP}|${ES_MULTILINE}|${ES_READONLY} 0 \
    5% 92u 90% 40u \
    "取消保留将清除公共日志与备份，删除后不可恢复。$\r$\n同时清除当前卸载账户的连接历史、偏好和已保存的 OPC 凭据。$\r$\n其他 Windows 账户的数据不清理。$\r$\n不会删除 Windows 用户或撤销 DCOM、防火墙配置。"
  Pop $0
  SetCtlColors $0 "${THEME_MUTED}" "${THEME_SURFACE}"
  GetDlgItem $0 $HWNDPARENT 1
  SendMessage $0 ${WM_SETTEXT} 0 "STR:卸载"
  nsDialogs::Show
FunctionEnd

Function un.OptionsLeave
  ${NSD_GetState} $KeepUserDataCheckbox $KeepUserData
FunctionEnd
