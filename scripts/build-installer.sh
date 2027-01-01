#!/usr/bin/env bash
set -euo pipefail

repo_root=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd -P)

if (( $# )); then echo "用法：build-installer.sh" >&2; exit 2; fi
product_version=$(sed -n 's/.*<VersionPrefix[^>]*>\([^<]*\)<\/VersionPrefix>.*/\1/p' "$repo_root/Directory.Build.props" | head -n 1)
if [[ ! "$product_version" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]]; then
    printf '无法从 Directory.Build.props 读取有效产品版本：%s\n' "$product_version" >&2
    exit 1
fi
output="$repo_root/artifacts/DComEasy-Setup-v$product_version.exe"
mkdir -p -- "$repo_root/artifacts"
build_temp=$(mktemp -d "$repo_root/artifacts/installer-XXXXXXXX")
cleanup() {
    local result=$?
    rm -r -- "$build_temp"
    if (( result != 0 )) && [[ -e "$output" ]]; then
        printf '本次构建失败；现有安装包是旧产物，请勿当作本次构建结果：%s\n' "$output" >&2
    fi
}
trap cleanup EXIT
compiler=${DCOMEASY_MAKENSIS:-makensis}
if ! command -v -- "$compiler" >/dev/null 2>&1; then
    printf '找不到 NSIS 编译器 makensis：%s\n' "$compiler" >&2
    exit 1
fi

"$repo_root/scripts/publish-win-x86.sh"

publish_dir="$repo_root/artifacts/DComEasy-win-x86"
include="$build_temp/payload.nsh"
output_temp="$build_temp/DComEasy-Setup-v$product_version.exe"
"$repo_root/scripts/installer/generate-payload.sh" "$publish_dir" "$include"
relative="../../artifacts/${build_temp##*/}"
nsis_include="$relative/payload.nsh"
nsis_output="$relative/${output_temp##*/}"
if [[ "$OSTYPE" == msys* ]]; then
    nsis_include=${nsis_include//\//\\}
    nsis_output=${nsis_output//\//\\}
fi
"$compiler" -V2 -INPUTCHARSET UTF8 \
    "-DPAYLOAD_INCLUDE=$nsis_include" \
    "-DOUTPUT_FILE=$nsis_output" \
    "-DPRODUCT_VERSION=$product_version" \
    "$repo_root/scripts/installer/DComEasy.nsi"
if [[ ! -s "$output_temp" ]]; then
    printf 'NSIS 未生成有效安装包：%s\n' "$output_temp" >&2
    exit 1
fi
(cd "$build_temp" && sha256sum "${output_temp##*/}" > checksum)
mv -- "$output_temp" "$output"
mv -- "$build_temp/checksum" "$output.sha256"
printf '离线安装包已生成：artifacts/%s\n' "${output##*/}"
