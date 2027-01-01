#!/usr/bin/env bash
set -euo pipefail

if [[ $# -ne 2 ]]; then
    printf 'Usage: generate-payload.sh PUBLISH_DIR OUTPUT_INCLUDE\n' >&2
    exit 2
fi

publish_dir=$(realpath -e -- "$1")
output_include=$(realpath -m -- "$2")
if [[ ! -d "$publish_dir" ]]; then
    printf 'Publish directory does not exist: %s\n' "$publish_dir" >&2
    exit 1
fi
case "$output_include" in
    "$publish_dir"/*)
        printf 'NSIS include must be outside the publish directory\n' >&2
        exit 1
        ;;
esac

for required in \
    DComEasy.exe DComEasy.dll DComEasy.Core.dll DComEasy.Windows.dll \
    DComEasy.runtimeconfig.json DComEasy.deps.json coreclr.dll hostfxr.dll hostpolicy.dll \
    System.Windows.Forms.dll LICENSE.txt LICENSE.en.txt \
    DComEasy.OpcRuntime.x64.msi DComEasy.OpcRuntime.x86.msi \
    tools/Repair-DComEasyOpcUser.ps1 \
    notices/graybox-readme.txt notices/OPCDAAuto.NOTICE.txt \
    notices/opc-core-components.md notices/report-font.txt notices/element-plus-icons.txt \
    zh-CN/DComEasy.Core.resources.dll; do
    if [[ ! -f "$publish_dir/$required" ]]; then
        printf 'Missing installer payload: %s\n' "$required" >&2
        exit 1
    fi
done

if [[ -n $(find "$publish_dir" -mindepth 1 -type l -print -quit) ]]; then
    printf 'Symlinks are not allowed in the installer payload\n' >&2
    exit 1
fi

shopt -s nocasematch
mapfile -d '' files < <(find "$publish_dir" -type f -print0 | sort -z)
mapfile -d '' directories < <(find "$publish_dir" -mindepth 1 -type d -printf '%P\0' | sort -zr)
validate_relative_path() {
    local relative=$1
    if [[ "$relative" == *'$'* || "$relative" == *'"'* ||
          "$relative" == *$'\n'* || "$relative" == *$'\r'* ||
          "$relative" == *'\'* ]]; then
        printf 'Unsupported installer payload path: %s\n' "$relative" >&2
        exit 1
    fi
}
for source in "${files[@]}"; do
    relative=${source#"$publish_dir"/}
    filename=${relative##*/}
    validate_relative_path "$relative"
    case "$filename" in
        issuer-key*|LicenseMaker*|issue-license*|*issuer-ledger*|*.b64|*.pfx|*.pem|*.key|*.p12|*.dc|.env*|*.pdb|*.dmp|*.log)
            printf 'Forbidden installer payload: %s\n' "$relative" >&2
            exit 1
            ;;
    esac
done
for relative in "${directories[@]}"; do
    validate_relative_path "$relative"
done
shopt -u nocasematch

if [[ "$publish_dir" == *'$'* || "$publish_dir" == *'"'* ||
      "$publish_dir" == *$'\n'* || "$publish_dir" == *$'\r'* ]]; then
    printf 'Unsupported publish directory path: %s\n' "$publish_dir" >&2
    exit 1
fi

# NSIS resolves File directives from the directory containing DComEasy.nsi.
installer_dir=$(dirname -- "${BASH_SOURCE[0]}")
source_root=$(realpath --relative-to="$installer_dir" -- "$publish_dir")

include_temp="$output_include.tmp.$$"
cleanup() { [[ ! -e "$include_temp" ]] || rm -- "$include_temp"; }
trap cleanup EXIT

{
    printf '!macro InstallPayload\n'
    for source in "${files[@]}"; do
        relative=${source#"$publish_dir"/}
        folder=${relative%/*}
        if [[ "$folder" == "$relative" ]]; then
            destination='$INSTDIR'
        else
            destination='$INSTDIR\'"${folder//\//\\}"
        fi
        printf '  ClearErrors\n  SetOutPath "%s"\n  IfErrors install_failed\n' "$destination"
        input="$source_root/$relative"
        if [[ "$OSTYPE" == msys* ]]; then input=${input//\//\\}; fi
        printf '  ClearErrors\n  File "%s"\n  IfErrors install_failed\n' "$input"
    done
    printf '!macroend\n!macro UninstallPayload\n'
    file_index=0
    for source in "${files[@]}"; do
        relative=${source#"$publish_dir"/}
        file_index=$((file_index + 1))
        target="\$INSTDIR\\${relative//\//\\}"
        printf '  IfFileExists "%s" 0 payload_file_done_%d\n' "$target" "$file_index"
        printf '  ClearErrors\n  Delete "%s"\n  IfErrors uninstall_failed\n' "$target"
        printf 'payload_file_done_%d:\n' "$file_index"
    done
    for relative_dir in "${directories[@]}"; do
        printf '  RMDir "$INSTDIR\\%s"\n' "${relative_dir//\//\\}"
    done
    printf '!macroend\n'
} > "$include_temp"
mv -- "$include_temp" "$output_include"
