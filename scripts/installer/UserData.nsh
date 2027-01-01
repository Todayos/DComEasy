!include "LogicLib.nsh"

; Caller supplies explicit data locations and the failure label.
!macro DCOMEASY_CHECK_DATA_DIRECTORY PATH FAILURE
  System::Call 'kernel32::GetFileAttributesW(w "${PATH}") i.r0'
  ${If} $0 != -1
    IntOp $0 $0 & 0x400
    ${If} $0 != 0
      Goto ${FAILURE} ; Never follow a junction / symbolic link when deleting.
    ${EndIf}
  ${EndIf}
!macroend

!macro DCOMEASY_DELETE_DATA_FILE PATH FAILURE
  ClearErrors
  Delete "${PATH}"
  IfErrors ${FAILURE}
!macroend

!macro DCOMEASY_CLEAN_USER_DATA KEEP LOCAL SHARED CREDENTIAL FAILURE
  ${If} ${KEEP} == 0
    !insertmacro DCOMEASY_CHECK_DATA_DIRECTORY "${LOCAL}" ${FAILURE}
    !insertmacro DCOMEASY_CHECK_DATA_DIRECTORY "${LOCAL}\connection-history" ${FAILURE}
    !insertmacro DCOMEASY_CHECK_DATA_DIRECTORY "${SHARED}" ${FAILURE}
    !insertmacro DCOMEASY_CHECK_DATA_DIRECTORY "${SHARED}\Logs" ${FAILURE}
    !insertmacro DCOMEASY_CHECK_DATA_DIRECTORY "${SHARED}\Backups" ${FAILURE}
    ; Only application-owned file types; never recursively remove a data root.
    !insertmacro DCOMEASY_DELETE_DATA_FILE "${LOCAL}\language.txt" ${FAILURE}
    !insertmacro DCOMEASY_DELETE_DATA_FILE "${LOCAL}\close-action.txt" ${FAILURE}
    !insertmacro DCOMEASY_DELETE_DATA_FILE "${LOCAL}\connection-log-height.txt" ${FAILURE}
    !insertmacro DCOMEASY_DELETE_DATA_FILE "${LOCAL}\connection-history\*.json" ${FAILURE}
    !insertmacro DCOMEASY_DELETE_DATA_FILE "${LOCAL}\connection-history\*.tmp" ${FAILURE}
    !insertmacro DCOMEASY_DELETE_DATA_FILE "${SHARED}\Logs\dcomeasy-*.jsonl" ${FAILURE}
    !insertmacro DCOMEASY_DELETE_DATA_FILE "${SHARED}\Logs\opc-core-components-*.msi.log" ${FAILURE}
    !insertmacro DCOMEASY_DELETE_DATA_FILE "${SHARED}\Backups\*.bin" ${FAILURE}
    !insertmacro DCOMEASY_DELETE_DATA_FILE "${SHARED}\Backups\*.bin.sha256" ${FAILURE}
    !insertmacro DCOMEASY_DELETE_DATA_FILE "${SHARED}\Backups\*.bin.metadata.json" ${FAILURE}
    System::Call 'advapi32::CredDeleteW(w "${CREDENTIAL}", i 1, i 0) i.r0 ?e'
    Pop $1
    ${If} $0 == 0
    ${AndIf} $1 != 1168 ; Missing credentials are already clean.
      Goto ${FAILURE}
    ${EndIf}
    ; Empty-directory removal is optional: preserve unrelated user files.
    RMDir "${LOCAL}\connection-history"
    RMDir "${LOCAL}"
    RMDir "${SHARED}\Logs"
    RMDir "${SHARED}\Backups"
    RMDir "${SHARED}"
    ClearErrors
  ${EndIf}
!macroend
