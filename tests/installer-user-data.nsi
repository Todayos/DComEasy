Unicode true
Name "DComEasy isolated data cleanup test"
OutFile "${OUTPUT_FILE}"
RequestExecutionLevel user
SilentInstall silent
!include "../scripts/installer/UserData.nsh"
!define FIXTURE "$EXEDIR\fixture"
Var KeepData
!macro Touch PATH
  FileOpen $0 "${PATH}" w
  FileWrite $0 "fixture"
  FileClose $0
!macroend
Section
  CreateDirectory "${FIXTURE}\local\connection-history"
  CreateDirectory "${FIXTURE}\shared\Logs"
  CreateDirectory "${FIXTURE}\shared\Backups"
  !insertmacro Touch "${FIXTURE}\local\language.txt"
  !insertmacro Touch "${FIXTURE}\local\connection-history\entry.json"
  !insertmacro Touch "${FIXTURE}\shared\Logs\dcomeasy-20260916.jsonl"
  !insertmacro Touch "${FIXTURE}\shared\Backups\sample.bin"
  !insertmacro Touch "${FIXTURE}\local\user-owned.txt"
  StrCpy $KeepData 1
  !insertmacro DCOMEASY_CLEAN_USER_DATA $KeepData "${FIXTURE}\local" "${FIXTURE}\shared" "DComEasy/UninstallDataTest" failed
  IfFileExists "${FIXTURE}\local\language.txt" 0 failed
  IfFileExists "${FIXTURE}\local\connection-history\entry.json" 0 failed
  IfFileExists "${FIXTURE}\shared\Logs\dcomeasy-20260916.jsonl" 0 failed
  IfFileExists "${FIXTURE}\shared\Backups\sample.bin" 0 failed
  StrCpy $KeepData 0
  !insertmacro DCOMEASY_CLEAN_USER_DATA $KeepData "${FIXTURE}\local" "${FIXTURE}\shared" "DComEasy/UninstallDataTest" failed
  IfFileExists "${FIXTURE}\local\language.txt" failed
  IfFileExists "${FIXTURE}\local\connection-history\entry.json" failed
  IfFileExists "${FIXTURE}\shared\Logs\dcomeasy-20260916.jsonl" failed
  IfFileExists "${FIXTURE}\shared\Backups\sample.bin" failed
  IfFileExists "${FIXTURE}\local\user-owned.txt" 0 failed
  ; Missing files and credentials must remain a success.
  !insertmacro DCOMEASY_CLEAN_USER_DATA $KeepData "${FIXTURE}\local" "${FIXTURE}\shared" "DComEasy/UninstallDataTest" failed
  ; A locked application file must fail cleanup.
  !insertmacro Touch "${FIXTURE}\local\language.txt"
  System::Call 'kernel32::CreateFileW(w "${FIXTURE}\local\language.txt", i 0x80000000, i 0, p 0, i 3, i 0, p 0) p.r9'
  StrCmp $9 -1 failed
  !insertmacro DCOMEASY_CLEAN_USER_DATA $KeepData "${FIXTURE}\local" "${FIXTURE}\shared" "DComEasy/UninstallDataTest" expected_failure
  System::Call 'kernel32::CloseHandle(p r9)'
  Goto failed
expected_failure:
  System::Call 'kernel32::CloseHandle(p r9)'
  SetErrorLevel 0
  Goto done
failed:
  SetErrorLevel 10
done:
SectionEnd
