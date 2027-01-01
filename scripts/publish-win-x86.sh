#!/usr/bin/env bash
set -euo pipefail

repo_root="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd)"
artifacts_root="$repo_root/artifacts"
output="$artifacts_root/DComEasy-win-x86"
solution="$repo_root/DComEasy.sln"
app_project="$repo_root/src/DComEasy.App/DComEasy.App.csproj"

if (( $# )); then echo "用法：publish-win-x86.sh" >&2; exit 2; fi
if [[ "$output" != "$repo_root/artifacts/DComEasy-win-x86" ]]; then
    echo "发布目录校验失败：$output" >&2
    exit 1
fi

mkdir -p -- "$artifacts_root"
if [[ -d "$output" ]]; then
    rm -rf -- "$output"
fi

echo "[1/4] 还原依赖"
dotnet build-server shutdown
dotnet restore "$solution" \
    -p:Configuration=Release \
    -p:NuGetAudit=false \
    --nologo \
    -m:1

echo "[2/4] 运行测试"
dotnet test "$solution" \
    -c Release \
    --no-restore \
    --nologo \
    -m:1 \
    -p:UseSharedCompilation=false

echo "[3/4] 发布 Windows x86 自包含程序"
dotnet build-server shutdown
dotnet publish "$app_project" \
    -c Release \
    -r win-x86 \
    --self-contained true \
    --no-restore \
    --nologo \
    -m:1 \
    -p:DebugType=None -p:DebugSymbols=false -p:CopyOutputSymbolsToPublishDirectory=false \
    -p:PublishSingleFile=false \
    -p:PublishTrimmed=false \
    -p:PublishReadyToRun=false \
    -p:UseSharedCompilation=false \
    -o "$output"

echo "[4/4] 校验 OPC DA DLL"
(
    cd -- "$output"
    printf '%s  %s\n' \
        'fbb3c933bafaaee858aa064e804a6ab1ef4b6e1d474afdc2542b571af2675a5f' 'gbda_aut.dll' \
        '57edb569c1c2330632fb7d370919eb123cefdb311f369dd7a45a74c1b73f22b0' 'OPCDAAuto.dll' \
        | sha256sum --check --strict
)

test -s "$output/notices/graybox-readme.txt"
test -s "$output/notices/OPCDAAuto.NOTICE.txt"
test -s "$output/PdfSharp.dll"
test -s "$output/notices/pdfsharp.txt"
test -s "$output/notices/report-font.txt"
test -s "$output/tools/Repair-DComEasyOpcUser.ps1"
test -s "$output/zh-CN/DComEasy.Core.resources.dll"
(
    cd -- "$output"
    printf '%s  %s\n' \
        '830c581e4680e825af096f11f1c75ded4651a9d2e5c2a01b1a04c6177ad6707f' 'DComEasy.OpcRuntime.x64.msi' \
        'b8095f68c09ef4ab55bc912e5cff1adb8e5c0981d5084568f2e0594e98c193b4' 'DComEasy.OpcRuntime.x86.msi' \
        | sha256sum --check --strict
    test -f notices/opc-core-components.md
)

if compgen -G "$output/*.msm" >/dev/null \
    || compgen -G "$output/*Cleanup*" >/dev/null \
    || compgen -G "$output/*sdk*" >/dev/null \
    || find "$output" -type f \( -iname 'issue-license*' -o -iname '*issuer-ledger*' -o -iname 'issuer-key*' \
        -o -iname 'LicenseMaker*' -o -iname '.env*' -o -iname '*.b64' -o -iname '*.pfx' -o -iname '*.p12' \
        -o -iname '*.key' -o -iname '*.pem' -o -iname '*.dc' -o -iname '*.pdb' -o -iname '*.log' \
        -o -iname '*.dmp' \) -print -quit | grep -q .; then
    echo "发布目录包含开发文件、私密文件或调试信息。" >&2
    exit 1
fi

echo "打包完成：artifacts/DComEasy-win-x86"
