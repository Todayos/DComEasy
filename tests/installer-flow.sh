#!/usr/bin/env bash
set -euo pipefail

repo_root=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd -P)
temp_root=$(wslpath -u "$(powershell.exe -NoProfile -NonInteractive -Command '[Console]::Write([IO.Path]::GetTempPath())')")
test_root=$(mktemp -d "$temp_root/DComEasy.InstallerFlowTests.XXXXXXXX")
cleanup() {
    rm -r -- "$test_root"
}
trap cleanup EXIT
mkdir -p -- "$test_root/publish/notices" "$test_root/publish/zh-CN" "$test_root/publish/tools"

publish="$test_root/publish"
for name in DComEasy.exe DComEasy.dll DComEasy.Core.dll DComEasy.Windows.dll DComEasy.runtimeconfig.json DComEasy.deps.json coreclr.dll hostfxr.dll hostpolicy.dll System.Windows.Forms.dll LICENSE.txt LICENSE.en.txt DComEasy.OpcRuntime.x64.msi DComEasy.OpcRuntime.x86.msi; do
    touch -- "$publish/$name"
done
truncate -s 4194304 -- "$publish/DComEasy.exe"
touch -- "$publish/tools/Repair-DComEasyOpcUser.ps1" "$publish/notices/graybox-readme.txt" "$publish/notices/OPCDAAuto.NOTICE.txt" "$publish/notices/opc-core-components.md" "$publish/notices/report-font.txt" "$publish/notices/element-plus-icons.txt" "$publish/zh-CN/DComEasy.Core.resources.dll"
include="$test_root/payload.nsh"
setup="$test_root/DComEasy-Setup-flow-test.exe"
"$repo_root/scripts/installer/generate-payload.sh" "$publish" "$include"
compile_output=$(makensis -V4 -DDCOMEASY_INSTALLER_FLOW_TEST "-DFLOW_ROOT=$(wslpath -w "$test_root")" \
    "-DPAYLOAD_INCLUDE=$include" "-DOUTPUT_FILE=$setup" \
    "$repo_root/scripts/installer/DComEasy.nsi")
if [[ "$compile_output" != *'FLOW_TEST_MODE_READY'* ]]; then
    printf 'Installer test mode is unavailable; refusing to run a production installer on this host\n' >&2
    exit 1
fi

/mnt/c/Windows/System32/WindowsPowerShell/v1.0/powershell.exe \
    -NoProfile -NonInteractive -ExecutionPolicy Bypass \
    -File "$(wslpath -w "$repo_root/tests/installer-flow.ps1")" \
    -Setup "$(wslpath -w "$setup")"
