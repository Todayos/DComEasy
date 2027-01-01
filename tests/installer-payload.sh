#!/usr/bin/env bash
set -euo pipefail

repo_root=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd -P)
temp_root="${TMPDIR:-/tmp}"
test_root=$(mktemp -d "$temp_root/DComEasy.InstallerPayloadTests.XXXXXXXX")
cleanup() {
    rm -r -- "$test_root"
}
trap cleanup EXIT
mkdir -p -- "$test_root/publish/notices" "$test_root/publish/zh-CN" "$test_root/publish/tools"

publish="$test_root/publish"
for name in DComEasy.exe DComEasy.dll DComEasy.Core.dll DComEasy.Windows.dll \
    DComEasy.runtimeconfig.json DComEasy.deps.json coreclr.dll hostfxr.dll hostpolicy.dll \
    System.Windows.Forms.dll LICENSE.txt LICENSE.en.txt \
    DComEasy.OpcRuntime.x64.msi DComEasy.OpcRuntime.x86.msi; do
    touch -- "$publish/$name"
done
touch -- "$publish/tools/Repair-DComEasyOpcUser.ps1"
touch -- "$publish/notices/graybox-readme.txt" "$publish/notices/OPCDAAuto.NOTICE.txt" "$publish/notices/opc-core-components.md"
touch -- "$publish/notices/report-font.txt" "$publish/notices/element-plus-icons.txt" "$publish/zh-CN/DComEasy.Core.resources.dll"

include="$test_root/payload.nsh"
"$repo_root/scripts/installer/generate-payload.sh" "$publish" "$include"
generated=$(<"$include")
[[ "$generated" == *'!macro InstallPayload'* ]]
[[ "$generated" == *'!macro UninstallPayload'* ]]
[[ "$generated" == *'SetOutPath "$INSTDIR\notices"'* ]]
[[ "$generated" == *'Delete "$INSTDIR\notices\opc-core-components.md"'* ]]
[[ "$generated" == *'Delete "$INSTDIR\DComEasy.exe"'* ]]
[[ "$generated" == *'IfErrors install_failed'* ]]
[[ "$generated" == *'IfErrors uninstall_failed'* ]]
[[ "$generated" == *'IfFileExists "$INSTDIR\DComEasy.exe"'* ]]
installer_script=$(<"$repo_root/scripts/installer/DComEasy.nsi")
[[ "$installer_script" == *'SetErrorLevel 2'* ]]

for required in DComEasy.dll coreclr.dll System.Windows.Forms.dll \
    notices/graybox-readme.txt notices/OPCDAAuto.NOTICE.txt notices/opc-core-components.md \
    notices/report-font.txt notices/element-plus-icons.txt zh-CN/DComEasy.Core.resources.dll tools/Repair-DComEasyOpcUser.ps1; do
    mv -- "$publish/$required" "$test_root/withheld"
    if "$repo_root/scripts/installer/generate-payload.sh" "$publish" "$include" 2>"$test_root/error.txt"; then
        printf 'Incomplete visual/runtime payload was accepted: %s\n' "$required" >&2
        exit 1
    fi
    [[ $(<"$test_root/error.txt") == *"Missing installer payload: $required"* ]]
    [[ $(<"$include") == "$generated" ]]
    mv -- "$test_root/withheld" "$publish/$required"
done

touch -- "$publish/issuer-key.b64"
if "$repo_root/scripts/installer/generate-payload.sh" "$publish" "$include" 2>"$test_root/error.txt"; then
    printf 'Issuer key was accepted as an installer payload\n' >&2
    exit 1
fi
[[ $(<"$test_root/error.txt") == *'Forbidden installer payload: issuer-key.b64'* ]]
[[ $(<"$include") == "$generated" ]]
rm -- "$publish/issuer-key.b64"

mkdir -- "$publish/empty\$injected"
if "$repo_root/scripts/installer/generate-payload.sh" "$publish" "$include" 2>"$test_root/error.txt"; then
    printf 'Unsafe empty directory was accepted as an installer payload\n' >&2
    exit 1
fi
[[ $(<"$test_root/error.txt") == *'Unsupported installer payload path: empty$injected'* ]]
[[ $(<"$include") == "$generated" ]]
rmdir -- "$publish/empty\$injected"

setup="$test_root/DComEasy-Setup-test.exe"
makensis -V2 "-DPAYLOAD_INCLUDE=$include" "-DOUTPUT_FILE=$setup" \
    "$repo_root/scripts/installer/DComEasy.nsi"
[[ -s "$setup" ]]
printf 'Installer payload tests passed\n'
