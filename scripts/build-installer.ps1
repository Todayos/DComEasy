[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$artifacts = Join-Path $repo 'artifacts'
$publish = Join-Path $artifacts 'DComEasy-win-x86'
$compiler = $env:DCOMEASY_MAKENSIS
if (-not $compiler) {
    $tool = Get-Command makensis.exe -ErrorAction SilentlyContinue
    $compiler = if ($tool) { $tool.Source } else { Join-Path ${env:ProgramFiles(x86)} 'NSIS\makensis.exe' }
}
if (-not (Test-Path -LiteralPath $compiler -PathType Leaf)) { throw 'Install NSIS 3 or set DCOMEASY_MAKENSIS to makensis.exe.' }
$bash = [IO.Path]::GetFullPath((Join-Path (git --exec-path) '..\..\..\bin\bash.exe'))
if (-not (Test-Path -LiteralPath $bash -PathType Leaf)) { throw 'Git for Windows with Bash is required.' }

& (Join-Path $PSScriptRoot 'publish-win-x86.ps1')
$version = (Get-Item -LiteralPath (Join-Path $publish 'DComEasy.exe')).VersionInfo.ProductVersion.Split('+')[0]
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw "Unexpected product version: $version" }

$name = "DComEasy-Setup-v$version.exe"
$stageName = "installer-" + [guid]::NewGuid().ToString('N')
$stage = Join-Path $artifacts $stageName
New-Item -ItemType Directory -Path $stage | Out-Null
$include = Join-Path $stage 'payload.nsh'
$setup = Join-Path $stage $name
$checksum = "$setup.sha256"
try {
    & $bash (Join-Path $PSScriptRoot 'installer\generate-payload.sh') $publish $include
    if ($LASTEXITCODE -ne 0) { throw 'Installer payload validation failed' }
    # NSIS resolves inputs and output from scripts/installer.
    $relative = "..\..\artifacts\$stageName"
    & $compiler /V2 /INPUTCHARSET UTF8 "/DPAYLOAD_INCLUDE=$relative\payload.nsh" "/DOUTPUT_FILE=$relative\$name" "/DPRODUCT_VERSION=$version" (Join-Path $PSScriptRoot 'installer\DComEasy.nsi')
    if ($LASTEXITCODE -ne 0 -or (Get-Item -LiteralPath $setup).Length -eq 0) { throw 'NSIS compilation failed' }
    $hash = (Get-FileHash -LiteralPath $setup -Algorithm SHA256).Hash.ToLowerInvariant()
    [IO.File]::WriteAllText($checksum, "$hash  $name" + [char]10)
    Move-Item -LiteralPath $setup -Destination (Join-Path $artifacts $name) -Force
    Move-Item -LiteralPath $checksum -Destination (Join-Path $artifacts "$name.sha256") -Force
    Write-Host "Installer: artifacts\$name"
    Write-Host "SHA-256: $hash"
}
finally {
    foreach ($path in @($include, $setup, $checksum)) {
        if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force }
    }
    [IO.Directory]::Delete($stage)
}
