#!/usr/bin/env bash
set -euo pipefail

repo_root=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd -P)
temp_root=$(wslpath -u "$(powershell.exe -NoProfile -NonInteractive -Command '[Console]::Write([IO.Path]::GetTempPath())')")
test_root=$(mktemp -d "$temp_root/DComEasy.InstallerFontTests.XXXXXXXX")
cleanup() {
    rm -r -- "$test_root"
}
trap cleanup EXIT
makensis -V2 "-DOUTPUT_FILE=$test_root/test.exe" "$repo_root/tests/installer-font.nsi"
export DCOMEASY_TEST_ROOT="$(wslpath -w "$test_root")"
WSLENV="${WSLENV:+$WSLENV:}DCOMEASY_TEST_ROOT" powershell.exe -NoProfile -NonInteractive -Command '
    $root=$env:DCOMEASY_TEST_ROOT
    $process=Start-Process "$root\test.exe" -ArgumentList "/S" -Wait -PassThru
    if ($process.ExitCode -ne 0) { exit $process.ExitCode }
    $process=Start-Process "$root\Uninstall-font-test.exe" -ArgumentList "/S", "_?=$root" -Wait -PassThru
    exit $process.ExitCode
'
echo 'Installer and uninstaller private font tests passed'
