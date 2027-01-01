#!/usr/bin/env bash
set -euo pipefail

repo_root=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd -P)
temp_root=$(wslpath -u "$(powershell.exe -NoProfile -NonInteractive -Command '[Console]::Write([IO.Path]::GetTempPath())')")
test_root="$temp_root/DComEasy.InstallerDialogs"
powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File \
    "$(wslpath -w "$repo_root/scripts/installer/native/build.ps1")" -Test
[[ -f "$test_root/.agent-owned" ]] || { echo 'Missing fixture ownership marker' >&2; exit 1; }
cleanup() {
    rm -f -- "$test_root/dialog-fixture.exe" "$test_root/Uninstall-dialog-test.exe"
}
trap cleanup EXIT
makensis -WX -V2 "-DOUTPUT_FILE=$test_root/dialog-fixture.exe" "$repo_root/tests/installer-dialog.nsi"
export DCOMEASY_TEST_ROOT="$(wslpath -w "$test_root")"
WSLENV="${WSLENV:+$WSLENV:}DCOMEASY_TEST_ROOT" powershell.exe -NoProfile -NonInteractive -Command '
    $root=$env:DCOMEASY_TEST_ROOT
    $process=Start-Process "$root\dialog-fixture.exe" -ArgumentList "/S" -Wait -PassThru
    if ($process.ExitCode -ne 0) { exit $process.ExitCode }
    $process=Start-Process "$root\Uninstall-dialog-test.exe" -ArgumentList "/S", "_?=$root" -Wait -PassThru
    exit $process.ExitCode
'
echo 'Installer dialog native and silent NSIS integration tests passed'
