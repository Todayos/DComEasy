[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'

$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$artifactsRoot = [IO.Path]::GetFullPath((Join-Path $repoRoot 'artifacts'))
$output = [IO.Path]::GetFullPath((Join-Path $artifactsRoot 'DComEasy-win-x86'))
if ([IO.Path]::GetDirectoryName($output) -ne $artifactsRoot) {
    throw 'Unexpected publish path'
}

if (Test-Path -LiteralPath $output) {
    Remove-Item -LiteralPath $output -Recurse -Force
}

$solution = Join-Path $repoRoot 'DComEasy.sln'
$appProject = Join-Path $repoRoot 'src\DComEasy.App\DComEasy.App.csproj'
Write-Host '[1/4] Restore dependencies'
dotnet restore $solution -p:Configuration=Release -p:NuGetAudit=false
if ($LASTEXITCODE -ne 0) { throw 'Restore failed' }

Write-Host '[2/4] Run tests'
dotnet test $solution -c Release --no-restore
if ($LASTEXITCODE -ne 0) { throw 'Tests failed' }

Write-Host '[3/4] Publish Windows x86 self-contained app'
dotnet publish $appProject `
    -c Release `
    -r win-x86 `
    --self-contained true `
    --no-restore `
    -p:PublishSingleFile=false `
    -p:DebugType=None -p:DebugSymbols=false -p:CopyOutputSymbolsToPublishDirectory=false `
    -o $output
if ($LASTEXITCODE -ne 0) { throw 'Publish failed' }
Write-Host '[4/4] Verify payloads'
if (-not (Test-Path -LiteralPath (Join-Path $output 'zh-CN\DComEasy.Core.resources.dll'))) {
    throw 'Chinese satellite resources are missing'
}

$expected = @{
    'gbda_aut.dll' = 'FBB3C933BAFAAEE858AA064E804A6AB1EF4B6E1D474AFDC2542B571AF2675A5F'
    'OPCDAAuto.dll' = '57EDB569C1C2330632FB7D370919EB123CEFDB311F369DD7A45A74C1B73F22B0'
    'DComEasy.OpcRuntime.x64.msi' = '830C581E4680E825AF096F11F1C75DED4651A9D2E5C2A01B1A04C6177AD6707F'
    'DComEasy.OpcRuntime.x86.msi' = 'B8095F68C09EF4AB55BC912E5CFF1ADB8E5C0981D5084568F2E0594E98C193B4'
}
foreach ($entry in $expected.GetEnumerator()) {
    $payloadPath = Join-Path $output $entry.Key
    $actual = (Get-FileHash $payloadPath -Algorithm SHA256).Hash
    if ($actual -ne $entry.Value) {
        throw "Payload hash mismatch: $($entry.Key)"
    }
}

if (-not (Test-Path -LiteralPath (Join-Path $output 'notices\graybox-readme.txt'))) {
    throw 'Graybox license is missing'
}
if (-not (Test-Path -LiteralPath (Join-Path $output 'notices\opc-core-components.md'))) {
    throw 'OPC Foundation license is missing'
}
foreach ($required in @('notices\OPCDAAuto.NOTICE.txt', 'PdfSharp.dll', 'notices\pdfsharp.txt', 'notices\report-font.txt')) {
    if (-not (Test-Path -LiteralPath (Join-Path $output $required))) {
        throw "Publish dependency is missing: $required"
    }
}
if (Get-ChildItem -LiteralPath $output -File -Force -Recurse | Where-Object {
        $_.Extension -in '.msm','.pdb','.dc','.pfx','.pem','.key','.b64','.p12','.log','.dmp' -or
        $_.Name -like '.env*' -or $_.Name -like 'issuer-key*' -or $_.Name -like 'LicenseMaker*' -or $_.Name -like '*Cleanup*' -or $_.Name -like '*sdk*' -or
        $_.Name -eq 'issue-license.py' -or $_.Name -like '*issuer-ledger*'
    }) {
    throw 'Unexpected development or private file in the publish directory'
}

Write-Host "Published: artifacts\DComEasy-win-x86"
